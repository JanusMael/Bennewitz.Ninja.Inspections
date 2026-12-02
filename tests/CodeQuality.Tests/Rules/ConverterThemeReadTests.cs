using Bennewitz.Ninja.CodeQuality.Rules;
using Microsoft.CodeAnalysis;

namespace CodeQuality.Tests.Rules;

/// <summary>
/// BNCQ3006 fires on a converter whose <c>Convert</c> or <c>ConvertBack</c> reads the application's theme variant,
/// in its own body, in a method it calls that reads <c>Application.Current</c> itself, or wherever the application
/// is handed on; and stays silent on what reads only resources, on what takes the theme from the binding, and on
/// what is no converter.
/// </summary>
public sealed class ConverterThemeReadTests
{
    private static Task Run(string source) => AvaloniaReferences.Run<ConverterThemeReadAnalyzer>(source);

    /// <summary>The measured case, written here in this repository's own names: the variant read through a pattern variable in <c>Convert</c>.</summary>
    [Fact]
    public async Task A_converter_that_reads_the_variant_itself_fires() =>
        await Run("""
            using System;
            using System.Globalization;
            using Avalonia;
            using Avalonia.Data.Converters;
            using Avalonia.Media;

            public sealed class KindToBrush : IValueConverter
            {
                public object? {|BNCQ3006:Convert|}(object? value, Type targetType, object? parameter, CultureInfo culture)
                {
                    if (Application.Current is { } app
                        && app.Resources.TryGetResource("kind-brush", app.ActualThemeVariant, out object? found)
                        && found is IBrush brush)
                    {
                        return brush;
                    }

                    return Brushes.Gray;
                }

                public object? {|BNCQ3006:ConvertBack|}(object? value, Type targetType, object? parameter, CultureInfo culture)
                {
                    Application? app = Application.Current;
                    return app?.RequestedThemeVariant;
                }
            }
            """);

    /// <summary>
    /// One call down, a helper or a property's getter that reads <c>Application.Current</c> itself; and from there
    /// the application handed on through two more methods, as the second measured case hands it to the method that
    /// reads it.
    /// </summary>
    [Fact]
    public async Task A_read_in_a_helper_or_wherever_the_application_is_handed_fires() =>
        await Run("""
            using System;
            using System.Collections.Generic;
            using System.Globalization;
            using Avalonia;
            using Avalonia.Data.Converters;
            using Avalonia.Styling;

            public static class Brushes2
            {
                public static object Themed() => Application.Current!.ActualThemeVariant;

                public static object Tint()
                {
                    if (Application.Current is not { } app)
                    {
                        return "fallback";
                    }

                    return ColourFor(app, "key");
                }

                private static object ColourFor(Application app, string key) => Variant(key, app);

                private static ThemeVariant Variant(string key, Application application) => application.ActualThemeVariant;
            }

            public sealed class ByHelper : IValueConverter
            {
                public object? {|BNCQ3006:Convert|}(object? value, Type targetType, object? parameter, CultureInfo culture) => Brushes2.Themed();

                public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
            }

            public sealed class ByGetter : IValueConverter
            {
                private static object Current => Application.Current?.ActualThemeVariant ?? (object)"none";

                public object? {|BNCQ3006:Convert|}(object? value, Type targetType, object? parameter, CultureInfo culture) => Current;

                public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
            }

            public sealed class Handed : IMultiValueConverter
            {
                public object? {|BNCQ3006:Convert|}(IList<object?> values, Type targetType, object? parameter, CultureInfo culture) => Brushes2.Tint();
            }
            """);

    /// <summary>The message names the member and the method that reads it, when that is not the converter's own.</summary>
    [Fact]
    public async Task The_message_names_the_member_and_where_it_is_read()
    {
        const string source = """
            using System;
            using System.Globalization;
            using Avalonia;
            using Avalonia.Data.Converters;

            public static class Shades
            {
                public static object Pick() => Read(Application.Current!);

                private static object Read(Application app) => app.RequestedThemeVariant!;
            }

            public sealed class Shade : IValueConverter
            {
                public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => Shades.Pick();

                public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => null;
            }
            """;

        Plain.Run run = await Plain.Analyze(new ConverterThemeReadAnalyzer(), source, await AvaloniaReferences.References());

        Assert.Empty(run.Errors);
        string message = Assert.Single(run.Diagnostics).GetMessage(System.Globalization.CultureInfo.InvariantCulture);
        Assert.StartsWith("Shade.Convert reads Application.RequestedThemeVariant in Shades.Read,", message, StringComparison.Ordinal);
    }

    /// <summary>
    /// What reads only resources, which measured readable on any thread; what takes the theme from its values; a
    /// read on another object; a read two calls down that the converter does not hand the application to; a read
    /// behind a virtual method; and a theme read outside any converter.
    /// </summary>
    [Fact]
    public async Task Resources_values_and_what_is_not_followed_stay_silent() =>
        await Run("""
            using System;
            using System.Collections.Generic;
            using System.Globalization;
            using Avalonia;
            using Avalonia.Controls;
            using Avalonia.Data.Converters;
            using Avalonia.Styling;

            public sealed class ResourcesOnly : IValueConverter
            {
                public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
                {
                    Application? app = Application.Current;
                    app?.Resources.TryGetResource("key", ThemeVariant.Dark, out value);
                    return app?.TryGetResource("key", null, out object? flat) == true ? flat : app?.Styles.Count;
                }

                public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => null;
            }

            public sealed class FromValues : IMultiValueConverter
            {
                public object? Convert(IList<object?> values, Type targetType, object? parameter, CultureInfo culture) =>
                    values[1] is ThemeVariant variant && variant == ThemeVariant.Dark ? "dark" : "light";
            }

            public sealed class OtherObject : IValueConverter
            {
                public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
                    value is Control control ? control.ActualThemeVariant : null;

                public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => null;
            }

            public static class Deep
            {
                public static object? Outer() => Inner();

                public static object? Inner() => Application.Current?.ActualThemeVariant;
            }

            public sealed class TwoDown : IValueConverter
            {
                public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => Deep.Outer();

                public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => null;
            }

            public class Theme
            {
                public virtual object? Variant() => Application.Current?.ActualThemeVariant;
            }

            public sealed class Virtual : IValueConverter
            {
                private readonly Theme theme = new();

                public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => theme.Variant();

                public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => null;
            }

            public sealed class NotAConverter
            {
                public object? Convert(object? value) => Application.Current?.ActualThemeVariant;
            }
            """);

    [Fact]
    public async Task A_suppressed_finding_stays_silent() =>
        await Run("""
            using System;
            using System.Globalization;
            using Avalonia;
            using Avalonia.Data.Converters;

            public sealed class Suppressed : IValueConverter
            {
            #pragma warning disable BNCQ3006 // Only a binding calls this converter, and no test does.
                public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => Application.Current?.ActualThemeVariant;
            #pragma warning restore BNCQ3006

                public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => null;
            }
            """);

    [Fact]
    public async Task Generated_code_is_not_analyzed() =>
        await Run("""
            // <auto-generated/>
            using System;
            using System.Globalization;
            using Avalonia;
            using Avalonia.Data.Converters;

            public sealed class Generated : IValueConverter
            {
                public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => Application.Current?.ActualThemeVariant;

                public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => null;
            }
            """);

    private const string Reading = """
        using System;
        using System.Globalization;
        using Avalonia;
        using Avalonia.Data.Converters;

        public sealed class Reading : IValueConverter
        {
            public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => Application.Current?.ActualThemeVariant;

            public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => null;
        }
        """;

    /// <summary>On by default, as a warning, by plans/00015 decision 1.</summary>
    [Fact]
    public async Task By_default_a_converter_that_reads_the_theme_is_a_warning()
    {
        Plain.Run run = await Plain.Analyze(new ConverterThemeReadAnalyzer(), Reading, await AvaloniaReferences.References());

        Assert.Empty(run.Errors);
        Diagnostic finding = Assert.Single(run.Diagnostics);
        Assert.Equal(ConverterThemeReadAnalyzer.Id, finding.Id);
        Assert.Equal(DiagnosticSeverity.Warning, finding.Severity);
    }

    /// <summary>Where the compilation does not reference Avalonia.Base, nothing is registered.</summary>
    [Fact]
    public async Task Without_Avalonia_Base_the_rule_registers_nothing()
    {
        Plain.Run inert = await Plain.Analyze(new ConverterThemeReadAnalyzer(), Reading, await Plain.Net80());
        Plain.Run control = await Plain.Analyze(new ConverterThemeReadAnalyzer(), Reading, await AvaloniaReferences.References());

        Assert.Equal(0, inert.Registrations);
        Assert.Empty(inert.Diagnostics);
        Assert.Empty(control.Errors);
        Assert.True(control.Registrations > 0, "In scope, the rule registered nothing, so a zero proves nothing.");
        Assert.Single(control.Diagnostics);
    }
}
