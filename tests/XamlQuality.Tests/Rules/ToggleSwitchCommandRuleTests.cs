using Bennewitz.Ninja.XamlQuality;
using Bennewitz.Ninja.XamlQuality.Rules;
using Xunit;

namespace XamlQuality.Tests.Rules;

/// <summary><see cref="ToggleSwitchCommandRule"/> against markup written for the test.</summary>
public sealed class ToggleSwitchCommandRuleTests
{
    private static XamlRuleResult Run(string content, params string[] additional) =>
        MarkupFolder.Analyze(new ToggleSwitchCommandRule(additional), content);

    [Fact]
    public void AToggleSwitchWithACommand_IsReported()
    {
        XamlRuleResult result = Run("<ToggleSwitch x:Name=\"Wifi\" Command=\"{Binding Apply}\" />");

        XamlFinding finding = Assert.Single(result.Findings);
        Assert.Equal("BNXQ1013", finding.RuleId);
        Assert.Equal(2, finding.Line);
        Assert.Contains("This ToggleSwitch (Wifi) has a Command", finding.Message, StringComparison.Ordinal);
        Assert.Equal(1, result.Inspected);
        Assert.Empty(result.Skipped);
    }

    [Theory]
    [InlineData("<ToggleSwitch IsChecked=\"{Binding On, Mode=TwoWay}\" Command=\"{Binding Apply}\" />")]
    [InlineData("<ToggleSwitch><ToggleSwitch.Command><Binding Path=\"Apply\" /></ToggleSwitch.Command></ToggleSwitch>")]
    [InlineData("<ToggleSwitch Button.Command=\"{Binding Apply}\" />")]
    [InlineData("<ToggleSwitch><Button.Command><Binding Path=\"Apply\" /></Button.Command></ToggleSwitch>")]
    public void ACommand_IsReportedHoweverItIsWritten_ATwoWayBoundSwitchsIncluded(string content) => Assert.Single(Run(content).Findings);

    [Theory]
    [InlineData("<ToggleSwitch IsChecked=\"{Binding On}\" />")]
    [InlineData("<ToggleSwitch Command=\"{x:Null}\" />")]
    [InlineData("<ToggleSwitch><ToggleSwitch.Command><x:Null /></ToggleSwitch.Command></ToggleSwitch>")]
    [InlineData("<ToggleSwitch CommandParameter=\"1\" />")]
    [InlineData("<ToggleSwitch local:Tap.Command=\"{Binding Apply}\" />")]
    [InlineData("<ToggleSwitch><Button Command=\"{Binding Apply}\" /></ToggleSwitch>")]
    public void ASwitchWithNoCommandOfItsOwn_IsClean(string content)
    {
        XamlRuleResult result = Run(content);

        Assert.Empty(result.Findings);
        Assert.Equal(1, result.Inspected);
    }

    [Theory]
    [InlineData("<Style Selector=\"ToggleSwitch\">", "</Style>", "Style")]
    [InlineData("<Style Selector=\"StackPanel ToggleSwitch.wide\">", "</Style>", "Style")]
    [InlineData("<Style Selector=\":is(ToggleSwitch)\">", "</Style>", "Style")]
    [InlineData("<ControlTheme x:Key=\"A\" TargetType=\"{x:Type ToggleSwitch}\">", "</ControlTheme>", "ControlTheme")]
    [InlineData("<ControlTheme x:Key=\"A\" TargetType=\"ToggleSwitch\"><Style Selector=\"^:checked\">", "</Style></ControlTheme>", "Style")]
    [InlineData("<ControlTheme x:Key=\"A\" TargetType=\"Card\"><Style Selector=\"^ /template/ ToggleSwitch\">", "</Style></ControlTheme>", "Style")]
    public void ACommandAStyleOrAThemeGives_IsReportedAtItsSetter(string open, string close, string holder)
    {
        XamlRuleResult result = Run($"<UserControl.Styles>{open}\n<Setter Property=\"Command\" Value=\"{{Binding Apply}}\" />{close}</UserControl.Styles>");

        XamlFinding finding = Assert.Single(result.Findings);
        Assert.Equal(3, finding.Line);
        Assert.StartsWith($"This {holder} gives every ToggleSwitch it reaches a Command", finding.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("<Style Selector=\"Button\"><Setter Property=\"Command\" Value=\"{Binding Apply}\" /></Style>")]
    [InlineData("<Style Selector=\"ToggleSwitch\"><Setter Property=\"Command\" Value=\"{x:Null}\" /></Style>")]
    [InlineData("<Style Selector=\"ToggleSwitch Button\"><Setter Property=\"Command\" Value=\"{Binding Apply}\" /></Style>")]
    [InlineData("<ControlTheme x:Key=\"A\" TargetType=\"ToggleSwitch\"><Style Selector=\"^ /template/ Button\"><Setter Property=\"Command\" Value=\"{Binding Apply}\" /></Style></ControlTheme>")]
    public void AStyleThatGivesNoSwitchACommand_SaysNothing(string style)
    {
        XamlRuleResult result = Run($"<UserControl.Styles>{style}</UserControl.Styles>");

        Assert.Empty(result.Findings);
        Assert.Empty(result.Skipped);
        Assert.Equal(0, result.Inspected);
    }

    [Fact]
    public void AStyleThatReachesASwitchByABaseType_IsNamedInSkipped()
    {
        XamlRuleResult result = Run("<UserControl.Styles><Style Selector=\":is(Button)\"><Setter Property=\"Command\" Value=\"{Binding Apply}\" /></Style></UserControl.Styles>");

        Assert.Empty(result.Findings);
        Assert.Equal("Style :is(Button)", Assert.Single(result.Skipped).Subject);
    }

    [Fact]
    public void AConsumersOwnSwitch_IsCoveredByName()
    {
        const string Content = "<local:PowerSwitch Command=\"{Binding Apply}\" />";

        Assert.Equal(0, Run(Content).Inspected);
        Assert.Single(Run(Content, "PowerSwitch").Findings);
    }

    [Fact]
    public void AnotherFrameworksSwitch_IsLeftOut() =>
        Assert.Equal(0, MarkupFolder.Analyze(
            new ToggleSwitchCommandRule(), "<StackPanel />", $"<StackPanel {MarkupFolder.Wpf}><ToggleSwitch Command=\"{{Binding Apply}}\" /></StackPanel>").Inspected);
}
