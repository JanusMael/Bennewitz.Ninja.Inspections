using System.Globalization;
using System.Reflection;
using System.Xml.Linq;

namespace Bennewitz.Ninja.XamlQuality.Rules;

/// <summary>
/// Reports a compiled binding whose path steps through a property declared nullable without <c>?.</c>, or whose <c>?.</c> leaves a
/// target that takes no null with nothing to put there.
/// </summary>
/// <remarks>
/// <para>
/// ⭐ <b>Each null is a Warning in Avalonia's log, for every binding on every row.</b> Measured headless on 12.1.3, a path written
/// <c>Line.Name</c> was logged where <c>Line</c> was null, and a <c>FallbackValue</c>, a <c>TargetNullValue</c>, a converter or a
/// <c>StringFormat</c> kept none of it quiet; written <c>Line?.Name</c>, nothing was. A <c>bool</c> or a <c>double</c> target was
/// logged all the same, for the null it cannot take, unless the binding had a <c>TargetNullValue</c> or a converter.
/// </para>
/// <para>
/// ⚠ <b>A path is read as the XAML compiler types it</b>, from the data type in scope, step by step, as <c>BNXQ1009</c> reads a
/// list's items. Nullable is what the property's declaration says: a nullable value type, or a reference type annotated
/// <c>?</c>. A step declared where nullable annotations are off says nothing, and is named in <c>Skipped</c>.
/// </para>
/// <para>
/// ⚠ <b>Only a path of two steps or more after its start is inspected</b>, since one with fewer steps through nothing. An ancestor,
/// a named element, what a <c>RelativeSource</c> finds and the data context of any of them are starts, as the data type in scope is,
/// and whether there is one to start at is not asked. An ancestor's data context is typed by what its markup declares for it, as
/// the compiler types it. A binding that is <c>OneWayToSource</c> logs no null, and is not inspected. One that steps through an indexer, an attached property or a cast, or starts at
/// a named element or another source, is named in <c>Skipped</c>, and so is one whose data type is not known. A
/// <c>{ReflectionBinding}</c>, whose path no type declares, is <c>BNXQ1012</c>'s, and a binding inside a <c>MultiBinding</c> is
/// left out.
/// </para>
/// </remarks>
public sealed class NullablePathStepRule : IXamlRule
{
    /// <inheritdoc/>
    public string Id => "BNXQ1020";

    /// <inheritdoc/>
    public string Summary => "Every compiled path steps through a nullable property with ?., onto a target that can take the null.";

    /// <inheritdoc/>
    public XamlRuleResult Analyze(XamlScanContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        ElementTypes types = new(context.Assemblies);
        CompiledPaths paths = new(types, new ThemeReader(new ResourceScope(context), types));
        List<XamlFinding> findings = [];
        List<XamlSkip> skipped = [];
        int inspected = 0;

        foreach (BindingUse use in context.ParsedFiles.Where(Owner.IsAvaloniaMarkup).SelectMany(BindingUse.In))
        {
            string path = use.Path.TrimStart('!', ' ');
            if (!use.IsCompiled || use.Mode == "OneWayToSource" || StartOf(path) is not { Steps.Length: > 1 } start)
            {
                continue;
            }

            (string? defect, string? unread) = Read(use, path, start, types, paths);
            if (unread is not null)
            {
                skipped.Add(new XamlSkip(
                    $"{use.Target.Name.LocalName}.{use.Written}",
                    $"The path {path} is not read: {unread}. So whether it steps through a null is not decided.",
                    use.File.RelativePath, ThemeReader.LineOf(use.At)));
                continue;
            }

            inspected++;
            if (defect is not null)
            {
                findings.Add(new XamlFinding(Id, use.File.Path, use.File.RelativePath, ThemeReader.LineOf(use.At), defect));
            }
        }

        return new XamlRuleResult(findings, inspected) { Skipped = skipped };
    }

    /// <summary>Where a path starts, beside the data type in scope, and the steps it takes from there, each as it is written.</summary>
    /// <param name="Element">The element it starts at, as <c>$parent[T]</c>, <c>$self</c> or <c>#name</c>, or <c>null</c>.</param>
    /// <param name="Cast">The type it takes that element's data context, or the one in scope, as; or <c>null</c>.</param>
    /// <param name="OfContext">Whether it starts at that element's data context, without a cast.</param>
    /// <param name="Steps">The steps after that.</param>
    private sealed record PathStart(string? Element, string? Cast, bool OfContext, string[] Steps);

    private static PathStart StartOf(string path)
    {
        List<string> segments = [];
        int depth = 0;
        int from = 0;
        for (int index = 0; index < path.Length; index++)
        {
            depth += path[index] switch { '(' or '[' => 1, ')' or ']' => -1, _ => 0 };
            if (depth == 0 && path[index] == '.')
            {
                segments.Add(path[from..index]);
                from = index + 1;
            }
        }

        segments.Add(path[from..]);

        string? element = segments[0] is ['$' or '#', ..] ? segments[0].TrimEnd('?') : null;
        int next = element is null ? 0 : 1;

        // ((vm:Row)DataContext)
        string? cast = null;
        if (next < segments.Count && segments[next].TrimEnd('?') is var written && written.StartsWith("((", StringComparison.Ordinal)
            && written.EndsWith(")DataContext)", StringComparison.Ordinal))
        {
            cast = written[2..^")DataContext)".Length];
            next++;
        }

        bool ofContext = element is not null && cast is null && next < segments.Count && segments[next].TrimEnd('?') == "DataContext";
        next += ofContext ? 1 : 0;

        // A path of "." alone is the data itself.
        return new PathStart(element, cast, ofContext, [.. segments.Skip(next).Where(segment => segment.Length > 0)]);
    }

    /// <summary>What is wrong with a path, if anything is; or why it is not read.</summary>
    private static (string? Defect, string? Unread) Read(BindingUse use, string path, PathStart start, ElementTypes types, CompiledPaths paths)
    {
        string[] written = start.Steps;
        bool[] conditional = [.. written.Select(step => step.EndsWith('?'))];
        string[] steps = [.. written.Select(step => step.TrimEnd('?').Trim())];
        if (steps.FirstOrDefault(step => !CompiledPaths.IsIdentifier(step)) is { } other)
        {
            return (null, $"{other} is more than a property's name");
        }

        (Type? current, string? unknown) = TypeAt(use, start, types, paths);
        if (current is null)
        {
            return (null, unknown);
        }

        string before = path[..^string.Join('.', written).Length];

        string? yields = null;
        string? unannotated = null;
        for (int index = 0; index < steps.Length; index++)
        {
            if (ElementTypes.PropertyOn(current, steps[index]) is not { } property)
            {
                return (null, $"{current.Name} has no public property {steps[index]} that can be read");
            }

            if (index < steps.Length - 1)
            {
                bool? nullable = ElementTypes.IsNullable(property);
                if (nullable is true && !conditional[index])
                {
                    string upTo = before + string.Join('.', written[..(index + 1)]);
                    return (
                        $"This path, {path}, steps through {steps[index]}, which {property.DeclaringType!.Name} declares nullable, so Avalonia "
                        + "logs a Warning for it wherever that is null, whatever its FallbackValue. "
                        + (Nullable.GetUnderlyingType(property.PropertyType) is null
                            ? $"Write it {upTo}?.{string.Join('.', written[(index + 1)..])}, and give a target that takes no null a TargetNullValue."
                            : $"Bind {upTo} itself, and give a target that takes no null a TargetNullValue."),
                        null);
                }

                if (nullable is null)
                {
                    unannotated ??= $"{property.DeclaringType!.Name}.{property.Name} is declared without nullable annotations";
                }
                else if (nullable is true)
                {
                    yields ??= steps[index];
                }
            }

            current = property.PropertyType;
        }

        if (unannotated is not null)
        {
            return (null, unannotated);
        }

        if (yields is null || use.Argument("Converter") is not null || use.Argument("TargetNullValue") is not null)
        {
            return (null, null);
        }

        Type? target = use.InASetter ? null : use.PropertyTypeOf(types);
        return target is null ? (null, $"it yields a null where {yields} is, and the type of {use.Written} is not read")
            : !target.IsValueType || Nullable.GetUnderlyingType(target) is not null ? (null, null)
            : ($"This path, {path}, yields a null wherever {yields} is one, and {use.Written} is {CompiledPaths.A(target.Name)}, which takes none, so "
               + "Avalonia logs a Warning for it. Give the binding a TargetNullValue, or a converter that answers a null.", null);
    }

    /// <summary>The type a path's steps start from; or why it is not read.</summary>
    private static (Type? Type, string? Unread) TypeAt(BindingUse use, PathStart start, ElementTypes types, CompiledPaths paths)
    {
        string? named = start.Cast;
        if (named is null)
        {
            if (use.Arguments.FirstOrDefault(argument => argument.Name is "ElementName" or "Source" or "RelativeSource") is { } source)
            {
                return (null, $"it starts at what its {source.Name} gives, whose type is not read");
            }

            if (start.OfContext)
            {
                (Type? held, _, string? why) = AncestorOf(use, start.Element!, types, paths) is { } ancestor
                    ? paths.DataTypeAt(ancestor, use.File)
                    : (null, null, $"it starts at the data context of {start.Element}, whose type is not read");
                return (held, why);
            }

            switch (start.Element)
            {
                case null:
                    // A DataContext's path reads the data around its element, and a setter's the data its style or theme declares.
                    (Type? type, _, string? unknown) = paths.DataTypeAt(
                        use.InASetter || use.Property == "DataContext" ? use.Target.Parent : use.Target, use.File);
                    return (type, unknown);
                case "$self" when !use.InASetter:
                    return BindingUse.TypeOf(types, use.Target) is { } self ? (self, null) : (null, $"{use.Target.Name.LocalName} {CompiledPaths.Unresolved}");
                case var element when AncestorType(element) is var (kind, _):
                    named = kind;
                    break;
                default:
                    return (null, $"it starts at {start.Element}, whose type is not read");
            }
        }

        return paths.TypeOf(named, use.At) is { } found ? (found, null) : (null, $"{named} {CompiledPaths.Unresolved}");
    }

    /// <summary>The type and the level <c>$parent[T]</c> or <c>$parent[T;2]</c> names; <c>null</c> for a start that names no ancestor's type.</summary>
    private static (string Type, int Level)? AncestorType(string element)
    {
        if (element is not ['$', 'p', 'a', 'r', 'e', 'n', 't', '[', .. var inside, ']'])
        {
            return null;
        }

        string[] parts = inside.Split([';', ',']);
        string type = parts[0].Trim();
        return type.Length == 0 || char.IsDigit(type[0]) ? null
            : (type, parts.Length > 1 && int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out int level) ? level : 0);
    }

    /// <summary>
    /// The element around a binding's target that <c>$parent[T]</c> names, as the XAML compiler finds it at 12.1.3: among the
    /// elements it is written inside, the one of that type or derived from it at that level. <c>null</c> where markup does not show it.
    /// </summary>
    private static XElement? AncestorOf(BindingUse use, string element, ElementTypes types, CompiledPaths paths)
    {
        if (use.InASetter || AncestorType(element) is not var (name, level) || paths.TypeOf(name, use.At) is not { } wanted)
        {
            return null;
        }

        foreach (XElement ancestor in use.Target.Ancestors().Where(around => !around.Name.LocalName.Contains('.', StringComparison.Ordinal)))
        {
            if (BindingUse.TypeOf(types, ancestor) is not { } type)
            {
                return null;
            }

            if (ElementTypes.IsAssignable(wanted, type) && level-- == 0)
            {
                return ancestor;
            }
        }

        return null;
    }
}
