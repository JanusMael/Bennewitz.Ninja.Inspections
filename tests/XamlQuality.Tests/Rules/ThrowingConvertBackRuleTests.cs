using Bennewitz.Ninja.XamlQuality;
using Bennewitz.Ninja.XamlQuality.Rules;
using Xunit;

namespace XamlQuality.Tests.Rules;

/// <summary><see cref="ThrowingConvertBackRule"/> against markup written for the test and the converters in <c>CompiledFakes.cs</c>.</summary>
public sealed class ThrowingConvertBackRuleTests
{
    private const string Static = "Converter={x:Static m:OneWayConverter.Instance}";

    private static XamlRuleResult Run(string content, params string[] others) => MarkupFolder.AnalyzeCompiled(new ThrowingConvertBackRule(), content, others);

    private static void AssertSkipped(XamlRuleResult result, string reason)
    {
        Assert.Empty(result.Findings);
        Assert.StartsWith(reason, Assert.Single(result.Skipped).Reason, StringComparison.Ordinal);
        Assert.Equal(0, result.Inspected);
    }

    private static void AssertNothing(XamlRuleResult result)
    {
        Assert.Empty(result.Findings);
        Assert.Empty(result.Skipped);
        Assert.Equal(0, result.Inspected);
    }

    [Fact]
    public void ATargetThatBindsTwoWayUnlessTold_IsReported()
    {
        XamlRuleResult result = Run($"<m:Entry Value=\"{{Binding Sum, {Static}}}\" />");

        XamlFinding finding = Assert.Single(result.Findings);
        Assert.Equal("BNXQ1019", finding.RuleId);
        Assert.Equal(2, finding.Line);
        Assert.StartsWith(
            "Value on this Entry is bound through OneWayConverter, whose ConvertBack only throws, and it binds two-way unless told otherwise, "
            + "so every edit is lost with only a Warning in Avalonia's log. Give", finding.Message, StringComparison.Ordinal);
        Assert.Equal(1, result.Inspected);
        Assert.Empty(result.Skipped);
    }

    [Theory]
    [InlineData("<m:Entry Value=\"{ReflectionBinding Sum, " + Static + "}\" />")]
    [InlineData("<m:Entry x:CompileBindings=\"False\" Value=\"{Binding Sum, " + Static + "}\" />")]
    public void AReflectionBinding_IsSaidToOverwriteTheSource(string content) =>
        Assert.Contains("the source's value is overwritten with its type's default", Assert.Single(Run(content).Findings).Message, StringComparison.Ordinal);

    [Theory]
    [InlineData("<m:Display Value=\"{Binding Sum, Mode=TwoWay, " + Static + "}\" />", "its Mode is TwoWay")]
    [InlineData("<m:Display Value=\"{Binding Sum, Mode=OneWayToSource, " + Static + "}\" />", "its Mode is OneWayToSource")]
    [InlineData("<m:Display Value=\"{Binding Sum, Mode={x:Static BindingMode.TwoWay}, " + Static + "}\" />", "its Mode is {x:Static BindingMode.TwoWay}")]
    [InlineData("<m:Entry Value=\"{Binding Sum, Mode=Default, " + Static + "}\" />", "its Mode is Default")]
    [InlineData("<m:Display><m:Display.Value><Binding Path=\"Sum\" Mode=\"TwoWay\" Converter=\"{x:Static m:OneWayConverter.Instance}\" /></m:Display.Value></m:Display>", "its Mode is TwoWay")]
    [InlineData("<Style Selector=\"m|Display\"><Setter Property=\"Value\" Value=\"{Binding Sum, Mode=TwoWay, " + Static + "}\" /></Style>", "its Mode is TwoWay")]
    public void AModeThatWritesBack_IsReportedHoweverItIsWritten(string content, string said) =>
        Assert.Contains(said, Assert.Single(Run(content).Findings).Message, StringComparison.Ordinal);

    [Theory]
    [InlineData("<m:Entry><m:Entry.Value><Binding Path=\"Sum\"><Binding.Converter><m:OneWayConverter /></Binding.Converter></Binding></m:Entry.Value></m:Entry>")]
    [InlineData("<m:Entry><m:Entry.Value><Binding Path=\"Sum\"><Binding.Converter><StaticResource ResourceKey=\"Way\" /></Binding.Converter></Binding></m:Entry.Value></m:Entry>")]
    [InlineData("<m:Entry Value=\"{Binding Sum, Converter={StaticResource Way}}\" />")]
    [InlineData("<m:Entry Value=\"{Binding Sum, Converter={m:OneWay}}\" />")]
    [InlineData("<m:Entry m:Display.Value=\"{Binding Sum, Converter={StaticResource Way}}\" />")]
    public void AConverter_IsReadHoweverItIsNamed(string content) =>
        Assert.Single(Run($"<UserControl.Resources><m:OneWayConverter x:Key=\"Way\" /></UserControl.Resources>{content}").Findings);

    [Theory]
    [InlineData("StillOneWayConverter")]
    [InlineData("ExplicitOneWayConverter")]
    public void AConvertBackThatThrowsByInheritanceOrThroughTheInterface_IsReported(string converter) =>
        Assert.Contains(
            converter,
            Assert.Single(Run($"<UserControl.Resources><m:{converter} x:Key=\"Way\" /></UserControl.Resources><m:Entry Value=\"{{Binding Sum, Converter={{StaticResource Way}}}}\" />").Findings).Message,
            StringComparison.Ordinal);

    [Fact]
    public void AConvertBackThatReturnsForSomeValues_IsInspectedAndClean()
    {
        XamlRuleResult result = Run("<UserControl.Resources><m:SometimesConverter x:Key=\"Way\" /></UserControl.Resources><m:Entry Value=\"{Binding Sum, Converter={StaticResource Way}}\" />");

        Assert.Empty(result.Findings);
        Assert.Empty(result.Skipped);
        Assert.Equal(1, result.Inspected);
    }

    [Theory]
    [InlineData("<m:Display Value=\"{Binding Sum, " + Static + "}\" />")]
    [InlineData("<m:Entry Value=\"{Binding Sum, Mode=OneWay, " + Static + "}\" />")]
    [InlineData("<m:Entry Value=\"{Binding Sum, Mode=OneTime, " + Static + "}\" />")]
    [InlineData("<m:Entry Value=\"{Binding Sum, Mode=TwoWay}\" />")]
    [InlineData("<m:Entry><m:Entry.Value><MultiBinding><Binding Path=\"Sum\" Converter=\"{x:Static m:OneWayConverter.Instance}\" /></MultiBinding></m:Entry.Value></m:Entry>")]
    [InlineData("<Style Selector=\"m|Entry\"><Setter Property=\"Value\" Value=\"{Binding Sum, Converter={x:Static m:OneWayConverter.Hidden}}\" /></Style>")]
    public void ABindingThatWritesNothingBackThroughAConverter_IsNotInspected(string content) => AssertNothing(Run(content));

    [Theory]
    [InlineData("{x:Static m:OneWayConverter.Hidden}", "Its converter, m:OneWayConverter.Hidden, is declared as IValueConverter")]
    [InlineData("{x:Static m:OneWayConverter.Text}", "Its converter, m:OneWayConverter.Text, is declared as String")]
    [InlineData("{x:Static m:Nowhere.Instance}", "Its converter is m:Nowhere.Instance, whose type")]
    [InlineData("{StaticResource Missing}", "Its converter is the resource Missing")]
    [InlineData("{m:Nothing}", "Its converter, m:Nothing, is of a type this rule does not read")]
    [InlineData("Words", "Its converter is Words, which is not read")]
    public void AConverterWhoseTypeIsNotRead_IsNamedInSkipped(string converter, string reason) =>
        AssertSkipped(Run($"<m:Entry Value=\"{{Binding Sum, Converter={converter}}}\" />"), reason);

    [Fact]
    public void AFuncValueConverter_WhoseTypeDoesNotSayWhetherItConvertsBack_IsNamedInSkipped() =>
        AssertSkipped(
            Run("<m:Entry xmlns:c=\"using:Avalonia.Data.Converters\"><m:Entry.Value><Binding Path=\"Sum\" Converter=\"{x:Static m:Converters.Doubled}\" /></m:Entry.Value></m:Entry>"),
            "Its converter is a FuncValueConverter");

    [Fact]
    public void AStylesBindingWhoseModeIsThePropertysOwn_IsNamedInSkipped() =>
        AssertSkipped(
            Run($"<Style Selector=\"m|Entry\"><Setter Property=\"Value\" Value=\"{{Binding Sum, {Static}}}\" /></Style>"),
            "The ConvertBack of OneWayConverter only throws, and whether what this setter styles binds two-way is not read");

    [Fact]
    public void ATargetTheScanDoesNotResolve_IsNamedInSkipped() =>
        AssertSkipped(Run($"<m:Unheard Value=\"{{Binding Sum, {Static}}}\" />"), "The ConvertBack of OneWayConverter only throws, and how Value binds here is not read");

    [Fact]
    public void MarkupWithNoConverter_InspectsNothing() => AssertNothing(Run("<m:Entry Value=\"{Binding Sum}\" />"));

    [Fact]
    public void WpfMarkup_IsLeftOut() =>
        AssertNothing(Run("<StackPanel />", $"<TextBox {MarkupFolder.Wpf} xmlns:m=\"clr-namespace:XamlQuality.Tests.Rules.CompiledFakes\" Text=\"{{Binding Sum, Mode=TwoWay, {Static}}}\" />"));

    [Fact]
    public void ATemplateBindingThatSaysTwoWay_IsReported() =>
        Assert.Contains(
            "its Mode is TwoWay, so the control's own value is lost as soon as its template is shown. Give",
            Assert.Single(Run($"<m:Display Value=\"{{TemplateBinding Tag, Mode=TwoWay, {Static}}}\" />").Findings).Message,
            StringComparison.Ordinal);

    [Theory]
    [InlineData("<m:Entry Value=\"{TemplateBinding Tag, " + Static + "}\" />")]
    [InlineData("<m:Entry Value=\"{TemplateBinding Tag, Mode=OneWay, " + Static + "}\" />")]
    public void ATemplateBindingThatDoesNot_WritesNothingBack_WhateverTheTargetDoes(string content) => AssertNothing(Run(content));
}
