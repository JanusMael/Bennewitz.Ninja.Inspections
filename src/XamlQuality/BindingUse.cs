using System.Reflection;
using System.Xml.Linq;

namespace Bennewitz.Ninja.XamlQuality;

/// <summary>One argument a binding is given, however the binding is written: its name, and its value.</summary>
/// <param name="Name">The argument's name, without an owner.</param>
/// <param name="Value">What it is given.</param>
internal sealed record BindingArgument(string Name, Setting Value);

/// <summary>A binding markup gives a property of an element, as an extension in an attribute or as an element.</summary>
/// <param name="File">The file it is in.</param>
/// <param name="Target">The element whose property it sets.</param>
/// <param name="Property">That property, without an owner.</param>
/// <param name="Owner">The owner the property is written after, or <c>null</c> where it is the element's own name or there is none.</param>
/// <param name="Kind">The kind of binding, as <see cref="Bindings.KindOf"/> names it, or <c>TemplateBinding</c>.</param>
/// <param name="Shown">The binding as a message shows it.</param>
/// <param name="Path">Its path, trimmed, and empty where it gives none.</param>
/// <param name="Arguments">Every other argument it is given.</param>
/// <param name="At">The element whose line a finding gives.</param>
/// <remarks>
/// ⚠ <b>Only a binding that is a property's whole value.</b> One inside a <c>MultiBinding</c>, or in another extension's
/// arguments, gives its value to what holds it and not to a property, so it is not one of these. One that is a
/// <c>Setter</c>'s value is, with the setter as its target.
/// </remarks>
internal sealed record BindingUse(
    XamlFile File, XElement Target, string Property, Owner? Owner, string Kind, string Shown, string Path, IReadOnlyList<BindingArgument> Arguments, XElement At)
{
    private static readonly XNamespace Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

    /// <summary>The property as a message names it, after its owner where it is written after one.</summary>
    internal string Written => Owner is null ? Property : $"{Owner.Local}.{Property}";

    /// <summary>Whether the XAML compiler checks it, as far as markup says: a plain <c>{Binding}</c> is taken to be, as <c>BNXQ1012</c> takes it.</summary>
    internal bool IsCompiled => Kind == "CompiledBinding" || (Kind == "Binding" && Bindings.CompileBindingsOff(Target) is null);

    /// <summary>Its <c>Mode</c>, written as a name or through <c>x:Static</c>, and <c>Default</c> where it gives none.</summary>
    internal string Mode
    {
        get
        {
            if (Argument("Mode") is not { } written)
            {
                return "Default";
            }

            string text = written.Text?.Trim() ?? written.Shown;
            return MarkupExtension.Parse(text) is { } extension && StaticMember(extension) is { } member ? member[(member.LastIndexOf('.') + 1)..] : text;
        }
    }

    /// <summary>The member an <c>x:Static</c> names, as it is written, or <c>null</c> where the extension is not one.</summary>
    internal static string? StaticMember(MarkupExtension extension) =>
        extension.Name[(extension.Name.LastIndexOf(':') + 1)..] is "Static" or "StaticExtension" ? extension.Positional(0) ?? extension.Argument("Member") : null;

    /// <summary>Whether its target is a <c>Setter</c>, whose control its markup does not hold.</summary>
    internal bool InASetter => Target.Name.LocalName == "Setter";

    /// <summary>The argument called <paramref name="name"/>, or <c>null</c>.</summary>
    internal Setting? Argument(string name) => Arguments.FirstOrDefault(argument => argument.Name == name)?.Value;

    /// <summary>Every binding a file's markup gives a property, in document order.</summary>
    internal static IEnumerable<BindingUse> In(XamlFile file)
    {
        foreach (XElement element in file.Document!.Descendants())
        {
            foreach (XAttribute attribute in element.Attributes().Where(attribute => !attribute.IsNamespaceDeclaration && attribute.Name.Namespace != Xaml))
            {
                if (MarkupExtension.Parse(attribute.Value) is { } extension && KindOf(extension.Name) is { } kind)
                {
                    string[] positional = [.. Enumerable.Range(0, extension.Arguments.Count).Select(extension.Positional).OfType<string>()];
                    List<BindingArgument> named =
                        [.. extension.Named().Select(argument => new BindingArgument(argument.Name, new Setting(argument.Value, null, file, element)))];
                    yield return Of(file, element, attribute.Name, kind, attribute.Value.Trim(), positional.FirstOrDefault(), named, element);
                }
            }

            if (KindOf(element.Name.LocalName) is { } written && Holder(element) is var (target, property))
            {
                List<BindingArgument> named =
                [
                    .. element.Attributes().Where(attribute => !attribute.IsNamespaceDeclaration && attribute.Name.Namespace == XNamespace.None)
                        .Select(attribute => new BindingArgument(attribute.Name.LocalName, new Setting(attribute.Value, null, file, element))),
                    .. element.Elements().Where(child => child.Name.LocalName.Contains('.', StringComparison.Ordinal))
                        .Select(child => new BindingArgument(
                            ResourceScope.PropertyName(child.Name.LocalName),
                            new Setting(child.Elements().Any() ? null : child.Value, child.Elements().FirstOrDefault(), file, child))),
                ];
                yield return Of(file, target, property, written, $"<{element.Name.LocalName}>", null, named, element);
            }
        }
    }

    /// <summary>The type <paramref name="element"/> is, by the namespace it is written in; <c>null</c> when it does not resolve to one.</summary>
    internal static Type? TypeOf(ElementTypes types, XElement element) =>
        Owner.ClrOf(element.Name.Namespace) is not null ? types.TypeIn(element.Name.Namespace, element.Name.LocalName) : types.Resolve(element.Name.LocalName).Type;

    /// <summary>The type whose property this binding sets: its owner's, else its target's own; <c>null</c> when it does not resolve to one.</summary>
    internal Type? HolderOf(ElementTypes types) =>
        Owner is null ? TypeOf(types, Target)
        : Owner.IsFramework ? types.Resolve(Owner.Local).Type
        : types.TypeIn(Owner.Namespace, Owner.Local);

    /// <summary>The type of the property this binding sets, or <c>null</c> when it is not read.</summary>
    internal Type? PropertyTypeOf(ElementTypes types) => HolderOf(types) is not { } holder ? null : ElementTypes.ValueTypeOf(holder, Property);

    private static BindingUse Of(
        XamlFile file, XElement target, XName property, string kind, string shown, string? positional, List<BindingArgument> named, XElement at)
    {
        string name = property.LocalName;
        int dot = name.LastIndexOf('.');
        Owner? owner = null;
        if (dot > 0)
        {
            string holder = name[..dot];
            XNamespace written = property.Namespace == XNamespace.None ? target.GetDefaultNamespace() : property.Namespace;
            owner = holder == target.Name.LocalName && (property.Namespace == XNamespace.None || written == target.Name.Namespace)
                ? null
                : new Owner(holder, written, file.Document!.Root!.GetDefaultNamespace());
        }

        BindingArgument? path = named.Find(argument => argument.Name == "Path");
        return new BindingUse(
            file, target, name[(dot + 1)..], owner, kind, shown,
            CompiledPaths.Unquoted(positional ?? path?.Value.Text ?? string.Empty),
            [.. named.Where(argument => argument != path)], at);
    }

    private static string? KindOf(string written) =>
        Bindings.KindOf(written) ?? (written[(written.LastIndexOf(':') + 1)..] is "TemplateBinding" or "TemplateBindingExtension" ? "TemplateBinding" : null);

    /// <summary>The element and the property a binding written as an element sets, or <c>null</c> where it sets none.</summary>
    private static (XElement Target, XName Property)? Holder(XElement binding)
    {
        if (binding.Parent is not { } slot)
        {
            return null;
        }

        return slot.Name.LocalName == "Setter" ? (slot, "Value")
            : slot.Name.LocalName.Contains('.', StringComparison.Ordinal) && slot.Parent is { } target
              && target.Name.LocalName is not ("MultiBinding" or "PriorityBinding") && KindOf(target.Name.LocalName) is null
                ? (target, slot.Name)
                : null;
    }
}
