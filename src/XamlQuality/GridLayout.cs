using System.Globalization;
using System.Xml;
using System.Xml.Linq;

namespace Bennewitz.Ninja.XamlQuality;

/// <summary>
/// How markup lays out a <c>Grid</c>: its slots in each direction, and where a child is placed in them.
/// </summary>
/// <remarks>
/// <para>
/// ⭐ <b>Shared because two rules placing one control is how their answers drift.</b> <c>BNXQ1004</c>
/// asks whether a control fits the slots it is placed in, and <c>BNXQ1008</c> whether those slots have
/// any size at all. Both read a grid's definitions and a child's placement here.
/// </para>
/// <para>
/// ⚠ <b>Two spellings, and checking one is how a rule quietly passes.</b> Definitions are written
/// either as the attribute shorthand (<c>RowDefinitions="Auto,0,*"</c>) or as property ELEMENTS
/// (<c>&lt;Grid.RowDefinitions&gt;&lt;RowDefinition Height="0"/&gt;…</c>). The shorthand is more
/// common in hand-written markup, which is exactly why the element form is the one that goes
/// unhandled. Every other property read here, a size, a bound, an index or a span, is read in both
/// spellings too, through <see cref="WrittenOn"/>.
/// </para>
/// <para>
/// ⚠ <b>The shorthand splits at whitespace as well as at commas</b>, as Avalonia's parser does:
/// <c>ColumnDefinitions="Auto 16 *"</c> is three columns, and <c>2 *</c> is two. MAUI's splits at
/// commas alone. WPF's units, <c>px</c>, <c>in</c>, <c>cm</c> and <c>pt</c>, are read in WPF's markup
/// only: Avalonia does not load a size written with one.
/// </para>
/// <para>
/// ⚠ <b>A definition's bounds are read beside its size.</b> Measured on Avalonia 12.1.3, a row's
/// <c>MinHeight</c> wins over its <c>Height</c> and its <c>MaxHeight</c>, and a <c>MaxHeight</c> caps
/// any row, <c>Auto</c> and <c>*</c> included, so one of 0 empties it.
/// </para>
/// <para>
/// ⛔ <b>A star of weight 0 is not a row of no size.</b> Measured on Avalonia 12.1.3, <c>0*</c> is
/// empty in a grid whose own height is limited, and takes its content's height, as <c>Auto</c> does,
/// in one whose height is not, such as a grid in a <c>StackPanel</c>. Markup seldom says which, so it
/// is a size markup cannot evaluate.
/// </para>
/// </remarks>
internal static class GridLayout
{
    /// <summary>A grid's rows, and the words a finding about them is written in.</summary>
    internal static readonly Dimension Rows = new(
        "RowDefinitions", "RowDefinition", "Row", "RowSpan", "RowSpacing", "MinHeight", "MaxHeight", "Height", "row", "height", "tall");

    /// <summary>A grid's columns, and the words a finding about them is written in.</summary>
    internal static readonly Dimension Columns = new(
        "ColumnDefinitions", "ColumnDefinition", "Column", "ColumnSpan", "ColumnSpacing", "MinWidth", "MaxWidth", "Width", "column", "width", "wide");

    /// <summary>
    /// Slot sizes in order, or <c>null</c> when the grid declares none, which the framework treats as
    /// one <c>*</c> slot.
    /// </summary>
    /// <remarks>
    /// ⚠ Reads BOTH spellings. The attribute shorthand wins when both are present, matching the
    /// framework — but markup carrying both is already confusing enough that the rule does not try
    /// to be clever about it. A shorthand that is a markup extension as a whole is one unevaluated
    /// value, never split at the commas inside it.
    /// </remarks>
    private static Definitions? DefinitionsOf(XElement grid, Dimension names)
    {
        XAttribute? shorthand = grid.Attributes()
            .FirstOrDefault(a => string.Equals(a.Name.LocalName, names.Definitions, StringComparison.Ordinal));

        if (shorthand is not null)
        {
            if (IsMarkupExtension(shorthand.Value))
            {
                return new Definitions([], [], new Length(Kind.Unknown, 0, $"{names.Definitions}=\"{shorthand.Value}\""));
            }

            char[] separators = IsMarkupOf(grid, Owner.MauiUri) ? [','] : [',', ' ', '\t', '\r', '\n'];
            string[] texts = shorthand.Value.Split(separators, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            Length[] entries = [.. texts.Select((entry, i) => Slot(entry, $"{names.SlotWord} {i}'s {names.SizeWord} \"{entry}\"", grid, names))];
            SlotBounds[] bounds = [.. texts.Select(_ => new SlotBounds(Length.Flexible, Length.Flexible))];

            return entries.Length == 0 ? null : new Definitions(entries, bounds, null);
        }

        XElement? collection = grid.Elements()
            .FirstOrDefault(e => e.Name.LocalName.EndsWith(names.Definitions, StringComparison.Ordinal));

        if (collection is null) { return null; }

        XElement[] definitions = [.. collection.Elements()
            .Where(e => string.Equals(e.Name.LocalName, names.Definition, StringComparison.Ordinal))];

        Length[] items = [.. definitions
            .Select((e, i) => WrittenOn(e, names.Size) is not { } size ? Length.Flexible   // Unset, a definition is *.
                : size.IsText ? Slot(size.Text, $"{names.SlotWord} {i}'s {size.Shown}", e, names)
                : new Length(Kind.Unknown, 0, $"{names.SlotWord} {i}'s {size.Shown}"))];

        SlotBounds[] limits = [.. definitions
            .Select((e, i) => new SlotBounds(
                Bound(e, names.MinSize, $"{names.SlotWord} {i}'s "),
                Bound(e, names.MaxSize, $"{names.SlotWord} {i}'s ")))];

        return items.Length == 0 ? null : new Definitions(items, limits, null);
    }

    /// <summary>
    /// The grid's <c>RowSpacing</c> or <c>ColumnSpacing</c>, in either spelling: 0 when unset, as the
    /// framework treats it.
    /// </summary>
    /// <remarks>
    /// ⚠ Any finite number is a spacing, a negative one included. The framework does not validate
    /// spacing, and applies a negative one as it is, overlapping the slots a span crosses.
    /// </remarks>
    private static Length SpacingOf(XElement grid, string property)
    {
        if (grid.Attributes().FirstOrDefault(a => string.Equals(a.Name.LocalName, property, StringComparison.Ordinal))
            is { } attribute)
        {
            return Gap(attribute.Value, $"{property}=\"{attribute.Value}\"");
        }

        if (grid.Elements().FirstOrDefault(e => e.Name.LocalName.EndsWith("." + property, StringComparison.Ordinal))
            is { } element)
        {
            return element.Elements().FirstOrDefault() is { } content
                ? new Length(Kind.Unknown, 0, $"{element.Name.LocalName} holding <{content.Name.LocalName}>")
                : Gap(element.Value, $"{property}=\"{element.Value.Trim()}\"");
        }

        return new Length(Kind.Fixed, 0, string.Empty);
    }

    private static Length Gap(string raw, string shown) =>
        double.TryParse(raw.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double value)
            && double.IsFinite(value)
            ? new Length(Kind.Fixed, value, shown)
            : new Length(Kind.Unknown, 0, shown);

    /// <summary>
    /// What the control asks for, or <c>null</c> when it sets neither a <c>Width</c> nor a
    /// <c>MinWidth</c>.
    /// </summary>
    /// <remarks>
    /// ⚠ As the framework works it out, and as measured on Avalonia 12.1.3: its <c>Width</c>, no more
    /// than its <c>MaxWidth</c>, and no less than its <c>MinWidth</c>, which wins over both.
    /// </remarks>
    internal static SizeRange? AskedBy(XElement child, Dimension names)
    {
        Length size = SizeOf(child, names.Size);
        Length minimum = SizeOf(child, names.MinSize);
        if (size.Kind == Kind.Flexible && minimum.Kind == Kind.Flexible) { return null; }

        // With no Width of its own a control asks for no more than its minimum, whatever its maximum.
        return size.Kind == Kind.Flexible
            ? SizeRange.Between(minimum, new Length(Kind.Fixed, 0, string.Empty), Length.Flexible)
            : SizeRange.Between(minimum, size, Bound(child, names.MaxSize, string.Empty));
    }

    private static Length SizeOf(XElement element, string property)
    {
        if (WrittenOn(element, property) is not { } written) { return Length.Flexible; }

        // NaN is how a control says its size is unset, and WPF spells the same thing Auto.
        return !written.IsText ? new Length(Kind.Unknown, 0, written.Shown)
            : string.Equals(written.Text, "NaN", StringComparison.OrdinalIgnoreCase) || IsAuto(written.Text) ? Length.Flexible
            : Amount(written.Text, written.Shown, element);
    }

    /// <summary>
    /// A slot's size as the framework's parser reads it: <c>Auto</c> in any case, a trailing
    /// <c>*</c> for a star, and otherwise a number. A star of weight 0 is not one markup can size.
    /// </summary>
    private static Length Slot(string raw, string shown, XElement context, Dimension names)
    {
        string text = raw.Trim();
        return IsMarkupExtension(text) ? new Length(Kind.Unknown, 0, shown)
            : IsZeroStar(text) ? new Length(Kind.Unknown, 0, $"{shown}, which is none only where the Grid's own {names.SizeWord} is limited")
            : IsAuto(text) || text.EndsWith('*') ? Length.Flexible
            : Amount(text, shown, context);
    }

    /// <summary>A star of weight 0, such as <c>0*</c>.</summary>
    private static bool IsZeroStar(string raw)
    {
        string text = raw.Trim();
        return text.Length > 1
            && text.EndsWith('*')
            && double.TryParse(text[..^1], NumberStyles.Float, CultureInfo.InvariantCulture, out double weight)
            && weight == 0;
    }

    /// <summary>
    /// A <c>MinHeight</c> or <c>MaxHeight</c>: unset when absent or infinite, a literal size, or a value
    /// markup cannot evaluate, named after <paramref name="whose"/>.
    /// </summary>
    private static Length Bound(XElement element, string property, string whose)
    {
        if (WrittenOn(element, property) is not { } written) { return Length.Flexible; }

        return !written.IsText ? new Length(Kind.Unknown, 0, whose + written.Shown)
            : double.TryParse(written.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) && double.IsPositiveInfinity(value) ? Length.Flexible
            : Amount(written.Text, whose + written.Shown, element);
    }

    /// <summary>
    /// A finite, non-negative number is a fixed size, in WPF's markup with one of its units or none;
    /// anything else is not one markup states.
    /// </summary>
    private static Length Amount(string raw, string shown, XElement context)
    {
        string text = raw.Trim();
        double factor = 1;

        if (IsMarkupOf(context, Owner.WpfUri))
        {
            foreach ((string unit, double pixels) in WpfUnits)
            {
                if (text.EndsWith(unit, StringComparison.OrdinalIgnoreCase))
                {
                    text = text[..^unit.Length];
                    factor = pixels;
                    break;
                }
            }
        }

        return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double value)
            && double.IsFinite(value) && value >= 0
            ? new Length(Kind.Fixed, value * factor, shown)
            : new Length(Kind.Unknown, 0, shown);
    }

    /// <summary>The units WPF's size converters take, in its pixels of a 96th of an inch.</summary>
    private static readonly (string Unit, double Pixels)[] WpfUnits =
        [("px", 1), ("in", 96), ("cm", 96 / 2.54), ("pt", 96 / 72.0)];

    /// <summary>
    /// An attached <c>Grid</c> integer, the <c>Row</c>, <c>Column</c> or a span:
    /// <paramref name="fallback"/> when unset, as the framework does, and unknown when the value is not
    /// a literal integer the framework accepts.
    /// </summary>
    internal static Placement Attached(XElement element, string property, int fallback, int minimum)
    {
        if (WrittenAs(element, name => name.EndsWith(property, StringComparison.Ordinal)
                && name.Contains("Grid", StringComparison.Ordinal)) is not { } written)
        {
            return new Placement(fallback, string.Empty);
        }

        return written.IsText
            && int.TryParse(written.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value)
            && value >= minimum
            ? new Placement(value, string.Empty)
            : new Placement(null, written.Shown);
    }

    /// <summary>
    /// What markup sets <paramref name="property"/> of <paramref name="element"/> to, in either
    /// spelling, or <c>null</c> when nothing sets it.
    /// </summary>
    private static Written? WrittenOn(XElement element, string property) =>
        WrittenAs(element, name => string.Equals(name, property, StringComparison.Ordinal)
            || string.Equals(name, element.Name.LocalName + "." + property, StringComparison.Ordinal));

    /// <summary>⚠ An empty property element sets nothing, measured on Avalonia 12.1.3 for <c>Grid.Row</c>.</summary>
    private static Written? WrittenAs(XElement element, Func<string, bool> isProperty)
    {
        if (element.Attributes().FirstOrDefault(a => isProperty(a.Name.LocalName)) is { } attribute)
        {
            return new Written(
                attribute.Value.Trim(), $"{attribute.Name.LocalName}=\"{attribute.Value}\"", !IsMarkupExtension(attribute.Value));
        }

        foreach (XElement property in element.Elements().Where(e => isProperty(e.Name.LocalName)))
        {
            if (property.Elements().FirstOrDefault() is { } content)
            {
                return new Written(string.Empty, $"{property.Name.LocalName} holding <{content.Name.LocalName}>", false);
            }

            if (!string.IsNullOrWhiteSpace(property.Value))
            {
                string text = property.Value.Trim();
                return new Written(text, $"{property.Name.LocalName}=\"{text}\"", !IsMarkupExtension(text));
            }
        }

        return null;
    }

    /// <summary>Whether the markup <paramref name="element"/> is in is the framework's that <paramref name="uri"/> names.</summary>
    private static bool IsMarkupOf(XElement element, string uri) =>
        string.Equals(element.Document?.Root?.Name.NamespaceName, uri, StringComparison.Ordinal);

    internal static bool IsMarkupExtension(string value) =>
        value.TrimStart().StartsWith('{');

    private static bool IsAuto(string text) =>
        string.Equals(text, "Auto", StringComparison.OrdinalIgnoreCase);

    internal static string Join(List<string> values) =>
        values.Count == 1 ? values[0] : $"{string.Join(", ", values.Take(values.Count - 1))} and {values[^1]}";

    internal static int? LineOf(XElement element) =>
        (element as IXmlLineInfo).HasLineInfo() ? ((IXmlLineInfo)element).LineNumber : null;

    internal static string Format(double value) =>
        value.ToString("0.##", CultureInfo.InvariantCulture);

    /// <summary>How a size reads from markup.</summary>
    internal enum Kind
    {
        /// <summary>A literal size.</summary>
        Fixed,

        /// <summary>No fixed size: <c>Auto</c> or <c>*</c> for a slot, and unset for a control or a bound.</summary>
        Flexible,

        /// <summary>A value markup cannot evaluate: a binding, a resource, or text that is not a size.</summary>
        Unknown,
    }

    /// <summary>A size as markup states it, and how to name it in a message.</summary>
    internal readonly record struct Length(Kind Kind, double Value, string Shown)
    {
        public static Length Flexible => new(Kind.Flexible, 0, string.Empty);
    }

    /// <summary>A definition's <c>MinHeight</c> and <c>MaxHeight</c>.</summary>
    internal readonly record struct SlotBounds(Length Minimum, Length Maximum);

    /// <summary>
    /// The least and the most a size can turn out to be, and the values markup cannot evaluate that
    /// decide where between them it lands.
    /// </summary>
    internal readonly record struct SizeRange(double Least, double Most, IReadOnlyList<string> Unevaluated)
    {
        /// <summary>Whether markup states the size.</summary>
        public bool IsExact => Least == Most;

        /// <summary>
        /// A size, no more than its maximum, and no less than its minimum, which wins over both: how the
        /// framework sizes a control and a slot alike.
        /// </summary>
        public static SizeRange Between(Length minimum, Length size, Length maximum)
        {
            double least = Math.Max(Least(minimum, unset: 0), Math.Min(Least(size, unset: 0), Least(maximum, unset: double.PositiveInfinity)));
            double most = Math.Max(Most(minimum, unset: 0), Math.Min(Most(size, unset: double.PositiveInfinity), Most(maximum, unset: double.PositiveInfinity)));

            return new SizeRange(
                least, most,
                [.. ((Length[])[minimum, size, maximum]).Where(value => value.Kind == Kind.Unknown).Select(value => value.Shown)]);

            static double Least(Length value, double unset) =>
                value.Kind switch { Kind.Fixed => value.Value, Kind.Unknown => 0, _ => unset };

            static double Most(Length value, double unset) =>
                value.Kind switch { Kind.Fixed => value.Value, Kind.Unknown => double.PositiveInfinity, _ => unset };
        }
    }

    /// <summary>A property as markup writes it, how to name it, and whether it is text rather than a value to evaluate.</summary>
    private readonly record struct Written(string Text, string Shown, bool IsText);

    /// <summary>A grid's index or span: <c>null</c> when markup cannot evaluate it.</summary>
    internal readonly record struct Placement(int? Value, string Shown);

    /// <summary>
    /// A grid's slots in one direction, with each one's bounds, or the one value they all come from
    /// when markup cannot evaluate it.
    /// </summary>
    internal sealed record Definitions(IReadOnlyList<Length> Slots, IReadOnlyList<SlotBounds> Bounds, Length? Unevaluated);

    /// <summary>One direction of a grid, read once for all its children.</summary>
    internal sealed record Axis(Dimension Names, Definitions? Definitions, Length Spacing)
    {
        public static Axis Of(XElement grid, Dimension names) =>
            new(names, DefinitionsOf(grid, names), SpacingOf(grid, names.Spacing));
    }

    /// <summary>The property names and words one direction of a grid is written and reported in.</summary>
    internal sealed record Dimension(
        string Definitions,
        string Definition,
        string Index,
        string Span,
        string Spacing,
        string MinSize,
        string MaxSize,
        string Size,
        string SlotWord,
        string SizeWord,
        string DimensionWord);
}
