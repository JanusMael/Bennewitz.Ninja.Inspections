using Bennewitz.Ninja.XamlQuality;
using Bennewitz.Ninja.XamlQuality.Rules;
using Xunit;

namespace XamlQuality.Tests.Rules;

/// <summary><see cref="AdornerMarginRule"/> against markup written for the test.</summary>
public sealed class AdornerMarginRuleTests
{
    private static XamlRuleResult Run(string content) => MarkupFolder.Analyze(new AdornerMarginRule(), content);

    private static XamlRuleResult RunRoot(string root) =>
        Run($"<UserControl.Styles><Style Selector=\"Button\"><Setter Property=\"FocusAdorner\"><FocusAdornerTemplate>\n{root}</FocusAdornerTemplate></Setter></Style></UserControl.Styles>");

    [Fact]
    public void ARootThatReachesPastItsControl_IsReported()
    {
        XamlRuleResult result = RunRoot("<Border Margin=\"-4\" />");

        XamlFinding finding = Assert.Single(result.Findings);
        Assert.Equal("BNXQ1016", finding.RuleId);
        Assert.Equal(3, finding.Line);
        Assert.Contains("loses 4 px of its right and 4 px of its bottom", finding.Message, StringComparison.Ordinal);
        Assert.Equal(1, result.Inspected);
    }

    [Theory]
    [InlineData("-4,0", "loses 4 px of its right wherever")]
    [InlineData("0 -2.5", "loses 2.5 px of its bottom wherever")]
    [InlineData("-1,-2,0,0", "loses 1 px of its right and 2 px of its bottom")]
    public void TheMessage_SaysWhichEdgesAreCut(string margin, string says) =>
        Assert.Contains(says, Assert.Single(RunRoot($"<Border Margin=\"{margin}\" />").Findings).Message, StringComparison.Ordinal);

    [Theory]
    [InlineData("<FocusAdornerTemplate x:Key=\"Ring\"><Border Margin=\"-4\" /></FocusAdornerTemplate>")]
    [InlineData("<ControlTheme x:Key=\"A\" TargetType=\"AdornerLayer\"><Setter Property=\"DefaultFocusAdorner\"><Template><Border Margin=\"-4\" /></Template></Setter></ControlTheme>")]
    [InlineData("<Style Selector=\"Button\"><Setter Property=\"FocusAdorner\"><Setter.Value><Template><Border Margin=\"-4\" /></Template></Setter.Value></Setter></Style>")]
    [InlineData("<Style Selector=\"Button\"><Setter Property=\"(AdornerLayer.Adorner)\"><Template><Border Margin=\"-4\" /></Template></Setter></Style>")]
    [InlineData("<Button><Button.FocusAdorner><Template><Border Margin=\"-4\" /></Template></Button.FocusAdorner></Button>")]
    [InlineData("<Button><AdornerLayer.Adorner><Border Margin=\"-4\" /></AdornerLayer.Adorner></Button>")]
    [InlineData("<Button><AdornerLayer.Adorner><Border><Border.Margin>-4</Border.Margin></Border></AdornerLayer.Adorner></Button>")]
    [InlineData("<Button><AdornerLayer.Adorner><Border><Border.Margin><Thickness>-4</Thickness></Border.Margin></Border></AdornerLayer.Adorner></Button>")]
    public void EveryPlaceAndSpellingThatWritesAnAdorner_IsRead(string content) => Assert.Single(Run(content).Findings);

    [Theory]
    [InlineData("<Border />")]
    [InlineData("<Border Margin=\"4\" />")]
    [InlineData("<Border Margin=\"0,0,-4,-4\" />")]
    [InlineData("<Panel><Border Margin=\"-4\" /></Panel>")]
    [InlineData("<Border Margin=\"-4\" AdornerLayer.IsClipEnabled=\"False\" />")]
    public void ARootThatIsDrawnWhole_IsClean(string root)
    {
        XamlRuleResult result = RunRoot(root);

        Assert.Empty(result.Findings);
        Assert.Empty(result.Skipped);
        Assert.Equal(1, result.Inspected);
    }

    [Theory]
    [InlineData("<Border Margin=\"{DynamicResource RingMargin}\" />")]
    [InlineData("<Border><Border.Margin><StaticResource ResourceKey=\"RingMargin\" /></Border.Margin></Border>")]
    public void AMarginMarkupDoesNotEvaluate_IsNamedInSkipped(string root)
    {
        XamlRuleResult result = RunRoot(root);

        Assert.Empty(result.Findings);
        Assert.Equal(0, result.Inspected);
        Assert.Equal("Border in an adorner", Assert.Single(result.Skipped).Subject);
    }

    [Theory]
    [InlineData("<Border Margin=\"-4\" />")]
    [InlineData("<ItemsControl><ItemsControl.ItemsPanel><Template><Border Margin=\"-4\" /></Template></ItemsControl.ItemsPanel></ItemsControl>")]
    public void MarkupWithNoAdorner_InspectsNothing(string content)
    {
        XamlRuleResult result = Run(content);

        Assert.Equal(0, result.Inspected);
        Assert.Empty(result.Findings);
    }

    /// <summary>A badge over a corner reaches no edge the moved clip cuts.</summary>
    [Theory]
    [InlineData("<Border Width=\"10\" Height=\"10\" HorizontalAlignment=\"Right\" VerticalAlignment=\"Top\" Margin=\"0,-4,-4,0\" />")]
    [InlineData("<Border HorizontalAlignment=\"Left\" VerticalAlignment=\"Top\" Margin=\"-4,-4,0,0\" />")]
    [InlineData("<Border Width=\"10\" MaxHeight=\"10\" Margin=\"-4\" />")]
    public void ARootAlignedOrSizedWhereItsMarginMovesIt_IsNamedInSkipped(string root)
    {
        XamlRuleResult result = RunRoot(root);

        Assert.Empty(result.Findings);
        Assert.Equal(0, result.Inspected);
        Assert.Contains("is not decided from markup", Assert.Single(result.Skipped).Reason, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("<Border HorizontalAlignment=\"Left\" Margin=\"-4\" />", "loses 4 px of its bottom wherever")]
    [InlineData("<Border Height=\"10\" VerticalAlignment=\"Top\" Margin=\"-4\" />", "loses 4 px of its right wherever")]
    [InlineData("<Border HorizontalAlignment=\"Stretch\" Margin=\"-4,0\" />", "loses 4 px of its right wherever")]
    public void ARootThatStretchesOneWay_LosesThatEdge(string root, string says) =>
        Assert.Contains(says, Assert.Single(RunRoot(root).Findings).Message, StringComparison.Ordinal);
}
