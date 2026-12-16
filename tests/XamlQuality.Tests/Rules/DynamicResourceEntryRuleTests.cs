using Bennewitz.Ninja.XamlQuality;
using Bennewitz.Ninja.XamlQuality.Rules;
using Xunit;

namespace XamlQuality.Tests.Rules;

/// <summary>
/// <see cref="DynamicResourceEntryRule"/> against markup written for the test. <c>DrawnColourTests</c>, in the runtime
/// check's test project, measures both ways of taking such an entry.
/// </summary>
public sealed class DynamicResourceEntryRuleTests
{
    private static XamlRuleResult Run(string entries) =>
        MarkupFolder.Analyze(new DynamicResourceEntryRule(), "<Border><Border.Resources>" + entries + "</Border.Resources></Border>");

    [Fact]
    public void ADynamicResourceEntry_IsReported()
    {
        XamlRuleResult result = Run("<DynamicResource x:Key=\"B\" ResourceKey=\"T\" />");

        XamlFinding finding = Assert.Single(result.Findings);
        Assert.Equal("BNXQ1022", finding.RuleId);
        Assert.Equal(2, finding.Line);
        Assert.Contains("The entry 'B' is the DynamicResource itself", finding.Message, StringComparison.Ordinal);
        Assert.Contains("gets 'T' from it", finding.Message, StringComparison.Ordinal);
        Assert.Equal(1, result.Inspected);
        Assert.Empty(result.Skipped);
    }

    [Theory]
    [InlineData("<DynamicResourceExtension x:Key=\"B\" ResourceKey=\"T\" />")]
    [InlineData("<DynamicResource x:Key=\"B\"><DynamicResource.ResourceKey>T</DynamicResource.ResourceKey></DynamicResource>")]
    [InlineData("<ResourceDictionary><ResourceDictionary.ThemeDictionaries><ResourceDictionary x:Key=\"Dark\"><DynamicResource x:Key=\"B\" ResourceKey=\"T\" /></ResourceDictionary></ResourceDictionary.ThemeDictionaries></ResourceDictionary>")]
    public void EverySpellingOfTheEntry_IsReported(string entries) => Assert.Single(Run(entries).Findings);

    [Theory]
    [InlineData("<StaticResource x:Key=\"B\" ResourceKey=\"T\" />", 1)]
    [InlineData("<SolidColorBrush x:Key=\"B\" Color=\"{DynamicResource T}\" />", 0)]
    [InlineData("<SolidColorBrush x:Key=\"B\"><SolidColorBrush.Color><DynamicResource ResourceKey=\"T\" /></SolidColorBrush.Color></SolidColorBrush>", 0)]
    [InlineData("", 0)]
    public void WhatADynamicResourceCanTake_IsClean(string entries, int inspected)
    {
        XamlRuleResult result = Run(entries);

        Assert.Empty(result.Findings);
        Assert.Equal(inspected, result.Inspected);
    }

    [Fact]
    public void WpfsMarkup_IsLeftOut()
    {
        using MarkupFolder folder = new();
        folder.Write("View.xaml", $"<ResourceDictionary {MarkupFolder.Wpf}><DynamicResource x:Key=\"B\" ResourceKey=\"T\" /></ResourceDictionary>");

        Assert.Equal(0, folder.Run(new DynamicResourceEntryRule()).Inspected);
    }
}
