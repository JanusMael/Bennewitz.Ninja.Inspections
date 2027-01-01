using Bennewitz.Ninja.XamlQuality;
using Bennewitz.Ninja.XamlQuality.Rules;
using Xunit;

namespace XamlQuality.Tests.Rules;

/// <summary><see cref="GradientOriginRule"/> against markup written for the test.</summary>
public sealed class GradientOriginRuleTests
{
    private static XamlRuleResult Run(string content) => MarkupFolder.Analyze(new GradientOriginRule(), content);

    private static XamlRuleResult Linear(string attributes, string held = "") =>
        Run($"<Border><Border.Background><LinearGradientBrush {attributes}>{held}<GradientStop Color=\"Red\" Offset=\"0\" /></LinearGradientBrush></Border.Background></Border>");

    private static void AssertClean(XamlRuleResult result, int inspected)
    {
        Assert.Empty(result.Findings);
        Assert.Empty(result.Skipped);
        Assert.Equal(inspected, result.Inspected);
    }

    [Fact]
    public void PointsInPixelsAndATransform_WithNoOrigin_IsReported()
    {
        XamlRuleResult result = Linear("StartPoint=\"0,0\" EndPoint=\"200,0\" Transform=\"scale(0.5)\"");

        XamlFinding finding = Assert.Single(result.Findings);
        Assert.Equal("BNXQ1026", finding.RuleId);
        Assert.Equal(2, finding.Line);
        Assert.StartsWith("This LinearGradientBrush has its points in pixels and a Transform, and sets no TransformOrigin", finding.Message, StringComparison.Ordinal);
        Assert.EndsWith("set TransformOrigin=\"0,0\".", finding.Message, StringComparison.Ordinal);
        Assert.Equal(1, result.Inspected);
        Assert.Empty(result.Skipped);
    }

    [Theory]
    [InlineData("<LinearGradientBrush EndPoint=\"10 20\" Transform=\"rotate(45)\" />")]
    [InlineData("<LinearGradientBrush StartPoint=\"5,0\" Transform=\"rotate(45)\" />")]
    [InlineData("<RadialGradientBrush Center=\"10,20\" Transform=\"rotate(45)\" />")]
    [InlineData("<RadialGradientBrush GradientOrigin=\"10,20\" Transform=\"rotate(45)\" />")]
    [InlineData("<ConicGradientBrush Center=\"10,20\" Transform=\"rotate(45)\" />")]
    [InlineData("<RadialGradientBrush Center=\"0,0\" GradientOrigin=\"0,0\" RadiusX=\"1\" RadiusY=\"1\" Transform=\"matrix(50,0,0,50,100,20)\" />")]
    [InlineData("<LinearGradientBrush StartPoint=\"0,0\" Transform=\"scale(0.5)\" />")]
    [InlineData("<LinearGradientBrush Transform=\"rotate(45)\"><LinearGradientBrush.EndPoint>10,20</LinearGradientBrush.EndPoint></LinearGradientBrush>")]
    public void EachGradientAndEachPoint_IsRead(string brush) => Assert.Single(Run(brush).Findings);

    [Theory]
    [InlineData("0,0")]
    [InlineData("50%,50%")]
    public void AnyOrigin_AnswersIt(string origin)
    {
        AssertClean(Linear($"EndPoint=\"200,0\" Transform=\"scale(0.5)\" TransformOrigin=\"{origin}\""), inspected: 1);
        AssertClean(Linear("EndPoint=\"200,0\" Transform=\"scale(0.5)\"", $"<LinearGradientBrush.TransformOrigin>{origin}</LinearGradientBrush.TransformOrigin>"), inspected: 1);
    }

    [Theory]
    [InlineData("")]
    [InlineData("StartPoint=\"0%,0%\"")]
    [InlineData("StartPoint=\"0%,0%\" EndPoint=\"100%,0%\"")]
    public void PointsMeasuredFromTheShape_AreNotInspected(string points) => AssertClean(Linear($"{points} Transform=\"scale(0.5)\""), inspected: 0);

    [Theory]
    [InlineData("scale(2)")]
    [InlineData("scaleX(2)")]
    [InlineData("scale(1,2)")]
    [InlineData("rotate(45deg)")]
    [InlineData("rotate(0.25turn)")]
    [InlineData("skewX(10)")]
    [InlineData("matrix(0.5,0,0,0.5,10,20)")]
    [InlineData("matrix(0, 1, -1, 0, 0, 0)")]
    [InlineData("translate(10,20) scale(2)")]
    public void ATransformThatTurnsOrScales_IsReported(string transform) => Assert.Single(Linear($"EndPoint=\"200,0\" Transform=\"{transform}\"").Findings);

    [Theory]
    [InlineData("none")]
    [InlineData("translate(10px,20px)")]
    [InlineData("translateX(10)")]
    [InlineData("scale(1)")]
    [InlineData("scale(1, 1)")]
    [InlineData("rotate(0deg)")]
    [InlineData("matrix(1,0,0,1,10,20)")]
    [InlineData("translate(10,20) rotate(0)")]
    public void ATransformThatOnlyMoves_IsNotInspected(string transform) => AssertClean(Linear($"EndPoint=\"200,0\" Transform=\"{transform}\""), inspected: 0);

    [Theory]
    [InlineData("<RotateTransform Angle=\"45\" />")]
    [InlineData("<ScaleTransform ScaleY=\"2\" />")]
    [InlineData("<SkewTransform AngleX=\"10\" />")]
    [InlineData("<MatrixTransform Matrix=\"0.5,0,0,0.5,0,0\" />")]
    [InlineData("<MatrixTransform><MatrixTransform.Matrix>0.5 0 0 0.5 0 0</MatrixTransform.Matrix></MatrixTransform>")]
    [InlineData("<TransformGroup><TranslateTransform X=\"10\" /><RotateTransform Angle=\"45\" /></TransformGroup>")]
    [InlineData("<TransformGroup><TransformGroup.Children><RotateTransform Angle=\"45\" /></TransformGroup.Children></TransformGroup>")]
    public void ATransformWrittenAsAnElement_IsRead(string transform) =>
        Assert.Single(Linear("EndPoint=\"200,0\"", $"<LinearGradientBrush.Transform>{transform}</LinearGradientBrush.Transform>").Findings);

    [Theory]
    [InlineData("<TranslateTransform X=\"10\" />")]
    [InlineData("<RotateTransform Angle=\"0\" />")]
    [InlineData("<ScaleTransform ScaleX=\"1\" />")]
    [InlineData("<SkewTransform />")]
    [InlineData("<MatrixTransform />")]
    [InlineData("<MatrixTransform Matrix=\"Identity\" />")]
    [InlineData("<MatrixTransform Matrix=\"1,0,0,1,10,20\" />")]
    [InlineData("<TransformGroup><TranslateTransform X=\"10\" /></TransformGroup>")]
    public void AnElementThatOnlyMoves_IsNotInspected(string transform) =>
        AssertClean(Linear("EndPoint=\"200,0\"", $"<LinearGradientBrush.Transform>{transform}</LinearGradientBrush.Transform>"), inspected: 0);

    [Theory]
    [InlineData("EndPoint=\"200,0\" Transform=\"{Binding Turn}\"", "Transform")]
    [InlineData("EndPoint=\"200,0\" Transform=\"scale({Factor})\"", "Transform")]
    [InlineData("EndPoint=\"{Binding End}\" Transform=\"scale(0.5)\"", "points")]
    public void WhatMarkupDoesNotSay_IsNamedInSkipped(string attributes, string unread)
    {
        XamlRuleResult result = Linear(attributes);

        Assert.Empty(result.Findings);
        Assert.Contains($"its {unread} cannot be read", Assert.Single(result.Skipped).Reason, StringComparison.Ordinal);
        Assert.Equal(0, result.Inspected);
    }

    [Theory]
    [InlineData("<local:TurnTransform />")]
    [InlineData("<RotateTransform Angle=\"{Binding Angle}\" />")]
    [InlineData("<StaticResource ResourceKey=\"Turn\" />")]
    public void AnElementMarkupDoesNotEvaluate_IsNamedInSkipped(string transform) =>
        Assert.Single(Linear("EndPoint=\"200,0\"", $"<LinearGradientBrush.Transform>{transform}</LinearGradientBrush.Transform>").Skipped);

    [Fact]
    public void AnOrigin_AnswersWhatMarkupDoesNotSay() => AssertClean(Linear("EndPoint=\"200,0\" Transform=\"{Binding Turn}\" TransformOrigin=\"0,0\""), inspected: 1);

    [Fact]
    public void OtherFrameworksMarkup_IsNotInspected() => AssertClean(
        MarkupFolder.Analyze(new GradientOriginRule(), "<Border />", $"<LinearGradientBrush {MarkupFolder.Wpf} EndPoint=\"200,0\" Transform=\"scale(0.5)\" />"), inspected: 0);

    [Fact]
    public void MarkupWithNoGradient_InspectsNothing() => AssertClean(Run("<Border />"), inspected: 0);
}
