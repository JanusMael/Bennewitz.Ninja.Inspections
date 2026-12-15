using Bennewitz.Ninja.XamlQuality.ThemeAudit;
using Xunit;

namespace XamlQuality.Tests.ThemeAudit;

/// <summary>
/// A row whose files come from several sources has a digest that does not move with where each source sits.
/// </summary>
/// <remarks>
/// <para>
/// ⭐ <b>The defect needs a row with two sources, and one of them moved alone.</b> Every file was hashed with its
/// path from the one directory the whole row shares, so a theme merged with files of another tree was hashed from the
/// directory holding both. Measured on a consumer's report: its theme's 285 files moved from <c>reference/</c> to
/// <c>reference/src/</c>, and that theme's own row kept its digest while the row merging two more files went from
/// <c>d2eff5d2b9b0</c> to <c>61141963aac9</c>, with every file byte for byte the same.
/// </para>
/// <para>
/// ⛔ <b>These run the whole audit</b>, as <see cref="DigestLocationTests"/> does, because a test of the digest helper
/// alone passes while a caller hands it the wrong root.
/// </para>
/// </remarks>
public sealed class DigestSourcesTests : IDisposable
{
    private const string Near = "reference";
    private const string Far = "reference/src/deeper";

    private readonly string _stem = Directory.CreateTempSubdirectory("xq-digest-").FullName;

    public void Dispose()
    {
        if (Directory.Exists(_stem)) { Directory.Delete(_stem, recursive: true); }
    }

    private static string Dictionary(string key, params string[] includes) =>
        $"""
        <ResourceDictionary xmlns="https://github.com/avaloniaui" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
          <ResourceDictionary.MergedDictionaries>
            {string.Concat(includes.Select(source => source.StartsWith('<') ? source : $"<ResourceInclude Source=\"{source}\" />"))}
          </ResourceDictionary.MergedDictionaries>
          <SolidColorBrush x:Key="{key}">#FF000000</SolidColorBrush>
        </ResourceDictionary>
        """;

    private static string View(string key) =>
        $$"""
        <Styles xmlns="https://github.com/avaloniaui">
          <Style Selector="TextBlock"><Setter Property="Foreground" Value="{DynamicResource {{key}}}" /></Style>
        </Styles>
        """;

    /// <summary>One audit's folder: <paramref name="files"/> by their path from it, and a configuration of one theme and one consumer.</summary>
    private AuditResult Run(string name, string theme, string paths, params (string Path, string Text)[] files)
    {
        string root = Path.Combine(_stem, name);
        foreach ((string path, string text) in files)
        {
            string full = Path.Combine(root, path);
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            File.WriteAllText(full, text);
        }

        string config = Path.Combine(root, "theme-audit.json");
        File.WriteAllText(config,
            $$"""
            {
              "title": "Sources fixture",
              "report": "docs/theme-audit.md",
              "themes": [{ "name": "Theme", "variants": ["Default"], {{theme}} }],
              "consumers": [{ "name": "App", "paths": [{{paths}}] }]
            }
            """);
        return AuditRunner.Run(AuditConfig.Load(config));
    }

    /// <summary>The theme under <paramref name="at"/>, two files in two folders, merged with a file of the configuration's own tree.</summary>
    private AuditResult Merged(string name, string at) =>
        Run(name,
            $$"""
            "entry": "{{at}}/Theme/Index.axaml", "baseDirectory": "{{at}}/Theme", "merge": ["own/Compat/Keys.axaml"]
            """,
            """
            "own/Views"
            """,
            ($"{at}/Theme/Index.axaml", Dictionary("A", "Tokens/Palette.axaml")),
            ($"{at}/Theme/Tokens/Palette.axaml", Dictionary("B")),
            ("own/Compat/Keys.axaml", Dictionary("C")),
            ("own/Views/App.axaml", View("A")));

    /// <summary>The theme in the configuration's own tree, merged with a file under <paramref name="at"/> that includes one beside its folder.</summary>
    private AuditResult MergedWithIncludes(string name, string at) =>
        Run(name,
            $$"""
            "entry": "own/Theme/Index.axaml", "baseDirectory": "own/Theme", "merge": ["{{at}}/Compat/Keys.axaml"]
            """,
            """
            "own/Views"
            """,
            ("own/Theme/Index.axaml", Dictionary("A")),
            ($"{at}/Compat/Keys.axaml", Dictionary("B", "../Shared/More.axaml")),
            ($"{at}/Shared/More.axaml", Dictionary("C")),
            ("own/Views/App.axaml", View("A")));

    /// <summary>The theme in the configuration's own tree, with a file linked in from there and one from under <paramref name="at"/>.</summary>
    private AuditResult Linked(string name, string at) =>
        Run(name,
            $$"""
            "entry": "own/Theme/Index.axaml", "baseDirectory": "own/Theme",
            "links": { "/Strings/Own.axaml": "own/Shared/Own.axaml", "/Strings/Invariant.axaml": "{{at}}/Other/Strings/Invariant.axaml" }
            """,
            """
            "own/Views"
            """,
            ("own/Theme/Index.axaml", Dictionary("A", "/Strings/Own.axaml", "/Strings/Invariant.axaml")),
            ("own/Shared/Own.axaml", Dictionary("B")),
            ($"{at}/Other/Strings/Invariant.axaml", Dictionary("C")),
            ("own/Views/App.axaml", View("A")));

    /// <summary>A file under <paramref name="at"/> merged, which includes one of the theme's own by its assembly's root.</summary>
    private AuditResult MergedReachingTheTheme(string name, string at) =>
        Run(name,
            $$"""
            "entry": "own/Theme/Index.axaml", "baseDirectory": "own/Theme", "merge": ["{{at}}/Compat/Keys.axaml"]
            """,
            """
            "own/Views"
            """,
            ("own/Theme/Index.axaml", Dictionary("A")),
            ("own/Theme/Extra/More.axaml", Dictionary("B")),
            ($"{at}/Compat/Keys.axaml", Dictionary("C", "/Extra/More.axaml")),
            ("own/Views/App.axaml", View("A")));

    /// <summary>A file under <paramref name="at"/> merged, which holds one of the theme's own dictionaries by its class.</summary>
    private AuditResult MergedHoldingAThemesClass(string name, string at) =>
        Run(name,
            $$"""
            "entry": "own/Theme/Index.axaml", "baseDirectory": "own/Theme", "merge": ["{{at}}/Compat/Keys.axaml"]
            """,
            """
            "own/Views"
            """,
            ("own/Theme/Index.axaml", Dictionary("A")),
            ("own/Theme/Palettes/Night.axaml", Dictionary("B").Replace("<ResourceDictionary xmlns=", "<ResourceDictionary x:Class=\"T.Night\" xmlns=", StringComparison.Ordinal)),
            ($"{at}/Compat/Keys.axaml", Dictionary("C", "<t:Night xmlns:t=\"using:T\" />")),
            ("own/Views/App.axaml", View("A")));

    /// <summary>The theme merged with a file of the configuration's own tree and one under <paramref name="at"/>.</summary>
    private AuditResult MergedTwice(string name, string at) =>
        Run(name,
            $$"""
            "entry": "own/Theme/Index.axaml", "baseDirectory": "own/Theme", "merge": ["own/Compat/Keys.axaml", "{{at}}/More/Keys.axaml"]
            """,
            """
            "own/Views"
            """,
            ("own/Theme/Index.axaml", Dictionary("A")),
            ("own/Compat/Keys.axaml", Dictionary("B")),
            ($"{at}/More/Keys.axaml", Dictionary("C")),
            ("own/Views/App.axaml", View("A")));

    /// <summary>A consumer of two directories, the second under <paramref name="at"/>.</summary>
    private AuditResult TwoPaths(string name, string at, string second = "Two.axaml") =>
        Run(name,
            """
            "entry": "own/Theme/Index.axaml", "baseDirectory": "own/Theme"
            """,
            $"""
            "own/Views", "{at}/Dep"
            """,
            ("own/Theme/Index.axaml", Dictionary("A")),
            ("own/Views/One.axaml", View("A")),
            ($"{at}/Dep/Controls/{second}", View("A")),
            ($"{at}/Dep/Views/Three.axaml", View("A")));

    private static ThemeTarget Theme(AuditResult result, int files)
    {
        ThemeTarget theme = Assert.Single(result.Themes);
        Assert.Empty(theme.Inventory.Unresolved);
        Assert.Equal(files, theme.Inventory.Files.Count); // the fixture's own guard: a source nothing read moves no digest
        return theme;
    }

    [Fact]
    public void AThemeMergedWithAnotherTreesFile_HashesTheSameWhereverItSits()
    {
        Assert.Equal(Theme(Merged("a", Near), 3).Digest, Theme(Merged("b", Far), 3).Digest);
    }

    [Fact]
    public void AMergedFilesRelativeInclude_BelongsToTheMergedFilesTree()
    {
        Assert.Equal(Theme(MergedWithIncludes("a", Near), 3).Digest, Theme(MergedWithIncludes("b", Far), 3).Digest);
    }

    [Fact]
    public void ALinkedFile_HashesTheSameWhereverItSits()
    {
        Assert.Equal(Theme(Linked("a", Near), 3).Digest, Theme(Linked("b", Far), 3).Digest);
    }

    [Fact]
    public void AMergedFilesRootedInclude_BelongsToTheTheme()
    {
        Assert.Equal(Theme(MergedReachingTheTheme("a", Near), 3).Digest, Theme(MergedReachingTheTheme("b", Far), 3).Digest);
    }

    [Fact]
    public void AThemesClassAMergedFileHolds_BelongsToTheTheme()
    {
        Assert.Equal(Theme(MergedHoldingAThemesClass("a", Near), 3).Digest, Theme(MergedHoldingAThemesClass("b", Far), 3).Digest);
    }

    [Fact]
    public void TwoMergedFiles_AreTwoSources()
    {
        Assert.Equal(Theme(MergedTwice("a", Near), 3).Digest, Theme(MergedTwice("b", Far), 3).Digest);
    }

    [Fact]
    public void AConsumerOfTwoDirectories_HashesTheSameWhereverEachSits()
    {
        ConsumerScan near = Assert.Single(TwoPaths("a", Near).Consumers);
        ConsumerScan far = Assert.Single(TwoPaths("b", Far).Consumers);
        Assert.Equal(3, near.Files.Count);
        Assert.Equal(3, far.Files.Count);

        Assert.Equal(near.Digest, far.Digest);
    }

    /// <summary>⚠ A file's path below its own source is still what was audited: a rename that reorders nothing moves the digest.</summary>
    [Fact]
    public void ARenameInARowOfTwoSources_StillMovesTheDigest()
    {
        ConsumerScan before = Assert.Single(TwoPaths("a", Near).Consumers);
        ConsumerScan after = Assert.Single(TwoPaths("b", Near, second: "Twp.axaml").Consumers);

        Assert.NotEqual(before.Digest, after.Digest);
    }

    /// <summary>⭐ A row with one source keeps the digest it had when the whole row shared one root, so its committed report stands.</summary>
    [Fact]
    public void ARowWithOneSource_KeepsItsDigest()
    {
        AuditResult result = Run("one",
            """
            "entry": "own/Theme/Index.axaml", "baseDirectory": "own/Theme"
            """,
            """
            "own/Views"
            """,
            ("own/Theme/Index.axaml", Dictionary("A", "Tokens/Palette.axaml")),
            ("own/Theme/Tokens/Palette.axaml", Dictionary("B", "/Tokens/More/Extra.axaml")),
            ("own/Theme/Tokens/More/Extra.axaml", Dictionary("C")),
            ("own/Views/Inner/One.axaml", View("A")),
            ("own/Views/Inner/Deep/Two.axaml", View("A")));

        ThemeTarget theme = Theme(result, 3);
        ConsumerScan app = Assert.Single(result.Consumers);
        Assert.Equal(2, app.Files.Count);

        Assert.Equal(AuditRunner.Digest(AuditRunner.CommonRoot(theme.Inventory.Files, "unused"), theme.Inventory.Files), theme.Digest);
        Assert.Equal(AuditRunner.Digest(AuditRunner.CommonRoot(app.Files, "unused"), app.Files), app.Digest);
    }
}
