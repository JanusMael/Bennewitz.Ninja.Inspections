using System.Collections.Concurrent;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace Bennewitz.Ninja.CodeQuality.Rules;

/// <summary>
/// BNCQ3003: an Avalonia resource lookup's key does not come from a marked parameter. <c>BNAQ1010</c>'s key option,
/// decided at compile time.
/// </summary>
/// <remarks>
/// <para>
/// ⭐ <b>Every lookup goes through a helper whose key parameter is marked</b> with
/// <c>Bennewitz.Ninja.ResourceKeyAttribute</c>, so that <c>BNCQ1011</c> holds every key it is given to the constants
/// of a key class. The lookups, measured on Avalonia 12.1.3 in plans/00013's step 2: <c>TryGetResource</c> on any
/// type that implements <c>IResourceNode</c>, the <c>FindResource</c>, <c>TryFindResource</c>,
/// <c>GetResourceObservable</c> and <c>TryGetResource</c> extensions of <c>ResourceNodeExtensions</c>, and a
/// <c>DynamicResourceExtension</c> or a <c>StaticResourceExtension</c> given a key, by its constructor or its
/// <c>ResourceKey</c>. The key is found by its parameter's name, since two overloads put a theme variant first.
/// </para>
/// <para>
/// ⚠ <b>The key is followed as <c>BNCQ1011</c> follows one</b>, through <see cref="ResourceKeys"/>; a lookup is clean
/// where every value it can take is a marked parameter, of any key class. A constant, a literal or a computed key is
/// reported inside a marked method as anywhere else, and so is every lookup of a compilation that cannot name the
/// attribute. Adding a resource is not a lookup. Nothing is reported in a file a tool wrote, by its name or its header.
/// </para>
/// <para>
/// ⛔ <b>Inert where <c>Avalonia.Base</c> is not referenced, and in a test project</b>, one that references
/// <c>xunit.core</c>, <c>xunit.v3.core</c>, <c>nunit.framework</c> or
/// <c>Microsoft.VisualStudio.TestPlatform.TestFramework</c>, by the developer's decision of 2026-12-03: a test that
/// asserts a theme looks its key up on purpose.
/// </para>
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
internal sealed class ResourceLookupAnalyzer : ScopedAnalyzer<ResourceLookupAnalyzer.Scope>
{
    /// <summary>The rule's ID. Public API: a consumer's suppressions name it.</summary>
    public const string Id = "BNCQ3003";

    private static readonly ImmutableHashSet<string> TestFrameworks = ImmutableHashSet.CreateRange(
        StringComparer.OrdinalIgnoreCase,
        new[] { "xunit.core", "xunit.v3.core", "nunit.framework", "Microsoft.VisualStudio.TestPlatform.TestFramework" });

    private static readonly ImmutableHashSet<string> ExtensionLookups = ImmutableHashSet.CreateRange(new[] { "TryGetResource", "FindResource", "TryFindResource", "GetResourceObservable" });

    private static readonly DiagnosticDescriptor Rule = new(
        Id,
        title: "An Avalonia resource lookup's key does not come from a marked parameter",
        messageFormat: "{0} looks up a key that can be {1}, not one taken from a parameter marked with Bennewitz.Ninja.ResourceKeyAttribute, so nothing holds it to a key that exists. Route the lookup through a helper whose key parameter carries the attribute, naming the class whose constants are its keys, and declare the attribute once in the lowest project that needs it.",
        Catalog.Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "A resource key Avalonia looks up is a string nothing checks: a misspelt or renamed key finds nothing, and the lookup falls back without a word. A lookup whose key comes from a parameter marked with Bennewitz.Ninja.ResourceKeyAttribute is held, by BNCQ1011, to the constants of a key class. Every other lookup is reported: TryGetResource on a resource node, FindResource, TryFindResource and GetResourceObservable, and a DynamicResourceExtension or StaticResourceExtension given a key.",
        helpLinkUri: Catalog.HelpLink(Id),
        customTags: WellKnownDiagnosticTags.CompilationEnd);

    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Rule);

    /// <summary>
    /// Generated code is read, so that a call it makes is followed, and nothing is reported in a file a tool wrote, by its
    /// name or its header.
    /// </summary>
    protected override GeneratedCodeAnalysisFlags GeneratedCode => GeneratedCodeAnalysisFlags.Analyze | GeneratedCodeAnalysisFlags.ReportDiagnostics;

    /// <inheritdoc />
    protected override Scope? EnterScope(Compilation compilation, AnalyzerOptions options, CancellationToken cancellationToken)
    {
        bool avalonia = false;
        foreach (AssemblyIdentity identity in compilation.ReferencedAssemblyNames)
        {
            if (TestFrameworks.Contains(identity.Name))
            {
                return null;
            }

            avalonia |= identity.Name == "Avalonia.Base";
        }

        INamedTypeSymbol? node = avalonia ? compilation.GetTypeByMetadataName("Avalonia.Controls.IResourceNode") : null;
        return node is null
            ? null
            : new Scope(
                compilation.Assembly,
                node,
                compilation.GetTypeByMetadataName("Avalonia.Controls.ResourceNodeExtensions"),
                [.. new[]
                {
                    compilation.GetTypeByMetadataName("Avalonia.Markup.Xaml.MarkupExtensions.DynamicResourceExtension"),
                    compilation.GetTypeByMetadataName("Avalonia.Markup.Xaml.MarkupExtensions.StaticResourceExtension"),
                }.OfType<INamedTypeSymbol>()]);
    }

    /// <inheritdoc />
    protected override void Register(CompilationStartAnalysisContext context, Scope scope)
    {
        var keys = new ResourceKeys(scope.Assembly);
        var lookups = new ConcurrentBag<Lookup>();

        context.RegisterOperationBlockAction(blockContext =>
        {
            foreach (IOperation operation in blockContext.OperationBlocks.SelectMany(block => block.DescendantsAndSelf()))
            {
                keys.Note(operation);
                if (LookupAt(operation, scope) is { } lookup)
                {
                    lookups.Add(lookup);
                }
            }
        });

        context.RegisterCompilationEndAction(end => Judge(end, keys, lookups));
    }

    private static void Judge(CompilationAnalysisContext end, ResourceKeys keys, ConcurrentBag<Lookup> lookups)
    {
        var generated = new Dictionary<SyntaxTree, bool>();
        foreach (Lookup lookup in lookups)
        {
            SyntaxTree tree = lookup.Key.Syntax.SyntaxTree;
            if (!generated.TryGetValue(tree, out bool written))
            {
                generated[tree] = written = GeneratedFiles.Is(tree, end.CancellationToken);
            }

            if (written)
            {
                continue;
            }

            string[] wrong = [.. keys.ValuesOf(lookup.Key)
                .Where(value => value.Kind != KeyKind.Marked)
                .Select(value => $"{(value.Kind == KeyKind.Constant ? "the constant " : string.Empty)}{value.Text} ({ResourceKeys.At(value.Location)})")
                .OrderBy(text => text, StringComparer.Ordinal)];
            if (wrong.Length > 0)
            {
                end.ReportDiagnostic(Diagnostic.Create(Rule, lookup.Place.GetLocation(), lookup.Member, string.Join("; ", wrong)));
            }
        }
    }

    /// <summary>The lookup <paramref name="operation"/> makes, with the key it is given, or null where it makes none.</summary>
    private static Lookup? LookupAt(IOperation operation, Scope scope)
    {
        switch (operation)
        {
            case IInvocationOperation call when IsLookup(call.TargetMethod, scope):
                return KeyOf(call.Arguments, "key", $"{call.TargetMethod.ContainingType.Name}.{call.TargetMethod.Name}");
            case IObjectCreationOperation { Constructor: { } constructor } creation when IsExtension(constructor.ContainingType, scope):
                return KeyOf(creation.Arguments, "resourceKey", $"new {constructor.ContainingType.Name}");
            case ISimpleAssignmentOperation { Target: IPropertyReferenceOperation { Property: { Name: "ResourceKey" } property } } assignment
                when IsExtension(property.ContainingType, scope):
                return new Lookup($"{property.ContainingType.Name}.ResourceKey", assignment.Value, assignment.Value.Syntax);
            default:
                return null;
        }
    }

    private static Lookup? KeyOf(ImmutableArray<IArgumentOperation> arguments, string name, string member)
    {
        foreach (IArgumentOperation argument in arguments)
        {
            if (argument.Parameter?.Name == name && !argument.IsImplicit)
            {
                return new Lookup(member, argument.Value, argument.Syntax);
            }
        }

        return null;
    }

    /// <summary>
    /// <c>TryGetResource</c> declared by a type that implements <c>IResourceNode</c>, or a lookup
    /// <c>ResourceNodeExtensions</c> declares.
    /// </summary>
    private static bool IsLookup(IMethodSymbol method, Scope scope)
    {
        INamedTypeSymbol? type = method.ContainingType?.OriginalDefinition;
        if (type is null)
        {
            return false;
        }

        if (scope.Extensions is { } extensions && SymbolEqualityComparer.Default.Equals(type, extensions))
        {
            return ExtensionLookups.Contains(method.Name);
        }

        return method.Name == "TryGetResource"
            && (SymbolEqualityComparer.Default.Equals(type, scope.Node) || type.AllInterfaces.Contains(scope.Node, SymbolEqualityComparer.Default));
    }

    private static bool IsExtension(INamedTypeSymbol? type, Scope scope) =>
        type is not null && scope.MarkupExtensions.Contains(type.OriginalDefinition, SymbolEqualityComparer.Default);

    /// <summary>One lookup: the member it calls, the key it is given, and where that key is written.</summary>
    private sealed class Lookup
    {
        public Lookup(string member, IOperation key, SyntaxNode place)
        {
            Member = member;
            Key = key;
            Place = place;
        }

        /// <summary>The lookup as a message names it.</summary>
        public string Member { get; }

        /// <summary>The key's value.</summary>
        public IOperation Key { get; }

        /// <summary>Where the finding is reported: the key's argument.</summary>
        public SyntaxNode Place { get; }
    }

    /// <summary>The symbols the rule compares against, resolved once per compilation.</summary>
    internal sealed class Scope
    {
        public Scope(IAssemblySymbol assembly, INamedTypeSymbol node, INamedTypeSymbol? extensions, ImmutableArray<INamedTypeSymbol> markupExtensions)
        {
            Assembly = assembly;
            Node = node;
            Extensions = extensions;
            MarkupExtensions = markupExtensions;
        }

        /// <summary>The compilation's own assembly.</summary>
        public IAssemblySymbol Assembly { get; }

        /// <summary><c>Avalonia.Controls.IResourceNode</c>.</summary>
        public INamedTypeSymbol Node { get; }

        /// <summary><c>Avalonia.Controls.ResourceNodeExtensions</c>, where the referenced Avalonia declares it.</summary>
        public INamedTypeSymbol? Extensions { get; }

        /// <summary><c>DynamicResourceExtension</c> and <c>StaticResourceExtension</c>, as far as the compilation can name them.</summary>
        public ImmutableArray<INamedTypeSymbol> MarkupExtensions { get; }
    }
}
