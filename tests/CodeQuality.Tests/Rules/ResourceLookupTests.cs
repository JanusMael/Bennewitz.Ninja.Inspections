using Bennewitz.Ninja.CodeQuality.Rules;
using Microsoft.CodeAnalysis;

namespace CodeQuality.Tests.Rules;

/// <summary>
/// BNCQ3003 fires on each Avalonia resource lookup whose key does not come from a parameter marked with the key
/// attribute, in a compilation that marks one and in one that cannot name the attribute; and stays silent on a lookup
/// whose key does, directly or through a private method, on adding a resource, on a lookup of the same name outside
/// Avalonia, outside Avalonia, and in a test project.
/// </summary>
public sealed class ResourceLookupTests
{
    private static Task Run(string source) => AvaloniaReferences.Run<ResourceLookupAnalyzer>(source);

    /// <summary>Each lookup plans/00013's step 2 measured at Avalonia 12.1.3, in a compilation that cannot name the attribute.</summary>
    [Fact]
    public async Task Each_lookup_fires_where_the_attribute_is_not_declared() =>
        await Run("""
            using Avalonia;
            using Avalonia.Controls;
            using Avalonia.Markup.Xaml.MarkupExtensions;
            using Avalonia.Styling;

            internal static class Lookups
            {
                public static void All(Application app, Control control, ResourceDictionary dictionary, Styles styles, IResourceProvider provider)
                {
                    app.TryGetResource({|BNCQ3003:"A"|}, ThemeVariant.Default, out _);
                    dictionary.TryGetResource({|BNCQ3003:"B"|}, ThemeVariant.Dark, out _);
                    styles.TryGetResource({|BNCQ3003:"C"|}, ThemeVariant.Dark, out _);
                    control.TryGetResource({|BNCQ3003:"D"|}, ThemeVariant.Default, out _);
                    control.TryGetResource({|BNCQ3003:"E"|}, out _);
                    control.FindResource({|BNCQ3003:"F"|});
                    control.FindResource(ThemeVariant.Dark, {|BNCQ3003:"G"|});
                    control.TryFindResource({|BNCQ3003:"H"|}, out _);
                    control.TryFindResource({|BNCQ3003:"I"|}, ThemeVariant.Dark, out _);
                    control.GetResourceObservable({|BNCQ3003:"J"|});
                    provider.GetResourceObservable({|BNCQ3003:"K"|});
                    _ = new DynamicResourceExtension({|BNCQ3003:"L"|});
                    _ = new StaticResourceExtension({|BNCQ3003:"M"|});
                    _ = new DynamicResourceExtension { ResourceKey = {|BNCQ3003:"N"|} };
                }
            }
            """);

    /// <summary>
    /// Where the compilation marks a helper, a lookup whose key comes from a marked parameter is clean, directly or
    /// through a private method; a constant, a literal or a parameter that is not marked is reported, in a marked
    /// method as anywhere else.
    /// </summary>
    [Fact]
    public async Task A_key_from_a_marked_parameter_is_clean_and_any_other_fires() =>
        await Run("""
            using Avalonia.Controls;
            using Avalonia.Markup.Xaml.MarkupExtensions;
            using Bennewitz.Ninja;

            internal static class Keys
            {
                public const string Accent = "Accent";
            }

            internal static class Brushes
            {
                public static object? Find(Control control, [ResourceKey(typeof(Keys))] string key) => control.FindResource(key);

                public static object Resolve([ResourceKey(typeof(Keys))] string key) => Lookup(key);

                private static object Lookup(string key) => new DynamicResourceExtension(key);

                public static object? Constant(Control control, [ResourceKey(typeof(Keys))] string key) => control.FindResource({|BNCQ3003:Keys.Accent|});

                public static object? Literal(Control control) => control.FindResource({|BNCQ3003:"Accent"|});

                public static object? Unmarked(Control control, string key) => control.FindResource({|BNCQ3003:key|});
            }
            """ + "\n" + HelperKeyTests.Attribute);

    /// <summary>The message names the lookup and each value its key can take, with where it arises.</summary>
    [Fact]
    public async Task The_message_names_the_lookup_and_each_value()
    {
        const string source = """
            using Avalonia.Controls;

            internal static class Named
            {
                public const string Accent = "Accent";

                public static object? Use(Control control, bool dark) =>
                    control.FindResource(dark ? "Dark" : Accent);
            }
            """;

        Plain.Run run = await Plain.Analyze(new ResourceLookupAnalyzer(), source, await AvaloniaReferences.References());

        Assert.Empty(run.Errors);
        string message = Assert.Single(run.Diagnostics).GetMessage(System.Globalization.CultureInfo.InvariantCulture);
        Assert.StartsWith(
            "ResourceNodeExtensions.FindResource looks up a key that can be the constant Named.Accent (Test0.cs:8); the literal \"Dark\" (Test0.cs:8), not one taken from a parameter marked",
            message,
            StringComparison.Ordinal);
    }

    /// <summary>Adding a resource is not a lookup, nor is a method of the same name outside Avalonia.</summary>
    [Fact]
    public async Task Adding_a_resource_and_a_lookup_outside_Avalonia_stay_silent() =>
        await Run("""
            using Avalonia.Controls;

            internal sealed class Cache
            {
                public bool TryGetResource(object key, object? theme, out object? value)
                {
                    value = null;
                    return false;
                }
            }

            internal static class Adding
            {
                public static void Use(ResourceDictionary dictionary, Cache cache)
                {
                    dictionary.Add("A", 1);
                    dictionary["B"] = 2;
                    cache.TryGetResource("C", null, out _);
                }
            }
            """);

    [Fact]
    public async Task A_suppressed_finding_stays_silent() =>
        await Run("""
            using Avalonia.Controls;

            internal static class Probe
            {
            #pragma warning disable BNCQ3003 // The probe measures what Avalonia finds for a key a case names.
                public static object? Use(Control control) => control.FindResource("A");
            #pragma warning restore BNCQ3003
            }
            """);

    /// <summary>A lookup in a file a tool wrote is not reported, by its header or by its name.</summary>
    [Fact]
    public async Task Generated_code_is_not_reported()
    {
        const string header = """
            // <auto-generated/>
            internal static class ByHeader
            {
                public static object? Use(Avalonia.Controls.Control control) => Avalonia.Controls.ResourceNodeExtensions.FindResource(control, "A");
            }
            """;
        const string named = """
            internal static class ByName
            {
                public static object? Use(Avalonia.Controls.Control control) => Avalonia.Controls.ResourceNodeExtensions.FindResource(control, "B");
            }
            """;

        Plain.Run run = await Plain.Analyze(new ResourceLookupAnalyzer(), [("/Header.cs", header), ("/Named.g.cs", named)], await AvaloniaReferences.References());

        Assert.Empty(run.Errors);
        Assert.Empty(run.Diagnostics);
        Assert.True(run.Registrations > 0, "The rule registered nothing, so its silence proves nothing.");
    }

    private const string Literal = """
        using Avalonia.Controls;

        internal static class Lookup
        {
            public static object? Use(Control control) => control.FindResource("A");
        }
        """;

    /// <summary>On by default, as a warning, by plans/00013 decision 1.</summary>
    [Fact]
    public async Task By_default_a_lookup_is_a_warning()
    {
        Plain.Run run = await Plain.Analyze(new ResourceLookupAnalyzer(), Literal, await AvaloniaReferences.References());

        Assert.Empty(run.Errors);
        Diagnostic finding = Assert.Single(run.Diagnostics);
        Assert.Equal(ResourceLookupAnalyzer.Id, finding.Id);
        Assert.Equal(DiagnosticSeverity.Warning, finding.Severity);
    }

    /// <summary>Where the compilation does not reference Avalonia.Base, nothing is registered.</summary>
    [Fact]
    public async Task Without_Avalonia_Base_the_rule_registers_nothing()
    {
        const string plain = """
            internal static class Lookup
            {
                public static object? Use(object control) => control.ToString();
            }
            """;

        Plain.Run inert = await Plain.Analyze(new ResourceLookupAnalyzer(), plain, await Plain.Net80());
        Plain.Run control = await Plain.Analyze(new ResourceLookupAnalyzer(), Literal, await AvaloniaReferences.References());

        Assert.Empty(inert.Errors);
        Assert.Equal(0, inert.Registrations);
        Assert.Empty(control.Errors);
        Assert.True(control.Registrations > 0, "In scope, the rule registered nothing, so a zero proves nothing.");
        Assert.Single(control.Diagnostics);
    }

    /// <summary>
    /// A test project, one that references xUnit v3 here, registers nothing, by the developer's decision of
    /// 2026-12-03: a test that asserts a theme looks its key up on purpose.
    /// </summary>
    [Fact]
    public async Task In_a_test_project_the_rule_registers_nothing()
    {
        var references = await AvaloniaReferences.HeadlessXUnitReferences();
        Assert.Contains(references, reference => reference.Display is { } display && Path.GetFileNameWithoutExtension(display) == "xunit.v3.core");

        Plain.Run inert = await Plain.Analyze(new ResourceLookupAnalyzer(), Literal, references);
        Plain.Run control = await Plain.Analyze(new ResourceLookupAnalyzer(), Literal, await AvaloniaReferences.References());

        Assert.Empty(inert.Errors);
        Assert.Equal(0, inert.Registrations);
        Assert.True(control.Registrations > 0, "Outside a test project, the rule registered nothing, so a zero proves nothing.");
        Assert.Single(control.Diagnostics);
    }

    /// <summary>
    /// A reference to any test framework's assembly makes a test project, MSTest 4's <c>MSTest.TestFramework</c> among
    /// them, which plans/00017's step 2 measured in place of the older name, by the developer's decision of 2026-12-08.
    /// The reference is an assembly of that name built here, since only its name decides.
    /// </summary>
    [Theory]
    [InlineData("xunit.core")]
    [InlineData("xunit.v3.core")]
    [InlineData("nunit.framework")]
    [InlineData("Microsoft.VisualStudio.TestPlatform.TestFramework")]
    [InlineData("MSTest.TestFramework")]
    public async Task A_reference_to_any_test_framework_makes_a_test_project(string framework)
    {
        var avalonia = await AvaloniaReferences.References();
        MetadataReference named = Microsoft.CodeAnalysis.CSharp.CSharpCompilation.Create(
            framework,
            [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree.ParseText("namespace Framework { public sealed class Marker { } }", cancellationToken: TestContext.Current.CancellationToken)],
            avalonia,
            new Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary)).ToMetadataReference();

        Plain.Run inert = await Plain.Analyze(new ResourceLookupAnalyzer(), Literal, [.. avalonia, named]);
        Plain.Run control = await Plain.Analyze(new ResourceLookupAnalyzer(), Literal, avalonia);

        Assert.Empty(inert.Errors);
        Assert.Equal(0, inert.Registrations);
        Assert.True(control.Registrations > 0, "Outside a test project, the rule registered nothing, so a zero proves nothing.");
        Assert.Single(control.Diagnostics);
    }
}
