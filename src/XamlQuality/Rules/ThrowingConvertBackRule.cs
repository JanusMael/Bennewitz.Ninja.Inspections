using System.Reflection;
using System.Xml.Linq;

namespace Bennewitz.Ninja.XamlQuality.Rules;

/// <summary>
/// Reports a binding that writes back through a converter whose <c>ConvertBack</c> does nothing but throw.
/// </summary>
/// <remarks>
/// <para>
/// ⭐ <b>The edit is lost, and nothing throws.</b> A <c>ConvertBack</c> that throws is the usual way to say "one way only", and a
/// target that binds two-way by default, <c>TextBox.Text</c> among them, does not know. Measured headless on 12.1.3, binding an
/// <c>int</c> holding 3: Avalonia asked for the conversion as soon as the binding attached and at every edit, logged a Warning
/// each time, and the edit never reached the source. A compiled binding left the source at 3; a reflection one wrote 0 over it,
/// its type's default.
/// </para>
/// <para>
/// ⚠ <b>"Only throws" is read from IL: a body that throws and never returns.</b> One that throws for some values, or calls a
/// helper that throws, returns too as far as its code says, and is not reported. A <c>FuncValueConverter</c> throws unless it is
/// built with a function to convert back, which its type does not show, so it is named in <c>Skipped</c>.
/// </para>
/// <para>
/// ⚠ <b>The mode is the binding's, else the target property's own default</b>, read from its metadata. The converter is the type of
/// the resource, the static member, the element or the extension the binding names. Where one of the two is not read, as how what a
/// setter styles binds is not, and the other says the edit may be lost, the binding is named in <c>Skipped</c>. A binding in a <c>MultiBinding</c>, whose converter
/// has no <c>ConvertBack</c>, is left out, and so is one built in code.
/// </para>
/// </remarks>
public sealed class ThrowingConvertBackRule : IXamlRule
{
    /// <inheritdoc/>
    public string Id => "BNXQ1019";

    /// <inheritdoc/>
    public string Summary => "Every binding that writes back does so through a converter that can convert back.";

    /// <inheritdoc/>
    public XamlRuleResult Analyze(XamlScanContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        ElementTypes types = new(context.Assemblies);
        ResourceScope scope = new(context);
        CompiledPaths paths = new(types, new ThemeReader(scope, types));
        List<XamlFinding> findings = [];
        List<XamlSkip> skipped = [];
        int inspected = 0;

        foreach (BindingUse use in context.ParsedFiles.Where(Owner.IsAvaloniaMarkup).SelectMany(BindingUse.In))
        {
            if (use.Argument("Converter") is not { } converter || WritesBack(use, types) is not (var writes and not false))
            {
                continue;
            }

            (Type? type, string? why) = ConverterOf(converter, types, scope, paths);
            bool? throws = type is null ? null : OnlyThrowsBack(type, ref why);
            if (throws is false || (throws is null && writes is null))
            {
                inspected += throws is false && writes is true ? 1 : 0;
            }
            else if (throws is true && writes is true)
            {
                inspected++;
                findings.Add(new XamlFinding(
                    Id,
                    use.File.Path,
                    use.File.RelativePath,
                    ThemeReader.LineOf(use.At),
                    $"{use.Written} on this {use.Target.Name.LocalName} is bound through {type!.Name}, whose ConvertBack only throws, and "
                    + (use.Argument("Mode") is { } mode ? $"its Mode is {Shown(mode)}" : "it binds two-way unless told otherwise")
                    + ", so every edit is lost with only a Warning in Avalonia's log"
                    + (use.IsCompiled ? "." : ", and the source's value is overwritten with its type's default.")
                    + " Give the binding Mode=OneWay, or have ConvertBack return BindingOperations.DoNothing."));
            }
            else
            {
                skipped.Add(new XamlSkip(
                    $"{use.Target.Name.LocalName}.{use.Written}",
                    (throws is null
                        ? ThemeReader.Capitalised(why!)
                        : use.InASetter ? $"The ConvertBack of {type!.Name} only throws, and whether what this setter styles binds two-way is not read"
                        : $"The ConvertBack of {type!.Name} only throws, and how {use.Written} binds here is not read")
                    + ", so whether an edit is lost is not decided.",
                    use.File.RelativePath, ThemeReader.LineOf(use.At)));
            }
        }

        return new XamlRuleResult(findings, inspected) { Skipped = skipped };
    }

    private static string Shown(Setting value) => value.Text?.Trim() ?? value.Shown;

    /// <summary>Whether a binding writes its target's value back to its source; <c>null</c> where that is not read.</summary>
    private static bool? WritesBack(BindingUse use, ElementTypes types)
    {
        string? mode = use.Argument("Mode") is { } written ? Member(Shown(written)) : "Default";
        if (mode == "Default")
        {
            mode = !use.InASetter && BindingUse.TypeOf(types, use.Target) is { } target && use.HolderOf(types) is { } holder
                ? types.DefaultModeOf(holder, target, use.Property)
                : null;
        }

        return mode switch
        {
            "TwoWay" or "OneWayToSource" => true,
            "OneWay" or "OneTime" => false,
            _ => null,
        };

        // TwoWay, or {x:Static BindingMode.TwoWay}.
        static string Member(string text) =>
            MarkupExtension.Parse(text) is { } extension && StaticMember(extension) is { } member ? member[(member.LastIndexOf('.') + 1)..] : text;
    }

    /// <summary>The member an <c>x:Static</c> names, as it is written, or <c>null</c> where the extension is not one.</summary>
    private static string? StaticMember(MarkupExtension extension) =>
        extension.Name[(extension.Name.LastIndexOf(':') + 1)..] is "Static" or "StaticExtension" ? extension.Positional(0) ?? extension.Argument("Member") : null;

    /// <summary>The type of the converter a binding is given; or why it is not read.</summary>
    private static (Type? Type, string? Why) ConverterOf(Setting given, ElementTypes types, ResourceScope scope, CompiledPaths paths)
    {
        if (given.Element is { } element)
        {
            return element.Name.LocalName is "StaticResource" or "DynamicResource" && element.Attribute("ResourceKey")?.Value is { } held
                ? OfResource(ResourceScope.NormalizeKey(held))
                : Typed(BindingUse.TypeOf(types, element), element.Name.LocalName);
        }

        string text = given.Text!.Trim();
        if (MarkupExtension.Parse(text) is not { } extension)
        {
            return (null, $"its converter is {text}, which is not read");
        }

        if (StaticMember(extension) is { } member)
        {
            int dot = member.LastIndexOf('.');
            Type? holder = dot > 0 ? paths.TypeOf(member[..dot], given.At) ?? types.Resolve(member[..dot]).Type : null;
            return holder is null
                ? (null, $"its converter is {member}, whose type {CompiledPaths.Unresolved}")
                : Typed(ElementTypes.StaticTypeOf(holder, member[(dot + 1)..]), member);
        }

        if (ResourceScope.ReferencedKey(text) is { } key)
        {
            return OfResource(key);
        }

        return Typed(paths.TypeOf(extension.Name, given.At) ?? paths.TypeOf(extension.Name + "Extension", given.At), extension.Name);

        (Type? Type, string? Why) OfResource(string? key)
        {
            if (key is null || scope.Find(key, given.At) is not { Reach: Reach.Found, Definition: { } definition })
            {
                return (null, $"its converter is the resource {key}, which the scanned markup does not define once");
            }

            return Typed(BindingUse.TypeOf(types, definition.Element), definition.Element.Name.LocalName);
        }

        static (Type? Type, string? Why) Typed(Type? type, string shown) =>
            type is null ? (null, $"its converter, {shown}, is of a type this rule does not read")
            : ElementTypes.Implements(type, ElementTypes.ValueConverter) is not true ? (null, $"its converter, {shown}, is declared as {type.Name}, which is no IValueConverter itself")
            : type.IsInterface || type.IsAbstract ? (null, $"its converter, {shown}, is declared as {type.Name}, and what converts back is the class behind it")
            : (type, null);
    }

    /// <summary>Whether a converter's <c>ConvertBack</c> does nothing but throw; <c>null</c>, with why, where its code does not say.</summary>
    private static bool? OnlyThrowsBack(Type type, ref string? why)
    {
        if (type.Name.StartsWith("FuncValueConverter`", StringComparison.Ordinal))
        {
            why = "its converter is a FuncValueConverter, whose ConvertBack throws unless it was built with a function to convert back";
            return null;
        }

        bool? throws = ElementTypes.ImplementationOf(type, ElementTypes.ValueConverter, "ConvertBack") is { } method ? CompiledStrings.OnlyThrows(method) : null;
        if (throws is null)
        {
            why = $"the ConvertBack of its converter, {type.Name}, has no code this rule can read";
        }

        return throws;
    }
}
