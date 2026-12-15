using System.Xml;
using System.Xml.Linq;
using Bennewitz.Ninja.XamlQuality;
using Bennewitz.Ninja.XamlQuality.Rules;

namespace XamlQuality.Tests;

/// <summary>What a file's parsed document leaves out, each case as Avalonia 12.1.3 or WPF was measured to load it.</summary>
public sealed class DesignTimeMarkupTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("xq-design-").FullName;

    public void Dispose()
    {
        if (Directory.Exists(_root)) { Directory.Delete(_root, recursive: true); }
    }

    private const string Avalonia = "https://github.com/avaloniaui";
    private const string Wpf = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";

    private const string Prefixes =
        "xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\" "
        + "xmlns:d=\"http://schemas.microsoft.com/expression/blend/2008\" "
        + "xmlns:mc=\"http://schemas.openxmlformats.org/markup-compatibility/2006\" "
        + "xmlns:a=\"https://github.com/avaloniaui\" xmlns:z=\"urn:z\" ";

    private XamlScanContext Scan(string root, string inside, string markup = Avalonia)
    {
        File.WriteAllText(
            Path.Combine(_root, markup == Wpf ? "View.xaml" : "View.axaml"),
            $"<UserControl xmlns=\"{markup}\" {Prefixes}{root}>\n{inside}\n</UserControl>");
        return XamlScanContext.Load(_root);
    }

    private static XElement Root(XamlScanContext scan) => Assert.Single(scan.Files).Document!.Root!;

    private static string[] Attributes(XElement element) =>
        [.. element.Attributes().Where(a => !a.IsNamespaceDeclaration).Select(a => a.Name.LocalName)];

    /// <summary>WPF, with <c>d</c> ignorable, sets the element's own alone; Avalonia refuses the file.</summary>
    [Theory]
    [InlineData(Wpf, "mc:Ignorable=\"d\" ")]
    [InlineData(Avalonia, "mc:Ignorable=\"d\" ")]
    [InlineData(Avalonia, "")]
    public void AnAttributeOfTheDesigners_IsLeftOut(string markup, string ignorable)
    {
        XElement root = Root(Scan(ignorable, "<Border d:Background=\"Red\" Background=\"Green\" d:DataContext=\"{Binding}\" />", markup));

        Assert.Equal(["Background"], Attributes(root.Elements().Single()));
        Assert.Equal("Green", root.Elements().Single().Attribute("Background")!.Value);
    }

    /// <summary>An element goes with all it holds, and a property element as an element does.</summary>
    [Fact]
    public void WhatAnIgnorableNamespaceHolds_IsLeftOut()
    {
        XElement root = Root(Scan(
            "mc:Ignorable=\"z\" z:Height=\"9\"",
            "<z:Button><Button /></z:Button><StackPanel z:Width=\"9\"><z:StackPanel.Background>Red</z:StackPanel.Background></StackPanel>"));

        Assert.Equal(["Ignorable"], Attributes(root));
        XElement panel = Assert.Single(root.Elements());
        Assert.Empty(Attributes(panel));
        Assert.Empty(panel.Elements());
    }

    [Fact]
    public void ANamespaceNothingCallsIgnorable_IsKept()
    {
        XElement root = Root(Scan(string.Empty, "<z:Button z:Width=\"9\" />"));

        Assert.Equal(["Width"], Attributes(Assert.Single(root.Elements())));
    }

    /// <summary>Measured: named on one element, it is ignorable there and beneath, and not beside it.</summary>
    [Fact]
    public void IgnorableHolds_OnItsElementAndBeneath()
    {
        XElement root = Root(Scan(
            string.Empty, "<StackPanel mc:Ignorable=\"z\" z:Width=\"9\"><Button z:Width=\"9\" /></StackPanel><Button z:Width=\"9\" />"));

        XElement[] children = [.. root.Elements()];
        Assert.Equal(["Ignorable"], Attributes(children[0]));
        Assert.Empty(Attributes(Assert.Single(children[0].Elements())));
        Assert.Equal(["Width"], Attributes(children[1]));
    }

    /// <summary>⚠ Measured: WPF loads a control of a namespace it knows, ignorable or not, and Avalonia drops it.</summary>
    [Theory]
    [InlineData(Wpf, 1)]
    [InlineData(Avalonia, 0)]
    public void AnIgnorableNamespaceWpfKnows_StaysInWpfsMarkup(string markup, int kept)
    {
        XElement root = Root(Scan("xmlns:l=\"clr-namespace:App;assembly=App\" mc:Ignorable=\"l\"", "<l:Chart />", markup));

        Assert.Equal(kept, root.Elements().Count());
    }

    /// <summary>Measured: Avalonia's <c>Design</c> properties set nothing in a running application, in either spelling.</summary>
    [Fact]
    public void AvaloniasDesignProperties_AreLeftOut()
    {
        XElement root = Root(Scan(
            "Design.Width=\"99\" a:Design.DataContext=\"{Binding}\"",
            "<Design.PreviewWith><Button /></Design.PreviewWith><Border />"));

        Assert.Empty(Attributes(root));
        Assert.Equal("Border", Assert.Single(root.Elements()).Name.LocalName);
    }

    /// <summary>A consumer's own class named <c>Design</c> is not Avalonia's.</summary>
    [Fact]
    public void AnotherDesignClass_IsKept()
    {
        XElement root = Root(Scan("z:Design.Width=\"99\"", "<z:Design.Content><Button /></z:Design.Content>"));

        Assert.Equal(["Design.Width"], Attributes(root));
        Assert.Single(root.Elements());
    }

    /// <summary>A finding's line is the file's, whatever was taken out above it, and the text is as it was.</summary>
    [Fact]
    public void LinesAndText_AreTheFiles()
    {
        XamlScanContext scan = Scan("mc:Ignorable=\"z\"", "<z:Button>\n\n</z:Button>\n<Border />");

        Assert.Equal(5, ((IXmlLineInfo)Root(scan).Elements().Single()).LineNumber);
        Assert.Contains("<z:Button>", scan.Files[0].Text, StringComparison.Ordinal);
    }

    /// <summary>Why it matters: the size a designer shows is not the one the control asks for.</summary>
    [Theory]
    [InlineData("d:Height=\"300\"", 0)]
    [InlineData("d:Height=\"10\" Height=\"300\"", 1)]
    public void ARule_ReadsTheElementsOwnValue(string size, int findings)
    {
        XamlScanContext scan = Scan("mc:Ignorable=\"d\"", $"<Grid RowDefinitions=\"20\"><Border {size} /></Grid>", Wpf);

        Assert.Equal(findings, new GridSlotOverflowRule().Analyze(scan).Findings.Count);
    }

    /// <summary>A control in a preview is on no screen, so nothing asks it for a name.</summary>
    [Fact]
    public void ARule_DoesNotInspectAPreview()
    {
        XamlScanContext scan = Scan(string.Empty, "<Design.PreviewWith><Button /></Design.PreviewWith>");

        XamlRuleResult result = new InteractiveAutomationNameRule().Analyze(scan);

        Assert.Empty(result.Findings);
        Assert.Equal(0, result.Inspected);
    }
}
