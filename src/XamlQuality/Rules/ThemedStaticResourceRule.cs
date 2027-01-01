using System.Xml.Linq;

namespace Bennewitz.Ninja.XamlQuality.Rules;

/// <summary>
/// No <c>StaticResource</c> takes a key that markup defines only in variants' theme dictionaries it does not search.
/// </summary>
/// <remarks>
/// <para>
/// ⭐ <b>A static reference asks for one variant, the one it is written in, and mostly that is none.</b> Inside a theme
/// dictionary it searches that variant; anywhere else it finds what is defined outside the variants, or for <c>Default</c>.
/// Measured on Avalonia 12.1.6 and 12.2.2, compiled, for a key only <c>Light</c> and <c>Dark</c> define: on a control nothing
/// was set, and nothing thrown or logged; in a setter, and in a binding's arguments, the view threw
/// <c>KeyNotFoundException</c>, and in a control template <c>InvalidCastException</c>.
/// </para>
/// <para>
/// ⚠ <b>A key that is defined outside the variants as well</b>, or for <c>Default</c>, is found, whatever variant the
/// application is in. In a theme dictionary that is what <c>Default</c> is for. Anywhere else it may be meant or not, so the
/// key is named in <c>Skipped</c>, once, where it is first taken so. So is a key
/// taken in the dictionary of a variant of the consumer's own, which may inherit from one that defines it. A key the scanned
/// markup does not define, as a framework theme's is not, is neither inspected nor skipped.
/// </para>
/// <para>
/// ⛔ <b>Only Avalonia's markup.</b> WPF and MAUI have no theme dictionaries.
/// </para>
/// </remarks>
public sealed class ThemedStaticResourceRule : IXamlRule
{
    private static readonly XNamespace Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

    /// <inheritdoc />
    public string Id => "BNXQ1024";

    /// <inheritdoc />
    public string Summary => "No StaticResource takes a key defined only for theme variants it does not search.";

    /// <inheritdoc />
    public XamlRuleResult Analyze(XamlScanContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        ResourceVariants variants = new(context);
        List<XamlFinding> findings = [];
        List<XamlSkip> skipped = [];
        HashSet<(string Key, string? Variant)> named = [];
        int inspected = 0;

        foreach (XamlFile file in context.ParsedFiles.Where(Owner.IsAvaloniaMarkup))
        {
            foreach ((XElement element, string key) in file.Document!.Descendants().SelectMany(element => KeysTakenBy(element).Select(key => (element, key))))
            {
                if (variants.Of(key) is not { Count: > 0 } definitions)
                {
                    continue;
                }

                inspected++;
                string[] own = [.. definitions.Select(entry => entry.Variant).OfType<string>().Where(variant => variant != "Default").Distinct(StringComparer.Ordinal)];
                bool flat = definitions.Any(entry => entry.Variant is null or "Default");
                string?[] missed = [.. variants.Around(element).Where(around => around is null || !own.Contains(around, StringComparer.Ordinal))];
                if (own.Length == 0 || missed.Length == 0)
                {
                    continue;
                }

                string shown = own.Length < 3 ? string.Join(" and ", own) : $"{string.Join(", ", own[..^1])} and {own[^1]}";
                int? line = ThemeReader.LineOf(element);
                if (flat)
                {
                    // One in a theme dictionary, Default's own included, takes what is defined for every variant, which is what Default is for.
                    if (missed.Contains(null) && named.Add((key, null)))
                    {
                        skipped.Add(new XamlSkip(
                            key,
                            $"A StaticResource takes it with no variant around it, here first, which finds what is defined outside the variants' theme "
                            + $"dictionaries, or in Default's, and never what is defined for {shown}. Whether that is the value it should have is not decided.",
                            file.RelativePath, line));
                    }

                    continue;
                }

                if (missed.FirstOrDefault(around => around is not (null or "Default" or "Light" or "Dark")) is { } custom)
                {
                    if (named.Add((key, custom)))
                    {
                        skipped.Add(new XamlSkip(
                            key,
                            $"A StaticResource takes it in the theme dictionary of {custom}, and markup defines it only for {shown}. Whether {custom} inherits from one of those is not read.",
                            file.RelativePath, line));
                    }

                    continue;
                }

                string asked = missed.Contains(null) || missed.Contains("Default") ? "asks for no theme variant here" : $"asks for {missed[0]}, whose theme dictionary it is in";
                findings.Add(new XamlFinding(
                    Id,
                    file.Path,
                    file.RelativePath,
                    line,
                    $"This StaticResource {asked}, and markup defines '{key}' only for {shown}, so it finds none of those. Where the theme "
                    + "defines no such key either, a control is then given nothing and nothing says so, and in a setter, a template or a binding the markup throws. "
                    + (element.Attribute(Xaml + "Key") is { } entry && IsStatic(element.Name.LocalName)
                        ? $"Define '{entry.Value.Trim()}' in each variant's theme dictionary, beside '{key}'."
                        : $"Take '{key}' with a DynamicResource, which a control's property and a setter take.")));
            }
        }

        return new XamlRuleResult(findings, inspected) { Skipped = skipped };
    }

    /// <summary>Every key an element takes with a static reference: in an attribute, in another extension's arguments there, or as the element itself.</summary>
    private static IEnumerable<string> KeysTakenBy(XElement element)
    {
        foreach (XAttribute attribute in element.Attributes().Where(attribute => !attribute.IsNamespaceDeclaration))
        {
            foreach (string key in KeysIn(attribute.Value))
            {
                yield return key;
            }
        }

        if (IsStatic(element.Name.LocalName) && element.Attribute("ResourceKey")?.Value.Trim() is { Length: > 0 } written)
        {
            yield return written;
        }
    }

    private static IEnumerable<string> KeysIn(string value)
    {
        if (MarkupExtension.Parse(value) is not { } extension)
        {
            return [];
        }

        return IsStatic(extension.Name[(extension.Name.LastIndexOf(':') + 1)..])
            ? (extension.Positional(0) ?? extension.Argument("ResourceKey")) is { Length: > 0 } key ? [key] : []
            : Enumerable.Range(0, extension.Arguments.Count).Select(extension.Positional).OfType<string>()
                .Concat(extension.Named().Select(argument => argument.Value))
                .SelectMany(KeysIn);
    }

    private static bool IsStatic(string name) => name is "StaticResource" or "StaticResourceExtension";
}
