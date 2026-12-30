using System.Xml.Linq;

namespace Bennewitz.Ninja.XamlQuality.Rules;

/// <summary>
/// Every tooltip placed above or below its control sets its vertical offset.
/// </summary>
/// <remarks>
/// <para>
/// ⭐ <b>A tooltip's offset is made for the pointer, and stays when the tooltip is placed elsewhere.</b> Avalonia's
/// <c>ToolTip.VerticalOffset</c> is 20 unless set, which keeps a tip at the pointer clear of it. A tip placed above its
/// control is moved down by the same 20, over the control. One placed below is moved away from it, until the window's lower
/// edge turns the tip up: the offset keeps its sign, and the tip lies over the control. Measured on 12.1.6 and 12.2.2, in the
/// middle of a window and at each of its edges: placed above, 20 px of the control were covered everywhere but at the upper
/// edge, which turns the tip down; placed below, at the lower edge alone; and with an offset of 0, nowhere.
/// </para>
/// <para>
/// ⚠ <b>Six placements.</b> <c>Top</c> and <c>Bottom</c>, and each one's two aligned to an edge. A tip placed to a side was
/// measured clear of the control with the offset and without, and <c>Center</c> and <c>AnchorAndGravity</c> cover it either
/// way, so none of those is reported.
/// </para>
/// <para>
/// ⚠ <b>Any offset the placement is given with answers it</b>, whatever it is: on the same element, or in the same style. The
/// offset is not inherited, so one on a parent does not count. A placement whose offset another style in the scan may give is
/// named in <c>Skipped</c>, and so is one markup does not evaluate. A style that names another type, or that a neighbour in
/// the same file holds in its own <c>Styles</c>, gives the control nothing.
/// </para>
/// <para>
/// ⛔ <b>Only markup.</b> A placement, or an offset, set in code is not seen. WPF's and MAUI's markup is left out: their
/// tooltips have no such default.
/// </para>
/// </remarks>
public sealed class TooltipOffsetRule : IXamlRule
{
    private const string Placement = "ToolTip.Placement";
    private const string Offset = "ToolTip.VerticalOffset";

    private static readonly HashSet<string> Above = new(StringComparer.OrdinalIgnoreCase) { "Top", "TopEdgeAlignedLeft", "TopEdgeAlignedRight" };

    private static readonly HashSet<string> Below = new(StringComparer.OrdinalIgnoreCase) { "Bottom", "BottomEdgeAlignedLeft", "BottomEdgeAlignedRight" };

    private static readonly HashSet<string> Others = new(StringComparer.OrdinalIgnoreCase)
    {
        "Pointer", "Left", "Right", "Center", "AnchorAndGravity", "Custom",
        "LeftEdgeAlignedTop", "LeftEdgeAlignedBottom", "RightEdgeAlignedTop", "RightEdgeAlignedBottom",
    };

    /// <summary>The framework's types a style may name to reach a control of a type derived from them.</summary>
    private static readonly string[] Bases =
    [
        "ToggleButton", "Button", "SelectingItemsControl", "ItemsControl", "HeaderedContentControl", "ContentControl",
        "TextBlock", "Border", "Decorator", "Panel", "TemplatedControl", "Control", "InputElement", "Interactive",
        "Layoutable", "Visual", "StyledElement",
    ];

    /// <inheritdoc />
    public string Id => "BNXQ1023";

    /// <inheritdoc />
    public string Summary => "Every tooltip placed above or below its control sets its VerticalOffset, whose default covers the control.";

    /// <inheritdoc />
    public XamlRuleResult Analyze(XamlScanContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        List<XamlFile> files = [.. context.ParsedFiles.Where(Owner.IsAvaloniaMarkup)];
        List<(XamlFile File, XElement Style)> offsets =
            [.. files.SelectMany(file => file.Document!.Descendants().Where(element => Sets(element, Offset)).Select(StyleOf).OfType<XElement>().Distinct().Select(style => (file, style)))];
        List<XamlFinding> findings = [];
        List<XamlSkip> skipped = [];
        int inspected = 0;

        foreach (XamlFile file in files)
        {
            foreach (XElement element in file.Document!.Descendants())
            {
                XElement? style = Sets(element, Placement) ? StyleOf(element) : null;
                if ((style is null ? Written(element, Placement) : TextOf(ThemeReader.ValueOf(element, file))) is not { } placement)
                {
                    continue;
                }

                string subject = style is null ? element.Name.LocalName : $"{style.Name.LocalName} {style.Attribute("Selector")?.Value ?? style.Attribute("TargetType")?.Value}".TrimEnd();
                bool answered = style is null ? Written(element, Offset) is not null : offsets.Any(other => other.Style == style);
                bool above = Above.Contains(placement);
                if (answered || Others.Contains(placement))
                {
                    inspected++;
                    continue;
                }

                if (!above && !Below.Contains(placement))
                {
                    skipped.Add(new XamlSkip(
                        subject,
                        $"Its ToolTip.Placement is {placement}, which markup does not evaluate, and it sets no ToolTip.VerticalOffset.",
                        file.RelativePath,
                        ThemeReader.LineOf(element)));
                    continue;
                }

                if (offsets.Where(other => style is not null ? MayShare(style, other.Style) : MayReach(other.Style, element)).Select(other => ((XamlFile File, XElement Style)?)other).FirstOrDefault() is { } given)
                {
                    skipped.Add(new XamlSkip(
                        subject,
                        $"It places a tooltip {placement} with no ToolTip.VerticalOffset, and a {given.Style.Name.LocalName} at "
                        + $"{given.File.RelativePath}:{ThemeReader.LineOf(given.Style)} gives one to some controls, which markup cannot say include "
                        + (style is null ? "this one." : "those it reaches."),
                        file.RelativePath,
                        ThemeReader.LineOf(element)));
                    continue;
                }

                inspected++;
                findings.Add(new XamlFinding(
                    Id,
                    file.Path,
                    file.RelativePath,
                    ThemeReader.LineOf(element),
                    $"This {subject} places its tooltip {placement} and sets no ToolTip.VerticalOffset, whose default of 20 is made for a tip "
                    + "at the pointer. "
                    + (above
                        ? "It moves this one down, over the control."
                        : "Where the window's lower edge turns the tip up, it moves it down again, over the control.")
                    + " Set ToolTip.VerticalOffset=\"0\"."));
            }
        }

        return new XamlRuleResult(findings, inspected) { Skipped = skipped };
    }

    /// <summary>Whether a style or theme that gives an offset may reach an element: its selector or its target names the element's type or a base.</summary>
    private static bool MayReach(XElement style, XElement element)
    {
        if (IsHeldBeside(style, element))
        {
            return false;
        }

        // A type of the consumer's own may derive from anything, and may borrow a base's style key.
        if (Owner.ClrOf(element.Name.Namespace) is not null)
        {
            return true;
        }

        string type = element.Name.LocalName;
        string[] chain = [type, .. Bases];
        return style.Attribute("Selector")?.Value is not { } selector
            ? chain.Contains(ControlThemes.TargetTypeOf(style), StringComparer.Ordinal)
            : selector.TrimStart().StartsWith('^') && style.Ancestors().FirstOrDefault(ancestor => ancestor.Name.LocalName == "ControlTheme") is { } theme
                ? chain.Contains(ControlThemes.TargetTypeOf(theme), StringComparer.Ordinal)
                : StyleSelectors.Picks(style, type, chain) != Pick.No;
    }

    /// <summary>
    /// Whether a style is in the <c>Styles</c> of an element of the same file that does not hold <paramref name="element"/>,
    /// which it then never reaches. What a template or a resource holds is shown elsewhere, so nothing is said of that.
    /// </summary>
    private static bool IsHeldBeside(XElement style, XElement element) =>
        style.Document == element.Document
        && style.Ancestors().FirstOrDefault(ancestor => ancestor.Name.LocalName.EndsWith(".Styles", StringComparison.Ordinal))?.Parent is { } holder
        && !element.AncestorsAndSelf().Contains(holder)
        && !element.Ancestors().Any(ancestor => ancestor.Name.LocalName.EndsWith("Template", StringComparison.Ordinal)
                                                || ancestor.Name.LocalName.EndsWith("Resources", StringComparison.Ordinal)
                                                || ancestor.Name.LocalName == "ResourceDictionary");

    /// <summary>
    /// Whether two styles may pick one control: not where each names its types outright and they name none in common. A
    /// theme's is given to types derived from its own, and <c>:is()</c> picks them, so either may.
    /// </summary>
    private static bool MayShare(XElement one, XElement other)
    {
        if (one.AncestorsAndSelf().Concat(other.AncestorsAndSelf()).Any(holder => holder.Name.LocalName == "ControlTheme"))
        {
            return true;
        }

        IReadOnlyList<string> first = StyleSelectors.SubjectsOf(one);
        IReadOnlyList<string> second = StyleSelectors.SubjectsOf(other);
        return first.Count == 0 || second.Count == 0 || first.Concat(second).Any(type => type.StartsWith(':'))
               || first.Intersect(second, StringComparer.Ordinal).Any();
    }

    private static XElement? StyleOf(XElement setter) =>
        setter.Ancestors().FirstOrDefault(ancestor => ancestor.Name.LocalName is "Style" or "ControlTheme");

    /// <summary>Whether an element is a setter of Avalonia's <paramref name="property"/>, its owner written with a prefix or without.</summary>
    private static bool Sets(XElement element, string property)
    {
        if (ResourceScope.SetterProperty(element) is not { } written)
        {
            return false;
        }

        int prefix = written.IndexOfAny([':', '|']);
        return written[(prefix + 1)..] == property && (prefix < 0 || IsAvalonias(element.GetNamespaceOfPrefix(written[..prefix])));
    }

    /// <summary>
    /// What an element writes for Avalonia's attached <paramref name="property"/>, as an attribute or a property element;
    /// <c>null</c> when it writes none.
    /// </summary>
    private static string? Written(XElement element, string property) =>
        element.Attributes()
            .FirstOrDefault(attribute => attribute.Name.LocalName == property
                                         && (attribute.Name.Namespace == XNamespace.None || IsAvalonias(attribute.Name.Namespace)))?.Value.Trim()
        ?? (element.Elements().FirstOrDefault(child => child.Name.LocalName == property && IsAvalonias(child.Name.Namespace)) is { } given
            ? given.Elements().FirstOrDefault() is { } value ? $"<{value.Name.LocalName}>" : given.Value.Trim()
            : null);

    private static string TextOf(Setting setting) => setting.Text?.Trim() ?? $"<{setting.Element?.Name.LocalName}>";

    private static bool IsAvalonias(XNamespace? xmlNamespace) =>
        xmlNamespace?.NamespaceName == Owner.AvaloniaUri || Owner.ClrOf(xmlNamespace) == "Avalonia.Controls";
}
