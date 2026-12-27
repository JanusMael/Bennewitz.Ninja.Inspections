using Bennewitz.Ninja.CodeQuality.Rules;
using Microsoft.CodeAnalysis;

namespace CodeQuality.Tests.Rules;

/// <summary>
/// BNCQ3009 fires on an <c>ILogicalScrollable</c> that notes a turn of the wheel it hears on itself, by the override, by
/// a handler on itself on any route, or by a class handler for its own type, and leaves the turn to the presenter; and
/// stays silent where the turn is or may be marked handled, where nothing of the type's own is written, where the type,
/// or a base the compilation declares, takes the turn on something else as it tunnels, and on what does not scroll
/// logically.
/// </summary>
public sealed class ScrolledPanelWheelTests
{
    /// <summary>
    /// The interface's members, so that each test's source compiles and holds only what it is about. <c>Rows</c> is the
    /// type under test, in a file of its own half.
    /// </summary>
    private const string Scrolled = """

        public abstract class Scrolled : Control, ILogicalScrollable
        {
            public bool CanHorizontallyScroll { get; set; }
            public bool CanVerticallyScroll { get; set; }
            public bool IsLogicalScrollEnabled => true;
            public Size ScrollSize => new(0, 20);
            public Size PageScrollSize => new(0, 100);
            public Size Extent => default;
            public Vector Offset { get; set; }
            public Size Viewport => default;
            public event EventHandler? ScrollInvalidated;
            public bool BringIntoView(Control target, Rect targetRect) => false;
            public Control? GetControlInDirection(NavigationDirection direction, Control? from) => null;
            public void RaiseScrollInvalidated(EventArgs e) => ScrollInvalidated?.Invoke(this, e);
        }
        """;

    private const string Usings = """
        using System;
        using Avalonia;
        using Avalonia.Controls;
        using Avalonia.Controls.Primitives;
        using Avalonia.Input;
        using Avalonia.Interactivity;
        using Avalonia.VisualTree;

        """;

    private static Task Run(string source) => AvaloniaReferences.Run<ScrolledPanelWheelAnalyzer>(Usings + source + Scrolled);

    /// <summary>The measured case: the panel notes the turn in its override and leaves the move to the presenter.</summary>
    [Fact]
    public async Task An_override_fires_at_its_name() =>
        await Run("""
            public sealed class Rows : Scrolled
            {
                private bool _wheel;

                protected override void {|BNCQ3009:OnPointerWheelChanged|}(PointerWheelEventArgs e)
                {
                    _wheel = true;
                    base.OnPointerWheelChanged(e);
                }
            }
            """);

    /// <summary>Every way of writing the type's own state, in the turn's own handler or a method it hands the turn to.</summary>
    [Fact]
    public async Task Each_way_of_keeping_a_note_fires() =>
        await Run("""
            public sealed class Counted : Scrolled
            {
                private int _notches;

                protected override void {|BNCQ3009:OnPointerWheelChanged|}(PointerWheelEventArgs e) => _notches++;
            }

            public sealed class Summed : Scrolled
            {
                private double _turned;

                protected override void {|BNCQ3009:OnPointerWheelChanged|}(PointerWheelEventArgs e) => _turned += e.Delta.Y;
            }

            public sealed class First : Scrolled
            {
                private Vector? _first;

                protected override void {|BNCQ3009:OnPointerWheelChanged|}(PointerWheelEventArgs e) => _first ??= e.Delta;
            }

            public sealed class InAProperty : Scrolled
            {
                public ulong LastWheel { get; private set; }

                protected override void {|BNCQ3009:OnPointerWheelChanged|}(PointerWheelEventArgs e) => LastWheel = e.Timestamp;
            }

            public sealed class InAMethod : Scrolled
            {
                private bool _wheel;

                private void Note(PointerWheelEventArgs e) => _wheel = true;

                protected override void {|BNCQ3009:OnPointerWheelChanged|}(PointerWheelEventArgs e) => Note(e);
            }

            public sealed class InAMethodHandedAPart : Scrolled
            {
                private Vector _last;

                private void Note(Vector delta) => _last = delta;

                protected override void {|BNCQ3009:OnPointerWheelChanged|}(PointerWheelEventArgs e) => Note(e.Delta);
            }

            public sealed class InALocalFunction : Scrolled
            {
                private bool _wheel;

                protected override void {|BNCQ3009:OnPointerWheelChanged|}(PointerWheelEventArgs e)
                {
                    Note(e);
                    void Note(PointerWheelEventArgs turn) => _wheel = true;
                }
            }

            public sealed class LeftUnhandledInSoManyWords : Scrolled
            {
                private bool _wheel;

                protected override void {|BNCQ3009:OnPointerWheelChanged|}(PointerWheelEventArgs e)
                {
                    _wheel = true;
                    e.Handled = false;
                }
            }
            """);

    /// <summary>A panel that acts on the turn itself: it misses the bars too, and no note of its is misled.</summary>
    [Fact]
    public async Task A_turn_that_is_or_may_be_marked_handled_is_silent() =>
        await Run("""
            public sealed class Scrolls : Scrolled
            {
                protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
                {
                    base.OnPointerWheelChanged(e);
                    Offset = new Vector(0, Offset.Y - e.Delta.Y);
                    e.Handled = true;
                }
            }

            public sealed class ZoomsByCtrl : Scrolled
            {
                private double _size = 12;

                protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
                {
                    if (e.KeyModifiers == KeyModifiers.Control)
                    {
                        _size += e.Delta.Y;
                        e.Handled = true;
                    }

                    base.OnPointerWheelChanged(e);
                }
            }

            public sealed class HandledWhereItMoved : Scrolled
            {
                protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
                {
                    Vector old = Offset;
                    Offset -= e.Delta;
                    e.Handled = old != Offset;
                }
            }

            public sealed class HandledInAMethod : Scrolled
            {
                private bool _wheel;

                private void Take(PointerWheelEventArgs turn) => turn.Handled = true;

                protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
                {
                    _wheel = true;
                    Take(e);
                }
            }

            public sealed class HandsItOut : Scrolled
            {
                private bool _wheel;

                public event EventHandler<PointerWheelEventArgs>? Turned;

                protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
                {
                    _wheel = true;
                    Turned?.Invoke(this, e);
                }
            }

            public class HandsItToAnOverride : Scrolled
            {
                private bool _wheel;

                protected virtual void Take(PointerWheelEventArgs e) { }

                protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
                {
                    _wheel = true;
                    Take(e);
                }
            }

            public sealed class LeavesItToItsBase : HandsItToAnOverride
            {
                private bool _wheel;

                protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
                {
                    _wheel = true;
                    base.OnPointerWheelChanged(e);
                }
            }
            """);

    /// <summary>What the public panels do beside zooming and scrolling: nothing, or a tooltip or a hover cleared.</summary>
    [Fact]
    public async Task A_handler_that_keeps_nothing_is_silent() =>
        await Run("""
            public sealed class Nothing : Scrolled
            {
                protected override void OnPointerWheelChanged(PointerWheelEventArgs e) => base.OnPointerWheelChanged(e);
            }

            public sealed class Clears : Scrolled
            {
                private object? _hovered = new();
                private Point _at;
                private bool _tip = true;

                protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
                {
                    _hovered = null;
                    _at = default;
                    _tip = false;
                    base.OnPointerWheelChanged(e);
                }
            }

            public sealed class WritesAnothers : Scrolled
            {
                private readonly Border _tip = new();

                protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
                {
                    double turned = 0;
                    turned += e.Delta.Y;
                    _tip.Opacity = turned;
                    InvalidateVisual();
                }
            }

            public sealed class Later : Scrolled
            {
                private bool _wheel;

                protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
                {
                    Action later = () => _wheel = true;
                }

                public void Elsewhere() => _wheel = true;
            }

            public sealed class KnownElsewhere : Scrolled
            {
                public KnownElsewhere(EventHandler<PointerWheelEventArgs> handler) => PointerWheelChanged += handler;
            }
            """);

    [Fact]
    public async Task A_handler_on_the_type_itself_fires_in_each_spelling() =>
        await Run("""
            public sealed class ByEvent : Scrolled
            {
                public ByEvent() => {|BNCQ3009:PointerWheelChanged += OnWheel|};

                private bool _wheel;

                private void OnWheel(object? sender, PointerWheelEventArgs e) => _wheel = true;
            }

            public sealed class ByLambda : Scrolled
            {
                private bool _wheel;

                public ByLambda() => {|BNCQ3009:PointerWheelChanged += (_, _) => _wheel = true|};
            }

            public sealed class ByAddHandler : Scrolled
            {
                public ByAddHandler() => {|BNCQ3009:AddHandler(PointerWheelChangedEvent, OnWheel)|};

                private bool _wheel;

                private void OnWheel(object? sender, PointerWheelEventArgs e) => _wheel = true;
            }

            public sealed class ByDisposable : Scrolled
            {
                private readonly IDisposable _held;

                public ByDisposable() => _held = {|BNCQ3009:this.AddDisposableHandler(PointerWheelChangedEvent, OnWheel)|};

                private bool _wheel;

                private void OnWheel(object? sender, PointerWheelEventArgs e) => _wheel = true;
            }

            public sealed class ByClass : Scrolled
            {
                static ByClass() => {|BNCQ3009:PointerWheelChangedEvent.AddClassHandler<ByClass>((rows, e) => rows.OnWheel(e))|};

                private bool _wheel;

                private void OnWheel(PointerWheelEventArgs e) => _wheel = true;
            }
            """);

    /// <summary>Measured: a tunnelling handler on the panel heard what the override heard, and nothing over the bar.</summary>
    [Fact]
    public async Task Tunnelling_on_the_type_itself_is_no_cure() =>
        await Run("""
            public sealed class Rows : Scrolled
            {
                public Rows() => {|BNCQ3009:this.AddHandler(PointerWheelChangedEvent, OnWheel, RoutingStrategies.Tunnel)|};

                private bool _wheel;

                private void OnWheel(object? sender, PointerWheelEventArgs e) => _wheel = true;

                protected override void {|BNCQ3009:OnPointerWheelChanged|}(PointerWheelEventArgs e) => Offset = e.Delta;
            }

            public sealed class ByClass : Scrolled
            {
                static ByClass() => {|BNCQ3009:PointerWheelChangedEvent.AddClassHandler<ByClass>((rows, e) => rows._wheel = true, RoutingStrategies.Tunnel)|};

                private bool _wheel;
            }
            """);

    /// <summary>The fix the gotchas give, and the same through a local, beside an override and on both routes.</summary>
    [Fact]
    public async Task Tunnelling_on_the_scroll_viewer_is_silent() =>
        await Run("""
            public sealed class Rows : Scrolled
            {
                private ScrollViewer? _viewer;

                protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
                {
                    base.OnAttachedToVisualTree(e);
                    _viewer = this.FindAncestorOfType<ScrollViewer>();
                    _viewer?.AddHandler(PointerWheelChangedEvent, OnWheel, RoutingStrategies.Tunnel);
                }

                private void OnWheel(object? sender, PointerWheelEventArgs e) => e.Handled = true;

                protected override void OnPointerWheelChanged(PointerWheelEventArgs e) => Offset = e.Delta;
            }

            public sealed class BothRoutes : Scrolled
            {
                public void Hook(ScrollViewer viewer) =>
                    viewer.AddHandler(InputElement.PointerWheelChangedEvent, (_, e) => e.Handled = true, RoutingStrategies.Tunnel | RoutingStrategies.Bubble);

                protected override void OnPointerWheelChanged(PointerWheelEventArgs e) => Offset = e.Delta;
            }

            public sealed class ForEveryViewer : Scrolled
            {
                static ForEveryViewer() => PointerWheelChangedEvent.AddClassHandler<ScrollViewer>((viewer, e) => { }, RoutingStrategies.Tunnel);

                protected override void OnPointerWheelChanged(PointerWheelEventArgs e) => Offset = e.Delta;
            }
            """);

    /// <summary>A handler of the viewer's that bubbles hears a turn only after the presenter has acted on it.</summary>
    [Fact]
    public async Task What_does_not_tunnel_or_is_not_the_wheel_is_no_cure() =>
        await Run("""
            public sealed class Rows : Scrolled
            {
                public void Hook(ScrollViewer viewer)
                {
                    viewer.AddHandler(PointerWheelChangedEvent, OnWheel);
                    viewer.AddHandler(PointerPressedEvent, (_, _) => { }, RoutingStrategies.Tunnel);
                    viewer.RemoveHandler(PointerWheelChangedEvent, OnWheel);
                }

                private bool _wheel;

                private void OnWheel(object? sender, PointerWheelEventArgs e) => _wheel = true;

                protected override void {|BNCQ3009:OnPointerWheelChanged|}(PointerWheelEventArgs e) => Offset = e.Delta;
            }
            """);

    [Fact]
    public async Task A_base_type_that_tunnels_cures_the_types_derived_from_it() =>
        await Run("""
            public abstract class Hooked : Scrolled
            {
                protected void Hook(ScrollViewer viewer) => viewer.AddHandler(PointerWheelChangedEvent, (_, _) => { }, RoutingStrategies.Tunnel);
            }

            public sealed class Rows : Hooked
            {
                protected override void OnPointerWheelChanged(PointerWheelEventArgs e) => Offset = e.Delta;
            }

            public sealed class Bare : Scrolled
            {
                protected override void {|BNCQ3009:OnPointerWheelChanged|}(PointerWheelEventArgs e) => Offset = e.Delta;
            }
            """);

    [Fact]
    public async Task A_cure_in_the_types_other_half_counts() =>
        await Run("""
            public sealed partial class Rows : Scrolled
            {
                protected override void OnPointerWheelChanged(PointerWheelEventArgs e) => Offset = e.Delta;
            }

            public sealed partial class Rows
            {
                public void Hook(ScrollViewer viewer) => viewer.AddHandler(PointerWheelChangedEvent, (_, _) => { }, RoutingStrategies.Tunnel);
            }
            """);

    /// <summary>What no <c>ScrollViewer</c> scrolls by its own offset, what listens elsewhere, and a method of the same name.</summary>
    [Fact]
    public async Task What_does_not_scroll_logically_or_hears_another_is_silent() =>
        await Run("""
            public sealed class Zoomed : Control
            {
                private Vector _turned;

                public Zoomed() => PointerWheelChanged += (_, e) => _turned = e.Delta;

                protected override void OnPointerWheelChanged(PointerWheelEventArgs e) => _turned = e.Delta;
            }

            public sealed class Listener : Scrolled
            {
                public Listener(Control other)
                {
                    other.PointerWheelChanged += (_, _) => _wheel = true;
                    other.AddHandler(PointerWheelChangedEvent, (_, _) => _wheel = true);
                    PointerPressed += (_, _) => _wheel = true;
                    AddHandler(PointerPressedEvent, (_, _) => _wheel = true);
                    PointerWheelChanged -= OnWheel;
                    PointerWheelChangedEvent.AddClassHandler<ScrollViewer>((_, _) => _wheel = true);
                }

                private bool _wheel;

                private void OnWheel(object? sender, PointerWheelEventArgs e) => _wheel = true;

                public void OnPointerWheelChanged(int notches) { }
            }
            """);

    private const string Override = Usings + """
        public sealed class Rows : Scrolled
        {
            protected override void OnPointerWheelChanged(PointerWheelEventArgs e) => Offset = e.Delta;
        }
        """ + Scrolled;

    [Fact]
    public async Task The_message_names_the_type_and_the_fix()
    {
        Plain.Run run = await Plain.Analyze(new ScrolledPanelWheelAnalyzer(), Override, await AvaloniaReferences.References());

        Assert.Empty(run.Errors);
        Diagnostic found = Assert.Single(run.Diagnostics);
        string message = found.GetMessage(System.Globalization.CultureInfo.InvariantCulture);
        Assert.StartsWith("Rows sets 'Offset' on a turn of the mouse wheel and leaves the turn unhandled", message, StringComparison.Ordinal);
        Assert.Contains("RoutingStrategies.Tunnel", message, StringComparison.Ordinal);
    }

    /// <summary>Inert is a count of registered actions, not silence: a rule whose gate is forced open is silent here too.</summary>
    [Fact]
    public async Task Without_Avalonia_the_rule_registers_nothing()
    {
        Plain.Run inert = await Plain.Analyze(new ScrolledPanelWheelAnalyzer(), Override, await Plain.Net80());
        Plain.Run control = await Plain.Analyze(new ScrolledPanelWheelAnalyzer(), Override, await AvaloniaReferences.References());

        Assert.Equal(0, inert.Registrations);
        Assert.Empty(inert.Diagnostics);
        Assert.True(control.Registrations > 0, "In scope, the rule registered nothing, so a zero proves nothing.");
        Assert.Single(control.Diagnostics);
    }
}
