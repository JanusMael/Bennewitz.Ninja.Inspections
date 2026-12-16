using System.Xml.Linq;

namespace Bennewitz.Ninja.XamlQuality.Rules;

/// <summary>
/// No markup asks for a binding Avalonia's XAML compiler does not check.
/// </summary>
/// <remarks>
/// <para>
/// ⭐ <b>A compiled binding's wrong path fails the build; a reflection binding's shows only while the application
/// runs.</b> It shows as a warning in Avalonia's log, which <c>LogToTrace()</c>, the project template's default, writes
/// nowhere on Linux. A trimmed publish may also remove the property a reflection binding names, since nothing the
/// trimmer reads mentions it. Measured on Avalonia 12.1.3: a path its data type does not hold is refused in a
/// <c>{Binding}</c> and a <c>{CompiledBinding}</c>, and loads in a <c>{ReflectionBinding}</c> and in a
/// <c>{Binding}</c> under <c>x:CompileBindings="False"</c>.
/// </para>
/// <para>
/// ⚠ <b>The nearest <c>x:CompileBindings</c> decides a plain <c>{Binding}</c>, and nothing else.</b> One set to
/// <c>True</c> nearer the binding wins over <c>False</c> further out, and a <c>{CompiledBinding}</c> is compiled
/// whatever is around it. One with no path, which takes the data itself, has none to be wrong and is not inspected.
/// </para>
/// <para>
/// ⛔ <b>A plain <c>{Binding}</c> with no <c>x:CompileBindings</c> around it is taken as compiled.</b> The project
/// decides it, by <c>AvaloniaUseCompiledBindingsByDefault</c>, which Avalonia 12 sets to true where the project leaves
/// it unset, and no markup scan reads it. Where a project sets it to false, this rule does not see what that leaves
/// unchecked. WPF's and MAUI's markup is left out: neither has these spellings.
/// </para>
/// </remarks>
public sealed class UncheckedBindingRule : IXamlRule
{
    /// <inheritdoc />
    public string Id => "BNXQ1012";

    /// <inheritdoc />
    public string Summary => "No markup asks for a binding the XAML compiler does not check.";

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
                foreach ((string kind, string text) in BindingsOf(element))
                {
                    inspected++;
                    if (Why(kind, text, element) is { } message)
                    {
                        findings.Add(new XamlFinding(Id, file.Path, file.RelativePath, ThemeReader.LineOf(element), message));
                    }
                }
            }
        }

        return new XamlRuleResult(findings, inspected);
    }

    private static IEnumerable<(string Kind, string Text)> BindingsOf(XElement element)
    {
        if (Bindings.KindOf(element.Name.LocalName) is { } kind
            && IsAPath(element.Attribute("Path")?.Value ?? element.Elements().FirstOrDefault(child => child.Name.LocalName.EndsWith(".Path", StringComparison.Ordinal))?.Value))
        {
            yield return (kind, $"<{element.Name.LocalName}>");
        }

        foreach ((string Kind, string Text) binding in element.Attributes()
                     .Where(attribute => !attribute.IsNamespaceDeclaration)
                     .SelectMany(attribute => Bindings.In(attribute.Value))
                     .Where(binding => MarkupExtension.Parse(binding.Text) is { } extension && IsAPath(extension.Positional(0) ?? extension.Argument("Path"))))
        {
            yield return binding;
        }
    }

    /// <summary>Whether a binding's path names anything: an empty one, and <c>.</c>, are the data itself.</summary>
    private static bool IsAPath(string? path) => path is not null && CompiledPaths.Unquoted(path) is not ("" or ".");

    private static string? Why(string kind, string text, XElement element) => kind switch
    {
        "ReflectionBinding" =>
            $"{text} is a reflection binding, so the XAML compiler does not check its path: a wrong one builds, and shows "
            + "only as a warning in the log of a running application. Write a {Binding} against an x:DataType.",
        "Binding" when Bindings.CompileBindingsOff(element) is { } off =>
            $"x:CompileBindings is False at line {ThemeReader.LineOf(off)}, so the XAML compiler does not check the path of "
            + $"{text}: a wrong one builds, and shows only as a warning in the log of a running application. Remove the "
            + "directive, or set it to True nearer the binding, and give the binding an x:DataType.",
        _ => null,
    };
}
