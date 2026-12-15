namespace FpProbe6;

// Where a theme applies. Avalonia 12.1.3 asks each theme in a BasedOn chain on its own whether its TargetType is the
// control's style key or a base of it (StyledElement.ApplyControlTheme, ControlTheme.TryAttach); a control that names a
// theme takes that one or none, never its implicit one; and ItemsControl gives a container its ItemContainerTheme only
// where that applies, and leaves it its implicit theme otherwise. A style key returned through a field is one the rules do
// not read. A case ending in "c" is a control. Judge 16's U6C, U6E and U6F cases measured the first of these.
internal static partial class Cases
{
    private const string FocusFalse = "<Setter Property=\"Focusable\" Value=\"False\"/>";

    /// <summary>A row theme of any target, keyed ListBoxItem, so it is found as the rows' implicit theme.</summary>
    private static string RowsImplicit(string target, string setters) =>
        "<ControlTheme x:Key=\"{x:Type ListBoxItem}\" TargetType=\"" + target + "\">" + setters + "</ControlTheme>";

    /// <summary>A list of <paramref name="host"/> with unfocusable rows and F5, whose resources hold <paramref name="themes"/>.</summary>
    private static string FocusHost(string host, string themes, string theme = "") =>
        With16(Hosted16(host, UnfocusableRowTheme16() + themes, string.Empty, Plain13, theme, keys: true));

    /// <summary>The list's implicit theme, keyed ListBox, BasedOn nothing the case names, with <paramref name="setters"/>.</summary>
    private static string ListImplicit(string setters) =>
        "<ControlTheme x:Key=\"{x:Type ListBox}\" TargetType=\"ListBox\" BasedOn=\"{StaticResource {x:Type ListBox}}\">" + setters + "</ControlTheme>";

    public static readonly Case[] AllTA =
    [
        // ── BNXQ1005: the list's own theme ────────────────────────────────────────────────────────────
        C("TA01", "BNXQ1005: a ListBox whose Theme U6T, TargetType p:SoloList16 BasedOn ListBox's, sets Focusable True; rows Focusable False; F5",
            FocusHost("ListBox", ListTheme16("U6T", "p:SoloList16", FocusTrue16), "U6T")),
        C("TA01c", "control: the same with TargetType ListBox",
            FocusHost("ListBox", ListTheme16("U6T", "ListBox", FocusTrue16), "U6T")),
        C("TA02", "BNXQ1005: the same list whose Theme U6T (TargetType ListBox) is BasedOn one for p:SoloList16 that nests ^:not(.nope) Focusable True",
            FocusHost("ListBox", ListTheme16("U6S", "p:SoloList16", "<Style Selector=\"^:not(.nope)\">" + FocusTrue16 + "</Style>")
                                 + ListTheme16("U6T", "ListBox", "<Setter Property=\"Padding\" Value=\"0\"/>", "{StaticResource U6S}"), "U6T")),
        C("TA03", "BNXQ1005: a p:FieldKeyList16 (key ListBox, through a field) with no Theme; the implicit ListBox theme sets Focusable True",
            FocusHost("p:FieldKeyList16", ListImplicit(FocusTrue16))),
        C("TA03c", "control: the same list with no implicit ListBox theme",
            FocusHost("p:FieldKeyList16", string.Empty)),

        // ── BNXQ1010: the rows' theme ─────────────────────────────────────────────────────────────────
        C("TA04", "BNXQ1010: ItemContainerTheme TargetType p:SoloRow16 Background Transparent; the implicit ListBoxItem theme sets {x:Null}, its Border takes it",
            With16(Hosted16("ListBox", RowsImplicit("ListBoxItem", NullBackground16 + BorderTemplate()),
                ContainerTheme16("p:SoloRow16", TransparentBackground), Plain13))),
        C("TA05", "BNXQ1010: no ItemContainerTheme; the theme keyed ListBoxItem, TargetType p:SoloRow16, sets {x:Null}, its Border takes it",
            With16(Hosted16("ListBox", RowsImplicit("p:SoloRow16", NullBackground16 + BorderTemplate()), string.Empty, Plain13))),
        C("TA06", "BNXQ1010: a p:FieldKeyRowList16 (rows' key ListBoxItem, through a field); the implicit ListBoxItem theme sets {x:Null}, its Border takes it",
            With16(Hosted16("p:FieldKeyRowList16", RowsImplicit("ListBoxItem", NullBackground16 + BorderTemplate()), string.Empty, Plain13))),
        C("TA07", "BNXQ1010: the same list, framework rows; its Styles ListBoxItem sets Background {x:Null}",
            With16(Hosted16("p:FieldKeyRowList16", string.Empty, StyleIn("p:FieldKeyRowList16", "ListBoxItem", NullBackground16), Plain13))),
        C("TA08", "BNXQ1010: row theme ListBoxItem, Background {x:Null}, template a Border whose Theme, TargetType Panel, sets Transparent",
            With16(Hosted16("ListBox", "<ControlTheme x:Key=\"TAP\" TargetType=\"Panel\">" + TransparentBackground + "</ControlTheme>",
                "<ListBox.ItemContainerTheme><ControlTheme TargetType=\"ListBoxItem\">" + NullBackground16
                + "<Setter Property=\"Template\"><ControlTemplate><Border Theme=\"{StaticResource TAP}\">" + Presenter
                + "</Border></ControlTemplate></Setter></ControlTheme></ListBox.ItemContainerTheme>", Plain13))),
        C("TA08c", "control: the same with TargetType Border",
            With16(Hosted16("ListBox", "<ControlTheme x:Key=\"TAP\" TargetType=\"Border\">" + TransparentBackground + "</ControlTheme>",
                "<ListBox.ItemContainerTheme><ControlTheme TargetType=\"ListBoxItem\">" + NullBackground16
                + "<Setter Property=\"Template\"><ControlTemplate><Border Theme=\"{StaticResource TAP}\">" + Presenter
                + "</Border></ControlTemplate></Setter></ControlTheme></ListBox.ItemContainerTheme>", Plain13))),

        // ── BNXQ1009: the rows' names ─────────────────────────────────────────────────────────────────
        C("TA09", "BNXQ1009: ItemContainerTheme TargetType p:SoloRow16 names the rows; the implicit ListBoxItem theme does not; root names nothing",
            With16(Hosted16("ListBox", RowsImplicit("ListBoxItem", BorderTemplate()), NamingTheme16("p:SoloRow16", NameLabel16), UnnamedRoot))),
        C("TA10", "BNXQ1009: ItemContainerTheme TargetType p:SoloRow16 names nothing; the implicit ListBoxItem theme names the rows",
            With16(Hosted16("ListBox", RowsImplicit("ListBoxItem", NameLabel16 + BorderTemplate()), NamingTheme16("p:SoloRow16", FocusFalse), UnnamedRoot))),
        C("TA11", "BNXQ1009: a p:FieldKeyRowList16 whose Styles ListBoxItem names the rows; root names nothing",
            With16(Hosted16("p:FieldKeyRowList16", string.Empty, StyleIn("p:FieldKeyRowList16", "ListBoxItem", NameLabel16), UnnamedRoot))),
        C("TA11c", "control: the same list with no style",
            With16(Hosted16("p:FieldKeyRowList16", string.Empty, string.Empty, UnnamedRoot))),
    ];
}
