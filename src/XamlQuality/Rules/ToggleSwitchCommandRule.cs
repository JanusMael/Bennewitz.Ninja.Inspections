using System.Xml.Linq;

namespace Bennewitz.Ninja.XamlQuality.Rules;

/// <summary>
/// No <c>ToggleSwitch</c> runs a <c>Command</c>, which dragging its knob skips.
/// </summary>
/// <remarks>
/// <para>
/// ⭐ <b>Dragging the knob changes the switch without a click.</b> Avalonia's <c>ToggleSwitch</c> sets its
/// <c>IsChecked</c> when the drag ends, and a <c>Command</c> runs only on a click, so the switch shows a state its
/// command never applied. Measured on 12.1.3 under Simple and Semi: a drag checked the switch and ran no command, and a
/// click ran it. UI Automation's <c>Toggle</c> clicks, so a test that toggles the switch passes either way.
/// </para>
/// <para>
/// ⭐ <b>Every one is reported, one whose <c>IsChecked</c> is bound two-way included.</b> Either its command does
/// something the bound property does not, which a drag skips, or it does nothing more and can go.
/// </para>
/// <para>
/// ⚠ <b>A style or theme that gives the command is reported where its setter is.</b> That is a style whose selector
/// names the switch, a <c>ControlTheme</c> for it, or a style nested in one. A style that reaches a switch only through
/// a base type, as <c>:is(Button)</c> does, may be written for other buttons, and is named in <c>Skipped</c>.
/// </para>
/// <para>
/// ⛔ <b>Only Avalonia's markup.</b> Another framework's switch may not drag so. A command set in code is not seen, nor a subclass of the switch, whose name is passed to
/// <see cref="ToggleSwitchCommandRule(IEnumerable{string})"/>.
/// </para>
/// </remarks>
public sealed class ToggleSwitchCommandRule : IXamlRule
{
    private const string Switch = "ToggleSwitch";

    /// <summary>The types a <c>Command</c> on a switch may be written after: the switch's own, and the bases that hold it.</summary>
    private static readonly string[] Bases =
    [
        "ToggleButton", "Button", "ContentControl", "TemplatedControl", "Control", "InputElement", "Interactive",
        "Layoutable", "Visual", "StyledElement",
    ];

    private readonly HashSet<string> _elements;

    /// <summary>Covers Avalonia's <c>ToggleSwitch</c>.</summary>
    public ToggleSwitchCommandRule()
        : this([])
    {
    }

    /// <summary>Covers Avalonia's <c>ToggleSwitch</c> and <paramref name="additionalElements"/>.</summary>
    /// <param name="additionalElements">Element local names of the consumer's own subclasses of the switch.</param>
    public ToggleSwitchCommandRule(IEnumerable<string> additionalElements)
    {
        ArgumentNullException.ThrowIfNull(additionalElements);
        _elements = new HashSet<string>(additionalElements, StringComparer.Ordinal) { Switch };
    }

    /// <inheritdoc />
    public string Id => "BNXQ1013";

    /// <inheritdoc />
    public string Summary => "No ToggleSwitch runs a Command, which dragging its knob skips.";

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
                if (_elements.Contains(element.Name.LocalName))
                {
                    inspected++;
                    if (HasCommand(element))
                    {
                        findings.Add(Finding(file, element, $"This {element.Name.LocalName}{Named(element)} has a Command"));
                    }

                    continue;
                }

                if (!GivesACommand(element, file)
                    || element.Ancestors().FirstOrDefault(ancestor => ancestor.Name.LocalName is "Style" or "ControlTheme") is not { } style)
                {
                    continue;
                }

                if (_elements.FirstOrDefault(type => Reaches(style, type, [type])) is { } reached)
                {
                    inspected++;
                    findings.Add(Finding(file, element, $"This {style.Name.LocalName} gives every {reached} it reaches a Command"));
                }
                else if (Reaches(style, Switch, [Switch, .. Bases]))
                {
                    skipped.Add(new XamlSkip(
                        $"Style {style.Attribute("Selector")?.Value}",
                        $"It gives a Command to every control it reaches, a {Switch} among them, and markup cannot say "
                        + "whether the application shows one there.",
                        file.RelativePath,
                        ThemeReader.LineOf(element)));
                }
            }
        }

        return new XamlRuleResult(findings, inspected) { Skipped = skipped };
    }

    private XamlFinding Finding(XamlFile file, XElement element, string what) =>
        new(
            Id,
            file.Path,
            file.RelativePath,
            ThemeReader.LineOf(element),
            what + ", which runs on a click. Dragging the knob changes IsChecked without one, so the switch then shows a "
            + "state the command never applied. Bind IsChecked two-way and do the work where the bound property changes, "
            + "or take the command away if the bound property already does it.");

    /// <summary>Whether a switch sets its <c>Command</c>, alone or after its type or a base, as an attribute or an element.</summary>
    private static bool HasCommand(XElement element)
    {
        if (element.Attributes().FirstOrDefault(attribute =>
                attribute.Name.Namespace == XNamespace.None && IsCommand(attribute.Name.LocalName, element)) is { } attribute)
        {
            return !ThemeReader.IsNull(attribute.Value);
        }

        return element.Elements().Any(child =>
            child.Name.LocalName.Contains('.', StringComparison.Ordinal)
            && IsCommand(child.Name.LocalName, element)
            && !child.Elements().Any(value => value.Name.LocalName is "Null" or "NullExtension"));
    }

    private static bool IsCommand(string written, XElement element)
    {
        int dot = written.LastIndexOf('.');
        return ResourceScope.PropertyName(written) == "Command"
               && (dot < 0
                   || written[..dot] == element.Name.LocalName
                   || written[..dot] == Switch
                   || Bases.Contains(written[..dot], StringComparer.Ordinal));
    }

    private static bool GivesACommand(XElement setter, XamlFile file) =>
        ThemeReader.SetsProperty(setter, "Command")
        && ThemeReader.ValueOf(setter, file) is var value
        && !(value.Text is { } text && ThemeReader.IsNull(text))
        && value.Element?.Name.LocalName is not ("Null" or "NullExtension");

    private static bool Reaches(XElement style, string type, string[] chain)
    {
        if (style.Attribute("Selector")?.Value is not { } selector)
        {
            return string.Equals(ControlThemes.TargetTypeOf(style), type, StringComparison.Ordinal);
        }

        return selector.TrimStart().StartsWith('^')
               && !StyleSelectors.ReachesIntoATemplate(style)
               && style.Ancestors().FirstOrDefault(ancestor => ancestor.Name.LocalName == "ControlTheme") is { } theme
            ? string.Equals(ControlThemes.TargetTypeOf(theme), type, StringComparison.Ordinal)
            : StyleSelectors.Picks(style, type, chain) != Pick.No;
    }

    private static string Named(XElement element) =>
        element.Attributes().FirstOrDefault(attribute => attribute.Name.LocalName == "Name")?.Value is { Length: > 0 } name
            ? $" ({name})"
            : string.Empty;
}
