namespace XamlQuality.ThemeRuntime.Tests;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Styling;
using Avalonia.Themes.Simple;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Semi.Avalonia;
using Xunit;

/// <summary>
/// What the rules that read markup alone say Avalonia does, measured headless: each claim a rule's finding rests on, and
/// each place it is silent for, so that a newer Avalonia that behaves otherwise fails here and not in a consumer's scan.
/// </summary>
public sealed class MarkupRuleFactsTests
{
    private const string Namespaces = "xmlns=\"https://github.com/avaloniaui\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\" "
        + "xmlns:local=\"using:XamlQuality.ThemeRuntime.Tests\"";

    private static readonly Color RingColour = Color.FromRgb(255, 0, 0);

    /// <summary>A class is set whatever it holds, and one a selector cannot spell is picked by no style.</summary>
    [AvaloniaTheory]
    [InlineData("primary", true)]
    [InlineData("_a-b_1", true)]
    [InlineData("größe", true)]
    [InlineData("scope/a", false)]
    [InlineData("a.b", false)]
    [InlineData("a:b", false)]
    [InlineData("2col", false)]
    [InlineData("-wide", false)]
    [InlineData("a#b", false)]
    [InlineData("a+b", false)]
    public void A_class_is_set_whatever_it_holds_and_picked_only_where_a_selector_can_spell_it(string name, bool picked)
    {
        var border = Load<Border>($"<Border {Namespaces} Classes=\"{name}\" />");
        Assert.Contains(name, border.Classes);

        Style? style = null;
        Exception? refused = Record.Exception(() => style = Load<Style>(
            $"<Style {Namespaces} Selector=\"Border.{name}\"><Setter Property=\"Opacity\" Value=\"0.5\" /></Style>"));
        bool applied = false;
        if (refused is null)
        {
            border.Styles.Add(style!);
            Show(border, _ => applied = border.Opacity == 0.5);
        }

        Assert.Equal(picked, applied);
    }

    /// <summary>A class set by an attached setter may start with a digit, which an XML name allows after the dot.</summary>
    [AvaloniaFact]
    public void A_class_after_Classes_is_the_rest_of_the_attributes_name()
    {
        Assert.Contains("2col", Load<Border>($"<Border {Namespaces} Classes.2col=\"True\" />").Classes);
        Assert.Contains("wide", Load<Border>($"<Border {Namespaces} Classes.wide=\"True\" />").Classes);
    }

    /// <summary>A flyout's presenter takes its classes from an attribute split as a control's is.</summary>
    [AvaloniaFact]
    public void A_flyouts_presenter_classes_are_set_whatever_they_hold() =>
        Assert.Equal(["scope/a", "wide"], Load<Flyout>($"<Flyout {Namespaces} FlyoutPresenterClasses=\"scope/a wide\" />").FlyoutPresenterClasses);

    /// <summary>The compiler refuses a path its data type does not hold, unless the markup asks for a binding it does not compile.</summary>
    [AvaloniaTheory]
    [InlineData("Text=\"{Binding Missing}\"", "", false)]
    [InlineData("Text=\"{CompiledBinding Missing}\"", "", false)]
    [InlineData("Text=\"{ReflectionBinding Missing}\"", "", true)]
    [InlineData("Text=\"{Binding Missing}\" x:CompileBindings=\"False\"", "", true)]
    [InlineData("Text=\"{Binding Missing}\"", "x:CompileBindings=\"False\"", true)]
    [InlineData("Text=\"{Binding Missing}\" x:CompileBindings=\"True\"", "x:CompileBindings=\"False\"", false)]
    [InlineData("Text=\"{CompiledBinding Missing}\"", "x:CompileBindings=\"False\"", false)]
    public void Only_a_binding_the_compiler_checks_refuses_a_path_that_is_not_there(string attributes, string around, bool loads)
    {
        string markup = $"<Border {Namespaces} x:DataType=\"local:Subject\" {around}><TextBlock {attributes} /></Border>";

        Assert.Equal(loads, Record.Exception(() => Load<Border>(markup)) is null);
    }

    /// <summary>
    /// The ring a control wears is the one its state gave it as focus arrived: it stays while the state changes. The states
    /// focus brings hold by then, so a ring asked for under one of those is the ring built.
    /// </summary>
    [AvaloniaTheory]
    [InlineData(":checked", false)]
    [InlineData(":focus", true)]
    [InlineData(":focus-visible", true)]
    [InlineData(":focus-within", true)]
    [InlineData(".marked", false)]
    public void A_focus_ring_is_built_once_from_the_state_focus_found(string condition, bool worn)
    {
        var toggle = Load<ToggleButton>(
            $"<ToggleButton {Namespaces}><ToggleButton.Styles>"
            + $"<Style Selector=\"ToggleButton\"><Setter Property=\"FocusAdorner\"><FocusAdornerTemplate><Border Name=\"Plain\" /></FocusAdornerTemplate></Setter></Style>"
            + $"<Style Selector=\"ToggleButton{condition}\"><Setter Property=\"FocusAdorner\"><FocusAdornerTemplate><Border Name=\"Conditional\" /></FocusAdornerTemplate></Setter></Style>"
            + "</ToggleButton.Styles></ToggleButton>");

        Show(toggle, window =>
        {
            toggle.Focus(NavigationMethod.Tab);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(worn ? "Conditional" : "Plain", Ring(toggle));

            toggle.IsChecked = true;
            toggle.Classes.Add("marked");
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(worn ? "Conditional" : "Plain", Ring(toggle));
        });
    }

    /// <summary>
    /// The same ring given to some controls of a type, or to one that cannot have focus, is not there when focus arrives, so a
    /// control checked while it has focus is left without it.
    /// </summary>
    [AvaloniaTheory]
    [InlineData("ToggleButton", true)]
    [InlineData("ToggleButton.accent", false)]
    [InlineData("ToggleButton:disabled", false)]
    public void A_ring_given_plainly_is_worn_whatever_the_state_and_one_given_to_some_is_not(string plain, bool worn)
    {
        var view = Load<UserControl>(
            $"<UserControl {Namespaces}><UserControl.Resources><FocusAdornerTemplate x:Key=\"R\"><Border Name=\"Given\" /></FocusAdornerTemplate></UserControl.Resources><UserControl.Styles>"
            + $"<Style Selector=\"{plain}\"><Setter Property=\"FocusAdorner\" Value=\"{{StaticResource R}}\" /></Style>"
            + "<Style Selector=\"ToggleButton:checked\"><Setter Property=\"FocusAdorner\" Value=\"{StaticResource R}\" /></Style></UserControl.Styles><ToggleButton /></UserControl>");
        var toggle = (ToggleButton)view.Content!;

        Show(view, _ =>
        {
            toggle.Focus(NavigationMethod.Tab);
            Dispatcher.UIThread.RunJobs();
            toggle.IsChecked = true;
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(worn, Ring(toggle) == "Given");
        });
    }

    /// <summary>
    /// A ring around a control of 40 px in an ancestor that clips 4 px outside it, so that the whole ring has room: which of its
    /// edges are drawn, the near ones <paramref name="near"/> from the control's corner and the far ones <paramref name="far"/>.
    /// Its root's margin moves the clip by its left and top.
    /// </summary>
    [AvaloniaTheory]
    [InlineData("<Border Margin=\"-4\" BorderThickness=\"2\" BorderBrush=\"#FF0000\" />", -3, 43, "left top")]
    [InlineData("<Border Margin=\"0,0,-4,-4\" BorderThickness=\"2\" BorderBrush=\"#FF0000\" />", 1, 43, "left top right bottom")]
    [InlineData("<Border Margin=\"4\" BorderThickness=\"2\" BorderBrush=\"#FF0000\" />", 5, 35, "left top right bottom")]
    [InlineData("<Panel><Border Margin=\"-4\" BorderThickness=\"2\" BorderBrush=\"#FF0000\" /></Panel>", -3, 43, "left top right bottom")]
    [InlineData("<Border Margin=\"-4\" AdornerLayer.IsClipEnabled=\"False\" BorderThickness=\"2\" BorderBrush=\"#FF0000\" />", -3, 43, "left top right bottom")]
    public void A_rings_root_margin_cuts_its_far_edges(string ring, int near, int far, string drawn)
    {
        var ancestor = Load<Border>(
            $"<Border {Namespaces} Width=\"48\" Height=\"48\" ClipToBounds=\"True\"><Border Width=\"40\" Height=\"40\">"
            + $"<AdornerLayer.Adorner>{ring}</AdornerLayer.Adorner></Border></Border>");

        Show(ancestor, window =>
        {
            Visual adorned = ancestor.Child!;
            (string Name, Point At)[] edges =
            [
                ("left", new Point(near, 20)), ("top", new Point(20, near)), ("right", new Point(far, 20)), ("bottom", new Point(20, far)),
            ];
            using WriteableBitmap frame = window.CaptureRenderedFrame()!;

            Assert.Equal(drawn, string.Join(' ', edges
                .Where(edge => Pixel(frame, adorned.TranslatePoint(edge.At, window)!.Value) == RingColour)
                .Select(edge => edge.Name)));
        });
    }

    /// <summary>A badge of 10 px aligned to a corner is drawn whole, though the margin that moves it over the corner is negative.</summary>
    [AvaloniaTheory]
    [InlineData("Right", "0,-4,-4,0", 34)]
    [InlineData("Left", "-4,-4,0,0", -4)]
    public void A_badge_over_a_corner_is_drawn_whole(string side, string margin, int left)
    {
        var ancestor = Load<Border>(
            $"<Border {Namespaces} Width=\"48\" Height=\"48\" ClipToBounds=\"True\"><Border Width=\"40\" Height=\"40\"><AdornerLayer.Adorner>"
            + $"<Border Width=\"10\" Height=\"10\" HorizontalAlignment=\"{side}\" VerticalAlignment=\"Top\" Margin=\"{margin}\" Background=\"#FF0000\" />"
            + "</AdornerLayer.Adorner></Border></Border>");

        Show(ancestor, window =>
        {
            using WriteableBitmap frame = window.CaptureRenderedFrame()!;
            int drawn = Enumerable.Range(0, 100).Count(index => Pixel(
                frame, ancestor.Child!.TranslatePoint(new Point(left + (index % 10) + 0.5, -4 + (index / 10) + 0.5), window)!.Value) == RingColour);

            Assert.Equal(100, drawn);
        });
    }

    /// <summary>A switch runs its command when it is tapped, and not when its knob is dragged across, which checks it all the same.</summary>
    [AvaloniaTheory]
    [InlineData("Simple")]
    [InlineData("Semi")]
    public void A_dragged_ToggleSwitch_is_checked_without_its_command(string theme)
    {
        int ran = 0;
        ToggleSwitch toggle = new() { Command = new Counter(() => ran++), KnobTransitions = null! };

        Show(toggle, window =>
        {
            Visual knob = toggle.GetVisualDescendants().OfType<Panel>().First(panel => panel.Name == "PART_MovingKnobs");
            Visual track = toggle.GetVisualDescendants().OfType<Panel>().First(panel => panel.Name == "PART_SwitchKnob");
            Point start = knob.TranslatePoint(new Point(knob.Bounds.Width / 2, knob.Bounds.Height / 2), window)!.Value;
            Point end = start + new Point(track.Bounds.Width + 10, 0);

            window.MouseDown(start, MouseButton.Left);
            window.MouseMove(start + new Point(6, 0));
            window.MouseMove(end);
            window.MouseUp(end, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal((true, 0), (toggle.IsChecked == true, ran));

            Point tap = toggle.TranslatePoint(new Point(toggle.Bounds.Width / 2, toggle.Bounds.Height / 2), window)!.Value;
            window.MouseDown(tap, MouseButton.Left);
            window.MouseUp(tap, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal((false, 1), (toggle.IsChecked == true, ran));
        }, theme);
    }

    /// <summary>
    /// At which places in a window a tooltip of each placement covers its control, with the default offset and with 0: above and
    /// below the default covers what 0 leaves clear, to a side neither covers it, and over it both do.
    /// </summary>
    [AvaloniaTheory]
    [InlineData("Top", "Center Bottom", "")]
    [InlineData("TopEdgeAlignedLeft", "Center Bottom", "")]
    [InlineData("TopEdgeAlignedRight", "Center Bottom", "")]
    [InlineData("Bottom", "Bottom", "")]
    [InlineData("BottomEdgeAlignedLeft", "Bottom", "")]
    [InlineData("BottomEdgeAlignedRight", "Bottom", "")]
    [InlineData("Left", "", "")]
    [InlineData("Right", "", "")]
    [InlineData("LeftEdgeAlignedTop", "", "")]
    [InlineData("LeftEdgeAlignedBottom", "", "")]
    [InlineData("RightEdgeAlignedTop", "", "")]
    [InlineData("RightEdgeAlignedBottom", "", "")]
    [InlineData("Center", "Top Center Bottom", "Top Center Bottom")]
    [InlineData("AnchorAndGravity", "Top Center Bottom", "Top Center Bottom")]
    public void A_tooltips_default_offset_covers_its_control_above_and_below(string placement, string unset, string zero)
    {
        Assert.Equal(unset, Covered(string.Empty));
        Assert.Equal(zero, Covered("ToolTip.VerticalOffset=\"0\""));

        string Covered(string offset)
        {
            List<string> covered = [];
            foreach (string at in (string[])["Top", "Center", "Bottom"])
            {
                var control = Load<Border>(
                    $"<Border {Namespaces} Width=\"40\" Height=\"30\" VerticalAlignment=\"{at}\" ToolTip.Placement=\"{placement}\" {offset}>"
                    + "<ToolTip.Tip><Border Width=\"20\" Height=\"20\" /></ToolTip.Tip></Border>");
                Show(control, window =>
                {
                    ToolTip.SetIsOpen(control, true);
                    Dispatcher.UIThread.RunJobs();
                    ToolTip tip = ((Control)ToolTip.GetTip(control)!).FindAncestorOfType<ToolTip>()!;
                    if (OnScreen(tip).Intersects(OnScreen(control)))
                    {
                        covered.Add(at);
                    }

                    ToolTip.SetIsOpen(control, false);
                });
            }

            return string.Join(' ', covered);
        }

        static PixelRect OnScreen(Control shown) => new(shown.PointToScreen(default), PixelSize.FromSize(shown.Bounds.Size, 1));
    }

    /// <summary>A tooltip's offset on a parent is not its child's.</summary>
    [AvaloniaFact]
    public void A_tooltips_offset_is_not_inherited()
    {
        Border child = new();
        Border parent = new() { Child = child };
        ToolTip.SetVerticalOffset(parent, 0);

        Show(parent, _ => Assert.Equal((0, 20), (ToolTip.GetVerticalOffset(parent), ToolTip.GetVerticalOffset(child))));
    }

    private static T Load<T>(string markup) => (T)AvaloniaRuntimeXamlLoader.Load(
        new RuntimeXamlLoaderDocument(markup),
        new RuntimeXamlLoaderConfiguration { LocalAssembly = typeof(MarkupRuleFactsTests).Assembly, UseCompiledBindingsByDefault = true });

    /// <summary>Shows <paramref name="content"/> in a window of its own under <paramref name="theme"/>, and runs <paramref name="read"/> on it.</summary>
    private static void Show(Control content, Action<Window> read, string theme = "Simple")
    {
        Application.Current!.Styles.Add(theme == "Semi" ? new SemiTheme() : new SimpleTheme());
        Window window = new() { Width = 200, Height = 200, Content = content };
        window.Show();
        try
        {
            Dispatcher.UIThread.RunJobs();
            read(window);
        }
        finally
        {
            window.Close();
        }
    }

    private static string? Ring(Visual adorned) =>
        AdornerLayer.GetAdornerLayer(adorned)!.Children.Single(child => AdornerLayer.GetAdornedElement(child) is not null).Name;

    private static Color Pixel(WriteableBitmap frame, Point at)
    {
        using ILockedFramebuffer buffer = frame.Lock();
        int pixel = Marshal.ReadInt32(buffer.Address, ((int)at.Y * buffer.RowBytes) + ((int)at.X * 4));
        byte[] bytes = BitConverter.GetBytes(pixel);
        return buffer.Format == PixelFormat.Bgra8888
            ? Color.FromRgb(bytes[2], bytes[1], bytes[0])
            : Color.FromRgb(bytes[0], bytes[1], bytes[2]);
    }

    private sealed class Counter(Action ran) : System.Windows.Input.ICommand
    {
        public event EventHandler? CanExecuteChanged
        {
            add { }
            remove { }
        }

        public bool CanExecute(object? parameter) => true;

        public void Execute(object? parameter) => ran();
    }
}

/// <summary>The data type the binding cases name, which holds no <c>Missing</c>.</summary>
public sealed class Subject
{
    public string Present => "present";
}
