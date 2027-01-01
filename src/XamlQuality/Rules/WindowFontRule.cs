using System.Xml.Linq;

namespace Bennewitz.Ninja.XamlQuality.Rules;

/// <summary>
/// An application whose windows set a <c>FontFamily</c> redefines the theme's own font key as well, which is what its flyouts,
/// context menus and tooltips are drawn in.
/// </summary>
/// <remarks>
/// <para>
/// ⭐ <b>A popup's root has a font of its own, from its theme.</b> <c>PopupRoot</c> and <c>OverlayPopupHost</c> each set
/// <c>FontFamily</c> to a resource of the theme, as <c>Window</c> does, and what they hold inherits that and not the window's.
/// Measured on Avalonia 12.1.6 and 12.2.2 under Fluent, Simple and Semi: a flyout, a context menu and a tooltip kept the
/// theme's font, and with the theme's key redefined took the window's.
/// </para>
/// <para>
/// ⚠ <b>Two keys.</b> <c>ContentControlThemeFontFamily</c> under Fluent and Simple, <c>DefaultFontFamily</c> under Semi, each
/// asked for where the scan shows which theme reaches the window, and either one where it does not. A definition anywhere in
/// the scan answers it. A window that takes its font from one of those keys is left out.
/// </para>
/// <para>
/// ⚠ <b>What may give popups the font another way is named in <c>Skipped</c></b>: a style that sets a popup's own, and a scan
/// with no <c>Application</c>, whose resources are elsewhere. A key redefined in code is not seen.
/// </para>
/// <para>
/// ⛔ <b>Only a window's.</b> A font set on a view inside one does not reach its popups either, and is often meant for that
/// view alone. WPF's and MAUI's markup is left out.
/// </para>
/// </remarks>
public sealed class WindowFontRule : IXamlRule
{
    private const string Property = "FontFamily";

    private const string FluentKey = "ContentControlThemeFontFamily";

    private const string SemiKey = "DefaultFontFamily";

    /// <summary>What a style names to give a popup a font of its own.</summary>
    private static readonly HashSet<string> Popups = new(StringComparer.Ordinal)
    {
        "PopupRoot", "OverlayPopupHost", "FlyoutPresenter", "MenuFlyoutPresenter", "ContextMenu", "ToolTip",
        ":is(PopupRoot)", ":is(OverlayPopupHost)", ":is(TopLevel)", ":is(ContentControl)", ":is(TemplatedControl)", ":is(Control)",
    };

    /// <inheritdoc />
    public string Id => "BNXQ1025";

    /// <inheritdoc />
    public string Summary => "An application whose windows set a FontFamily redefines the theme's font key, which its flyouts, menus and tooltips take.";

    /// <inheritdoc />
    public XamlRuleResult Analyze(XamlScanContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        ResourceScope scope = new(context);
        List<XamlFile> files = [.. context.ParsedFiles.Where(Owner.IsAvaloniaMarkup)];
        (XamlFile File, XElement Setter)? popups = files
            .SelectMany(file => file.Document!.Descendants().Where(IsFontSetter).Select(setter => (file, setter)))
            .Where(entry => StyleSelectors.SubjectsOf(StyleOf(entry.setter)!).Any(Popups.Contains))
            .Select(entry => ((XamlFile, XElement)?)entry)
            .FirstOrDefault();
        List<XamlFinding> findings = [];
        List<XamlSkip> skipped = [];
        int inspected = 0;

        foreach (XamlFile file in files)
        {
            foreach ((XElement at, string subject, string? font) in file.Document!.Descendants().SelectMany(element => FontsGivenBy(element, file)))
            {
                if (font is not null && ResourceScope.ReferencedKey(font) is FluentKey or SemiKey)
                {
                    continue;
                }

                string[] keys = scope.ThemeReaching(at) switch
                {
                    AvaloniaTheme.Semi => [SemiKey],
                    AvaloniaTheme.Fluent or AvaloniaTheme.Simple => [FluentKey],
                    _ => [FluentKey, SemiKey],
                };
                bool answered = keys.Any(key => scope.DefinitionsOf(key).Count > 0);
                string? undecided = answered ? null
                    : popups is var (home, setter) ? $"and the style at {home.RelativePath}:{ThemeReader.LineOf(setter)} gives some popups one of their own"
                    : scope.Applications.Count == 0 ? "and the scan holds no Application, whose resources may redefine the theme's font key"
                    : null;
                if (undecided is not null)
                {
                    skipped.Add(new XamlSkip(subject, $"It sets a FontFamily, which its flyouts, context menus and tooltips do not take, {undecided}.", file.RelativePath, ThemeReader.LineOf(at)));
                    continue;
                }

                inspected++;
                if (!answered)
                {
                    string asked = keys is [var only] ? only : $"{FluentKey}, or under Semi {SemiKey},";
                    findings.Add(new XamlFinding(
                        Id,
                        file.Path,
                        file.RelativePath,
                        ThemeReader.LineOf(at),
                        $"{subject} sets a FontFamily, which its flyouts, context menus and tooltips do not take: each is in a root of its own, whose theme gives it "
                        + $"the theme's font. Define {asked} as that font in the application's resources, which the window takes too."));
                }
            }
        }

        return new XamlRuleResult(findings, inspected) { Skipped = skipped };
    }

    /// <summary>The font an element gives a window: its own where it is one, or the one it sets as a setter of a style for one.</summary>
    private static IEnumerable<(XElement At, string Subject, string? Font)> FontsGivenBy(XElement element, XamlFile file)
    {
        if (IsFontSetter(element))
        {
            XElement style = StyleOf(element)!;
            if (style.Name.LocalName == "Style" && StyleSelectors.SubjectsOf(style).Any(type => IsWindow(type.StartsWith(":is(", StringComparison.Ordinal) ? type[4..^1] : type)))
            {
                yield return (element, $"The style for {style.Attribute("Selector")?.Value.Trim()}", ThemeReader.ValueOf(element, file).Text);
            }

            yield break;
        }

        // A type of the consumer's own is a window where its name says so and it is a file's root, and not a control that is called one.
        if (element.Name.LocalName != "Window" && !(element.Parent is null && IsWindow(element.Name.LocalName)))
        {
            yield break;
        }

        if (element.Attributes().FirstOrDefault(attribute => attribute.Name.Namespace == XNamespace.None && ResourceScope.PropertyName(attribute.Name.LocalName) == Property) is { } written)
        {
            yield return (element, $"This {element.Name.LocalName}", written.Value);
        }
        else if (element.Elements().FirstOrDefault(child => child.Name.LocalName.EndsWith("." + Property, StringComparison.Ordinal)) is { } given)
        {
            yield return (given, $"This {element.Name.LocalName}", given.HasElements ? null : given.Value);
        }
    }

    private static bool IsWindow(string type) => type.EndsWith("Window", StringComparison.Ordinal);

    private static bool IsFontSetter(XElement element) =>
        ResourceScope.SetterProperty(element) is { } property && ResourceScope.PropertyName(property) == Property && StyleOf(element) is not null;

    private static XElement? StyleOf(XElement setter) => setter.Ancestors().FirstOrDefault(ancestor => ancestor.Name.LocalName is "Style" or "ControlTheme");
}
