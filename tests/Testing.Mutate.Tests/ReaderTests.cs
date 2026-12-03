namespace Testing.Mutate.Tests;

/// <summary>
/// The reader of a set's test files takes a test in every form xUnit runs, and ends each body where it ends
/// (plans/00016). Read off the judgement of recorded kills, which names every test the reader declared and runs
/// nothing.
/// </summary>
/// <remarks>
/// ⛔ Each side gets a test of its own: a reader that widened too far declares tests that never fail, and reads as
/// well under a count as one that is right.
/// </remarks>
public sealed class ReaderTests
{
    private const string Set = "tests/Testing.Mutate.Tests/fixtures/set-forms.json";

    private const string NoKills = "tests/Testing.Mutate.Tests/fixtures/kills-none-of-the-forms.json";

    [Fact]
    public void Each_form_xUnit_runs_is_read_as_a_test()
    {
        (int exitCode, string output) = Tool.Run(RepoPaths.Root, ["--set", Set, "--kills", NoKills]);

        // Killed by none, so the judgement fails, and lists every test the reader saw.
        Assert.True(exitCode == 1, output);
        Assert.Equal(
            [
                "A_block_after_an_expression_body",
                "A_static_fact",
                "A_static_theory_that_awaits",
                "A_value_task_that_awaits",
                "An_expression_bodied_task",
                "An_expression_body_over_two_lines",
                "The_last_test_ends_at_the_class",
            ],
            Declared(output));
    }

    [Fact]
    public void A_method_of_those_forms_that_is_no_test_is_not_read()
    {
        (int exitCode, string output) = Tool.Run(RepoPaths.Root, ["--set", Set, "--kills", NoKills]);

        // One returning int under [Fact], which xUnit does not run, and two with no test attribute.
        Assert.True(exitCode == 1, output);
        Assert.DoesNotContain(Declared(output), name => name.StartsWith("Not_a_test", StringComparison.Ordinal));
        Assert.NotEmpty(Declared(output));
    }

    [Fact]
    public void A_marker_after_an_expression_bodied_test_is_credited_to_the_test_whose_body_holds_it()
    {
        (int exitCode, string output) = Tool.Run(RepoPaths.Root, ["--set", Set, "--kills", NoKills]);

        // An expression body has no closing brace of its own; read to the next one at its indentation, it would run on
        // into the test after it and take that test's marker.
        Assert.True(exitCode == 1, output);
        Assert.Equal(
            ["A_block_after_an_expression_body, inert at Fixture.Package 1.0.0"],
            Listed(output, "declared tests excused, marked inert at a pin the set's pins still hold and killed by none:"));
        Assert.Contains("An_expression_bodied_task", Listed(output, "declared tests no mutation killed:"));
    }

    [Fact]
    public void A_set_whose_killer_is_written_public_Task_is_accepted()
    {
        (int exitCode, string output) = Tool.Run(RepoPaths.Root, ["--set", Set, "--check"]);

        // Refused before plans/00016: "names a killer the set's test files do not declare".
        Assert.True(exitCode == 0, output);
        Assert.Contains("2 mutation(s) over 7 declared test(s) (1 marked inert), 0 fault(s)", output, StringComparison.Ordinal);
    }

    /// <summary>Every test the judgement names, killed by none or excused, by name alone and in ordinal order.</summary>
    private static List<string> Declared(string output) =>
        [.. Listed(output, "declared tests no mutation killed:")
            .Concat(Listed(output, "declared tests excused, marked inert at a pin the set's pins still hold and killed by none:"))
            .Select(entry => entry.Split(',')[0])
            .Where(name => name != "(none)")
            .Order(StringComparer.Ordinal)];

    /// <summary>The entries listed under <paramref name="heading"/>, one to an indented line.</summary>
    private static List<string> Listed(string output, string heading)
    {
        string[] lines = output.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        int at = Array.IndexOf(lines, heading);
        return at < 0 ? [] : [.. lines.Skip(at + 1).TakeWhile(l => l.StartsWith("  ", StringComparison.Ordinal)).Select(l => l.Trim())];
    }
}
