using System.Collections.Immutable;
using Bennewitz.Ninja.CodeQuality.Rules;
using Microsoft.CodeAnalysis;

namespace CodeQuality.Tests.Rules;

/// <summary>
/// BNCQ3008 fires at the dispatch a test or a fixture ends on, in each form measured hanging the next
/// <c>[AvaloniaFact]</c>; and stays silent on each form measured leaving the session's thread, and in an assembly that
/// has no such test.
/// </summary>
public sealed class HeadlessThreadKeptTests
{
    private const string Usings = """
        using System;
        using System.Threading;
        using System.Threading.Tasks;
        using Avalonia.Headless;
        using Avalonia.Headless.XUnit;
        using Xunit;

        public static class Ui
        {
            public static readonly HeadlessUnitTestSession Session = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(Ui).Assembly);
        }

        """;

    /// <summary>A headless test, which blocks on a dispatch of its own. Not void, so that mutate, which reads test files by lines, does not take it for a test of this class.</summary>
    private const string Headless = """

        public sealed class Headless
        {
            [AvaloniaFact] public int Shows() => 1;
        }
        """;

    private static Task Run(string source, string headless = Headless) =>
        AvaloniaReferences.RunHeadless<HeadlessThreadKeptAnalyzer>(Usings + source + headless, AvaloniaReferences.HeadlessXUnit);

    /// <summary>One plain test, whose members are given, beside an <c>[AvaloniaFact]</c>.</summary>
    private static Task Test(string members) => Run("public sealed class Tests\n{\n" + members + "\n}\n");

    [Theory]
    [InlineData("[Fact] public async Task Shows() => await Ui.Session.{|BNCQ3008:Dispatch|}(() => { }, CancellationToken.None);")]
    [InlineData("[Fact] public Task Shows() => Ui.Session.{|BNCQ3008:Dispatch|}(() => { }, CancellationToken.None);")]
    [InlineData("[Fact] public async Task Shows() => await Ui.Session.{|BNCQ3008:Dispatch|}(() => { }, CancellationToken.None).ConfigureAwait(false);")]
    [InlineData("[Fact] public async Task Shows() => await ((Task)Ui.Session.{|BNCQ3008:Dispatch|}(() => { }, CancellationToken.None)).ConfigureAwait(ConfigureAwaitOptions.ForceYielding);")]
    [InlineData("[Fact] public async Task Shows() { int got = await Ui.Session.{|BNCQ3008:Dispatch|}(() => 3, CancellationToken.None); GC.KeepAlive(got); }")]
    [InlineData("[Fact] public async Task Shows() => await Ui.Session.{|BNCQ3008:Dispatch|}(async () => { await Task.Yield(); return 1; }, CancellationToken.None);")]
    [InlineData("[Fact] public async Task Shows() { Task run = Ui.Session.{|BNCQ3008:Dispatch|}(() => { }, CancellationToken.None); await run; }")]
    [InlineData("[Fact] public async Task Shows() { await Task.Yield(); await Ui.Session.{|BNCQ3008:Dispatch|}(() => { }, CancellationToken.None); }")]
    [InlineData("[Theory, InlineData(1)] public async Task Shows(int n) => await Ui.Session.{|BNCQ3008:Dispatch|}(() => n, CancellationToken.None);")]
    [InlineData("[Fact] public async Task Shows() => await Task.WhenAll(Ui.Session.{|BNCQ3008:Dispatch|}(() => { }, CancellationToken.None), Ui.Session.{|BNCQ3008:Dispatch|}(() => { }, CancellationToken.None));")]
    [InlineData("[Fact] public async Task Shows() => await Task.Run(() => Ui.Session.{|BNCQ3008:Dispatch|}(() => { }, CancellationToken.None));")]
    [InlineData("[Fact] public async Task Shows() => await Task.Run(async () => await Ui.Session.{|BNCQ3008:Dispatch|}(() => { }, CancellationToken.None));")]
    public async Task A_test_that_ends_on_a_dispatch_fires(string test) => await Test(test);

    /// <summary>Awaiting what has already finished goes straight on, on the same thread.</summary>
    [Theory]
    [InlineData("await Task.CompletedTask;")]
    [InlineData("await Task.FromResult(1);")]
    [InlineData("await Task.Delay(0);")]
    [InlineData("await default(ValueTask);")]
    public async Task A_finished_task_after_the_dispatch_leaves_no_thread(string after) =>
        await Test("[Fact] public async Task Shows() { await Ui.Session.{|BNCQ3008:Dispatch|}(() => { }, CancellationToken.None); " + after + " }");

    [Theory]
    [InlineData("{ await Ui.Session.Dispatch(() => { }, CancellationToken.None); await Task.Yield(); }")]
    [InlineData("{ await Ui.Session.Dispatch(() => { }, CancellationToken.None); await Task.Delay(20); }")]
    [InlineData("{ await Ui.Session.Dispatch(() => { }, CancellationToken.None); await Task.Run(() => Thread.Sleep(20)); }")]
    [InlineData("{ try { await Ui.Session.Dispatch(() => { }, CancellationToken.None); } finally { await Task.Yield(); } }")]
    [InlineData("{ Task run = Ui.Session.Dispatch(() => { }, CancellationToken.None); await Task.Delay(300); await run; }")]
    [InlineData("{ await Task.WhenAll(Ui.Session.Dispatch(() => { }, CancellationToken.None), Task.Delay(300)); }")]
    [InlineData("{ await using var held = new Held(); await Ui.Session.Dispatch(() => { }, CancellationToken.None); } private sealed class Held : IAsyncDisposable { public async ValueTask DisposeAsync() => await Task.Delay(1); }")]
    [InlineData("{ Func<Task> later = async () => await Ui.Session.Dispatch(() => { }, CancellationToken.None); GC.KeepAlive(later); await Task.Yield(); }")]
    public async Task A_test_that_leaves_the_thread_is_clean(string body) => await Test("[Fact] public async Task Shows() " + body);

    /// <summary>The finding is at the helper's dispatch, where one yield mends every test, and once however many tests call it.</summary>
    [Theory]
    [InlineData("public static async Task Show() => await Ui.Session.{|BNCQ3008:Dispatch|}(() => { }, CancellationToken.None);")]
    [InlineData("public static Task Show() => Ui.Session.{|BNCQ3008:Dispatch|}(() => { }, CancellationToken.None);")]
    [InlineData("public static Task Show() => Inner(1); private static async Task<T> Inner<T>(T value) => await Ui.Session.{|BNCQ3008:Dispatch|}(() => value, CancellationToken.None);")]
    [InlineData("public static async Task Show() { await Ui.Session.Dispatch(() => { }, CancellationToken.None); await Task.Yield(); }")]
    [InlineData("public static Task Show() => Never() ? Show() : Task.CompletedTask; private static bool Never() => false;")]
    public async Task A_helper_is_followed_to_its_dispatch(string helper) =>
        await Run("public static class Helpers\n{\n" + helper + """

            }

            public sealed class Tests
            {
                [Fact] public async Task Shows() => await Helpers.Show();

                [Fact] public Task ShowsAgain() => Helpers.Show();
            }
            """);

    /// <summary>A helper's dispatch is no finding where every test that calls it leaves the thread itself, or none does.</summary>
    [Fact]
    public async Task A_helper_nothing_ends_in_is_clean() =>
        await Run("""
            public static class Helpers
            {
                public static Task Show() => Ui.Session.Dispatch(() => { }, CancellationToken.None);

                public static Task Unused() => Ui.Session.Dispatch(() => { }, CancellationToken.None);
            }

            public sealed class Tests
            {
                [Fact] public async Task Shows() { await Helpers.Show(); await Task.Yield(); }
            }
            """);

    /// <summary>xUnit starts the first test where the fixture's set-up ended, and goes on where its tear-down did.</summary>
    [Fact]
    public async Task A_fixture_that_ends_on_a_dispatch_fires() =>
        await Run("""
            public sealed class Warm : IAsyncLifetime
            {
                public async ValueTask InitializeAsync() => await Ui.Session.{|BNCQ3008:Dispatch|}(() => { }, CancellationToken.None);

                public ValueTask DisposeAsync() => new ValueTask(Ui.Session.{|BNCQ3008:Dispatch|}(() => { }, CancellationToken.None));

                public async Task ResetAsync() => await Ui.Session.Dispatch(() => { }, CancellationToken.None);
            }
            """);

    /// <summary>With no headless test in the assembly, nothing blocks on the session: no finding.</summary>
    [Fact]
    public async Task An_assembly_with_no_headless_test_is_clean() =>
        await Run("""
            public sealed class Tests
            {
                [Fact] public async Task Shows() => await Ui.Session.Dispatch(() => { }, CancellationToken.None);
            }
            """, headless: "");

    /// <summary>What an <c>[AvaloniaFact]</c> awaits runs inside its own dispatch, on a thread it is not leaving.</summary>
    [Fact]
    public async Task A_headless_tests_own_awaits_are_not_read() =>
        await Test("[AvaloniaTheory, InlineData(1)] public async Task Shows(int n) => await Ui.Session.Dispatch(() => n, CancellationToken.None);");

    /// <summary>xUnit and Avalonia.Headless referenced, and not what joins them: no test can be a headless one.</summary>
    [Fact]
    public async Task Without_the_xUnit_integration_the_rule_registers_nothing()
    {
        const string Source = "public sealed class Tests { }";
        ImmutableArray<MetadataReference> references = await AvaloniaReferences.HeadlessXUnitReferences();
        ImmutableArray<MetadataReference> without = references.RemoveAll(reference => Path.GetFileName(reference.Display) == "Avalonia.Headless.XUnit.dll");
        Assert.Equal(references.Length - 1, without.Length);

        Plain.Run inert = await Plain.Analyze(new HeadlessThreadKeptAnalyzer(), Source, without);
        Plain.Run control = await Plain.Analyze(new HeadlessThreadKeptAnalyzer(), Source, references);

        Assert.Equal(0, inert.Registrations);
        Assert.True(control.Registrations > 0, "In scope, the rule registered nothing, so a zero proves nothing.");
    }
}
