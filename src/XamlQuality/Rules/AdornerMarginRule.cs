using System.Globalization;
using System.Xml.Linq;

namespace Bennewitz.Ninja.XamlQuality.Rules;

/// <summary>
/// No adorner's root reaches past the control it adorns by a negative left or top margin.
/// </summary>
/// <remarks>
/// <para>
/// ⭐ <b>Avalonia works out an adorner's clip around the control and applies it around the adorner.</b> A root with
/// <c>Margin="-4"</c> is placed 4 px up and to the left of the control, and takes the clip with it, so the ring loses
/// 4 px of its right and bottom wherever an ancestor that clips ends near the control. Measured on 12.1.3, in an ancestor
/// that leaves the whole ring room: with the margin on the root only the left and top edges were drawn, and with the same
/// margin on a child of a <c>Panel</c> root, all four were.
/// </para>
/// <para>
/// ⚠ <b>Only the left and the top move the root, and only outwards do they cut it.</b> A root whose margin is
/// <c>0,0,-4,-4</c>, or a positive one, was measured drawn whole, so neither is reported. Nor is a root that sets
/// <c>AdornerLayer.IsClipEnabled</c> to <c>False</c>, which has no such clip.
/// </para>
/// <para>
/// ⚠ <b>And only a root that stretches reaches the edge that is cut.</b> A badge aligned to a corner was measured drawn whole
/// with the margin that moves it over the corner. So a root with an alignment or a size of its own along the way its margin
/// moves it is named in <c>Skipped</c>.
/// </para>
/// <para>
/// ⚠ <b>Every adorner markup writes.</b> The root of a <c>FocusAdornerTemplate</c>, of a <c>Template</c> given to
/// <c>FocusAdorner</c>, <c>DefaultFocusAdorner</c> or <c>AdornerLayer.Adorner</c>, and the control written in an
/// <c>AdornerLayer.Adorner</c> element. A margin that is a resource or a binding is named in <c>Skipped</c>.
/// </para>
/// <para>
/// ⛔ <b>Only the margin the root itself is written with.</b> One its theme, or a style, gives it is not followed, nor an
/// adorner built in code.
/// </para>
/// </remarks>
public sealed class AdornerMarginRule : IXamlRule
{
    private static readonly string[] AdornerProperties = ["FocusAdorner", "DefaultFocusAdorner", "Adorner"];

    /// <inheritdoc />
    public string Id => "BNXQ1016";

    /// <inheritdoc />
    public string Summary => "No adorner's root has a negative left or top margin, which cuts its right and bottom short.";

    /// <inheritdoc />
    public XamlRuleResult Analyze(XamlScanContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        List<XamlFinding> findings = [];
        List<XamlSkip> skipped = [];
        int inspected = 0;

        foreach (XamlFile file in context.ParsedFiles)
        {
            foreach (XElement root in file.Document!.Descendants().Where(IsAdornerRoot))
            {
                string? margin = Written(root, "Margin");
                string? clip = Written(root, "IsClipEnabled");
                if (margin is null || string.Equals(clip, "False", StringComparison.OrdinalIgnoreCase))
                {
                    inspected++;
                    continue;
                }

                if (LeftAndTop(margin) is not var (left, top))
                {
                    skipped.Add(new XamlSkip(
                        $"{root.Name.LocalName} in an adorner",
                        $"Its Margin is {margin}, which markup does not evaluate.",
                        file.RelativePath,
                        ThemeReader.LineOf(root)));
                    continue;
                }

                bool right = left < 0 && Stretches(root, "Horizontal", "Width");
                bool bottom = top < 0 && Stretches(root, "Vertical", "Height");
                if (!right && !bottom && (left < 0 || top < 0))
                {
                    skipped.Add(new XamlSkip(
                        $"{root.Name.LocalName} in an adorner",
                        $"Its Margin is {margin}, which moves the clip Avalonia gives it, and whether one aligned or sized as it is reaches "
                        + "the edge that cuts is not decided from markup.",
                        file.RelativePath,
                        ThemeReader.LineOf(root)));
                    continue;
                }

                inspected++;
                if (left >= 0 && top >= 0)
                {
                    continue;
                }

                string cut = string.Join(" and ", new[]
                {
                    right ? $"{Pixels(left)} px of its right" : null,
                    bottom ? $"{Pixels(top)} px of its bottom" : null,
                }.OfType<string>());
                findings.Add(new XamlFinding(
                    Id,
                    file.Path,
                    file.RelativePath,
                    ThemeReader.LineOf(root),
                    $"This adorner's root, a {root.Name.LocalName}, has the Margin {margin}, which moves the clip Avalonia gives it "
                    + $"too, so it loses {cut} wherever an ancestor that clips ends near the control. Make the root a Panel "
                    + "with no margin, and put the margin on a child of it."));
            }
        }

        return new XamlRuleResult(findings, inspected) { Skipped = skipped };
    }

    /// <summary>Whether a root fills what it is given along an axis: it sets no alignment there but <c>Stretch</c>, and no size.</summary>
    private static bool Stretches(XElement root, string axis, string size) =>
        Written(root, axis + "Alignment") is null or "Stretch" && Written(root, size) is null && Written(root, "Max" + size) is null;

    private static bool IsAdornerRoot(XElement element)
    {
        if (element.Name.LocalName.Contains('.', StringComparison.Ordinal) || element.Parent is not { } parent)
        {
            return false;
        }

        string holder = parent.Name.LocalName;
        return holder switch
        {
            "FocusAdornerTemplate" => true,
            "AdornerLayer.Adorner" => element.Name.LocalName is not ("Null" or "StaticResource" or "DynamicResource"),
            "Template" => parent.Parent is { } given && GivesAnAdorner(given),
            _ => false,
        };
    }

    /// <summary>Whether an element that holds a template gives it to an adorner property: a setter, its value's element, or a property element.</summary>
    private static bool GivesAnAdorner(XElement holder)
    {
        XElement? setter = holder.Name.LocalName == "Setter" ? holder
            : holder.Name.LocalName == "Setter.Value" ? holder.Parent
            : null;
        string? property = setter is null
            ? holder.Name.LocalName.Contains('.', StringComparison.Ordinal) ? holder.Name.LocalName : null
            : ResourceScope.SetterProperty(setter);
        return property is not null && AdornerProperties.Contains(ResourceScope.PropertyName(property), StringComparer.Ordinal);
    }

    /// <summary>A property's value on an element, alone or after an owner, as an attribute or a property element's text.</summary>
    private static string? Written(XElement element, string property) =>
        element.Attributes()
            .FirstOrDefault(attribute => attribute.Name.Namespace == XNamespace.None
                                         && ResourceScope.PropertyName(attribute.Name.LocalName) == property)?.Value.Trim()
        ?? element.Elements()
            .FirstOrDefault(child => child.Name.LocalName.EndsWith("." + property, StringComparison.Ordinal)) switch
            {
                null => null,
                { } child when child.Elements().FirstOrDefault(value => value.Name.LocalName != "Thickness") is { } other => $"<{other.Name.LocalName}>",
                { } child => child.Value.Trim(),
            };

    /// <summary>The left and top of a thickness of one, two or four numbers; <c>null</c> when it is written otherwise.</summary>
    private static (double Left, double Top)? LeftAndTop(string margin)
    {
        string[] parts = margin.Split([' ', ',', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
        double[] numbers = new double[parts.Length];
        for (int index = 0; index < parts.Length; index++)
        {
            if (!double.TryParse(parts[index], NumberStyles.Float, CultureInfo.InvariantCulture, out numbers[index]))
            {
                return null;
            }
        }

        return numbers.Length switch
        {
            1 => (numbers[0], numbers[0]),
            2 or 4 => (numbers[0], numbers[1]),
            _ => null,
        };
    }

    private static string Pixels(double margin) => (-margin).ToString("0.##", CultureInfo.InvariantCulture);
}
