using System.Reflection;
using System.Xml.Linq;

namespace Bennewitz.Ninja.XamlQuality;

/// <summary>
/// Which of the scanned types of one name a <c>ControlTheme</c>'s <c>TargetType</c> names, by the namespace it is written in.
/// </summary>
/// <remarks>
/// <para>
/// ⭐ <b>Shared by the rules that check a themed control's code.</b> BNXQ1003 checks its parts and BNXQ1006 its
/// automation peer, and both once read a target by its name alone: a name two scanned types carry was then neither's,
/// and a theme for another assembly's control was checked against a scanned type of the same name.
/// </para>
/// <para>
/// ⚠ <b>A URI that maps to no such type leaves the name to decide.</b> Only the scanned assemblies and those they
/// reference that load are asked what a URI maps to, so one that maps to none of them says nothing of which type is
/// meant. A <c>using:</c> or <c>clr-namespace:</c> one says it outright.
/// </para>
/// </remarks>
/// <param name="assemblies">The scanned assemblies.</param>
internal sealed class ThemeTargets(IReadOnlyList<Assembly> assemblies)
{
    // Reads what the assemblies reference, so only where a URI has to be resolved.
    private readonly Lazy<ElementTypes> _types = new(() => new ElementTypes(assemblies));

    /// <summary>
    /// The types among <paramref name="named"/>, the scanned ones called <paramref name="target"/>, that
    /// <paramref name="theme"/> may target: none where it names a type of another namespace, and more than one where the
    /// namespace does not say which.
    /// </summary>
    internal Type[] Among(IEnumerable<Type> named, XElement theme, string target)
    {
        Type[] scanned = [.. named.Distinct()];
        if (scanned.Length == 0)
        {
            return [];
        }

        XNamespace? written = ControlThemes.TargetTypePrefixOf(theme) is { } prefix
            ? theme.GetNamespaceOfPrefix(prefix)
            : theme.GetDefaultNamespace();

        if (Owner.ClrOf(written) is { } clr)
        {
            return [.. scanned.Where(type => (type.Namespace ?? string.Empty) == clr)];
        }

        return _types.Value.TypeIn(written, target) is { } mapped
            ? [.. scanned.Where(type => type == mapped)]
            : scanned;
    }
}
