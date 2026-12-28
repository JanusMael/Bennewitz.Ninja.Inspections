using Bennewitz.Ninja.CodeQuality.Rules;
using Microsoft.CodeAnalysis;

namespace CodeQuality.Tests.Rules;

/// <summary>
/// BNCQ3010 fires where a window's <c>Closing</c> keeps its position and size and reads no state of it, and stays silent
/// where it reads the state or a screen, keeps less, or runs at another moment. How a value is followed to where it is
/// kept is <see cref="WindowBoundsTests"/>' to hold: the two rules share <c>WindowBoundsReader</c>.
/// </summary>
public sealed class WindowClosingBoundsTests
{
    private const string Usings = """
        using System;
        using System.Threading.Tasks;
        using Avalonia;
        using Avalonia.Controls;
        using Avalonia.Threading;

        public sealed class Settings
        {
            public double X { get; set; }
            public double Y { get; set; }
            public double Width { get; set; }
            public double Height { get; set; }
            public bool Maximized { get; set; }
            public void Save() { }
        }

        """;

    private static Task Run(string source) => AvaloniaReferences.Run<WindowClosingBoundsAnalyzer>(Usings + source);

    /// <summary>A window whose <c>Closing</c> runs <c>Save</c>, with the members given.</summary>
    private static Task Window(string members) => Run($$"""
        public sealed class Main : Window
        {
            private readonly Settings _settings = new();

            public Main() => Closing += (_, _) => Save();

        {{members}}
        }
        """);

    /// <summary>The two forms public applications have: a handler of the window's own event, and an override.</summary>
    [Fact]
    public async Task A_handler_and_an_override_that_keep_the_bounds_fire()
    {
        await Window("""
            private void Save()
            {
                _settings.{|BNCQ3010:X|} = Position.X;
                _settings.Y = Position.Y;
                _settings.Width = Width;
                _settings.Height = Height;
                _settings.Save();
            }
            """);

        await Run("""
            public sealed class Main : Window
            {
                private readonly Settings _settings = new();

                protected override void OnClosing(WindowClosingEventArgs e)
                {
                    _settings.{|BNCQ3010:Width|} = ClientSize.Width;
                    _settings.Height = ClientSize.Height;
                    _settings.X = Position.X;
                    _settings.Y = Position.Y;
                    base.OnClosing(e);
                }
            }
            """);
    }

    /// <summary>A window another type holds is that type's to save.</summary>
    [Fact]
    public async Task A_window_held_by_another_type_fires() =>
        await Run("""
            public static class Places
            {
                public static void Track(Window window, Action<PixelPoint, Size> save) =>
                    window.Closing += (_, _) => {|BNCQ3010:save|}(window.Position, window.ClientSize);
            }
            """);

    /// <summary>A test of the state is the mend, wherever the path makes it, and so is saving what a normal window last had.</summary>
    [Theory]
    [InlineData("private void Save() { if (WindowState != WindowState.Normal) return; Keep(); }")]
    [InlineData("private void Save() { if (WindowState is WindowState.Normal) { Keep(); } }")]
    [InlineData("private void Save() { _settings.Maximized = WindowState == WindowState.Maximized; Keep(); }")]
    [InlineData("private bool IsNormal => WindowState == WindowState.Normal; private void Save() { if (IsNormal) Keep(); }")]
    [InlineData("private void Save() { Keep(); if (WindowState == WindowState.Maximized) _settings.Width = 800; }")]
    public async Task A_path_that_reads_the_state_is_silent(string save) =>
        await Window($$"""
                {{save}}

                private void Keep()
                {
                    _settings.X = Position.X;
                    _settings.Y = Position.Y;
                    _settings.Width = Width;
                    _settings.Height = Height;
                }
            """);

    /// <summary>The state the type keeps, as a <c>WindowState</c> or as an answer made from one, is a read of it too.</summary>
    [Theory]
    [InlineData("private WindowState _last;", "_last = WindowState;", "_last == WindowState.Normal")]
    [InlineData("private bool _maximized;", "_maximized = WindowState == WindowState.Maximized;", "!_maximized")]
    public async Task A_state_the_type_keeps_is_a_read_of_it(string field, string kept, string test) =>
        await Window($$"""
                {{field}}

                protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
                {
                    base.OnPropertyChanged(change);
                    if (change.Property == WindowStateProperty) { {{kept}} }
                }

                private void Save()
                {
                    if ({{test}})
                    {
                        _settings.X = Position.X;
                        _settings.Width = Width;
                        _settings.Height = Height;
                    }
                }
            """);

    /// <summary>A field that holds anything else checks nothing, and nor does setting the state or reading it elsewhere.</summary>
    [Fact]
    public async Task What_reads_no_state_on_the_path_checks_nothing() =>
        await Window("""
                private bool _loaded = true;

                public void Toggle() => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

                private void Save()
                {
                    if (!_loaded) return;
                    _settings.{|BNCQ3010:X|} = Position.X;
                    _settings.Width = Width;
                    _settings.Height = Height;
                    WindowState = WindowState.Normal;
                }
            """);

    /// <summary>A screen's area on the path is taken for a check, as <c>BNCQ3007</c> takes it.</summary>
    [Fact]
    public async Task A_screen_read_on_the_path_is_silent() =>
        await Window("""
                private void Save()
                {
                    var area = Screens.ScreenFromWindow(this)!.WorkingArea;
                    if (Width >= area.Width) return;
                    _settings.X = Position.X;
                    _settings.Width = Width;
                    _settings.Height = Height;
                }
            """);

    /// <summary>A position alone or a size alone, a move or a resize, which <c>BNCQ3007</c> reads, and <c>Closed</c>, where the position is lost already.</summary>
    [Fact]
    public async Task What_keeps_less_or_runs_at_another_moment_is_silent()
    {
        await Window("private void Save() { _settings.X = Position.X; _settings.Y = Position.Y; }");
        await Window("private void Save() { _settings.Width = Width; _settings.Height = Height; }");
        await Run("""
            public sealed class Main : Window
            {
                private readonly Settings _settings = new();

                public Main()
                {
                    PositionChanged += (_, _) => Save();
                    Closed += (_, _) => Save();
                }

                protected override void OnClosed(EventArgs e) => Save();

                private void Save()
                {
                    _settings.X = Position.X;
                    _settings.Width = Width;
                    _settings.Height = Height;
                }
            }
            """);
    }

    /// <summary>What follows an <c>await</c>, or is posted, still keeps the bounds of the window as it was closed.</summary>
    [Fact]
    public async Task What_runs_later_is_on_the_path_and_so_is_its_test()
    {
        await Window("""
            private async void Save()
            {
                await Task.Yield();
                _settings.{|BNCQ3010:X|} = Position.X;
                _settings.Width = Width;
                _settings.Height = Height;
            }
            """);

        await Window("""
            private void Save() => Dispatcher.UIThread.Post(() =>
            {
                if (WindowState != WindowState.Normal) return;
                _settings.X = Position.X;
                _settings.Width = Width;
                _settings.Height = Height;
            });
            """);
    }

    private const string Saving = """
        using Avalonia;
        using Avalonia.Controls;

        public sealed class Main : Window
        {
            private PixelPoint _place;
            private Size _size;

            protected override void OnClosing(WindowClosingEventArgs e)
            {
                _place = Position;
                _size = ClientSize;
            }
        }
        """;

    /// <summary>On by default, as a warning, by the developer's decision of 2026-12-27, and the message names what runs and the mend.</summary>
    [Fact]
    public async Task By_default_it_is_a_warning_that_names_the_handler_and_the_mend()
    {
        Plain.Run run = await Plain.Analyze(new WindowClosingBoundsAnalyzer(), Saving, await AvaloniaReferences.References());

        Assert.Empty(run.Errors);
        Diagnostic finding = Assert.Single(run.Diagnostics);
        Assert.Equal(WindowClosingBoundsAnalyzer.Id, finding.Id);
        Assert.Equal(DiagnosticSeverity.Warning, finding.Severity);
        Assert.StartsWith("The override of OnClosing keeps the window's position and size here and never reads its WindowState", finding.GetMessage(), StringComparison.Ordinal);
        Assert.Contains("Keep the bounds only where WindowState is Normal", finding.GetMessage(), StringComparison.Ordinal);
    }

    /// <summary>Where a window cannot be named, and in a test project, nothing is registered.</summary>
    [Fact]
    public async Task Without_Avalonia_or_in_a_test_project_the_rule_registers_nothing()
    {
        Plain.Run without = await Plain.Analyze(new WindowClosingBoundsAnalyzer(), "public sealed class Main;", await Plain.Net80());
        Plain.Run inTests = await Plain.Analyze(new WindowClosingBoundsAnalyzer(), Saving, await AvaloniaReferences.HeadlessXUnitReferences());
        Plain.Run control = await Plain.Analyze(new WindowClosingBoundsAnalyzer(), Saving, await AvaloniaReferences.References());

        Assert.Equal(0, without.Registrations);
        Assert.Equal(0, inTests.Registrations);
        Assert.Empty(inTests.Errors);
        Assert.True(control.Registrations > 0, "In scope, the rule registered nothing, so a zero proves nothing.");
        Assert.Single(control.Diagnostics);
    }
}
