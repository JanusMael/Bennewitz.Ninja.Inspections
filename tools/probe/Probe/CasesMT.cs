namespace FpProbe6;

// What BNXQ1009 reads of a list's items where a DataContext is set on the way to its ItemsSource, and where an XML
// namespace an assembly's XmlnsDefinition maps names a type. Each DC case's root is typed by x:DataType as Model13, whose
// Nested holds Inside, rows that write no ToString(), and Named, rows that write their own; every binding is a
// CompiledBinding unless the case says so, so one read against another type than the case says does not load. A case ending
// in "c" is a control.
internal static partial class Cases
{
    /// <summary>A Border typed as Model13, its own attributes <paramref name="outer"/>, around a list with <paramref name="list"/>.</summary>
    private static string NestedMT(string outer, string list, string before = "") => """
        <Border NAMESPACES
                x:DataType="p:Model13"
                Width="320" Height="220">
          <Border OUTER>
            BEFORE
            <ListBox Name="Inner" Width="300" Height="200" LIST/>
          </Border>
        </Border>
        """.Replace("NAMESPACES", QNamespaces).Replace("OUTER", outer).Replace("BEFORE", before).Replace("LIST", list);

    private const string InsideMT = "ItemsSource=\"{CompiledBinding Inside}\"";

    public static readonly Case[] AllMT =
    [
        C("DC01", "the list sets DataContext to Nested and binds Inside, rows that write no ToString()",
            NestedMT(string.Empty, "DataContext=\"{CompiledBinding Nested}\" " + InsideMT)),
        C("DC01c", "control: the same list with no DataContext of its own, so Inside is read on Model13",
            NestedMT(string.Empty, InsideMT)),
        C("DC02", "a Border around the list sets DataContext to Nested", NestedMT("DataContext=\"{CompiledBinding Nested}\"", InsideMT)),
        C("DC03", "DC02 bound to Named, rows that write a ToString()",
            NestedMT("DataContext=\"{CompiledBinding Nested}\"", "ItemsSource=\"{CompiledBinding Named}\"")),
        C("DC04", "a Border sets DataContext to Nested, and the list sets its own to Deeper, read on Nested13",
            NestedMT("DataContext=\"{CompiledBinding Nested}\"", "DataContext=\"{CompiledBinding Deeper}\" " + InsideMT)),
        C("DC05", "the list's DataContext is a path with a cast: $parent[Border;1].((p:Model13)DataContext).Nested",
            NestedMT(string.Empty, "DataContext=\"{CompiledBinding $parent[Border;1].((p:Model13)DataContext).Nested}\" " + InsideMT)),
        C("DC06", "the Border's DataContext as a property element holding a CompiledBinding element",
            NestedMT(string.Empty, InsideMT, "<Border.DataContext><CompiledBinding Path=\"Nested\"/></Border.DataContext>")),
        C("DC06b", "the Border's DataContext as a property element holding the extension's text",
            NestedMT(string.Empty, InsideMT, "<Border.DataContext>{CompiledBinding Nested}</Border.DataContext>")),
        C("DC07", "the Border's DataContext is a ReflectionBinding",
            NestedMT("DataContext=\"{ReflectionBinding Nested}\"", InsideMT)),
        C("DC08", "the Border's DataContext is a p:Nested13 written as an element",
            NestedMT(string.Empty, InsideMT, "<Border.DataContext><p:Nested13/></Border.DataContext>")),
        C("DC09", "the Border sets DataContext to Nested and has an x:DataType of p:Nested13 beside it",
            NestedMT("x:DataType=\"p:Nested13\" DataContext=\"{CompiledBinding Nested}\"", InsideMT)),
        C("DC10", "the Border's DataContext binding has a FallbackValue",
            NestedMT("DataContext=\"{CompiledBinding Nested, FallbackValue={x:Null}}\"", InsideMT)),
        C("DC11", "DC02 with plain Bindings", NestedMT("DataContext=\"{Binding Nested}\"", "ItemsSource=\"{Binding Inside}\"")),
        C("DC12", "the Border's DataContext is written StyledElement.DataContext",
            NestedMT("StyledElement.DataContext=\"{CompiledBinding Nested}\"", InsideMT)),
        C("MT01", "the item template's x:DataType is q:Row, q an XmlnsDefinition URI, and its root a StackPanel",
            QTyped("ListBox", "<ListBox.ItemTemplate><DataTemplate x:DataType=\"q:Row\"><StackPanel>" + QRowText + "</StackPanel></DataTemplate></ListBox.ItemTemplate>")),
        C("MT02", "the ItemContainerTheme's TargetType is q:SoloRow16, which a ListBoxItem is not, and it names the rows; no item template",
            QTyped("ListBox", "<ListBox.ItemContainerTheme><ControlTheme TargetType=\"q:SoloRow16\">" + NameLabel16 + "</ControlTheme></ListBox.ItemContainerTheme>")),
    ];
}
