using System.Xml.Linq;

namespace Bennewitz.Ninja.XamlQuality.ThemeAudit;

/// <summary>A dictionary's file and root element, which a <c>MergeResourceInclude</c> names.</summary>
internal readonly record struct MergeTarget(string File, XElement Root);

/// <summary>
/// Where the XAML compiler puts what the files a dictionary's <c>MergeResourceInclude</c>s name hold: not in merged
/// dictionaries, as a <c>ResourceInclude</c>'s are, but in the dictionary itself, as if their markup were written in it.
/// </summary>
/// <remarks>
/// <para>
/// ⭐ <b>A merged file's own entries come before the including dictionary's theme dictionaries.</b> They are the
/// dictionary's own, and its lookup searches those first. Measured headless on Avalonia 12.1.3 on 2026-12-15: a key in a
/// Dark theme dictionary and in a file merged beside it is the merged file's, under Dark.
/// </para>
/// <para>
/// ⛔ <b>Of two theme dictionaries for one variant, an include loses to whatever comes first.</b> The first stands; a later
/// inline one's entries are added to it, and a later <c>ResourceInclude</c>'s file is never loaded. One key in two inline
/// ones does not load at all.
/// </para>
/// <para>
/// ⚠ <b>First is the compiler's order, not the markup's.</b> It puts the merged files before the dictionary's own children,
/// then flattens what it holds breadth first, where a property element with one child is that child and one with several is
/// a group. So a dictionary's single theme dictionary comes before a merged file's, and one of several after them; but a
/// merged file that holds one theme dictionary and nothing else has it come first of all.
/// </para>
/// <para>
/// ⓘ <b>One it cannot put in place, it leaves, and at run time that is a <c>ResourceInclude</c>.</b> So is one that is all
/// its dictionary holds, and one in an inline theme dictionary whose entries went to an included one. It visits each
/// document twice, so a merge that is all a merged file holds is put in the second time, and one inside that is left.
/// </para>
/// <para>
/// ⚠ <b>Each merged file is taken as compiled before the one that merges it.</b> The compiler takes a project's files in
/// the order the build gives them, which markup does not show, and for merges three files deep the order can change which
/// are left to run time.
/// </para>
/// </remarks>
internal sealed class MergePlan
{
    private static readonly XName KeyName = XName.Get("Key", "http://schemas.microsoft.com/winfx/2006/xaml");

    private readonly Dictionary<XElement, (int Rank, XElement Leader)> _themes = [];
    private readonly Dictionary<XElement, int> _merged = [];

    private MergePlan(List<Item> items)
    {
        Dictionary<string, XElement> first = new(StringComparer.Ordinal);
        foreach ((XElement element, bool theme, _) in items)
        {
            if (!theme)
            {
                _merged.TryAdd(element, _merged.Count);
                continue;
            }

            string variant = ThemeVariant.DisplayNameOf(element.Attribute(KeyName)!.Value);
            if (first.TryAdd(variant, element))
            {
                _themes.TryAdd(element, (_themes.Count, element));
            }
            else if (IsInline(element) && HoldsMore(element) && HoldsMore(first[variant]))
            {
                _themes.TryAdd(element, (_themes.Count, first[variant]));
            }
        }
    }

    /// <summary>The plan for <paramref name="dictionary"/>, or <c>null</c> where it is no plain dictionary or the compiler puts no file in it.</summary>
    /// <param name="dictionary">The element whose children are the dictionary's.</param>
    /// <param name="file">The file it is written in.</param>
    /// <param name="target">The dictionary an include in a file names; <c>null</c> for one that does not resolve.</param>
    public static MergePlan? Of(XElement dictionary, string file, Func<XElement, string, MergeTarget?> target)
    {
        return dictionary.Name.LocalName == "ResourceDictionary"
               && MergesIn(dictionary).Any()
               && Compiled(dictionary, file, [file], target) is { Children: not null } compiled
            ? new MergePlan(Flat(compiled, []))
            : null;
    }

    /// <summary>
    /// The theme dictionary that <paramref name="slot"/>'s entries are put in, itself for the first of its variant, and the
    /// place its own come in there; <c>null</c> where the compiler drops it.
    /// </summary>
    public (int Rank, XElement Leader)? ThemeOf(XElement slot)
    {
        return _themes.TryGetValue(slot, out (int Rank, XElement Leader) placed) ? placed : null;
    }

    /// <summary>Whether a <paramref name="slot"/> the compiler drops takes something with it: an inline one that holds nothing does not.</summary>
    public static bool Loses(XElement slot) => !IsInline(slot) || HoldsMore(slot);

    /// <summary>Where <paramref name="merged"/> comes among the merged dictionaries.</summary>
    public int RankOf(XElement merged) => _merged.GetValueOrDefault(merged, int.MaxValue);

    /// <summary>Whether <paramref name="merged"/> is an include whose file the compiler puts in the dictionary.</summary>
    public bool PutsIn(XElement merged) => IsMerge(merged) && !_merged.ContainsKey(merged);

    /// <summary>Whether <paramref name="slot"/> is an inline theme dictionary, as against one another file or a class gives.</summary>
    public static bool IsInline(XElement slot) => slot.Name.LocalName == "ResourceDictionary";

    /// <summary>A theme or a merged dictionary as the compiler holds it, or <c>null</c> for anything else.</summary>
    private sealed record Node(Item? Item, List<Node>? Children);

    private sealed record Item(XElement Element, bool Theme, string File);

    /// <summary>What a dictionary compiles to: its children, each a property's one value or a group of several.</summary>
    private static Node Compiled(XElement dictionary, string file, List<string> chain, Func<XElement, string, MergeTarget?> target)
    {
        // Its key is a child of its own, and so is all it holds outside a property element.
        List<Node> children = dictionary.Attribute(KeyName) is null ? [] : [new Node(null, null)];
        bool content = false;
        foreach (XElement child in dictionary.Elements())
        {
            string localName = child.Name.LocalName;
            bool themes = localName.EndsWith("ThemeDictionaries", StringComparison.Ordinal);
            if (themes || localName.EndsWith("MergedDictionaries", StringComparison.Ordinal))
            {
                children.Add(Grouped([.. child.Elements().Where(slot => !themes || slot.Attribute(KeyName) is not null).Select(slot => new Node(new Item(slot, themes, file), null))]));
            }
            else if (!content && !localName.StartsWith("Design.", StringComparison.Ordinal))
            {
                children.Add(new Node(null, null));
                content = true;
            }
        }

        Node whole = Grouped(children);
        for (int visit = 0; visit < 2; visit++)
        {
            List<Item> includes = [.. (whole.Children ?? [])
                .SelectMany(child => child.Children ?? [child])
                .Select(child => child.Item)
                .OfType<Item>()
                .Where(item => !item.Theme && IsMerge(item.Element))];
            if (includes.Count == 0)
            {
                return whole;
            }

            List<Node> merges = [];
            foreach (Item include in includes)
            {
                if (target(include.Element, include.File) is { } merged && !chain.Contains(merged.File, StringComparer.Ordinal))
                {
                    chain.Add(merged.File);
                    merges.Add(Compiled(merged.Root, merged.File, chain, target));
                    chain.RemoveAt(chain.Count - 1);
                }
            }

            // A dictionary that merges is flattened where it stands, so one that merges it in turn takes a flat group.
            whole = new Node(null, [.. Flat(new Node(null, [.. merges, .. whole.Children!]), [.. includes.Select(include => include.Element)]).Select(item => new Node(item, null))]);
        }

        return whole;
    }

    /// <summary>
    /// The items of <paramref name="node"/> but <paramref name="taken"/>, in the order the compiler leaves them, what a group
    /// holds after all that is beside it.
    /// </summary>
    private static List<Item> Flat(Node node, HashSet<XElement> taken)
    {
        List<Item> items = [];
        Queue<Node> pending = new(node.Children ?? [node]);
        while (pending.TryDequeue(out Node? next))
        {
            if (next.Item is { } item && !taken.Contains(item.Element))
            {
                items.Add(item);
            }

            foreach (Node child in next.Children ?? [])
            {
                pending.Enqueue(child);
            }
        }

        return items;
    }

    private static Node Grouped(List<Node> children) => children.Count == 1 ? children[0] : new Node(null, children);

    private static IEnumerable<XElement> MergesIn(XElement dictionary)
    {
        return dictionary.Elements()
            .Where(child => child.Name.LocalName.EndsWith("MergedDictionaries", StringComparison.Ordinal))
            .SelectMany(child => child.Elements())
            .Where(IsMerge);
    }

    private static bool IsMerge(XElement element) => element.Name.LocalName == "MergeResourceInclude";

    /// <summary>Whether a theme dictionary sets something beside its key, which the compiler asks of two it puts together.</summary>
    private static bool HoldsMore(XElement slot)
    {
        return IsInline(slot)
            ? slot.Elements().Any(child => !child.Name.LocalName.StartsWith("Design.", StringComparison.Ordinal))
            : slot.Name.LocalName.EndsWith("Include", StringComparison.Ordinal);
    }
}
