using System.Reflection;
using System.Xml.Linq;

namespace Bennewitz.Ninja.XamlQuality;

/// <summary>
/// What a compiled binding's path reads, typed as Avalonia's XAML compiler types it: the data type in scope where the
/// binding is, and each step's property from there.
/// </summary>
/// <remarks>
/// ⭐ <b>Shared, so that two rules cannot type one path two ways.</b> <c>BNXQ1009</c> reads a list's items through it, and
/// <c>BNXQ1020</c> each step a path takes.
/// </remarks>
internal sealed class CompiledPaths(ElementTypes types, ThemeReader themes)
{
    private static readonly XNamespace Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

    private readonly ElementTypes _types = types;
    private readonly ThemeReader _themes = themes;

    /// <summary>
    /// The items an <c>ItemsSource</c> binding gives a control: the type they are declared as, the binding as it is
    /// written, and what its path is read against; or, in <see cref="Unknown"/>, why they are not read.
    /// </summary>
    internal sealed record Items(Type? Type, string? Shown, string? From, string? Unknown)
    {
        public static Items Unread(string why) => new(null, null, null, why);

        /// <summary>The sentence that says where the items' type was read.</summary>
        public string Source => $"Its items are {Type!.Name}, by its ItemsSource binding {Shown} and {From}.";

        /// <summary>The clause that introduces the items' type in a reason.</summary>
        public string TypedAs => $"and its items' type, by its ItemsSource binding {Shown} and {From}, is";
    }

    /// <summary>
    /// Elements a binding inside cannot take its data type through: templates and styles, whose content is placed
    /// where they are applied, and resources, which are placed where they are used.
    /// </summary>
    internal static readonly HashSet<string> Unplaced = new(StringComparer.Ordinal)
    {
        "ControlTemplate", "ItemsPanelTemplate", "FocusAdornerTemplate", "Template", "Style", "ControlTheme", "Setter",
        "Styles", "ResourceDictionary",
    };

    /// <summary>
    /// The items <paramref name="host"/>'s <c>ItemsSource</c> binding gives it, read as the XAML compiler reads a
    /// compiled binding's path: against the data type in scope, or a cast in the path.
    /// </summary>
    /// <remarks>
    /// ⚠ <b>Only a plain path is read.</b> A <c>ReflectionBinding</c>, and a <c>{Binding}</c> that
    /// <c>x:CompileBindings="False"</c> makes one, read whatever their data context is at run time rather than the
    /// type an <c>x:DataType</c> declares, and a binding that sets anything but its path and its mode, a converter,
    /// a source or a fallback among them, gives a value its path does not show; each is named rather than read.
    /// </remarks>
    internal Items ItemsOf(XElement host, XamlFile file, Type? type)
    {
        Found source = _themes.Local(host, file, "ItemsSource", type);
        if (source.IsUnknown)
        {
            return Items.Unread($"the ItemsSource of the {host.Name.LocalName} at {Where(file, host)} is not decided");
        }

        if (source.Setting is not { } setting)
        {
            return Items.Unread($"the {host.Name.LocalName} at {Where(file, host)} sets no ItemsSource");
        }

        BindingType read = TypeRead(setting, host, file, host, "its ItemsSource");
        if (read.Type is not { } current)
        {
            return Items.Unread(read.Unknown!);
        }

        (string shown, string from) = (read.Shown, read.From);
        Type[] enumerables =
        [
            .. (current.IsInterface ? [current, .. current.GetInterfaces()] : current.GetInterfaces())
                .Where(candidate => candidate.IsGenericType && candidate.GetGenericTypeDefinition() == typeof(IEnumerable<>))
                .Distinct(),
        ];

        return enumerables switch
        {
            [var only] => new Items(only.GetGenericArguments()[0], shown, from, null),
            [] => Items.Unread(
                $"its ItemsSource binding {shown} reads {current.Name}, by {from}, which is no IEnumerable<T>, so the "
                + "type of its items is not declared"),
            _ => Items.Unread(
                $"its ItemsSource binding {shown} reads {current.Name}, by {from}, which enumerates "
                + $"{enumerables.Length} types of item"),
        };
    }

    /// <summary>The type a compiled binding reads, as it is written and what typed its start; or why it is not read.</summary>
    private sealed record BindingType(Type? Type, string Shown, string From, string? Unknown)
    {
        public static BindingType Unread(string why) => new(null, string.Empty, string.Empty, why);
    }

    /// <summary>The type the binding a setting gives <paramref name="element"/> reads, as the XAML compiler types it.</summary>
    /// <param name="setting">The setting.</param>
    /// <param name="element">The element it is on.</param>
    /// <param name="file">The file that element is in.</param>
    /// <param name="scope">
    /// Where the data type its path starts at is looked for: the element itself, but for a <c>DataContext</c>, which reads
    /// the data context around the element.
    /// </param>
    /// <param name="what">What is set, as a reason names it.</param>
    private BindingType TypeRead(Setting setting, XElement element, XamlFile file, XElement? scope, string what)
    {
        string shown = setting.Shown.Trim();
        string? kind;
        List<(string Name, string Value)> named;
        List<string> positional = [];
        if (setting.Element is { } binding)
        {
            kind = Bindings.KindOf(binding.Name.LocalName);
            named =
            [
                .. binding.Attributes().Where(attribute => !attribute.IsNamespaceDeclaration)
                    .Select(attribute => (attribute.Name.LocalName, attribute.Value)),
                .. binding.Elements().Select(child => (ResourceScope.PropertyName(child.Name.LocalName), child.Value)),
            ];
        }
        else if (MarkupExtension.Parse(setting.Text!) is { } extension)
        {
            kind = Bindings.KindOf(extension.Name);
            named = [.. extension.Named()];
            for (int index = 0; index < extension.Arguments.Count; index++)
            {
                if (extension.Positional(index) is { } argument)
                {
                    positional.Add(argument);
                }
            }
        }
        else
        {
            return BindingType.Unread($"{what} is {shown}, not a binding");
        }

        if (kind is null)
        {
            return BindingType.Unread($"{what} is {shown}, which is not a binding this rule reads");
        }

        if (kind == "ReflectionBinding")
        {
            return BindingType.Unread(
                $"{what} is {shown}, a ReflectionBinding, which reads whatever its data context is at run time, "
                + "not the type an x:DataType declares");
        }

        if (kind == "Binding" && Bindings.CompileBindingsOff(element) is { } off)
        {
            return BindingType.Unread(
                $"x:CompileBindings is False at {Where(file, off)}, so {what} binding {shown} reads whatever its "
                + "data context is at run time, not the type an x:DataType declares");
        }

        string? path = null;
        foreach ((string name, string value) in named)
        {
            if (name == "Path")
            {
                path = value;
            }
            else if (name != "Mode")
            {
                return BindingType.Unread($"{what} binding {shown} sets {name}, which this rule does not evaluate");
            }
        }

        if (positional.Count > 1 || (positional.Count == 1 && path is not null))
        {
            return BindingType.Unread($"{what} binding {shown} gives its path more than once");
        }

        string written = Unquoted(positional.Count == 1 ? positional[0] : path ?? string.Empty);
        (Type? cast, string[] steps, string? pathUnknown) = PathOf(written, element, what);
        if (pathUnknown is not null)
        {
            return BindingType.Unread(pathUnknown);
        }

        Type current;
        string from;
        if (cast is not null)
        {
            (current, from) = (cast, $"the cast to {cast.Name} in its path");
        }
        else
        {
            (Type? scoped, string? where, string? scopeUnknown) = DataTypeAt(scope, file);
            if (scoped is null)
            {
                return BindingType.Unread(scopeUnknown!);
            }

            (current, from) = (scoped, where!);
        }

        foreach (string step in steps)
        {
            if (PropertyOf(current, step) is not { } property)
            {
                return BindingType.Unread(
                    $"{what} binding {shown} reads {step} on {current.Name}, by {from}, which has no public "
                    + "property of that name");
            }

            current = property.PropertyType;
        }

        return new BindingType(current, shown, from, null);
    }

    /// <summary>
    /// The data type a compiled binding on <paramref name="start"/> reads against, as the XAML compiler infers it at
    /// 12.1.3: the nearest <c>x:DataType</c>, a data template's <c>DataType</c>, or, for an item template that
    /// declares neither, the items of the control it templates; and what gave it.
    /// </summary>
    /// <remarks>
    /// ⚠ <b>A <c>DataContext</c> set on the way changes what the binding reads</b>, to what its own binding reads against
    /// the data type around that element, but where an <c>x:DataType</c> beside it says what it is. Only an attribute
    /// gives the compiler that type: measured, under a <c>DataContext</c> written as an element, or given a
    /// <c>ReflectionBinding</c>, a compiled binding does not load. Any other value stops the reading, and so does a
    /// template, a style or a resource, which is placed where it is applied or used and not where it is written.
    /// </remarks>
    internal (Type? Type, string? From, string? Unknown) DataTypeAt(XElement? start, XamlFile file)
    {
        for (XElement? element = start; element is not null; element = element.Parent)
        {
            if (element.Attribute(Xaml + "DataType") is { } directive)
            {
                return Typed(directive.Value, element, $"the x:DataType at {Where(file, element)}");
            }

            bool dataTemplate = element.Name.LocalName is "DataTemplate" or "TreeDataTemplate";
            if (dataTemplate && element.Attribute("DataType") is { } dataType)
            {
                return Typed(dataType.Value, element, $"the DataType of the data template at {Where(file, element)}");
            }

            if (dataTemplate)
            {
                if (element.Parent is { } slot
                    && slot.Name.LocalName.EndsWith(".ItemTemplate", StringComparison.Ordinal)
                    && slot.Parent is { } owner
                    && _types.Resolve(owner.Name.LocalName).Type is { } ownerType
                    && ElementTypes.IsItemsControl(ownerType))
                {
                    Items outer = ItemsOf(owner, file, ownerType);
                    return outer.Type is { } presented
                        ? (presented, $"the items of the {owner.Name.LocalName} at {Where(file, owner)}", null)
                        : (null, null,
                            $"the data template at {Where(file, element)} declares no data type, and the items of the "
                            + $"{owner.Name.LocalName} at {Where(file, owner)} it templates are not read either, since {outer.Unknown}");
                }

                return (null, null, $"the data template at {Where(file, element)} declares no data type");
            }

            if (ThemeReader.MaySet(element, "DataContext"))
            {
                string sets = $"the {element.Name.LocalName} at {Where(file, element)} sets its DataContext";
                Found context = _themes.Local(element, file, "DataContext");
                if (context.IsUnknown || (context.Setting is { } written && (written.Element is not null || written.At != element)))
                {
                    return (null, null, $"{sets}, in a way that says nothing of its type");
                }

                if (context.Setting is { } setting)
                {
                    BindingType read = TypeRead(setting, element, file, element.Parent, "that");
                    return read.Type is { } type
                        ? (type, $"the DataContext {read.Shown} of the {element.Name.LocalName} at {Where(file, element)}", null)
                        : (null, null, $"{sets}, and {read.Unknown}");
                }
            }

            string name = element.Name.LocalName;
            if (Unplaced.Contains(name)
                || name.EndsWith(".Resources", StringComparison.Ordinal)
                || name.EndsWith(".Styles", StringComparison.Ordinal))
            {
                return (null, null, $"it is inside {A(name)} at {Where(file, element)}, whose data context markup does not show");
            }
        }

        return (null, null, "no x:DataType is in scope");

        (Type? Type, string? From, string? Unknown) Typed(string written, XElement element, string from) =>
            TypeOf(written, element) is { } type
                ? (type, from, null)
                : (null, null, $"{from}, {written}, {Unresolved}");
    }

    /// <summary>
    /// Why a type a prefix names was not found: <see cref="TypeOf"/> reads it among the scanned assemblies and those they
    /// reference, where the XAML compiler reads every assembly the markup is compiled against.
    /// </summary>
    internal const string Unresolved =
        "does not resolve to one type among the scanned assemblies and the assemblies they reference, whose "
        + "XmlnsDefinition attributes say what a URI names";

    internal static string Unquoted(string text)
    {
        string trimmed = text.Trim();
        return trimmed.Length >= 2 && trimmed[0] == '\'' && trimmed[^1] == '\'' ? trimmed[1..^1].Trim() : trimmed;
    }

    /// <summary>
    /// A compiled path's steps: dotted property names, after a cast group <c>((vm:T)Property)</c> where the path has
    /// one, whose type the steps after it start from; or why the path is not one the rule reads.
    /// </summary>
    internal (Type? Cast, string[] Steps, string? Unknown) PathOf(string path, XElement context, string what)
    {
        string unread = $"{what} binding's path, {path}, is not one this rule reads";
        string rest = path;
        Type? cast = null;
        int group = path.LastIndexOf("((", StringComparison.Ordinal);
        if (group >= 0)
        {
            int close = path.IndexOf(')', group + 2);
            int end = close < 0 ? -1 : path.IndexOf(')', close + 1);
            if ((group > 0 && path[group - 1] != '.') || close < 0 || end < 0 || !IsIdentifier(path[(close + 1)..end]))
            {
                return (null, [], unread);
            }

            string typeName = path[(group + 2)..close].Trim();
            if (TypeOf(typeName, context) is not { } type)
            {
                return (null, [], $"the cast in {what} binding's path, to {typeName}, {Unresolved}");
            }

            cast = type;
            rest = path[(end + 1)..];
            if (rest.Length > 0)
            {
                if (rest[0] != '.')
                {
                    return (null, [], unread);
                }

                rest = rest[1..];
            }
        }

        if (rest.Length == 0 || (cast is null && rest == "."))
        {
            return (cast, [], null);
        }

        string[] steps = rest.Split('.');
        return steps.All(IsIdentifier) ? (cast, steps, null) : (null, [], unread);
    }

    /// <summary>Whether a path's step is a property's name and nothing more.</summary>
    internal static bool IsIdentifier(string text) =>
        text.Length > 0
        && (char.IsLetter(text[0]) || text[0] == '_')
        && text.All(character => char.IsLetterOrDigit(character) || character == '_');

    /// <summary>
    /// The public instance property a compiled path's step names on <paramref name="type"/>: the most derived one of
    /// that name, an interface's inherited ones included, but an indexer; <c>null</c> where there is none.
    /// </summary>
    internal static PropertyInfo? PropertyOf(Type type, string name)
    {
        IEnumerable<Type> searched = type.IsInterface ? [type, .. type.GetInterfaces()] : [type];
        foreach (Type link in searched)
        {
            PropertyInfo[] candidates =
            [
                .. link.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                    .Where(property => property.Name == name && property.GetIndexParameters().Length == 0),
            ];
            if (candidates.Length > 0)
            {
                // A property a subclass hides with new is listed beside its base's.
                return candidates.FirstOrDefault(candidate => candidates.All(other =>
                           other.DeclaringType!.IsAssignableFrom(candidate.DeclaringType)))
                       ?? candidates[0];
            }
        }

        return null;
    }

    /// <summary>
    /// The type an <c>x:DataType</c>, a <c>DataType</c> or a cast names, through the <c>xmlns</c> its prefix is
    /// declared with where <paramref name="context"/> is: <c>using:</c>, <c>clr-namespace:</c>, a URI an assembly
    /// maps, or the XAML language's own types.
    /// </summary>
    internal Type? TypeOf(string written, XElement context)
    {
        string name = written.Trim();
        if (name.StartsWith('{') && name.EndsWith('}'))
        {
            // {x:Type m:Item} and {x:Type TypeName=m:Item}.
            string[] parts = name[1..^1].Trim().Split((char[])[' ', '\t', '\r', '\n'], 2, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length != 2 || !parts[0].EndsWith("Type", StringComparison.Ordinal))
            {
                return null;
            }

            name = parts[1].Trim();
            if (name.StartsWith("TypeName=", StringComparison.Ordinal))
            {
                name = name["TypeName=".Length..].Trim();
            }
        }

        int colon = name.IndexOf(':', StringComparison.Ordinal);
        string prefix = colon >= 0 ? name[..colon] : string.Empty;
        string local = colon >= 0 ? name[(colon + 1)..] : name;
        if (local.Length == 0 || !local.All(character => char.IsLetterOrDigit(character) || character == '_'))
        {
            return null;
        }

        XNamespace? xmlns = prefix.Length == 0 ? context.GetDefaultNamespace() : context.GetNamespaceOfPrefix(prefix);
        if (xmlns is null)
        {
            return null;
        }

        if (xmlns == Xaml)
        {
            // x:String, x:Int32 and the rest of the language's own types.
            return _types.TypeNamed("System", local);
        }

        return _types.TypeIn(xmlns, local);
    }

    /// <summary>Where an element is, as a reason names it: its file and its line.</summary>
    internal static string Where(XamlFile file, XElement element) =>
        ThemeReader.LineOf(element) is { } line ? $"{file.RelativePath}:{line}" : file.RelativePath;

    /// <summary>A type name with its indefinite article: "a ListBoxItem", "an Image".</summary>
    internal static string A(string name) =>
        (name.Length > 0 && "AEIOU".Contains(char.ToUpperInvariant(name[0]), StringComparison.Ordinal) ? "an " : "a ") + name;
}
