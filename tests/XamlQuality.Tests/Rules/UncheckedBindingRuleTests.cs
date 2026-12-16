using Bennewitz.Ninja.XamlQuality;
using Bennewitz.Ninja.XamlQuality.Rules;
using Xunit;

namespace XamlQuality.Tests.Rules;

/// <summary><see cref="UncheckedBindingRule"/> against markup written for the test.</summary>
public sealed class UncheckedBindingRuleTests
{
    private static XamlRuleResult Run(string content) => MarkupFolder.Analyze(new UncheckedBindingRule(), content);

    [Fact]
    public void AReflectionBinding_IsReported()
    {
        XamlRuleResult result = Run("<TextBlock Text=\"{ReflectionBinding Title}\" />");

        XamlFinding finding = Assert.Single(result.Findings);
        Assert.Equal("BNXQ1012", finding.RuleId);
        Assert.Equal(2, finding.Line);
        Assert.Contains("{ReflectionBinding Title} is a reflection binding", finding.Message, StringComparison.Ordinal);
        Assert.Equal(1, result.Inspected);
    }

    [Theory]
    [InlineData("<TextBlock><TextBlock.Text><ReflectionBinding Path=\"Title\" /></TextBlock.Text></TextBlock>")]
    [InlineData("<TextBlock Text=\"{ReflectionBindingExtension Title}\" />")]
    [InlineData("<TextBlock Text=\"{OnPlatform Default={ReflectionBinding Title}}\" />")]
    [InlineData("<TextBlock Text=\"{local:Wrap {ReflectionBinding Title}}\" />")]
    public void AReflectionBinding_IsReportedHoweverItIsWritten(string content) => Assert.Single(Run(content).Findings);

    [Fact]
    public void APlainBindingUnderCompileBindingsFalse_IsReported_NamingTheDirective()
    {
        XamlRuleResult result = Run("<StackPanel x:CompileBindings=\"False\">\n<TextBlock Text=\"{Binding Title}\" />\n</StackPanel>");

        XamlFinding finding = Assert.Single(result.Findings);
        Assert.Equal(3, finding.Line);
        Assert.Contains("x:CompileBindings is False at line 2", finding.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("<TextBlock x:CompileBindings=\"False\" Text=\"{Binding Title}\" />")]
    [InlineData("<StackPanel x:CompileBindings=\"False\"><TextBlock><TextBlock.Text><Binding Path=\"Title\" /></TextBlock.Text></TextBlock></StackPanel>")]
    public void TheDirective_ReachesItsOwnElementAndABindingWrittenAsOne(string content) => Assert.Single(Run(content).Findings);

    [Theory]
    [InlineData("<StackPanel x:CompileBindings=\"False\"><TextBlock x:CompileBindings=\"True\" Text=\"{Binding Title}\" /></StackPanel>")]
    [InlineData("<StackPanel x:CompileBindings=\"False\"><TextBlock Text=\"{CompiledBinding Title}\" /></StackPanel>")]
    [InlineData("<TextBlock Text=\"{Binding Title}\" />")]
    [InlineData("<StackPanel><TextBlock x:CompileBindings=\"False\" /><TextBlock Text=\"{Binding Title}\" /></StackPanel>")]
    public void ABindingTheCompilerChecks_IsClean(string content)
    {
        XamlRuleResult result = Run(content);

        Assert.Empty(result.Findings);
        Assert.Equal(1, result.Inspected);
    }

    [Fact]
    public void MarkupWithNoBinding_InspectsNothing()
    {
        XamlRuleResult result = Run("<TextBlock x:CompileBindings=\"False\" Text=\"{}{ReflectionBinding Title}\" Tag=\"{StaticResource Binding}\" />");

        Assert.Equal(0, result.Inspected);
        Assert.Empty(result.Findings);
    }

    [Fact]
    public void WpfsMarkup_IsLeftOut()
    {
        using MarkupFolder folder = new();
        folder.Write("View.xaml", $"<StackPanel {MarkupFolder.Wpf}><TextBlock Text=\"{{Binding Title}}\" /></StackPanel>");

        Assert.Equal(0, folder.Run(new UncheckedBindingRule()).Inspected);
    }

    [Theory]
    [InlineData("<TextBlock Text=\"{ReflectionBinding}\" />")]
    [InlineData("<TextBlock Text=\"{ReflectionBinding Path=., Mode=OneWay}\" />")]
    [InlineData("<TextBlock x:CompileBindings=\"False\" Text=\"{Binding}\" />")]
    [InlineData("<TextBlock><TextBlock.Text><ReflectionBinding /></TextBlock.Text></TextBlock>")]
    [InlineData("<TextBlock><TextBlock.Text><ReflectionBinding Path=\".\" /></TextBlock.Text></TextBlock>")]
    public void ABindingWithNoPath_HasNoneToBeWrong(string content)
    {
        XamlRuleResult result = Run(content);

        Assert.Empty(result.Findings);
        Assert.Equal(0, result.Inspected);
    }

    [Fact]
    public void APathWrittenAsAnElement_IsOne() =>
        Assert.Single(Run("<TextBlock><TextBlock.Text><ReflectionBinding><ReflectionBinding.Path>Title</ReflectionBinding.Path></ReflectionBinding></TextBlock.Text></TextBlock>").Findings);
}
