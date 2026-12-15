using Bennewitz.Ninja.XamlQuality;
using Bennewitz.Ninja.XamlQuality.Rules;

namespace XamlQuality.Tests.Rules;

/// <summary>
/// <see cref="ItemContainerNameRule"/> over markup written for the test, against the miniature
/// framework in <c>FocusFakes.cs</c> and the peers and item types in <c>ContainerNameFakes.cs</c>.
/// </summary>
/// <remarks>
/// ⭐ <b>What names a row was measured on Avalonia 12.1.3 first</b>, in a headless window under
/// Fluent, by asking each generated container's automation peer for its name: each container's
/// fallback, each shape of template root, <c>DisplayMemberBinding</c>, a class, record, struct, enum,
/// string and subclass as the item, a type selector against <c>:is()</c>, a state and a context
/// selector, and both ways of naming a tree. The rest, such as a blank name, a record struct, a class
/// selector, or a style or theme placed elsewhere, follows from the framework's source or from how
/// markup is read. The fakes reproduce the framework's shape, not its behaviour, so what these tests
/// prove is the rule's reading of markup and types; the measurements are what say that reading
/// matches the framework.
/// </remarks>
public sealed class ItemContainerNameRuleTests : IDisposable
{
    private const string Header =
        "xmlns=\"https://github.com/avaloniaui\" " +
        "xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\" " +
        "xmlns:m=\"using:XamlQuality.Tests.Rules.ItemFakes\"";

    private const string PanelRoot = "<StackPanel><TextBlock Text=\"{Binding Label}\" /></StackPanel>";

    private const string TextRoot = "<TextBlock Text=\"{Binding Label}\" />";

    private readonly string _root;

    public ItemContainerNameRuleTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "xq-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root)) { Directory.Delete(_root, recursive: true); }
    }

    private void Write(string name, string markup)
    {
        string path = Path.Combine(_root, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, markup);
    }

    private XamlRuleResult Run() =>
        new ItemContainerNameRule().Analyze(
            XamlScanContext.Load(_root).WithAssemblies(typeof(FocusFakes.ListBox).Assembly));

    private XamlRuleResult RunWithoutTypes() =>
        new ItemContainerNameRule().Analyze(XamlScanContext.Load(_root));

    private static string View(string body, string resources = "") =>
        $"<UserControl {Header}>{resources}{body}</UserControl>";

    /// <summary>An items control bound to a source, with <paramref name="inner"/> inside it.</summary>
    private static string Items(string inner, string attributes = "", string host = "ListBox") =>
        $"<{host} ItemsSource=\"{{Binding Rows}}\" {attributes}>{inner}</{host}>";

    private static string Template(string root, string dataType = "m:PlainItem", string host = "ListBox") =>
        $"<{host}.ItemTemplate><DataTemplate x:DataType=\"{dataType}\">{root}</DataTemplate></{host}.ItemTemplate>";

    /// <summary>An items control whose item template has <paramref name="root"/> at its root.</summary>
    private static string List(string root = PanelRoot, string dataType = "m:PlainItem", string attributes = "", string host = "ListBox") =>
        Items(Template(root, dataType, host), attributes, host);

    /// <summary>A style that names what its selector picks from the item's label.</summary>
    private static string NamingStyle(string selector) =>
        $"<Style Selector=\"{selector}\"><Setter Property=\"AutomationProperties.Name\" Value=\"{{Binding Label}}\" /></Style>";

    /// <summary>A view whose root declares <paramref name="dataType"/> its data type, as a compiled view's does.</summary>
    private static string TypedView(string body, string resources = "", string dataType = "m:ListsModel") =>
        $"<UserControl {Header} x:DataType=\"{dataType}\">{resources}{body}</UserControl>";

    /// <summary>An items control bound to <paramref name="source"/>, with <paramref name="inner"/> inside it.</summary>
    private static string Bound(string source, string inner = "", string attributes = "", string host = "ListBox") =>
        $"<{host} ItemsSource=\"{source}\" {attributes}>{inner}</{host}>";

    /// <summary>A data template, typed by <paramref name="typed"/>, an attribute or nothing, with <paramref name="root"/> at its root.</summary>
    private static string DataTemplate(string typed, string root = TextRoot) => $"<DataTemplate {typed}>{root}</DataTemplate>";

    private static void AssertNamed(XamlRuleResult result)
    {
        Assert.Empty(result.Findings);
        Assert.Empty(result.Skipped);
        Assert.Equal(1, result.Inspected);
    }

    private static XamlFinding AssertUnnamed(XamlRuleResult result)
    {
        Assert.Empty(result.Skipped);
        Assert.Equal(1, result.Inspected);
        XamlFinding finding = Assert.Single(result.Findings);
        Assert.Equal("BNXQ1009", finding.RuleId);
        return finding;
    }

    private static XamlSkip AssertSkipped(XamlRuleResult result)
    {
        Assert.Empty(result.Findings);
        Assert.Equal(0, result.Inspected);
        return Assert.Single(result.Skipped);
    }

    // ── What is a subject ──────────────────────────────────────────────────────

    /// <summary>A list whose items are written in markup generates no rows from a source: nothing to inspect.</summary>
    [Fact]
    public void MarkupWithNoItemsSource_InspectsNothing()
    {
        Write("View.axaml", View("<ListBox><ListBoxItem>One</ListBoxItem></ListBox>"));

        XamlRuleResult result = Run();

        Assert.Equal(0, result.Inspected);
        Assert.Empty(result.Findings);
        Assert.Empty(result.Skipped);
    }

    /// <summary>Which rows a control generates, and how they are named, are read from types.</summary>
    [Fact]
    public void WithoutAssemblies_EveryItemsSourceIsNamedAsSkipped()
    {
        Write("View.axaml", View($"<StackPanel>{List()}{List(TextRoot)}</StackPanel>"));

        XamlRuleResult result = RunWithoutTypes();

        Assert.Equal(0, result.Inspected);
        Assert.Empty(result.Findings);
        Assert.Equal(2, result.Skipped.Count);
        Assert.All(result.Skipped, skip =>
        {
            Assert.Equal("ListBox", skip.Subject);
            Assert.Contains("The scan was given no assemblies", skip.Reason, StringComparison.Ordinal);
        });
    }

    /// <summary>An items control's containers are presenters, whose peer no search reaches: not rows.</summary>
    [Fact]
    public void AnItemsControlsPresenters_AreNotSubjects()
    {
        Write("View.axaml", View(List(host: "ItemsControl")));

        XamlRuleResult result = Run();

        Assert.Equal(0, result.Inspected);
        Assert.Empty(result.Findings);
        Assert.Empty(result.Skipped);
    }

    /// <summary>A tree template's source is its children's, not a control's.</summary>
    [Fact]
    public void ATreeDataTemplatesItemsSource_IsNotAHost()
    {
        Write("View.axaml", View(Items(
            "<TreeView.ItemTemplate><TreeDataTemplate x:DataType=\"m:NamedItem\" ItemsSource=\"{Binding Children}\">"
            + TextRoot + "</TreeDataTemplate></TreeView.ItemTemplate>",
            host: "TreeView")));

        XamlFinding finding = AssertUnnamed(Run());

        Assert.Contains("TreeViewItem", finding.Message, StringComparison.Ordinal);
    }

    /// <summary>A consumer's row whose peer writes its own name is named by code this rule does not read.</summary>
    [Fact]
    public void RowsWhosePeerNamesThemItself_AreSkipped()
    {
        Write("View.axaml", View(List(host: "m:SelfNamingList")));

        XamlSkip skip = AssertSkipped(Run());

        Assert.Equal("SelfNamingList", skip.Subject);
        Assert.Contains("SelfNamingPeer", skip.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void AControlNoScannedAssemblyDefines_IsSkipped()
    {
        Write("View.axaml", View(List(host: "MysteryList")));

        XamlSkip skip = AssertSkipped(Run());

        Assert.Contains("MysteryList is not a type", skip.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void TheItemsSourcePropertyElementSpelling_Counts()
    {
        Write("View.axaml", View(
            $"<ListBox><ListBox.ItemsSource><Binding Path=\"Rows\" /></ListBox.ItemsSource>{Template(PanelRoot)}</ListBox>"));

        AssertUnnamed(Run());
    }

    // ── Named by an item's ToString(), which its type does not write ───────────

    /// <summary>
    /// ⭐ The case the rule exists for: a panel at the template's root, over a view model with no
    /// <c>ToString()</c>. Measured: every row named with the type's full name.
    /// </summary>
    [Fact]
    public void APanelRootOverAViewModelWithNoToString_IsReported()
    {
        Write("View.axaml", View(List()));

        XamlFinding finding = AssertUnnamed(Run());

        Assert.Equal("View.axaml", finding.RelativePath);
        Assert.Equal(1, finding.Line);
        Assert.Contains("ListBoxItem containers this ListBox", finding.Message, StringComparison.Ordinal);
        Assert.Contains("a StackPanel, declares no name", finding.Message, StringComparison.Ordinal);
        Assert.Contains("\"XamlQuality.Tests.Rules.ItemFakes.PlainItem\"", finding.Message, StringComparison.Ordinal);
    }

    /// <summary>A record's compiler-written <c>ToString()</c> names a row with every property. Measured: "Rec { Label = Alpha }".</summary>
    [Theory]
    [InlineData("m:RecordItem")]
    [InlineData("m:RecordStructItem")]
    public void ARecord_IsReported_BecauseItsToStringListsEveryProperty(string dataType)
    {
        Write("View.axaml", View(List(dataType: dataType)));

        XamlFinding finding = AssertUnnamed(Run());

        Assert.Contains("is a record", finding.Message, StringComparison.Ordinal);
    }

    /// <summary>A struct gets <c>ValueType</c>'s, and an unsealed class nothing derives from gets <c>object</c>'s.</summary>
    [Theory]
    [InlineData("m:StructItem", "XamlQuality.Tests.Rules.ItemFakes.StructItem")]
    [InlineData("m:OpenItem", "XamlQuality.Tests.Rules.ItemFakes.OpenItem")]
    public void OtherTypesThatWriteNoToString_AreReported(string dataType, string fullName)
    {
        Write("View.axaml", View(List(dataType: dataType)));

        XamlFinding finding = AssertUnnamed(Run());

        Assert.Contains($"\"{fullName}\"", finding.Message, StringComparison.Ordinal);
    }

    /// <summary>A <c>ToString()</c> written in code names the row, and so do an enum's and a string's. Measured: "Alpha", "First".</summary>
    [Theory]
    [InlineData("m:NamedItem")]
    [InlineData("m:NamedRecordItem")]
    [InlineData("m:ModeItem")]
    [InlineData("x:String")]
    public void AnItemTypeWhoseToStringNamesIt_IsClean(string dataType)
    {
        Write("View.axaml", View(List(dataType: dataType)));

        AssertNamed(Run());
    }

    [Fact]
    public void TheDataTypeAttributeInItsXTypeSpelling_IsRead()
    {
        Write("View.axaml", View(Items(
            $"<ListBox.ItemTemplate><DataTemplate DataType=\"{{x:Type m:PlainItem}}\">{PanelRoot}</DataTemplate></ListBox.ItemTemplate>")));

        AssertUnnamed(Run());
    }

    /// <summary>Two types of one name are told apart by the namespace the prefix names.</summary>
    [Theory]
    [InlineData("using:XamlQuality.Tests.Rules.ItemFakes", false)]
    [InlineData("using:XamlQuality.Tests.Rules.ItemFakes.Elsewhere", true)]
    public void AnItemTypeIsFoundInItsOwnNamespace(string xmlns, bool named)
    {
        Write("View.axaml", $"<UserControl {Header} xmlns:n=\"{xmlns}\">" + List(dataType: "n:PlainItem") + "</UserControl>");

        XamlRuleResult result = Run();

        if (named)
        {
            AssertNamed(result);
        }
        else
        {
            AssertUnnamed(result);
        }
    }

    [Fact]
    public void AClrNamespaceXmlns_IsRead()
    {
        Write("View.axaml",
            $"<UserControl {Header} xmlns:c=\"clr-namespace:XamlQuality.Tests.Rules.ItemFakes;assembly=XamlQuality.Tests\">"
            + List(dataType: "c:PlainItem") + "</UserControl>");

        AssertUnnamed(Run());
    }

    /// <summary>What the items' concrete types are, and so their <c>ToString()</c>, is not in the markup.</summary>
    [Theory]
    [InlineData("m:AbstractItem", "abstract")]
    [InlineData("m:IItem", "an interface")]
    [InlineData("x:Object", "object, which every item is")]
    public void AnItemTypeThatSaysNothingOfTheItems_IsSkipped(string dataType, string why)
    {
        Write("View.axaml", View(List(dataType: dataType)));

        XamlSkip skip = AssertSkipped(Run());

        Assert.Contains(why, skip.Reason, StringComparison.Ordinal);
    }

    /// <summary>Items of a subclass that writes a <c>ToString()</c> are named by it. Measured: "Alpha".</summary>
    [Fact]
    public void ASubclassThatWritesToString_IsSkipped()
    {
        Write("View.axaml", View(List(dataType: "m:BaseItem")));

        XamlSkip skip = AssertSkipped(Run());

        Assert.Contains("DerivedItem derives from BaseItem", skip.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void ControlsAsItems_AreSkipped()
    {
        Write("View.axaml", View(List(dataType: "m:ControlItem")));

        XamlSkip skip = AssertSkipped(Run());

        Assert.Contains("The items are controls", skip.Reason, StringComparison.Ordinal);
    }

    /// <summary>With no data type in scope, its items' type is read from nothing.</summary>
    [Fact]
    public void AnItemTemplateWithNoDataType_IsSkipped()
    {
        Write("View.axaml", View(Items(
            $"<ListBox.ItemTemplate><DataTemplate>{PanelRoot}</DataTemplate></ListBox.ItemTemplate>")));

        XamlSkip skip = AssertSkipped(Run());

        Assert.Contains("declares no x:DataType", skip.Reason, StringComparison.Ordinal);
        Assert.Contains("nor is its items' type read from its ItemsSource binding: no x:DataType is in scope.", skip.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void ADataTypeNoScannedAssemblyDefines_IsSkipped()
    {
        Write("View.axaml", View(List(dataType: "m:Nowhere")));

        XamlSkip skip = AssertSkipped(Run());

        Assert.Contains("m:Nowhere", skip.Reason, StringComparison.Ordinal);
    }

    /// <summary>With no item template, a data template chosen by type presents each item, and with no data type in scope the type is not in the markup.</summary>
    [Fact]
    public void NoItemTemplate_IsSkipped()
    {
        Write("View.axaml", View(Items("")));

        XamlSkip skip = AssertSkipped(Run());

        Assert.Contains("No ItemTemplate is declared", skip.Reason, StringComparison.Ordinal);
        Assert.Contains("its items' type is not read from its ItemsSource binding: no x:DataType is in scope.", skip.Reason, StringComparison.Ordinal);
    }

    /// <summary>An empty template presents nothing, so the item's <c>ToString()</c> names the row. Measured.</summary>
    [Fact]
    public void AnEmptyItemTemplate_LeavesTheRowsToToString()
    {
        Write("View.axaml", View(List(root: "")));

        XamlFinding finding = AssertUnnamed(Run());

        Assert.Contains("is empty", finding.Message, StringComparison.Ordinal);
    }

    // ── Named by what the row presents ─────────────────────────────────────────

    /// <summary>A <c>TextBlock</c> at the root names the row with its text, in any spelling of it. Measured: "Alpha".</summary>
    [Theory]
    [InlineData("<TextBlock Text=\"{Binding Label}\" />")]
    [InlineData("<SelectableTextBlock Text=\"{Binding Label}\" />")]
    [InlineData("<TextBlock><Run Text=\"{Binding Label}\" /></TextBlock>")]
    [InlineData("<TextBlock><TextBlock.Text><Binding Path=\"Label\" /></TextBlock.Text></TextBlock>")]
    [InlineData("<TextBlock><TextBlock.Text>Label</TextBlock.Text></TextBlock>")]
    public void ATextBlockRootWithText_NamesTheRows(string root)
    {
        Write("View.axaml", View(List(root)));

        AssertNamed(Run());
    }

    /// <summary>
    /// ⭐ A <c>TextBlock</c>'s own automation name does not count, because its peer reads its text
    /// alone. Measured: a named <c>TextBlock</c> with no text left the row to <c>ToString()</c>.
    /// </summary>
    [Theory]
    [InlineData("<TextBlock Text=\"\" />")]
    [InlineData("<TextBlock Text=\"{x:Null}\" />")]
    [InlineData("<TextBlock AutomationProperties.Name=\"{Binding Label}\" />")]
    [InlineData("<TextBlock Text=\" \" AutomationProperties.Name=\"{Binding Label}\" />")]
    public void ATextBlockRootWithNoText_LeavesTheRowsToToString(string root)
    {
        Write("View.axaml", View(List(root)));

        XamlFinding finding = AssertUnnamed(Run());

        Assert.Contains("a TextBlock with no text", finding.Message, StringComparison.Ordinal);
    }

    /// <summary>Any other root that declares a name names the row, in either spelling. Measured: "Alpha".</summary>
    [Theory]
    [InlineData("<StackPanel AutomationProperties.Name=\"{Binding Label}\"><TextBlock Text=\"{Binding Label}\" /></StackPanel>")]
    [InlineData("<StackPanel><AutomationProperties.Name><Binding Path=\"Label\" /></AutomationProperties.Name><TextBlock Text=\"{Binding Label}\" /></StackPanel>")]
    [InlineData("<StackPanel AutomationProperties.LabeledBy=\"{Binding #Caption}\"><TextBlock Name=\"Caption\" Text=\"{Binding Label}\" /></StackPanel>")]
    [InlineData("<Button AutomationProperties.Name=\"{Binding Label}\" />")]
    public void ARootThatDeclaresAName_NamesTheRows(string root)
    {
        Write("View.axaml", View(List(root)));

        AssertNamed(Run());
    }

    /// <summary>An empty name is not a name, in either spelling.</summary>
    [Theory]
    [InlineData("<StackPanel AutomationProperties.Name=\"\"><TextBlock Text=\"{Binding Label}\" /></StackPanel>")]
    [InlineData("<StackPanel><AutomationProperties.Name></AutomationProperties.Name><TextBlock Text=\"{Binding Label}\" /></StackPanel>")]
    public void ABlankNameOnTheRoot_IsNotAName(string root)
    {
        Write("View.axaml", View(List(root)));

        AssertUnnamed(Run());
    }

    /// <summary>A root with a peer of its own may name the row from what it holds. Measured: a Button holding a TextBlock named it.</summary>
    [Fact]
    public void ARootWithAPeerOfItsOwn_IsSkipped()
    {
        Write("View.axaml", View(List("<Button><TextBlock Text=\"{Binding Label}\" /></Button>")));

        XamlSkip skip = AssertSkipped(Run());

        Assert.Contains("is a Button", skip.Reason, StringComparison.Ordinal);
    }

    /// <summary>Each row presents a <c>TextBlock</c> bound to the member. Measured: "Alpha".</summary>
    [Fact]
    public void DisplayMemberBinding_NamesTheRows()
    {
        Write("View.axaml", View(Items("", "DisplayMemberBinding=\"{Binding Label}\"")));

        AssertNamed(Run());
    }

    [Fact]
    public void AnItemTemplateNamedByResource_IsFollowed()
    {
        Write("View.axaml", View(Items("", "ItemTemplate=\"{StaticResource Row}\""),
            $"<UserControl.Resources><DataTemplate x:Key=\"Row\" x:DataType=\"m:PlainItem\">{PanelRoot}</DataTemplate></UserControl.Resources>"));

        AssertUnnamed(Run());
    }

    /// <summary>An item template the list's theme sets, written as the setter's content, as Avalonia's themes write theirs.</summary>
    [Fact]
    public void AnItemTemplateTheListsThemeSets_IsFollowed()
    {
        Write("View.axaml", View(Items("", "Theme=\"{StaticResource Rows}\""),
            "<UserControl.Resources><ControlTheme x:Key=\"Rows\" TargetType=\"ListBox\"><Setter Property=\"ItemTemplate\">"
            + $"<DataTemplate x:DataType=\"m:PlainItem\">{PanelRoot}</DataTemplate></Setter></ControlTheme></UserControl.Resources>"));

        AssertUnnamed(Run());
    }

    // ── Named by the row itself: a style or its theme ──────────────────────────

    /// <summary>⭐ The fix the finding asks for. Measured: "Alpha".</summary>
    [Fact]
    public void AStyleForTheRowTypeInTheListsStyles_NamesThem()
    {
        Write("View.axaml", View(Items(Template(PanelRoot) + $"<ListBox.Styles>{NamingStyle("ListBoxItem")}</ListBox.Styles>")));

        AssertNamed(Run());
    }

    [Fact]
    public void AStyleInAnAncestorsStyles_NamesThem()
    {
        Write("View.axaml", View($"<Border>{List()}</Border>", $"<UserControl.Styles>{NamingStyle("ListBoxItem")}</UserControl.Styles>"));

        AssertNamed(Run());
    }

    [Fact]
    public void AStyleInTheApplication_NamesThem()
    {
        Write("App.axaml", $"<Application {Header}><Application.Styles>{NamingStyle("ListBoxItem")}</Application.Styles></Application>");
        Write("View.axaml", View(List()));

        AssertNamed(Run());
    }

    [Fact]
    public void AStyleTheApplicationIncludes_NamesThem()
    {
        Write("App.axaml", $"<Application {Header}><Application.Styles><StyleInclude Source=\"/Styles/Rows.axaml\" /></Application.Styles></Application>");
        Write("Styles/Rows.axaml", $"<Styles {Header}>{NamingStyle("ListBoxItem")}</Styles>");
        Write("View.axaml", View(List()));

        AssertNamed(Run());
    }

    /// <summary>A type selector matches exactly, so one for the base row misses a derived one. Measured: N1, N2 and N3.</summary>
    [Theory]
    [InlineData(":is(ListBoxItem)", true)]
    [InlineData("ComboBoxItem", true)]
    [InlineData("ListBoxItem", false)]
    public void AStyleNamesADerivedRowOnlyWhenItsSelectorPicksIt(string selector, bool named)
    {
        Write("View.axaml", View(Items(Template(PanelRoot, host: "ComboBox") + $"<ComboBox.Styles>{NamingStyle(selector)}</ComboBox.Styles>", host: "ComboBox")));

        XamlRuleResult result = Run();

        if (named)
        {
            AssertNamed(result);
        }
        else
        {
            Assert.Contains("ComboBoxItem containers", AssertUnnamed(result).Message, StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// Rows whose StyleKeyOverride borrows ListBoxItem's are picked by a type in that key's chain, never by their own
    /// type: :is() matches a type the style key is assignable to, read in TypeNameAndClassSelector.Evaluate at 12.1.3.
    /// </summary>
    [Theory]
    [InlineData(":is(ListBoxItem)", true)]
    [InlineData("ListBoxItem", true)]
    [InlineData(":is(m|KeyedRow)", false)]
    [InlineData("m|KeyedRow", false)]
    public void RowsThatBorrowTheirBasesStyleKey_ArePickedByThatKeyAlone(string selector, bool named)
    {
        Write("View.axaml", View(Items(Template(PanelRoot, host: "m:KeyedRowList") + $"<m:KeyedRowList.Styles>{NamingStyle(selector)}</m:KeyedRowList.Styles>", host: "m:KeyedRowList")));

        XamlRuleResult result = Run();

        if (named)
        {
            AssertNamed(result);
        }
        else
        {
            Assert.Contains("KeyedRow containers", AssertUnnamed(result).Message, StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// A theme for another row type names nothing, whether the list gives it to its rows or their theme is <c>BasedOn</c> it,
    /// and rows it does not apply to take their implicit theme. Measured under Fluent, Simple and Semi.
    /// </summary>
    [Fact]
    public void ARowThemeForAnotherType_NamesNothing()
    {
        const string Naming = "<Setter Property=\"AutomationProperties.Name\" Value=\"{Binding Label}\" />";
        const string ForAnother = "<ControlTheme KEY TargetType=\"ComboBoxItem\">" + Naming + "</ControlTheme>";
        static string Themed(string theme) => Items(Template(PanelRoot) + $"<ListBox.ItemContainerTheme>{theme}</ListBox.ItemContainerTheme>");

        Write("View.axaml", View(Themed(ForAnother.Replace("KEY ", "", StringComparison.Ordinal))));
        AssertUnnamed(Run());

        Write("View.axaml", View(Themed(ForAnother.Replace("KEY ", "", StringComparison.Ordinal)),
            $"<UserControl.Resources><ControlTheme x:Key=\"{{x:Type ListBoxItem}}\" TargetType=\"ListBoxItem\">{Naming}</ControlTheme></UserControl.Resources>"));
        AssertNamed(Run());

        Write("View.axaml", View(Themed("<ControlTheme TargetType=\"ListBoxItem\" BasedOn=\"{StaticResource Base}\" />"),
            $"<UserControl.Resources>{ForAnother.Replace("KEY", "x:Key=\"Base\"", StringComparison.Ordinal)}</UserControl.Resources>"));
        AssertUnnamed(Run());
    }

    /// <summary>
    /// A style for the rows' base may or may not name rows whose style key is returned other than by a <c>typeof</c>. Measured:
    /// one for <c>ListBoxItem</c> named rows whose <c>StyleKeyOverride</c> returned it through a field.
    /// </summary>
    [Fact]
    public void AStyleForABase_OfRowsWhoseStyleKeyIsNotRead_IsSkipped()
    {
        const string Host = "m:FieldKeyRowList";
        Write("View.axaml", View(Items(Template(PanelRoot, host: Host), host: Host)));
        AssertUnnamed(Run());

        Write("View.axaml", View(Items(Template(PanelRoot, host: Host) + $"<{Host}.Styles>{NamingStyle("ListBoxItem")}</{Host}.Styles>", host: Host)));
        Assert.Contains("which is not read", AssertSkipped(Run()).Reason, StringComparison.Ordinal);
    }

    /// <summary>A selector with a state, a class or a context may name some rows, or rows in some places. Measured: ":selected" named only the selected row.</summary>
    [Theory]
    [InlineData("ListBoxItem:selected")]
    [InlineData("ListBoxItem.special")]
    [InlineData("ListBox > ListBoxItem")]
    [InlineData("ListBox.people ListBoxItem")]
    public void AStyleThatPicksTheRowsOnlySometimes_IsSkipped(string selector)
    {
        Write("View.axaml", View(Items(Template(PanelRoot) + $"<ListBox.Styles>{NamingStyle(selector)}</ListBox.Styles>")));

        XamlSkip skip = AssertSkipped(Run());

        Assert.Contains("only in some state or some places", skip.Reason, StringComparison.Ordinal);
    }

    /// <summary>One alternative that is the row type alone is enough.</summary>
    [Fact]
    public void AnAlternativeThatIsTheRowTypeAlone_NamesThem()
    {
        Write("View.axaml", View(Items(Template(PanelRoot) + $"<ListBox.Styles>{NamingStyle("TabItem.special, ListBoxItem")}</ListBox.Styles>")));

        AssertNamed(Run());
    }

    /// <summary>A nested style's <c>^</c> is its parent's selector, and a state on it applies sometimes.</summary>
    [Fact]
    public void ANestedStyleWithAState_IsSkipped()
    {
        Write("View.axaml", View(Items(Template(PanelRoot)
            + "<ListBox.Styles><Style Selector=\"ListBoxItem\"><Style Selector=\"^:selected\">"
            + "<Setter Property=\"AutomationProperties.Name\" Value=\"{Binding Label}\" /></Style></Style></ListBox.Styles>")));

        XamlSkip skip = AssertSkipped(Run());

        Assert.Contains("only in some state or some places", skip.Reason, StringComparison.Ordinal);
    }

    /// <summary>An empty name is not a name. Measured: a style setting "" left the row to <c>ToString()</c>.</summary>
    [Fact]
    public void AStyleSettingABlankName_DoesNotNameThem()
    {
        Write("View.axaml", View(Items(Template(PanelRoot)
            + "<ListBox.Styles><Style Selector=\"ListBoxItem\"><Setter Property=\"AutomationProperties.Name\" Value=\"\" /></Style></ListBox.Styles>")));

        AssertUnnamed(Run());
    }

    /// <summary>The setter's other spellings count: the property in parentheses or in a Setter.Property element, and the value as content.</summary>
    [Theory]
    [InlineData("<Setter Property=\"(AutomationProperties.Name)\" Value=\"{Binding Label}\" />")]
    [InlineData("<Setter Value=\"{Binding Label}\"><Setter.Property>AutomationProperties.Name</Setter.Property></Setter>")]
    [InlineData("<Setter Property=\"AutomationProperties.Name\"><Binding Path=\"Label\" /></Setter>")]
    [InlineData("<Setter Property=\"AutomationProperties.Name\"><Setter.Value><Binding Path=\"Label\" /></Setter.Value></Setter>")]
    [InlineData("<Setter Property=\"AutomationProperties.LabeledBy\" Value=\"{Binding #Caption}\" />")]
    public void TheSettersOtherSpellings_Count(string setter)
    {
        Write("View.axaml", View(Items(Template(PanelRoot) + $"<ListBox.Styles><Style Selector=\"ListBoxItem\">{setter}</Style></ListBox.Styles>")));

        AssertNamed(Run());
    }

    /// <summary>A style in another view reaches this one only if that view hosts it, which markup does not show.</summary>
    [Fact]
    public void AStyleInAnotherView_IsSkipped()
    {
        Write("Shell.axaml", View("<ContentControl />", $"<UserControl.Styles>{NamingStyle("ListBoxItem")}</UserControl.Styles>"));
        Write("View.axaml", View(List()));

        XamlSkip skip = AssertSkipped(Run());

        Assert.Contains("Shell.axaml", skip.Reason, StringComparison.Ordinal);
        Assert.Contains("depends on where the view is placed", skip.Reason, StringComparison.Ordinal);
    }

    /// <summary>In one file, containment is visible: a style beside the list does not reach it.</summary>
    [Fact]
    public void AStyleBesideTheListInTheSameFile_DoesNotReachIt()
    {
        Write("View.axaml", View($"<StackPanel><Border><Border.Styles>{NamingStyle("ListBoxItem")}</Border.Styles></Border>{List()}</StackPanel>"));

        AssertUnnamed(Run());
    }

    /// <summary>A style that changes the list's template or the rows' theme is not evaluated.</summary>
    [Theory]
    [InlineData("<Style Selector=\"ListBox\"><Setter Property=\"ItemTemplate\" Value=\"{StaticResource Other}\" /></Style>", "ItemTemplate")]
    [InlineData("<Style Selector=\"ListBoxItem\"><Setter Property=\"Theme\" Value=\"{StaticResource Other}\" /></Style>", "Theme")]
    public void AStyleThatChangesWhatAppliesToTheRows_IsSkipped(string style, string property)
    {
        Write("View.axaml", View($"<StackPanel><StackPanel.Styles>{style}</StackPanel.Styles>{List()}</StackPanel>"));

        XamlSkip skip = AssertSkipped(Run());

        Assert.Contains($"sets {property}", skip.Reason, StringComparison.Ordinal);
    }

    /// <summary>The container theme names them. Measured: "Alpha".</summary>
    [Fact]
    public void AnItemContainerTheme_NamesThem()
    {
        Write("View.axaml", View(Items(Template(PanelRoot)
            + "<ListBox.ItemContainerTheme><ControlTheme TargetType=\"ListBoxItem\" BasedOn=\"{StaticResource {x:Type ListBoxItem}}\">"
            + "<Setter Property=\"AutomationProperties.Name\" Value=\"{Binding Label}\" /></ControlTheme></ListBox.ItemContainerTheme>")));

        AssertNamed(Run());
    }

    /// <summary>A container theme names them in the setter's other spellings too: the property in parentheses, or in a Setter.Property element.</summary>
    [Theory]
    [InlineData("<Setter Property=\"(AutomationProperties.Name)\" Value=\"{Binding Label}\" />")]
    [InlineData("<Setter Value=\"{Binding Label}\"><Setter.Property>AutomationProperties.Name</Setter.Property></Setter>")]
    public void AnItemContainerThemeInTheSettersOtherSpellings_NamesThem(string setter)
    {
        Write("View.axaml", View(Items(Template(PanelRoot)
            + "<ListBox.ItemContainerTheme><ControlTheme TargetType=\"ListBoxItem\" BasedOn=\"{StaticResource {x:Type ListBoxItem}}\">"
            + setter + "</ControlTheme></ListBox.ItemContainerTheme>")));

        AssertNamed(Run());
    }

    /// <summary>
    /// The list's own properties, and a <c>TextBlock</c>'s text, are read after its type or a base, as the XAML
    /// compiler takes them, and after another owner only where that owner holds the same property, through a binding,
    /// the one value the compiler takes there: measured, a list written <c>ComboBox.ItemsSource="{Binding Rows}"</c>,
    /// or with it as a property element, generated rows that its item template's root named nothing on, one given
    /// <c>ComboBox.ItemContainerTheme="{DynamicResource Named}"</c>, either way, took the name that theme's setter
    /// bound, and rows whose item template's root was <c>&lt;TextBlock SelectableTextBlock.Text="{Binding Label}"/&gt;</c>
    /// were named by their labels. After an owner that holds another property they are that owner's.
    /// </summary>
    [Fact]
    public void PropertiesWrittenAfterAnOwner_CountWhereThatOwnerHoldsThem()
    {
        static void AssertNotASubject(XamlRuleResult result)
        {
            Assert.Equal(0, result.Inspected);
            Assert.Empty(result.Findings);
            Assert.Empty(result.Skipped);
        }

        Write("View.axaml", View($"<ListBox ComboBox.ItemsSource=\"{{Binding Rows}}\">{Template(PanelRoot)}</ListBox>"));
        AssertUnnamed(Run());
        Write("View.axaml", View($"<ListBox><ComboBox.ItemsSource><Binding Path=\"Rows\" /></ComboBox.ItemsSource>{Template(PanelRoot)}</ListBox>"));
        AssertUnnamed(Run());
        Write("View.axaml", View($"<ListBox ComboBox.ItemsSource=\"Rows\">{Template(PanelRoot)}</ListBox>"));
        AssertNotASubject(Run());

        const string Named = "<UserControl.Resources><ControlTheme x:Key=\"Named\" TargetType=\"ListBoxItem\">"
                             + "<Setter Property=\"AutomationProperties.Name\" Value=\"{Binding Label}\" /></ControlTheme></UserControl.Resources>";
        Write("View.axaml", View(List(attributes: "ComboBox.ItemContainerTheme=\"{DynamicResource Named}\""), Named));
        AssertNamed(Run());
        Write("View.axaml", View(Items(Template(PanelRoot) + "<ComboBox.ItemContainerTheme><DynamicResource ResourceKey=\"Named\" /></ComboBox.ItemContainerTheme>"), Named));
        AssertNamed(Run());
        Write("View.axaml", View(List(attributes: "Paint.ItemContainerTheme=\"{DynamicResource Named}\""), Named));
        AssertUnnamed(Run());

        Write("View.axaml", View(List("<TextBlock SelectableTextBlock.Text=\"{Binding Label}\" />")));
        AssertNamed(Run());
        Write("View.axaml", View(List("<TextBlock><SelectableTextBlock.Text><Binding Path=\"Label\" /></SelectableTextBlock.Text></TextBlock>")));
        AssertNamed(Run());
        Write("View.axaml", View(List("<TextBlock SelectableTextBlock.Text=\"Label\" />")));
        AssertUnnamed(Run());
        Write("View.axaml", View(List("<TextBlock><Wrapping.Text>Label</Wrapping.Text></TextBlock>")));
        AssertUnnamed(Run());
        Write("View.axaml", View(List("<TextBlock Unknowable.Text=\"{Binding Label}\" />")));
        Assert.Contains("whether it does could not be read", AssertSkipped(Run()).Reason, StringComparison.Ordinal);

        Write("View.axaml", View("<ListBox ItemsControl.ItemsSource=\"{Binding Rows}\" ItemsControl.DisplayMemberBinding=\"{Binding Label}\" />"));
        AssertNamed(Run());

        Write("View.axaml", View(List("<TextBlock TextBlock.Text=\"{Binding Label}\" />")));
        AssertNamed(Run());

        Write("View.axaml", View(Items("", "Control.Theme=\"{StaticResource Rows}\""),
            "<UserControl.Resources><ControlTheme x:Key=\"Rows\" TargetType=\"ListBox\"><Setter Property=\"ItemTemplate\">"
            + $"<DataTemplate x:DataType=\"m:PlainItem\">{PanelRoot}</DataTemplate></Setter></ControlTheme></UserControl.Resources>"));
        AssertUnnamed(Run());

        Write("View.axaml", View("<ListBox ItemsSource=\"{Binding Rows}\" Wrapping.DisplayMemberBinding=\"{Binding Label}\" />"));
        AssertSkipped(Run());
        Write("View.axaml", View("<ListBox ItemsSource=\"{Binding Rows}\"><Wrapping.DisplayMemberBinding><Binding Path=\"Label\" /></Wrapping.DisplayMemberBinding></ListBox>"));
        AssertSkipped(Run());

        Write("View.axaml", View("<ListBox Wrapping.ItemsSource=\"{Binding Rows}\" DisplayMemberBinding=\"{Binding Label}\" />"));
        AssertNotASubject(Run());
    }

    /// <summary>
    /// A property written after an owner whose type does not resolve may be the list's own, wherever the rule reads one:
    /// its source, and what names its rows where the list's theme would give it otherwise. Each is said, not guessed.
    /// </summary>
    [Fact]
    public void AnOwnerThatCannotBeRead_IsSkipped()
    {
        Write("View.axaml", View("<ListBox Unknowable.ItemsSource=\"{Binding Rows}\" />"));
        AssertSkipped(Run());

        static string ListTheme(string setter) =>
            $"<UserControl.Resources><ControlTheme x:Key=\"{{x:Type ListBox}}\" TargetType=\"ListBox\">{setter}</ControlTheme></UserControl.Resources>";
        Write("View.axaml", View("<ListBox ItemsSource=\"{Binding Rows}\" Unknowable.DisplayMemberBinding=\"{Binding Label}\" />",
            ListTheme("<Setter Property=\"DisplayMemberBinding\" Value=\"{Binding Label}\" />")));
        AssertSkipped(Run());
        Write("View.axaml", View("<ListBox ItemsSource=\"{Binding Rows}\" Unknowable.ItemTemplate=\"{StaticResource Other}\" />",
            ListTheme($"<Setter Property=\"ItemTemplate\"><DataTemplate x:DataType=\"m:PlainItem\">{TextRoot}</DataTemplate></Setter>")));
        AssertSkipped(Run());

        // A Text after an owner whose class constructor fails in the rule's process.
        Write("View.axaml", View(List("<TextBlock UnreadableTextBlock.Text=\"{Binding Label}\" />")));
        Assert.Contains("could not be read", AssertSkipped(Run()).Reason, StringComparison.Ordinal);
    }

    /// <summary>
    /// A <c>TextBlock</c> that gives its Text two ways, or its Text beside inline content, decides nothing: the
    /// framework applies each in turn; measured, rows whose item template's root was
    /// <c>&lt;TextBlock Text="" SelectableTextBlock.Text="{Binding Label}"/&gt;</c> were named by their labels.
    /// </summary>
    [Theory]
    [InlineData("<TextBlock Text=\"\" SelectableTextBlock.Text=\"{Binding Label}\" />")]
    [InlineData("<TextBlock SelectableTextBlock.Text=\"{Binding Label}\" Text=\"\" />")]
    [InlineData("<TextBlock Text=\"\"><SelectableTextBlock.Text><Binding Path=\"Label\" /></SelectableTextBlock.Text></TextBlock>")]
    [InlineData("<TextBlock Text=\"\"><TextBlock.Text><Binding Path=\"Label\" /></TextBlock.Text></TextBlock>")]
    [InlineData("<TextBlock Text=\"\">Label</TextBlock>")]
    public void ATextGivenTwoWays_DecidesNothing(string root)
    {
        Write("View.axaml", View(List(root)));
        Assert.Contains("which the framework applies in turn", AssertSkipped(Run()).Reason, StringComparison.Ordinal);
    }

    /// <summary>
    /// The row theme names the rows by the last of <c>AutomationProperties</c>' own setters, whatever another owner's
    /// attached <c>Name</c> is set after it: measured, rows whose theme set <c>AutomationProperties.Name</c> and then a
    /// consumer's <c>NameTag.Name</c> were named by their labels, as were rows whose theme set only the latter, over a
    /// base that set the former.
    /// </summary>
    [Fact]
    public void AnotherOwnersNameAfterTheAutomationName_DoesNotHideIt()
    {
        const string Naming = "<Setter Property=\"AutomationProperties.Name\" Value=\"{Binding Label}\" />";
        const string Tagging = "<Setter Property=\"NameTag.Name\" Value=\"tag\" />";
        Write("View.axaml", View(Items(Template(PanelRoot)
            + $"<ListBox.ItemContainerTheme><ControlTheme TargetType=\"ListBoxItem\">{Naming}{Tagging}</ControlTheme></ListBox.ItemContainerTheme>")));
        AssertNamed(Run());

        Write("View.axaml", View(Items(Template(PanelRoot)
                + $"<ListBox.ItemContainerTheme><ControlTheme TargetType=\"ListBoxItem\" BasedOn=\"{{StaticResource Base}}\">{Tagging}</ControlTheme></ListBox.ItemContainerTheme>"),
            $"<UserControl.Resources><ControlTheme x:Key=\"Base\" TargetType=\"ListBoxItem\">{Naming}</ControlTheme></UserControl.Resources>"));
        AssertNamed(Run());

        Write("View.axaml", View(Items(Template(PanelRoot)
            + $"<ListBox.ItemContainerTheme><ControlTheme TargetType=\"ListBoxItem\">{Tagging}</ControlTheme></ListBox.ItemContainerTheme>")));
        AssertUnnamed(Run());

        // An owner is the type its prefix names: AutomationProperties in another namespace is another type's, through
        // using: or a URI an assembly maps, one in a URI none maps is not decided, and Avalonia's through either is Avalonia's.
        static string RowTheme(string setters) =>
            $"<ListBox.ItemContainerTheme><ControlTheme TargetType=\"ListBoxItem\">{setters}</ControlTheme></ListBox.ItemContainerTheme>";
        const string Theirs = "xmlns:alt=\"using:XamlQuality.Tests.Rules.ItemFakes.Alt\" Property=\"alt:AutomationProperties.Name\"";
        Write("View.axaml", View(Items(Template(PanelRoot) + RowTheme(Naming + "<Setter " + Theirs + " Value=\"{x:Null}\" />"))));
        AssertNamed(Run());
        Write("View.axaml", View(Items(Template(PanelRoot) + RowTheme("<Setter " + Theirs + " Value=\"{Binding Label}\" />"))));
        AssertUnnamed(Run());
        Write("View.axaml", View(Items(Template(PanelRoot)
            + RowTheme("<Setter xmlns:u=\"https://example.test/alt\" Property=\"u:AutomationProperties.Name\" Value=\"{Binding Label}\" />"))));
        AssertSkipped(Run());
        Write("View.axaml", View(Items(Template(PanelRoot)
            + RowTheme("<Setter xmlns:a=\"using:Avalonia.Automation\" Property=\"a:AutomationProperties.Name\" Value=\"{Binding Label}\" />"))));
        AssertNamed(Run());
        Write("View.axaml", View(Items(Template(PanelRoot)
            + RowTheme("<Setter xmlns:a=\"https://example.test/automation\" Property=\"a:AutomationProperties.Name\" Value=\"{Binding Label}\" />"))));
        AssertNamed(Run());
        Write("View.axaml", View(Items(Template(PanelRoot)
            + RowTheme("<Setter xmlns:a=\"https://example.test/mapped\" Property=\"a:AutomationProperties.Name\" Value=\"{Binding Label}\" />"))));
        AssertUnnamed(Run());

        // So it is in a style for the row type: measured, a Style for ListBoxItem in the list's Styles that set a consumer's
        // AutomationProperties.Name, in a URI its XmlnsDefinition maps, left every row named by its item's ToString().
        static string RowStyle(string setter) => "<ListBox.Styles><Style Selector=\"ListBoxItem\">" + setter + "</Style></ListBox.Styles>";
        foreach (string value in (string[])["{Binding Label}", "Named"])
        {
            Write("View.axaml", View(Items(Template(PanelRoot)
                + RowStyle("<Setter xmlns:u=\"https://example.test/alt\" Property=\"u:AutomationProperties.Name\" Value=\"" + value + "\" />"))));
            AssertSkipped(Run());
        }

        Write("View.axaml", View(Items(Template(PanelRoot) + RowStyle(Naming))));
        AssertNamed(Run());

        // Beside Avalonia's, whatever else such a style sets, the rows are named.
        Write("View.axaml", View(Items(Template(PanelRoot)
            + RowStyle("<Setter xmlns:u=\"https://example.test/alt\" Property=\"u:AutomationProperties.Name\" Value=\"{Binding Label}\" />" + Naming))));
        AssertNamed(Run());
    }

    /// <summary>
    /// A Text written after an owner is the <c>TextBlock</c>'s own where the field the XAML compiler takes for it holds
    /// the <c>TextBlock</c>'s: measured, rows whose item template's root was <c>&lt;TextBlock TextAlias.Text="Named"/&gt;</c>,
    /// where <c>TextAlias</c> is a static class whose field holds a <c>TextBlock</c>'s Text, with accessors, were named
    /// <c>Named</c>, and rows whose root was <c>&lt;TextBlock ShadowTextBlock.Text="{Binding Label}"/&gt;</c>, where
    /// <c>ShadowTextBlock</c> derives from <c>TextBlock</c> and hides its field with one of another property, were named by
    /// their labels.
    /// </summary>
    [Fact]
    public void ATextAfterAnOwner_IsTheTextBlocksWhereTheCompilersFieldHoldsIt()
    {
        Write("View.axaml", View(List("<TextBlock TextAlias.Text=\"Named\" />")));
        AssertNamed(Run());
        Write("View.axaml", View(List("<TextBlock ShadowTextBlock.Text=\"{Binding Label}\" />")));
        AssertNamed(Run());
    }

    [Fact]
    public void AnItemContainerThemeNamedByResource_NamesThem()
    {
        Write("View.axaml", View(List(attributes: "ItemContainerTheme=\"{StaticResource Row}\""),
            "<UserControl.Resources><ControlTheme x:Key=\"Row\" TargetType=\"ListBoxItem\">"
            + "<Setter Property=\"AutomationProperties.Name\" Value=\"{Binding Label}\" /></ControlTheme></UserControl.Resources>"));

        AssertNamed(Run());
    }

    [Fact]
    public void AnImplicitRowThemeInAnAncestor_NamesThem()
    {
        Write("View.axaml", View(List(),
            "<UserControl.Resources><ControlTheme x:Key=\"{x:Type ListBoxItem}\" TargetType=\"ListBoxItem\">"
            + "<Setter Property=\"AutomationProperties.Name\" Value=\"{Binding Label}\" /></ControlTheme></UserControl.Resources>"));

        AssertNamed(Run());
    }

    [Fact]
    public void ANameInheritedThroughBasedOn_Counts()
    {
        Write("View.axaml", View(List(attributes: "ItemContainerTheme=\"{StaticResource Derived}\""),
            "<UserControl.Resources>"
            + "<ControlTheme x:Key=\"Base\" TargetType=\"ListBoxItem\"><Setter Property=\"AutomationProperties.Name\" Value=\"{Binding Label}\" /></ControlTheme>"
            + "<ControlTheme x:Key=\"Derived\" TargetType=\"ListBoxItem\" BasedOn=\"{StaticResource Base}\"><Setter Property=\"Padding\" Value=\"2\" /></ControlTheme>"
            + "</UserControl.Resources>"));

        AssertNamed(Run());
    }

    /// <summary>A name the theme sets in a nested style applies in some state only.</summary>
    [Fact]
    public void AContainerThemeThatNamesThemOnlyInAState_IsSkipped()
    {
        Write("View.axaml", View(Items(Template(PanelRoot)
            + "<ListBox.ItemContainerTheme><ControlTheme TargetType=\"ListBoxItem\"><Style Selector=\"^:selected\">"
            + "<Setter Property=\"AutomationProperties.Name\" Value=\"{Binding Label}\" /></Style></ControlTheme></ListBox.ItemContainerTheme>")));

        XamlSkip skip = AssertSkipped(Run());

        Assert.Contains("applies only in some state", skip.Reason, StringComparison.Ordinal);
    }

    /// <summary>An implicit row theme in another view reaches this one only if that view hosts it.</summary>
    [Fact]
    public void AnImplicitRowThemeInAnotherView_IsSkipped()
    {
        Write("Shell.axaml", View("<ContentControl />",
            "<UserControl.Resources><ControlTheme x:Key=\"{x:Type ListBoxItem}\" TargetType=\"ListBoxItem\">"
            + "<Setter Property=\"AutomationProperties.Name\" Value=\"{Binding Label}\" /></ControlTheme></UserControl.Resources>"));
        Write("View.axaml", View(List()));

        XamlSkip skip = AssertSkipped(Run());

        Assert.Contains("depends on where the view is placed", skip.Reason, StringComparison.Ordinal);
    }

    // ── The items' type, read from the ItemsSource binding ─────────────────────

    /// <summary>
    /// With no item template, each row shows its item's <c>ToString()</c> in a text block, and the items' type is the one the
    /// binding's path reads through the view's <c>x:DataType</c>. Measured for list and tab rows under Fluent, Simple and
    /// Semi; a combo row's presenter is a list row's, by the themes' sources.
    /// </summary>
    [Theory]
    [InlineData("ListBox", "ListBoxItem")]
    [InlineData("ComboBox", "ComboBoxItem")]
    [InlineData("TabControl", "TabItem")]
    public void WithNoItemTemplate_ItemsWhoseTypeWritesNoToString_AreReported(string host, string row)
    {
        Write("View.axaml", TypedView(Bound("{Binding Plain}", host: host)));

        string message = AssertUnnamed(Run()).Message;

        Assert.Contains(
            $"Nothing names the {row} containers this {host} generates from ItemsSource but each item's ToString(), because no "
            + "ItemTemplate is declared and no data template in reach is chosen for its items", message, StringComparison.Ordinal);
        Assert.Contains("Its items are PlainItem, by its ItemsSource binding {Binding Plain} and the x:DataType at View.axaml:1.", message, StringComparison.Ordinal);
        Assert.Contains("\"XamlQuality.Tests.Rules.ItemFakes.PlainItem\"", message, StringComparison.Ordinal);
    }

    [Fact]
    public void WithNoItemTemplate_ARecordsItems_AreReported()
    {
        Write("View.axaml", TypedView(Bound("{Binding Records}")));

        Assert.Contains("RecordItem is a record", AssertUnnamed(Run()).Message, StringComparison.Ordinal);
    }

    /// <summary>A type's own <c>ToString()</c>, an enum's member and a string are what each row shows. Measured.</summary>
    [Theory]
    [InlineData("Named")]
    [InlineData("Modes")]
    [InlineData("Texts")]
    public void WithNoItemTemplate_ItemsWhoseToStringNamesThem_AreClean(string property)
    {
        Write("View.axaml", TypedView(Bound($"{{Binding {property}}}")));

        AssertNamed(Run());
    }

    /// <summary>What the items' concrete types are is not in the markup, wherever their declared type is read from.</summary>
    [Theory]
    [InlineData("Interfaces", "and its items' type, by its ItemsSource binding {Binding Interfaces} and the x:DataType at View.axaml:1, is IItem, an interface")]
    [InlineData("Objects", "is object, which every item is")]
    [InlineData("Bases", "DerivedItem derives from BaseItem")]
    [InlineData("Controls", "The items are controls")]
    public void WithNoItemTemplate_ItemsWhoseTypeSaysNothingOfThem_AreSkipped(string property, string why)
    {
        Write("View.axaml", TypedView(Bound($"{{Binding {property}}}")));

        Assert.Contains(why, AssertSkipped(Run()).Reason, StringComparison.Ordinal);
    }

    /// <summary>An item template that declares no data type presents the items its control is given, as the XAML compiler infers.</summary>
    [Theory]
    [InlineData("Plain", false)]
    [InlineData("Named", true)]
    public void AnItemTemplateWithNoDataType_TakesTheItemsSourcesType(string property, bool named)
    {
        Write("View.axaml", TypedView(Bound($"{{Binding {property}}}",
            $"<ListBox.ItemTemplate><DataTemplate>{PanelRoot}</DataTemplate></ListBox.ItemTemplate>")));

        XamlRuleResult result = Run();

        if (named)
        {
            AssertNamed(result);
        }
        else
        {
            string message = AssertUnnamed(result).Message;
            Assert.Contains(
                "because the root of the item template at View.axaml:1, a StackPanel, declares no name. Its items are PlainItem, by "
                + "its ItemsSource binding {Binding Plain} and the x:DataType at View.axaml:1.", message, StringComparison.Ordinal);
            Assert.Contains("Bind AutomationProperties.Name to what each item shows, on the template's root", message, StringComparison.Ordinal);
        }
    }

    /// <summary>Every spelling of a compiled binding, and every path the rule reads, reaches the same items.</summary>
    [Theory]
    [InlineData("{Binding Path=Plain}")]
    [InlineData("{CompiledBinding Plain}")]
    [InlineData("{Binding Plain, Mode=OneWay}")]
    [InlineData("{Binding Path='Plain'}")]
    [InlineData("{Binding Inner.Plain}")]
    [InlineData("{Binding Typed}")]
    [InlineData("{Binding Sequence}")]
    public void TheBindingsSpellingsAndPaths_ReadTheItems(string source)
    {
        Write("View.axaml", TypedView(Bound(source)));

        AssertUnnamed(Run());
    }

    [Fact]
    public void ABindingWrittenAsAnElement_ReadsTheItems()
    {
        Write("View.axaml", TypedView("<ListBox><ListBox.ItemsSource><Binding Path=\"Plain\" /></ListBox.ItemsSource></ListBox>"));

        AssertUnnamed(Run());
    }

    /// <summary>A cast in the path starts it again at the cast's type, whatever comes before it.</summary>
    [Fact]
    public void ACastInThePath_StartsItAtTheCastsType()
    {
        Write("View.axaml", TypedView(Bound("{Binding $parent[ItemsControl].((m:ListsModel)DataContext).Plain}"), dataType: "m:HolderModel"));

        Assert.Contains("and the cast to ListsModel in its path.", AssertUnnamed(Run()).Message, StringComparison.Ordinal);
    }

    /// <summary>A step is the most derived property of its name, an interface's include those it inherits, and no step reads the data type itself.</summary>
    [Theory]
    [InlineData("m:ShadowModel", "{Binding Shadowed}")]
    [InlineData("m:IDerivedSource", "{Binding Plain}")]
    [InlineData("m:PlainItems", "{Binding}")]
    public void APathsStep_IsThePropertyTheCompilerTakes(string dataType, string source)
    {
        Write("View.axaml", TypedView(Bound(source), dataType: dataType));

        AssertUnnamed(Run());
    }

    /// <summary>The data type a binding reads against is the nearest: on the list, an ancestor, or a data template's.</summary>
    [Theory]
    [InlineData("<ListBox x:DataType=\"m:ListsModel\" ItemsSource=\"{Binding Plain}\" />", "the x:DataType at View.axaml:1")]
    [InlineData("<Border x:DataType=\"m:ListsModel\"><ListBox ItemsSource=\"{Binding Plain}\" /></Border>", "the x:DataType at View.axaml:1")]
    [InlineData(
        "<ContentControl><ContentControl.ContentTemplate><DataTemplate DataType=\"m:ListsModel\"><ListBox ItemsSource=\"{Binding Plain}\" />"
        + "</DataTemplate></ContentControl.ContentTemplate></ContentControl>",
        "the DataType of the data template at View.axaml:1")]
    public void TheNearestDataType_IsRead(string body, string from)
    {
        Write("View.axaml", TypedView(body, dataType: "m:HolderModel"));

        Assert.Contains(from, AssertUnnamed(Run()).Message, StringComparison.Ordinal);
    }

    /// <summary>An item template that declares no data type takes the items of the control it templates, as the compiler infers them.</summary>
    [Fact]
    public void AListInTheItemTemplateOfAnother_ReadsThatOnesItems()
    {
        Write("View.axaml", TypedView(
            "<ItemsControl ItemsSource=\"{Binding Models}\"><ItemsControl.ItemTemplate><DataTemplate>"
            + Bound("{Binding Plain}")
            + "</DataTemplate></ItemsControl.ItemTemplate></ItemsControl>", dataType: "m:HolderModel"));

        Assert.Contains("and the items of the ItemsControl at View.axaml:1.", AssertUnnamed(Run()).Message, StringComparison.Ordinal);
    }

    /// <summary>What the rule cannot read the items' type through is named, never guessed.</summary>
    [Theory]
    [InlineData("{ReflectionBinding Plain}", "a ReflectionBinding, which reads whatever its data context is at run time")]
    [InlineData("{Binding Plain, Converter={StaticResource Pick}}", "sets Converter, which this rule does not evaluate")]
    [InlineData("{Binding Plain, FallbackValue={x:Null}}", "sets FallbackValue, which this rule does not evaluate")]
    [InlineData("{Binding Plain[0]}", "its ItemsSource binding's path, Plain[0], is not one this rule reads")]
    [InlineData("{Binding #Other.ItemsSource}", "is not one this rule reads")]
    [InlineData("{Binding Missing}", "reads Missing on ListsModel, by the x:DataType at View.axaml:1, which has no public property of that name")]
    [InlineData("{Binding Untyped}", "which is no IEnumerable<T>")]
    [InlineData("{Binding Both}", "which enumerates 2 types of item")]
    [InlineData("{StaticResource Rows}", "its ItemsSource is {StaticResource Rows}, which is not a binding this rule reads")]
    [InlineData("{Binding ((m:Nowhere)DataContext).Plain}", "the cast in its ItemsSource binding's path, to m:Nowhere,")]
    public void AnItemsSourceTheRuleCannotRead_IsSkipped(string source, string why)
    {
        Write("View.axaml", TypedView(Bound(source)));

        XamlSkip skip = AssertSkipped(Run());

        Assert.Contains("No ItemTemplate is declared", skip.Reason, StringComparison.Ordinal);
        Assert.Contains(why, skip.Reason, StringComparison.Ordinal);
    }

    /// <summary>A plain binding where compiled bindings are off is a reflection one; a compiled one is still compiled.</summary>
    [Theory]
    [InlineData("{Binding Plain}", false)]
    [InlineData("{CompiledBinding Plain}", true)]
    public void CompileBindingsOff_MakesAPlainBindingAReflectionOne(string source, bool read)
    {
        Write("View.axaml", TypedView($"<Border x:CompileBindings=\"False\">{Bound(source)}</Border>"));

        XamlRuleResult result = Run();

        if (read)
        {
            AssertUnnamed(result);
        }
        else
        {
            Assert.Contains("x:CompileBindings is False at View.axaml:1", AssertSkipped(result).Reason, StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// A DataContext set on the way starts the binding at the type its own binding reads, against the data type around the
    /// element that sets it: measured on the list, around it, one inside another, and through a cast, with rows named by
    /// what that type's property holds.
    /// </summary>
    [Theory]
    [InlineData("<ListBox DataContext=\"{Binding Inner}\" ItemsSource=\"{Binding Plain}\" />", false)]
    [InlineData("<Border DataContext=\"{Binding Inner}\"><ListBox ItemsSource=\"{Binding Plain}\" /></Border>", false)]
    [InlineData("<Border DataContext=\"{CompiledBinding Inner.Deeper}\"><ListBox ItemsSource=\"{Binding Plain}\" /></Border>", true)]
    [InlineData("<Border DataContext=\"{Binding Inner}\"><ListBox DataContext=\"{Binding Deeper}\" ItemsSource=\"{Binding Plain}\" /></Border>", true)]
    [InlineData("<Border DataContext=\"{Binding $parent[UserControl].((m:ListsModel)DataContext).Inner}\"><ListBox ItemsSource=\"{Binding Plain}\" /></Border>", false)]
    [InlineData("<Border DataContext=\"{Binding}\"><ListBox ItemsSource=\"{Binding Plain}\" /></Border>", false)]
    [InlineData("<Border x:DataType=\"m:DeeperModel\" DataContext=\"{ReflectionBinding Inner.Deeper}\"><ListBox ItemsSource=\"{Binding Plain}\" /></Border>", true)]
    public void ADataContextOnTheWay_StartsTheBindingAtItsType(string body, bool named)
    {
        Write("View.axaml", TypedView(body));

        if (named)
        {
            AssertNamed(Run());
        }
        else
        {
            AssertUnnamed(Run());
        }
    }

    /// <summary>The message names the DataContext whose binding typed the items.</summary>
    [Fact]
    public void ItemsTypedThroughADataContext_SaySo()
    {
        Write("View.axaml", TypedView("<Border DataContext=\"{Binding Inner}\"><ListBox ItemsSource=\"{Binding Plain}\" /></Border>"));

        Assert.Contains("the DataContext {Binding Inner} of the Border at View.axaml:1", AssertUnnamed(Run()).Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// A DataContext whose type its binding does not show hides what the list's binding reads, and so does a template or a
    /// data template with no type. Measured: under one written as an element, or given a ReflectionBinding, a compiled
    /// binding does not load.
    /// </summary>
    [Theory]
    [InlineData("<Border DataContext=\"{ReflectionBinding Inner}\"><ListBox ItemsSource=\"{Binding Plain}\" /></Border>",
        "the Border at View.axaml:1 sets its DataContext, and that is {ReflectionBinding Inner}, a ReflectionBinding")]
    [InlineData("<Border DataContext=\"{Binding Inner, FallbackValue={x:Null}}\"><ListBox ItemsSource=\"{Binding Plain}\" /></Border>",
        "the Border at View.axaml:1 sets its DataContext, and that binding")]
    [InlineData("<Border DataContext=\"{StaticResource Model}\"><ListBox ItemsSource=\"{Binding Plain}\" /></Border>",
        "the Border at View.axaml:1 sets its DataContext, and that is {StaticResource Model}")]
    [InlineData("<Border DataContext=\"{Binding Nowhere}\"><ListBox ItemsSource=\"{Binding Plain}\" /></Border>",
        "the Border at View.axaml:1 sets its DataContext, and that binding {Binding Nowhere} reads Nowhere")]
    [InlineData("<Border><Border.DataContext><CompiledBinding Path=\"Inner\" /></Border.DataContext><ListBox ItemsSource=\"{Binding Plain}\" /></Border>",
        "the Border at View.axaml:1 sets its DataContext, in a way that says nothing of its type")]
    [InlineData("<Border><Border.DataContext><m:InnerModel /></Border.DataContext><ListBox ItemsSource=\"{Binding Plain}\" /></Border>",
        "the Border at View.axaml:1 sets its DataContext, in a way that says nothing of its type")]
    [InlineData(
        "<ContentControl><ContentControl.Template><ControlTemplate><ListBox ItemsSource=\"{Binding Plain}\" /></ControlTemplate>"
        + "</ContentControl.Template></ContentControl>",
        "it is inside a ControlTemplate at View.axaml:1")]
    [InlineData(
        "<ContentControl><ContentControl.ContentTemplate><DataTemplate><ListBox ItemsSource=\"{Binding Plain}\" /></DataTemplate>"
        + "</ContentControl.ContentTemplate></ContentControl>",
        "the data template at View.axaml:1 declares no data type")]
    public void WhereTheDataTypeIsNotRead_TheRowsAreSkipped(string body, string why)
    {
        Write("View.axaml", TypedView(body));

        Assert.Contains(why, AssertSkipped(Run()).Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void AnXDataTypeNoScannedAssemblyDefines_LeavesTheItemsUnread()
    {
        Write("View.axaml", TypedView(Bound("{Binding Plain}"), dataType: "m:Nowhere"));

        Assert.Contains("the x:DataType at View.axaml:1, m:Nowhere, does not resolve to one type", AssertSkipped(Run()).Reason, StringComparison.Ordinal);
    }

    // ── With no item template, a data template chosen by the items' type ───────

    /// <summary>
    /// A data template in the list's own DataTemplates that matches every item presents the rows: by its DataType, by the
    /// x:DataType that gives it one, or by a base of the items' type. Measured.
    /// </summary>
    [Theory]
    [InlineData("DataType=\"m:PlainItem\"")]
    [InlineData("x:DataType=\"m:PlainItem\"")]
    [InlineData("DataType=\"{x:Type m:PlainItem}\"")]
    [InlineData("DataType=\"x:Object\"")]
    public void ADataTemplateThatMatchesEveryItem_PresentsTheRows(string typed)
    {
        Write("View.axaml", TypedView(Bound("{Binding Plain}", $"<ListBox.DataTemplates>{DataTemplate(typed)}</ListBox.DataTemplates>")));

        AssertNamed(Run());
    }

    /// <summary>A DataTemplates collection refuses a data template with no DataType, so the markup throws as it loads. Measured.</summary>
    [Fact]
    public void ADataTemplateWithNoDataType_IsSkipped_AsMarkupThatDoesNotLoad()
    {
        Write("View.axaml", TypedView(Bound("{Binding Plain}", $"<ListBox.DataTemplates>{DataTemplate(string.Empty)}</ListBox.DataTemplates>")));

        Assert.Contains("has no DataType, which a DataTemplates collection refuses at 12.1.3", AssertSkipped(Run()).Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void ADataTemplateWhoseRootDeclaresNoName_LeavesTheRowsToToString()
    {
        Write("View.axaml", TypedView(Bound("{Binding Plain}",
            $"<ListBox.DataTemplates>{DataTemplate("DataType=\"m:PlainItem\"", PanelRoot)}</ListBox.DataTemplates>")));

        Assert.Contains(
            "because no ItemTemplate is declared, so the data template at View.axaml:1 is chosen for its items by their type, and "
            + "the root of the data template at View.axaml:1, a StackPanel, declares no name.",
            AssertUnnamed(Run()).Message, StringComparison.Ordinal);
    }

    /// <summary>A data template for another type is passed over, whether its DataType is written or an x:DataType gives it one.</summary>
    [Theory]
    [InlineData("DataType=\"m:NamedItem\"")]
    [InlineData("x:DataType=\"m:NamedItem\"")]
    public void ADataTemplateForAnotherType_IsPassedOver(string typed)
    {
        Write("View.axaml", TypedView(Bound("{Binding Plain}", $"<ListBox.DataTemplates>{DataTemplate(typed)}</ListBox.DataTemplates>")));

        Assert.Contains("no data template in reach is chosen for its items", AssertUnnamed(Run()).Message, StringComparison.Ordinal);
    }

    /// <summary>A row presents a control item as it is, whatever data template would match it.</summary>
    [Fact]
    public void ControlsAsItems_ArePresentedAsTheyAre_WhateverDataTemplateMatches()
    {
        Write("View.axaml", TypedView(Bound("{Binding Controls}", $"<ListBox.DataTemplates>{DataTemplate("DataType=\"x:Object\"")}</ListBox.DataTemplates>")));

        Assert.Contains("The items are controls", AssertSkipped(Run()).Reason, StringComparison.Ordinal);
    }

    /// <summary>The first data template that matches presents the rows, and none after it is asked.</summary>
    [Fact]
    public void TheFirstDataTemplateThatMatches_PresentsTheRows()
    {
        Write("View.axaml", TypedView(Bound("{Binding Plain}",
            "<ListBox.DataTemplates>" + DataTemplate("DataType=\"m:NamedItem\"") + DataTemplate("DataType=\"m:PlainItem\"", PanelRoot)
            + DataTemplate("DataType=\"x:Object\"") + "</ListBox.DataTemplates>")));

        AssertUnnamed(Run());
    }

    /// <summary>A data template that may match only some of the items, or whose matching is not read, leaves the rows undecided.</summary>
    [Theory]
    [InlineData("Opens", "<DataTemplate DataType=\"m:IItem\"><TextBlock Text=\"x\" /></DataTemplate>", "is for IItem, which some of the items may be")]
    [InlineData("Opens", "<DataTemplate DataType=\"m:Nowhere\"><TextBlock Text=\"x\" /></DataTemplate>", "is for m:Nowhere, which does not resolve to one type")]
    [InlineData("Opens", "<DataTemplate DataType=\"m:SubOpenItem\"><TextBlock Text=\"x\" /></DataTemplate>", "is for SubOpenItem, which some of the items may be")]
    [InlineData("Interfaces", "<DataTemplate DataType=\"m:OpenItem\"><TextBlock Text=\"x\" /></DataTemplate>", "is for OpenItem, which some of the items may be")]
    [InlineData("Plain", "<m:Locator />", "the Locator at View.axaml:1 is a data template whose own code decides which items it presents")]
    [InlineData("Plain", "<DataTemplate><DataTemplate.DataType>m:PlainItem</DataTemplate.DataType><TextBlock Text=\"x\" /></DataTemplate>",
        "gives its DataType as a property element, which is not read")]
    public void ADataTemplateThatMayMatchSomeItems_IsSkipped(string property, string template, string why)
    {
        Write("View.axaml", TypedView(Bound($"{{Binding {property}}}", $"<ListBox.DataTemplates>{template}</ListBox.DataTemplates>")));

        Assert.Contains(why, AssertSkipped(Run()).Reason, StringComparison.Ordinal);
    }

    /// <summary>
    /// A type written through a URI one of the scanned assemblies maps is the type that namespace holds: an item template's
    /// data type, a data template's, and a row theme's target. Measured for each, with rows named by what they show.
    /// </summary>
    [Fact]
    public void ATypeThroughAMappedUri_IsTheOneItsNamespaceHolds()
    {
        const string Uri = "xmlns:u=\"https://example.test/items\" ";
        static string Mapped(string body) => $"<UserControl {Header} {Uri}x:DataType=\"u:ListsModel\">{body}</UserControl>";

        Write("View.axaml", Mapped(List(PanelRoot, "u:PlainItem")));
        AssertUnnamed(Run());
        Write("View.axaml", Mapped(List(PanelRoot, "u:NamedItem")));
        AssertNamed(Run());

        Write("View.axaml", Mapped(Bound("{Binding Plain}")));
        AssertUnnamed(Run());
        Write("View.axaml", Mapped(Bound("{Binding Plain}",
            $"<ListBox.DataTemplates>{DataTemplate("DataType=\"u:PlainItem\"")}</ListBox.DataTemplates>")));
        AssertNamed(Run());
        Write("View.axaml", Mapped(Bound("{Binding Plain}",
            $"<ListBox.DataTemplates>{DataTemplate("DataType=\"u:NamedItem\"")}</ListBox.DataTemplates>")));
        AssertUnnamed(Run());

        // A name the URI's namespace does not hold is no type.
        Write("View.axaml", Mapped(List(PanelRoot, "u:Nowhere")));
        Assert.Contains("u:Nowhere, is not a type in the scanned assemblies", AssertSkipped(Run()).Reason, StringComparison.Ordinal);
    }

    /// <summary>
    /// A type the rule does not resolve may still be the items' own, written through a URI no assembly read maps, or none,
    /// where a consumer maps its namespace into the framework's. Measured: such a template presented them.
    /// </summary>
    [Theory]
    [InlineData("DataType=\"u:PlainItem\"", "is for u:PlainItem, which does not resolve to one type")]
    [InlineData("DataType=\"PlainItem\"", "is for PlainItem, which does not resolve to one type")]
    public void ADataTemplateForTheItemsOwnTypeThatDoesNotResolve_MayMatch(string typed, string why)
    {
        Write("View.axaml",
            $"<UserControl {Header} xmlns:u=\"https://example.invalid/fakes\" x:DataType=\"m:ListsModel\">"
            + Bound("{Binding Plain}", $"<ListBox.DataTemplates>{DataTemplate(typed)}</ListBox.DataTemplates>") + "</UserControl>");

        Assert.Contains(why, AssertSkipped(Run()).Reason, StringComparison.Ordinal);
    }

    /// <summary>Items of a sealed type are instances of no type named otherwise than it, its bases and its interfaces.</summary>
    [Fact]
    public void ADataTemplateForATypeTheScanDoesNotHold_MatchesNoItemOfASealedType()
    {
        Write("View.axaml", TypedView(Bound("{Binding Plain}",
            "<ListBox.DataTemplates><DataTemplate DataType=\"m:Nowhere\"><TextBlock Text=\"x\" /></DataTemplate></ListBox.DataTemplates>")));

        AssertUnnamed(Run());
    }

    /// <summary>The search climbs from the list: its own data templates first, then each ancestor's, then the application's.</summary>
    [Fact]
    public void TheNearestDataTemplates_AreSearchedFirst()
    {
        Write("App.axaml", $"<Application {Header}><Application.DataTemplates>{DataTemplate("DataType=\"m:PlainItem\"")}</Application.DataTemplates></Application>");
        Write("View.axaml", TypedView(
            $"<Border><Border.DataTemplates>{DataTemplate("DataType=\"m:PlainItem\"")}</Border.DataTemplates>"
            + Bound("{Binding Plain}", $"<ListBox.DataTemplates>{DataTemplate("DataType=\"m:PlainItem\"", PanelRoot)}</ListBox.DataTemplates>")
            + "</Border>"));

        AssertUnnamed(Run());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AnAncestorsOrTheApplicationsDataTemplate_PresentsTheRows(bool inTheApplication)
    {
        if (inTheApplication)
        {
            Write("App.axaml", $"<Application {Header}><Application.DataTemplates>{DataTemplate("DataType=\"m:PlainItem\"")}</Application.DataTemplates></Application>");
            Write("View.axaml", TypedView(Bound("{Binding Plain}")));
        }
        else
        {
            Write("View.axaml", TypedView(
                $"<Border><Border.DataTemplates>{DataTemplate("DataType=\"m:PlainItem\"")}</Border.DataTemplates>{Bound("{Binding Plain}")}</Border>"));
        }

        AssertNamed(Run());
    }

    /// <summary>A data template in another view may reach the list from where that view is placed, which markup does not show.</summary>
    [Theory]
    [InlineData("DataType=\"m:PlainItem\"", true)]
    [InlineData("DataType=\"m:NamedItem\"", false)]
    public void ADataTemplateInAnotherView_MattersWhereItMayMatch(string typed, bool skipped)
    {
        Write("Shell.axaml", View("<ContentControl />", $"<UserControl.DataTemplates>{DataTemplate(typed)}</UserControl.DataTemplates>"));
        Write("View.axaml", TypedView(Bound("{Binding Plain}")));

        XamlRuleResult result = Run();

        if (skipped)
        {
            XamlSkip skip = AssertSkipped(result);
            Assert.Contains("the data template at Shell.axaml:1 matches them", skip.Reason, StringComparison.Ordinal);
            Assert.Contains("depends on where the view is placed at runtime", skip.Reason, StringComparison.Ordinal);
        }
        else
        {
            AssertUnnamed(result);
        }
    }

    /// <summary>In one file, containment is visible: a data template beside the list does not reach it.</summary>
    [Fact]
    public void ADataTemplateBesideTheListInTheSameFile_DoesNotReachIt()
    {
        Write("View.axaml", TypedView(
            $"<StackPanel><Border><Border.DataTemplates>{DataTemplate("DataType=\"m:PlainItem\"")}</Border.DataTemplates></Border>{Bound("{Binding Plain}")}</StackPanel>"));

        AssertUnnamed(Run());
    }

    /// <summary>A list in a template its owner's DataTemplates hold is searched for from that owner on, in order.</summary>
    [Fact]
    public void ADataTemplateBesideTheListsOwnTemplate_PresentsTheRows()
    {
        Write("View.axaml", TypedView("<ContentControl />",
            $"<UserControl.DataTemplates><DataTemplate DataType=\"m:ListsModel\">{Bound("{Binding Plain}")}</DataTemplate>"
            + $"{DataTemplate("DataType=\"m:PlainItem\"")}</UserControl.DataTemplates>"));

        AssertNamed(Run());
    }

    /// <summary>A list in another's item template is held by that one's rows, so the search climbs on through it.</summary>
    [Fact]
    public void AListInAnItemTemplate_IsReachedByItsHostsDataTemplates()
    {
        Write("View.axaml", TypedView(
            $"<Border><Border.DataTemplates>{DataTemplate("DataType=\"m:PlainItem\"")}</Border.DataTemplates>"
            + "<ItemsControl ItemsSource=\"{Binding Models}\"><ItemsControl.ItemTemplate><DataTemplate>"
            + Bound("{Binding Plain}")
            + "</DataTemplate></ItemsControl.ItemTemplate></ItemsControl></Border>", dataType: "m:HolderModel"));

        AssertNamed(Run());
    }

    /// <summary>A template in a DataTemplates collection may be presented by any control its owner holds, whose data templates are then searched first.</summary>
    [Fact]
    public void ADataTemplateWhereTheListsTemplateMayBePresented_MayBeSearchedFirst()
    {
        Write("View.axaml", TypedView(
            $"<StackPanel><Border><Border.DataTemplates>{DataTemplate("DataType=\"m:PlainItem\"")}</Border.DataTemplates></Border></StackPanel>",
            $"<UserControl.DataTemplates><DataTemplate DataType=\"m:ListsModel\">{Bound("{Binding Plain}")}</DataTemplate></UserControl.DataTemplates>"));

        Assert.Contains("the data template at View.axaml:1 matches them", AssertSkipped(Run()).Reason, StringComparison.Ordinal);
    }

    /// <summary>A content template the rows' theme gives them, or data templates their own template declares, are not followed.</summary>
    [Theory]
    [InlineData(
        "<ControlTheme x:Key=\"Row\" TargetType=\"ListBoxItem\"><Setter Property=\"ContentTemplate\"><DataTemplate><TextBlock Text=\"{Binding Label}\" />"
        + "</DataTemplate></Setter></ControlTheme>",
        "gives them a ContentTemplate at View.axaml:1")]
    [InlineData(
        "<ControlTheme x:Key=\"Row\" TargetType=\"ListBoxItem\"><Setter Property=\"Content\" Value=\"{Binding Label}\" /></ControlTheme>",
        "gives them a Content at View.axaml:1")]
    [InlineData(
        "<ControlTheme x:Key=\"Row\" TargetType=\"ListBoxItem\"><Setter Property=\"Template\"><ControlTemplate><Border><Border.DataTemplates>"
        + "<DataTemplate><TextBlock Text=\"x\" /></DataTemplate></Border.DataTemplates>"
        + "<ContentPresenter Name=\"PART_ContentPresenter\" Content=\"{TemplateBinding Content}\" /></Border></ControlTemplate></Setter></ControlTheme>",
        "declares data templates at View.axaml:1")]
    public void WhatTheRowsThemeGivesThemToPresent_IsSkipped(string theme, string why)
    {
        Write("View.axaml", TypedView(Bound("{Binding Plain}", attributes: "ItemContainerTheme=\"{StaticResource Row}\""),
            $"<UserControl.Resources>{theme}</UserControl.Resources>"));

        Assert.Contains(why, AssertSkipped(Run()).Reason, StringComparison.Ordinal);
    }

    /// <summary>
    /// What a style gives the rows to present, which the framework leaves where it finds it set, is not followed: a content,
    /// a tab's header, or a template for either. Measured: each named the rows.
    /// </summary>
    [Theory]
    [InlineData("ListBox", "ListBoxItem", "ContentTemplate")]
    [InlineData("ListBox", "ListBoxItem", "Content")]
    [InlineData("TabControl", "TabItem", "Header")]
    [InlineData("TabControl", "TabItem", "HeaderTemplate")]
    public void AStyleThatGivesTheRowsWhatTheyPresent_IsSkipped(string host, string row, string property)
    {
        Write("View.axaml", TypedView(Bound("{Binding Plain}", host: host),
            $"<UserControl.Styles><Style Selector=\"{row}\"><Setter Property=\"{property}\" Value=\"{{StaticResource Other}}\" /></Style></UserControl.Styles>"));

        Assert.Contains($"sets {property} on a selector naming the {row} containers", AssertSkipped(Run()).Reason, StringComparison.Ordinal);
    }

    /// <summary>The template a list is in may be presented by a control its owner holds, whose data templates are searched first. Measured.</summary>
    [Fact]
    public void ADataTemplateAControlTheOwnerHolds_IsAskedBeforeTheOwnersOwn()
    {
        Write("View.axaml", TypedView(
            $"<ContentControl><ContentControl.DataTemplates>{DataTemplate("DataType=\"m:PlainItem\"")}</ContentControl.DataTemplates></ContentControl>",
            $"<UserControl.DataTemplates><DataTemplate DataType=\"m:ListsModel\">{Bound("{Binding Plain}")}</DataTemplate>"
            + $"{DataTemplate("DataType=\"m:PlainItem\"", PanelRoot)}</UserControl.DataTemplates>"));

        Assert.Contains("so it may be searched before the UserControl's own", AssertSkipped(Run()).Reason, StringComparison.Ordinal);
    }

    // ── What the rows' own template shows their peer ───────────────────────────

    private const string TakesBoth = "Content=\"{TemplateBinding Content}\" ContentTemplate=\"{TemplateBinding ContentTemplate}\"";

    private const string TakesContent = "Content=\"{TemplateBinding Content}\"";

    private const string TakesTheHeader = "Content=\"{TemplateBinding Header}\" ContentTemplate=\"{TemplateBinding HeaderTemplate}\"";

    /// <summary>The presenter a row's peer reads, with <paramref name="attributes"/>, holding <paramref name="held"/>.</summary>
    private static string Presenter(string attributes = TakesBoth, string held = "") =>
        $"<ContentPresenter Name=\"PART_ContentPresenter\" {attributes}>{held}</ContentPresenter>";

    private static string TemplateSetter(string content) =>
        $"<Setter Property=\"Template\"><ControlTemplate>{content}</ControlTemplate></Setter>";

    /// <summary>An <c>ItemContainerTheme</c> that gives the rows <paramref name="content"/> as their template.</summary>
    private static string RowTemplate(string content, string setters = "", string host = "ListBox", string row = "ListBoxItem") =>
        $"<{host}.ItemContainerTheme><ControlTheme TargetType=\"{row}\">{setters}{TemplateSetter(content)}</ControlTheme></{host}.ItemContainerTheme>";

    /// <summary>A list of typed items whose item template's <c>TextBlock</c> root names the rows wherever their peer reads it.</summary>
    private static string NamedBy(string inner, string host = "ListBox") =>
        TypedView(Bound("{Binding Plain}", Template(TextRoot, host: host) + inner, host: host));

    /// <summary>The peer reads the presenter named <c>PART_ContentPresenter</c>, wherever the rows' own template holds it.</summary>
    [Theory]
    [InlineData("<ContentPresenter Name=\"PART_ContentPresenter\" Content=\"{TemplateBinding Content}\" ContentTemplate=\"{TemplateBinding ContentTemplate}\" />")]
    [InlineData("<Border><ContentPresenter x:Name=\"PART_ContentPresenter\" Content=\"{TemplateBinding Content}\" ContentTemplate=\"{TemplateBinding ContentTemplate}\" /></Border>")]
    [InlineData("<ContentPresenter Name=\"PART_ContentPresenter\" Content=\"{Binding Content, RelativeSource={RelativeSource TemplatedParent}}\" ContentTemplate=\"{TemplateBinding ContentControl.ContentTemplate}\" />")]
    [InlineData("<ContentPresenter Name=\"PART_ContentPresenter\"><ContentPresenter.Content><TemplateBinding Property=\"Content\" /></ContentPresenter.Content>"
                + "<ContentPresenter.ContentTemplate><TemplateBinding Property=\"ContentTemplate\" /></ContentPresenter.ContentTemplate></ContentPresenter>")]
    public void ARowTemplateThatShowsItsPeerTheItemTemplate_IsRead(string template)
    {
        Write("View.axaml", NamedBy(RowTemplate(template)));

        AssertNamed(Run());
    }

    /// <summary>
    /// ⛔ Rows whose own template shows their peer nothing are named by <c>ToString()</c>, whatever their item template
    /// shows. Measured: each was named by its type's full name.
    /// </summary>
    [Theory]
    [InlineData("<ContentPresenter Name=\"Other\" Content=\"{TemplateBinding Content}\" ContentTemplate=\"{TemplateBinding ContentTemplate}\" />", "is named PART_ContentPresenter")]
    [InlineData("<ContentPresenter Content=\"{TemplateBinding Content}\" ContentTemplate=\"{TemplateBinding ContentTemplate}\" />", "is named PART_ContentPresenter")]
    [InlineData("<ContentControl Content=\"{TemplateBinding Content}\" ContentTemplate=\"{TemplateBinding ContentTemplate}\" />", "is named PART_ContentPresenter")]
    [InlineData("<ContentControl><ContentControl.Template><ControlTemplate><ContentPresenter Name=\"PART_ContentPresenter\" Content=\"{TemplateBinding Content}\" />"
                + "</ControlTemplate></ContentControl.Template></ContentControl>", "is named PART_ContentPresenter")]
    [InlineData("<ContentPresenter><ContentPresenter Name=\"PART_ContentPresenter\" Content=\"{TemplateBinding Content}\" /></ContentPresenter>", "is named PART_ContentPresenter")]
    [InlineData("<Border Name=\"PART_ContentPresenter\" />", "is named PART_ContentPresenter")]
    [InlineData("<ContentPresenter Name=\"PART_ContentPresenter\" />", "sets no Content, so it shows nothing")]
    public void ARowTemplateThatShowsItsPeerNothing_LeavesTheRowsToToString(string template, string because)
    {
        Write("View.axaml", NamedBy(RowTemplate(template)));

        string message = AssertUnnamed(Run()).Message;
        Assert.Contains(because, message, StringComparison.Ordinal);
        Assert.Contains("Set AutomationProperties.Name, bound to what each item shows, in the ItemContainerTheme", message, StringComparison.Ordinal);
    }

    /// <summary>A null template presents nothing. Measured.</summary>
    [Fact]
    public void ANullRowTemplate_LeavesTheRowsToToString()
    {
        Write("View.axaml", NamedBy("<ListBox.ItemContainerTheme><ControlTheme TargetType=\"ListBoxItem\"><Setter Property=\"Template\" Value=\"{x:Null}\" />"
                                    + "</ControlTheme></ListBox.ItemContainerTheme>"));

        Assert.Contains("is null, so they present nothing", AssertUnnamed(Run()).Message, StringComparison.Ordinal);
    }

    /// <summary>An item whose type writes a <c>ToString()</c> names its row by it, wherever the row falls to it.</summary>
    [Fact]
    public void ARowTemplateThatShowsItsPeerNothing_LeavesAToStringToNameTheRows()
    {
        Write("View.axaml", View(Items(Template(PanelRoot, "m:NamedItem") + RowTemplate("<Border />"))));

        AssertNamed(Run());
    }

    /// <summary>A <c>DisplayMemberBinding</c> names the rows only through the presenter their peer reads. Measured.</summary>
    [Theory]
    [InlineData("PART_ContentPresenter", true)]
    [InlineData("Other", false)]
    public void ADisplayMemberBinding_NamesTheRowsOnlyWhereTheirPeerReadsIt(string name, bool named)
    {
        Write("View.axaml", TypedView(Bound("{Binding Plain}", RowTemplate($"<ContentPresenter Name=\"{name}\" {TakesBoth} />"),
            "DisplayMemberBinding=\"{Binding Label}\"")));

        if (named)
        {
            AssertNamed(Run());
        }
        else
        {
            AssertUnnamed(Run());
        }
    }

    /// <summary>
    /// A presenter with no <c>ContentTemplate</c> shows the item through a data template chosen by its type, not through the
    /// item template. Measured, with and without one.
    /// </summary>
    [Theory]
    [InlineData("", false)]
    [InlineData(TextRoot, true)]
    [InlineData(PanelRoot, false)]
    public void APresenterWithNoContentTemplate_ShowsADataTemplateChosenByType(string root, bool named)
    {
        string templates = root.Length == 0 ? "" : $"<ListBox.DataTemplates>{DataTemplate("DataType=\"m:PlainItem\"", root)}</ListBox.DataTemplates>";
        Write("View.axaml", NamedBy(RowTemplate(Presenter(TakesContent)) + templates));

        if (named)
        {
            AssertNamed(Run());
        }
        else
        {
            Assert.Contains("takes no ContentTemplate, so no item template", AssertUnnamed(Run()).Message, StringComparison.Ordinal);
        }
    }

    /// <summary>Where the source does not give the items' type, the item template's own declares it, shown or not.</summary>
    [Fact]
    public void AnItemTemplateTheRowsDoNotShow_StillDeclaresTheItemsType()
    {
        Write("View.axaml", View(Items(Template(TextRoot) + RowTemplate(Presenter(TakesContent)))));

        AssertUnnamed(Run());
    }

    /// <summary>A template the rows' own template gives its presenter is what names them. Measured, each root.</summary>
    [Theory]
    [InlineData(TextRoot, true)]
    [InlineData(PanelRoot, false)]
    public void APresentersOwnContentTemplate_IsReadInPlaceOfTheItemTemplate(string root, bool named)
    {
        Write("View.axaml", NamedBy(RowTemplate(Presenter(TakesContent,
            $"<ContentPresenter.ContentTemplate><DataTemplate>{root}</DataTemplate></ContentPresenter.ContentTemplate>"))));

        if (named)
        {
            AssertNamed(Run());
        }
        else
        {
            Assert.Contains("the template the rows' own template gives its presenter", AssertUnnamed(Run()).Message, StringComparison.Ordinal);
        }
    }

    /// <summary>What the presenter holds as markup content is what it shows. Measured: a text named the rows, a Border did not.</summary>
    [Theory]
    [InlineData("<TextBlock Text=\"Held\" />", true)]
    [InlineData("<Border AutomationProperties.Name=\"Held\" />", true)]
    [InlineData("<Border Height=\"10\" />", false)]
    [InlineData("<ContentPresenter.Content><Border Height=\"10\" /></ContentPresenter.Content>", false)]
    public void WhatAPresenterHoldsAsMarkupContent_NamesTheRows(string held, bool named)
    {
        Write("View.axaml", NamedBy(RowTemplate(Presenter(string.Empty, held))));

        if (named)
        {
            AssertNamed(Run());
        }
        else
        {
            Assert.Contains("what the presenter of the rows' own template holds", AssertUnnamed(Run()).Message, StringComparison.Ordinal);
        }
    }

    /// <summary>What a row's own template shows its peer in a way the rule does not follow is named, not guessed.</summary>
    [Theory]
    [InlineData("<ContentPresenter Name=\"PART_ContentPresenter\" Content=\"{TemplateBinding Content}\" ContentTemplate=\"{TemplateBinding Tag}\" />", "from the rows' Tag")]
    [InlineData("<ContentPresenter Name=\"PART_ContentPresenter\" Content=\"{TemplateBinding Tag}\" ContentTemplate=\"{TemplateBinding ContentTemplate}\" />", "shows {TemplateBinding Tag}")]
    [InlineData("<ContentPresenter Name=\"PART_ContentPresenter\" Content=\"{Binding Label}\" />", "shows {Binding Label}")]
    [InlineData("<ContentPresenter Name=\"PART_ContentPresenter\" Content=\"{TemplateBinding Content, Converter={StaticResource C}}\" />", "which this rule does not follow")]
    [InlineData("<ContentPresenter Name=\"PART_ContentPresenter\" Content=\"{TemplateBinding Content}\" ContentTemplate=\"{StaticResource Missing}\" />", "Missing")]
    [InlineData("<ContentPresenter Name=\"PART_ContentPresenter\"><TextBlock Text=\"{TemplateBinding Tag}\" /></ContentPresenter>", "bound to a templated parent it does not have")]
    [InlineData("<ContentPresenter Name=\"PART_ContentPresenter\" Content=\"{TemplateBinding Content}\"><TextBlock Text=\"x\" /></ContentPresenter>", "gives its Content two ways")]
    [InlineData("<Unheard Name=\"PART_ContentPresenter\" />", "does not resolve to one type")]
    [InlineData("<Panel><ContentPresenter Name=\"PART_ContentPresenter\" /><ContentPresenter Name=\"PART_ContentPresenter\" /></Panel>", "names 2 presenters")]
    [InlineData("<Border><Border.Styles><Style Selector=\"ContentPresenter\"><Setter Property=\"ContentTemplate\" Value=\"{StaticResource T}\" /></Style></Border.Styles>"
                + "<ContentPresenter Name=\"PART_ContentPresenter\" Content=\"{TemplateBinding Content}\" /></Border>", "sets ContentTemplate on a presenter in the rows' template")]
    public void WhatTheRuleDoesNotFollowInARowTemplate_IsSkipped(string template, string why)
    {
        Write("View.axaml", NamedBy(RowTemplate(template)));

        Assert.Contains(why, AssertSkipped(Run()).Reason, StringComparison.Ordinal);
    }

    /// <summary>A style that gives every row its template is read as a theme's is. Measured with one whose presenter is named <c>Other</c>.</summary>
    [Theory]
    [InlineData("PART_ContentPresenter", true)]
    [InlineData("Other", false)]
    public void ARowTemplateAStyleGivesEveryRow_IsRead(string name, bool named)
    {
        Write("View.axaml", NamedBy(
            $"<ListBox.Styles><Style Selector=\"ListBoxItem\">{TemplateSetter($"<ContentPresenter Name=\"{name}\" {TakesBoth} />")}</Style></ListBox.Styles>"));

        if (named)
        {
            AssertNamed(Run());
        }
        else
        {
            AssertUnnamed(Run());
        }
    }

    /// <summary>A style that may give some rows another template, in some state or from another file, is named; one beside the list is not.</summary>
    [Theory]
    [InlineData("<ListBox.Styles><Style Selector=\"ListBoxItem:selected\"><Setter Property=\"Template\" Value=\"{x:Null}\" /></Style></ListBox.Styles>", "", true)]
    [InlineData("", "<Styles xmlns=\"https://github.com/avaloniaui\"><Style Selector=\"ListBoxItem\"><Setter Property=\"Template\" Value=\"{x:Null}\" /></Style></Styles>", true)]
    [InlineData("", "", false)]
    public void ARowTemplateAStyleMayGive_IsSkipped(string inner, string elsewhere, bool skipped)
    {
        Write("View.axaml", TypedView(
            Bound("{Binding Plain}", Template(TextRoot) + inner),
            "<Border><Border.Styles><Style Selector=\"ListBoxItem\"><Setter Property=\"Template\" Value=\"{x:Null}\" /></Style></Border.Styles></Border>"));
        if (elsewhere.Length > 0)
        {
            Write("Elsewhere.axaml", elsewhere);
        }

        if (skipped)
        {
            Assert.Contains("sets Template on a selector naming the ListBoxItem containers", AssertSkipped(Run()).Reason, StringComparison.Ordinal);
        }
        else
        {
            AssertNamed(Run());
        }
    }

    /// <summary>A style that gives the rows' presenter something else to show is not evaluated; one for another part is nothing to it.</summary>
    [Theory]
    [InlineData("ContentPresenter#PART_ContentPresenter", "ContentTemplate", true)]
    [InlineData("ContentPresenter", "Content", true)]
    [InlineData("Border#PART_Root", "Content", false)]
    [InlineData("ContentPresenter#PART_ContentPresenter", "Padding", false)]
    public void AStyleThatReachesTheRowsPresenter_IsSkippedWhereItGivesItSomethingToShow(string part, string property, bool skipped)
    {
        string setter = $"<Setter Property=\"{property}\" Value=\"{{StaticResource Other}}\" />";
        string nested = RowTemplate(Presenter()).Replace("</ControlTheme>", $"<Style Selector=\"^:not(.nope) /template/ {part}\">{setter}</Style></ControlTheme>", StringComparison.Ordinal);
        string outside = $"<ListBox.Styles><Style Selector=\"ListBoxItem:not(.nope) /template/ {part}\">{setter}</Style></ListBox.Styles>";
        foreach (string styled in (string[])[nested, outside])
        {
            Write("View.axaml", NamedBy(styled));

            if (skipped)
            {
                Assert.Contains($"sets {property} on a presenter in the rows' template", AssertSkipped(Run()).Reason, StringComparison.Ordinal);
            }
            else
            {
                AssertNamed(Run());
            }
        }
    }

    /// <summary>
    /// What a style or the rows' theme gives them to present stands in place of what the list gives them, an item template
    /// among it. Measured: each named the rows.
    /// </summary>
    [Theory]
    [InlineData("ListBox", "ListBoxItem", "Content")]
    [InlineData("ListBox", "ListBoxItem", "ContentTemplate")]
    [InlineData("TabControl", "TabItem", "Header")]
    [InlineData("TabControl", "TabItem", "HeaderTemplate")]
    public void WhatTheRowsAreGivenToPresent_OutranksTheItemTemplate(string host, string row, string property)
    {
        string setter = $"<Setter Property=\"{property}\" Value=\"{{StaticResource Other}}\" />";
        Write("View.axaml", NamedBy($"<{host}.Styles><Style Selector=\"{row}\">{setter}</Style></{host}.Styles>", host));

        Assert.Contains($"sets {property} on a selector naming the {row} containers", AssertSkipped(Run()).Reason, StringComparison.Ordinal);

        Write("View.axaml", NamedBy($"<{host}.ItemContainerTheme><ControlTheme TargetType=\"{row}\" BasedOn=\"{{StaticResource {{x:Type {row}}}}}\">{setter}"
                                    + $"</ControlTheme></{host}.ItemContainerTheme>", host));

        Assert.Contains($"gives them a {property} at View.axaml:1", AssertSkipped(Run()).Reason, StringComparison.Ordinal);
    }

    /// <summary>A style for something a row holds gives the row nothing, whatever its selector passes through.</summary>
    [Theory]
    [InlineData("ListBoxItem ContentControl", "Content")]
    [InlineData("ListBoxItem > ContentControl", "Template")]
    public void AStyleForWhatARowHolds_GivesTheRowNothing(string selector, string property)
    {
        Write("View.axaml", NamedBy($"<ListBox.Styles><Style Selector=\"{selector}\"><Setter Property=\"{property}\" Value=\"{{x:Null}}\" /></Style></ListBox.Styles>"));

        AssertNamed(Run());
    }

    /// <summary>An item template for another type is passed over for a data template that matches the items. Measured.</summary>
    [Theory]
    [InlineData("", false)]
    [InlineData(TextRoot, true)]
    public void AnItemTemplateForAnotherType_IsPassedOver(string root, bool named)
    {
        string templates = root.Length == 0 ? "" : $"<ListBox.DataTemplates>{DataTemplate("DataType=\"m:PlainItem\"", root)}</ListBox.DataTemplates>";
        Write("View.axaml", TypedView(Bound("{Binding Plain}",
            $"<ListBox.ItemTemplate>{DataTemplate("DataType=\"m:NamedItem\"")}</ListBox.ItemTemplate>{templates}")));

        if (named)
        {
            AssertNamed(Run());
        }
        else
        {
            Assert.Contains("is for NamedItem, which its items, PlainItem, are not", AssertUnnamed(Run()).Message, StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// The default template every content control has names its presenter, and takes the content: a list's rows are named by
    /// their item template, and a tab, whose item template is its header's, is not. Measured.
    /// </summary>
    [Theory]
    [InlineData("ListBox", "ListBoxItem", true)]
    [InlineData("TabControl", "TabItem", false)]
    public void ARowThemeBasedOnNothingWithNoTemplate_LeavesTheDefaultTemplate(string host, string row, bool named)
    {
        Write("View.axaml", NamedBy($"<{host}.ItemContainerTheme><ControlTheme TargetType=\"{row}\"><Setter Property=\"Padding\" Value=\"0\" /></ControlTheme></{host}.ItemContainerTheme>", host));

        if (named)
        {
            AssertNamed(Run());
        }
        else
        {
            Assert.Contains("ContentControl's default template, which shows no header", AssertUnnamed(Run()).Message, StringComparison.Ordinal);
        }
    }

    /// <summary>A tab is given its item template as its header's, so only a presenter that takes the header shows it. Measured, each.</summary>
    [Theory]
    [InlineData(TakesTheHeader, true)]
    [InlineData(TakesBoth, false)]
    public void ATabsOwnTemplate_ShowsTheItemTemplateByItsHeader(string takes, bool named)
    {
        Write("View.axaml", NamedBy(RowTemplate(Presenter(takes), host: "TabControl", row: "TabItem"), "TabControl"));

        if (named)
        {
            AssertNamed(Run());
        }
        else
        {
            Assert.Contains("where a tab is given its item template as its HeaderTemplate", AssertUnnamed(Run()).Message, StringComparison.Ordinal);
        }
    }

    /// <summary>A row that registers a presenter of its own choosing may hand its peer any.</summary>
    [Fact]
    public void RowsThatRegisterTheirOwnPresenter_AreSkipped()
    {
        Write("View.axaml", NamedBy(string.Empty, "m:OwnPresenterList"));

        Assert.Contains("overrides RegisterContentPresenter", AssertSkipped(Run()).Reason, StringComparison.Ordinal);
    }

    // ── A tab under each theme ─────────────────────────────────────────────────

    private XamlRuleResult RunUnder(AvaloniaTheme theme) =>
        new ItemContainerNameRule { Theme = theme }.Analyze(XamlScanContext.Load(_root).WithAssemblies(typeof(FocusFakes.ListBox).Assembly));

    private static string Application(string styles) => $"<Application {Header}><Application.Styles>{styles}</Application.Styles></Application>";

    /// <summary>
    /// ⛔ Semi's tab template hides the header from the tab's peer, and Fluent's and Simple's do not: the theme the
    /// application loads decides, the last it names. Measured: tabs named by their labels under Fluent and Simple, and by their
    /// items' <c>ToString()</c> under Semi.
    /// </summary>
    [Theory]
    [InlineData("<FluentTheme />", true)]
    [InlineData("<SimpleTheme />", true)]
    [InlineData("<semi:SemiTheme xmlns:semi=\"https://irihi.tech/semi\" Locale=\"en-US\" />", false)]
    [InlineData("<StyleInclude Source=\"avares://Avalonia.Themes.Fluent/FluentTheme.xaml\" />", true)]
    [InlineData("<StyleInclude Source=\"avares://Avalonia.Themes.Simple/SimpleTheme.xaml\" />", true)]
    [InlineData("<StyleInclude Source=\"avares://Semi.Avalonia/Themes/Index.axaml\" />", false)]
    [InlineData("<FluentTheme /><Styles><SemiTheme /></Styles><StyleInclude Source=\"avares://Other/Bundle.axaml\" />", false)]
    [InlineData("<SemiTheme /><FluentTheme />", true)]
    [InlineData("<StyleInclude Source=\"Bundle.axaml\" />", false)]
    public void ATabThatKeepsItsThemesTemplate_IsReadByTheThemeTheApplicationLoads(string styles, bool named)
    {
        Write("App.axaml", Application(styles));
        Write("Bundle.axaml", "<Styles xmlns=\"https://github.com/avaloniaui\"><SemiTheme /></Styles>");
        Write("View.axaml", NamedBy(string.Empty, "TabControl"));

        if (named)
        {
            AssertNamed(Run());
        }
        else
        {
            Assert.Contains("Semi's TabItem template names the presenter of a tab's header PART_HeaderPresenter",
                AssertUnnamed(Run()).Message, StringComparison.Ordinal);
        }
    }

    /// <summary>Where the scan does not show the theme, or shows applications that differ, such a tab is skipped, and says what to set.</summary>
    [Theory]
    [InlineData("<StyleInclude Source=\"avares://Other/Bundle.axaml\" />", null)]
    [InlineData("<FluentTheme />", "<SemiTheme />")]
    [InlineData("<FluentTheme />", "")]
    public void ATabWhoseThemeIsNotShown_IsSkipped(string styles, string? others)
    {
        Write("App.axaml", Application(styles));
        if (others is not null)
        {
            Write("Other/App.axaml", Application(others));
        }

        Write("View.axaml", NamedBy(string.Empty, "TabControl"));

        Assert.Contains("Set ItemContainerNameRule.Theme to it.", AssertSkipped(Run()).Reason, StringComparison.Ordinal);
    }

    /// <summary>The theme a consumer states is the one read, whatever the scan shows.</summary>
    [Theory]
    [InlineData("", AvaloniaTheme.Fluent, true)]
    [InlineData("", AvaloniaTheme.Simple, true)]
    [InlineData("", AvaloniaTheme.Semi, false)]
    [InlineData("<FluentTheme />", AvaloniaTheme.Semi, false)]
    public void TheThemeAConsumerStates_Decides(string styles, AvaloniaTheme theme, bool named)
    {
        Write("App.axaml", Application(styles));
        Write("View.axaml", NamedBy(string.Empty, "TabControl"));

        if (named)
        {
            AssertNamed(RunUnder(theme));
        }
        else
        {
            AssertUnnamed(RunUnder(theme));
        }
    }

    /// <summary>A theme the view's own styles load is nearer than the application's.</summary>
    [Fact]
    public void ANearerTheme_IsReadBeforeTheApplications()
    {
        Write("App.axaml", Application("<FluentTheme />"));
        Write("View.axaml", TypedView(Bound("{Binding Plain}", Template(TextRoot, host: "TabControl"), host: "TabControl"),
            "<UserControl.Styles><SemiTheme /></UserControl.Styles>"));

        AssertUnnamed(Run());
    }

    /// <summary>Where every theme names a tab alike, or none does, no theme need be shown; nor does a list's row depend on one.</summary>
    [Theory]
    [InlineData("TabControl", PanelRoot, "m:PlainItem", false)]
    [InlineData("TabControl", TextRoot, "m:NamedItem", true)]
    [InlineData("ListBox", TextRoot, "m:PlainItem", true)]
    public void ATabEveryThemeNamesAlike_NeedsNoTheme(string host, string root, string dataType, bool named)
    {
        Write("View.axaml", View(Items(Template(root, dataType, host), host: host)));

        if (named)
        {
            AssertNamed(Run());
        }
        else
        {
            AssertUnnamed(Run());
        }
    }

    /// <summary>A tab theme <c>BasedOn</c> the framework's keeps its template; one with a template of its own depends on no theme. Measured, each.</summary>
    [Theory]
    [InlineData(" BasedOn=\"{StaticResource {x:Type TabItem}}\"", "", false)]
    [InlineData("", "<Setter Property=\"Template\"><ControlTemplate><ContentPresenter Name=\"PART_ContentPresenter\" Content=\"{TemplateBinding Header}\" "
                    + "ContentTemplate=\"{TemplateBinding HeaderTemplate}\" /></ControlTemplate></Setter>", true)]
    public void ATabTheme_KeepsTheThemesTemplateOnlyWhereItSetsNone(string basedOn, string setter, bool named)
    {
        Write("View.axaml", NamedBy($"<TabControl.ItemContainerTheme><ControlTheme TargetType=\"TabItem\"{basedOn}>{setter}</ControlTheme></TabControl.ItemContainerTheme>", "TabControl"));

        if (named)
        {
            AssertNamed(RunUnder(AvaloniaTheme.Semi));
        }
        else
        {
            AssertUnnamed(RunUnder(AvaloniaTheme.Semi));
        }
    }

    // ── Trees and tabs ─────────────────────────────────────────────────────────

    /// <summary>
    /// ⭐ A tree row's peer reads its name and nothing else, so a text root and an item that writes
    /// <c>ToString()</c> leave it unnamed. Measured: 12 of 12 shapes gave an empty name.
    /// </summary>
    [Fact]
    public void ATreeViewsRows_AreReported_WhateverTheyPresent()
    {
        Write("View.axaml", View(List(TextRoot, "m:NamedItem", host: "TreeView")));

        XamlFinding finding = AssertUnnamed(Run());

        Assert.Contains("TreeViewItem containers this TreeView", finding.Message, StringComparison.Ordinal);
        Assert.Contains("reads AutomationProperties.Name and nothing else", finding.Message, StringComparison.Ordinal);
    }

    /// <summary>Either way of naming a tree row names every level. Measured: level 1 and level 2.</summary>
    [Theory]
    [InlineData("<TreeView.Styles><Style Selector=\"TreeViewItem\"><Setter Property=\"AutomationProperties.Name\" Value=\"{Binding Label}\" /></Style></TreeView.Styles>")]
    [InlineData("<TreeView.ItemContainerTheme><ControlTheme TargetType=\"TreeViewItem\"><Setter Property=\"AutomationProperties.Name\" Value=\"{Binding Label}\" /></ControlTheme></TreeView.ItemContainerTheme>")]
    public void ATreeViewWithNamedRows_IsClean(string naming)
    {
        Write("View.axaml", View(Items(Template(TextRoot, "m:NamedItem", "TreeView") + naming, host: "TreeView")));

        AssertNamed(Run());
    }

    /// <summary>
    /// A tab control's item template presents each tab's header, and names it as a list's does, under Fluent and Simple.
    /// Measured.
    /// </summary>
    [Theory]
    [InlineData(PanelRoot, false)]
    [InlineData(TextRoot, true)]
    public void ATabControlsTabs_AreNamedByItsItemTemplate(string root, bool named)
    {
        Write("View.axaml", View(List(root, host: "TabControl")));

        XamlRuleResult result = RunUnder(AvaloniaTheme.Fluent);

        if (named)
        {
            AssertNamed(result);
        }
        else
        {
            Assert.Contains("TabItem containers this TabControl", AssertUnnamed(result).Message, StringComparison.Ordinal);
        }
    }

    // ── Counting ───────────────────────────────────────────────────────────────

    /// <summary>A named list and a reported one are inspected; a skipped one is not.</summary>
    [Fact]
    public void EachDecidedControl_CountsOnceInInspected()
    {
        Write("View.axaml", View($"<StackPanel>{List(TextRoot)}{List()}{Items("")}</StackPanel>"));

        XamlRuleResult result = Run();

        Assert.Equal(2, result.Inspected);
        Assert.Single(result.Findings);
        Assert.Single(result.Skipped);
    }
}
