using Bennewitz.Ninja.XamlQuality;
using Bennewitz.Ninja.XamlQuality.Rules;
using Xunit;

namespace XamlQuality.Tests.Rules;

/// <summary><see cref="VariantlessLookupRule"/> against markup written for the test and the lookups in <c>CompiledFakes.cs</c>.</summary>
public sealed class VariantlessLookupRuleTests
{
    private static string Brush(string key) => $"<SolidColorBrush x:Key=\"{key}\" Color=\"Red\" />";

    private static string Dictionary(string variant, string held) => $"<ResourceDictionary x:Key=\"{variant}\">{held}</ResourceDictionary>";

    /// <summary>A view whose resources hold <paramref name="flat"/>, and one theme dictionary for each of <paramref name="variants"/> that holds the key.</summary>
    private static string View(string key, string flat, params string[] variants) =>
        $"<UserControl.Resources><ResourceDictionary>{flat}<ResourceDictionary.ThemeDictionaries>\n"
        + string.Concat(variants.Select(variant => Dictionary(variant, Brush(key)) + "\n"))
        + "</ResourceDictionary.ThemeDictionaries></ResourceDictionary></UserControl.Resources>";

    private static XamlRuleResult Run(string content, params string[] others) => MarkupFolder.AnalyzeCompiled(new VariantlessLookupRule(), content, others);

    private static void AssertClean(XamlRuleResult result, int inspected = 1)
    {
        Assert.Empty(result.Findings);
        Assert.Empty(result.Skipped);
        Assert.Equal(inspected, result.Inspected);
    }

    [Fact]
    public void AKeyOnlyTheVariantsDefine_IsReportedWhereItIsDefined()
    {
        XamlRuleResult result = Run(View("Found", "", "Light", "Dark"));

        XamlFinding finding = Assert.Single(result.Findings);
        Assert.Equal("BNXQ1021", finding.RuleId);
        Assert.Equal(3, finding.Line);
        Assert.StartsWith(
            "Lookups.Find looks Found up with FindResource and no theme variant, and markup defines it only for Light and Dark, so the lookup finds none of those",
            finding.Message, StringComparison.Ordinal);
        Assert.Equal(1, result.Inspected);
        Assert.Empty(result.Skipped);
    }

    [Theory]
    [InlineData("Tried", "Lookups.Try looks Tried up with TryFindResource")]
    [InlineData("GivenNull", "Lookups.PassNull looks GivenNull up with TryGetResource")]
    [InlineData("NullFirst", "Lookups.PassNullFirst looks NullFirst up with FindResource")]
    [InlineData("InConstructor", "Lookups looks InConstructor up with FindResource")]
    [InlineData("InLambda", "Lookups.Later looks InLambda up with FindResource")]
    [InlineData("InIterator", "Lookups.Each looks InIterator up with FindResource")]
    public void EveryLookupThatPassesNoVariant_IsReported_ByTheMethodTheSourceWrote(string key, string said) =>
        Assert.StartsWith(said, Assert.Single(Run(View(key, "", "Dark")).Findings).Message, StringComparison.Ordinal);

    [Theory]
    [InlineData("Varied")]
    [InlineData("Guarded")]
    [InlineData("GuardedFirst")]
    [InlineData("Cleared")]
    [InlineData("Either")]
    [InlineData("EitherFirst")]
    [InlineData("OrNull")]
    public void ALookupThatPassesTheVariant_IsClean_WhateverNullIsNearIt(string key) => AssertClean(Run(View(key, "", "Light", "Dark")));

    [Theory]
    [InlineData("")]
    [InlineData("Default")]
    public void AKeyDefinedForNoVariant_IsClean(string variant) =>
        AssertClean(Run(variant.Length == 0 ? View("Found", Brush("Found")) : View("Found", "", variant)));

    [Theory]
    [InlineData(true, "Dark")]
    [InlineData(false, "Default", "Dark")]
    public void AKeyDefinedBothWays_IsNamedInSkipped(bool flat, params string[] variants)
    {
        XamlRuleResult result = Run(View("Found", flat ? Brush("Found") : "", variants));

        Assert.Empty(result.Findings);
        Assert.Contains("never what a variant defines", Assert.Single(result.Skipped).Reason, StringComparison.Ordinal);
        Assert.Equal(1, result.Inspected);
    }

    [Theory]
    [InlineData("Computed")]
    [InlineData("OwnLookup")]
    [InlineData("InADictionary")]
    [InlineData("AfterAReturn")]
    [InlineData("NobodyLooksItUp")]
    public void AKeyNoLiteralLookupNames_IsNotInspected(string key) => AssertClean(Run(View(key, "", "Dark")), inspected: 0);

    [Fact]
    public void AVariantNamedByAMember_IsThatVariants() =>
        Assert.Contains("only for Dark", Assert.Single(Run(View("Found", "", "{x:Static ThemeVariant.Dark}")).Findings).Message, StringComparison.Ordinal);

    [Theory]
    [InlineData("<ResourceInclude x:Key=\"Dark\" Source=\"Other0.axaml\" />")]
    [InlineData("<ResourceDictionary x:Key=\"Dark\"><ResourceDictionary.MergedDictionaries><MergeResourceInclude Source=\"Other0.axaml\" /></ResourceDictionary.MergedDictionaries></ResourceDictionary>")]
    [InlineData("<local:DarkColors x:Key=\"Dark\" />")]
    public void AFileAThemeDictionaryHolds_IsThatVariants(string held)
    {
        XamlRuleResult result = Run(
            $"<UserControl.Resources><ResourceDictionary><ResourceDictionary.ThemeDictionaries>{held}</ResourceDictionary.ThemeDictionaries></ResourceDictionary></UserControl.Resources>",
            $"<ResourceDictionary {MarkupFolder.Avalonia} x:Class=\"App.DarkColors\">{Brush("Found")}</ResourceDictionary>");

        XamlFinding finding = Assert.Single(result.Findings);
        Assert.Equal("Other0.axaml", finding.RelativePath);
        Assert.Contains("only for Dark", finding.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AFileAlsoMergedOutsideAnyVariant_IsFoundThere()
    {
        XamlRuleResult result = Run(
            "<UserControl.Resources><ResourceDictionary><ResourceDictionary.MergedDictionaries><ResourceInclude Source=\"Other0.axaml\" /></ResourceDictionary.MergedDictionaries>"
            + "<ResourceDictionary.ThemeDictionaries><ResourceInclude x:Key=\"Dark\" Source=\"Other0.axaml\" /></ResourceDictionary.ThemeDictionaries></ResourceDictionary></UserControl.Resources>",
            $"<ResourceDictionary {MarkupFolder.Avalonia}>{Brush("Found")}</ResourceDictionary>");

        Assert.Empty(result.Findings);
        Assert.Single(result.Skipped);
    }

    [Fact]
    public void FilesThatIncludeEachOther_EndTheWalk() =>
        Assert.Empty(Run(
            "<StackPanel />",
            $"<ResourceDictionary {MarkupFolder.Avalonia}><ResourceDictionary.MergedDictionaries><ResourceInclude Source=\"Other1.axaml\" /></ResourceDictionary.MergedDictionaries>{Brush("Found")}</ResourceDictionary>",
            $"<ResourceDictionary {MarkupFolder.Avalonia}><ResourceDictionary.MergedDictionaries><ResourceInclude Source=\"Other0.axaml\" /></ResourceDictionary.MergedDictionaries></ResourceDictionary>").Findings);

    [Fact]
    public void WithoutAssemblies_NothingIsInspected() =>
        AssertClean(MarkupFolder.Analyze(new VariantlessLookupRule(), View("Found", "", "Dark")), inspected: 0);
}
