using Bennewitz.Ninja.XamlQuality;
using Bennewitz.Ninja.XamlQuality.Rules;
using Xunit;

namespace XamlQuality.Tests.Rules;

/// <summary><see cref="TooltipOffsetRule"/> against markup written for the test.</summary>
public sealed class TooltipOffsetRuleTests
{
    private const string OffsetStyle = "<Setter Property=\"ToolTip.VerticalOffset\" Value=\"0\" />";
    private const string TopSetter = "<Setter Property=\"ToolTip.Placement\" Value=\"Top\" />";

    private static XamlRuleResult Run(string content) => MarkupFolder.Analyze(new TooltipOffsetRule(), content);

    [Fact]
    public void ATipPlacedAboveWithNoOffset_IsReported()
    {
        XamlRuleResult result = Run("<Button ToolTip.Tip=\"Save\" ToolTip.Placement=\"Top\" />");

        XamlFinding finding = Assert.Single(result.Findings);
        Assert.Equal("BNXQ1023", finding.RuleId);
        Assert.Equal(2, finding.Line);
        Assert.Contains("This Button places its tooltip Top", finding.Message, StringComparison.Ordinal);
        Assert.Contains("It moves this one down, over the control.", finding.Message, StringComparison.Ordinal);
        Assert.Equal(1, result.Inspected);
    }

    [Theory]
    [InlineData("Top", "It moves this one down")]
    [InlineData("TopEdgeAlignedLeft", "It moves this one down")]
    [InlineData("TopEdgeAlignedRight", "It moves this one down")]
    [InlineData("Bottom", "Where the window's lower edge turns the tip up")]
    [InlineData("BottomEdgeAlignedLeft", "Where the window's lower edge turns the tip up")]
    [InlineData("BottomEdgeAlignedRight", "Where the window's lower edge turns the tip up")]
    [InlineData("bottom", "Where the window's lower edge turns the tip up")]
    public void EachPlacementTheOffsetHarms_IsReportedForWhatItDoes(string placement, string says) =>
        Assert.Contains(says, Assert.Single(Run($"<Button ToolTip.Placement=\"{placement}\" />").Findings).Message, StringComparison.Ordinal);

    [Theory]
    [InlineData("Pointer")]
    [InlineData("Left")]
    [InlineData("Right")]
    [InlineData("LeftEdgeAlignedTop")]
    [InlineData("LeftEdgeAlignedBottom")]
    [InlineData("RightEdgeAlignedTop")]
    [InlineData("RightEdgeAlignedBottom")]
    [InlineData("Center")]
    [InlineData("AnchorAndGravity")]
    [InlineData("Custom")]
    public void APlacementAnOffsetOf0WouldNotMend_IsClean(string placement)
    {
        XamlRuleResult result = Run($"<Button ToolTip.Placement=\"{placement}\" />");

        Assert.Empty(result.Findings);
        Assert.Empty(result.Skipped);
        Assert.Equal(1, result.Inspected);
    }

    [Theory]
    [InlineData("<Button><ToolTip.Placement>Top</ToolTip.Placement></Button>")]
    [InlineData("<Button xmlns:c=\"using:Avalonia.Controls\" c:ToolTip.Placement=\"Top\" />")]
    [InlineData("<Button.Styles><Style Selector=\"Button\"><Setter Property=\"(ToolTip.Placement)\" Value=\"Top\" /></Style></Button.Styles>")]
    [InlineData("<Style Selector=\"Button\"><Setter Property=\"ToolTip.Placement\">Top</Setter></Style>")]
    [InlineData("<Style xmlns:c=\"using:Avalonia.Controls\" Selector=\"Button\"><Setter Property=\"c:ToolTip.Placement\" Value=\"Top\" /></Style>")]
    [InlineData("<ControlTheme TargetType=\"Button\">" + TopSetter + "</ControlTheme>")]
    public void EverySpellingThatPlacesATip_IsRead(string content) => Assert.Single(Run(content).Findings);

    [Theory]
    [InlineData("<Button ToolTip.Placement=\"Top\" ToolTip.VerticalOffset=\"0\" />")]
    [InlineData("<Button ToolTip.Placement=\"Top\" ToolTip.VerticalOffset=\"-4\" />")]
    [InlineData("<Button ToolTip.Placement=\"Top\" ToolTip.VerticalOffset=\"{Binding Gap}\" />")]
    [InlineData("<Button ToolTip.Placement=\"{Binding Where}\" ToolTip.VerticalOffset=\"0\" />")]
    [InlineData("<Button ToolTip.Placement=\"Top\"><ToolTip.VerticalOffset>0</ToolTip.VerticalOffset></Button>")]
    [InlineData("<Style Selector=\"Button\">" + TopSetter + OffsetStyle + "</Style>")]
    [InlineData("<ControlTheme TargetType=\"Button\">" + OffsetStyle + TopSetter + "</ControlTheme>")]
    public void APlacementGivenWithAnOffset_IsClean(string content)
    {
        XamlRuleResult result = Run(content);

        Assert.Empty(result.Findings);
        Assert.Empty(result.Skipped);
        Assert.Equal(1, result.Inspected);
    }

    /// <summary>The offset is not inherited, one of another owner's is not the tooltip's, and a style gives it only to what it picks and reaches.</summary>
    [Theory]
    [InlineData("<StackPanel ToolTip.VerticalOffset=\"0\"><Button ToolTip.Placement=\"Top\" /></StackPanel>")]
    [InlineData("<Button ToolTip.Placement=\"Top\" ToolTip.HorizontalOffset=\"0\" />")]
    [InlineData("<Button ToolTip.Placement=\"Top\" local:ToolTip.VerticalOffset=\"0\" />")]
    [InlineData("<Button ToolTip.Placement=\"Top\" />\n<Style Selector=\"TextBox\">" + OffsetStyle + "</Style>")]
    [InlineData("<Button ToolTip.Placement=\"Top\" />\n<ControlTheme TargetType=\"TextBox\">" + OffsetStyle + "</ControlTheme>")]
    [InlineData("<Button ToolTip.Placement=\"Top\" />\n<Panel><Panel.Styles><Style Selector=\"Button\">" + OffsetStyle + "</Style></Panel.Styles></Panel>")]
    [InlineData("<Style Selector=\"Button\">" + TopSetter + "</Style>\n<Style Selector=\"Border, TextBox.a\">" + OffsetStyle + "</Style>")]
    public void AnOffsetThatDoesNotReachTheControl_AnswersNothing(string content) => Assert.Single(Run(content).Findings);

    [Theory]
    [InlineData("<Button ToolTip.Placement=\"Top\" />", "<Style Selector=\"Button.tip\">" + OffsetStyle + "</Style>")]
    [InlineData("<Button ToolTip.Placement=\"Top\" />", "<Style Selector=\":is(Control)\">" + OffsetStyle + "</Style>")]
    [InlineData("<Button ToolTip.Placement=\"Top\" />", "<ControlTheme TargetType=\"Button\">" + OffsetStyle + "</ControlTheme>")]
    [InlineData("<Button ToolTip.Placement=\"Top\" />", "<ControlTheme TargetType=\"Button\"><Style Selector=\"^.tip\">" + OffsetStyle + "</Style></ControlTheme>")]
    [InlineData("<local:Mine ToolTip.Placement=\"Top\" />", "<Style Selector=\"TextBox\">" + OffsetStyle + "</Style>")]
    [InlineData("<Style Selector=\"Button.up\">" + TopSetter + "</Style>", "<Style Selector=\"Button\">" + OffsetStyle + "</Style>")]
    [InlineData("<Style Selector=\"Button\">" + TopSetter + "</Style>", "<Style Selector=\":is(Control)\">" + OffsetStyle + "</Style>")]
    [InlineData("<Style Selector=\"Button\">" + TopSetter + "</Style>", "<ControlTheme TargetType=\"TextBox\">" + OffsetStyle + "</ControlTheme>")]
    [InlineData("<Style Selector=\"Button /template/ Border\">" + TopSetter + "</Style>", "<Style Selector=\"Panel\">" + OffsetStyle + "</Style>")]
    [InlineData("<Panel><DataTemplate><Button ToolTip.Placement=\"Top\" /></DataTemplate></Panel>", "<Panel><Panel.Styles><Style Selector=\"Button\">" + OffsetStyle + "</Style></Panel.Styles></Panel>")]
    public void AnOffsetAnotherStyleMayGive_IsNamedInSkipped(string placed, string given)
    {
        XamlRuleResult result = Run(placed + "\n" + given);

        Assert.Empty(result.Findings);
        Assert.Equal(0, result.Inspected);
        Assert.Contains("View.axaml:3", Assert.Single(result.Skipped).Reason, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("<Button ToolTip.Placement=\"{Binding Where}\" />", "Button")]
    [InlineData("<Button><ToolTip.Placement><Binding Path=\"Where\" /></ToolTip.Placement></Button>", "Button")]
    [InlineData("<Style Selector=\"Button\"><Setter Property=\"ToolTip.Placement\" Value=\"{DynamicResource Where}\" /></Style>", "Style Button")]
    public void APlacementMarkupDoesNotEvaluate_IsNamedInSkipped(string content, string subject)
    {
        XamlRuleResult result = Run(content);

        Assert.Empty(result.Findings);
        Assert.Equal(0, result.Inspected);
        Assert.Equal(subject, Assert.Single(result.Skipped).Subject);
    }

    [Theory]
    [InlineData("<Button ToolTip.Tip=\"Save\" />")]
    [InlineData("<Button local:ToolTip.Placement=\"Top\" />")]
    [InlineData("<Popup Placement=\"Top\" />")]
    [InlineData("<Style Selector=\"Popup\"><Setter Property=\"Placement\" Value=\"Top\" /></Style>")]
    public void MarkupThatPlacesNoTooltip_InspectsNothing(string content)
    {
        XamlRuleResult result = Run(content);

        Assert.Equal(0, result.Inspected);
        Assert.Empty(result.Findings);
        Assert.Empty(result.Skipped);
    }

    [Fact]
    public void WpfsMarkup_IsLeftOut()
    {
        using MarkupFolder folder = new();
        folder.Write("View.xaml", $"<UserControl {MarkupFolder.Wpf}><Button ToolTip.Placement=\"Top\" /></UserControl>");

        XamlRuleResult result = folder.Run(new TooltipOffsetRule());

        Assert.Empty(result.Findings);
        Assert.Equal(0, result.Inspected);
    }
}
