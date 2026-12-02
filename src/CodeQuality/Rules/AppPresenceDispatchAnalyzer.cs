using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace Bennewitz.Ninja.CodeQuality.Rules;

/// <summary>
/// BNCQ3005: whether an application exists decides whether work runs on the UI thread.
/// </summary>
/// <remarks>
/// <para>
/// ⭐ <b>An application can exist with nobody pumping its dispatcher.</b> Under headless <c>PerAssembly</c>
/// isolation every test in the assembly sees one application, the session's, whose dispatcher runs only inside a
/// dispatch; a test that runs the code outside one posts work that never runs. The same holds once an
/// application's main loop has ended. Measured elsewhere, on Avalonia 12.1.6: such a branch broke ordinary tests
/// the moment their assembly moved to <c>PerAssembly</c>. What decides whether the work may run here is the
/// thread, <c>Dispatcher.UIThread.CheckAccess()</c>, not the application's presence.
/// </para>
/// <para>
/// ⚠ <b>What it reads</b>: a condition, in an <c>if</c> with an <c>else</c> or a conditional expression, that
/// tests <c>Application.Current</c> against null, by <c>is null</c>, <c>is not null</c>, <c>== null</c>,
/// <c>!= null</c>, or <c>is { }</c> and <c>is not { }</c> with or without a variable, alone or joined to other
/// tests by <c>&amp;&amp;</c>, <c>||</c> or <c>!</c>, where one arm calls <c>Post</c>, <c>InvokeAsync</c>,
/// <c>Invoke</c> or <c>RunJobs</c> on a dispatcher and the other does not. A null-guarded read,
/// <c>Application.Current?.PlatformSettings</c>, or an <c>is { } app</c> that guards a use of <c>app</c>, chooses
/// no thread and is not reported; nor is an <c>if</c> with no <c>else</c>, which measured real code never used to
/// choose one.
/// </para>
/// <para>
/// ⛔ <b>Inert where <c>Avalonia.Base</c> is not referenced</b>, directly or through another package or project, or
/// where the compilation cannot name <c>Avalonia.Application</c>.
/// </para>
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
internal sealed class AppPresenceDispatchAnalyzer : ScopedAnalyzer<AppPresenceDispatchAnalyzer.Scope>
{
    /// <summary>The rule's ID. Public API: a consumer's suppressions name it.</summary>
    public const string Id = "BNCQ3005";

    private static readonly DiagnosticDescriptor Rule = new(
        Id,
        title: "Whether an application exists decides whether work runs on the UI thread",
        messageFormat: "Whether Application.Current is null decides here between running this work inline and posting it to a dispatcher, but an application can exist with nobody pumping its dispatcher, in a headless test or after its main loop ends, and the posted work never runs. Decide by the thread, Dispatcher.UIThread.CheckAccess(), or take the dispatcher as a dependency a test can replace.",
        Catalog.Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "A branch that runs work inline when Application.Current is null and posts it to a dispatcher otherwise assumes an application means a running message loop. Under headless PerAssembly isolation every test sees the session's application, whose dispatcher runs only inside a dispatch, and after an application's main loop ends nobody pumps it either, so the posted work never runs. Decide by Dispatcher.UIThread.CheckAccess(), or take the dispatcher as a dependency a test can replace.",
        helpLinkUri: Catalog.HelpLink(Id));

    private static readonly ImmutableHashSet<string> DispatchNames = ImmutableHashSet.Create(new[] { "Post", "InvokeAsync", "Invoke", "RunJobs" });

    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Rule);

    /// <inheritdoc />
    protected override Scope? EnterScope(Compilation compilation, AnalyzerOptions options, CancellationToken cancellationToken)
    {
        IPropertySymbol? current = ApplicationValues.Current(compilation);
        INamedTypeSymbol? dispatcher = compilation.GetTypeByMetadataName("Avalonia.Threading.Dispatcher");
        return current is null || dispatcher is null
            ? null
            : new Scope(current, dispatcher, compilation.GetTypeByMetadataName("Avalonia.Threading.IDispatcher"));
    }

    /// <inheritdoc />
    protected override void Register(CompilationStartAnalysisContext context, Scope scope) =>
        context.RegisterOperationAction(operationContext => Check(operationContext, scope), OperationKind.PropertyReference);

    private static void Check(OperationAnalysisContext context, Scope scope)
    {
        IOperation reference = context.Operation;
        if (!ApplicationValues.IsCurrent(reference, scope.Current) || NullTest(reference) is not { } test)
        {
            return;
        }

        IOperation condition = test;
        while (condition.Parent is IBinaryOperation { OperatorKind: BinaryOperatorKind.ConditionalAnd or BinaryOperatorKind.ConditionalOr }
               or IUnaryOperation { OperatorKind: UnaryOperatorKind.Not })
        {
            condition = condition.Parent;
        }

        if (condition.Parent is IConditionalOperation { WhenFalse: { } whenFalse } choice
            && choice.Condition == condition
            && Dispatches(choice.WhenTrue, scope) != Dispatches(whenFalse, scope))
        {
            context.ReportDiagnostic(Diagnostic.Create(Rule, reference.Syntax.GetLocation()));
        }
    }

    /// <summary>The null test <paramref name="reference"/> is the subject of, or null where it is none.</summary>
    private static IOperation? NullTest(IOperation reference)
    {
        IOperation subject = reference;
        IOperation? parent = reference.Parent;
        while (parent is IConversionOperation)
        {
            subject = parent;
            parent = parent.Parent;
        }

        switch (parent)
        {
            case IIsPatternOperation isPattern when isPattern.Value == subject && TestsForNull(isPattern.Pattern):
                return isPattern;
            case IBinaryOperation { OperatorKind: BinaryOperatorKind.Equals or BinaryOperatorKind.NotEquals } binary
                when IsNull(binary.LeftOperand == subject ? binary.RightOperand : binary.LeftOperand):
                return binary;
            default:
                return null;
        }
    }

    /// <summary><c>null</c>, <c>not null</c>, <c>{ }</c> or <c>not { }</c>, with or without a variable.</summary>
    private static bool TestsForNull(IPatternOperation pattern) => pattern switch
    {
        IConstantPatternOperation constant => IsNull(constant.Value),
        INegatedPatternOperation negated => TestsForNull(negated.Pattern),
        IRecursivePatternOperation recursive => recursive.PropertySubpatterns.IsEmpty && recursive.DeconstructionSubpatterns.IsEmpty,
        _ => false,
    };

    private static bool IsNull(IOperation operation) =>
        ApplicationValues.Unconverted(operation) is { ConstantValue: { HasValue: true, Value: null } };

    /// <summary>Whether <paramref name="arm"/> calls <c>Post</c>, <c>InvokeAsync</c>, <c>Invoke</c> or <c>RunJobs</c> on a dispatcher.</summary>
    private static bool Dispatches(IOperation arm, Scope scope) =>
        arm.DescendantsAndSelf().OfType<IInvocationOperation>().Any(call =>
            DispatchNames.Contains(call.TargetMethod.Name) && IsDispatcher(call.TargetMethod.ContainingType, scope));

    private static bool IsDispatcher(INamedTypeSymbol? type, Scope scope) =>
        type is not null
        && (SymbolEqualityComparer.Default.Equals(type, scope.Dispatcher)
            || (scope.DispatcherInterface is { } contract
                && (SymbolEqualityComparer.Default.Equals(type, contract) || type.AllInterfaces.Contains(contract, SymbolEqualityComparer.Default))));

    /// <summary>The symbols the rule compares against, resolved once per compilation.</summary>
    internal sealed class Scope
    {
        public Scope(IPropertySymbol current, INamedTypeSymbol dispatcher, INamedTypeSymbol? dispatcherInterface)
        {
            Current = current;
            Dispatcher = dispatcher;
            DispatcherInterface = dispatcherInterface;
        }

        /// <summary><c>Avalonia.Application.Current</c>.</summary>
        public IPropertySymbol Current { get; }

        /// <summary><c>Avalonia.Threading.Dispatcher</c>.</summary>
        public INamedTypeSymbol Dispatcher { get; }

        /// <summary><c>Avalonia.Threading.IDispatcher</c>, where the referenced Avalonia declares it.</summary>
        public INamedTypeSymbol? DispatcherInterface { get; }
    }
}
