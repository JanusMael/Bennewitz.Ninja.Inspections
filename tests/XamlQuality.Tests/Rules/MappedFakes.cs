// The URIs this assembly maps to CLR namespaces, as a consumer's does, for the tests that name a type through one: the rows'
// and items' fakes, one namespace of the part twins, the classes named as the framework's are, Avalonia's own automation namespace, and one URI that two
// namespaces share, each with an AmbiguousRow. https://example.test/alt and https://example.invalid/fakes stay unmapped:
// the tests that use them hold what is not decided.

using Avalonia.Metadata;

[assembly: XmlnsDefinition("https://example.test/items", "XamlQuality.Tests.Rules.ItemFakes")]
[assembly: XmlnsDefinition("https://example.test/mapped", "XamlQuality.Tests.Rules.ItemFakes.Alt")]
[assembly: XmlnsDefinition("https://example.test/automation", "Avalonia.Automation")]
[assembly: XmlnsDefinition("https://example.test/parts", "XamlQuality.Tests.Rules.PartTwins")]
[assembly: XmlnsDefinition("https://example.test/both", "XamlQuality.Tests.Rules.ItemFakes")]
[assembly: XmlnsDefinition("https://example.test/both", "XamlQuality.Tests.Rules.ItemFakes.Elsewhere")]

namespace Avalonia.Metadata
{
    /// <summary>Shaped like Avalonia's: a URI, and a CLR namespace it names.</summary>
    /// <param name="xmlNamespace">The URI.</param>
    /// <param name="clrNamespace">The CLR namespace.</param>
    [AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true)]
    public sealed class XmlnsDefinitionAttribute(string xmlNamespace, string clrNamespace) : Attribute
    {
        /// <summary>The URI.</summary>
        public string XmlNamespace { get; } = xmlNamespace;

        /// <summary>The CLR namespace.</summary>
        public string ClrNamespace { get; } = clrNamespace;
    }
}

namespace Avalonia.Automation
{
    /// <summary>In Avalonia's own namespace, which a URI of a consumer's may name too.</summary>
    public static class AutomationProperties;
}
