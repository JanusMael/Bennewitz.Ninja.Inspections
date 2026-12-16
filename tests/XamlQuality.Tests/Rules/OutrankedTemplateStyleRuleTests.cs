using Bennewitz.Ninja.XamlQuality;
using Bennewitz.Ninja.XamlQuality.Rules;
using Xunit;

namespace XamlQuality.Tests.Rules;

/// <summary><see cref="OutrankedTemplateStyleRule"/> against markup written for the test and the controls in <c>FocusFakes.cs</c>.</summary>
public sealed class OutrankedTemplateStyleRuleTests
{
    private const string Given = "Background=\"{TemplateBinding Background}\"";
    private const string Setter = "<Setter Property=\"Background\" Value=\"Red\" />";

    private static string Theme(string part, string nested = "", string key = "{x:Type Button}", string more = "") =>
        $"<ControlTheme x:Key=\"{key}\" TargetType=\"Button\" {more}><Setter Property=\"Template\"><ControlTemplate><Panel>{part}</Panel></ControlTemplate></Setter>{nested}</ControlTheme>";

    private static string Style(string selector, string setter = Setter) => $"<Style Selector=\"{selector}\">{setter}</Style>";

    /// <summary>A view whose resources hold <paramref name="themes"/> and whose styles hold <paramref name="styles"/>, the latter on line 3.</summary>
    private static XamlRuleResult Run(string themes, string styles, string content = "") => MarkupFolder.AnalyzeCompiled(
        new OutrankedTemplateStyleRule(),
        $"<UserControl.Resources>{themes}</UserControl.Resources>\n<UserControl.Styles>{styles}</UserControl.Styles>\n{content}");

    private static void AssertSkipped(XamlRuleResult result, string reason)
    {
        Assert.Empty(result.Findings);
        Assert.Contains(reason, Assert.Single(result.Skipped).Reason, StringComparison.Ordinal);
        Assert.Equal(0, result.Inspected);
    }

    /// <summary>A style that is asked is reported, and one with a condition is neither reported, inspected nor named in <c>Skipped</c>.</summary>
    private static void AssertAsked(int findings, XamlRuleResult result)
    {
        Assert.Equal(findings, result.Findings.Count);
        Assert.Equal(findings, result.Inspected);
        Assert.Empty(result.Skipped);
    }

    [Theory]
    [InlineData(Given)]
    [InlineData("Background=\"Blue\"")]
    [InlineData("Background=\"{DynamicResource Own}\"")]
    [InlineData("Background=\"{Binding Own}\"")]
    [InlineData("Border.Background=\"Blue\"")]
    public void APropertyTheTemplateGives_IsReportedHoweverItIsGiven(string given)
    {
        XamlRuleResult result = Run(Theme($"<Border Name=\"Part\" {given} />"), Style("Button /template/ Border#Part"));

        XamlFinding finding = Assert.Single(result.Findings);
        Assert.Equal("BNXQ1018", finding.RuleId);
        Assert.Equal(3, finding.Line);
        Assert.StartsWith("This style sets Background on Border#Part in the template of Button with no condition, and the template at View.axaml:2", finding.Message, StringComparison.Ordinal);
        Assert.Equal(1, result.Inspected);
        Assert.Empty(result.Skipped);
    }

    [Fact]
    public void APropertyTheTemplateGivesAsAnElement_IsReported() =>
        Assert.Single(Run(Theme("<Border Name=\"Part\"><Border.Background>Blue</Border.Background></Border>"), Style("Button /template/ Border#Part")).Findings);

    [Theory]
    [InlineData("Button /template/ Border")]
    [InlineData("Button /template/ #Part")]
    [InlineData("Button /template/ :is(Control)#Part")]
    [InlineData("Button#Named /template/ Border#Part")]
    [InlineData("StackPanel Button /template/ Border#Part")]
    [InlineData("Button:pointerover /template/ Border#Part, Button /template/ Border#Part")]
    public void ASelectorWithNoCondition_IsReportedHoweverItAims(string selector) =>
        Assert.Single(Run(Theme($"<Border Name=\"Part\" {Given} />"), Style(selector)).Findings);

    [Theory]
    [InlineData("Button:pointerover /template/ Border#Part")]
    [InlineData("Button.wide /template/ Border#Part")]
    [InlineData("Button:not(.never) /template/ Border#Part")]
    [InlineData("Button /template/ Border#Part.wide")]
    [InlineData("StackPanel.wide Button /template/ Border#Part")]
    [InlineData("Button")]
    [InlineData("Border#Part")]
    public void AConditionOutranksTheTemplate_AndAStyleThatReachesNoTemplateIsNotAsked(string selector)
    {
        XamlRuleResult result = Run(Theme($"<Border Name=\"Part\" {Given} />"), Style(selector));

        Assert.Empty(result.Findings);
        Assert.Empty(result.Skipped);
        Assert.Equal(0, result.Inspected);
    }

    [Theory]
    [InlineData("<Border Name=\"Part\" />")]
    [InlineData("<Border Name=\"Part\" BorderBrush=\"Blue\" />")]
    [InlineData("<Border Name=\"Part\"><TextBlock Background=\"Blue\" /></Border>")]
    [InlineData("<Border /><Border Background=\"Blue\" />", "Border")]
    public void APropertyTheTemplateLeavesUnsetOnAPartItPicks_IsClean(string part, string aimed = "Border#Part")
    {
        XamlRuleResult result = Run(Theme(part), Style("Button /template/ " + aimed));

        Assert.Empty(result.Findings);
        Assert.Empty(result.Skipped);
        Assert.Equal(1, result.Inspected);
    }

    [Fact]
    public void EachSetter_IsJudgedAlone()
    {
        XamlRuleResult result = Run(
            Theme($"<Border Name=\"Part\" {Given} />"),
            Style("Button /template/ Border#Part", Setter + "<Setter Property=\"CornerRadius\" Value=\"4\" />"));

        Assert.Contains("sets Background", Assert.Single(result.Findings).Message, StringComparison.Ordinal);
        Assert.Equal(2, result.Inspected);
    }

    [Fact]
    public void AnotherThemeForTheControlThatLeavesItUnset_MakesTheStyleUseful()
    {
        XamlRuleResult result = Run(
            Theme($"<Border Name=\"Part\" {Given} />") + Theme("<Border Name=\"Part\" />", key: "Bare"),
            Style("Button /template/ Border#Part"));

        Assert.Empty(result.Findings);
        Assert.Equal(1, result.Inspected);
    }

    [Theory]
    [InlineData("^ /template/ Border#Part", 1)]
    [InlineData("^:pressed /template/ Border#Part", 0)]
    public void AStyleNestedInTheTheme_RanksNoHigher(string selector, int findings) =>
        AssertAsked(findings, Run(Theme($"<Border Name=\"Part\" {Given} />", Style(selector)), ""));

    [Theory]
    [InlineData("^", 1)]
    [InlineData("^:pressed", 0)]
    public void AStyleNestedInAnother_TakesItsConditions(string outer, int findings) =>
        AssertAsked(
            findings,
            Run(Theme($"<Border Name=\"Part\" {Given} />", $"<Style Selector=\"{outer}\">{Style("^ /template/ Border#Part")}</Style>"), ""));

    [Theory]
    [InlineData("<Border Name=\"Part\" />", 0)]
    [InlineData("<Border Name=\"Part\" Background=\"Blue\" />", 1)]
    public void AThemeBasedOnOneThatHoldsTheStyle_IsAskedToo(string derived, int findings) =>
        Assert.Equal(
            findings,
            Run(
                Theme($"<Border Name=\"Part\" {Given} />", Style("^ /template/ Border#Part"))
                + Theme(derived, key: "Other", more: "BasedOn=\"{StaticResource {x:Type Button}}\""), "").Findings.Count);

    [Fact]
    public void ANestedStyleInAStyleOutsideATheme_AimsAtWhatThatPicks() =>
        Assert.Single(Run(Theme($"<Border Name=\"Part\" {Given} />"), $"<Style Selector=\"Button\">{Style("^ /template/ Border#Part")}</Style>").Findings);

    [Fact]
    public void AControlWhoseThemeTheScanDoesNotHold_IsNamedInSkipped() =>
        AssertSkipped(Run("", Style("Button /template/ Border#Part")), "The scanned markup holds no theme Button has by default");

    [Fact]
    public void AThemeUnderAKeyOfItsOwn_IsNotTheDefault() =>
        AssertSkipped(Run(Theme($"<Border Name=\"Part\" {Given} />", key: "Bare"), Style("Button /template/ Border#Part")), "holds no theme Button has by default");

    [Fact]
    public void AControlPickedByABase_IsNamedInSkipped() =>
        AssertSkipped(Run(Theme($"<Border Name=\"Part\" {Given} />"), Style(":is(Button) /template/ Border#Part")), "Its selector picks every control that derives from Button");

    [Theory]
    [InlineData("<Button><Button.Template><ControlTemplate /></Button.Template></Button>", "")]
    [InlineData("", "<Style Selector=\"Button.bare\"><Setter Property=\"Template\" Value=\"{StaticResource Bare}\" /></Style>")]
    public void AControlGivenATemplateOfItsOwn_IsNamedInSkipped(string content, string style) =>
        AssertSkipped(Run(Theme($"<Border Name=\"Part\" {Given} />"), style + Style("Button /template/ Border#Part"), content), "gives a Button a template of its own");

    [Fact]
    public void AThemeWhoseStyleGivesAnotherTemplate_IsNamedInSkipped() =>
        AssertSkipped(
            Run(
                Theme($"<Border Name=\"Part\" {Given} />", "<Style Selector=\"^:pressed\"><Setter Property=\"Template\" Value=\"{StaticResource Bare}\" /></Style>"),
                Style("Button /template/ Border#Part")),
            "gives Button another template");

    [Theory]
    [InlineData("<TextBlock Name=\"Part\" />")]
    [InlineData("<Border />")]
    [InlineData("<ListBox><ListBox.ItemTemplate><DataTemplate><Border Name=\"Part\" Background=\"Blue\" /></DataTemplate></ListBox.ItemTemplate></ListBox>")]
    [InlineData("<Panel><Panel.Resources><Border x:Key=\"A\" Name=\"Part\" Background=\"Blue\" /></Panel.Resources></Panel>")]
    public void APartNowhereInTheTemplateItself_IsNamedInSkipped(string part) =>
        AssertSkipped(Run(Theme(part), Style("Button /template/ Border#Part")), "Border#Part is nowhere in the template of Button itself");

    [Theory]
    [InlineData("<Border Name=\"Part\" local:Paint.Background=\"Blue\" />", Setter)]
    [InlineData("<Border Name=\"Part\" Background=\"Blue\" />", "<Setter Property=\"(local|Paint.Background)\" Value=\"Red\" />")]
    public void APropertyOfThatNameAfterAnotherOwner_IsNamedInSkipped(string part, string setter) =>
        AssertSkipped(Run(Theme(part), Style("Button /template/ Border#Part", setter)), "gives the part a property of that name after another owner");

    [Fact]
    public void AnAttachedPropertyGivenAfterTheSameOwner_IsReported() =>
        Assert.Single(Run(
            Theme("<Border Name=\"Part\" AutomationProperties.Name=\"Shut\" />"),
            Style("Button /template/ Border#Part", "<Setter Property=\"AutomationProperties.Name\" Value=\"Close\" />")).Findings);

    [Fact]
    public void ADirectProperty_WhichHoldsWhateverIsSetLast_IsNamedInSkipped() =>
        AssertSkipped(
            Run(Theme("<m:Gauge Name=\"Part\" Amount=\"1\" />"), Style("Button /template/ m|Gauge#Part", "<Setter Property=\"Amount\" Value=\"2\" />")),
            "or one not known to be a styled property");

    [Fact]
    public void ASelectorThatEndsAtTheTemplate_IsNamedInSkipped() =>
        AssertSkipped(Run(Theme("<Border />"), Style("Button /template/ Expander /template/ Border")), "Its selector is written in a way this rule does not read");

    [Theory]
    [InlineData("Button /template/ Panel > Border#Part")]
    [InlineData("Button /template/ ContentPresenter TextBlock")]
    public void ASelectorThatNamesAnythingBeforeThePart_IsNamedInSkipped_SinceAPresenterMayMakeThePart(string selector) =>
        AssertSkipped(Run(Theme($"<Border Name=\"Part\" {Given} /><TextBlock Background=\"Blue\" />"), Style(selector)), "Its selector is written in a way this rule does not read");

    [Theory]
    [InlineData("", "Button /template/ Border#Part")]
    [InlineData("^ /template/ Border#Part", "")]
    public void AStyleInAContainerQuery_HasACondition(string nested, string outer) =>
        AssertAsked(0, Run(Theme($"<Border Name=\"Part\" {Given} />", Queried(nested)), Queried(outer)));

    private static string Queried(string selector) =>
        selector.Length == 0 ? "" : $"<ContainerQuery Name=\"c\" Query=\"min-width:10\">{Style(selector)}</ContainerQuery>";

    [Fact]
    public void APartWhoseTypeTheScanDoesNotResolve_IsNamedInSkipped() =>
        AssertSkipped(Run(Theme("<m:Unheard Name=\"Part\" Amount=\"1\" />"), Style("Button /template/ m|Unheard#Part", "<Setter Property=\"Amount\" Value=\"2\" />")),
            "or one not known to be a styled property");

    [Theory]
    [InlineData("<Button Theme=\"{DynamicResource FromALibrary}\" />", "")]
    [InlineData("<Button><Button.Theme><StaticResource ResourceKey=\"FromALibrary\" /></Button.Theme></Button>", "")]
    [InlineData("", "<Style Selector=\"Button.other\"><Setter Property=\"Theme\" Value=\"{StaticResource FromALibrary}\" /></Style>")]
    public void AControlGivenAThemeTheScanDoesNotHold_IsNamedInSkipped(string content, string style) =>
        AssertSkipped(Run(Theme($"<Border Name=\"Part\" {Given} />"), style + Style("Button /template/ Border#Part"), content), "gives a Button a theme the scan does not hold");

    [Theory]
    [InlineData("<Button Theme=\"{StaticResource Bare}\" />")]
    [InlineData("<Button Theme=\"{x:Null}\" />")]
    [InlineData("<Border Theme=\"{DynamicResource FromALibrary}\" />")]
    public void AThemeTheScanHolds_OrAnotherControlsTheme_LeavesTheStyleAsked(string content) =>
        Assert.Single(Run(Theme($"<Border Name=\"Part\" {Given} />") + Theme($"<Border Name=\"Part\" {Given} />", key: "Bare"), Style("Button /template/ Border#Part"), content).Findings);
}
