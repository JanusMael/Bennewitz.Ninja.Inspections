using Bennewitz.Ninja.XamlQuality.ThemeAudit;

namespace XamlQuality.Tests.ThemeAudit;

/// <summary>
/// Where the audit puts what a <c>MergeResourceInclude</c>'s file holds: in the dictionary that names it, as the XAML
/// compiler does, where the first of two theme dictionaries for one variant stands, an inline one adds to it and an
/// include is dropped, and named. <c>DrawnColourTests</c>, in the runtime check's test project, holds the same shapes to what Avalonia
/// draws.
/// </summary>
public sealed class MergedIncludeTests : IDisposable
{
    private const string Namespaces = "xmlns=\"https://github.com/avaloniaui\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\"";
    private const string X = "<Color x:Key=\"X\">#010101</Color>";
    private static readonly AuditColor Dim = new(0xFF, 0x40, 0x40, 0x40);
    private static readonly AuditColor Pale = new(0xFF, 0xB0, 0xB0, 0xB0);
    private readonly string _root = Directory.CreateTempSubdirectory("merged-include-").FullName;

    public void Dispose()
    {
        Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public void A_merged_files_own_entry_comes_before_the_including_dictionarys_theme_dictionary()
    {
        Write("A", Colour("B", Pale));

        Assert.Equal(Pale, Dark(Themes(Inline("Dark", Colour("B", Dim))) + Merged(Merge("A"))));
    }

    [Fact]
    public void The_dictionarys_own_entry_comes_before_a_merged_files_theme_dictionary()
    {
        Write("A", Themes(Inline("Dark", Colour("B", Pale))));

        Assert.Equal(Dim, Dark(Colour("B", Dim) + Merged(Merge("A"))));
    }

    [Fact]
    public void Two_inline_theme_dictionaries_for_one_variant_are_one()
    {
        Write("A", Themes(Inline("Dark", Colour("T", Pale))));

        Assert.Equal(Pale, Dark(X + Themes(Inline("Dark", Alias("B", "T"))) + Merged(Merge("A"))));
    }

    [Fact]
    public void An_included_theme_dictionary_is_dropped_after_an_inline_one()
    {
        Write("A", Themes(Inline("Dark", Colour("Other", Dim))));
        Write("DarkB", Colour("B", Pale));
        Write("C", Themes(Include("Dark", "DarkB")));

        ThemeInventory theme = Build(X + Merged(Merge("A"), Merge("C")));

        Assert.Null(theme.ForVariant("Dark").Resolve("B"));
        Assert.Equal(Dim, theme.ForVariant("Dark").Resolve("Other"));
        Assert.DoesNotContain("B", theme.ForVariant("Dark").Keys);
    }

    [Fact]
    public void Of_two_included_theme_dictionaries_the_first_stands()
    {
        Write("DarkA", Colour("B", Dim));
        Write("DarkC", Colour("B", Pale));
        Write("A", Themes(Include("Dark", "DarkA")));
        Write("C", Themes(Include("Dark", "DarkC")));

        Assert.Equal(Dim, Dark(X + Merged(Merge("A"), Merge("C"))));
    }

    [Fact]
    public void The_dictionarys_single_theme_dictionary_comes_before_a_merged_files_and_one_of_several_after()
    {
        Write("DarkA", Colour("B", Pale));
        Write("DarkOwn", Colour("B", Dim));
        Write("A", X + Themes(Include("Dark", "DarkA")));
        Write("AloneA", Themes(Include("Dark", "DarkA")));
        string one = Themes(Include("Dark", "DarkOwn")) + Colour("Y", Dim);
        string several = Themes(Include("Dark", "DarkOwn"), Inline("Light", Colour("L", Dim))) + Colour("Y", Dim);

        Assert.Equal(Dim, Dark(one + Merged(Merge("A"))));
        Assert.Equal(Pale, Dark(several + Merged(Merge("A"))));
        Assert.Equal(Pale, Dark(one + Merged(Merge("AloneA"))));
    }

    [Fact]
    public void An_inline_theme_dictionary_added_to_an_included_one_is_found_in_it_and_does_not_search_it()
    {
        Write("DarkA", Colour("T", Pale));
        Write("A", Themes(Include("Dark", "DarkA")));
        Write("C", Themes(Inline("Dark", Colour("S", Dim) + Alias("B", "T") + Alias("OfItsOwn", "S"))));

        ThemeInventory theme = Build(X + Merged(Merge("A"), Merge("C")));

        Assert.Equal(Dim, theme.ForVariant("Dark").Resolve("S"));
        Assert.Equal(Pale, theme.ForVariant("Dark").Resolve("T"));
        Assert.Null(theme.ForVariant("Dark").Resolve("B"));
        Assert.Null(theme.ForVariant("Dark").Resolve("OfItsOwn"));
    }

    [Fact]
    public void Merged_dictionaries_are_searched_in_the_order_the_compiler_leaves_them()
    {
        Write("Own", Colour("B", Dim));
        Write("Theirs", Colour("B", Pale));
        Write("Empty", X);
        Write("One", Colour("Y", Dim) + Merged(Plain("Theirs")));
        Write("Two", Colour("Y", Dim) + Merged(Plain("Theirs"), Plain("Empty")));

        Assert.Equal(Dim, Dark(X + Merged(Plain("Own"), Merge("One"))));
        Assert.Equal(Pale, Dark(X + Themes(Inline("Light", Colour("L", Dim))) + Merged(Merge("Two")) + Merged(Plain("Own"))));
    }

    [Fact]
    public void A_merged_files_alias_searches_the_including_dictionary()
    {
        Write("A", Alias("B", "T") + Themes(Inline("Dark", Colour("T", Pale))));

        Assert.Equal(Dim, Dark(Colour("T", Dim) + Merged(Merge("A"))));
    }

    [Fact]
    public void A_merge_inside_an_inline_theme_dictionary_is_that_dictionarys()
    {
        Write("A", Colour("B", Pale));

        Assert.Equal(Pale, Dark(X + Themes(Inline("Dark", Colour("Y", Dim) + Merged(Merge("A"))))));
    }

    [Fact]
    public void A_merge_that_is_all_a_merged_file_holds_is_put_in_too_and_one_inside_that_is_left()
    {
        Write("DarkB", Colour("B", Pale));
        Write("Inner", Colour("T", Dim) + Themes(Include("Dark", "DarkB")));
        Write("Lone", Merged(Merge("Inner")));
        Write("Outer", Merged(Merge("Lone")));
        string own = X + Themes(Inline("Dark", Colour("Y", Dim)));

        // Put in, the inner file's included Dark is dropped after the dictionary's own; left, it is a dictionary of its own.
        Assert.Null(Dark(own + Merged(Merge("Lone"))));
        Assert.Equal(Pale, Dark(own + Merged(Merge("Outer"))));
    }

    [Fact]
    public void A_merge_that_is_all_its_dictionary_holds_is_left_and_reads_as_a_merged_dictionary()
    {
        Write("A", Themes(Inline("Dark", Colour("B", Pale))));

        Assert.Equal(Pale, Dark(Merged(Merge("A"))));
    }

    [Fact]
    public void Files_are_listed_in_the_order_markup_names_them_a_dropped_one_included()
    {
        Write("DarkA", Colour("B", Dim));
        Write("DarkC", Colour("B", Pale));
        Write("A", Themes(Include("Dark", "DarkA")));
        Write("C", Themes(Include("Dark", "DarkC")));

        ThemeInventory theme = Build(Themes(Inline("Light", Colour("L", Dim))) + Merged(Merge("A"), Merge("C")));

        Assert.Equal(["Theme.axaml", "A.axaml", "DarkA.axaml", "C.axaml", "DarkC.axaml"], theme.Files.Select(Path.GetFileName));
    }

    [Fact]
    public void Each_theme_dictionary_the_compiler_drops_is_named_with_its_file_line_and_variant()
    {
        Write("DarkB", Colour("B", Pale));
        Write("A", Themes(Inline("Dark", Colour("Other", Dim))));
        Write("C", "\n" + Themes("\n" + Include("Dark", "DarkB")));

        DroppedThemeDictionary dropped = Assert.Single(Build(X + Merged(Merge("A"), Merge("C"))).Dropped);

        Assert.Equal(new DroppedThemeDictionary(Path.Combine(_root, "C.axaml"), 3, "Dark", "/DarkB.axaml"), dropped);
    }

    [Fact]
    public void A_theme_dictionary_that_stands_or_is_added_to_one_or_holds_nothing_is_not_named()
    {
        Write("DarkA", Colour("B", Dim));
        Write("A", Themes(Include("Dark", "DarkA")));
        Write("More", Themes(Inline("Dark", Colour("S", Dim))));
        Write("Empty", Themes(Inline("Dark", "")));

        Assert.Empty(Build(X + Merged(Merge("A"), Merge("More"), Merge("Empty"))).Dropped);
    }

    [Fact]
    public void A_file_whose_theme_dictionary_stands_in_one_dictionary_is_named_where_another_drops_it()
    {
        Write("DarkA", Colour("B", Dim));
        Write("A", Colour("T", Pale) + Themes(Include("Dark", "DarkA")));
        Write("First", X + Merged(Merge("A")));
        Write("Second", X + Themes(Inline("Dark", Colour("Y", Dim))) + Merged(Merge("A")));

        ThemeInventory theme = Build(Merged(Plain("First"), Plain("Second"), Plain("Second")));

        Assert.Equal("A.axaml", Path.GetFileName(Assert.Single(theme.Dropped).SourceFile));
    }

    [Fact]
    public void What_a_dropped_theme_dictionary_holds_is_not_named_again()
    {
        Write("DarkDeep", Colour("B", Dim));
        Write("Deep", Colour("S", Pale) + Themes(Include("Dark", "DarkDeep")));
        Write("DarkC", X + Themes(Inline("Dark", Colour("Y", Dim))) + Merged(Merge("Deep")));
        Write("C", Colour("T", Pale) + Themes(Include("Dark", "DarkC")));

        ThemeInventory theme = Build(X + Themes(Inline("Dark", Colour("Z", Dim))) + Merged(Merge("C")));

        Assert.Equal("/DarkC.axaml", Assert.Single(theme.Dropped).Source);
    }

    [Fact]
    public void The_report_lists_what_a_theme_and_a_consumers_tokens_lose_and_has_no_section_where_nothing_is()
    {
        foreach (string folder in new[] { "theme", "app" })
        {
            Directory.CreateDirectory(Path.Combine(_root, folder));
            Write(folder + "/Dark", Colour("B", Dim));
            Write(folder + "/More", Colour("T", Pale) + "\n" + Themes(Include("Dark", "Dark")));
            Write(folder + "/Entry", X + Themes(Inline("Dark", Colour("Y", Dim))) + Merged(Merge("More")));
        }

        AuditResult Run() => AuditRunner.Run(AuditConfig.Parse(
            """
            {
              "themes": [ { "name": "Host", "entry": "theme/Entry.axaml", "baseDirectory": "theme" } ],
              "consumers": [ { "name": "App", "paths": ["app"], "tokens": { "entry": "app/Entry.axaml" } } ]
            }
            """, _root));

        Assert.Contains(
            "| Theme or consumer | At | Variant | Dropped |\n|---|---|---|---|\n| Host | `theme/More.axaml:2` | Dark | `/Dark.axaml` |\n| App | `app/More.axaml:2` | Dark | `/Dark.axaml` |\n\n## Consumers\n",
            MarkdownReport.Render(Run()));

        Write("theme/More", Colour("T", Pale));
        Write("app/More", Colour("T", Pale));

        Assert.DoesNotContain("Dropped", MarkdownReport.Render(Run()));
    }

    private static string Colour(string key, AuditColor colour) => "<Color x:Key=\"" + key + "\">" + (colour == Dim ? "#404040" : "#B0B0B0") + "</Color>";

    private static string Alias(string key, string target) => "<StaticResource x:Key=\"" + key + "\" ResourceKey=\"" + target + "\" />";

    private static string Themes(params string[] slots) =>
        "<ResourceDictionary.ThemeDictionaries>" + string.Concat(slots) + "</ResourceDictionary.ThemeDictionaries>";

    private static string Inline(string variant, string resources) => "<ResourceDictionary x:Key=\"" + variant + "\">" + resources + "</ResourceDictionary>";

    private static string Include(string variant, string file) => "<ResourceInclude x:Key=\"" + variant + "\" Source=\"/" + file + ".axaml\" />";

    private static string Merged(params string[] dictionaries) =>
        "<ResourceDictionary.MergedDictionaries>" + string.Concat(dictionaries) + "</ResourceDictionary.MergedDictionaries>";

    private static string Merge(string file) => "<MergeResourceInclude Source=\"/" + file + ".axaml\" />";

    private static string Plain(string file) => "<ResourceInclude Source=\"/" + file + ".axaml\" />";

    /// <summary>What <c>B</c> resolves to under Dark in a theme whose one dictionary holds <paramref name="resources"/>.</summary>
    private AuditColor? Dark(string resources) => Build(resources).ForVariant("Dark").Resolve("B");

    private ThemeInventory Build(string resources)
    {
        string entry = Path.Combine(_root, "Theme.axaml");
        File.WriteAllText(entry, "<Styles " + Namespaces + "><Styles.Resources><ResourceDictionary>" + resources + "</ResourceDictionary></Styles.Resources></Styles>");
        return ThemeInventory.Build(new ThemeSource(entry, _root));
    }

    private void Write(string name, string resources)
    {
        File.WriteAllText(Path.Combine(_root, name + ".axaml"), "<ResourceDictionary " + Namespaces + ">" + resources + "</ResourceDictionary>");
    }
}
