using Bennewitz.Ninja.XamlQuality.Rules;
using Bennewitz.Ninja.XamlQuality.ThemeAudit;

namespace XamlQuality.Tests.ThemeAudit;

/// <summary>
/// <see cref="PartsRunner"/>: the configured parts report's reading, from assemblies loaded apart from the tool's own and
/// the themes of every markup folder.
/// </summary>
public sealed class PartsRunnerTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("theme-parts-").FullName;

    public void Dispose()
    {
        Directory.Delete(_root, recursive: true);
    }

    private void Theme(string folder, string part, string target = "Gauge", string prefix = "f")
    {
        Directory.CreateDirectory(Path.Combine(_root, folder));
        File.WriteAllText(
            Path.Combine(_root, folder, $"{target}.axaml"),
            "<ResourceDictionary xmlns=\"https://github.com/avaloniaui\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\""
            + " xmlns:f=\"clr-namespace:Fixtures\" xmlns:o=\"clr-namespace:Fixtures.Other\" xmlns:u=\"https://example.test/unmapped\">\n"
            + $"<ControlTheme x:Key=\"k\" TargetType=\"{prefix}:{target}\"><Setter Property=\"Template\"><ControlTemplate><Border Name=\"{part}\" />"
            + "</ControlTemplate></Setter></ControlTheme>\n</ResourceDictionary>");
    }

    private AuditConfig Config(params string[] markup) => AuditConfig.Parse(
        $$"""
        {
          "parts": {
            "report": "docs/template-parts.md",
            "markup": [{{string.Join(", ", markup.Select(folder => $"\"{folder}\""))}}],
            "assemblies": ["{{EmittedParts.Assembly.Replace('\\', '/')}}"]
          }
        }
        """,
        _root);

    /// <summary>
    /// The code is read once, and the themes of every markup folder are the control's, each file relative to the
    /// configuration, by file, then line.
    /// </summary>
    [Fact]
    public void EveryMarkupFoldersThemes_AreRead_RelativeToTheConfiguration()
    {
        Theme("second/themes", "PART_Dial");
        Theme("first/themes", "PART_Needle");

        TemplatePartReading reading = PartsRunner.Read(Config("second", "first"));

        ControlTemplateParts gauge = Assert.Single(reading.Controls);
        Assert.Equal("Gauge", gauge.Name);
        Assert.Equal(["PART_Needle"], gauge.Constants);
        Assert.Equal(
            [new TemplatePartLookup("PART_Dial", TemplatePartOrigin.Own, "Fixtures.Gauge", "Apply", "PartsFixture")],
            gauge.Lookups);
        Assert.Equal(["first/themes/Gauge.axaml:2", "second/themes/Gauge.axaml:2"], gauge.Themes.Select(theme => $"{theme.File}:{theme.Line}"));
        Assert.Equal(["PART_Needle"], gauge.Themes[0].Declared.Select(part => part.Name));
        Assert.Empty(reading.Skipped);
    }

    /// <summary>
    /// ⛔ A control whose code declares no part has an entry only in a folder that themes it, so the folders' readings do
    /// not hold the same controls: it is read wherever that folder falls in the configuration, its themes from each
    /// folder that has one, and nothing else moves.
    /// </summary>
    [Theory]
    [InlineData("first", "second", "third")]
    [InlineData("third", "second", "first")]
    public void AControlSomeFoldersTheme_HasItsEntry_WhereverThoseFoldersFall(string one, string two, string three)
    {
        Theme("first", "PART_Needle");
        Theme("second", "PART_Face", "Bezel");
        Theme("third", "PART_Back", "Bezel");

        TemplatePartReading reading = PartsRunner.Read(Config(one, two, three));

        Assert.Equal(["Bezel", "Gauge"], reading.Controls.Select(control => control.Name));
        ControlTemplateParts bezel = reading.Controls[0];
        Assert.Empty(bezel.Constants);
        Assert.Empty(bezel.Lookups);
        Assert.Equal(["second/Bezel.axaml:2", "third/Bezel.axaml:2"], bezel.Themes.Select(theme => $"{theme.File}:{theme.Line}"));
        Assert.Equal(["first/Gauge.axaml:2"], reading.Controls[1].Themes.Select(theme => $"{theme.File}:{theme.Line}"));
        Assert.Empty(reading.Skipped);
    }

    /// <summary>
    /// A name two types carry is named where a theme targets it in a namespace that does not say which, so what a reading
    /// skips differs by folder too: it is named once, however many folders theme it and wherever they fall.
    /// </summary>
    [Theory]
    [InlineData("first", "second", "third")]
    [InlineData("third", "second", "first")]
    public void ANameTwoTypesCarry_IsNamedOnce_WhicheverFoldersThemeIt(string one, string two, string three)
    {
        Theme("first", "PART_Needle");
        Theme("second", "PART_Face", "Pair", "u");
        Theme("third", "PART_Back", "Pair", "u");

        TemplatePartReading reading = PartsRunner.Read(Config(one, two, three));

        Assert.Equal(["Gauge"], reading.Controls.Select(control => control.Name));
        Assert.Equal("Pair", Assert.Single(reading.Skipped).Subject);
    }

    /// <summary>Two types of one name that folders theme by their namespaces each have their entry, by its full name.</summary>
    [Fact]
    public void ANameTwoTypesCarry_HasAnEntryForEach_WhicheverFoldersThemeThem()
    {
        Theme("first", "PART_Face", "Pair", "o");
        Theme("second", "PART_Back", "Pair");

        TemplatePartReading reading = PartsRunner.Read(Config("first", "second"));

        Assert.Equal(["Fixtures.Other.Pair", "Fixtures.Pair", "Gauge"], reading.Controls.Select(control => control.Name));
        Assert.Equal("first/Pair.axaml", Assert.Single(reading.Controls[0].Themes).File);
        Assert.Equal("second/Pair.axaml", Assert.Single(reading.Controls[1].Themes).File);
        Assert.Empty(reading.Skipped);
    }

    /// <summary>What was skipped keeps the reading's order, whichever folder each name came from.</summary>
    [Fact]
    public void WhatWasSkipped_IsOrdered_WhicheverFolderNamedIt()
    {
        Theme("first", "PART_Face", "Pair", "u");
        Theme("second", "PART_Back", "Couple", "u");

        TemplatePartReading reading = PartsRunner.Read(Config("first", "second"));

        Assert.Equal(["Couple", "Pair"], reading.Skipped.Select(skip => skip.Subject));
    }

    /// <summary>A folder inside another the configuration names, listed before it or after, or one named twice, is read once.</summary>
    [Fact]
    public void AFolderInsideAnotherOrNamedTwice_IsReadOnce()
    {
        Theme("first", "PART_Dial");
        Theme("first/themes", "PART_Needle");

        TemplatePartReading reading = PartsRunner.Read(Config("first/themes", "first", "first/", "first/themes/"));

        Assert.Equal(
            ["first/Gauge.axaml:2", "first/themes/Gauge.axaml:2"],
            Assert.Single(reading.Controls).Themes.Select(theme => $"{theme.File}:{theme.Line}"));
    }

    /// <summary>
    /// A received copy a failing check left among the markup, <c>name.received.axaml</c>, is the tool's own output and
    /// no theme: the reading leaves it out, as every scan of the audit does.
    /// </summary>
    [Fact]
    public void AReceivedCopyAmongTheMarkup_IsNotRead()
    {
        Theme("first", "PART_Needle");
        File.Copy(Path.Combine(_root, "first", "Gauge.axaml"), Path.Combine(_root, "first", "Gauge.received.axaml"));

        TemplatePartReading reading = PartsRunner.Read(Config("first"));

        Assert.Equal(["first/Gauge.axaml:2"], Assert.Single(reading.Controls).Themes.Select(theme => $"{theme.File}:{theme.Line}"));
        Assert.Empty(reading.Skipped);
    }

    [Fact]
    public void AConfigurationWithNoPartsReport_IsAConfigurationError()
    {
        AuditConfigException error = Assert.Throws<AuditConfigException>(() => PartsRunner.Read(AuditConfig.Parse("{}", _root)));

        Assert.Contains("no parts report", error.Message, StringComparison.Ordinal);
    }
}
