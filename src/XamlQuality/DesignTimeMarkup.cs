using System.Xml.Linq;

namespace Bennewitz.Ninja.XamlQuality;

/// <summary>Takes out of a parsed file what a running application never loads: its design-time and ignorable markup.</summary>
/// <remarks>
/// <para>
/// ⭐ <b>Taken out once, where the file is parsed, because every rule reads markup by local name.</b> So a
/// <c>d:Height</c> read as the element's own <c>Height</c>, and beside a real one, whichever came first decided.
/// </para>
/// <para>
/// <b>Three kinds go,</b> each measured on Avalonia 12.1.3 and WPF. Anything in a namespace that an
/// <c>mc:Ignorable</c> on the element or an ancestor names by its prefix, an element with all it holds. Anything in
/// the designer's own namespace, <c>d:</c> by custom: Avalonia takes out the four it knows, <c>d:DataContext</c>
/// among them, whether or not <c>mc:Ignorable</c> names it, and neither framework sets any other. And Avalonia's
/// <c>Design.*</c> properties, which its compiler takes out but for a designer, with what they hold.
/// </para>
/// <para>
/// ⚠ <b>WPF keeps an ignorable namespace it knows,</b> measured with a <c>clr-namespace:</c> one, where Avalonia
/// drops it. So in WPF's markup its own namespaces and a <c>clr-namespace:</c> stay.
/// </para>
/// </remarks>
internal static class DesignTimeMarkup
{
    private static readonly XName Ignorable =
        XName.Get("Ignorable", "http://schemas.openxmlformats.org/markup-compatibility/2006");

    private const string DesignerUri = "http://schemas.microsoft.com/expression/blend/2008";

    private const string XamlUri = "http://schemas.microsoft.com/winfx/2006/xaml";

    /// <summary>Take it out of <paramref name="document"/>, leaving its root whatever that is.</summary>
    internal static void RemoveFrom(XDocument document)
    {
        if (document.Root is { } root)
        {
            Clean(root, [DesignerUri], root.Name.NamespaceName == Owner.WpfUri);
        }
    }

    private static void Clean(XElement element, HashSet<string> ignored, bool wpf)
    {
        if (element.Attribute(Ignorable) is { } ignorable)
        {
            ignored =
            [
                .. ignored,
                .. ignorable.Value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
                    .Select(prefix => element.GetNamespaceOfPrefix(prefix)?.NamespaceName)
                    .OfType<string>()
                    .Where(uri => !wpf || !KnownToWpf(uri)),
            ];
        }

        foreach (XAttribute attribute in element.Attributes().ToList())
        {
            if (attribute.IsNamespaceDeclaration) { continue; }

            string uri = attribute.Name.NamespaceName;
            if (ignored.Contains(uri)
                || IsDesignProperty(attribute.Name.LocalName, uri.Length == 0 ? element.GetDefaultNamespace().NamespaceName : uri))
            {
                attribute.Remove();
            }
        }

        foreach (XElement child in element.Elements().ToList())
        {
            if (ignored.Contains(child.Name.NamespaceName) || IsDesignProperty(child.Name.LocalName, child.Name.NamespaceName))
            {
                child.Remove();
            }
            else
            {
                Clean(child, ignored, wpf);
            }
        }
    }

    /// <summary>Whether a name is one of Avalonia's <c>Design</c> properties, which its compiler knows by its own namespace alone.</summary>
    private static bool IsDesignProperty(string name, string uri) =>
        uri == Owner.AvaloniaUri && name.StartsWith("Design.", StringComparison.Ordinal);

    private static bool KnownToWpf(string uri) =>
        uri is Owner.WpfUri or XamlUri || uri.StartsWith("clr-namespace:", StringComparison.Ordinal);
}
