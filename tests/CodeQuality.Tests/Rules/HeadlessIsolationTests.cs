using Bennewitz.Ninja.CodeQuality.Rules;
using Microsoft.CodeAnalysis;

namespace CodeQuality.Tests.Rules;

/// <summary>
/// BNCQ3004 fires on a headless test assembly that states no isolation, in each of the three ways an assembly is
/// headless, and on one under <c>PerAssembly</c> with no warm-up; and stays silent where the level is stated and,
/// under <c>PerAssembly</c>, a fixture dispatches directly or through one helper.
/// </summary>
public sealed class HeadlessIsolationTests
{
    private static Task Run(string source) =>
        AvaloniaReferences.RunHeadless<HeadlessIsolationAnalyzer>(source, AvaloniaReferences.HeadlessXUnit);

    private const string App = """
        public sealed class TestApp : Avalonia.Application
        {
        }
        """;

    private const string Session = """
        public static class Ui
        {
            public static readonly HeadlessUnitTestSession Session = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(Ui).Assembly);
        }
        """;

    /// <summary>An assembly that declares its test application and no level: the finding is on that attribute.</summary>
    [Fact]
    public async Task An_application_with_no_isolation_stated_fires_on_its_attribute() =>
        await Run($$"""
            using Avalonia;
            using Avalonia.Headless;

            [assembly: {|BNCQ3004:AvaloniaTestApplication(typeof(TestApp))|}]

            {{App}}
            """);

    /// <summary>No application attribute, an <c>[AvaloniaFact]</c>: the finding is on the first such test.</summary>
    [Fact]
    public async Task An_AvaloniaFact_with_no_isolation_stated_fires_on_the_first_test() =>
        await Run("""
            using Avalonia.Headless.XUnit;

            public sealed class Tests
            {
                [AvaloniaFact]
                public void {|BNCQ3004:First|}() { }

                // Not void, so that mutate, which reads test files by lines, does not take it for a test of this class.
                [AvaloniaTheory]
                [Xunit.InlineData(1)]
                public int Second(int value) => value;
            }
            """);

    /// <summary>
    /// The family's way: plain <c>[Fact]</c>s that call <c>Dispatch</c>. With no attribute and no headless test,
    /// the finding is on the first call.
    /// </summary>
    [Fact]
    public async Task A_plain_test_that_dispatches_with_no_isolation_stated_fires_on_the_first_call() =>
        await Run($$"""
            using System.Threading;
            using System.Threading.Tasks;
            using Avalonia.Headless;
            using Xunit;

            {{Session}}

            public sealed class Tests
            {
                [Fact]
                public Task Shows() => Ui.Session.{|BNCQ3004:Dispatch|}(() => { }, CancellationToken.None);

                [Fact]
                public Task ShowsAgain() => Ui.Session.Dispatch(() => { }, CancellationToken.None);
            }
            """);

    /// <summary>Under <c>PerAssembly</c> with no fixture at all, the finding is on the isolation attribute.</summary>
    [Fact]
    public async Task PerAssembly_with_no_fixture_fires_on_the_isolation_attribute() =>
        await Run($$"""
            using Avalonia;
            using Avalonia.Headless;

            [assembly: AvaloniaTestApplication(typeof(TestApp))]
            [assembly: {|BNCQ3004:AvaloniaTestIsolation(AvaloniaTestIsolationLevel.PerAssembly)|}]

            {{App}}
            """);

    /// <summary>
    /// A fixture that does not dispatch, or reaches <c>Dispatch</c> only two calls down, or only through a virtual
    /// method, is no warm-up.
    /// </summary>
    [Fact]
    public async Task PerAssembly_whose_fixtures_dispatch_too_deep_or_not_at_all_fires() =>
        await Run($$"""
            using System.Threading;
            using Avalonia;
            using Avalonia.Headless;
            using Xunit;

            [assembly: AvaloniaTestApplication(typeof(TestApp))]
            [assembly: {|BNCQ3004:AvaloniaTestIsolation(AvaloniaTestIsolationLevel.PerAssembly)|}]
            [assembly: AssemblyFixture(typeof(Quiet))]
            [assembly: AssemblyFixture(typeof(Deep))]
            [assembly: AssemblyFixture(typeof(Virtual))]

            {{App}}
            {{Session}}

            public sealed class Quiet
            {
                public Quiet() => System.Console.WriteLine("nothing dispatched");
            }

            public sealed class Deep
            {
                public Deep() => Helpers.Outer();
            }

            public sealed class Virtual
            {
                public Virtual() => new Warmer().Warm();
            }

            public static class Helpers
            {
                public static void Outer() => Inner();

                public static void Inner() => Ui.Session.Dispatch(() => { }, CancellationToken.None);
            }

            public class Warmer
            {
                public virtual void Warm() => Ui.Session.Dispatch(() => { }, CancellationToken.None);
            }
            """);

    /// <summary>
    /// The clean forms: <c>PerTest</c> stated; <c>PerAssembly</c> with a fixture that dispatches directly, as the
    /// family's two warm-ups do, or through one helper.
    /// </summary>
    [Fact]
    public async Task A_stated_level_with_its_warm_up_stays_silent()
    {
        await Run($$"""
            using Avalonia;
            using Avalonia.Headless;

            [assembly: AvaloniaTestApplication(typeof(TestApp))]
            [assembly: AvaloniaTestIsolation(AvaloniaTestIsolationLevel.PerTest)]

            {{App}}
            """);

        await Run($$"""
            using System.Threading;
            using System.Threading.Tasks;
            using Avalonia;
            using Avalonia.Headless;
            using Xunit;

            [assembly: AvaloniaTestApplication(typeof(TestApp))]
            [assembly: AvaloniaTestIsolation(AvaloniaTestIsolationLevel.PerAssembly)]
            [assembly: AssemblyFixture(typeof(Ownership))]

            {{App}}
            {{Session}}

            public sealed class Ownership : IAsyncLifetime
            {
                public async ValueTask InitializeAsync() => await Ui.Session.Dispatch(() => { }, CancellationToken.None);

                public ValueTask DisposeAsync() => default;
            }
            """);

        await Run($$"""
            using System.Threading;
            using Avalonia;
            using Avalonia.Headless;
            using Xunit;

            [assembly: AvaloniaTestApplication(typeof(TestApp))]
            [assembly: AvaloniaTestIsolation(AvaloniaTestIsolationLevel.PerAssembly)]
            [assembly: AssemblyFixture(typeof(Ownership))]

            {{App}}
            {{Session}}

            public sealed class Ownership
            {
                public Ownership() => Warm.Up();
            }

            public static class Warm
            {
                public static void Up() => Ui.Session.Dispatch(() => { }, CancellationToken.None);
            }
            """);
    }

    /// <summary>An assembly that references Avalonia.Headless but runs nothing headless, as a desktop probe does, stays silent.</summary>
    [Fact]
    public async Task An_assembly_that_runs_nothing_headless_stays_silent() =>
        await Run("""
            using Avalonia.Headless;

            public static class Options
            {
                public static AvaloniaHeadlessPlatformOptions Make() => new();
            }
            """);

    /// <summary>A finding is suppressed where it is, as any warning is.</summary>
    [Fact]
    public async Task A_suppressed_finding_stays_silent() =>
        await Run($$"""
            using Avalonia;
            using Avalonia.Headless;

            #pragma warning disable BNCQ3004 // Every test in this assembly is headless, and the default is chosen.
            [assembly: AvaloniaTestApplication(typeof(TestApp))]
            #pragma warning restore BNCQ3004

            {{App}}
            """);

    private const string Unstated = """
        using Avalonia;
        using Avalonia.Headless;

        [assembly: AvaloniaTestApplication(typeof(TestApp))]

        public sealed class TestApp : Application
        {
        }
        """;

    /// <summary>On by default, as a warning, by plans/00015 decision 1; the message names both levels.</summary>
    [Fact]
    public async Task By_default_a_missing_level_is_a_warning_naming_both_levels()
    {
        Plain.Run run = await Plain.Analyze(new HeadlessIsolationAnalyzer(), Unstated, await AvaloniaReferences.HeadlessXUnitReferences());

        Assert.Empty(run.Errors);
        Diagnostic finding = Assert.Single(run.Diagnostics);
        Assert.Equal(HeadlessIsolationAnalyzer.Id, finding.Id);
        Assert.Equal(DiagnosticSeverity.Warning, finding.Severity);
        string message = finding.GetMessage(System.Globalization.CultureInfo.InvariantCulture);
        Assert.Contains("PerTest", message, StringComparison.Ordinal);
        Assert.Contains("PerAssembly", message, StringComparison.Ordinal);
    }

    /// <summary>
    /// Where the compilation cannot name <c>Avalonia.Headless.HeadlessUnitTestSession</c>, nothing is registered,
    /// though Avalonia itself is referenced: the gate reads Avalonia.Headless.
    /// </summary>
    [Fact]
    public async Task Without_Avalonia_Headless_the_rule_registers_nothing()
    {
        Plain.Run inert = await Plain.Analyze(new HeadlessIsolationAnalyzer(), Unstated, await AvaloniaReferences.References());
        Plain.Run control = await Plain.Analyze(new HeadlessIsolationAnalyzer(), Unstated, await AvaloniaReferences.HeadlessXUnitReferences());

        Assert.Equal(0, inert.Registrations);
        Assert.Empty(inert.Diagnostics);
        Assert.Empty(control.Errors);
        Assert.True(control.Registrations > 0, "In scope, the rule registered nothing, so a zero proves nothing.");
        Assert.Single(control.Diagnostics);
    }
}
