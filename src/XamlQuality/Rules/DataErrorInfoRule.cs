using System.Xml.Linq;

namespace Bennewitz.Ninja.XamlQuality.Rules;

/// <summary>
/// Reports a data type markup binds to that says what is wrong with its values through <c>IDataErrorInfo</c> alone, which
/// Avalonia never asks.
/// </summary>
/// <remarks>
/// <para>
/// ⭐ <b>The error never reaches the control, and nothing says so.</b> WPF asks <c>IDataErrorInfo</c> for a binding with
/// <c>ValidatesOnDataErrors</c>; Avalonia asks <c>INotifyDataErrorInfo</c> and no other. Measured headless on 12.1.3, a
/// <c>TextBox</c> bound to a source that reported an error for everything through the first had none, and one bound to a
/// source that did through the second had it.
/// </para>
/// <para>
/// ⚠ <b>A model a WPF front end shares is reported too</b>, since markup does not show who else reads it.
/// </para>
/// <para>
/// ⚠ <b>The data types are those markup names</b>, in an <c>x:DataType</c> or a data template's <c>DataType</c>, each reported
/// once, where it is first named. One that does not resolve among the scanned assemblies and those they reference is named in
/// <c>Skipped</c>, and so is one a scanned type derives from that reports them both ways, since an instance of that shows its
/// errors, as measured. WPF's and MAUI's markup is left out.
/// </para>
/// </remarks>
public sealed class DataErrorInfoRule : IXamlRule
{
    private static readonly XNamespace Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

    /// <inheritdoc/>
    public string Id => "BNXQ1017";

    /// <inheritdoc/>
    public string Summary => "Every data type markup names reports its errors through INotifyDataErrorInfo, not through IDataErrorInfo alone.";

    /// <inheritdoc/>
    public XamlRuleResult Analyze(XamlScanContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        ElementTypes types = new(context.Assemblies);
        CompiledPaths paths = new(types, new ThemeReader(new ResourceScope(context), types));
        List<XamlFinding> findings = [];
        List<XamlSkip> skipped = [];
        HashSet<Type> read = [];
        HashSet<(string Path, string Written)> unread = [];
        Lazy<Type[]> notifying = new(() =>
        [
            .. context.Assemblies.Distinct().SelectMany(assembly => LoadedTypes.Of(assembly).Loaded)
                .Where(type => ElementTypes.Implements(type, "System.ComponentModel.INotifyDataErrorInfo") is true),
        ]);
        int undecided = 0;

        foreach (XamlFile file in context.ParsedFiles.Where(Owner.IsAvaloniaMarkup))
        {
            foreach ((XElement element, string written) in file.Document!.Descendants().SelectMany(Named))
            {
                if (paths.TypeOf(written, element) is not { } type)
                {
                    if (unread.Add((file.Path, written)))
                    {
                        skipped.Add(new XamlSkip(
                            written,
                            $"This data type {CompiledPaths.Unresolved}, so whether it reports errors the way Avalonia asks is not decided. {LoadedTypes.Remedy}",
                            file.RelativePath, ThemeReader.LineOf(element)));
                    }

                    continue;
                }

                if (!read.Add(type) || ElementTypes.Implements(type, "System.ComponentModel.IDataErrorInfo") is not true
                    || ElementTypes.Implements(type, "System.ComponentModel.INotifyDataErrorInfo") is not false)
                {
                    continue;
                }

                if (notifying.Value.FirstOrDefault(candidate => ElementTypes.IsAssignable(type, candidate)) is { } derived)
                {
                    undecided++;
                    skipped.Add(new XamlSkip(
                        written,
                        $"{type.Name} reports its errors through IDataErrorInfo alone. {derived.Name}, which may be what is bound, reports them through "
                        + "INotifyDataErrorInfo too, so whether a control shows them is not decided from markup.",
                        file.RelativePath, ThemeReader.LineOf(element)));
                    continue;
                }

                findings.Add(new XamlFinding(
                    Id,
                    file.Path,
                    file.RelativePath,
                    ThemeReader.LineOf(element),
                    $"{type.Name} reports its errors through IDataErrorInfo, which Avalonia never asks, so a control bound to it shows "
                    + "none of them and nothing is logged. Implement INotifyDataErrorInfo, or delete IDataErrorInfo where the view "
                    + "shows the error some other way."));
            }
        }

        return new XamlRuleResult(findings, read.Count - undecided) { Skipped = skipped };
    }

    /// <summary>The data type an element names, as it is written: its <c>x:DataType</c>, else a data template's <c>DataType</c>.</summary>
    private static IEnumerable<(XElement Element, string Written)> Named(XElement element)
    {
        XAttribute? written = element.Attribute(Xaml + "DataType")
            ?? (element.Name.LocalName is "DataTemplate" or "TreeDataTemplate" ? element.Attribute("DataType") : null);
        return written is { Value: { } value } && !string.IsNullOrWhiteSpace(value) ? [(element, value.Trim())] : [];
    }
}
