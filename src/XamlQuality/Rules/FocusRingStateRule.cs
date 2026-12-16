using System.Xml.Linq;

namespace Bennewitz.Ninja.XamlQuality.Rules;

/// <summary>
/// No style changes a control's <c>FocusAdorner</c> by a state that can change while the control has focus.
/// </summary>
/// <remarks>
/// <para>
/// ⭐ <b>Avalonia builds a focus ring once, when keyboard focus arrives.</b> A setter that gives the control another
/// <c>FocusAdorner</c> under <c>:checked</c> or <c>:selected</c> changes the ring built the next time, never the one on
/// screen, so a toggle checked by the Space key goes on wearing its unchecked ring. Measured on 12.1.3: a ring given
/// under <c>:checked</c>, or under a class, was not put on a focused toggle that took the state.
/// </para>
/// <para>
/// ⚠ <b>The states focus itself brings are not reported.</b> <c>:focus</c>, <c>:focus-visible</c> and
/// <c>:focus-within</c> hold by the time the ring is built, and each was measured giving its ring. Nor is
/// <c>:disabled</c>, under which a control has no focus, a place among siblings, or <c>:horizontal</c> and <c>:vertical</c>.
/// </para>
/// <para>
/// ⚠ <b>A class is reported where markup switches it.</b> A class written once on a control picks one ring for good,
/// which is right. One that a <c>Classes.name</c> binding in the scan sets is a state like any other. A class only code
/// switches is not seen.
/// </para>
/// <para>
/// ⚠ <b>A state that gives the same ring is the fix, not the defect.</b> Where a theme outside the scan varies a ring by
/// state, the way to one ring is to set it both plainly and under that state. So a setter that names the resource a
/// plain style for the same controls names is silent. Plain is the type alone, or with a state focus brings: one for a class,
/// or for <c>:disabled</c>, leaves the ring a control has when focus arrives as it was, and was measured doing so. And it
/// must reach what the state's does: from the same element's styles or one around it, or the same theme.
/// </para>
/// <para>
/// ⛔ <b>Only markup in the scan.</b> A ring a framework theme varies, as Semi's <c>ToggleButton</c>'s does, is not seen.
/// </para>
/// </remarks>
public sealed class FocusRingStateRule : IXamlRule
{
    private const string Property = "FocusAdorner";

    /// <summary>The pseudo-classes that do not change while a control keeps focus, or under which it has none.</summary>
    private static readonly HashSet<string> Steady = new(StringComparer.Ordinal)
    {
        "focus", "focus-visible", "focus-within", "disabled", "nth-child", "nth-last-child", "horizontal", "vertical",
    };

    /// <inheritdoc />
    public string Id => "BNXQ1015";

    /// <inheritdoc />
    public string Summary => "No style changes a FocusAdorner by a state that can change while the control has focus.";

    /// <inheritdoc />
    public XamlRuleResult Analyze(XamlScanContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        HashSet<string> switched = new(context.ParsedFiles.SelectMany(file => file.Document!.Descendants()).SelectMany(SwitchedClasses), StringComparer.Ordinal);
        List<(XamlFile File, XElement Setter, XElement Style, string? Condition)> setters = [];
        foreach (XamlFile file in context.ParsedFiles)
        {
            foreach (XElement setter in file.Document!.Descendants().Where(element => ThemeReader.SetsProperty(element, Property)))
            {
                if (setter.Parent is { Name.LocalName: "Style" or "ControlTheme" } style)
                {
                    setters.Add((file, setter, style, StyleSelectors.ConditionsOf(style).FirstOrDefault(condition => Changes(condition, switched))));
                }
            }
        }

        List<(string Subject, string Ring, XamlFile File, XElement Style)> plain =
        [
            .. setters.SelectMany(entry => RingOf(entry.Setter, entry.File) is { } ring
                ? StyleSelectors.FocusedSubjectsOf(entry.Style).Select(subject => (subject, ring, entry.File, entry.Style))
                : []),
        ];

        List<XamlFinding> findings = [];
        foreach ((XamlFile file, XElement setter, XElement style, string? condition) in setters)
        {
            if (condition is null
                || (RingOf(setter, file) is { } ring
                    && StyleSelectors.SubjectsOf(style) is { Count: > 0 } subjects
                    && subjects.All(subject => plain.Any(given => given.Subject == subject && given.Ring == ring && Reaches(given.File, given.Style, file, style)))))
            {
                continue;
            }

            findings.Add(new XamlFinding(
                Id,
                file.Path,
                file.RelativePath,
                ThemeReader.LineOf(setter),
                $"This style sets FocusAdorner under {condition}. Avalonia builds the ring once, when keyboard focus arrives, so "
                + $"a control that enters or leaves {condition} while it has focus keeps the ring it had. Give the control one "
                + "FocusAdorner, and have the ring read what varies from AdornerLayer.AdornedElement."));
        }

        return new XamlRuleResult(findings, setters.Count);
    }

    /// <summary>Whether a plain style reaches the controls one under a state does, as far as markup shows it.</summary>
    private static bool Reaches(XamlFile plainFile, XElement plain, XamlFile file, XElement style)
    {
        if (ThemeAround(plain) is { } theme)
        {
            return ThemeAround(style) is not { } own || own == theme || own.Attribute("BasedOn") is not null;
        }

        // A style in another file may be the application's, which reaches every view.
        return plainFile != file
               || plain.Ancestors().FirstOrDefault(ancestor => ancestor.Name.LocalName.EndsWith(".Styles", StringComparison.Ordinal)) is not { Parent: { } holder }
               || style.Ancestors().Contains(holder);

        static XElement? ThemeAround(XElement element) => element.AncestorsAndSelf().FirstOrDefault(ancestor => ancestor.Name.LocalName == "ControlTheme");
    }

    /// <summary>The classes an element's <c>Classes.name</c> attributes switch, by a binding rather than a fixed value.</summary>
    private static IEnumerable<string> SwitchedClasses(XElement element) =>
        element.Attributes()
            .Where(attribute => attribute.Name.Namespace == XNamespace.None
                                && attribute.Name.LocalName.StartsWith("Classes.", StringComparison.Ordinal)
                                && MarkupExtension.Parse(attribute.Value) is not null)
            .Select(attribute => attribute.Name.LocalName["Classes.".Length..]);

    private static bool Changes(string condition, HashSet<string> switched) => condition[0] switch
    {
        ':' => !Steady.Contains(condition[1..]),
        '.' => switched.Contains(condition[1..]),
        _ => true,
    };

    /// <summary>The key of the resource a setter gives the ring from; <c>null</c> when it writes the ring itself.</summary>
    private static string? RingOf(XElement setter, XamlFile file)
    {
        Setting value = ThemeReader.ValueOf(setter, file);
        if (value.Text is not { } text)
        {
            return null;
        }

        return ThemeReader.IsNull(text) ? "{x:Null}"
            : MarkupExtension.Parse(text) is { Name: "StaticResource" or "DynamicResource" } reference
                ? reference.Positional(0) ?? reference.Argument("ResourceKey")
                : null;
    }
}
