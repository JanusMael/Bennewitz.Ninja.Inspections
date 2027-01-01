using Bennewitz.Ninja.XamlQuality;
using Bennewitz.Ninja.XamlQuality.Rules;
using Xunit;

namespace XamlQuality.Tests.Rules;

/// <summary><see cref="WindowFontRule"/> against markup written for the test.</summary>
public sealed class WindowFontRuleTests
{
    private const string FluentKey = "ContentControlThemeFontFamily";
    private const string SemiKey = "DefaultFontFamily";

    private static readonly string FontWindow = Window("FontFamily=\"Inter\"");

    private static string Window(string attributes, string held = "") => $"<Window {MarkupFolder.Avalonia} {attributes}>{held}</Window>";

    private static string App(string theme, string resources = "", string styles = "") =>
        $"<Application {MarkupFolder.Avalonia}><Application.Resources>{resources}</Application.Resources><Application.Styles>{theme}{styles}</Application.Styles></Application>";

    private static string Font(string key) => $"<FontFamily x:Key=\"{key}\">Inter</FontFamily>";

    private static string Style(string selector, string value = "Inter") =>
        $"<Style Selector=\"{selector}\"><Setter Property=\"FontFamily\" Value=\"{value}\" /></Style>";

    private static XamlRuleResult Run(params string[] files) => MarkupFolder.Analyze(new WindowFontRule(), "<Border />", files);

    private static void AssertClean(XamlRuleResult result, int inspected)
    {
        Assert.Empty(result.Findings);
        Assert.Empty(result.Skipped);
        Assert.Equal(inspected, result.Inspected);
    }

    [Fact]
    public void AWindowsFontWithTheThemesKeyLeftAlone_IsReported()
    {
        XamlRuleResult result = Run(FontWindow, App("<FluentTheme />"));

        XamlFinding finding = Assert.Single(result.Findings);
        Assert.Equal("BNXQ1025", finding.RuleId);
        Assert.Equal("Other0.axaml", finding.RelativePath);
        Assert.Equal(1, finding.Line);
        Assert.StartsWith("This Window sets a FontFamily, which its flyouts, context menus and tooltips do not take", finding.Message, StringComparison.Ordinal);
        Assert.Contains("Define ContentControlThemeFontFamily as that font in the application's resources", finding.Message, StringComparison.Ordinal);
        Assert.Equal(1, result.Inspected);
        Assert.Empty(result.Skipped);
    }

    [Theory]
    [InlineData("<FluentTheme />", FluentKey, SemiKey)]
    [InlineData("<SimpleTheme />", FluentKey, SemiKey)]
    [InlineData("<local:SemiTheme />", SemiKey, FluentKey)]
    public void EachThemesOwnKey_AnswersIt_AndAnothersDoesNot(string theme, string own, string other)
    {
        AssertClean(Run(FontWindow, App(theme, Font(own))), inspected: 1);
        Assert.Contains($"Define {own} as", Assert.Single(Run(FontWindow, App(theme, Font(other))).Findings).Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(FluentKey)]
    [InlineData(SemiKey)]
    public void WhereNoThemeIsShown_EitherKeyAnswersIt(string key)
    {
        AssertClean(Run(FontWindow, App("", Font(key))), inspected: 1);
        Assert.Contains($"Define {FluentKey}, or under Semi {SemiKey}, as", Assert.Single(Run(FontWindow, App("")).Findings).Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Window")]
    [InlineData("Window.dialog")]
    [InlineData("local|MainWindow")]
    [InlineData(":is(Window)")]
    public void AStyleForAWindow_IsReportedAtItsSetter(string selector)
    {
        XamlFinding finding = Assert.Single(Run(App("<FluentTheme />", styles: "\n" + Style(selector))).Findings);

        Assert.Equal(2, finding.Line);
        Assert.StartsWith($"The style for {selector} sets a FontFamily", finding.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("TextBlock")]
    [InlineData("UserControl")]
    [InlineData("Window TextBlock")]
    public void AStyleForAnythingElse_IsNotInspected(string selector) => AssertClean(Run(App("<FluentTheme />", styles: Style(selector))), inspected: 0);

    [Fact]
    public void AControlTheme_IsNotInspected() => AssertClean(
        Run(App("<FluentTheme />", "<ControlTheme x:Key=\"W\" TargetType=\"Window\"><Setter Property=\"FontFamily\" Value=\"Inter\" /></ControlTheme>")), inspected: 0);

    [Theory]
    [InlineData("<Window {0}><Window.FontFamily>Inter</Window.FontFamily></Window>")]
    [InlineData("<Window {0}><Window.FontFamily><FontFamily>Inter</FontFamily></Window.FontFamily></Window>")]
    [InlineData("<Window {0} TextElement.FontFamily=\"Inter\" />")]
    [InlineData("<local:AppWindow {0} FontFamily=\"Inter\" />")]
    public void EverySpellingOfAWindowsFont_IsReported(string markup) =>
        Assert.Single(Run(markup.Replace("{0}", MarkupFolder.Avalonia, StringComparison.Ordinal), App("<FluentTheme />")).Findings);

    [Theory]
    [InlineData("<UserControl {0} FontFamily=\"Inter\" />")]
    [InlineData("<Window {0} FontSize=\"12\"><TextBlock FontFamily=\"Inter\" /></Window>")]
    [InlineData("<Border {0}><local:PreviewWindow FontFamily=\"Inter\" /></Border>")]
    public void WhatIsNoWindowsFont_IsNotInspected(string markup) =>
        AssertClean(Run(markup.Replace("{0}", MarkupFolder.Avalonia, StringComparison.Ordinal), App("<FluentTheme />")), inspected: 0);

    [Theory]
    [InlineData(FluentKey)]
    [InlineData(SemiKey)]
    public void AWindowThatTakesTheThemesOwnKey_IsNotInspected(string key)
    {
        AssertClean(Run(Window($"FontFamily=\"{{DynamicResource {key}}}\""), App("<FluentTheme />")), inspected: 0);
        AssertClean(Run(App("<FluentTheme />", styles: Style("Window", $"{{StaticResource {key}}}"))), inspected: 0);
        AssertClean(Run(Window("", $"<Window.FontFamily><DynamicResource ResourceKey=\"{key}\" /></Window.FontFamily>"), App("<FluentTheme />")), inspected: 0);
        AssertClean(
            Run(App("<FluentTheme />", styles: $"<Style Selector=\"Window\"><Setter Property=\"FontFamily\"><DynamicResource ResourceKey=\"{key}\" /></Setter></Style>")),
            inspected: 0);
    }

    [Theory]
    [InlineData("PopupRoot")]
    [InlineData("ToolTip")]
    [InlineData(":is(TopLevel)")]
    [InlineData(":is(WindowBase)")]
    [InlineData(":is(InputElement)")]
    [InlineData("MenuItem")]
    [InlineData("TextBlock")]
    [InlineData("Button, TextBlock")]
    [InlineData(":is(TextBlock)")]
    [InlineData("ToolTip TextBlock")]
    [InlineData("FlyoutPresenter TextBlock")]
    [InlineData("PopupRoot /template/ ContentPresenter")]
    public void AStyleThatGivesPopupsAFont_LeavesItUndecided(string selector)
    {
        XamlRuleResult result = Run(FontWindow, App("<FluentTheme />", styles: Style(selector)));

        Assert.Empty(result.Findings);
        Assert.Contains("gives some popups one of their own", Assert.Single(result.Skipped).Reason, StringComparison.Ordinal);
        Assert.Equal(0, result.Inspected);
    }

    [Theory]
    [InlineData("TextBlock.title")]
    [InlineData("Button TextBlock")]
    public void AStyleForSomeText_LeavesItReported(string selector) =>
        Assert.Single(Run(FontWindow, App("<FluentTheme />", styles: Style(selector))).Findings);

    [Fact]
    public void AStyleForEveryTextOfOneView_LeavesItReported() =>
        Assert.Single(Run(FontWindow, App("<FluentTheme />"), $"<UserControl {MarkupFolder.Avalonia}><UserControl.Styles>{Style("TextBlock")}</UserControl.Styles></UserControl>").Findings);

    [Fact]
    public void AScanWithNoApplication_LeavesItUndecided()
    {
        XamlRuleResult result = Run(FontWindow);

        Assert.Empty(result.Findings);
        Assert.Contains("the scan holds no file whose root is Application", Assert.Single(result.Skipped).Reason, StringComparison.Ordinal);
        Assert.Equal(0, result.Inspected);
    }

    [Fact]
    public void AScanWithNoApplication_ThatDefinesTheKey_IsClean() =>
        AssertClean(Run(FontWindow, $"<ResourceDictionary {MarkupFolder.Avalonia}>{Font(SemiKey)}</ResourceDictionary>"), inspected: 1);

    [Fact]
    public void OtherFrameworksMarkup_IsNotInspected() => AssertClean(Run($"<Window {MarkupFolder.Wpf} FontFamily=\"Inter\" />", App("<FluentTheme />")), inspected: 0);

    [Fact]
    public void MarkupWithNoWindow_InspectsNothing() => AssertClean(Run(App("<FluentTheme />")), inspected: 0);
}
