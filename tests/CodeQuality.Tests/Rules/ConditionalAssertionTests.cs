using System.Collections.Immutable;
using Bennewitz.Ninja.CodeQuality.Rules;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Testing;

namespace CodeQuality.Tests.Rules;

/// <summary>
/// BNCQ1020 fires on a <c>Should()</c> that a <c>?.</c> before it can skip, and stays silent where the chain ends before
/// the assertion, where the value was asserted not null first, and where the <c>?.</c> is not on the assertion's chain.
/// </summary>
public sealed class ConditionalAssertionTests
{
    private static readonly ReferenceAssemblies Awesome =
        ReferenceAssemblies.Net.Net80.AddPackages([new PackageIdentity("AwesomeAssertions", "9.6.0")]);

    private static readonly ReferenceAssemblies Fluent =
        ReferenceAssemblies.Net.Net80.AddPackages([new PackageIdentity("FluentAssertions", "6.12.2")]);

    private const string Types = """

        public sealed class Line
        {
            public string? Text { get; set; }
            public Line? Next { get; set; }
            public Line[] All { get; set; } = [];
            public Line? Find(string name) => Next;
        }

        public static class Assert
        {
            public static void NotNull(object? value) { }
            public static void IsNotNull(object? value) { }
            public static void Null(object? value) { }
        }
        """;

    private static Task Run(string body, ReferenceAssemblies? assemblies = null, string library = "AwesomeAssertions") =>
        new RuleTest<ConditionalAssertionAnalyzer>($$"""
            #nullable enable
            using System;
            using System.Linq;
            using {{library}};

            public sealed class Tests
            {
                public void Checks(Line? line, Line sure, Line?[] lines)
                {
            {{body}}
                }
            }
            """ + Types)
        { ReferenceAssemblies = assemblies ?? Awesome }.Run();

    /// <summary>The shapes real tests have: a property, a call before the assertion, the value itself, a chain over several lines, an index.</summary>
    [Fact]
    public async Task An_assertion_a_null_skips_fires() =>
        await Run("""
                    line?.Text.{|BNCQ1020:Should|}().Be("a");
                    line?.Text!.Trim().{|BNCQ1020:Should|}().Be("a", "it was trimmed");
                    line?.{|BNCQ1020:Should|}().NotBeNull();
                    lines.FirstOrDefault()
                        ?.Text
                        .{|BNCQ1020:Should|}()
                        .Be("a");
                    line?.All[0].Text.{|BNCQ1020:Should|}().Be("a");
                    Action check = () => line?.Text.{|BNCQ1020:Should|}().Be("a");
            """);

    /// <summary>One finding for a chain with two steps, and FluentAssertions as well as AwesomeAssertions.</summary>
    [Fact]
    public async Task A_chain_with_two_steps_fires_once() =>
        await Run("line?.Next?.Text.{|BNCQ1020:Should|}().Be(\"a\");", Fluent, "FluentAssertions");

    /// <summary>The mend, a parenthesis that ends the chain; a value given to a local first; and no <c>?.</c> at all.</summary>
    [Fact]
    public async Task A_chain_that_ends_before_the_assertion_is_silent() =>
        await Run("""
                    (line?.Text).Should().Be("a");
                    string? text = line?.Text;
                    text.Should().Be("a");
                    sure.Text.Should().Be("a");
            """);

    /// <summary>Where the value was asserted not null first, the test fails there.</summary>
    [Theory]
    [InlineData("line.Should().NotBeNull(); line?.Text.Should().Be(\"a\");")]
    [InlineData("line.Should().NotBeNull(\"it is there\").And.BeOfType<Line>(); line?.Text.Should().Be(\"a\");")]
    [InlineData("Assert.NotNull(line); line?.Text.Should().Be(\"a\");")]
    [InlineData("Assert.IsNotNull(line); if (sure.All.Length > 0) { line?.Text.Should().Be(\"a\"); }")]
    [InlineData("line.Should().NotBeNull(); line!.Next.Should().NotBeNull(); line?.Next?.Text.Should().Be(\"a\");")]
    [InlineData("sure.Find(\"x\").Should().NotBeNull(); sure.Find( \"x\" )?.Text.Should().Be(\"a\");")]
    [InlineData("line.Should().NotBeNull(); line?.Next.Should().NotBeNull(); line?.Next?.Text.Should().Be(\"a\");")]
    public async Task A_value_asserted_not_null_first_is_silent(string body) => await Run(body);

    /// <summary>An assertion of another value, of something else, after the chain, in a branch beside it, or of one step of two, answers nothing.</summary>
    [Theory]
    [InlineData("sure.Should().NotBeNull(); line?.Text.{|BNCQ1020:Should|}().Be(\"a\");")]
    [InlineData("line.Should().BeNull(); line?.Text.{|BNCQ1020:Should|}().Be(\"a\");")]
    [InlineData("Assert.Null(line); line?.Text.{|BNCQ1020:Should|}().Be(\"a\");")]
    [InlineData("line?.Text.{|BNCQ1020:Should|}().Be(\"a\"); line.Should().NotBeNull();")]
    [InlineData("if (sure.All.Length > 0) { line.Should().NotBeNull(); } line?.Text.{|BNCQ1020:Should|}().Be(\"a\");")]
    [InlineData("line.Should().NotBeNull(); line?.Next?.Text.{|BNCQ1020:Should|}().Be(\"a\");")]
    [InlineData("line?.{|BNCQ1020:Should|}().NotBeNull(); line?.Text.{|BNCQ1020:Should|}().Be(\"a\");")]
    [InlineData("line?.Next.{|BNCQ1020:Should|}().NotBeNull(); line?.Next?.Text.{|BNCQ1020:Should|}().Be(\"a\");")]
    [InlineData("sure.Find(\"y\").Should().NotBeNull(); sure.Find(\"x\")?.Text.{|BNCQ1020:Should|}().Be(\"a\");")]
    public async Task Another_assertion_does_not_answer_for_it(string body) => await Run(body);

    /// <summary>An assertion a null passes says the same in parentheses, unless another follows it.</summary>
    [Fact]
    public async Task An_assertion_a_null_passes_is_silent_unless_another_follows() =>
        await Run("""
                    line?.Should().BeNull();
                    line?.Text.Should().BeNullOrEmpty();
                    line?.Text.Should().BeNullOrWhiteSpace("it was cleared");
                    line?.Text.Should().NotBe("a");
                    line?.Text.{|BNCQ1020:Should|}().NotBe("a").And.EndWith("b");
                    line?.Text.{|BNCQ1020:Should|}().NotBeNull();
            """);

    /// <summary>An assertion in a lambda or an argument of the chain, a chain with none, and a <c>?.</c> after the assertion.</summary>
    [Fact]
    public async Task An_assertion_off_the_chain_is_silent() =>
        await Run("""
                    line?.All.ToList().ForEach(one => one.Text.Should().Be("a"));
                    line?.Text?.Trim();
                    sure.Text.Should().Be(line?.Text);
                    sure.Should().BeOfType<Line>().Which.Next?.Find("a");
            """);

    private const string Skipped = """
        using AwesomeAssertions;

        public static class Skips
        {
            public static void Check(string? text) => text?.Trim().Should().Be("a");
        }
        """;

    /// <summary>On by default, as a warning that names the value, by the developer's decision of 2026-12-27.</summary>
    [Fact]
    public async Task By_default_it_is_a_warning_that_names_the_value()
    {
        Plain.Run run = await Plain.Analyze(new ConditionalAssertionAnalyzer(), Skipped, await References());

        Assert.Empty(run.Errors);
        Diagnostic finding = Assert.Single(run.Diagnostics);
        Assert.Equal(ConditionalAssertionAnalyzer.Id, finding.Id);
        Assert.Equal(DiagnosticSeverity.Warning, finding.Severity);
        Assert.StartsWith("Where 'text' is null", finding.GetMessage(), StringComparison.Ordinal);
    }

    /// <summary>With two steps the message names the one nothing asserted, whole.</summary>
    [Fact]
    public async Task The_message_names_the_step_nothing_asserted()
    {
        const string source = """
            using AwesomeAssertions;

            public static class Skips
            {
                public static void Check(System.Exception? error)
                {
                    error.Should().NotBeNull();
                    error?.InnerException?.Message.Should().Be("a");
                }
            }
            """;
        Plain.Run run = await Plain.Analyze(new ConditionalAssertionAnalyzer(), source, await References());

        Assert.StartsWith("Where 'error.InnerException' is null", Assert.Single(run.Diagnostics).GetMessage(), StringComparison.Ordinal);
    }

    /// <summary>Where neither library is referenced, nothing is registered.</summary>
    [Fact]
    public async Task Without_an_assertion_library_the_rule_registers_nothing()
    {
        Plain.Run inert = await Plain.Analyze(new ConditionalAssertionAnalyzer(), Skipped, await Plain.Net80());
        Plain.Run control = await Plain.Analyze(new ConditionalAssertionAnalyzer(), Skipped, await References());

        Assert.Equal(0, inert.Registrations);
        Assert.True(control.Registrations > 0, "In scope, the rule registered nothing, so a zero proves nothing.");
    }

    private static Task<ImmutableArray<MetadataReference>> References() =>
        Awesome.ResolveAsync(LanguageNames.CSharp, TestContext.Current.CancellationToken);
}
