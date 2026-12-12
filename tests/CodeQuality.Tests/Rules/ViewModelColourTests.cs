using System.Collections.Immutable;
using Bennewitz.Ninja.CodeQuality.Rules;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace CodeQuality.Tests.Rules;

/// <summary>
/// BNCQ1014 fires on a view-model that names a colour, by a hex string in each spelling C# has or with Avalonia's, WPF's
/// or MAUI's colour types, once where a hex string is handed to a call it reports, in each kind of view-model
/// plans/00018 decision 3 names; and stays silent on a string that
/// only holds a colour, on a theme lookup, outside a view-model, in a file a tool wrote, where nothing could be a
/// view-model, and in a test project.
/// </summary>
/// <remarks>
/// ⚠ <b>The colour types are stand-ins</b>, named as each framework's are and holding the members its reference
/// assemblies list, read on 2026-12-08: Avalonia 12.1.3's <c>Avalonia.Base</c>, WPF's <c>PresentationCore</c> from the
/// 10.0.15 reference pack, and MAUI 10's <c>Microsoft.Maui.Graphics</c> and <c>Microsoft.Maui.Controls</c>; and on
/// 2026-12-11, Avalonia's two solid brushes' constructors and MAUI 10.0.20's <c>Color</c> conversion from <c>Vector4</c>,
/// its only one. The rule finds them by full name, as it finds the real ones.
/// </remarks>
public sealed class ViewModelColourTests
{
    private const string Avalonia = """
        namespace Avalonia.Media
        {
            public readonly struct Color
            {
                public Color(byte a, byte r, byte g, byte b) { }
                public static Color FromArgb(byte a, byte r, byte g, byte b) => default;
                public static Color FromRgb(byte r, byte g, byte b) => default;
                public static Color FromUInt32(uint value) => default;
                public static Color Parse(string s) => default;
                public static bool TryParse(string s, out Color color) { color = default; return false; }
                public static HslColor ToHsl(byte a, byte r, byte g, byte b) => default;
            }

            public readonly struct HslColor { }

            public interface IImmutableSolidColorBrush { }

            public sealed class Colors
            {
                public static Color Orange => default;
            }

            public static class Brushes
            {
                public static IImmutableSolidColorBrush Orange => null!;
            }

            public sealed class SolidColorBrush
            {
                public SolidColorBrush() { }
                public SolidColorBrush(Color color, double opacity = 1) { }
                public SolidColorBrush(uint color) { }
            }
        }

        namespace Avalonia.Media.Immutable
        {
            public sealed class ImmutableSolidColorBrush : Avalonia.Media.IImmutableSolidColorBrush
            {
                public ImmutableSolidColorBrush(Avalonia.Media.Color color, double opacity = 1, object? transform = null) { }
                public ImmutableSolidColorBrush(uint color) { }
            }
        }
        """;

    private const string Wpf = """
        namespace System.Windows.Media
        {
            public struct Color
            {
                public byte A { get; set; }
                public byte R { get; set; }
                public byte G { get; set; }
                public byte B { get; set; }
                public static Color FromArgb(byte a, byte r, byte g, byte b) => default;
                public static Color FromRgb(byte r, byte g, byte b) => default;
                public static Color FromScRgb(float a, float r, float g, float b) => default;
                public static Color FromValues(float[] values, System.Uri profile) => default;
                public static Color FromAValues(float a, float[] values, System.Uri profile) => default;
                public static Color Add(Color first, Color second) => default;
                public static Color Multiply(Color color, float coefficient) => default;
            }

            public sealed class SolidColorBrush { }

            public sealed class Colors
            {
                public static Color Orange => default;
            }

            public sealed class Brushes
            {
                public static SolidColorBrush Orange => null!;
            }
        }
        """;

    private const string Maui = """
        namespace Microsoft.Maui.Graphics
        {
            public class Color
            {
                public Color() { }
                public Color(float red, float green, float blue) { }
                public Color(byte red, byte green, byte blue) { }
                public Color(int red, int green, int blue, int alpha) { }
                public Color(System.Numerics.Vector4 color) { }
                public static implicit operator Color(System.Numerics.Vector4 color) => new(color);
                public static Color FromArgb(string colorAsHex) => new();
                public static Color FromHex(string colorAsArgbHex) => new();
                public static Color FromHsla(double h, double s, double l, double a) => new();
                public static Color FromHsv(int h, int s, int v) => new();
                public static Color FromHsva(int h, int s, int v, int a) => new();
                public static Color FromInt(int argb) => new();
                public static Color FromRgb(int red, int green, int blue) => new();
                public static Color FromRgba(string colorAsHex) => new();
                public static Color FromUint(uint argb) => new();
                public static Color Parse(string value) => new();
                public static bool TryParse(string value, out Color color) { color = new(); return false; }
            }

            public static class Colors
            {
                public static readonly Color Orange = new();
            }
        }

        namespace Microsoft.Maui.Controls
        {
            public class Brush
            {
                public static Brush Default => null!;
                public static SolidColorBrush Orange => null!;
            }

            public class SolidColorBrush : Brush { }
        }
        """;

    private static Task Run(string source, params string[] standIns)
    {
        var test = new RuleTest<ViewModelColourAnalyzer>(source);
        foreach (string standIn in standIns)
        {
            test.TestState.Sources.Add(standIn);
        }

        return test.Run();
    }

    /// <summary>Each spelling C# has for a string constant whose whole value is a hex colour, by decision 4.</summary>
    [Fact]
    public async Task Each_spelling_of_a_hex_string_fires() =>
        await Run(""""
            internal sealed class KindViewModel
            {
                private const string Warning = {|BNCQ1014:"#F57C00"|};
                private static readonly string Interpolated = {|BNCQ1014:$"#{"F57C00"}"|};
                private static readonly string Wrapped = {|BNCQ1014:$"{"#F57C00"}"|};

                public string Three => {|BNCQ1014:"#FFF"|};
                public string Four => {|BNCQ1014:"#FFFA"|};
                public string Six => {|BNCQ1014:"#ff7c00"|};
                public string Eight => {|BNCQ1014:"#80F57C00"|};
                public string Verbatim => {|BNCQ1014:@"#F57C00"|};
                public string Raw => {|BNCQ1014:"""#F57C00"""|};
                public string Joined => {|BNCQ1014:"#F5" + "7C00"|};
                public System.ReadOnlySpan<byte> Utf8 => {|BNCQ1014:"#F57C00"u8|};
                public string Named => Warning;

                public string Pick(string kind) => kind switch
                {
                    "warning" => {|BNCQ1014:"#F57C00"|},
                    _ => Interpolated,
                };
            }
            """");

    /// <summary>A string that only holds a colour among other text, or is not one, names none.</summary>
    [Fact]
    public async Task A_string_that_is_not_wholly_a_hex_colour_stays_silent() =>
        await Run("""
            internal sealed class KindViewModel
            {
                public string Message => "Colour #F57C00 failed contrast";
                public string Quoted => "\"#F57C00\"";
                public string Five => "#F57C0";
                public string Seven => "#F57C00A";
                public string Letters => "#GGG";
                public string Bare => "F57C00";
                public string Word => "Face";
                public string Hash => "#";
                public string Computed(string digits) => "#" + digits;
            }
            """);

    /// <summary>Avalonia's colour types, by decision 5: its constructor, its making methods, and Colors and Brushes.</summary>
    [Fact]
    public async Task Each_Avalonia_colour_member_fires() =>
        await Run("""
            using Avalonia.Media;

            internal sealed class KindViewModel
            {
                public object[] All() =>
                [
                    {|BNCQ1014:new Color(255, 245, 124, 0)|},
                    {|BNCQ1014:Color.FromArgb(255, 245, 124, 0)|},
                    {|BNCQ1014:Color.FromRgb(245, 124, 0)|},
                    {|BNCQ1014:Color.FromUInt32(0xFFF57C00)|},
                    {|BNCQ1014:Color.Parse("Orange")|},
                    {|BNCQ1014:Color.TryParse("Orange", out _)|},
                    {|BNCQ1014:Colors.Orange|},
                    {|BNCQ1014:Brushes.Orange|},
                    Color.ToHsl(255, 245, 124, 0),
                ];
            }
            """,
            Avalonia);

    /// <summary>WPF's colour types: a <c>Color</c> made with its initializer, its <c>From…</c> methods, and Colors and Brushes; its arithmetic names none.</summary>
    [Fact]
    public async Task Each_WPF_colour_member_fires() =>
        await Run("""
            using System.Windows.Media;

            internal sealed class KindViewModel
            {
                public object[] All(Color existing) =>
                [
                    {|BNCQ1014:new Color { A = 255, R = 245, G = 124, B = 0 }|},
                    {|BNCQ1014:Color.FromArgb(255, 245, 124, 0)|},
                    {|BNCQ1014:Color.FromRgb(245, 124, 0)|},
                    {|BNCQ1014:Color.FromScRgb(1f, 1f, 0.5f, 0f)|},
                    {|BNCQ1014:Color.FromValues(new[] { 1f }, null!)|},
                    {|BNCQ1014:Color.FromAValues(1f, new[] { 1f }, null!)|},
                    {|BNCQ1014:Colors.Orange|},
                    {|BNCQ1014:Brushes.Orange|},
                    Color.Add(existing, existing),
                    Color.Multiply(existing, 0.5f),
                ];
            }
            """,
            Wpf);

    /// <summary>MAUI's colour types: <c>Color</c>'s constructors and making methods, <c>Colors</c>' fields, and <c>Brush</c>'s named brushes, not its <c>Default</c>.</summary>
    [Fact]
    public async Task Each_MAUI_colour_member_fires() =>
        await Run("""
            using Microsoft.Maui.Controls;
            using Microsoft.Maui.Graphics;

            internal sealed class KindViewModel
            {
                public object[] All() =>
                [
                    {|BNCQ1014:new Color(1f, 0.5f, 0f)|},
                    {|BNCQ1014:new Color((byte)245, (byte)124, (byte)0)|},
                    {|BNCQ1014:new Color(245, 124, 0, 255)|},
                    {|BNCQ1014:Color.FromArgb("FFF57C00")|},
                    {|BNCQ1014:Color.FromHex("F57C00")|},
                    {|BNCQ1014:Color.FromHsla(0.1, 1, 0.5, 1)|},
                    {|BNCQ1014:Color.FromHsv(30, 100, 96)|},
                    {|BNCQ1014:Color.FromHsva(30, 100, 96, 100)|},
                    {|BNCQ1014:Color.FromInt(-688128)|},
                    {|BNCQ1014:Color.FromRgb(245, 124, 0)|},
                    {|BNCQ1014:Color.FromRgba("F57C00FF")|},
                    {|BNCQ1014:Color.FromUint(0xFFF57C00)|},
                    {|BNCQ1014:Color.Parse("Orange")|},
                    {|BNCQ1014:Color.TryParse("Orange", out _)|},
                    {|BNCQ1014:Colors.Orange|},
                    {|BNCQ1014:Brush.Orange|},
                    Brush.Default,
                ];
            }
            """,
            Maui);

    /// <summary>
    /// A hex string handed straight to a call or a construction the rule reports is reported once, at the call, by the
    /// developer's decision of 2026-12-11; one handed to anything else is still reported itself.
    /// </summary>
    [Fact]
    public async Task A_hex_string_handed_to_a_colour_maker_is_reported_once_at_the_call() =>
        await Run("""
            internal sealed class KindViewModel
            {
                public object[] All() =>
                [
                    {|BNCQ1014:Avalonia.Media.Color.Parse("#F57C00")|},
                    {|BNCQ1014:Avalonia.Media.Color.TryParse("#F57C00", out _)|},
                    {|BNCQ1014:Avalonia.Media.Color.Parse("#F5" + "7C00")|},
                    {|BNCQ1014:Microsoft.Maui.Graphics.Color.FromArgb("#FFF57C00")|},
                    Show({|BNCQ1014:"#F57C00"|}),
                ];

                private static string Show(string text) => text;
            }
            """,
            Avalonia,
            Maui);

    /// <summary>
    /// Avalonia's solid brushes made from a colour packed in a <c>uint</c>, by the developer's decision of 2026-12-11;
    /// one made from a colour, or with none, names none of its own.
    /// </summary>
    [Fact]
    public async Task An_Avalonia_brush_made_from_a_packed_colour_fires() =>
        await Run("""
            using Avalonia.Media;
            using Avalonia.Media.Immutable;

            internal sealed class KindViewModel
            {
                public object[] All(Color existing, uint packed) =>
                [
                    {|BNCQ1014:new SolidColorBrush(0xFFF57C00)|},
                    {|BNCQ1014:new SolidColorBrush(packed)|},
                    {|BNCQ1014:new ImmutableSolidColorBrush(0xFFF57C00)|},
                    new SolidColorBrush(existing),
                    new SolidColorBrush(),
                    new ImmutableSolidColorBrush(existing, 0.5),
                ];
            }
            """,
            Avalonia);

    /// <summary>
    /// A conversion a colour type declares into itself, as MAUI's <c>Color</c> declares from <c>Vector4</c>, implicit or
    /// cast, by the developer's decision of 2026-12-11; a conversion another type declares, into a colour or into
    /// itself, is not one.
    /// </summary>
    [Fact]
    public async Task A_colour_types_own_conversion_fires() =>
        await Run("""
            using System.Numerics;
            using Microsoft.Maui.Graphics;

            internal readonly struct Shade
            {
                public static implicit operator Color(Shade shade) => Colors.Orange;
                public static implicit operator Shade(int level) => default;
            }

            internal sealed class KindViewModel
            {
                public Color Implicit => {|BNCQ1014:new Vector4(1f, 0.5f, 0f, 1f)|};
                public Color Cast => {|BNCQ1014:(Color)new Vector4(1f, 0.5f, 0f, 1f)|};
                public Color FromShade(Shade shade) => shade;
                public Shade FromLevel => 3;
                public Vector4 Plain => new Vector4(1f, 0.5f, 0f, 1f);
            }
            """,
            Maui);

    /// <summary>A brush the view-model looks up from the theme's resources names no colour.</summary>
    [Fact]
    public async Task A_theme_lookup_stays_silent() =>
        await Run("""
            using System.Collections.Generic;

            internal sealed class KindViewModel
            {
                private readonly IReadOnlyDictionary<string, object> resources;

                public KindViewModel(IReadOnlyDictionary<string, object> resources) => this.resources = resources;

                public object Warning => resources["AppWarningBrush"];
            }
            """);

    /// <summary>
    /// Decision 3's tests, each both ways: the name, the file, the folder, a base named as a view-model or a view-model
    /// base, and a type nested in a view-model; the same colour outside any of them is not reported.
    /// </summary>
    [Fact]
    public async Task Each_kind_of_view_model_fires_and_other_types_stay_silent()
    {
        var test = new RuleTest<ViewModelColourAnalyzer>("""
            internal sealed class KindViewModel
            {
                public string Colour => {|BNCQ1014:"#F57C00"|};

                internal sealed class Row
                {
                    public string Colour => {|BNCQ1014:"#F57C00"|};
                }
            }

            internal abstract class ShellViewModelBase { }

            internal sealed class StatusController : ShellViewModelBase
            {
                public string Colour => {|BNCQ1014:"#F57C00"|};
            }

            internal abstract class PaneViewModel { }

            internal sealed class GroupTab : PaneViewModel
            {
                public string Colour => {|BNCQ1014:"#F57C00"|};
            }

            internal static class Palette
            {
                public const string Warning = "#F57C00";
            }

            internal sealed class ViewModelHelper
            {
                public string Colour => "#F57C00";
            }
            """);
        test.TestState.Sources.Add(("/App/StatusViewModel.cs", """
            internal sealed class Status
            {
                public string Colour => {|BNCQ1014:"#F57C00"|};
            }
            """));
        test.TestState.Sources.Add(("/App/ViewModels/Entry.cs", """
            internal sealed class Entry
            {
                public string Colour => {|BNCQ1014:"#F57C00"|};
            }
            """));
        test.TestState.Sources.Add(("/App/MyViewModels/Other.cs", """
            internal sealed class Other
            {
                public string Colour => "#F57C00";
            }
            """));
        await test.Run();
    }

    /// <summary>A class that derives from an MVVM library's view-model base, found by full name, is a view-model.</summary>
    [Theory]
    [InlineData("CommunityToolkit.Mvvm", "CommunityToolkit.Mvvm.ComponentModel", "ObservableObject")]
    [InlineData("CommunityToolkit.Mvvm", "CommunityToolkit.Mvvm.ComponentModel", "ObservableRecipient")]
    [InlineData("CommunityToolkit.Mvvm", "CommunityToolkit.Mvvm.ComponentModel", "ObservableValidator")]
    [InlineData("ReactiveUI", "ReactiveUI", "ReactiveObject")]
    public async Task A_class_on_an_MVVM_librarys_base_fires(string assembly, string ns, string baseName)
    {
        ImmutableArray<MetadataReference> net = await Plain.Net80();
        MetadataReference library = Library(assembly, $"namespace {ns} {{ public abstract class {baseName} {{ }} }}", net);
        string source = $$"""
            internal sealed class SharedScopeContext : {{ns}}.{{baseName}}
            {
                public string Colour => "#F57C00";
            }
            """;

        Plain.Run run = await Plain.Analyze(new ViewModelColourAnalyzer(), source, [.. net, library]);

        Assert.Empty(run.Errors);
        Assert.Single(run.Diagnostics);
    }

    /// <summary>A type of the same name in another namespace is no library's base.</summary>
    [Fact]
    public async Task A_base_named_as_a_librarys_in_another_namespace_stays_silent()
    {
        ImmutableArray<MetadataReference> net = await Plain.Net80();
        MetadataReference library = Library("CommunityToolkit.Mvvm", "namespace CommunityToolkit.Mvvm.ComponentModel { public abstract class ObservableObject { } }", net);
        const string source = """
            namespace Mine
            {
                internal abstract class ObservableObject { }

                internal sealed class SharedScopeContext : ObservableObject
                {
                    public string Colour => "#F57C00";
                }
            }
            """;

        Plain.Run run = await Plain.Analyze(new ViewModelColourAnalyzer(), source, [.. net, library]);

        Assert.Empty(run.Errors);
        Assert.Empty(run.Diagnostics);
        Assert.True(run.Registrations > 0, "The rule registered nothing, so its silence proves nothing.");
    }

    /// <summary>Nothing is reported in a file a tool wrote, by its header or by its name.</summary>
    [Fact]
    public async Task Generated_code_is_not_reported()
    {
        const string header = """
            // <auto-generated/>
            internal sealed partial class KindViewModel
            {
                public string Header => "#F57C00";
            }
            """;
        const string named = """
            internal sealed partial class KindViewModel
            {
                public string Named => "#F57C00";
            }
            """;
        const string own = """
            internal sealed partial class KindViewModel
            {
                public string Own => "#F57C00";
            }
            """;

        Plain.Run run = await Plain.Analyze(new ViewModelColourAnalyzer(), [("/Header.cs", header), ("/KindViewModel.g.cs", named), ("/Own.cs", own)], await Plain.Net80());

        Assert.Empty(run.Errors);
        Diagnostic finding = Assert.Single(run.Diagnostics);
        Assert.Equal("/Own.cs", finding.Location.SourceTree?.FilePath);
    }

    /// <summary>
    /// A body written by hand in a partial method whose generated half carries <c>[GeneratedCode]</c>, as an MVVM
    /// Toolkit <c>On…Changed</c> hook is, which Roslyn takes for generated code, is read: only a file a tool wrote is
    /// left out.
    /// </summary>
    [Fact]
    public async Task A_hand_written_hook_Roslyn_takes_for_generated_fires()
    {
        var test = new RuleTest<ViewModelColourAnalyzer>("""
            public sealed partial class KindViewModel
            {
                private string colour = "";

                partial void OnKindChanged(string value) => colour = {|BNCQ1014:"#F57C00"|};
            }
            """);
        test.TestState.Sources.Add(("/obj/KindViewModel.g.cs", """
            // <auto-generated/>
            public sealed partial class KindViewModel
            {
                [System.CodeDom.Compiler.GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.4.2")]
                partial void OnKindChanged(string value);
            }
            """));
        await test.Run();
    }

    /// <summary>A view-model base alone, with no type named as a view-model, opens the gate, by decision 2.</summary>
    [Fact]
    public async Task A_view_model_base_alone_opens_the_gate() =>
        await Run("""
            internal abstract class ShellViewModelBase { }

            internal sealed class StatusController : ShellViewModelBase
            {
                public string Colour => {|BNCQ1014:"#F57C00"|};
            }
            """);

    /// <summary>
    /// A view-model written on <c>INotifyPropertyChanged</c>, in a project that references no UI framework and no MVVM
    /// library, opens the gate, by decision 2.
    /// </summary>
    [Fact]
    public async Task A_hand_written_view_model_with_no_framework_fires() =>
        await Run("""
            using System.ComponentModel;

            internal sealed class SaveChangeEntryViewModel : INotifyPropertyChanged
            {
                public event PropertyChangedEventHandler? PropertyChanged;

                public string KindBackground => {|BNCQ1014:"#F57C00"|};
            }
            """);

    /// <summary>The message names what names the colour and the view-model, and the fix.</summary>
    [Fact]
    public async Task The_message_names_the_colour_the_view_model_and_the_fix()
    {
        Plain.Run run = await Plain.Analyze(new ViewModelColourAnalyzer(), Hex, await Plain.Net80());

        Assert.Empty(run.Errors);
        string message = Assert.Single(run.Diagnostics).GetMessage(System.Globalization.CultureInfo.InvariantCulture);
        Assert.StartsWith("The string \"#F57C00\" names a colour in the view-model App.KindViewModel,", message, StringComparison.Ordinal);
        Assert.Contains("token in each theme variant", message, StringComparison.Ordinal);
        Assert.Contains("converter", message, StringComparison.Ordinal);
    }

    private const string Hex = """
        namespace App
        {
            internal sealed class KindViewModel
            {
                public string Colour => "#F57C00";
            }
        }
        """;

    /// <summary>On by default, as a warning, by decision 1.</summary>
    [Fact]
    public async Task By_default_a_colour_is_a_warning()
    {
        Plain.Run run = await Plain.Analyze(new ViewModelColourAnalyzer(), Hex, await Plain.Net80());

        Assert.Empty(run.Errors);
        Diagnostic finding = Assert.Single(run.Diagnostics);
        Assert.Equal(ViewModelColourAnalyzer.Id, finding.Id);
        Assert.Equal(DiagnosticSeverity.Warning, finding.Severity);
    }

    /// <summary>Where no path, type name or library could hold a view-model, nothing is registered.</summary>
    [Fact]
    public async Task Where_nothing_could_be_a_view_model_the_rule_registers_nothing()
    {
        const string plain = """
            namespace App
            {
                internal static class Palette
                {
                    public const string Warning = "#F57C00";
                }
            }
            """;

        Plain.Run inert = await Plain.Analyze(new ViewModelColourAnalyzer(), plain, await Plain.Net80());
        Plain.Run control = await Plain.Analyze(new ViewModelColourAnalyzer(), Hex, await Plain.Net80());

        Assert.Empty(inert.Errors);
        Assert.Equal(0, inert.Registrations);
        Assert.Empty(control.Errors);
        Assert.True(control.Registrations > 0, "In scope, the rule registered nothing, so a zero proves nothing.");
        Assert.Single(control.Diagnostics);
    }

    /// <summary>A path alone opens the gate, as does a reference to an MVVM library.</summary>
    [Fact]
    public async Task A_view_model_path_or_an_MVVM_library_opens_the_gate()
    {
        const string plain = """
            internal static class Palette
            {
                public const string Warning = "#F57C00";
            }
            """;
        ImmutableArray<MetadataReference> net = await Plain.Net80();

        Plain.Run byPath = await Plain.Analyze(new ViewModelColourAnalyzer(), [("/App/ViewModels/Palette.cs", plain)], net);
        Plain.Run byLibrary = await Plain.Analyze(new ViewModelColourAnalyzer(), plain, [.. net, Library("ReactiveUI", "namespace ReactiveUI { public abstract class ReactiveObject { } }", net)]);

        Assert.Empty(byPath.Errors);
        Assert.Single(byPath.Diagnostics);
        Assert.Empty(byLibrary.Errors);
        Assert.True(byLibrary.Registrations > 0, "A reference to ReactiveUI did not open the gate.");
        Assert.Empty(byLibrary.Diagnostics);
    }

    /// <summary>A test project, one that references xUnit v3 here, registers nothing.</summary>
    [Fact]
    public async Task In_a_test_project_the_rule_registers_nothing()
    {
        var references = await AvaloniaReferences.HeadlessXUnitReferences();
        Assert.Contains(references, reference => reference.Display is { } display && Path.GetFileNameWithoutExtension(display) == "xunit.v3.core");

        Plain.Run inert = await Plain.Analyze(new ViewModelColourAnalyzer(), Hex, references);
        Plain.Run control = await Plain.Analyze(new ViewModelColourAnalyzer(), Hex, await AvaloniaReferences.References());

        Assert.Empty(inert.Errors);
        Assert.Equal(0, inert.Registrations);
        Assert.True(control.Registrations > 0, "Outside a test project, the rule registered nothing, so a zero proves nothing.");
        Assert.Single(control.Diagnostics);
    }

    /// <summary>The real Avalonia's types are found as the stand-ins are.</summary>
    [Fact]
    public async Task The_real_Avalonia_colour_types_fire() =>
        await AvaloniaReferences.Run<ViewModelColourAnalyzer>("""
            using Avalonia.Media;

            internal sealed class KindViewModel
            {
                public object[] All() =>
                [
                    {|BNCQ1014:Color.FromRgb(245, 124, 0)|},
                    {|BNCQ1014:Colors.Orange|},
                    {|BNCQ1014:Brushes.Orange|},
                    {|BNCQ1014:new Color(255, 245, 124, 0)|},
                    {|BNCQ1014:Color.Parse("#F57C00")|},
                    {|BNCQ1014:new SolidColorBrush(0xFFF57C00)|},
                    {|BNCQ1014:new Avalonia.Media.Immutable.ImmutableSolidColorBrush(0xFFF57C00)|},
                ];
            }
            """);

    /// <summary>An assembly of the given name holding <paramref name="source"/>, as a library's would.</summary>
    private static MetadataReference Library(string assembly, string source, IEnumerable<MetadataReference> references) =>
        CSharpCompilation.Create(
            assembly,
            [CSharpSyntaxTree.ParseText(source, cancellationToken: TestContext.Current.CancellationToken)],
            references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary)).ToMetadataReference();
}
