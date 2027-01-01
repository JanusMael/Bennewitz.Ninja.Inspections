using System.Text.RegularExpressions;

namespace XamlQuality.Tests.Packaging;

/// <summary>
/// Guards the Avalonia gotchas as <c>plans/00020</c> divided them: <c>docs/avalonia-gotchas.md</c> is a table, and
/// each file it names holds the entries.
/// </summary>
/// <remarks>
/// ⚠ <b>The <c>lessons</c> skill checks the same where it is installed, and CI cannot run it.</b> Eighteen links in the
/// undivided document were dead for two months. What no test reads is whether a row's words lead to what its file holds.
/// </remarks>
public sealed partial class GotchasTableTests
{
    /// <summary>
    /// The headings that pages outside this repository link to on the table's page: CodeQuality's released READMEs, which
    /// cannot change, and ClaudeForge's <c>AGENTS.md</c>. Each keeps its address in the row of the file that holds it.
    /// </summary>
    public static readonly TheoryData<string> KeptAddresses =
    [
        "a-constructor-that-calls-avaloniaxamlloaderloadthis-leaves-every-xname-field-null",
        "a-headless-test-that-blocks-on-headlessunittestsessiondispatch-can-hang-the-run-depending-on-test-order",
        "a-wheel-turn-bubbles-through-an-ilogicalscrollable-panel-only-over-its-own-content-and-never-over-the-scroll-bars",
        "a-windows-bounds-read-as-it-closes-are-the-maximised-ones-and-in-closed-its-position-is-gone",
        "headlessunittestsessiondispatchasync----passes-whatever-its-body-does",
        "one-throw-from-a-dispatchertimers-tick-stops-the-timer-for-good-while-isenabled-reads-true-and-dispatcherunhandledexception-never-hears-of-it",
        "under-headless-pertest-isolation-a-thread-that-reads-dispatcheruithread-as-a-dispatch-starts-takes-the-ui-thread-and-the-dispatch-fails-in-verifyaccess",
        "windowstate-changes-after-a-windows-bounds-on-win32-and-can-change-before-them-on-x11-so-the-last-bounds-seen-while-normal-saves-the-maximised-ones",
        "maxheight-on-what-a-template-shows-cuts-it-off-and-the-pages-scroller-cannot-reach-the-rest",
        "a-brush-a-converter-looked-up-does-not-follow-the-theme",
    ];

    [Fact]
    public void Every_file_has_one_row_and_every_row_a_file_that_holds_entries()
    {
        string[] rows = [.. Lines(PagePath).Select(line => Row().Match(line)).Where(row => row.Success).Select(row => row.Groups["file"].Value)];
        string[] files = [.. EntryFiles().Select(file => Path.GetFileName(file))];

        Assert.Equal(files.Order(StringComparer.Ordinal), rows.Order(StringComparer.Ordinal));
        Assert.All(EntryFiles(), file => Assert.Contains(Lines(file), IsEntry));
    }

    [Fact]
    public void The_page_holds_no_entry() =>
        // Every line, a code block's included: the page tells its reader to search for exactly this.
        Assert.DoesNotContain(File.ReadLines(PagePath), IsEntry);

    [Theory]
    [MemberData(nameof(KeptAddresses))]
    public void An_address_pages_elsewhere_link_to_is_in_the_row_of_the_file_that_holds_the_entry(string address)
    {
        string line = Assert.Single(Lines(PagePath), line => line.Contains($"<a id=\"{address}\"></a>", StringComparison.Ordinal));

        Match row = Row().Match(line);
        Assert.True(row.Success, $"The address {address} is outside the table's rows.");
        Assert.Contains(address, Addresses(Path.Combine(FolderPath, row.Groups["file"].Value)));
    }

    [Fact]
    public void Every_relative_link_leads_to_a_file_and_a_heading_that_exist()
    {
        string[] documents =
            [PagePath, .. EntryFiles(), Path.Combine(DocsPath, "ai-drivable-ui.md"), Path.Combine(DocsPath, "exception-resilience.md")];
        int inspected = 0;
        List<string> dead = [];

        foreach (string document in documents)
        {
            foreach (string line in Lines(document))
            {
                foreach (Match link in Link().Matches(CodeSpan().Replace(line, "code")))
                {
                    string[] target = link.Groups["target"].Value.Split('#', 2);
                    if (target[0].Contains(':', StringComparison.Ordinal))
                    {
                        continue; // a URL, which no checkout can answer for
                    }

                    inspected++;
                    string path = target[0].Length == 0 ? document : Path.GetFullPath(Path.Combine(Path.GetDirectoryName(document)!, target[0]));
                    bool leads = target.Length == 1
                        ? File.Exists(path) || Directory.Exists(path)
                        : File.Exists(path) && Addresses(path).Contains(target[1]);
                    if (!leads)
                    {
                        dead.Add($"{Path.GetRelativePath(DocsPath, document)}: {link.Groups["target"].Value}");
                    }
                }
            }
        }

        Assert.True(inspected > 0, "No relative link was found, so nothing was checked.");
        Assert.True(dead.Count == 0, "These links lead nowhere:\n" + string.Join('\n', dead));
    }

    private static string DocsPath => Path.Combine(RepoRoot(), "docs");

    private static string PagePath => Path.Combine(DocsPath, "avalonia-gotchas.md");

    private static string FolderPath => Path.Combine(DocsPath, "avalonia-gotchas");

    private static string[] EntryFiles() => Directory.GetFiles(FolderPath, "*.md");

    private static bool IsEntry(string line) => line.StartsWith("### ", StringComparison.Ordinal);

    /// <summary>A document's lines outside its code blocks, where a <c>#</c> starts no heading and a bracket no link.</summary>
    private static IEnumerable<string> Lines(string path)
    {
        bool code = false;
        foreach (string line in File.ReadLines(path))
        {
            if (line.TrimStart().StartsWith("```", StringComparison.Ordinal))
            {
                code = !code;
            }
            else if (!code)
            {
                yield return line;
            }
        }
    }

    /// <summary>What a link can name after its <c>#</c>: each heading's address as GitHub makes it, and each <c>a id</c>.</summary>
    private static HashSet<string> Addresses(string path)
    {
        HashSet<string> addresses = new(StringComparer.Ordinal);
        foreach (string line in Lines(path))
        {
            if (Heading().Match(line) is { Success: true } heading)
            {
                string text = LinkedText().Replace(heading.Groups["text"].Value, "${text}");
                string address = NotInAnAddress().Replace(text.ToLowerInvariant(), "").Replace(' ', '-');
                string unique = address;
                for (int again = 1; !addresses.Add(unique); again++)
                {
                    unique = $"{address}-{again}";
                }
            }

            addresses.UnionWith(Anchor().Matches(line).Select(anchor => anchor.Groups["id"].Value));
        }

        return addresses;
    }

    [GeneratedRegex(@"^\| .*?\[(?<file>[\w-]+\.md)\]\(avalonia-gotchas/\k<file>\) \| ")]
    private static partial Regex Row();

    [GeneratedRegex(@"\]\((?<target>[^)\s]+)\)")]
    private static partial Regex Link();

    [GeneratedRegex(@"(`+)(?!`).+?(?<!`)\1(?!`)")]
    private static partial Regex CodeSpan();

    [GeneratedRegex(@"^#{1,6} (?<text>.+?)\s*$")]
    private static partial Regex Heading();

    [GeneratedRegex(@"\[(?<text>[^\]]*)\]\([^)]*\)")]
    private static partial Regex LinkedText();

    [GeneratedRegex(@"[^\p{L}\p{M}\p{N}_\- ]")]
    private static partial Regex NotInAnAddress();

    [GeneratedRegex(@"<a id=""(?<id>[^""]+)""")]
    private static partial Regex Anchor();

    private static string RepoRoot()
    {
        for (DirectoryInfo? directory = new(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "Inspections.slnx")))
            {
                return directory.FullName;
            }
        }

        throw new InvalidOperationException("Inspections.slnx is in no folder above the test's output.");
    }
}
