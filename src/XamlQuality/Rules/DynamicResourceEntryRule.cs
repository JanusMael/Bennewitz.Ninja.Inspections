using System.Xml.Linq;

namespace Bennewitz.Ninja.XamlQuality.Rules;

/// <summary>
/// No dictionary's entry is a <c>&lt;DynamicResource&gt;</c>.
/// </summary>
/// <remarks>
/// <para>
/// ⭐ <b>The entry is the extension, not what it names, and the build is clean.</b> Measured on Avalonia 12.1.3, for
/// <c>&lt;DynamicResource x:Key="B" ResourceKey="T" /&gt;</c>: a property given <c>{StaticResource B}</c> is drawn in
/// <c>T</c>'s colour, and one given <c>{DynamicResource B}</c> throws <c>InvalidCastException</c>.
/// </para>
/// <para>
/// ⚠ <b>The entry is reported however it is taken,</b> since the markup that takes it may be in another file or another
/// project. <c>Inspected</c> counts every entry that names another key, a <c>&lt;StaticResource&gt;</c> included, which
/// both take.
/// </para>
/// <para>
/// ⛔ <b>Only Avalonia's markup.</b> What WPF and MAUI make of such an entry is not measured.
/// </para>
/// </remarks>
public sealed class DynamicResourceEntryRule : IXamlRule
{
    private static readonly XName Key = XName.Get("Key", "http://schemas.microsoft.com/winfx/2006/xaml");

    /// <inheritdoc />
    public string Id => "BNXQ1022";

    /// <inheritdoc />
    public string Summary => "No dictionary's entry is a DynamicResource, which a DynamicResource cannot take.";

    /// <inheritdoc />
    public XamlRuleResult Analyze(XamlScanContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        List<XamlFinding> findings = [];
        int inspected = 0;

        foreach (XamlFile file in context.ParsedFiles.Where(Owner.IsAvaloniaMarkup))
        {
            foreach (XElement element in file.Document!.Descendants())
            {
                if (element.Attribute(Key) is not { } key || element.Name.LocalName is not ("DynamicResource" or "DynamicResourceExtension" or "StaticResource" or "StaticResourceExtension"))
                {
                    continue;
                }

                inspected++;
                if (element.Name.LocalName.StartsWith("Dynamic", StringComparison.Ordinal))
                {
                    string target = element.Attribute("ResourceKey")?.Value.Trim() is { Length: > 0 } written ? $"'{written}'" : "the key it names";
                    findings.Add(new XamlFinding(
                        Id,
                        file.Path,
                        file.RelativePath,
                        ThemeReader.LineOf(element),
                        $"The entry '{key.Value.Trim()}' is the DynamicResource itself, so a {{DynamicResource}} that takes it throws "
                        + $"InvalidCastException; only a {{StaticResource}} gets {target} from it. Write the entry as a <StaticResource>, "
                        + $"which both take, or, where {target} must be looked up again as the theme changes, take {target} itself."));
                }
            }
        }

        return new XamlRuleResult(findings, inspected);
    }
}
