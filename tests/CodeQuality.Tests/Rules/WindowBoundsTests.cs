using Bennewitz.Ninja.CodeQuality.Rules;
using Microsoft.CodeAnalysis;

namespace CodeQuality.Tests.Rules;

/// <summary>
/// BNCQ3007 fires where a path from a window's move or resize keeps its position and size and reaches nothing that
/// tells a maximised window's from its own; and stays silent where it reads the screen, or reads the state later, where
/// nothing is kept, and on every path plans/00019 decision 9 says it does not follow.
/// </summary>
public sealed class WindowBoundsTests
{
    private const string Usings = """
        using System;
        using System.Collections.Generic;
        using System.Linq;
        using System.Threading.Tasks;
        using Avalonia;
        using Avalonia.Controls;
        using Avalonia.Controls.Primitives;
        using Avalonia.Threading;

        public sealed record Placement(double X, double Y, double Width, double Height);

        public sealed class Store
        {
            public Placement? Last { get; set; }
            public PixelPoint Place { get; set; }
            public Size Size { get; set; }
            public double X, Y, Width, Height;
            public void Save(double x, double y, double width, double height) { }
            public void Keep(Placement placement) { }
        }

        """;

    private static Task Run(string source) => AvaloniaReferences.Run<WindowBoundsAnalyzer>(Usings + source);

    /// <summary>A window whose handlers of a move and a resize are one method, <c>Moved</c>, with the members given.</summary>
    private static Task Window(string members) => Run($$"""
        public sealed class Main : Window
        {
            private readonly Store _store = new();
            private Placement? _last;

            public Main()
            {
                PositionChanged += (_, _) => Moved();
                SizeChanged += (_, _) => Moved();
            }

        {{members}}
        }
        """);

    // The four shapes of plans/00019.

    /// <summary>Shape A: an early return on the state, then the bounds in a field, one member and one value further on.</summary>
    [Fact]
    public async Task Bounds_kept_in_a_field_behind_a_state_test_in_the_handler_fire() =>
        await Run("""
            public sealed class Session
            {
                private readonly Window _window;
                private Placement? _normal;

                public Session(Window window)
                {
                    _window = window;
                    _window.PositionChanged += (_, _) => Record();
                    _window.PropertyChanged += (_, e) =>
                    {
                        if (e.Property == TopLevel.ClientSizeProperty || e.Property == Window.WindowStateProperty)
                        {
                            Record();
                        }
                    };
                }

                private void Record()
                {
                    if (_window.WindowState != WindowState.Normal)
                    {
                        return;
                    }

                    {|BNCQ3007:_normal|} = Current();
                }

                private Placement Current()
                {
                    var client = _window.ClientSize;
                    return new Placement(_window.Position.X, _window.Position.Y, client.Width, client.Height);
                }

                public void Snap()
                {
                    var area = _window.Screens.ScreenFromWindow(_window)!.WorkingArea;
                    _window.Position = new PixelPoint(area.X, area.Y);
                }
            }
            """);

    /// <summary>Shape B: the same, the bounds handed to a history that drops records when the state leaves normal. One finding, at the first store.</summary>
    [Fact]
    public async Task Bounds_handed_to_a_history_fire_once_at_the_first_store() =>
        await Run("""
            public sealed class History
            {
                public void Record(Placement placement) { }
                public void Left(Placement placement) { }
            }

            public sealed class Session
            {
                private readonly Window _window;
                private readonly History _normal = new();
                private WindowState _state;

                public Session(Window window)
                {
                    _window = window;
                    _window.PositionChanged += (_, _) => Record();
                    _window.PropertyChanged += (_, e) =>
                    {
                        if (e.Property == TopLevel.ClientSizeProperty) Record();
                        else if (e.Property == Window.WindowStateProperty) StateChanged();
                    };
                }

                private void Record()
                {
                    if (_window.WindowState != WindowState.Normal) return;
                    _normal.{|BNCQ3007:Record|}(Current());
                }

                private void StateChanged()
                {
                    if (_state == WindowState.Normal && _window.WindowState != WindowState.Normal) _normal.Left(Current());
                    _state = _window.WindowState;
                }

                private Placement Current() => new(_window.Position.X, _window.Position.Y, _window.ClientSize.Width, _window.ClientSize.Height);
            }
            """);

    /// <summary>The third shape: a debounce timer whose Tick hands the bounds to the view model, and no state test anywhere.</summary>
    [Fact]
    public async Task Bounds_handed_on_from_a_timer_with_no_test_fire() =>
        await Run("""
            public sealed class Main : Window
            {
                private DispatcherTimer? _debounce;

                public Main()
                {
                    SizeChanged += OnSizeChanged;
                    PositionChanged += OnPositionChanged;
                }

                private void OnSizeChanged(object? sender, SizeChangedEventArgs e) => Debounce();

                private void OnPositionChanged(object? sender, PixelPointEventArgs e) => Debounce();

                private void Debounce()
                {
                    if (_debounce is null)
                    {
                        _debounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
                        _debounce.Tick += OnTick;
                    }

                    _debounce.Stop();
                    _debounce.Start();
                }

                private void OnTick(object? sender, EventArgs e)
                {
                    _debounce?.Stop();
                    Flush();
                }

                private void Flush()
                {
                    if (DataContext is Store store)
                    {
                        store.{|BNCQ3007:Save|}(Width, Height, Position.X, Position.Y);
                    }
                }
            }
            """);

    /// <summary>The fixed shape: the same handlers, the bounds going on with the state and the working area.</summary>
    [Fact]
    public async Task Bounds_that_go_on_with_the_working_area_are_silent() =>
        await Run("""
            public sealed class Tracker
            {
                public void Seen(Placement bounds, bool normal, Size? area) { }
            }

            public sealed class Session
            {
                private readonly Window _window;
                private readonly Tracker _normal = new();

                public Session(Window window)
                {
                    _window = window;
                    _window.PositionChanged += (_, _) => Track();
                    _window.PropertyChanged += (_, e) =>
                    {
                        if (e.Property == TopLevel.ClientSizeProperty) Track();
                    };
                }

                private void Track() => _normal.Seen(Current(), _window.WindowState == WindowState.Normal, WorkingArea());

                private Placement Current() => new(_window.Position.X, _window.Position.Y, _window.ClientSize.Width, _window.ClientSize.Height);

                private Size? WorkingArea() =>
                    _window.Screens.ScreenFromWindow(_window) is { } screen
                        ? new Size(screen.WorkingArea.Width / screen.Scaling, screen.WorkingArea.Height / screen.Scaling)
                        : null;
            }
            """);

    // Decision 3: where a path starts.

    [Theory]
    [InlineData("PositionChanged")]
    [InlineData("Resized")]
    [InlineData("SizeChanged")]
    public async Task Each_event_of_a_move_or_a_resize_starts_a_path(string name) =>
        await Run($$"""
            public sealed class Main : Window
            {
                private Placement? _last;

                public Main() => {{name}} += (_, _) => {|BNCQ3007:_last|} = new Placement(Position.X, Position.Y, Width, Height);
            }
            """);

    [Theory]
    [InlineData("OnResized(WindowResizedEventArgs e)")]
    [InlineData("OnSizeChanged(SizeChangedEventArgs e)")]
    public async Task An_override_of_a_resize_in_a_window_starts_a_path(string signature) =>
        await Run($$"""
            public sealed class Main : Window
            {
                private Placement? _last;

                protected override void {{signature}} => {|BNCQ3007:_last|} = new Placement(Position.X, Position.Y, Width, Height);
            }

            public sealed class Panel2 : Panel
            {
                private Placement? _last;
                private readonly Window _window = new();

                protected override void OnSizeChanged(SizeChangedEventArgs e) => _last = new Placement(_window.Position.X, _window.Position.Y, _window.Width, _window.Height);
            }
            """);

    [Theory]
    [InlineData("ClientSizeProperty")]
    [InlineData("BoundsProperty")]
    [InlineData("WidthProperty")]
    [InlineData("HeightProperty")]
    public async Task An_override_of_OnPropertyChanged_that_names_the_bounds_starts_a_path(string property) =>
        await Run($$"""
            public sealed class Main : Window
            {
                private Placement? _last;

                protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
                {
                    base.OnPropertyChanged(change);
                    if (change.Property == {{property}})
                    {
                        {|BNCQ3007:_last|} = new Placement(Position.X, Position.Y, Width, Height);
                    }
                }
            }
            """);

    /// <summary>A handler that names another property alone is no handler of a move or a resize, and neither is one of another control's event.</summary>
    [Fact]
    public async Task A_handler_of_anything_else_starts_no_path() =>
        await Run("""
            public sealed class Main : Window
            {
                private Placement? _last;

                public Main(Border border)
                {
                    PropertyChanged += (_, e) =>
                    {
                        if (e.Property == WindowStateProperty) Keep();
                    };
                    PropertyChanged += (_, e) =>
                    {
                        if (e.Property != WindowStateProperty) return;
                        Keep();
                    };
                    Opened += (_, _) => Keep();
                    Closing += (_, _) => Keep();
                    border.SizeChanged += (_, _) => Keep();
                    PositionChanged -= (_, _) => Keep();
                }

                protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
                {
                    base.OnPropertyChanged(change);
                    if (change.Property != WindowStateProperty) return;
                    Keep();
                }

                private void Keep() => _last = new Placement(Position.X, Position.Y, Width, Height);
            }
            """);

    /// <summary>A window that is a private type in another is read as any other, and takes no part in what its outer type is told.</summary>
    [Fact]
    public async Task A_nested_window_is_read_apart_from_its_outer_type() =>
        await Run("""
            public sealed partial class Shell
            {
                private sealed class Viewer : Window
                {
                    private Placement? _last;

                    public Viewer() => PositionChanged += (_, _) => Keep();

                    private void Keep() => {|BNCQ3007:_last|} = new(Position.X, Position.Y, Width, Height);
                }
            }

            public sealed class Main : Window
            {
                private sealed class Viewer : Window
                {
                    private Placement? _last;

                    public Viewer() => PositionChanged += (_, _) => Keep();

                    private void Keep() => {|BNCQ3007:_last|} = new(Position.X, Position.Y, Width, Height);
                }

                private Placement? _placed;

                public Main() => PositionChanged += (_, _) => {|BNCQ3007:_placed|} = new(Position.X, Position.Y, Width, Height);
            }
            """);

    /// <summary>What runs only when the state changes is on no path from a move or a resize, though the handler names the bounds beside it.</summary>
    [Theory]
    [InlineData("change.Property == WindowStateProperty", "_last")]
    [InlineData("WindowStateProperty == change.Property && WindowState == WindowState.Normal", "_last")]
    [InlineData("change.Property == WindowStateProperty || change.Property == IsVisibleProperty", "_last")]
    [InlineData("change.Property == WindowStateProperty || change.Property == BoundsProperty", "{|BNCQ3007:_last|}")]
    [InlineData("change.Property == WindowStateProperty || IsVisible", "{|BNCQ3007:_last|}")]
    [InlineData("change.Property != WindowStateProperty", "{|BNCQ3007:_last|}")]
    [InlineData("change.Property == HeightProperty && IsVisible", "{|BNCQ3007:_last|}")]
    public async Task What_runs_for_another_property_alone_is_on_no_path(string condition, string store) =>
        await Run($$"""
            public sealed class Main : Window
            {
                private Placement? _last;
                private bool _narrow;

                protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
                {
                    base.OnPropertyChanged(change);
                    if ({{condition}})
                    {
                        {{store}} = new Placement(Position.X, Position.Y, Width, Height);
                    }
                    else if (change.Property == ClientSizeProperty)
                    {
                        _narrow = ClientSize.Width < 600;
                    }
                }
            }
            """);

    /// <summary>The position read when the state returns to normal is right; the size kept as it changes is the mistake still.</summary>
    [Fact]
    public async Task A_size_kept_as_it_changes_beside_a_position_kept_with_the_state_fires_at_the_size() =>
        await Run("""
            public sealed class Main : Window
            {
                private readonly Store _store = new();

                private void Keep() => _store.Place = Position;

                protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
                {
                    base.OnPropertyChanged(change);
                    if (change.Property == WindowStateProperty)
                    {
                        if (WindowState == WindowState.Normal) Keep();
                    }
                    else if (change.Property == BoundsProperty && WindowState == WindowState.Normal)
                    {
                        _store.{|BNCQ3007:Size|} = Bounds.Size;
                    }
                }
            }
            """);

    // Decision 4: how a path goes on, and what runs later.

    [Theory]
    [InlineData("private void Moved() { void Keep() => {|BNCQ3007:_last|} = new Placement(Position.X, Position.Y, Width, Height); Keep(); }")]
    [InlineData("private void Moved() { Action keep = () => {|BNCQ3007:_last|} = new Placement(Position.X, Position.Y, Width, Height); keep(); }")]
    [InlineData("private void Moved() => {|BNCQ3007:_last|} = Current; private Placement Current => new(Position.X, Position.Y, Width, Height);")]
    [InlineData("private void Moved() => {|BNCQ3007:_last|} = Current; private Placement Current { get { return new(Position.X, Position.Y, Width, Height); } }")]
    [InlineData("private void Moved() => Dispatcher.UIThread.Invoke(() => { if (WindowState == WindowState.Normal) {|BNCQ3007:_last|} = new Placement(Position.X, Position.Y, Width, Height); });")]
    public async Task A_path_goes_through_what_the_type_calls(string members) => await Window(members);

    [Theory]
    [InlineData("Dispatcher.UIThread.Post(Keep);")]
    [InlineData("Dispatcher.UIThread.Post(() => Keep());")]
    [InlineData("Dispatcher.UIThread.InvokeAsync(Keep);")]
    [InlineData("_ = Later();")]
    [InlineData("DispatcherTimer.RunOnce(Keep, TimeSpan.FromSeconds(1));")]
    [InlineData("_timer.Start();")]
    [InlineData("_timer.IsEnabled = true;")]
    [InlineData("_made.Start();")]
    [InlineData("_aliased.Start();")]
    public async Task What_runs_later_is_silent_with_a_state_test_and_fires_without(string start)
    {
        string source(string keep) => $$"""
                private readonly DispatcherTimer _timer = new();
                private readonly DispatcherTimer _made;
                private readonly DispatcherTimer _aliased;

                public Main(int interval) : this()
                {
                    _timer.Tick += (_, _) => Keep();
                    _made = new DispatcherTimer(TimeSpan.FromSeconds(interval), DispatcherPriority.Background, (_, _) => Keep());
                    var timer = new DispatcherTimer();
                    timer.Tick += (_, _) => Keep();
                    _aliased = timer;
                }

                private void Moved() { {{start}} }

                private async Task Later()
                {
                    await Task.Delay(300);
                    Keep();
                }

                private void Keep()
                {
                    {{keep}}
                }
            """;

        await Window(source("if (WindowState == WindowState.Normal) _last = new Placement(Position.X, Position.Y, Width, Height);"));
        await Window(source("{|BNCQ3007:_last|} = new Placement(Position.X, Position.Y, Width, Height);"));
    }

    /// <summary>
    /// A function handed to another type may run at once or later, so a state test in it is enough, as it is on any later
    /// part; with none, the bounds it keeps are reported, the handler's own test notwithstanding.
    /// </summary>
    [Theory]
    [InlineData("Task.Run(() => {|BNCQ3007:_last|} = made);")]
    [InlineData("Task.Run(async () => { await Task.Delay(600); _store.{|BNCQ3007:Keep|}(made); });")]
    [InlineData("Debounce.Run(() => {|BNCQ3007:_last|} = new Placement(Position.X, Position.Y, Width, Height));")]
    [InlineData("Debounce.Run(() => { if (WindowState == WindowState.Normal) _last = new Placement(Position.X, Position.Y, Width, Height); });")]
    [InlineData("_ = new System.Threading.Timer(_ => {|BNCQ3007:_last|} = made, null, 600, -1);")]
    public async Task A_function_handed_to_another_type_is_on_the_path(string handed) =>
        await Run($$"""
            public static class Debounce
            {
                public static void Run(Action action) { }
            }

            public sealed class Main : Window
            {
                private readonly Store _store = new();
                private Placement? _last;

                public Main() => PositionChanged += (_, _) => Moved();

                private void Moved()
                {
                    if (WindowState != WindowState.Normal) return;
                    var made = new Placement(Position.X, Position.Y, Width, Height);
                    {{handed}}
                }
            }
            """);

    /// <summary>LINQ runs what it is handed there and then: a screen read in it is a check, and a state read in it is not a later one.</summary>
    [Theory]
    [InlineData("if (Screens.All.Any(screen => screen.WorkingArea.Width <= Width)) return; _last = made();")]
    [InlineData("if (new[] { this }.Any(window => window.WindowState != WindowState.Normal)) return; {|BNCQ3007:_last|} = made();")]
    [InlineData("_ = new[] { 0 }.Any(_ => { if (WindowState == WindowState.Normal) {|BNCQ3007:_last|} = made(); return true; });")]
    public async Task What_LINQ_is_handed_runs_in_the_handler(string body) =>
        await Run($$"""
            public sealed class Main : Window
            {
                private Placement? _last;

                public Main() => PositionChanged += (_, _) => Moved();

                private void Moved()
                {
                    {{body.Replace("made()", "new Placement(Position.X, Position.Y, Width, Height)")}}
                }
            }
            """);

    /// <summary>What precedes the await is in the handler still, where a state test is the mistake itself.</summary>
    [Fact]
    public async Task What_precedes_an_await_is_not_later() =>
        await Window("""
                private async void Moved()
                {
                    if (WindowState == WindowState.Normal)
                    {
                        {|BNCQ3007:_last|} = new Placement(Position.X, Position.Y, Width, Height);
                    }

                    await Task.Delay(300);
                    if (WindowState == WindowState.Normal)
                    {
                        _store.Keep(_last!);
                    }
                }
            """);

    /// <summary>A state test in the handler that decides whether to start the timer is no test where the bounds are read.</summary>
    [Fact]
    public async Task A_state_test_before_the_timer_is_not_enough() =>
        await Window("""
                private void Moved()
                {
                    if (WindowState == WindowState.Normal)
                    {
                        Dispatcher.UIThread.Post(() => {|BNCQ3007:_last|} = new Placement(Position.X, Position.Y, Width, Height));
                    }
                }
            """);

    /// <summary>The handler, the timer and the store are in three halves of one type.</summary>
    [Fact]
    public async Task A_path_crosses_the_halves_of_a_partial_type() =>
        await new RuleTest<WindowBoundsAnalyzer>(Usings + """
            public partial class Main : Window
            {
                private Placement? _last;

                public Main() => PositionChanged += (_, _) => Moved();
            }
            """)
        {
            ReferenceAssemblies = AvaloniaReferences.Assemblies,
            TestState =
            {
                Sources =
                {
                    ("/0/Main.Timer.cs", "using Avalonia.Threading; public partial class Main { private void Moved() => Dispatcher.UIThread.Post(Keep); partial void Kept(double width); }"),
                    ("/0/Main.Store.cs", "using Avalonia.Threading; public partial class Main { private void Keep() => Kept(Width); partial void Kept(double width) => {|BNCQ3007:_last|} = new Placement(Position.X, Position.Y, width, Height); }"),
                },
            },
        }.Run();

    // Decision 5: what silences the rule.

    [Theory]
    [InlineData("screen.WorkingArea.Width")]
    [InlineData("screen.Bounds.Width")]
    public async Task A_screen_read_anywhere_on_the_path_is_silent(string read) =>
        await Window($$"""
                private void Moved()
                {
                    if (!Fills())
                    {
                        _last = new Placement(Position.X, Position.Y, Width, Height);
                    }
                }

                private bool Fills() => Screens.ScreenFromWindow(this) is { } screen && Width >= {{read}};
            """);

    [Fact]
    public async Task A_screen_read_no_handler_reaches_is_no_check() =>
        await Window("""
                private void Moved() => {|BNCQ3007:_last|} = new Placement(Position.X, Position.Y, Width, Height);

                public bool Fills() => Screens.ScreenFromWindow(this) is { } screen && Width >= screen.WorkingArea.Width;
            """);

    /// <summary>Writing the state is not reading it.</summary>
    [Fact]
    public async Task Setting_the_state_later_is_no_check() =>
        await Window("""
                private void Moved() => Dispatcher.UIThread.Post(() =>
                {
                    WindowState = WindowState.Normal;
                    {|BNCQ3007:_last|} = new Placement(Position.X, Position.Y, Width, Height);
                });
            """);

    // Decision 6: what a store is.

    [Theory]
    [InlineData("{|BNCQ3007:_last|} = new Placement(Position.X, Position.Y, Bounds.Width, Bounds.Height);")]
    [InlineData("_store.{|BNCQ3007:Last|} = new Placement(Position.X, Position.Y, FrameSize!.Value.Width, FrameSize.Value.Height);")]
    [InlineData("{|BNCQ3007:Normal|} = new Placement(Position.X, Position.Y, Width, Height);")]
    [InlineData("_store.{|BNCQ3007:Place|} = Position; _store.Size = ClientSize;")]
    [InlineData("{|BNCQ3007:_values[0]|} = Position.X; _values[1] = Width; _values[2] = Height;")]
    [InlineData("{|BNCQ3007:_byName[\"x\"]|} = Position.X; _byName[\"w\"] = ClientSize.Width;")]
    [InlineData("_store.{|BNCQ3007:Save|}(Position.X, Position.Y, Math.Round(Width), Math.Max(1, (int)Height));")]
    [InlineData("_list.{|BNCQ3007:Add|}(new Placement(Position.X, Position.Y, Width, Height));")]
    [InlineData("({|BNCQ3007:_x|}, _y, _size) = (Position.X, Position.Y, ClientSize);")]
    [InlineData("var placement = new Placement(Position.X, Position.Y, Width, Height); _store.{|BNCQ3007:Keep|}(placement);")]
    [InlineData("var (place, size) = (Position, ClientSize); _store.{|BNCQ3007:Place|} = place; _store.Size = size;")]
    [InlineData("Placement placement; placement = new Placement(Position.X, Position.Y, Width, Height); {|BNCQ3007:_last|} = placement;")]
    [InlineData("_store.{|BNCQ3007:Keep|}(Made(Position, ClientSize));")]
    [InlineData("Kept(Position, ClientSize);")]
    [InlineData("var other = _last! with { X = Position.X, Width = ClientSize.Width }; {|BNCQ3007:_last|} = other;")]
    [InlineData("var store = new Store { X = Position.X, Width = ClientSize.Width }; _list2.{|BNCQ3007:Add|}(store);")]
    public async Task Each_way_to_keep_both_fires(string statements)
    {
        string kept = statements.StartsWith("Kept", StringComparison.Ordinal) ? "{|BNCQ3007:_last|}" : "_last";
        string guard = statements.StartsWith("Kept", StringComparison.Ordinal) ? "Kept(Position, ClientSize);" : statements;
        await Window($$"""
                private readonly double[] _values = new double[4];
                private readonly Dictionary<string, double> _byName = new();
                private readonly List<Placement> _list = new();
                private readonly List<Store> _list2 = new();
                private double _x, _y;
                private Size _size;

                public Placement? Normal { get; set; }

                private void Moved()
                {
                    if (WindowState != WindowState.Normal) return;
                    {{guard}}
                }

                private static Placement Made(PixelPoint place, Size size) => new(place.X, place.Y, size.Width, size.Height);

                private void Kept(PixelPoint place, Size size) => {{kept}} = Made(place, size);
            """);
    }

    /// <summary>A helper that tracks a window keeps its bounds in a local its handlers capture.</summary>
    [Fact]
    public async Task A_captured_local_is_a_store() =>
        await Run("""
            public static class Tracking
            {
                public static void Track(this Window window, Store store)
                {
                    PixelPoint place = default;
                    Size size = default;
                    window.PositionChanged += (_, _) => Update();
                    window.Closing += (_, _) => store.Save(place.X, place.Y, size.Width, size.Height);

                    void Update()
                    {
                        if (window.WindowState == WindowState.Normal)
                        {
                            {|BNCQ3007:place|} = window.Position;
                            size = window.ClientSize;
                        }
                    }
                }
            }
            """);

    [Theory]
    [InlineData("_store.Size = ClientSize;")]
    [InlineData("_store.Place = Position;")]
    [InlineData("_store.Place = Position; _store.Width = Width;")]
    [InlineData("_store.Place = Position; _store.Size = _other.ClientSize;")]
    [InlineData("_tool.Position = new PixelPoint(Position.X + (int)Width, Position.Y); _tool.Height = Height;")]
    [InlineData("_popup.HorizontalOffset = Position.X; _popup.VerticalOffset = Height; _popup.Width = Width;")]
    [InlineData("Canvas.SetLeft(_popup, Position.X + Width); Canvas.SetTop(_popup, Position.Y + Height);")]
    [InlineData("_tool.Follow(Position, ClientSize);")]
    [InlineData("_text = $\"{Position.X},{Position.Y},{Width},{Height}\"; _store.Keep(null!);")]
    [InlineData("_text = string.Format(\"{0} {1}\", Position.X, Width + Height);")]
    [InlineData("_text = Position.X.ToString() + \" \" + ClientSize.ToString();")]
    [InlineData("System.Diagnostics.Debug.WriteLine(new Placement(Position.X, Position.Y, Width, Height));")]
    [InlineData("Console.WriteLine(\"{0} {1}\", Position, ClientSize);")]
    [InlineData("Native.MoveBeside(Position.X, Position.Y, Width, Height);")]
    [InlineData("_moved = Position.X > 0 && Width > 0 && Height > 0;")]
    [InlineData("var screen = Screens.ScreenFromPoint(Position); _screen = screen; _store.Size = ClientSize;")]
    [InlineData("var placement = new Placement(Position.X, Position.Y, Width, Height); placement = new Placement(0, 0, 1, 1); _last = placement;")]
    [InlineData("var placement = new Placement(Position.X, Position.Y, Width, Height); _ = placement;")]
    public async Task What_keeps_less_or_nothing_is_silent(string statements) =>
        await Run($$"""
            public sealed class Tool : Window
            {
                public void Follow(PixelPoint place, Size size) { }
            }

            public static class Native
            {
                [System.Runtime.InteropServices.DllImport("user32")]
                public static extern void MoveBeside(double x, double y, double width, double height);
            }

            public sealed class Main : Window
            {
                private readonly Store _store = new();
                private readonly Window _other = new();
                private readonly Tool _tool = new();
                private readonly Popup _popup = new();
                private Placement? _last;
                private string _text = "";
                private bool _moved;
                private object? _screen;

                public Main() => PositionChanged += (_, _) =>
                {
                    {{statements}}
                };
            }
            """);

    /// <summary>Two handlers with a store each are one finding, at the first in the source, whichever is attached first.</summary>
    [Fact]
    public async Task A_type_has_one_finding_at_its_first_store() =>
        await Run("""
            public sealed class Main : Window
            {
                private Placement? _last;
                private Placement? _other;

                public Main()
                {
                    PositionChanged += (_, _) => Second();
                    SizeChanged += (_, _) => First();
                }

                private void First() => {|BNCQ3007:_last|} = new Placement(Position.X, Position.Y, Width, Height);

                private void Second() => _other = new Placement(Position.X, Position.Y, Width, Height);
            }
            """);

    // Decision 9: what is not followed.

    [Fact]
    public async Task What_the_rule_cannot_see_is_silent() =>
        await Run("""
            public sealed class Elsewhere
            {
                public Placement? Last;

                public void Moved(Window window) => Last = new Placement(window.Position.X, window.Position.Y, window.Width, window.Height);
            }

            public sealed class Main : Window
            {
                private readonly Elsewhere _elsewhere = new();
                private readonly DispatcherTimer _handed;
                private Action _keep;
                private Placement? _last;

                static Main() => ClientSizeProperty.Changed.AddClassHandler<Main>((main, _) => main.Keep());

                public Main(DispatcherTimer handed)
                {
                    _handed = handed;
                    _keep = Keep;
                    this.GetObservable(ClientSizeProperty).Subscribe(new Observer(this));
                    PositionChanged += (_, _) => _elsewhere.Moved(this);
                    PositionChanged += (_, _) => _handed.Start();
                }

                private void AttachedInXaml(object? sender, PixelPointEventArgs e) => Keep();

                private void Keep() => _last = new Placement(Position.X, Position.Y, Width, Height);

                private sealed class Observer(Main main) : IObserver<Size>
                {
                    public void OnCompleted() { }
                    public void OnError(Exception error) { }
                    public void OnNext(Size value) => main.Keep();
                }
            }
            """);

    /// <summary>A delegate in a field may have been given any of several bodies, so it is not read, whatever is in it.</summary>
    [Fact]
    public async Task A_delegate_read_from_a_field_is_not_followed() =>
        await Window("""
                private Action? _keep;

                public void Choose() => _keep = () => _last = new Placement(Position.X, Position.Y, Width, Height);

                private void Moved() => _keep?.Invoke();
            """);

    // The message, the severity, the suppression and the gate.

    private const string Saving = Usings + """
        public sealed class Main : Window
        {
            private Placement? _last;

            public Main() => PositionChanged += OnMoved;

            private void OnMoved(object? sender, PixelPointEventArgs e)
            {
                if (WindowState == WindowState.Normal) _last = new Placement(Position.X, Position.Y, Width, Height);
            }
        }
        """;

    /// <summary>The message names the handler, and gives the comparison with the working area only beside the posted read.</summary>
    [Fact]
    public async Task By_default_it_is_a_warning_that_names_the_handler_and_the_mend()
    {
        Plain.Run run = await Plain.Analyze(new WindowBoundsAnalyzer(), Saving, await AvaloniaReferences.References());

        Assert.Empty(run.Errors);
        Diagnostic finding = Assert.Single(run.Diagnostics);
        Assert.Equal(WindowBoundsAnalyzer.Id, finding.Id);
        Assert.Equal(DiagnosticSeverity.Warning, finding.Severity);
        string message = finding.GetMessage(System.Globalization.CultureInfo.InvariantCulture);
        Assert.StartsWith("OnMoved, a handler of PositionChanged, keeps the window's position and size here", message, StringComparison.Ordinal);
        Assert.Contains("in a job posted to the dispatcher, and, for Linux, compare the bounds with the screen's working area there too", message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_pragma_suppresses_it() =>
        await Window("""
                private void Moved()
                {
            #pragma warning disable BNCQ3007 // This window only follows another, and its bounds are never saved.
                    _last = new Placement(Position.X, Position.Y, Width, Height);
            #pragma warning restore BNCQ3007
                }
            """);

    /// <summary>Without Avalonia, and in a test project, nothing is registered.</summary>
    [Fact]
    public async Task Without_Avalonia_or_in_a_test_project_the_rule_registers_nothing()
    {
        Plain.Run control = await Plain.Analyze(new WindowBoundsAnalyzer(), Saving, await AvaloniaReferences.References());
        Plain.Run without = await Plain.Analyze(new WindowBoundsAnalyzer(), Saving, await Plain.Net80());
        Plain.Run test = await Plain.Analyze(new WindowBoundsAnalyzer(), Saving, await AvaloniaReferences.HeadlessXUnitReferences());

        Assert.True(control.Registrations > 0, "In scope, the rule registered nothing, so a zero proves nothing.");
        Assert.Single(control.Diagnostics);
        Assert.Equal(0, without.Registrations);
        Assert.Empty(without.Diagnostics);
        Assert.Empty(test.Errors);
        Assert.Equal(0, test.Registrations);
        Assert.Empty(test.Diagnostics);
    }
}
