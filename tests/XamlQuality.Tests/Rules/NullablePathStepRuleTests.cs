using Bennewitz.Ninja.XamlQuality;
using Bennewitz.Ninja.XamlQuality.Rules;
using Xunit;

namespace XamlQuality.Tests.Rules;

/// <summary><see cref="NullablePathStepRule"/> against markup written for the test and the view models in <c>CompiledFakes.cs</c>.</summary>
public sealed class NullablePathStepRuleTests
{
    private static XamlRuleResult Run(string content, params string[] others) => MarkupFolder.AnalyzeCompiled(new NullablePathStepRule(), content, others);

    private static XamlRuleResult Row(string attributes) => Run($"<m:Display x:DataType=\"m:StepRow\" {attributes} />");

    private static void AssertClean(XamlRuleResult result)
    {
        Assert.Empty(result.Findings);
        Assert.Empty(result.Skipped);
        Assert.Equal(1, result.Inspected);
    }

    private static void AssertNothing(XamlRuleResult result)
    {
        Assert.Empty(result.Findings);
        Assert.Empty(result.Skipped);
        Assert.Equal(0, result.Inspected);
    }

    [Fact]
    public void ANullableStepWithoutTheOperator_IsReported()
    {
        XamlRuleResult result = Row("Value=\"{Binding Line.Name}\"");

        XamlFinding finding = Assert.Single(result.Findings);
        Assert.Equal("BNXQ1020", finding.RuleId);
        Assert.Equal(2, finding.Line);
        Assert.StartsWith("This path, Line.Name, steps through Line, which StepRow declares nullable", finding.Message, StringComparison.Ordinal);
        Assert.Contains("Write it Line?.Name, and", finding.Message, StringComparison.Ordinal);
        Assert.Equal(1, result.Inspected);
        Assert.Empty(result.Skipped);
    }

    [Theory]
    [InlineData("Value=\"{Binding Path=Line.Name}\"", "Write it Line?.Name,")]
    [InlineData("Value=\"{CompiledBinding Line.Name}\"", "Write it Line?.Name,")]
    [InlineData("Value=\"{Binding !Line.Shown}\"", "Write it Line?.Shown,")]
    [InlineData("Value=\"{Binding Line.Name, FallbackValue=None, TargetNullValue=None}\"", "Write it Line?.Name,")]
    [InlineData("Value=\"{Binding Line?.Next.Name}\"", "Write it Line?.Next?.Name,")]
    [InlineData("Value=\"{Binding Sure.Next.Name}\"", "Write it Sure.Next?.Name,")]
    [InlineData("Value=\"{Binding Amount.Value}\"", "Bind Amount itself")]
    [InlineData("Value=\"{Binding $parent[m:Display].Row.Line.Name}\"", "Write it $parent[m:Display].Row.Line?.Name,")]
    [InlineData("Value=\"{Binding $parent[m:Display;1].Row.Line.Name}\"", "Write it $parent[m:Display;1].Row.Line?.Name,")]
    [InlineData("Value=\"{Binding $self.Row.Line.Name}\"", "Write it $self.Row.Line?.Name,")]
    [InlineData("Value=\"{Binding $parent[m:Display].((m:StepRow)DataContext).Line.Name}\"", "DataContext).Line?.Name,")]
    [InlineData("Value=\"{Binding ((m:StepRow)DataContext).Line.Name, ElementName=Other}\"", "DataContext).Line?.Name,")]
    public void ANullableStep_IsReportedWhateverThePathIs_WithTheFix(string attributes, string fix) =>
        Assert.Contains(fix, Assert.Single(Row(attributes).Findings).Message, StringComparison.Ordinal);

    [Fact]
    public void ABindingWrittenAsAnElement_IsRead() =>
        Assert.Single(Run("<m:Display x:DataType=\"m:StepRow\"><m:Display.Value><Binding Path=\"Line.Name\" /></m:Display.Value></m:Display>").Findings);

    [Theory]
    [InlineData("Value=\"{Binding Line?.Name}\"")]
    [InlineData("Value=\"{Binding Sure.Name}\"")]
    [InlineData("Value=\"{Binding When.Year}\"")]
    [InlineData("Level=\"{Binding When.Year}\"")]
    [InlineData("Maybe=\"{Binding Line?.Shown}\"")]
    [InlineData("Level=\"{Binding Line?.Shown, TargetNullValue=0}\"")]
    [InlineData("Level=\"{Binding Line?.Shown, Converter={StaticResource C}}\"")]
    public void APathThatMeetsNoNull_OrATargetThatTakesIt_IsClean(string attributes) => AssertClean(Row(attributes));

    [Theory]
    [InlineData("Level=\"{Binding Line?.Shown}\"", "Level is a Double")]
    [InlineData("Level=\"{Binding !Line?.Shown}\"", "Level is a Double")]
    [InlineData("Level=\"{Binding Line?.Shown, FallbackValue=0}\"", "Level is a Double")]
    [InlineData("m:Attached.Shown=\"{Binding Line?.Shown}\"", "Attached.Shown is a Boolean")]
    public void ANullOntoATargetThatTakesNone_IsReported(string attributes, string said)
    {
        string message = Assert.Single(Row(attributes).Findings).Message;

        Assert.Contains("yields a null wherever Line is one, and", message, StringComparison.Ordinal);
        Assert.Contains(said, message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Value=\"{Binding Line}\"")]
    [InlineData("Value=\"{Binding}\"")]
    [InlineData("Value=\"{Binding .}\"")]
    [InlineData("Value=\"{Binding $parent[m:Display].Value}\"")]
    [InlineData("Value=\"{Binding #Other.Value}\"")]
    [InlineData("Value=\"{Binding $parent[m:Display].((m:StepRow)DataContext).Line}\"")]
    [InlineData("Value=\"{Binding Value, ElementName=Other}\"")]
    [InlineData("Value=\"{Binding Line.Name, Mode=OneWayToSource}\"")]
    [InlineData("Value=\"{Binding $parent[m:Display].DataContext.Line}\"")]
    [InlineData("Value=\"{ReflectionBinding Line.Name}\"")]
    [InlineData("x:CompileBindings=\"False\" Value=\"{Binding Line.Name}\"")]
    public void APathWithNoStepToTake_OrThatIsNotCompiled_IsNotInspected(string attributes) => AssertNothing(Row(attributes));

    [Theory]
    [InlineData("Value=\"{Binding Plain.Line.Name}\"", "UnannotatedRow.Line is declared without nullable annotations")]
    [InlineData("Value=\"{Binding Items[0].Name}\"", "Items[0] is more than a property's name")]
    [InlineData("Value=\"{Binding Sure.(m:Attached.Shown).X}\"", "(m:Attached.Shown) is more than a property's name")]
    [InlineData("Value=\"{Binding Nowhere.Name}\"", "StepRow has no public property Nowhere that can be read")]
    [InlineData("Value=\"{Binding #Other.Row.Line}\"", "it starts at #Other, whose type is not read")]
    [InlineData("Value=\"{Binding $self.DataContext.Line.Name}\"", "it starts at the data context of $self, whose type is not read")]
    [InlineData("Value=\"{Binding $parent[m:Gauge].DataContext.Line.Name}\"", "it starts at the data context of $parent[m:Gauge], whose type is not read")]
    [InlineData("Value=\"{Binding $parent.Row.Line}\"", "it starts at $parent, whose type is not read")]
    [InlineData("Value=\"{Binding $parent[1].Row.Line}\"", "it starts at $parent[1], whose type is not read")]
    [InlineData("Value=\"{Binding Row.Line, ElementName=Other}\"", "it starts at what its ElementName gives")]
    [InlineData("Value=\"{Binding Row.Line, RelativeSource={RelativeSource Self}}\"", "it starts at what its RelativeSource gives")]
    [InlineData("Unheard=\"{Binding Line?.Name}\"", "it yields a null where Line is, and the type of Unheard is not read")]
    public void APathTheRuleCannotRead_IsNamedInSkipped(string attributes, string reason)
    {
        XamlRuleResult result = Row(attributes);

        Assert.Empty(result.Findings);
        Assert.Contains(reason, Assert.Single(result.Skipped).Reason, StringComparison.Ordinal);
        Assert.Equal(0, result.Inspected);
    }

    [Fact]
    public void WithNoDataType_ThePathIsNamedInSkipped() =>
        Assert.Single(Run("<m:Display Value=\"{Binding Line.Name}\" />").Skipped);

    [Fact]
    public void ADataContextsBinding_IsReadAgainstTheDataTypeAroundIt()
    {
        XamlRuleResult result = Run("<StackPanel x:DataType=\"m:StepRow\"><m:Display x:DataType=\"m:StepLine\" DataContext=\"{Binding Line.Next}\" /></StackPanel>");

        Assert.Contains("which StepRow declares nullable", Assert.Single(result.Findings).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ASettersBinding_IsReadAndItsTargetIsNot()
    {
        const string Open = "<StackPanel x:DataType=\"m:StepRow\"><StackPanel.Styles><Style Selector=\"m|Display\" x:DataType=\"m:StepRow\">";
        const string Close = "</Style></StackPanel.Styles></StackPanel>";

        Assert.Single(Run($"{Open}<Setter Property=\"Level\" Value=\"{{Binding Line.Shown}}\" />{Close}").Findings);
        Assert.Contains(
            "the type of Value is not read",
            Assert.Single(Run($"{Open}<Setter Property=\"Level\" Value=\"{{Binding Line?.Shown}}\" />{Close}").Skipped).Reason,
            StringComparison.Ordinal);
    }

    [Fact]
    public void WpfMarkup_IsLeftOut() =>
        AssertNothing(Run("<StackPanel />", $"<TextBox {MarkupFolder.Wpf} Text=\"{{Binding Line.Name}}\" />"));

    /// <summary>The compiler types an ancestor's data context by what the ancestor declares, so a path through one has its first step after it.</summary>
    [Theory]
    [InlineData("$parent[m:Entry].DataContext.Name.Length", 0)]
    [InlineData("$parent[m:Entry].DataContext.Next.Name", 1)]
    [InlineData("$parent[m:Display].DataContext.Next.Name", 1)]
    [InlineData("$parent[m:Display;1].DataContext.Line.Name", 1)]
    [InlineData("$parent[m:Display;1].DataContext.Sure.Name", 0)]
    public void AnAncestorsDataContext_IsTypedByWhatTheAncestorDeclares(string path, int findings)
    {
        XamlRuleResult result = Run($"<m:Display x:DataType=\"m:StepRow\"><m:Entry x:DataType=\"m:StepLine\"><m:Gauge Tag=\"{{Binding {path}}}\" /></m:Entry></m:Display>");

        Assert.Equal(findings, result.Findings.Count);
        Assert.Empty(result.Skipped);
        Assert.Equal(1, result.Inspected);
    }
}
