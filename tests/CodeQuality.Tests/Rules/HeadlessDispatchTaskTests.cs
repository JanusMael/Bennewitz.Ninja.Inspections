using Bennewitz.Ninja.CodeQuality.Rules;
using Microsoft.CodeAnalysis;

namespace CodeQuality.Tests.Rules;

/// <summary>
/// BNCQ3011 fires on a <c>HeadlessUnitTestSession.Dispatch</c> whose body's task nobody awaits, whatever gives it the
/// task, and stays silent where the body returns a value, where its task is taken, and on any other <c>Dispatch</c>.
/// </summary>
public sealed class HeadlessDispatchTaskTests
{
    private const string Usings = """
        using System;
        using System.Threading;
        using System.Threading.Tasks;
        using Avalonia.Headless;

        """;

    private static Task Run(string members) => AvaloniaReferences.RunHeadless<HeadlessDispatchTaskAnalyzer>(Usings + $$"""
        public sealed class Tests
        {
            private static readonly HeadlessUnitTestSession Session = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(Tests).Assembly);

            private static Task Work() => Task.CompletedTask;

        {{members}}
        }
        """);

    /// <summary>The measured forms: an async lambda with no value, awaited or returned.</summary>
    [Fact]
    public async Task An_async_lambda_that_returns_nothing_fires() =>
        await Run("""
                public async Task Awaited() => await Session.{|BNCQ3011:Dispatch|}(async () => { await Work(); }, CancellationToken.None);

                public Task Returned() => Session.{|BNCQ3011:Dispatch|}(async () => await Work(), CancellationToken.None);

                public async Task Configured()
                {
                    await Session.{|BNCQ3011:Dispatch|}(async () => { await Work(); }, CancellationToken.None).ConfigureAwait(false);
                    _ = await Session.{|BNCQ3011:Dispatch|}(async () => { await Work(); }, CancellationToken.None);
                }

                public void Blocked() => Session.{|BNCQ3011:Dispatch|}(async () => { await Work(); }, CancellationToken.None).GetAwaiter().GetResult();
            """);

    /// <summary>A method group, a function handed in, and a lambda that is not async and returns a task, bind the same overload.</summary>
    [Fact]
    public async Task Whatever_returns_a_task_with_no_value_fires() =>
        await Run("""
                public Task Group() => Session.{|BNCQ3011:Dispatch|}(Work, CancellationToken.None);

                public Task Handed(Func<Task> body) => Session.{|BNCQ3011:Dispatch|}(body, CancellationToken.None);

                public Task Plain() => Session.{|BNCQ3011:Dispatch|}(() => Work(), CancellationToken.None);

                public Task Value() => Session.{|BNCQ3011:Dispatch|}(() => new ValueTask(Work()), CancellationToken.None);

                public Task ValueOf() => Session.{|BNCQ3011:Dispatch|}(() => new ValueTask<int>(1), CancellationToken.None);
            """);

    /// <summary>The mend, a value returned; an action; and a body that returns a value and no task.</summary>
    [Fact]
    public async Task A_body_that_returns_a_value_or_is_an_action_is_silent() =>
        await Run("""
                public async Task Mended() => await Session.Dispatch(async () => { await Work(); return true; }, CancellationToken.None);

                public Task Handed(Func<Task<int>> body) => Session.Dispatch(body, CancellationToken.None);

                public Task Action() => Session.Dispatch(() => { }, CancellationToken.None);

                public async Task<int> Number() => await Session.Dispatch(() => 1, CancellationToken.None);
            """);

    /// <summary>
    /// A lambda that is not async and returns only tasks that are over throws as the session runs it, which the dispatch
    /// hears: the helper many projects wrap an <c>Action</c> in.
    /// </summary>
    [Fact]
    public async Task A_body_that_is_over_when_it_returns_is_silent() =>
        await Run("""
                public static void OnUi(Action body) =>
                    Session.Dispatch(() =>
                    {
                        Func<Task> aside = () => Work();
                        body();
                        if (aside is null) { return Task.FromResult(1); }
                        return Task.CompletedTask;
                    }, CancellationToken.None).GetAwaiter().GetResult();

                public Task Value() => Session.Dispatch(() => default(ValueTask), CancellationToken.None);
            """);

    /// <summary>One return that is not over is enough, and so is an async lambda, whose throw goes into its task wherever it is.</summary>
    [Fact]
    public async Task A_body_that_may_still_run_when_it_returns_fires() =>
        await Run("""
                public Task Either(bool now) => Session.{|BNCQ3011:Dispatch|}(() =>
                {
                    if (now) { return Task.CompletedTask; }
                    return Work();
                }, CancellationToken.None);

            #pragma warning disable CS1998
                public Task Async(Action body) => Session.{|BNCQ3011:Dispatch|}(async () => { body(); return; }, CancellationToken.None);
            #pragma warning restore CS1998
            """);

    /// <summary>Where the body's own task is taken, what it throws is heard.</summary>
    [Fact]
    public async Task A_body_whose_task_is_taken_is_silent() =>
        await Run("""
                public Task Unwrapped() => Session.Dispatch(async () => { await Work(); }, CancellationToken.None).Unwrap();

                public async Task Twice()
                {
                    await await Session.Dispatch(async () => { await Work(); }, CancellationToken.None);
                    Task body = await Session.Dispatch(async () => { await Work(); }, CancellationToken.None).ConfigureAwait(false);
                    await body;
                    Session.Dispatch(() => Work(), CancellationToken.None).GetAwaiter().GetResult().Wait();
                    Session.Dispatch(() => Work(), CancellationToken.None).Result.Wait();
                }
            """);

    /// <summary>A project's own wrapper of the same name, which may await its body, is not Avalonia's.</summary>
    [Fact]
    public async Task Another_types_Dispatch_is_silent() =>
        await Run("""
                private static Task Dispatch(Func<Task> body) => body();

                private static async Task<T> Dispatch<T>(Func<T> body) { await Task.Yield(); return body(); }

                public Task Wrapped() => Dispatch(async () => { await Work(); });

                public Task Generic() => Dispatch<Task>(async () => { await Work(); });
            """);

    private const string Lost = """
        using System.Threading;
        using System.Threading.Tasks;
        using Avalonia.Headless;

        public static class Loses
        {
            public static Task Now(HeadlessUnitTestSession session) => session.Dispatch(async () => { await Task.Yield(); }, CancellationToken.None);
        }
        """;

    /// <summary>On by default, as a warning, by the developer's decision of 2026-12-27.</summary>
    [Fact]
    public async Task By_default_it_is_a_warning_that_names_the_mend()
    {
        Plain.Run run = await Plain.Analyze(new HeadlessDispatchTaskAnalyzer(), Lost, await AvaloniaReferences.HeadlessReferences());

        Assert.Empty(run.Errors);
        Diagnostic finding = Assert.Single(run.Diagnostics);
        Assert.Equal(HeadlessDispatchTaskAnalyzer.Id, finding.Id);
        Assert.Equal(DiagnosticSeverity.Warning, finding.Severity);
        Assert.Contains("Return a value from the body", finding.GetMessage(), StringComparison.Ordinal);
    }

    /// <summary>Where the compilation cannot name the headless session, nothing is registered, Avalonia itself referenced or not.</summary>
    [Fact]
    public async Task Without_Avalonia_Headless_the_rule_registers_nothing()
    {
        Plain.Run inert = await Plain.Analyze(new HeadlessDispatchTaskAnalyzer(), Lost, await AvaloniaReferences.References());
        Plain.Run control = await Plain.Analyze(new HeadlessDispatchTaskAnalyzer(), Lost, await AvaloniaReferences.HeadlessReferences());

        Assert.Equal(0, inert.Registrations);
        Assert.True(control.Registrations > 0, "In scope, the rule registered nothing, so a zero proves nothing.");
        Assert.Single(control.Diagnostics);
    }
}
