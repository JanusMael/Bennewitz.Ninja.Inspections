using Bennewitz.Ninja.CodeQuality.Rules;
using Microsoft.CodeAnalysis;

namespace CodeQuality.Tests.Rules;

/// <summary>
/// BNCQ3005 fires where a null test of <c>Application.Current</c> chooses between running work inline and posting it
/// to a dispatcher, in each spelling the rule reads, and stays silent on a null test that chooses no thread.
/// </summary>
public sealed class AppPresenceDispatchTests
{
    private static Task Run(string source) => AvaloniaReferences.Run<AppPresenceDispatchAnalyzer>(source);

    /// <summary>The measured case, written here in this repository's own names: inline with no application or on the UI thread, posted otherwise.</summary>
    [Fact]
    public async Task The_measured_branch_fires() =>
        await Run("""
            using Avalonia;
            using Avalonia.Threading;

            public sealed class Settings
            {
                public bool Dirty { get; private set; }

                public void OnChanged()
                {
                    if ({|BNCQ3005:Application.Current|} is null || Dispatcher.UIThread.CheckAccess())
                    {
                        Dirty = true;
                    }
                    else
                    {
                        Dispatcher.UIThread.Post(() => Dirty = true);
                    }
                }
            }
            """);

    /// <summary>Every null test the rule reads, in an <c>if</c> with an <c>else</c> and in a conditional expression, against each dispatcher call.</summary>
    [Fact]
    public async Task Every_null_test_and_every_dispatcher_call_fires() =>
        await Run("""
            using System.Threading.Tasks;
            using Avalonia;
            using Avalonia.Threading;

            public sealed class Choices
            {
                private int count;

                private void Work() => count++;

                public void IsNotNull()
                {
                    if ({|BNCQ3005:Application.Current|} is not null) Dispatcher.UIThread.Post(Work); else Work();
                }

                public void EqualsNull()
                {
                    if ({|BNCQ3005:Application.Current|} == null) Work(); else Dispatcher.UIThread.Invoke(Work);
                }

                public void NotEqualsNull()
                {
                    if (null != {|BNCQ3005:Application.Current|}) Dispatcher.UIThread.RunJobs(); else Work();
                }

                public void Recursive()
                {
                    if ({|BNCQ3005:Application.Current|} is { } app && !Dispatcher.UIThread.CheckAccess()) Dispatcher.UIThread.Post(Work); else Work();
                }

                public void NotRecursive()
                {
                    if (!({|BNCQ3005:Application.Current|} is not { })) Dispatcher.UIThread.Post(Work); else Work();
                }

                public Task Ternary() =>
                    {|BNCQ3005:Application.Current|} is null ? Task.Run(Work) : Dispatcher.UIThread.InvokeAsync(Work).GetTask();

                public void ThroughTheInterface(IDispatcher dispatcher)
                {
                    if ({|BNCQ3005:Application.Current|} is null) Work(); else dispatcher.Post(Work);
                }
            }
            """);

    /// <summary>
    /// A null test that chooses no thread: a null-guarded read, a pattern variable guarding its use, an <c>if</c>
    /// with no <c>else</c>, two arms that both post or neither, a choice made by the thread alone, another
    /// property's null test, and a <c>Post</c> on a type that is no dispatcher.
    /// </summary>
    [Fact]
    public async Task A_null_test_that_chooses_no_thread_stays_silent() =>
        await Run("""
            using Avalonia;
            using Avalonia.Media;
            using Avalonia.Threading;

            public sealed class Fine
            {
                private int count;

                private void Work() => count++;

                public object? Guarded() => Application.Current?.PlatformSettings;

                public bool Themed(out object? value)
                {
                    value = null;
                    if (Application.Current is { } app)
                    {
                        return app.Resources.TryGetResource("key", null, out value);
                    }

                    return false;
                }

                public void NoElse()
                {
                    if (Application.Current is null)
                    {
                        Work();
                        return;
                    }

                    Dispatcher.UIThread.Post(Work);
                }

                public void BothPost()
                {
                    if (Application.Current is null) Dispatcher.UIThread.Post(Work); else Dispatcher.UIThread.Post(Work, DispatcherPriority.Background);
                }

                public void NeitherPosts()
                {
                    if (Application.Current is null) Work(); else count--;
                }

                public void ByTheThread()
                {
                    if (Dispatcher.UIThread.CheckAccess()) Work(); else Dispatcher.UIThread.Post(Work);
                }

                public IBrush? Brush { get; set; }

                public void AnotherValue()
                {
                    if (Brush is null) Work(); else Dispatcher.UIThread.Post(Work);
                }

                public void AnotherPost()
                {
                    if (Application.Current is null) Work(); else new Queue().Post(Work);
                }

                private sealed class Queue
                {
                    public void Post(System.Action action) => action();
                }
            }
            """);

    [Fact]
    public async Task A_suppressed_finding_stays_silent() =>
        await Run("""
            using Avalonia;
            using Avalonia.Threading;

            public sealed class Suppressed
            {
                private int count;

                public void OnChanged()
                {
            #pragma warning disable BNCQ3005 // This runs only in the desktop app, whose loop outlives every caller.
                    if (Application.Current is null) count++; else Dispatcher.UIThread.Post(() => count++);
            #pragma warning restore BNCQ3005
                }
            }
            """);

    [Fact]
    public async Task Generated_code_is_not_analyzed() =>
        await Run("""
            // <auto-generated/>
            using Avalonia;
            using Avalonia.Threading;

            public sealed class Generated
            {
                private int count;

                public void OnChanged()
                {
                    if (Application.Current is null) count++; else Dispatcher.UIThread.Post(() => count++);
                }
            }
            """);

    private const string Choosing = """
        using Avalonia;
        using Avalonia.Threading;

        public sealed class Choosing
        {
            private int count;

            public void OnChanged()
            {
                if (Application.Current is null) count++; else Dispatcher.UIThread.Post(() => count++);
            }
        }
        """;

    /// <summary>On by default, as a warning, by plans/00015 decision 1.</summary>
    [Fact]
    public async Task By_default_a_choice_by_the_applications_presence_is_a_warning()
    {
        Plain.Run run = await Plain.Analyze(new AppPresenceDispatchAnalyzer(), Choosing, await AvaloniaReferences.References());

        Assert.Empty(run.Errors);
        Diagnostic finding = Assert.Single(run.Diagnostics);
        Assert.Equal(AppPresenceDispatchAnalyzer.Id, finding.Id);
        Assert.Equal(DiagnosticSeverity.Warning, finding.Severity);
    }

    /// <summary>Where the compilation does not reference Avalonia.Base, nothing is registered.</summary>
    [Fact]
    public async Task Without_Avalonia_Base_the_rule_registers_nothing()
    {
        Plain.Run inert = await Plain.Analyze(new AppPresenceDispatchAnalyzer(), Choosing, await Plain.Net80());
        Plain.Run control = await Plain.Analyze(new AppPresenceDispatchAnalyzer(), Choosing, await AvaloniaReferences.References());

        Assert.Equal(0, inert.Registrations);
        Assert.Empty(inert.Diagnostics);
        Assert.Empty(control.Errors);
        Assert.True(control.Registrations > 0, "In scope, the rule registered nothing, so a zero proves nothing.");
        Assert.Single(control.Diagnostics);
    }
}
