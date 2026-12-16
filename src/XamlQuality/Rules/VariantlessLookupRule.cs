using System.Reflection;
using System.Xml.Linq;

namespace Bennewitz.Ninja.XamlQuality.Rules;

/// <summary>
/// Reports code that looks a resource up by name with no theme variant, where markup defines the key only in variants' own theme
/// dictionaries, which such a lookup never searches.
/// </summary>
/// <remarks>
/// <para>
/// ⭐ <b>The lookup finds none of them, in any variant.</b> <c>FindResource(key)</c> and <c>TryFindResource(key, out value)</c> pass no
/// variant, whatever the control draws in, and neither does a <c>TryGetResource</c> handed a null. Measured headless on 12.1.3,
/// each found nothing for a key defined in the <c>Light</c> and <c>Dark</c> theme dictionaries of a control that drew in
/// <c>Dark</c>, where the same lookup with <c>ActualThemeVariant</c> found <c>Dark</c>'s. A caller that falls back to a colour of
/// its own then draws one literal in both variants.
/// </para>
/// <para>
/// ⚠ <b>Read from IL: a literal key, in a call to one of Avalonia's lookups.</b> A key that is computed, or passed on from a
/// caller, is not seen. A variant that may be null is one that is passed: only a null written in its place, beside the key, is
/// none. A lookup in a dictionary itself is left out, since it finds what that dictionary holds. A file a theme dictionary
/// includes, or a dictionary it holds by its class, is that variant's.
/// </para>
/// <para>
/// ⚠ <b>A key markup defines outside a variant's dictionary as well, or in <c>Default</c>'s, is one the lookup may find.</b> It may
/// still be another variant's value, so where a variant also defines it, it is named in <c>Skipped</c>. A key the scanned markup
/// does not define, as a framework theme's is not, is neither inspected nor skipped.
/// </para>
/// </remarks>
public sealed class VariantlessLookupRule : IXamlRule
{
    private const BindingFlags Declared = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

    private static readonly XNamespace Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

    /// <inheritdoc/>
    public string Id => "BNXQ1021";

    /// <inheritdoc/>
    public string Summary => "Every lookup by name of a resource that varies by theme passes the theme variant.";

    /// <inheritdoc/>
    public XamlRuleResult Analyze(XamlScanContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        Variants variants = new(context);
        List<XamlFinding> findings = [];
        List<XamlSkip> skipped = [];
        int inspected = 0;

        foreach (Assembly assembly in context.Assemblies.Distinct())
        {
            LoadedTypes types = LoadedTypes.Of(assembly);
            foreach ((string name, string cause) in types.NotLoaded)
            {
                skipped.Add(new XamlSkip(
                    name, $"{types.Source}, which the scan was given, defines it, but it could not be loaded: {cause}. So the resources its code looks up are not read. {LoadedTypes.Remedy}"));
            }

            foreach ((string code, string call, string key, bool varied) in types.Loaded.SelectMany(LookupsIn).Distinct())
            {
                if (variants.Of(key) is not { Count: > 0 } definitions)
                {
                    continue;
                }

                inspected++;
                (Definition Definition, string? Variant)[] own = [.. definitions.Where(entry => entry.Variant is not (null or "Default"))];
                if (varied || own.Length == 0)
                {
                    continue;
                }

                (XamlFile file, int? line) = (own[0].Definition.File, own[0].Definition.Line);
                if (own.Length < definitions.Count)
                {
                    skipped.Add(new XamlSkip(
                        key,
                        $"{code} looks it up with {call} and no theme variant, which finds what is defined outside the variants' theme dictionaries, "
                        + "or in Default's, and never what a variant defines. Whether that is the value it should have is not decided.",
                        file.RelativePath, line));
                    continue;
                }

                string shown = string.Join(" and ", own.Select(entry => entry.Variant!).Distinct(StringComparer.Ordinal));
                findings.Add(new XamlFinding(
                    Id,
                    file.Path,
                    file.RelativePath,
                    line,
                    $"{code} looks {key} up with {call} and no theme variant, and markup defines it only for {shown}, so the lookup finds none of "
                    + "those, whatever variant the control draws in. Pass the variant: ActualThemeVariant of the control, or of the application."));
            }
        }

        return new XamlRuleResult(findings, inspected) { Skipped = skipped };
    }

    /// <summary>Every lookup a type's own code makes with a literal key: the method the source wrote, the call, the key, and whether it passes a variant.</summary>
    private static IEnumerable<(string Code, string Call, string Key, bool Varied)> LookupsIn(Type type)
    {
        List<(string Code, string Call, string Key, bool Varied)> lookups = [];
        try
        {
            foreach (MethodBase method in type.GetMethods(Declared).Cast<MethodBase>().Concat(type.GetConstructors(Declared)))
            {
                foreach ((MethodBase called, IReadOnlyList<string> literals, bool nullBefore, bool nullAfter) in CompiledStrings.LookupsBy(method, IsLookup))
                {
                    ParameterInfo[] parameters = called.GetParameters();
                    if (called.DeclaringType?.Namespace is { } home
                        && (home == "Avalonia" || home.StartsWith("Avalonia.", StringComparison.Ordinal))
                        && literals is [var key]
                        && Array.FindIndex(parameters, parameter => parameter.ParameterType == typeof(object)) is var keyed and >= 0
                        && ElementTypes.Implements(called.DeclaringType, "Avalonia.Controls.IResourceProvider") is not true)
                    {
                        int variant = Array.FindIndex(parameters, parameter => parameter.ParameterType.Name == "ThemeVariant");
                        lookups.Add((CodeOf(method), called.Name, key, variant >= 0 && !(variant < keyed ? nullBefore : nullAfter)));
                    }
                }
            }
        }
        catch (Exception ex) when (ElementTypes.IsUnreadable(ex))
        {
            // What was read before the member that does not load is kept; the rest of the type is not read.
        }

        return lookups;
    }

    private static bool IsLookup(string name) => name is "FindResource" or "TryFindResource" or "TryGetResource";

    /// <summary>The type and the method the source wrote: a lambda's, an iterator's and an async method's are in types and methods the compiler names after it.</summary>
    private static string CodeOf(MethodBase method)
    {
        Type type = method.DeclaringType!;
        string name = method.Name;
        while (type.Name.StartsWith('<') && type.DeclaringType is { } outer)
        {
            name = name.StartsWith('<') ? name : type.Name;
            type = outer;
        }

        if (name.StartsWith('<') && name.IndexOf('>', StringComparison.Ordinal) is var close and > 1)
        {
            name = name[1..close];
        }

        return name.StartsWith('.') || name.StartsWith('<') ? type.Name : $"{type.Name}.{name}";
    }

    /// <summary>Which variant's theme dictionary each definition of a key is in.</summary>
    private sealed class Variants
    {
        private readonly ResourceScope _scope;

        /// <summary>The elements that place a file's dictionary somewhere: an include of it, or an element of its class.</summary>
        private readonly Dictionary<XamlFile, List<XElement>> _placed = [];

        internal Variants(XamlScanContext context)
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
        internal IReadOnlyList<(Definition Definition, string? Variant)> Of(string key) =>
            ResourceScope.NormalizeKey(key) is not { } normalized
                ? []
                : [.. _scope.DefinitionsOf(normalized).SelectMany(definition => Around(definition.Element, []).Distinct().Select(variant => (definition, variant)))];

        private IEnumerable<string?> Around(XElement element, HashSet<XamlFile> visited)
        {
            for (XElement? entry = element; entry.Parent is { } holder; entry = holder)
            {
                if (holder.Name.LocalName.EndsWith(".ThemeDictionaries", StringComparison.Ordinal))
                {
                    return [VariantOf(entry)];
                }
            }

            return _scope.FileOf(element) is { } file && visited.Add(file) && _placed.TryGetValue(file, out List<XElement>? places)
                ? places.SelectMany(place => Around(place, visited))
                : [null];
        }

        /// <summary>The variant a theme dictionary is keyed by: <c>Dark</c>, or the member an <c>x:Static</c> names.</summary>
        private static string VariantOf(XElement entry)
        {
            string key = entry.Attribute(Xaml + "Key")?.Value.Trim() ?? "Default";
            return MarkupExtension.Parse(key) is { } extension && extension.Positional(0) is { } member ? member[(member.LastIndexOf('.') + 1)..] : key;
        }
    }
}
