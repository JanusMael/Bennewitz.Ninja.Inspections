using System.Collections.Concurrent;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace Bennewitz.Ninja.CodeQuality.Rules;

/// <summary>
/// BNCQ3012: a view loads its markup by <c>AvaloniaXamlLoader.Load(this)</c> alone and reads a field that nothing then
/// sets.
/// </summary>
/// <remarks>
/// <para>
/// ⭐ <b>The fields of a view's named controls are set by the <c>InitializeComponent</c> Avalonia's generator writes</b>,
/// which loads the markup and then finds each name. Measured headless on Avalonia 12.2.2: after
/// <c>AvaloniaXamlLoader.Load(this)</c> alone the field is null, and after <c>InitializeComponent()</c> it holds the
/// control. The build is clean and the control is on the screen, so the first use is a
/// <see cref="NullReferenceException"/>.
/// </para>
/// <para>
/// ⚠ <b>The old template hides it</b>: a hand-written <c>private void InitializeComponent()</c> that calls the loader is
/// the better match for <c>InitializeComponent()</c> than the generated one, whose parameter is optional, so a
/// constructor that looks right calls the wrong one. A call is told by the method it binds, never by its name.
/// </para>
/// <para>
/// ⭐ <b>Only where the type reads such a field and nothing it wrote sets one.</b> A view that names its controls and
/// finds them itself, or never touches them, is common and right: reporting each would be 1,214 reports for 9 defects
/// in the projects searched. A test of the field for null is no use of it, nor is a <c>?.</c> on it, nor
/// <c>Send ?? this.FindControl&lt;Button&gt;("Send")</c>, which four of the first six findings on real code had.
/// </para>
/// <para>
/// ⚠ <b>A generated field is one declared in a file a tool wrote</b>, as <see cref="GeneratedFiles"/> tells one. Bodies in
/// such files are never handed to the rule, so a call or an assignment it sees is the application's own. A field read
/// from another type, and a generated <c>InitializeComponent</c> called from one, are not seen.
/// </para>
/// <para>
/// ⛔ <b>Inert where the compilation cannot name <c>Avalonia.Markup.Xaml.AvaloniaXamlLoader</c>.</b>
/// </para>
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
internal sealed class ViewLoadedAloneAnalyzer : ScopedAnalyzer<INamedTypeSymbol>
{
    /// <summary>The rule's ID. Public API: a consumer's suppressions name it.</summary>
    public const string Id = "BNCQ3012";

    private static readonly DiagnosticDescriptor Rule = new(
        Id,
        title: "A view loads its markup without setting the fields of its named controls",
        messageFormat: "AvaloniaXamlLoader.Load(this) loads the markup and sets no field, and nothing else here sets '{0}', so it is still null where {1} reads it. Call the InitializeComponent() Avalonia generates, and delete one written by hand, which is called in its place.",
        Catalog.Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "Avalonia's generator declares a field for each named control of a view and writes an InitializeComponent that loads the markup and then sets every field. AvaloniaXamlLoader.Load(this) loads the markup alone. A view that calls it and not the generated method shows its controls and keeps every field null, so the first use of one is a NullReferenceException. A hand-written InitializeComponent() without a parameter, as older templates have, is called in place of the generated one. Delete it, and call InitializeComponent() from the constructor.",
        helpLinkUri: Catalog.HelpLink(Id));

    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Rule);

    /// <inheritdoc />
    protected override INamedTypeSymbol? EnterScope(Compilation compilation, AnalyzerOptions options, CancellationToken cancellationToken) =>
        compilation.GetTypeByMetadataName("Avalonia.Markup.Xaml.AvaloniaXamlLoader");

    /// <inheritdoc />
    protected override void Register(CompilationStartAnalysisContext context, INamedTypeSymbol scope) =>
        context.RegisterSymbolStartAction(typeContext =>
        {
            var type = (INamedTypeSymbol)typeContext.Symbol;
            ImmutableHashSet<IFieldSymbol> generated = GeneratedFields(type, typeContext.CancellationToken);
            if (generated.IsEmpty)
            {
                return;
            }

            var seen = new Seen();
            typeContext.RegisterOperationAction(operation => Call((IInvocationOperation)operation.Operation, scope, type, seen, operation.CancellationToken), OperationKind.Invocation);
            typeContext.RegisterOperationAction(operation => Field((IFieldReferenceOperation)operation.Operation, generated, seen, operation.ContainingSymbol), OperationKind.FieldReference);
            typeContext.RegisterSymbolEndAction(end => Report(end, seen));
        }, SymbolKind.NamedType);

    /// <summary>The instance fields of a type that a tool declared, where a tool wrote its <c>InitializeComponent</c> too.</summary>
    private static ImmutableHashSet<IFieldSymbol> GeneratedFields(INamedTypeSymbol type, CancellationToken cancellationToken)
    {
        // One declaration is a type nobody generated a part of.
        if (type.DeclaringSyntaxReferences.Length < 2 || !type.GetMembers("InitializeComponent").Any(method => IsGenerated(method, cancellationToken)))
        {
            return ImmutableHashSet<IFieldSymbol>.Empty.WithComparer(SymbolEqualityComparer.Default);
        }

        return type.GetMembers().OfType<IFieldSymbol>()
            .Where(field => !field.IsStatic && IsGenerated(field, cancellationToken))
            .ToImmutableHashSet<IFieldSymbol>(SymbolEqualityComparer.Default);
    }

    private static bool IsGenerated(ISymbol member, CancellationToken cancellationToken) =>
        member.DeclaringSyntaxReferences.Length > 0
        && member.DeclaringSyntaxReferences.All(reference => GeneratedFiles.Is(reference.SyntaxTree, cancellationToken));

    /// <summary>Notes a load of the view's own markup, and a call to the <c>InitializeComponent</c> a tool wrote for it.</summary>
    private static void Call(IInvocationOperation call, INamedTypeSymbol loader, INamedTypeSymbol type, Seen seen, CancellationToken cancellationToken)
    {
        IMethodSymbol method = call.TargetMethod;
        if (method.Name == "Load" && SymbolEqualityComparer.Default.Equals(method.ContainingType, loader)
            && call.Arguments.Any(argument => Bodies.Unwrap(argument.Value) is IInstanceReferenceOperation))
        {
            seen.Loads.Add(Calls.NameOf(call));
        }
        else if (method.Name == "InitializeComponent" && SymbolEqualityComparer.Default.Equals(method.ContainingType, type) && IsGenerated(method, cancellationToken))
        {
            seen.CallsGenerated = true;
        }
    }

    /// <summary>Notes a generated field the type's own code sets, or uses.</summary>
    private static void Field(IFieldReferenceOperation reference, ImmutableHashSet<IFieldSymbol> generated, Seen seen, ISymbol member)
    {
        if (!generated.Contains(reference.Field))
        {
            return;
        }

        switch (reference.Parent)
        {
            case ISimpleAssignmentOperation assignment when assignment.Target == reference:
            case ICoalesceAssignmentOperation filled when filled.Target == reference:
            case IArgumentOperation { Parameter.RefKind: RefKind.Ref or RefKind.Out }:
                seen.Set.TryAdd(reference.Field, true);
                break;
            case INameOfOperation or IIsPatternOperation or IConditionalAccessOperation:
            case ICoalesceOperation coalesce when coalesce.Value == reference:
            case IBinaryOperation { OperatorKind: BinaryOperatorKind.Equals or BinaryOperatorKind.NotEquals }:
            case IConversionOperation { Parent: IBinaryOperation { OperatorKind: BinaryOperatorKind.Equals or BinaryOperatorKind.NotEquals } }:
                break;
            default:
                seen.Uses.Add((reference.Field, reference.Syntax.GetLocation(), member));
                break;
        }
    }

    /// <summary>One finding for a type, at its load, naming the first field, in source order, that is used and never set.</summary>
    private static void Report(SymbolAnalysisContext context, Seen seen)
    {
        if (seen.CallsGenerated || seen.Loads.IsEmpty)
        {
            return;
        }

        List<(IFieldSymbol Field, Location Location, ISymbol Member)> unset =
            [.. seen.Uses.Where(use => !seen.Set.ContainsKey(use.Field)).OrderBy(use => use.Location.SourceTree?.FilePath, StringComparer.Ordinal).ThenBy(use => use.Location.SourceSpan.Start)];
        if (unset.Count > 0)
        {
            Location load = seen.Loads.OrderBy(place => place.SourceTree?.FilePath, StringComparer.Ordinal).ThenBy(place => place.SourceSpan.Start).First();
            context.ReportDiagnostic(Diagnostic.Create(Rule, load, unset[0].Field.Name, Named(unset[0].Member)));
        }
    }

    /// <summary>The member a use is in, as the message names it.</summary>
    private static string Named(ISymbol member) => member switch
    {
        IMethodSymbol { MethodKind: MethodKind.Constructor } => "the constructor",
        IMethodSymbol { AssociatedSymbol: { } property } => property.Name,
        _ => member.Name,
    };

    /// <summary>What one type's own code does, filled as its bodies are read, which may be at once.</summary>
    private sealed class Seen
    {
        private volatile bool _callsGenerated;

        public ConcurrentBag<Location> Loads { get; } = [];

        public ConcurrentBag<(IFieldSymbol Field, Location Location, ISymbol Member)> Uses { get; } = [];

        public ConcurrentDictionary<IFieldSymbol, bool> Set { get; } = new(SymbolEqualityComparer.Default);

        public bool CallsGenerated
        {
            get => _callsGenerated;
            set => _callsGenerated = value;
        }
    }
}
