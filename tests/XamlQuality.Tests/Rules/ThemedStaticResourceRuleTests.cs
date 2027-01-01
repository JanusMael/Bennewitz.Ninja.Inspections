using Bennewitz.Ninja.XamlQuality;
using Bennewitz.Ninja.XamlQuality.Rules;
using Xunit;

namespace XamlQuality.Tests.Rules;

/// <summary><see cref="ThemedStaticResourceRule"/> against markup written for the test.</summary>
public sealed class ThemedStaticResourceRuleTests
{
    private const string Brush = "<SolidColorBrush x:Key=\"Card\" Color=\"Red\" />";

    private static XamlRuleResult Run(string content, params string[] others) => MarkupFolder.Analyze(new ThemedStaticResourceRule(), content, others);

    /// <summary>A file whose theme dictionaries each hold what its entry says, and whose own entries are <paramref name="flat"/>.</summary>
    private static string Palette(string flat, params (string Variant, string Held)[] variants) =>
        $"<ResourceDictionary {MarkupFolder.Avalonia}>{flat}<ResourceDictionary.ThemeDictionaries>"
        + string.Concat(variants.Select(variant => $"<ResourceDictionary x:Key=\"{variant.Variant}\">{variant.Held}</ResourceDictionary>"))
        + "</ResourceDictionary.ThemeDictionaries></ResourceDictionary>";

    private static string Themed(params string[] variants) => Palette("", [.. variants.Select(variant => (variant, Brush))]);

    private static void AssertClean(XamlRuleResult result, int inspected = 1)
    {
        Assert.Empty(result.Findings);
        Assert.Empty(result.Skipped);
        Assert.Equal(inspected, result.Inspected);
    }

    [Fact]
    public void AKeyOnlyTheVariantsDefine_IsReportedWhereItIsTaken()
    {
        XamlRuleResult result = Run("<StackPanel>\n<Border Background=\"{StaticResource Card}\" />\n</StackPanel>", Themed("Light", "Dark"));

        XamlFinding finding = Assert.Single(result.Findings);
        Assert.Equal("BNXQ1024", finding.RuleId);
        Assert.Equal("View.axaml", finding.RelativePath);
        Assert.Equal(3, finding.Line);
        Assert.StartsWith(
            "This StaticResource asks for no theme variant here, and markup defines 'Card' only for Light and Dark, so it finds none of those.",
            finding.Message, StringComparison.Ordinal);
        Assert.EndsWith("Take 'Card' with a DynamicResource, which a control's property and a setter take.", finding.Message, StringComparison.Ordinal);
        Assert.Equal(1, result.Inspected);
        Assert.Empty(result.Skipped);
    }

    [Theory]
    [InlineData("<Border Background=\"{StaticResource ResourceKey=Card}\" />")]
    [InlineData("<Border Background=\"{StaticResourceExtension Card}\" />")]
    [InlineData("<Border><Border.Background><StaticResource ResourceKey=\"Card\" /></Border.Background></Border>")]
    [InlineData("<Border Background=\"{Binding Fill, TargetNullValue={StaticResource Card}}\" />")]
    [InlineData("<Border Background=\"{Binding Fill, Converter={local:Pick {StaticResource Card}}}\" />")]
    [InlineData("<Border><Border.Styles><Style Selector=\"Border\"><Setter Property=\"Background\" Value=\"{StaticResource Card}\" /></Style></Border.Styles></Border>")]
    public void EverySpellingOfAStaticReference_IsReported(string markup) => Assert.Single(Run(markup, Themed("Dark")).Findings);

    [Theory]
    [InlineData("{DynamicResource Card}")]
    [InlineData("{Binding Card}")]
    [InlineData("Card")]
    public void WhatIsNoStaticReference_IsNotInspected(string value) => AssertClean(Run($"<Border Background=\"{value}\" />", Themed("Dark")), inspected: 0);

    [Fact]
    public void AKeyTheScanDoesNotDefine_IsNotInspected() => AssertClean(Run("<Border Background=\"{StaticResource ThemeCard}\" />", Themed("Dark")), inspected: 0);

    [Fact]
    public void AVariantsOwnDictionary_DefinesNoResourceOfItsName() =>
        AssertClean(Run("<Border Background=\"{StaticResource Dark}\" />", Palette("<SolidColorBrush x:Key=\"Dark\" Color=\"Red\" />", ("Dark", Brush))));

    [Fact]
    public void AKeyDefinedOutsideTheVariants_OrForDefaultAlone_IsClean()
    {
        AssertClean(Run("<Border Background=\"{StaticResource Card}\" />", Palette(Brush)));
        AssertClean(Run("<Border Background=\"{StaticResource Card}\" />", Themed("Default")));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AKeyDefinedBothWays_IsNamedOnce(bool flat)
    {
        XamlRuleResult result = Run(
            "<StackPanel Background=\"{StaticResource Card}\">\n<Border Background=\"{StaticResource Card}\" />\n</StackPanel>",
            flat ? Palette(Brush, ("Dark", Brush)) : Themed("Default", "Dark"));

        Assert.Empty(result.Findings);
        XamlSkip skip = Assert.Single(result.Skipped);
        Assert.Equal(("Card", (int?)2), (skip.Subject, skip.Line));
        Assert.Contains("never what is defined for Dark", skip.Reason, StringComparison.Ordinal);
        Assert.Equal(2, result.Inspected);
    }

    private static XamlRuleResult InAWindow(string content, string root = "Window", string palette = "Light Dark") => MarkupFolder.Analyze(
        new ThemedStaticResourceRule(), "<Border />",
        $"<{root} {MarkupFolder.Avalonia}>\n{content}\n</{root}>", Themed(palette.Split(' ')));

    [Theory]
    [InlineData("<StackPanel><Border Background=\"{StaticResource Card}\" /></StackPanel>")]
    [InlineData("<Border><Border.Background><StaticResource ResourceKey=\"Card\" /></Border.Background></Border>")]
    [InlineData("<UserControl><Border Background=\"{StaticResource Card}\" /></UserControl>")]
    public void OnAControlInAWindow_TheKeyIsNamedOnce(string content)
    {
        foreach (string root in (string[])["Window", "local:MainWindow"])
        {
            XamlRuleResult result = InAWindow(content + content, root);

            Assert.Empty(result.Findings);
            XamlSkip skip = Assert.Single(result.Skipped);
            Assert.Equal(("Card", "Other0.axaml", (int?)2), (skip.Subject, skip.RelativePath, skip.Line));
            Assert.Contains("finds the value of the variant the window has as it is made, and keeps it when the theme changes", skip.Reason, StringComparison.Ordinal);
            Assert.Equal(2, result.Inspected);
        }
    }

    [Fact]
    public void OnAControlInAWindow_AKeyDefinedBothWays_IsNotSaidToMissTheVariants() =>
        Assert.Contains("keeps it when the theme changes", Assert.Single(InAWindow("<Border Background=\"{StaticResource Card}\" />", palette: "Default Dark").Skipped).Reason, StringComparison.Ordinal);

    [Theory]
    [InlineData("<Window.Styles><Style Selector=\"Border\"><Setter Property=\"Background\" Value=\"{StaticResource Card}\" /></Style></Window.Styles>")]
    [InlineData("<Window.Resources><StaticResource x:Key=\"Panel\" ResourceKey=\"Card\" /></Window.Resources>")]
    [InlineData("<Border Background=\"{Binding Fill, TargetNullValue={StaticResource Card}}\" />")]
    [InlineData("<Border><Border.Background><SolidColorBrush Color=\"{StaticResource Card}\" /></Border.Background></Border>")]
    [InlineData("<ListBox><ListBox.ItemTemplate><DataTemplate><Border Background=\"{StaticResource Card}\" /></DataTemplate></ListBox.ItemTemplate></ListBox>")]
    [InlineData("<Button><Button.Flyout><Flyout><Border Background=\"{StaticResource Card}\" /></Flyout></Button.Flyout></Button>")]
    public void InAWindow_WhatHasNoVariantOfItsOwn_IsReported(string content) => Assert.Single(InAWindow(content).Findings);

    [Fact]
    public void BelowAScopeThatAsksForAVariant_TheKeyIsNamed()
    {
        const string scope = "<ThemeVariantScope{0}><Border Background=\"{StaticResource Card}\" /></ThemeVariantScope>";

        Assert.Single(Run(scope.Replace("{0}", " RequestedThemeVariant=\"Dark\"", StringComparison.Ordinal), Themed("Dark")).Skipped);
        Assert.Single(Run(scope.Replace("{0}", "", StringComparison.Ordinal), Themed("Dark")).Findings);
    }

    [Fact]
    public void OneInTheDictionaryOfAVariantThatDefinesTheKey_IsClean() =>
        AssertClean(Run("<Border />", Palette("", ("Light", Brush), ("Dark", Brush + "<GeometryDrawing x:Key=\"D\" Brush=\"{StaticResource Card}\" />"))));

    [Theory]
    [InlineData("Dark")]
    [InlineData("{x:Static local:Variants.Night}")]
    public void OneInTheDictionaryOfAVariant_TakesWhatDefaultDefines(string variant) =>
        AssertClean(Run("<Border />", Palette("", ("Default", Brush), ("Light", Brush), (variant, "<GeometryDrawing x:Key=\"D\" Brush=\"{StaticResource Card}\" />"))));

    [Fact]
    public void OneInDefaultsOwnDictionary_TakesWhatDefaultDefines() =>
        AssertClean(Run("<Border />", Palette("", ("Default", Brush + "<GeometryDrawing x:Key=\"D\" Brush=\"{StaticResource Card}\" />"), ("Dark", Brush))));

    [Fact]
    public void ThreeVariants_ReadAsAList() =>
        Assert.Contains("only for Light, Dark and Night,", Assert.Single(Run("<Border Background=\"{StaticResource Card}\" />", Themed("Light", "Dark", "Night")).Findings).Message, StringComparison.Ordinal);

    [Theory]
    [InlineData("Dark", "asks for Dark, whose theme dictionary it is in")]
    [InlineData("Default", "asks for no theme variant here")]
    public void OneInAnotherVariantsDictionary_IsReported(string variant, string asked) =>
        Assert.Contains(
            asked,
            Assert.Single(Run("<Border />", Palette("", ("Light", Brush), (variant, "<GeometryDrawing x:Key=\"D\" Brush=\"{StaticResource Card}\" />"))).Findings).Message,
            StringComparison.Ordinal);

    [Fact]
    public void OneInTheDictionaryOfAVariantOfTheConsumersOwn_IsNamedOnce()
    {
        XamlRuleResult result = Run(
            "<Border />",
            Palette("", ("Dark", Brush), ("{x:Static local:Variants.Night}", "<GeometryDrawing x:Key=\"D\" Brush=\"{StaticResource Card}\" /><GeometryDrawing x:Key=\"E\" Brush=\"{StaticResource Card}\" />")));

        Assert.Empty(result.Findings);
        Assert.Contains("Whether Night inherits from one of those", Assert.Single(result.Skipped).Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void AnAliasOutsideTheVariants_IsToldToMoveIntoThem()
    {
        XamlFinding finding = Assert.Single(Run("<Border />", Palette("<StaticResource x:Key=\"Panel\" ResourceKey=\"Card\" />", ("Light", Brush), ("Dark", Brush))).Findings);

        Assert.EndsWith("Define 'Panel' in each variant's theme dictionary, beside 'Card'.", finding.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AFileAVariantIncludes_IsThatVariants()
    {
        XamlRuleResult result = Run(
            "<UserControl.Resources><ResourceDictionary><ResourceDictionary.ThemeDictionaries><ResourceInclude x:Key=\"Dark\" Source=\"Other0.axaml\" />"
            + "</ResourceDictionary.ThemeDictionaries></ResourceDictionary></UserControl.Resources>\n<Border Background=\"{StaticResource Card}\" />",
            $"<ResourceDictionary {MarkupFolder.Avalonia}>{Brush}<GeometryDrawing x:Key=\"D\" Brush=\"{{StaticResource Card}}\" /></ResourceDictionary>");

        Assert.Equal("View.axaml", Assert.Single(result.Findings).RelativePath);
        Assert.Equal(2, result.Inspected);
    }

    [Fact]
    public void OtherFrameworksMarkup_IsNotInspected() => AssertClean(
        Run("<Border />", $"<UserControl {MarkupFolder.Wpf} Background=\"{{StaticResource Card}}\" />", Themed("Dark")), inspected: 0);

    [Fact]
    public void MarkupWithNoStaticReference_InspectsNothing() => AssertClean(Run("<Border />"), inspected: 0);
}
