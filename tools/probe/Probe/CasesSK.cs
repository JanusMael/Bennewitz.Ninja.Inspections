namespace FpProbe6;

// A style key a control borrows, read by :is(): Avalonia 12.1.3's TypeNameAndClassSelector takes the control's StyleKey
// and asks whether the type an :is() names is assignable from it, so a control whose StyleKeyOverride returns its base is
// picked by :is() of that base and never by :is() of its own type. BNXQ1009 and BNXQ1010 read :is() against the style
// key's chain. A case ending in "c" is a control.
internal static partial class Cases
{
    /// <summary>A style in the Styles of <paramref name="host"/> whose selector is <paramref name="selector"/>, with one setter.</summary>
    private static string StyleIn(string host, string selector, string setter) =>
        "<" + host + ".Styles><Style Selector=\"" + selector + "\">" + setter + "</Style></" + host + ".Styles>";

    private const string TransparentBackground = "<Setter Property=\"Background\" Value=\"Transparent\"/>";

    /// <summary>
    /// A row theme Background Transparent whose template is a Panel that draws nothing, holding a p:KeyedBorder (style key
    /// Border) and the presenter, with a style in the Panel's Styles whose selector is <paramref name="selector"/>.
    /// </summary>
    private static string KeyedBorderRows(string selector) =>
        List("<ListBox.ItemContainerTheme><ControlTheme TargetType=\"ListBoxItem\">" + TransparentBackground
             + "<Setter Property=\"Template\"><ControlTemplate><Panel>" + StyleIn("Panel", selector, TransparentBackground)
             + "<p:KeyedBorder/>" + Presenter + "</Panel></ControlTemplate></Setter>"
             + "</ControlTheme></ListBox.ItemContainerTheme>",
            Plain13);

    /// <summary>A p:TypeofKeyRowList16, whose rows borrow ListBoxItem's style key, rows Background {x:Null}, with a style picking them by <paramref name="selector"/>.</summary>
    private static string KeyedRows(string selector) =>
        Hosted16("p:TypeofKeyRowList16", string.Empty,
            ContainerTheme16("ListBoxItem", NullBackground16, "p:TypeofKeyRowList16")
            + StyleIn("p:TypeofKeyRowList16", selector, TransparentBackground),
            Plain13);

    /// <summary>A p:TypeofKeyRowList16 whose rows a style picking them by <paramref name="selector"/> names; the item template's root names nothing.</summary>
    private static string KeyedNamedRows(string selector) =>
        Hosted16("p:TypeofKeyRowList16", string.Empty, StyleIn("p:TypeofKeyRowList16", selector, NameLabel16), UnnamedRoot);

    public static readonly Case[] AllSK =
    [
        // ── BNXQ1010: a template element that borrows Border's style key ──────────────────────────────
        C("SK01", "row theme Transparent, template a Panel holding p:KeyedBorder (style key Border); the Panel's Styles :is(Border) sets Transparent",
            KeyedBorderRows(":is(Border)")),
        C("SK02", "the same with :is(p|KeyedBorder), the element's own type",
            KeyedBorderRows(":is(p|KeyedBorder)")),
        C("SK02c", "control: the same with p|KeyedBorder, a type selector of its own type",
            KeyedBorderRows("p|KeyedBorder")),

        // ── BNXQ1010: rows that borrow ListBoxItem's style key ────────────────────────────────────────
        C("SK03", "a p:TypeofKeyRowList16, rows p:TypeofKeyRow16 (style key ListBoxItem), row theme Background {x:Null}, Border takes it; the list's Styles :is(ListBoxItem) sets Transparent",
            KeyedRows(":is(ListBoxItem)")),
        C("SK04", "the same with :is(p|TypeofKeyRow16), the rows' own type",
            KeyedRows(":is(p|TypeofKeyRow16)")),
        C("SK04c", "control: the same with p|TypeofKeyRow16, a type selector of the rows' own type",
            KeyedRows("p|TypeofKeyRow16")),
        C("SK07", "the same list (style key ListBox) with :is(ListBox) ListBoxItem, the host as its context by its key",
            KeyedRows(":is(ListBox) ListBoxItem")),
        C("SK08", "the same with :is(p|TypeofKeyRowList16) ListBoxItem, the host's own type as the context",
            KeyedRows(":is(p|TypeofKeyRowList16) ListBoxItem")),

        // ── BNXQ1009: rows that borrow ListBoxItem's style key, named by a style ─────────────────────
        C("SK05", "BNXQ1009: a p:TypeofKeyRowList16; the list's Styles :is(ListBoxItem) sets AutomationProperties.Name {Binding Label}; root names nothing",
            KeyedNamedRows(":is(ListBoxItem)")),
        C("SK06", "the same with :is(p|TypeofKeyRow16), the rows' own type",
            KeyedNamedRows(":is(p|TypeofKeyRow16)")),
        C("SK06c", "control: the same with p|TypeofKeyRow16, a type selector of the rows' own type",
            KeyedNamedRows("p|TypeofKeyRow16")),
    ];
}
