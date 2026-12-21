namespace XamlQuality.ThemeRuntime.Tests;

using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data.Converters;
using Avalonia.Headless.XUnit;
using Avalonia.Logging;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Themes.Simple;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Xunit;

/// <summary>
/// What the rules that read a consumer's compiled code or its themes say Avalonia does, measured headless: each claim a rule's
/// finding rests on, and each place it is silent for, so that a newer Avalonia that behaves otherwise fails here and not in a
/// consumer's scan.
/// </summary>
public sealed class CompiledRuleFactsTests
{
    private const string Namespaces = "xmlns=\"https://github.com/avaloniaui\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\" "
        + "xmlns:local=\"using:XamlQuality.ThemeRuntime.Tests\"";

    /// <summary>An error an <c>IDataErrorInfo</c> reports never reaches the control; one an <c>INotifyDataErrorInfo</c> reports does.</summary>
    [AvaloniaTheory]
    [InlineData(typeof(AsksNobody), false)]
    [InlineData(typeof(Notifies), true)]
    [InlineData(typeof(ReportsBothWays), true)]
    public void Only_INotifyDataErrorInfo_is_asked_for_an_error(Type source, bool shown)
    {
        var box = Load<TextBox>($"<TextBox {Namespaces} x:DataType=\"local:{source.Name}\" Text=\"{{Binding Text}}\" />");
        box.DataContext = Activator.CreateInstance(source);

        Show(box, _ =>
        {
            Assert.Equal(shown, DataValidationErrors.GetHasErrors(box));
            box.Text = "typed";
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(shown, DataValidationErrors.GetHasErrors(box));
        });
    }

    /// <summary>What a binding is given decides, not the type its markup declares.</summary>
    [AvaloniaTheory]
    [InlineData(nameof(AsksNobody), typeof(ReportsBothWays), true)]
    [InlineData(nameof(IDeclaredErrors), typeof(DeclaredRow), true)]
    public void A_declared_type_shows_the_errors_of_a_derived_one_that_notifies(string declared, Type given, bool shown)
    {
        var box = Load<TextBox>($"<TextBox {Namespaces} x:DataType=\"local:{declared}\" Text=\"{{Binding Text}}\" />");
        box.DataContext = Activator.CreateInstance(given);

        Show(box, _ => Assert.Equal(shown, DataValidationErrors.GetHasErrors(box)));
    }

    /// <summary>
    /// What a template gives a part outranks what a style with no condition sets there, however the template writes it and
    /// wherever the style is; a style with a condition outranks it.
    /// </summary>
    [AvaloniaTheory]
    [InlineData("Background=\"{TemplateBinding Background}\"", "Panelled /template/ Border#Part", "Background", false)]
    [InlineData("Background=\"Red\"", "Panelled /template/ Border#Part", "Background", false)]
    [InlineData("Background=\"{DynamicResource Own}\"", "Panelled /template/ Border#Part", "Background", false)]
    [InlineData("Background=\"{StaticResource Own}\"", "Panelled /template/ Border#Part", "Background", false)]
    [InlineData("Background=\"{Binding $parent[local:Panelled].Background}\"", "Panelled /template/ Border#Part", "Background", false)]
    [InlineData("Border.Background=\"Red\"", "Panelled /template/ Border#Part", "(Border.Background)", false)]
    [InlineData("Background=\"Red\"", "Panelled#Named /template/ Border#Part", "Background", false)]
    [InlineData("Background=\"Red\"", "Panelled /template/ :is(Border)#Part", "Background", false)]
    [InlineData("Background=\"Red\"", "StackPanel > local|Panelled /template/ Border", "Background", false)]
    [InlineData("Background=\"Red\"", "Panelled:not(.never) /template/ Border#Part", "Background", true)]
    [InlineData("Background=\"Red\"", "Panelled.marked /template/ Border#Part", "Background", true)]
    [InlineData("Background=\"Red\"", "Panelled /template/ Border#Part:not(.never)", "Background", true)]
    [InlineData("", "Panelled /template/ Border#Part", "Background", true)]
    public void A_template_outranks_a_style_with_no_condition(string given, string selector, string property, bool applies)
    {
        selector = selector.Replace("local|Panelled", "Panelled", StringComparison.Ordinal).Replace("Panelled", "local|Panelled", StringComparison.Ordinal);
        Assert.Equal(applies, Painted(given, nested: "", outer: Setting(selector, property)));
    }

    /// <summary>A style nested in the theme ranks no higher: what its template gives the part outranks it as well.</summary>
    [AvaloniaTheory]
    [InlineData("^ /template/ Border#Part", false)]
    [InlineData("^.marked /template/ Border#Part", true)]
    public void A_template_outranks_a_style_nested_in_its_own_theme(string selector, bool applies) =>
        Assert.Equal(applies, Painted("Background=\"{TemplateBinding Background}\"", nested: Setting(selector, "Background"), outer: ""));

    /// <summary>A style in a container query outranks the template while its container's size answers the query.</summary>
    [AvaloniaTheory]
    [InlineData("min-width:10", true)]
    [InlineData("min-width:5000", false)]
    public void A_container_query_is_a_condition(string query, bool applies)
    {
        UserControl view = InAContainer(
            "<Border Name=\"Part\" Background=\"Red\" />",
            $"<ContainerQuery Name=\"c\" Query=\"{query}\">{Setting("local|Panelled /template/ Border#Part", "Background")}</ContainerQuery>");

        Show(view, _ => Assert.Equal(applies, (Part(view.GetVisualDescendants().OfType<Panelled>().Single()).Background as ISolidColorBrush)?.Color == Colors.Blue));
    }

    /// <summary>What stands first after <c>/template/</c> is the template's own, and what follows it may be what a presenter made.</summary>
    [AvaloniaTheory]
    [InlineData("TextBlock", "own")]
    [InlineData("ContentPresenter TextBlock", "shown")]
    [InlineData("ContentPresenter#Show > TextBlock", "shown")]
    public void A_selector_past_the_first_part_reaches_what_a_presenter_shows(string selector, string reached)
    {
        UserControl view = InAContainer(
            "<StackPanel><TextBlock Text=\"own\" /><ContentPresenter Name=\"Show\" Content=\"shown\" /></StackPanel>",
            Setting($"local|Panelled /template/ {selector}", "Background"));

        Show(view, _ => Assert.Equal([reached], view.GetVisualDescendants().OfType<TextBlock>()
            .Where(text => (text.Background as ISolidColorBrush)?.Color == Colors.Blue).Select(text => text.Text)));
    }

    /// <summary>A control given a theme of its own has that one's template, so a style its default theme outranks may apply.</summary>
    [AvaloniaFact]
    public void A_theme_a_control_is_given_brings_a_template_of_its_own()
    {
        UserControl view = InAContainer("<Border Name=\"Part\" Background=\"Red\" />", Setting("local|Panelled /template/ Border#Part", "Background"));
        ((Panelled)view.Content!).Theme = Load<ControlTheme>(
            $"<ControlTheme {Namespaces} TargetType=\"local:Panelled\"><Setter Property=\"Template\"><ControlTemplate><Border Name=\"Part\" /></ControlTemplate></Setter></ControlTheme>");

        Show(view, _ => Assert.Equal(Colors.Blue, (Part((Panelled)view.Content!).Background as ISolidColorBrush)?.Color));
    }

    /// <summary>A direct property holds what is set last, and the style is applied after the template.</summary>
    [AvaloniaFact]
    public void A_direct_property_holds_what_the_style_sets()
    {
        UserControl view = InAContainer(
            "<ListBox Name=\"Part\" SelectedIndex=\"0\"><ListBoxItem /><ListBoxItem /></ListBox>",
            "<Style Selector=\"local|Panelled /template/ ListBox#Part\"><Setter Property=\"SelectedIndex\" Value=\"1\" /></Style>");

        Show(view, _ => Assert.Equal(1, view.GetVisualDescendants().OfType<ListBox>().Single().SelectedIndex));
    }

    /// <summary>An attached property a template gives a part ranks as its own properties do.</summary>
    [AvaloniaTheory]
    [InlineData("", "Template")]
    [InlineData(":not(.never)", "Style")]
    public void A_name_a_template_gives_a_part_outranks_a_style_with_no_condition(string condition, string name)
    {
        Panelled control = Templated(
            "AutomationProperties.Name=\"Template\"", "",
            $"<Style Selector=\"local|Panelled{condition} /template/ Border#Part\"><Setter Property=\"AutomationProperties.Name\" Value=\"Style\" /></Style>");

        Show(Holding(control), _ => Assert.Equal(name, AutomationProperties.GetName(Part(control))));
    }

    /// <summary>
    /// A converter that only throws back is asked to at every edit, on a target that binds two-way unless told, and the edit
    /// never reaches the source. What the source is left with is the binding's kind: a compiled one leaves it alone, and a
    /// reflection one writes its type's default over it. Binding it asks nothing, and one way, nothing is asked at all.
    /// Avalonia 12.1.3 asked as the binding attached too, and a reflection binding wrote its default then.
    /// </summary>
    [AvaloniaTheory]
    [InlineData("Binding", "Number", "", 3, true)]
    [InlineData("Binding", "Number", ", Mode=Default", 3, true)]
    [InlineData("Binding", "Number", ", Mode=TwoWay", 3, true)]
    [InlineData("Binding", "Number", ", Mode=OneWay", 3, false)]
    [InlineData("Binding", "ReadOnly", "", 3, true)]
    [InlineData("ReflectionBinding", "Number", "", 0, true)]
    [InlineData("ReflectionBinding", "Number", ", Mode=OneWay", 3, false)]
    [InlineData("ReflectionBinding", "ReadOnly", "", 3, true)]
    public void A_converter_that_only_throws_back_loses_the_edit(string kind, string path, string mode, int left, bool warned)
    {
        Numbers numbers = new();
        var box = Load<TextBox>(
            $"<TextBox {Namespaces} x:DataType=\"local:Numbers\" Text=\"{{{kind} {path}, Converter={{x:Static local:OneWayOnly.Instance}}{mode}}}\" />");

        Warnings bound = Logged(() =>
        {
            box.DataContext = numbers;
            Dispatcher.UIThread.RunJobs();
        });
        Assert.Equal(3, path == "Number" ? numbers.Number : numbers.ReadOnly);
        Assert.True(bound.Count == 0, "bound: " + string.Join("\n", bound));

        Warnings edited = Logged(() => Show(box, _ =>
        {
            box.Text = "5";
            Dispatcher.UIThread.RunJobs();
        }));
        Assert.Equal(left, path == "Number" ? numbers.Number : numbers.ReadOnly);
        Assert.True(warned == edited.Count > 0, "edited: " + string.Join("\n", edited));
    }

    /// <summary>
    /// A value the source takes is shown and never converted back, whatever the binding's kind: only an edit is. Avalonia 12.1.3
    /// converted it back, and a reflection binding wrote its type's default over it, so its source held nothing else.
    /// </summary>
    [AvaloniaTheory]
    [InlineData("Binding")]
    [InlineData("ReflectionBinding")]
    public void A_converter_that_only_throws_back_is_not_asked_when_the_source_changes(string kind)
    {
        NotifyingNumber numbers = new();
        var box = Load<TextBox>(
            $"<TextBox {Namespaces} x:DataType=\"local:NotifyingNumber\" Text=\"{{{kind} Number, Converter={{x:Static local:OneWayOnly.Instance}}}}\" />");
        box.DataContext = numbers;

        Show(box, _ =>
        {
            Warnings changed = Logged(() =>
            {
                numbers.Number = 7;
                Dispatcher.UIThread.RunJobs();
            });
            Assert.Equal(7, numbers.Number);
            Assert.Equal("7", box.Text);
            Assert.True(changed.Count == 0, "changed: " + string.Join("\n", changed));
        });
    }

    /// <summary>A text that a block only shows binds one way, so its converter is never asked to convert back.</summary>
    [AvaloniaFact]
    public void A_target_that_binds_one_way_never_converts_back()
    {
        Numbers numbers = new();
        var block = Load<TextBlock>(
            $"<TextBlock {Namespaces} x:DataType=\"local:Numbers\" Text=\"{{Binding Number, Converter={{x:Static local:OneWayOnly.Instance}}}}\" />");

        Assert.Empty(Logged(() =>
        {
            block.DataContext = numbers;
            Show(block, _ => Assert.Equal("3", block.Text));
        }));
        Assert.Equal(3, numbers.Number);
    }

    /// <summary>
    /// A template binding writes back only where it says so, whatever its target binds by default, and through a converter that
    /// only throws back it leaves the control with nothing as soon as it is shown.
    /// </summary>
    [AvaloniaTheory]
    [InlineData("", "tag")]
    [InlineData(", Mode=TwoWay", null)]
    public void A_two_way_template_binding_loses_the_controls_value(string mode, string? left)
    {
        UserControl view = InAContainer($"<TextBox Text=\"{{TemplateBinding Tag, Converter={{x:Static local:OneWayOnly.Instance}}{mode}}}\" />", "");

        Show(view, _ => Assert.Equal(left, ((Panelled)view.Content!).Tag));
    }

    /// <summary>
    /// A step through a property that is null is logged, and no fallback keeps it quiet; a null-conditional one is not, and what it
    /// yields is logged only where the target takes no null and is given nothing for one.
    /// </summary>
    [AvaloniaTheory]
    [InlineData("Text=\"{Binding Line.Name}\"", true)]
    [InlineData("Text=\"{Binding Line.Name, FallbackValue=none}\"", true)]
    [InlineData("Text=\"{Binding Line.Name, TargetNullValue=none}\"", true)]
    [InlineData("Text=\"{Binding Line.Name, Converter={x:Static local:OneWayOnly.Instance}}\"", true)]
    [InlineData("Text=\"{Binding Line.Name, StringFormat=a{0}}\"", true)]
    [InlineData("Text=\"{ReflectionBinding Line.Name}\"", true)]
    [InlineData("Text=\"{Binding Held.Line.Name}\"", true)]
    [InlineData("Text=\"{Binding Line?.Name}\"", false)]
    [InlineData("Text=\"{Binding Line?.Inner.Name}\"", false)]
    [InlineData("Text=\"{Binding Line}\"", false)]
    [InlineData("IsVisible=\"{Binding Line?.Shown}\"", true)]
    [InlineData("IsVisible=\"{Binding Line?.Shown, FallbackValue=False}\"", true)]
    [InlineData("IsVisible=\"{Binding Line?.Shown, TargetNullValue=False}\"", false)]
    [InlineData("IsVisible=\"{Binding Line?.Shown, Converter={x:Static local:NullIsFalse.Instance}}\"", false)]
    [InlineData("IsVisible=\"{Binding !Line?.Shown}\"", true)]
    [InlineData("Width=\"{Binding Line?.Width}\"", true)]
    [InlineData("Text=\"{Binding Amount.Value}\"", true)]
    [InlineData("Tag=\"{Binding Line.Note, Mode=OneWayToSource}\"", false)]
    [InlineData("Tag=\"{Binding Line.Note, Mode=TwoWay}\"", true)]
    public void A_step_through_a_null_is_logged_unless_the_path_allows_it(string attribute, bool logged)
    {
        var block = Load<TextBlock>($"<TextBlock {Namespaces} x:DataType=\"local:Row\" {attribute} />");

        Warnings log = Logged(() =>
        {
            block.DataContext = new Row();
            Show(block, _ => { });
        });

        Assert.True(logged == log.Count > 0, string.Join("\n", log));
    }

    /// <summary>An ancestor's data context is typed by what that ancestor declares, and a path through it logs no more than the cast does.</summary>
    [AvaloniaTheory]
    [InlineData("$parent[UserControl].DataContext.Number")]
    [InlineData("$parent[UserControl].((local:Numbers)DataContext).Number")]
    public void A_path_through_an_ancestors_data_context_is_compiled_and_quiet(string path)
    {
        Assert.Empty(Logged(() =>
        {
            var view = Load<UserControl>($"<UserControl {Namespaces} x:DataType=\"local:Numbers\"><TextBlock Text=\"{{Binding {path}, Mode=OneWay}}\" /></UserControl>");
            view.DataContext = new Numbers();
            Show(view, _ => Assert.Equal("3", ((TextBlock)view.Content!).Text));
        }));

        Assert.ThrowsAny<Exception>(() => Load<UserControl>(
            $"<UserControl {Namespaces} x:DataType=\"local:Numbers\"><TextBlock Text=\"{{Binding {path.Replace("Number", "Missing", StringComparison.Ordinal)}}}\" /></UserControl>"));
    }

    /// <summary>A target whose type takes a null is given the one a null-conditional path yields.</summary>
    [AvaloniaFact]
    public void A_nullable_target_takes_the_null_a_path_yields()
    {
        var check = Load<CheckBox>($"<CheckBox {Namespaces} x:DataType=\"local:Row\" IsChecked=\"{{Binding Line?.Shown, Mode=OneWay}}\" />");

        Assert.Empty(Logged(() =>
        {
            check.DataContext = new Row();
            Show(check, _ => Assert.Null(check.IsChecked));
        }));
    }

    /// <summary>
    /// A lookup by name that passes no variant finds nothing where only the variants' own dictionaries hold the key, and what
    /// <c>Default</c>'s holds where there is one, whatever the variant the control draws in.
    /// </summary>
    [AvaloniaTheory]
    [InlineData("Light Dark", null)]
    [InlineData("Default Dark", "Default")]
    [InlineData("Default", "Default")]
    [InlineData("Dark", null)]
    public void A_lookup_with_no_variant_never_finds_the_variants_own(string variants, string? found)
    {
        string dictionaries = string.Concat(variants.Split(' ').Select(variant =>
            $"<ResourceDictionary x:Key=\"{variant}\"><x:String x:Key=\"Key\">{variant}</x:String></ResourceDictionary>"));
        var border = Load<Border>(
            $"<Border {Namespaces}><Border.Resources><ResourceDictionary><ResourceDictionary.ThemeDictionaries>{dictionaries}"
            + "</ResourceDictionary.ThemeDictionaries></ResourceDictionary></Border.Resources></Border>");

        Show(border, window =>
        {
            window.RequestedThemeVariant = ThemeVariant.Dark;
            Dispatcher.UIThread.RunJobs();

            Assert.Equal(found, border.FindResource("Key") as string);
            Assert.Equal(found, border.TryFindResource("Key", out object? tried) ? tried as string : null);
            Assert.Equal(found, border.FindResource(null, "Key") as string);
            Assert.Equal(found, border.TryGetResource("Key", null, out object? got) ? got as string : null);
            Assert.Equal(variants.EndsWith("Dark", StringComparison.Ordinal) ? "Dark" : "Default", border.FindResource(border.ActualThemeVariant, "Key"));
        });
    }

    /// <summary>A dictionary asked itself, with no variant, finds what it holds for none.</summary>
    [AvaloniaFact]
    public void A_dictionary_asked_itself_finds_its_own()
    {
        var held = Load<ResourceDictionary>($"<ResourceDictionary {Namespaces}><x:String x:Key=\"Key\">own</x:String></ResourceDictionary>");

        Assert.Equal("own", held.TryGetResource("Key", null, out object? found) ? found : null);
    }

    /// <summary>A control whose theme gives it <paramref name="template"/>, in a view that is a container named <c>c</c> and has <paramref name="styles"/>.</summary>
    private static UserControl InAContainer(string template, string styles) => Load<UserControl>(
        $"<UserControl {Namespaces} Container.Name=\"c\" Container.Sizing=\"WidthAndHeight\"><UserControl.Resources>"
        + "<ControlTheme x:Key=\"{x:Type local:Panelled}\" TargetType=\"local:Panelled\"><Setter Property=\"Template\"><ControlTemplate>"
        + $"{template}</ControlTemplate></Setter></ControlTheme></UserControl.Resources><UserControl.Styles>{styles}</UserControl.Styles><local:Panelled Tag=\"tag\" /></UserControl>");

    private static string Setting(string selector, string property) =>
        $"<Style Selector=\"{selector.Replace(">", "&gt;", StringComparison.Ordinal)}\"><Setter Property=\"{property}\" Value=\"Blue\" /></Style>";

    private static bool Painted(string given, string nested, string outer)
    {
        Panelled control = Templated(given, nested, outer);
        bool painted = false;
        Show(Holding(control), _ => painted = (Part(control).Background as ISolidColorBrush)?.Color == Colors.Blue);
        return painted;
    }

    private static StackPanel Holding(Control control) => new() { Children = { control } };

    private static Border Part(Panelled control) => control.GetVisualDescendants().OfType<Border>().Single(border => border.Name == "Part");

    /// <summary>A control whose theme, in its own resources, gives it a template of one part, with <paramref name="outer"/> in its styles.</summary>
    private static Panelled Templated(string given, string nested, string outer) => Load<Panelled>(
        $"<local:Panelled {Namespaces} Name=\"Named\" Classes=\"marked\" Background=\"Green\"><local:Panelled.Resources>"
        + "<SolidColorBrush x:Key=\"Own\" Color=\"Red\" />"
        + "<ControlTheme x:Key=\"{x:Type local:Panelled}\" TargetType=\"local:Panelled\"><Setter Property=\"Template\"><ControlTemplate>"
        + $"<Border Name=\"Part\" {given} /></ControlTemplate></Setter>{nested}</ControlTheme></local:Panelled.Resources>"
        + $"<local:Panelled.Styles>{outer}</local:Panelled.Styles></local:Panelled>");

    private static T Load<T>(string markup) => (T)AvaloniaRuntimeXamlLoader.Load(
        new RuntimeXamlLoaderDocument(markup),
        new RuntimeXamlLoaderConfiguration { LocalAssembly = typeof(CompiledRuleFactsTests).Assembly, UseCompiledBindingsByDefault = true });

    private static void Show(Control content, Action<Window> read)
    {
        Application.Current!.Styles.Add(new SimpleTheme());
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

    /// <summary>What Avalonia's binding area logs at Warning or above while <paramref name="run"/> runs.</summary>
    private static Warnings Logged(Action run)
    {
        ILogSink? before = Logger.Sink;
        Warnings log = [];
        Logger.Sink = log;
        try
        {
            run();
        }
        finally
        {
            Logger.Sink = before;
        }

        return log;
    }

    private sealed class Warnings : List<string>, ILogSink
    {
        public bool IsEnabled(LogEventLevel level, string area) => level >= LogEventLevel.Warning && area == LogArea.Binding;

        public void Log(LogEventLevel level, string area, object? source, string messageTemplate) => Add(messageTemplate);

        public void Log(LogEventLevel level, string area, object? source, string messageTemplate, params object?[] propertyValues) =>
            Add(string.Join(" | ", propertyValues));
    }
}

/// <summary>A control with a background, which a theme gives a template of one part.</summary>
public sealed class Panelled : TemplatedControl;

/// <summary>Reports an error for everything, the way only WPF asks.</summary>
public class AsksNobody : IDataErrorInfo
{
    public string Text { get; set; } = "text";

    public string Error => "wrong";

    public string this[string columnName] => "wrong";
}

/// <summary>Reports an error for everything, the way Avalonia asks.</summary>
public sealed class Notifies : INotifyDataErrorInfo
{
    public event EventHandler<DataErrorsChangedEventArgs>? ErrorsChanged
    {
        add { }
        remove { }
    }

    public string Text { get; set; } = "text";

    public bool HasErrors => true;

    public IEnumerable GetErrors(string? propertyName) => new[] { "wrong" };
}

/// <summary>Reports an error for everything, both ways.</summary>
public sealed class ReportsBothWays : AsksNobody, INotifyDataErrorInfo
{
    public event EventHandler<DataErrorsChangedEventArgs>? ErrorsChanged
    {
        add { }
        remove { }
    }

    public bool HasErrors => true;

    public IEnumerable GetErrors(string? propertyName) => new[] { "wrong" };
}

/// <summary>The WPF way as a contract.</summary>
public interface IDeclaredErrors : IDataErrorInfo
{
    string Text { get; set; }
}

/// <summary>A row under that contract, which answers Avalonia too.</summary>
public sealed class DeclaredRow : IDeclaredErrors, INotifyDataErrorInfo
{
    public event EventHandler<DataErrorsChangedEventArgs>? ErrorsChanged
    {
        add { }
        remove { }
    }

    public string Text { get; set; } = "text";

    public bool HasErrors => true;

    public string Error => "wrong";

    public string this[string columnName] => "wrong";

    public IEnumerable GetErrors(string? propertyName) => new[] { "wrong" };
}

/// <summary>A source with a number to write over, and one with nowhere to write.</summary>
public sealed class Numbers
{
    public int Number { get; set; } = 3;

    public int ReadOnly => 3;
}

/// <summary>A source whose number says when it changes.</summary>
public sealed class NotifyingNumber : INotifyPropertyChanged
{
    private int number = 3;

    public event PropertyChangedEventHandler? PropertyChanged;

    public int Number
    {
        get => number;
        set
        {
            number = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Number)));
        }
    }
}

/// <summary>Converts one way and throws at the other.</summary>
public sealed class OneWayOnly : IValueConverter
{
    public static readonly OneWayOnly Instance = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value?.ToString();

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>Answers a null with false.</summary>
public sealed class NullIsFalse : IValueConverter
{
    public static readonly NullIsFalse Instance = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value is true;

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => value;
}

/// <summary>A row whose line is null, itself and through what it holds.</summary>
public sealed class Row
{
    public Line? Line => null;

    public Holder Held { get; } = new();

    public int? Amount => null;
}

/// <summary>Holds a line that is null.</summary>
public sealed class Holder
{
    public Line? Line => null;
}

/// <summary>What a row's line would hold.</summary>
public sealed class Line
{
    public string Name => "line";

    public bool Shown => true;

    public double Width => 10;

    public object? Note { get; set; }

    public Line Inner => this;
}
