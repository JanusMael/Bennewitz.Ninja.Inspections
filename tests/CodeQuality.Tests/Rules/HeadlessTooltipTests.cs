using Bennewitz.Ninja.CodeQuality.Rules;
using Microsoft.CodeAnalysis;

namespace CodeQuality.Tests.Rules;

/// <summary>
/// BNCQ3013 fires on <c>UseHeadless</c> in a compilation that names <c>ToolTip.ServiceEnabled</c> in neither its code nor
/// its markup, is off until it is asked for, and registers nothing without Avalonia.Headless.
/// </summary>
public sealed class HeadlessTooltipTests
{
    private const string Builder = """
        using Avalonia;
        using Avalonia.Controls;
        using Avalonia.Headless;
        using Avalonia.Styling;

        public sealed class App : Application
        {
            public static AppBuilder Build() =>
                AppBuilder.Configure<App>().{|BNCQ3013:UseHeadless|}(new AvaloniaHeadlessPlatformOptions());
        }

        """;

    private static readonly string Quiet = Builder.Replace("{|BNCQ3013:UseHeadless|}", "UseHeadless", StringComparison.Ordinal);

    private static RuleTest<HeadlessTooltipAnalyzer> Test(string source) => new(source) { ReferenceAssemblies = AvaloniaReferences.Headless };

    /// <summary>An application that says nothing of tooltips, however <c>UseHeadless</c> is called, and each place that calls it.</summary>
    [Fact]
    public async Task An_application_that_never_names_the_service_fires_at_each_UseHeadless() =>
        await Test(Builder + """
            public static class Other
            {
                public static AppBuilder Called() =>
                    AvaloniaHeadlessPlatformExtensions.{|BNCQ3013:UseHeadless|}(AppBuilder.Configure<App>(), new AvaloniaHeadlessPlatformOptions());

                public static object Tip(Control control)
                {
                    ToolTip.SetShowDelay(control, 0);
                    return ToolTip.GetTip(control) ?? ToolTip.GetServiceEnabled(control);
                }
            }
            """).Run();

    /// <summary>The mend, and every other way code names the service, in whichever file it is.</summary>
    [Theory]
    [InlineData("public static Setter Off() => new Setter(ToolTip.ServiceEnabledProperty, false);")]
    [InlineData("public static void Off(Window window) => window.SetValue(ToolTip.ServiceEnabledProperty, false);")]
    [InlineData("public static void Off(Window window) => ToolTip.SetServiceEnabled(window, false);")]
    [InlineData("public static System.Action<Control, bool> Off() => ToolTip.SetServiceEnabled;")]
    [InlineData("private static readonly AvaloniaProperty Service = ToolTip.ServiceEnabledProperty;")]
    public async Task An_application_that_names_the_service_is_silent(string member) =>
        await Test(Quiet + $"public static class Tips {{ {member} }}").Run();

    /// <summary>Markup names it too: a setter in the test application's own, whichever extension it has, and no other file.</summary>
    [Theory]
    [InlineData("/App/App.axaml", true)]
    [InlineData("/App/App.xaml", true)]
    [InlineData("/App/notes.txt", false)]
    public async Task Markup_that_names_the_service_is_read(string path, bool silent)
    {
        RuleTest<HeadlessTooltipAnalyzer> test = Test(silent ? Quiet : Builder);
        test.TestState.AdditionalFiles.Add((path, "<Setter Property=\"ToolTip.ServiceEnabled\" Value=\"False\" />"));
        await test.Run();
    }

    /// <summary>Markup that says nothing of the service answers nothing.</summary>
    [Fact]
    public async Task Markup_that_does_not_name_the_service_answers_nothing()
    {
        RuleTest<HeadlessTooltipAnalyzer> test = Test(Builder);
        test.TestState.AdditionalFiles.Add(("/App/App.axaml", "<Button ToolTip.Tip=\"Save\" />"));
        await test.Run();
    }

    /// <summary>A project's own method and property of the same names are not Avalonia's.</summary>
    [Fact]
    public async Task Another_types_members_of_the_same_names_are_not_read() =>
        await Test(Builder + """
            public static class Mine
            {
                public static readonly object ServiceEnabledProperty = new();

                public static AppBuilder UseHeadless(AppBuilder builder) => builder;

                public static object Both() => (UseHeadless(AppBuilder.Configure<App>()), ServiceEnabledProperty);
            }
            """).Run();

    /// <summary>A headless test project that builds no application of its own has none to report.</summary>
    [Fact]
    public async Task A_project_that_calls_no_UseHeadless_is_silent() =>
        await Test("""
            using Avalonia.Controls;
            using Avalonia.Headless;

            public static class Tests
            {
                public static void Press(Window window) => window.MouseDown(new Avalonia.Point(1, 1), Avalonia.Input.MouseButton.Left);
            }
            """).Run();

    /// <summary>Off, by the developer's decision of 2027-01-01, and a warning that names the mend where an <c>.editorconfig</c> asks.</summary>
    [Fact]
    public async Task It_is_off_until_it_is_asked_for()
    {
        Plain.Run silent = await Plain.Analyze(new HeadlessTooltipAnalyzer(), Quiet, await AvaloniaReferences.HeadlessReferences());
        Plain.Run asked = await Plain.Analyze(
            new HeadlessTooltipAnalyzer(), Quiet, await AvaloniaReferences.HeadlessReferences(), "is_global = true\ndotnet_diagnostic.BNCQ3013.severity = warning\n");

        Assert.Empty(silent.Errors);
        Assert.Empty(silent.Diagnostics);
        Diagnostic finding = Assert.Single(asked.Diagnostics);
        Assert.Equal(DiagnosticSeverity.Warning, finding.Severity);
        Assert.EndsWith("with a style for Window that sets ToolTip.ServiceEnabledProperty to false.", finding.GetMessage(), StringComparison.Ordinal);
    }

    /// <summary>Where the compilation cannot name <c>UseHeadless</c>, nothing is registered, Avalonia itself referenced or not.</summary>
    [Fact]
    public async Task Without_Avalonia_Headless_the_rule_registers_nothing()
    {
        const string asked = "[*.cs]\ndotnet_diagnostic.BNCQ3013.severity = warning\n";
        Plain.Run inert = await Plain.Analyze(new HeadlessTooltipAnalyzer(), Quiet, await AvaloniaReferences.References(), asked);
        Plain.Run control = await Plain.Analyze(new HeadlessTooltipAnalyzer(), Quiet, await AvaloniaReferences.HeadlessReferences(), asked);

        Assert.Equal(0, inert.Registrations);
        Assert.True(control.Registrations > 0, "In scope, the rule registered nothing, so a zero proves nothing.");
    }
}
