using System.Xml.Linq;

namespace Bennewitz.Ninja.XamlQuality.Rules;

/// <summary>
/// Every class markup sets on a control is one a selector can name.
/// </summary>
/// <remarks>
/// <para>
/// ⭐ <b>A control takes a class no style can ask for, and says nothing.</b> Avalonia's <c>Classes</c> refuses only a
/// name that starts with <c>:</c>, while a class in a selector is an identifier. So <c>Classes="scope/a"</c> is set, and
/// a style written for it fails to parse, or, as <c>Border.a.b</c> does, asks for two classes instead. Measured on
/// 12.1.3: <c>scope/a</c>, <c>a.b</c>, <c>a:b</c>, <c>2col</c>, <c>-wide</c>, <c>a#b</c> and <c>a+b</c> were each set,
/// and none was picked by a selector that spells it.
/// </para>
/// <para>
/// ⚠ <b>The name is read by the grammar Avalonia's selectors read it by</b>, its <c>StyleClassParser</c> at 12.1.3: a
/// letter of any script or <c>_</c> first, then those, digits, <c>-</c>, and the connectors, joiners and combining marks
/// of other scripts.
/// </para>
/// <para>
/// ⚠ <b>Every place markup sets one.</b> A <c>Classes</c> attribute, split at spaces as the XAML compiler splits it; a
/// <c>Classes.name</c> attribute; a <c>Classes</c> property element's strings; and a flyout's
/// <c>FlyoutPresenterClasses</c>. A value that is a markup extension is named in <c>Skipped</c>.
/// </para>
/// <para>
/// ⛔ <b>Only Avalonia's markup, and only markup.</b> A class added in code is not seen, and WPF and MAUI have no such
/// classes.
/// </para>
/// </remarks>
public sealed class SelectableClassRule : IXamlRule
{
    private static readonly string[] Holders = ["Classes", "FlyoutPresenterClasses"];

    /// <inheritdoc />
    public string Id => "BNXQ1014";

    /// <inheritdoc />
    public string Summary => "Every class markup sets is one a selector can name.";

    /// <inheritdoc />
    public XamlRuleResult Analyze(XamlScanContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        List<XamlFinding> findings = [];
        List<XamlSkip> skipped = [];
        int inspected = 0;

        foreach (XamlFile file in context.ParsedFiles.Where(Owner.IsAvaloniaMarkup))
        {
            foreach (XElement element in file.Document!.Descendants())
            {
                foreach (string name in ClassesOf(element, file, skipped))
                {
                    inspected++;
                    if (!StyleSelectors.IsClassName(name))
                    {
                        findings.Add(new XamlFinding(
                            Id,
                            file.Path,
                            file.RelativePath,
                            ThemeReader.LineOf(element),
                            $"No selector can name the class '{name}' on this {Subject(element)}, so no style reaches it by that "
                            + "class. A class in a selector starts with a letter or an underscore, and holds only letters, digits, "
                            + "hyphens and underscores: rename it."));
                    }
                }
            }
        }

        return new XamlRuleResult(findings, inspected) { Skipped = skipped };
    }

    private static IEnumerable<string> ClassesOf(XElement element, XamlFile file, List<XamlSkip> skipped)
    {
        foreach (XAttribute attribute in element.Attributes().Where(attribute => attribute.Name.Namespace == XNamespace.None))
        {
            string written = attribute.Name.LocalName;
            if (written.StartsWith("Classes.", StringComparison.Ordinal))
            {
                yield return written["Classes.".Length..];
            }
            else if (Holders.Contains(ResourceScope.PropertyName(written), StringComparer.Ordinal))
            {
                if (MarkupExtension.Parse(attribute.Value) is not null)
                {
                    skipped.Add(new XamlSkip(
                        $"{element.Name.LocalName} {written}",
                        $"Its value is {attribute.Value.Trim()}, which markup does not evaluate.",
                        file.RelativePath,
                        ThemeReader.LineOf(element)));
                    continue;
                }

                foreach (string name in attribute.Value.Split(' ', '\t', '\r', '\n'))
                {
                    if (name.Length > 0)
                    {
                        yield return name;
                    }
                }
            }
        }

        if (element.Name.LocalName is var local
            && local.Contains('.', StringComparison.Ordinal)
            && Holders.Contains(ResourceScope.PropertyName(local), StringComparer.Ordinal))
        {
            foreach (XElement value in element.Elements().Where(value => value.Name.LocalName == "String"))
            {
                yield return value.Value;
            }
        }
    }

    private static string Subject(XElement element) =>
        element.Name.LocalName.Split('.')[0];
}
