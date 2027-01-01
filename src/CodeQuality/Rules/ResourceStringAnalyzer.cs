using System.Collections.Concurrent;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;

namespace Bennewitz.Ninja.CodeQuality.Rules;

/// <summary>
/// BNCQ1015: a string resource is read nowhere, or a resource class is read by name. No counterpart.
/// </summary>
/// <remarks>
/// <para>
/// ⭐ <b>A resource class is found by what it is</b>, by plans/00018 decision 7: a class the compilation declares, marked
/// <c>[GeneratedCode]</c> by <c>System.Resources.Tools.StronglyTypedResourceBuilder</c>, which ResXFileCodeGenerator
/// writes, or by <c>Microsoft.Build.Tasks.StronglyTypedResourceBuilder</c>, which MSBuild's <c>GenerateResource</c>
/// writes, with a static <c>ResourceManager</c> of type <c>System.Resources.ResourceManager</c>. Its keys are its other
/// static properties but <c>Culture</c>, whatever its name or folder.
/// </para>
/// <para>
/// ⭐ <b>A key is read where the compilation's code names its property outside its class</b>, <c>nameof</c>, an alias
/// and <c>global::</c> included and a comment never, in a file a tool wrote too; <b>or where a XAML additional file,
/// <c>.axaml</c> or <c>.xaml</c>, names <c>Class.Key</c> outside an XML comment</b>, the class matched by its name
/// alone, by decision 8. Avalonia hands its markup to analyzers; WPF and MAUI do not, so in a compilation that
/// references either and has no <c>.xaml</c> additional file no key is reported unused, by decision 9.
/// </para>
/// <para>
/// ⚠ <b>An unused key is reported at its property, in the designer file a tool wrote</b>, by decision 11, so the rule
/// reads and reports in generated code, and is silenced by <c>[assembly: SuppressMessage]</c> targeting the property,
/// since the file is regenerated. Measured: the compiler ignores its <c>Target</c> unless its <c>Scope</c> is
/// <c>"member"</c>. It reads one compilation: a key only a test project or another assembly reads is
/// reported, by decision 12.
/// </para>
/// <para>
/// ⚠ <b>A read by name is reported</b>, by decision 10: outside the class, a reference to its <c>ResourceManager</c>
/// or a <c>typeof</c> of it, in a file no tool wrote, told by <see cref="GeneratedFiles"/>. A key read by name is one
/// no rule can see.
/// </para>
/// <para>
/// ⛔ <b>Inert where the compilation declares no resource class, and in a test project</b>, one that references a
/// framework <see cref="TestFrameworks"/> names.
/// </para>
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
internal sealed class ResourceStringAnalyzer : ScopedAnalyzer<ResourceStringAnalyzer.Scope>
{
    /// <summary>The rule's ID. Public API: a consumer's suppressions name it.</summary>
    public const string Id = "BNCQ1015";

    private static readonly DiagnosticDescriptor Rule = new(
        Id,
        title: "A string resource is read nowhere, or read by name",
        messageFormat: "{0}",
        Catalog.Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "A strongly-typed resource class's key that the project's code and markup never read ships unread in every locale. A key read by name, through the class's ResourceManager or a typeof of the class, is invisible to that check, so the read by name is reported where it is written. The rule reads one compilation: a key only a test project or another assembly reads is reported, and suppressed with [assembly: SuppressMessage] whose Scope is \"member\" and whose Target is its property.",
        helpLinkUri: Catalog.HelpLink(Id),
        customTags: WellKnownDiagnosticTags.CompilationEnd);

    /// <summary>The names <c>[GeneratedCode]</c> carries on a strongly-typed resource class.</summary>
    /// <remarks>
    /// ⛔ <b>Built from an array, never a <c>params</c> list</b>, which binds to the <c>ReadOnlySpan</c> overload and
    /// makes the analyzer reference System.Memory, which the compiler host does not load beside it.
    /// </remarks>
    private static readonly ImmutableHashSet<string> Builders = ImmutableHashSet.CreateRange(
        StringComparer.Ordinal,
        new[] { "System.Resources.Tools.StronglyTypedResourceBuilder", "Microsoft.Build.Tasks.StronglyTypedResourceBuilder" });

    /// <summary>The frameworks whose markup reaches no analyzer unless the project adds it, by assembly name.</summary>
    private static readonly ImmutableHashSet<string> MarkupHidden = ImmutableHashSet.CreateRange(StringComparer.OrdinalIgnoreCase, new[] { "PresentationFramework", "Microsoft.Maui.Controls" });

    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Rule);

    /// <summary>
    /// Generated code is read, so a key read there counts, and reported in, so an unused key is reported at its
    /// property in the designer file.
    /// </summary>
    protected override GeneratedCodeAnalysisFlags GeneratedCode => GeneratedCodeAnalysisFlags.Analyze | GeneratedCodeAnalysisFlags.ReportDiagnostics;

    /// <inheritdoc />
    protected override Scope? EnterScope(Compilation compilation, AnalyzerOptions options, CancellationToken cancellationToken)
    {
        bool markupHidden = false;
        foreach (AssemblyIdentity identity in compilation.ReferencedAssemblyNames)
        {
            if (TestFrameworks.Is(identity))
            {
                return null;
            }

            markupHidden |= MarkupHidden.Contains(identity.Name);
        }

        if (!compilation.ContainsSymbolsWithName("ResourceManager", SymbolFilter.Member, cancellationToken)
            || compilation.GetTypeByMetadataName("System.Resources.ResourceManager") is not { } manager)
        {
            return null;
        }

        var classes = new List<ResourceClass>();
        foreach (ISymbol symbol in compilation.GetSymbolsWithName("ResourceManager", SymbolFilter.Member, cancellationToken))
        {
            if (symbol is IPropertySymbol { IsStatic: true } property
                && SymbolEqualityComparer.Default.Equals(property.Type, manager)
                && property.ContainingType is { } type
                && IsBuilt(type))
            {
                classes.Add(new ResourceClass(
                    type,
                    property,
                    [.. type.GetMembers().OfType<IPropertySymbol>().Where(key => key.IsStatic && key.Name is not ("ResourceManager" or "Culture"))]));
            }
        }

        return classes.Count == 0 ? null : new Scope([.. classes], markupHidden);
    }

    /// <summary>Whether <paramref name="type"/> carries <c>[GeneratedCode]</c> naming either builder.</summary>
    private static bool IsBuilt(INamedTypeSymbol type) =>
        type.GetAttributes().Any(attribute =>
            attribute.AttributeClass?.ToDisplayString() == "System.CodeDom.Compiler.GeneratedCodeAttribute"
            && attribute.ConstructorArguments.Length > 0
            && attribute.ConstructorArguments[0].Value is string tool
            && Builders.Contains(tool));

    /// <inheritdoc />
    protected override void Register(CompilationStartAnalysisContext context, Scope scope)
    {
        var read = new ConcurrentDictionary<IPropertySymbol, byte>(SymbolEqualityComparer.Default);
        var byName = new ConcurrentBag<Diagnostic>();
        var generated = new ConcurrentDictionary<SyntaxTree, bool>();
        var names = new HashSet<string>(scope.Classes.SelectMany(resource => resource.Keys.Select(key => key.Name)), StringComparer.Ordinal) { "ResourceManager" };

        context.RegisterSyntaxNodeAction(
            node =>
            {
                var name = (IdentifierNameSyntax)node.Node;
                if (!names.Contains(name.Identifier.ValueText) || name.IsPartOfStructuredTrivia())
                {
                    return;
                }

                if (node.SemanticModel.GetSymbolInfo(name, node.CancellationToken).Symbol is not IPropertySymbol property
                    || Owner(property, scope) is not { } owner
                    || Inside(name, owner))
                {
                    return;
                }

                if (!SymbolEqualityComparer.Default.Equals(property, owner.Manager))
                {
                    read.TryAdd(property, 0);
                }
                else if (!generated.GetOrAdd(name.SyntaxTree, tree => GeneratedFiles.Is(tree, node.CancellationToken)))
                {
                    byName.Add(Diagnostic.Create(Rule, Place(name).GetLocation(), ByName($"{owner.Type.Name}.ResourceManager", owner)));
                }
            },
            SyntaxKind.IdentifierName);

        context.RegisterSyntaxNodeAction(
            node =>
            {
                var typeOf = (TypeOfExpressionSyntax)node.Node;
                if (node.SemanticModel.GetTypeInfo(typeOf.Type, node.CancellationToken).Type is not INamedTypeSymbol type
                    || scope.Classes.FirstOrDefault(resource => SymbolEqualityComparer.Default.Equals(resource.Type, type)) is not { } owner
                    || Inside(typeOf, owner)
                    || generated.GetOrAdd(typeOf.SyntaxTree, tree => GeneratedFiles.Is(tree, node.CancellationToken)))
                {
                    return;
                }

                byName.Add(Diagnostic.Create(Rule, typeOf.GetLocation(), ByName($"typeof({owner.Type.Name})", owner)));
            },
            SyntaxKind.TypeOfExpression);

        context.RegisterCompilationEndAction(end =>
        {
            foreach (Diagnostic diagnostic in byName)
            {
                end.ReportDiagnostic(diagnostic);
            }

            ImmutableArray<AdditionalText> markup = [.. end.Options.AdditionalFiles.Where(file => IsMarkup(file.Path))];
            if (scope.MarkupHidden && !markup.Any(file => file.Path.EndsWith(".xaml", StringComparison.OrdinalIgnoreCase)))
            {
                return;
            }

            HashSet<(string Class, string Key)> written = MarkupReads(markup, end.CancellationToken);
            foreach (ResourceClass resource in scope.Classes)
            {
                foreach (IPropertySymbol key in resource.Keys)
                {
                    if (read.ContainsKey(key) || written.Contains((resource.Type.Name, key.Name)))
                    {
                        continue;
                    }

                    Location? place = key.Locations.FirstOrDefault(location => location.IsInSource);
                    if (place is not null)
                    {
                        end.ReportDiagnostic(Diagnostic.Create(
                            Rule,
                            place,
                            $"The string resource {resource.Type.ToDisplayString()}.{key.Name} is read nowhere in this project's code or markup, so every locale ships it unread. Delete the key from every locale's file; where a test or another assembly reads it, suppress BNCQ1015 with [assembly: SuppressMessage] whose Scope is \"member\" and whose Target is this property."));
                    }
                }
            }
        });
    }

    /// <summary>The resource class whose key or <c>ResourceManager</c> <paramref name="property"/> is, or null.</summary>
    private static ResourceClass? Owner(IPropertySymbol property, Scope scope)
    {
        foreach (ResourceClass resource in scope.Classes)
        {
            if (SymbolEqualityComparer.Default.Equals(property.ContainingType, resource.Type))
            {
                return SymbolEqualityComparer.Default.Equals(property, resource.Manager) || resource.Keys.Contains(property, SymbolEqualityComparer.Default) ? resource : null;
            }
        }

        return null;
    }

    /// <summary>Whether <paramref name="node"/> is written inside one of the class's own declarations.</summary>
    private static bool Inside(SyntaxNode node, ResourceClass resource) =>
        resource.Type.DeclaringSyntaxReferences.Any(declaration => declaration.SyntaxTree == node.SyntaxTree && declaration.Span.Contains(node.Span));

    /// <summary>Where a read by name is reported: the member access that names the property, or the name alone.</summary>
    private static SyntaxNode Place(IdentifierNameSyntax name) =>
        name.Parent is MemberAccessExpressionSyntax access && access.Name == name ? access : name;

    private static string ByName(string written, ResourceClass resource) =>
        $"{written} reads {resource.Type.ToDisplayString()}'s resources by name, where no rule can see which keys it reads, so a key read only this way is reported unused and may be deleted. Read each key through its property, {resource.Type.Name}.<Key>.";

    /// <summary>Whether a file the build hands to analyzers is markup, by its name.</summary>
    internal static bool IsMarkup(string path) =>
        path.EndsWith(".axaml", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".xaml", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Every <c>Class.Key</c> pair the markup writes outside an XML comment: each adjacent pair of names in a dotted
    /// chain, so <c>{x:Static p:Strings.Key}</c> and <c>App.Strings.Key</c> both read <c>Strings.Key</c>.
    /// </summary>
    internal static HashSet<(string Class, string Key)> MarkupReads(IEnumerable<AdditionalText> files, CancellationToken cancellationToken)
    {
        var pairs = new HashSet<(string, string)>();
        foreach (AdditionalText file in files)
        {
            SourceText? text = file.GetText(cancellationToken);
            if (text is not null)
            {
                Read(WithoutComments(text.ToString()), pairs);
            }
        }

        return pairs;
    }

    private static string WithoutComments(string markup)
    {
        var kept = new System.Text.StringBuilder(markup.Length);
        int at = 0;
        while (at < markup.Length)
        {
            int open = markup.IndexOf("<!--", at, StringComparison.Ordinal);
            if (open < 0)
            {
                kept.Append(markup, at, markup.Length - at);
                break;
            }

            kept.Append(markup, at, open - at);
            int close = markup.IndexOf("-->", open + 4, StringComparison.Ordinal);
            if (close < 0)
            {
                break;
            }

            kept.Append(' ');
            at = close + 3;
        }

        return kept.ToString();
    }

    private static void Read(string markup, HashSet<(string, string)> pairs)
    {
        string? previous = null;
        int at = 0;
        while (at < markup.Length)
        {
            char c = markup[at];
            if (IsNameStart(c))
            {
                int start = at;
                while (at < markup.Length && IsNamePart(markup[at]))
                {
                    at++;
                }

                string name = markup.Substring(start, at - start);
                if (previous is not null)
                {
                    pairs.Add((previous, name));
                }

                previous = at < markup.Length && markup[at] == '.' && at + 1 < markup.Length && IsNameStart(markup[at + 1]) ? name : null;
                if (previous is not null)
                {
                    at++;
                }
            }
            else
            {
                previous = null;
                at++;
            }
        }
    }

    private static bool IsNameStart(char c) => char.IsLetter(c) || c == '_';

    private static bool IsNamePart(char c) => char.IsLetterOrDigit(c) || c == '_';

    /// <summary>One strongly-typed resource class: its type, its <c>ResourceManager</c>, and its keys.</summary>
    internal sealed class ResourceClass
    {
        public ResourceClass(INamedTypeSymbol type, IPropertySymbol manager, ImmutableArray<IPropertySymbol> keys)
        {
            Type = type;
            Manager = manager;
            Keys = keys;
        }

        public INamedTypeSymbol Type { get; }

        public IPropertySymbol Manager { get; }

        public ImmutableArray<IPropertySymbol> Keys { get; }
    }

    /// <summary>The resource classes the compilation declares, and whether its markup may not reach the analyzer.</summary>
    internal sealed class Scope
    {
        public Scope(ImmutableArray<ResourceClass> classes, bool markupHidden)
        {
            Classes = classes;
            MarkupHidden = markupHidden;
        }

        /// <summary>Every strongly-typed resource class the compilation declares.</summary>
        public ImmutableArray<ResourceClass> Classes { get; }

        /// <summary>Whether it references WPF or MAUI, whose markup reaches an analyzer only where the project adds it.</summary>
        public bool MarkupHidden { get; }
    }
}
