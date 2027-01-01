using System.Xml.Linq;

namespace Bennewitz.Ninja.XamlQuality;

/// <summary>Which variant's theme dictionary each definition of a key, and each element that takes one, is in.</summary>
/// <remarks>
/// ⭐ <b>Shared by the two rules that ask what a lookup with no variant misses</b>, <c>BNXQ1021</c> for the lookups in code and
/// <c>BNXQ1024</c> for markup's, so that one key does not vary by theme for one and not for the other.
/// </remarks>
internal sealed class ResourceVariants
{
    private static readonly XNamespace Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

    private readonly ResourceScope _scope;

    /// <summary>The elements that place a file's dictionary somewhere: an include of it, or an element of its class.</summary>
    private readonly Dictionary<XamlFile, List<XElement>> _placed = [];

    internal ResourceVariants(XamlScanContext context)
    {
        _scope = new ResourceScope(context);
        Dictionary<string, XamlFile> classes = new(StringComparer.Ordinal);
        foreach (XamlFile file in context.ParsedFiles)
        {
            if (file.Document!.Root is { Name.LocalName: "ResourceDictionary" } root && root.Attribute(Xaml + "Class")?.Value.Trim() is { Length: > 0 } name)
            {
                classes.TryAdd(name, file);
            }
        }

        foreach (XamlFile file in context.ParsedFiles)
        {
            foreach (XElement element in file.Document!.Descendants())
            {
                XamlFile? target = element.Name.LocalName is "ResourceInclude" or "MergeResourceInclude" or "StyleInclude"
                    ? element.Attribute("Source")?.Value is { } source ? _scope.ResolveSource(source, file) : null
                    : Owner.ClrOf(element.Name.Namespace) is { } clr ? classes.GetValueOrDefault(clr + "." + element.Name.LocalName) : null;
                if (target is not null && target != file)
                {
                    (_placed.TryGetValue(target, out List<XElement>? places) ? places : _placed[target] = []).Add(element);
                }
            }
        }
    }

    /// <summary>Each definition of <paramref name="key"/> with the variant it is for, or <c>null</c> for one outside any theme dictionary.</summary>
    /// <remarks>⚠ A theme dictionary is keyed by its variant, which defines no resource called <c>Dark</c>.</remarks>
    internal IReadOnlyList<(Definition Definition, string? Variant)> Of(string key) =>
        ResourceScope.NormalizeKey(key) is not { } normalized
            ? []
            : [.. _scope.DefinitionsOf(normalized).Where(definition => !IsThemeDictionaries(definition.Element.Parent)).SelectMany(definition => Around(definition.Element).Select(variant => (definition, variant)))];

    /// <summary>
    /// The variant of the nearest theme dictionary around <paramref name="element"/>, through the files that include its own:
    /// one for each place its file has, and <c>null</c> for one outside any.
    /// </summary>
    internal IEnumerable<string?> Around(XElement element) => Around(element, []).Distinct();

    private IEnumerable<string?> Around(XElement element, HashSet<XamlFile> visited)
    {
        for (XElement? entry = element; entry.Parent is { } holder; entry = holder)
        {
            if (IsThemeDictionaries(holder))
            {
                return [VariantOf(entry)];
            }
        }

        return _scope.FileOf(element) is { } file && visited.Add(file) && _placed.TryGetValue(file, out List<XElement>? places)
            ? places.SelectMany(place => Around(place, visited))
            : [null];
    }

    private static bool IsThemeDictionaries(XElement? holder) => holder?.Name.LocalName.EndsWith(".ThemeDictionaries", StringComparison.Ordinal) is true;

    /// <summary>The variant a theme dictionary is keyed by: <c>Dark</c>, or the member an <c>x:Static</c> names.</summary>
    private static string VariantOf(XElement entry)
    {
        string key = entry.Attribute(Xaml + "Key")?.Value.Trim() ?? "Default";
        return MarkupExtension.Parse(key) is { } extension && extension.Positional(0) is { } member ? member[(member.LastIndexOf('.') + 1)..] : key;
    }
}
