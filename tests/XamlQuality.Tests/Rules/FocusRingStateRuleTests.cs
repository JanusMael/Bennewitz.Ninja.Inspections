using Bennewitz.Ninja.XamlQuality;
using Bennewitz.Ninja.XamlQuality.Rules;
using Xunit;

namespace XamlQuality.Tests.Rules;

/// <summary><see cref="FocusRingStateRule"/> against markup written for the test.</summary>
public sealed class FocusRingStateRuleTests
{
    private const string Ring = "<Setter Property=\"FocusAdorner\"><FocusAdornerTemplate><Border /></FocusAdornerTemplate></Setter>";
    private const string Keyed = "<Setter Property=\"FocusAdorner\" Value=\"{StaticResource Ring}\" />";

    private static XamlRuleResult Run(string styles, string view = "") =>
        MarkupFolder.Analyze(new FocusRingStateRule(), $"<UserControl.Styles>{styles}</UserControl.Styles>{view}");

    [Fact]
    public void ARingAStateGives_IsReported()
    {
        XamlRuleResult result = Run($"<Style Selector=\"ToggleButton:checked\">\n{Ring}</Style>");

        XamlFinding finding = Assert.Single(result.Findings);
        Assert.Equal("BNXQ1015", finding.RuleId);
        Assert.Equal(3, finding.Line);
        Assert.Contains("sets FocusAdorner under :checked", finding.Message, StringComparison.Ordinal);
        Assert.Equal(1, result.Inspected);
    }

    [Theory]
    [InlineData("ListBoxItem:selected Button", ":selected")]
    [InlineData("ToggleButton[IsChecked=True]", "[IsChecked=True]")]
    [InlineData("ToggleButton:not(:checked)", ":checked")]
    [InlineData("ToggleButton:focus-visible:checked", ":checked")]
    [InlineData("Button.wide:pointerover", ":pointerover")]
    [InlineData("ToggleButton:checked, Button:pressed", ":checked")]
    public void EveryStateThatCanChangeWhileFocused_IsReported(string selector, string named)
    {
        XamlFinding finding = Assert.Single(Run($"<Style Selector=\"{selector}\">{Ring}</Style>").Findings);

        Assert.Contains($"under {named}.", finding.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("<ControlTheme x:Key=\"A\" TargetType=\"ToggleButton\"><Style Selector=\"^:checked\">", "</Style></ControlTheme>")]
    [InlineData("<Style Selector=\"ToggleButton:checked\"><Style Selector=\"^.wide\">", "</Style></Style>")]
    public void AStateAnOuterStyleOrAThemeAsksFor_IsReported(string open, string close) =>
        Assert.Single(Run(open + Ring + close).Findings);

    [Theory]
    [InlineData("ToggleButton")]
    [InlineData("ToggleButton:focus")]
    [InlineData("ToggleButton:focus-visible")]
    [InlineData("Panel:focus-within ToggleButton")]
    [InlineData("ToggleButton:disabled")]
    [InlineData("ListBoxItem:nth-child(2n+1)")]
    [InlineData(":is(ToggleButton)")]
    [InlineData("ToggleButton#Wifi")]
    [InlineData("ToggleButton.wide")]
    [InlineData("ToggleButton, ToggleButton:checked")]
    public void ARingThatHoldsWhileFocusLasts_IsClean(string selector)
    {
        XamlRuleResult result = Run($"<Style Selector=\"{selector}\">{Ring}</Style>", "<ToggleButton Classes=\"wide\" Classes.narrow=\"{Binding Narrow}\" />");

        Assert.Empty(result.Findings);
        Assert.Equal(1, result.Inspected);
    }

    [Fact]
    public void AClassABindingSwitches_IsAState()
    {
        string style = $"<Style Selector=\"ToggleButton.wide\">{Ring}</Style>";

        Assert.Single(Run(style, "<ToggleButton Classes.wide=\"{Binding Wide}\" />").Findings);
        Assert.Empty(Run(style, "<ToggleButton Classes.wide=\"True\" />").Findings);
    }

    [Fact]
    public void TheSameRingPlainlyAndUnderAState_IsTheFix()
    {
        string plain = $"<Style Selector=\"ToggleButton\">{Keyed}</Style>";

        Assert.Empty(Run(plain + $"<Style Selector=\"ToggleButton:checked\">{Keyed}</Style>").Findings);
        Assert.Empty(Run($"<ControlTheme x:Key=\"A\" TargetType=\"ToggleButton\">{Keyed}<Style Selector=\"^:checked\">{Keyed}</Style></ControlTheme>").Findings);
        Assert.Single(Run(plain + $"<Style Selector=\"ToggleButton:checked\">{Keyed.Replace("Ring", "Other", StringComparison.Ordinal)}</Style>").Findings);
        Assert.Single(Run(plain + $"<Style Selector=\"CheckBox:checked\">{Keyed}</Style>").Findings);
        Assert.Single(Run($"<Style Selector=\"ToggleButton:checked\">{Keyed}</Style>").Findings);
    }

    [Theory]
    [InlineData("<Setter Property=\"Control.FocusAdorner\" Value=\"{x:Null}\" />")]
    [InlineData("<Setter Property=\"(Control.FocusAdorner)\"><Setter.Value><FocusAdornerTemplate><Border /></FocusAdornerTemplate></Setter.Value></Setter>")]
    public void TheSettersOtherSpellings_Count(string setter) =>
        Assert.Single(Run($"<Style Selector=\"ToggleButton:checked\">{setter}</Style>").Findings);

    [Fact]
    public void MarkupWithNoRing_InspectsNothing()
    {
        XamlRuleResult result = Run("<Style Selector=\"ToggleButton:checked\"><Setter Property=\"Opacity\" Value=\"1\" /></Style>");

        Assert.Equal(0, result.Inspected);
        Assert.Empty(result.Findings);
    }

    /// <summary>The ring a control has as focus arrives is the fix only where every control the state's style reaches has it by then.</summary>
    [Theory]
    [InlineData("ToggleButton.accent", 1)]
    [InlineData("ToggleButton:disabled", 1)]
    [InlineData("ToolBar ToggleButton", 1)]
    [InlineData("ToggleButton#Wifi", 1)]
    [InlineData("ToggleButton:focus-visible", 0)]
    [InlineData("Button, ToggleButton", 0)]
    public void TheSameRingIsTheFix_OnlyWhereEveryControlOfTheTypeHasIt(string plain, int findings) =>
        Assert.Equal(findings, Run($"<Style Selector=\"{plain}\">{Keyed}</Style><Style Selector=\"ToggleButton:checked\">{Keyed}</Style>").Findings.Count);

    [Theory]
    [InlineData("<StackPanel><StackPanel.Styles>PLAIN</StackPanel.Styles></StackPanel><StackPanel><StackPanel.Styles>STATE</StackPanel.Styles></StackPanel>", 1)]
    [InlineData("<StackPanel><StackPanel.Styles>PLAIN</StackPanel.Styles><Panel><Panel.Styles>STATE</Panel.Styles></Panel></StackPanel>", 0)]
    [InlineData("<StackPanel><StackPanel.Styles><ContainerQuery Name=\"c\" Query=\"min-width:10\">PLAIN</ContainerQuery>STATE</StackPanel.Styles></StackPanel>", 1)]
    public void TheSameRingIsTheFix_OnlyWhereItReaches(string view, int findings) =>
        Assert.Equal(
            findings,
            Run("", view.Replace("PLAIN", $"<Style Selector=\"ToggleButton\">{Keyed}</Style>", StringComparison.Ordinal)
                .Replace("STATE", $"<Style Selector=\"ToggleButton:checked\">{Keyed}</Style>", StringComparison.Ordinal)).Findings.Count);

    [Theory]
    [InlineData("", 1)]
    [InlineData("BasedOn=\"{StaticResource A}\"", 0)]
    public void AnotherThemesRing_IsTheFixOnlyForOneBasedOnIt(string based, int findings) =>
        Assert.Equal(
            findings,
            Run($"<ControlTheme x:Key=\"A\" TargetType=\"ToggleButton\">{Keyed}</ControlTheme>"
                + $"<ControlTheme x:Key=\"B\" TargetType=\"ToggleButton\" {based}><Style Selector=\"^:checked\">{Keyed}</Style></ControlTheme>").Findings.Count);

    [Fact]
    public void ARingInAnotherFile_MayReachEveryView()
    {
        string plain = $"<Styles {MarkupFolder.Avalonia}><Style Selector=\"ToggleButton\">{Keyed}</Style></Styles>";

        Assert.Empty(MarkupFolder.Analyze(
            new FocusRingStateRule(), $"<UserControl.Styles><Style Selector=\"ToggleButton:checked\">{Keyed}</Style></UserControl.Styles>", plain).Findings);
    }
}
