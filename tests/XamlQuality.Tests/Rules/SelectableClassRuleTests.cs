using Bennewitz.Ninja.XamlQuality;
using Bennewitz.Ninja.XamlQuality.Rules;
using Xunit;

namespace XamlQuality.Tests.Rules;

/// <summary><see cref="SelectableClassRule"/> against markup written for the test.</summary>
public sealed class SelectableClassRuleTests
{
    private static XamlRuleResult Run(string content) => MarkupFolder.Analyze(new SelectableClassRule(), content);

    [Fact]
    public void AClassNoSelectorCanName_IsReported()
    {
        XamlRuleResult result = Run("<Border Classes=\"wide scope/a\" />");

        XamlFinding finding = Assert.Single(result.Findings);
        Assert.Equal("BNXQ1014", finding.RuleId);
        Assert.Equal(2, finding.Line);
        Assert.Contains("the class 'scope/a' on this Border", finding.Message, StringComparison.Ordinal);
        Assert.Equal(2, result.Inspected);
    }

    /// <summary>The same names, and the same answers, as <c>MarkupRuleFactsTests</c> measures of Avalonia.</summary>
    [Theory]
    [InlineData("primary", true)]
    [InlineData("_a-b_1", true)]
    [InlineData("größe", true)]
    [InlineData("scope/a", false)]
    [InlineData("a.b", false)]
    [InlineData("a:b", false)]
    [InlineData("2col", false)]
    [InlineData("-wide", false)]
    [InlineData("a#b", false)]
    [InlineData("a+b", false)]
    public void AName_IsReadAsASelectorReadsIt(string name, bool nameable) =>
        Assert.Equal(nameable, Run($"<Border Classes=\"{name}\" />").Findings.Count == 0);

    [Theory]
    [InlineData("<Border Classes.2col=\"True\" />")]
    [InlineData("<Border Classes.2col=\"{Binding Narrow}\" />")]
    [InlineData("<Border><Border.Classes><x:String>scope/a</x:String></Border.Classes></Border>")]
    [InlineData("<Border StyledElement.Classes=\"scope/a\" />")]
    [InlineData("<Flyout FlyoutPresenterClasses=\"scope/a\" />")]
    public void EverySpellingThatSetsAClass_IsRead(string content)
    {
        XamlRuleResult result = Run(content);

        Assert.Single(result.Findings);
        Assert.Equal(1, result.Inspected);
    }

    [Theory]
    [InlineData("<Border Classes=\"wide  narrow\" />", 2)]
    [InlineData("<Border Classes.wide=\"True\" />", 1)]
    [InlineData("<Border Classes=\"\" />", 0)]
    [InlineData("<Border Tag=\"scope/a\" />", 0)]
    public void NamesASelectorCanName_AreClean(string content, int inspected)
    {
        XamlRuleResult result = Run(content);

        Assert.Empty(result.Findings);
        Assert.Equal(inspected, result.Inspected);
        Assert.Empty(result.Skipped);
    }

    [Fact]
    public void AMarkupExtension_IsNamedInSkipped()
    {
        XamlRuleResult result = Run("<Border Classes=\"{local:Names}\" />");

        Assert.Equal("Border Classes", Assert.Single(result.Skipped).Subject);
        Assert.Equal(0, result.Inspected);
    }

    [Fact]
    public void WpfsMarkup_IsLeftOut()
    {
        using MarkupFolder folder = new();
        folder.Write("View.xaml", $"<StackPanel {MarkupFolder.Wpf}><Timetable Classes=\"9-10\" /></StackPanel>");

        Assert.Equal(0, folder.Run(new SelectableClassRule()).Inspected);
    }
}
