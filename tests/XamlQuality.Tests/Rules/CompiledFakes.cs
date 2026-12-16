// What the rules that read a consumer's compiled code are run over, BNXQ1017 to BNXQ1021, beside FocusFakes.cs: the
// interfaces, the converters and the lookups shaped like Avalonia 12.1.3's, in its own namespaces since the rules find them by
// those names, and a consumer's view models, converters, controls and code that looks resources up.
// Nothing here is constructed or called; the rules read the types and their code, and so do the tests.

using System.Collections;
using System.ComponentModel;
using System.Globalization;
using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Styling;
using XamlQuality.Tests.Rules.FocusFakes;

namespace Avalonia.Data.Converters
{
    /// <summary>What a binding converts through, as the framework's is.</summary>
    public interface IValueConverter
    {
        /// <summary>Source to target.</summary>
        object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture);

        /// <summary>Target to source.</summary>
        object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture);
    }

    /// <summary>Converts through functions, and throws where it was given none to convert back with, as the framework's does.</summary>
    /// <typeparam name="TIn">The source's type.</typeparam>
    /// <typeparam name="TOut">The target's type.</typeparam>
    public class FuncValueConverter<TIn, TOut> : IValueConverter
    {
        private readonly Func<TOut?, TIn?>? _back = null;

        /// <inheritdoc />
        public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value;

        /// <inheritdoc />
        public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
            _back is null ? throw new NotImplementedException() : _back((TOut?)value);
    }
}

namespace Avalonia.Styling
{
    /// <summary>The variant a control draws in, as the framework's is.</summary>
    public sealed class ThemeVariant;
}

namespace Avalonia.Controls
{
    /// <summary>What holds resources.</summary>
    public interface IResourceHost
    {
        /// <summary>The variant it draws in.</summary>
        ThemeVariant ActualThemeVariant { get; }

        /// <summary>The instance lookup, which takes its variant second.</summary>
        bool TryGetResource(object key, ThemeVariant? theme, out object? value);
    }

    /// <summary>What provides resources: a dictionary, which searches its own.</summary>
    public interface IResourceProvider
    {
        /// <summary>The lookup in it.</summary>
        bool TryGetResource(object key, ThemeVariant? theme, out object? value);
    }

    /// <summary>The lookups by name, shaped like the framework's: the overloads with no variant pass none.</summary>
    public static class ResourceNodeExtensions
    {
        /// <summary>With no variant.</summary>
        public static object? FindResource(this IResourceHost control, object key) => null;

        /// <summary>With one.</summary>
        public static object? FindResource(this IResourceHost control, ThemeVariant? theme, object key) => null;

        /// <summary>With no variant.</summary>
        public static bool TryFindResource(this IResourceHost control, object key, out object? value)
        {
            value = null;
            return false;
        }

        /// <summary>With one.</summary>
        public static bool TryFindResource(this IResourceHost control, object key, ThemeVariant? theme, out object? value)
        {
            value = null;
            return false;
        }
    }
}

namespace XamlQuality.Tests.Rules.CompiledFakes
{
    /// <summary>Reports errors the way Avalonia never asks.</summary>
    public class AsksNobodyModel : IDataErrorInfo
    {
        /// <inheritdoc />
        public string Error => string.Empty;

        /// <inheritdoc />
        public string this[string columnName] => string.Empty;
    }

    /// <summary>Inherits that.</summary>
    public sealed class AsksNobodyEither : AsksNobodyModel;

    /// <summary>Says the same as a contract, for rows that may say more.</summary>
    public interface IRowErrors : IDataErrorInfo;

    /// <summary>Says the same, and one derived from it says more.</summary>
    public class SharedModel : AsksNobodyBase;

    /// <summary>What it and the contract are made of.</summary>
    public abstract class AsksNobodyBase : IDataErrorInfo
    {
        /// <inheritdoc />
        public string Error => string.Empty;

        /// <inheritdoc />
        public string this[string columnName] => string.Empty;
    }

    /// <summary>The one that says more.</summary>
    public sealed class NotifyingRow : SharedModel, IRowErrors, INotifyDataErrorInfo
    {
        /// <inheritdoc />
        public event EventHandler<DataErrorsChangedEventArgs>? ErrorsChanged
        {
            add { }
            remove { }
        }

        /// <inheritdoc />
        public bool HasErrors => false;

        /// <inheritdoc />
        public IEnumerable GetErrors(string? propertyName) => Array.Empty<string>();
    }

    /// <summary>Reports errors the way Avalonia asks.</summary>
    public class NotifiesModel : INotifyDataErrorInfo
    {
        /// <inheritdoc />
        public event EventHandler<DataErrorsChangedEventArgs>? ErrorsChanged
        {
            add { }
            remove { }
        }

        /// <inheritdoc />
        public bool HasErrors => false;

        /// <inheritdoc />
        public IEnumerable GetErrors(string? propertyName) => Array.Empty<string>();
    }

    /// <summary>Reports them both ways.</summary>
    public sealed class ReportsBothModel : NotifiesModel, IDataErrorInfo
    {
        /// <inheritdoc />
        public string Error => string.Empty;

        /// <inheritdoc />
        public string this[string columnName] => string.Empty;
    }

    /// <summary>A converter that says one way only, as most do.</summary>
    public class OneWayConverter : IValueConverter
    {
        /// <summary>One to name with <c>x:Static</c>.</summary>
        public static readonly OneWayConverter Instance = new();

        /// <summary>The same, declared as the interface, as the framework declares its own.</summary>
        public static readonly IValueConverter Hidden = Instance;

        /// <summary>Something that is no converter.</summary>
        public static readonly string Text = string.Empty;

        /// <inheritdoc />
        public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value;

        /// <inheritdoc />
        public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
    }

    /// <summary>Inherits that.</summary>
    public sealed class StillOneWayConverter : OneWayConverter;

    /// <summary>Says so through the interface alone, beside a <c>ConvertBack</c> of its own that returns.</summary>
    public sealed class ExplicitOneWayConverter : IValueConverter
    {
        /// <inheritdoc />
        public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value;

        /// <summary>Not the interface's.</summary>
        public object? ConvertBack(object? value) => value;

        /// <inheritdoc />
        object? IValueConverter.ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
    }

    /// <summary>Converts some values back and throws for others.</summary>
    public sealed class SometimesConverter : IValueConverter
    {
        /// <inheritdoc />
        public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value;

        /// <inheritdoc />
        public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
            value is null ? throw new ArgumentNullException(nameof(value)) : value;
    }

    /// <summary>A converter markup makes with an extension.</summary>
    public sealed class OneWayExtension : IValueConverter
    {
        /// <inheritdoc />
        public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value;

        /// <inheritdoc />
        public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
    }

    /// <summary>A converter some other class behind it converts for.</summary>
    public abstract class AbstractConverter : IValueConverter
    {
        /// <inheritdoc />
        public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value;

        /// <inheritdoc />
        public abstract object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture);
    }

    /// <summary>Holds one built from a function, as a consumer's static class of them does.</summary>
    public static class Converters
    {
        /// <summary>One way or two, its type does not say.</summary>
        public static readonly FuncValueConverter<int, int> Doubled = new();
    }

    /// <summary>A property whose metadata says how it binds when a binding does not.</summary>
    /// <param name="twoWay">The type it binds two-way on, with those derived from it.</param>
    public sealed class FakeBindingProperty(Type? twoWay) : AvaloniaProperty
    {
        /// <summary>The metadata for a type.</summary>
        public FakeBindingMetadata GetMetadata(Type type) => new(twoWay?.IsAssignableFrom(type) is true ? "TwoWay" : "OneWay");
    }

    /// <summary>Shaped like a styled property's metadata.</summary>
    /// <param name="mode">How it binds by default.</param>
    public sealed class FakeBindingMetadata(string mode)
    {
        /// <summary>How it binds by default.</summary>
        public string DefaultBindingMode { get; } = mode;
    }

    /// <summary>A control that shows a value, and binds it one way.</summary>
    public class Display : TemplatedControl
    {
        /// <summary>What it shows: two-way on an <see cref="Entry"/> alone.</summary>
        public static readonly FakeBindingProperty ValueProperty = new(typeof(Entry));

        /// <summary>A property that takes no null.</summary>
        public static readonly FakeBindingProperty LevelProperty = new(null);

        /// <summary>One that does.</summary>
        public static readonly FakeBindingProperty MaybeProperty = new(null);

        /// <summary>What it shows.</summary>
        public object? Value { get; set; }

        /// <summary>A value that takes no null.</summary>
        public double Level { get; set; }

        /// <summary>One that does.</summary>
        public double? Maybe { get; set; }

        /// <summary>What it is about.</summary>
        public StepRow Row { get; set; } = new();
    }

    /// <summary>One that takes an edit, and binds it two-way unless told.</summary>
    public class Entry : Display;

    /// <summary>Attaches a property that takes no null.</summary>
    public static class Attached
    {
        /// <summary>The property.</summary>
        public static readonly FakeBindingProperty ShownProperty = new(null);

        /// <summary>Its getter.</summary>
        public static bool GetShown(Display control) => false;

        /// <summary>Its setter.</summary>
        public static void SetShown(Display control, bool value)
        {
        }
    }

    /// <summary>Shaped like a direct property, whose name is what a rule knows it by.</summary>
    /// <typeparam name="TOwner">Its owner.</typeparam>
    public sealed class DirectProperty<TOwner> : AvaloniaProperty;

    /// <summary>A part with a direct property.</summary>
    public class Gauge : Control
    {
        /// <summary>The direct property.</summary>
        public static readonly DirectProperty<Gauge> AmountProperty = new();

        /// <summary>What it holds.</summary>
        public double Amount { get; set; }
    }

    /// <summary>What a path steps through: a nullable reference, a nullable value, and others that are neither.</summary>
    public class StepRow
    {
        /// <summary>Declared nullable.</summary>
        public StepLine? Line { get; set; }

        /// <summary>Declared not to be.</summary>
        public StepLine Sure { get; set; } = new();

        /// <summary>A nullable value.</summary>
        public int? Amount { get; set; }

        /// <summary>A value.</summary>
        public DateTime When { get; set; }

        /// <summary>Declared without annotations.</summary>
        public UnannotatedRow Plain { get; set; } = new();
    }

    /// <summary>What such a step yields.</summary>
    public class StepLine
    {
        /// <summary>A text.</summary>
        public string Name { get; set; } = string.Empty;

        /// <summary>A value.</summary>
        public bool Shown { get; set; }

        /// <summary>Another, declared nullable.</summary>
        public StepLine? Next { get; set; }
    }

#nullable disable
    /// <summary>Declared where annotations are off.</summary>
    public class UnannotatedRow
    {
        /// <summary>Nullable or not, nothing says.</summary>
        public StepLine Line { get; set; }
    }
#nullable restore

    /// <summary>Code that looks resources up by name, each with a key of its own.</summary>
    public sealed class Lookups
    {
        private readonly object? _made;

        /// <summary>In a constructor.</summary>
        public Lookups(IResourceHost host) => _made = host.FindResource("InConstructor");

        /// <summary>With no variant.</summary>
        public object? Find(IResourceHost host) => _made ?? host.FindResource("Found");

        /// <summary>Likewise, through the overload that says whether it did.</summary>
        public static object? Try(IResourceHost host) => host.TryFindResource("Tried", out object? value) ? value : null;

        /// <summary>With a null where the variant goes.</summary>
        public static object? PassNull(IResourceHost host) => host.TryGetResource("GivenNull", null, out object? value) ? value : null;

        /// <summary>With the variant.</summary>
        public static object? PassVariant(IResourceHost host) => host.FindResource(host.ActualThemeVariant, "Varied");

        /// <summary>With a null first, where that overload takes the variant.</summary>
        public static object? PassNullFirst(IResourceHost host) => host.FindResource(null, "NullFirst");

        /// <summary>With the variant, after a null that is returned.</summary>
        public static object? Guarded(IResourceHost? host, ThemeVariant variant)
        {
            if (host is null)
            {
                return null;
            }

            return host.TryGetResource("Guarded", variant, out object? value) ? value : null;
        }

        /// <summary>The same, where the variant goes first.</summary>
        public static object? GuardedFirst(IResourceHost? host, ThemeVariant variant) => host is null ? null : host.FindResource(variant, "GuardedFirst");

        /// <summary>With the variant, after a null kept in what the value goes to.</summary>
        public static object? Cleared(IResourceHost host, ThemeVariant variant)
        {
            object? value = null;
            return host.TryFindResource("Cleared", variant, out value) ? value : value;
        }

        /// <summary>With a variant that may be null.</summary>
        public static object? Either(IResourceHost host, ThemeVariant variant, bool dark) =>
            host.TryGetResource("Either", dark ? variant : null, out object? value) ? value : null;

        /// <summary>The same, the null on the other side and the variant first.</summary>
        public static object? EitherFirst(IResourceHost host, ThemeVariant variant, bool dark) => host.FindResource(dark ? null : variant, "EitherFirst");

        /// <summary>With a variant, or the null that stands in for none.</summary>
        public static object? OrNull(IResourceHost host, ThemeVariant? variant) => host.FindResource(variant ?? null, "OrNull");

        /// <summary>In a dictionary, which holds its own.</summary>
        public static object? InADictionary(IResourceProvider held) => held.TryGetResource("InADictionary", null, out object? value) ? value : null;

        /// <summary>With a key it is given, after another literal that is returned.</summary>
        public static object? AfterAReturn(IResourceHost host, object? key)
        {
            if (key is null)
            {
                return "AfterAReturn";
            }

            return host.FindResource(key);
        }

        /// <summary>In a lambda.</summary>
        public static Func<object?> Later(IResourceHost host) => () => host.FindResource("InLambda");

        /// <summary>In an iterator, whose code the compiler moves to a type of its own.</summary>
        public static IEnumerable<object?> Each(IResourceHost host)
        {
            yield return host.FindResource("InIterator");
        }

        /// <summary>With a key that is worked out.</summary>
        public static object? Computed(IResourceHost host, int index) => host.FindResource("Computed" + index.ToString(CultureInfo.InvariantCulture));

        /// <summary>Through a lookup that is no framework's.</summary>
        public static object? Own() => OwnLookup.FindResource("OwnLookup");
    }

    /// <summary>A lookup of the consumer's own.</summary>
    public static class OwnLookup
    {
        /// <summary>Named as the framework's is.</summary>
        public static object? FindResource(object key) => null;
    }
}
