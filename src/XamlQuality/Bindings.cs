using System.Xml.Linq;

namespace Bennewitz.Ninja.XamlQuality;

/// <summary>What markup says about which of its bindings Avalonia's XAML compiler checks.</summary>
/// <remarks>
/// ⭐ <b>Shared, so that two rules cannot call one binding two things.</b> <c>BNXQ1009</c> asks it before reading a
/// list's item type out of a compiled binding, and <c>BNXQ1012</c> to report the bindings that are not compiled.
/// </remarks>
internal static class Bindings
{
    private static readonly XNamespace Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

    /// <summary>
    /// The binding an extension or an element is, by its name without a prefix or an <c>Extension</c> suffix:
    /// <c>Binding</c>, <c>CompiledBinding</c> or <c>ReflectionBinding</c>; <c>null</c> for any other.
    /// </summary>
    internal static string? KindOf(string written)
    {
        string name = written[(written.LastIndexOf(':') + 1)..];
        name = name.EndsWith("Extension", StringComparison.Ordinal) ? name[..^"Extension".Length] : name;
        return name is "Binding" or "CompiledBinding" or "ReflectionBinding" ? name : null;
    }

    /// <summary>
    /// The nearest element on the way up from <paramref name="element"/> that sets <c>x:CompileBindings</c> to
    /// <c>False</c>, where none nearer sets it to <c>True</c>.
    /// </summary>
    internal static XElement? CompileBindingsOff(XElement element) =>
        element.AncestorsAndSelf().FirstOrDefault(scope => scope.Attribute(Xaml + "CompileBindings") is not null) is { } nearest
        && string.Equals(nearest.Attribute(Xaml + "CompileBindings")!.Value.Trim(), "False", StringComparison.OrdinalIgnoreCase)
            ? nearest
            : null;

    /// <summary>
    /// Every binding an attribute's value writes, its own and those nested in an extension's arguments, each with its
    /// kind and its text.
    /// </summary>
    internal static IEnumerable<(string Kind, string Text)> In(string value)
    {
        if (MarkupExtension.Parse(value) is not { } extension)
        {
            yield break;
        }

        if (KindOf(extension.Name) is { } kind)
        {
            yield return (kind, value.Trim());
        }

        IEnumerable<string> arguments = extension.Named().Select(argument => argument.Value)
            .Concat(Enumerable.Range(0, extension.Arguments.Count).Select(extension.Positional).OfType<string>());
        foreach ((string Kind, string Text) nested in arguments.SelectMany(In))
        {
            yield return nested;
        }
    }
}
