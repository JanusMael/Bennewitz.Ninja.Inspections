using System.Globalization;
using System.Xml.Linq;

namespace Bennewitz.Ninja.XamlQuality.Rules;

/// <summary>
/// Every gradient whose points are in pixels and whose transform turns or scales it says where the transform's origin is.
/// </summary>
/// <remarks>
/// <para>
/// ⭐ <b>The points and the origin are measured from two places.</b> Points in pixels are in the drawing's own coordinates. A
/// <c>TransformOrigin</c> left out is relative, <c>0%,0%</c>: the top left corner of the shape being filled. An SVG's
/// <c>gradientTransform</c> turns about 0,0, so a gradient copied from one is drawn in the wrong place, or as one flat colour,
/// in any shape that does not start there. Measured on Avalonia 12.1.6 and 12.2.2: a gradient halved by its transform was
/// drawn at 129 of 255 where the artwork has 191, and with <c>TransformOrigin="0,0"</c> at 193.
/// </para>
/// <para>
/// ⚠ <b>Reported whatever the shape,</b> by the developer's decision of 2027-01-01. In a shape whose corner is at 0,0 the two
/// are alike, and markup seldom shows which shapes a brush fills. A transform that only moves the gradient does the same
/// about any origin, so it is not inspected, and neither are points in percent, which are measured from the shape as the
/// origin is. A point at <c>0,0</c> is in pixels as any other is: a radial gradient about it with <c>matrix(50,0,0,50,100,20)</c>,
/// which is how a drawing program writes one, was measured as one flat colour at 12.2.2 with no origin.
/// </para>
/// <para>
/// ⛔ <b>Only Avalonia's markup.</b> Points or a transform that markup does not evaluate, as a binding, are named in
/// <c>Skipped</c>.
/// </para>
/// </remarks>
public sealed class GradientOriginRule : IXamlRule
{
    private static readonly string[] Points = ["StartPoint", "EndPoint", "Center", "GradientOrigin"];

    /// <inheritdoc />
    public string Id => "BNXQ1026";

    /// <inheritdoc />
    public string Summary => "Every gradient with points in pixels and a Transform sets its TransformOrigin, which is otherwise the filled shape's corner.";

    /// <inheritdoc />
    public XamlRuleResult Analyze(XamlScanContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        List<XamlFinding> findings = [];
        List<XamlSkip> skipped = [];
        int inspected = 0;

        foreach (XamlFile file in context.ParsedFiles.Where(Owner.IsAvaloniaMarkup))
        {
            foreach (XElement brush in file.Document!.Descendants().Where(element => element.Name.LocalName is "LinearGradientBrush" or "RadialGradientBrush" or "ConicGradientBrush"))
            {
                bool? turns = TurnsOrScales(brush);
                bool? pixels = Any(Points.Select(point => Written(brush, point)).OfType<string>().Select(InPixels));
                if (turns is false || pixels is false)
                {
                    continue;
                }

                bool answered = Written(brush, "TransformOrigin") is not null;
                if (!answered && (turns is null || pixels is null))
                {
                    skipped.Add(new XamlSkip(
                        brush.Name.LocalName,
                        $"It sets no TransformOrigin, and its {(turns is null ? "Transform" : "points")} cannot be read from markup, so whether it needs one is not decided.",
                        file.RelativePath,
                        ThemeReader.LineOf(brush)));
                    continue;
                }

                inspected++;
                if (!answered)
                {
                    findings.Add(new XamlFinding(
                        Id,
                        file.Path,
                        file.RelativePath,
                        ThemeReader.LineOf(brush),
                        $"This {brush.Name.LocalName} has its points in pixels and a Transform, and sets no TransformOrigin, so the transform is made about the top left "
                        + "corner of whatever shape it fills, while the points are measured from 0,0. An SVG's gradient turns about 0,0: set TransformOrigin=\"0,0\"."));
                }
            }
        }

        return new XamlRuleResult(findings, inspected) { Skipped = skipped };
    }

    /// <summary>What an element writes for its own property, as an attribute or as a property element's text or element; <c>null</c> where it writes none.</summary>
    private static string? Written(XElement element, string property) =>
        element.Attribute(property)?.Value.Trim()
        ?? element.Attribute($"{element.Name.LocalName}.{property}")?.Value.Trim()
        ?? (Slot(element, property) is { } slot ? slot.Elements().FirstOrDefault() is { } held ? $"{{{held.Name.LocalName}}}" : slot.Value.Trim() : null);

    private static XElement? Slot(XElement element, string property) =>
        element.Elements().FirstOrDefault(child => child.Name.LocalName.EndsWith("." + property, StringComparison.Ordinal));

    /// <summary>Whether a point is in pixels; <c>null</c> where it is no literal.</summary>
    private static bool? InPixels(string point)
    {
        string[] parts = point.Split((char[])[',', ' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
        return parts.Length == 2 && parts.All(part => Number(part.TrimEnd('%')) is not null)
            ? !parts[0].EndsWith('%')
            : null;
    }

    /// <summary>Whether a brush's transform does anything but move it, which is what its origin changes; <c>null</c> where markup does not say.</summary>
    private static bool? TurnsOrScales(XElement brush) =>
        Slot(brush, "Transform") is { } slot && slot.Elements().FirstOrDefault() is { } held ? Of(held)
        : Written(brush, "Transform") is { } written ? OfText(written)
        : false;

    private static bool? Of(XElement transform) => transform.Name.LocalName switch
    {
        "TranslateTransform" => false,
        "RotateTransform" => Differs(transform, ("Angle", 0)),
        "ScaleTransform" => Differs(transform, ("ScaleX", 1), ("ScaleY", 1)),
        "SkewTransform" => Differs(transform, ("AngleX", 0), ("AngleY", 0)),
        "MatrixTransform" => Written(transform, "Matrix") is { } matrix ? OfMatrix(matrix) : false,
        "TransformGroup" => Any((Slot(transform, "Children") ?? transform).Elements().Select(Of)),
        _ => null,
    };

    private static bool? Differs(XElement transform, params (string Property, double Still)[] properties) =>
        Any(properties.Select(property => Written(transform, property.Property) is not { } written ? false : Number(written) is { } value ? value != property.Still : (bool?)null));

    /// <summary>A transform as an attribute writes one: <c>none</c>, or functions one after another.</summary>
    private static bool? OfText(string written)
    {
        if (string.Equals(written, "none", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        List<bool?> functions = [];
        for (string rest = written; rest.Length > 0;)
        {
            int open = rest.IndexOf('(', StringComparison.Ordinal);
            int close = rest.IndexOf(')', StringComparison.Ordinal);
            if (open <= 0 || close < open)
            {
                return null;
            }

            string values = rest[(open + 1)..close];
            functions.Add(rest[..open].Trim().ToLowerInvariant() switch
            {
                "translate" or "translatex" or "translatey" => false,
                "scale" or "scalex" or "scaley" => Any(values.Split(',').Select(value => Number(value) is { } factor ? factor != 1 : (bool?)null)),
                "rotate" or "skew" or "skewx" or "skewy" => Any(values.Split(',').Select(value => Number(value.Trim().TrimEnd([.. "abcdefghijklmnopqrstuvwxyz"])) is { } angle ? angle != 0 : (bool?)null)),
                "matrix" => OfMatrix(values),
                _ => null,
            });
            rest = rest[(close + 1)..].Trim();
        }

        return Any(functions);
    }

    /// <summary>A matrix by its first four values, which turn and scale; the last two move.</summary>
    private static bool? OfMatrix(string written)
    {
        double?[] values = [.. written.Split((char[])[',', ' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries).Select(Number)];
        return string.Equals(written, "Identity", StringComparison.OrdinalIgnoreCase) ? false
            : values.Length < 6 || values.Contains(null) ? null
            : values is not [1d, 0d, 0d, 1d, ..];
    }

    /// <summary>Whether any is so: one that is decides it, and one not known leaves it not known.</summary>
    private static bool? Any(IEnumerable<bool?> answers)
    {
        List<bool?> all = [.. answers];
        return all.Contains(true) ? true : all.Contains(null) ? null : false;
    }

    private static double? Number(string text) =>
        double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double value) ? value : null;
}
