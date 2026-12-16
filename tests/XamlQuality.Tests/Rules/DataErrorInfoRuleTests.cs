using Bennewitz.Ninja.XamlQuality;
using Bennewitz.Ninja.XamlQuality.Rules;
using Xunit;

namespace XamlQuality.Tests.Rules;

/// <summary><see cref="DataErrorInfoRule"/> against markup written for the test and the types in <c>CompiledFakes.cs</c>.</summary>
public sealed class DataErrorInfoRuleTests
{
    private static XamlRuleResult Run(string content, params string[] others) => MarkupFolder.AnalyzeCompiled(new DataErrorInfoRule(), content, others);

    [Theory]
    [InlineData("<StackPanel x:DataType=\"m:AsksNobodyModel\" />", "AsksNobodyModel")]
    [InlineData("<StackPanel x:DataType=\"{x:Type m:AsksNobodyModel}\" />", "AsksNobodyModel")]
    [InlineData("<StackPanel x:DataType=\"m:AsksNobodyEither\" />", "AsksNobodyEither")]
    [InlineData("<DataTemplate DataType=\"m:AsksNobodyModel\" />", "AsksNobodyModel")]
    [InlineData("<TreeDataTemplate DataType=\"{x:Type m:AsksNobodyModel}\" />", "AsksNobodyModel")]
    public void ATypeThatAnswersOnlyWhatIsNeverAsked_IsReported(string content, string name)
    {
        XamlRuleResult result = Run(content);

        XamlFinding finding = Assert.Single(result.Findings);
        Assert.Equal("BNXQ1017", finding.RuleId);
        Assert.Equal(2, finding.Line);
        Assert.StartsWith($"{name} reports its errors through IDataErrorInfo, which Avalonia never asks", finding.Message, StringComparison.Ordinal);
        Assert.Equal(1, result.Inspected);
        Assert.Empty(result.Skipped);
    }

    [Theory]
    [InlineData("<StackPanel x:DataType=\"m:NotifiesModel\" />")]
    [InlineData("<StackPanel x:DataType=\"m:ReportsBothModel\" />")]
    [InlineData("<StackPanel x:DataType=\"m:StepRow\" />")]
    public void ATypeThatAnswersWhatIsAsked_OrReportsNothing_IsClean(string content)
    {
        XamlRuleResult result = Run(content);

        Assert.Empty(result.Findings);
        Assert.Empty(result.Skipped);
        Assert.Equal(1, result.Inspected);
    }

    [Fact]
    public void ATypeNamedTwice_IsReportedOnce_WhereItIsFirstNamed()
    {
        XamlRuleResult result = Run("<StackPanel />\n<StackPanel x:DataType=\"m:AsksNobodyModel\" />\n<DataTemplate DataType=\"{x:Type m:AsksNobodyModel}\" />");

        Assert.Equal(3, Assert.Single(result.Findings).Line);
        Assert.Equal(1, result.Inspected);
    }

    [Fact]
    public void ATypeTheScanDoesNotResolve_IsNamedOnceInSkipped()
    {
        XamlRuleResult result = Run("<StackPanel x:DataType=\"m:Nowhere\" />\n<StackPanel x:DataType=\"m:Nowhere\" />");

        Assert.Empty(result.Findings);
        Assert.Equal(0, result.Inspected);
        XamlSkip skip = Assert.Single(result.Skipped);
        Assert.Equal("m:Nowhere", skip.Subject);
        Assert.Equal(2, skip.Line);
    }

    [Theory]
    [InlineData("<StackPanel />")]
    [InlineData("<StackPanel DataType=\"m:AsksNobodyModel\" />")]
    public void MarkupThatNamesNoDataType_InspectsNothing(string content)
    {
        XamlRuleResult result = Run(content);

        Assert.Empty(result.Findings);
        Assert.Empty(result.Skipped);
        Assert.Equal(0, result.Inspected);
    }

    [Fact]
    public void WpfMarkup_IsLeftOut_SinceWpfAsks()
    {
        XamlRuleResult result = Run("<StackPanel />", $"<DataTemplate {MarkupFolder.Wpf} xmlns:m=\"clr-namespace:XamlQuality.Tests.Rules.CompiledFakes\" DataType=\"{{x:Type m:AsksNobodyModel}}\" />");

        Assert.Empty(result.Findings);
        Assert.Equal(0, result.Inspected);
    }

    /// <summary>What is bound may be the one that reports them both ways, whose errors show.</summary>
    [Theory]
    [InlineData("m:SharedModel")]
    [InlineData("m:IRowErrors")]
    public void ATypeWhoseDerivedTypeAnswersWhatIsAsked_IsNamedInSkipped(string declared)
    {
        XamlRuleResult result = Run($"<StackPanel x:DataType=\"{declared}\" />");

        Assert.Empty(result.Findings);
        Assert.Equal(0, result.Inspected);
        Assert.Contains("NotifyingRow, which may be what is bound", Assert.Single(result.Skipped).Reason, StringComparison.Ordinal);
    }
}
