using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace Bennewitz.Ninja.CodeQuality.Rules;

/// <summary>
/// BNCQ1019: the function given to <c>RetryWhen</c> limits the retries with <c>Take(n)</c>.
/// </summary>
/// <remarks>
/// <para>
/// ⭐ <b>What the function returns decides when the whole sequence ends, and <c>Take</c> ends it as the
/// last retry starts.</b> Measured on Windows with Rx 6.1.0: with two retries allowed and tries that
/// take 60 ms, the third try was started and then disposed, its value never arrived, and the
/// subscriber heard a completion. When every try fails it hears a completion too, and no error. The
/// fix is visible at the call: <c>SelectMany</c>, which waits while retries are left and throws the
/// failure on when they are not.
/// </para>
/// <para>
/// ⚠ <b>Only a chain measured to end that way.</b> From the failures to what the function returns:
/// <c>Take</c> by count, with nothing around it but <c>Delay</c>, <c>Select</c>, <c>SelectMany</c>,
/// <c>Do</c>, <c>Where</c> and <c>ObserveOn</c>. A <c>Concat</c> or a <c>Merge</c> after it can keep
/// the sequence alive, and <c>Concat</c> with the later failures was measured correct, so any other
/// operator leaves the call unread. A <c>Take</c> inside a lambda, on a timer, is another sequence's.
/// </para>
/// <para>
/// ⚠ <b><c>TakeWhile</c> is not reported.</b> It lets the last try finish. It hides the last failure as
/// <c>Take</c> does, but a retry inside a longer-lived sequence may want that, measured: under a
/// <c>Switch</c>, a failure passed on ended every later operation, and one reported by a <c>Do</c>
/// before the <c>RetryWhen</c> was still told.
/// </para>
/// <para>
/// ⛔ <b>Inert where System.Reactive is not referenced.</b>
/// </para>
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
internal sealed class RxRetryTakeAnalyzer : ScopedAnalyzer<RxRetryTakeAnalyzer.Scope>
{
    /// <summary>The rule's ID. Public API: a consumer's suppressions name it.</summary>
    public const string Id = "BNCQ1019";

    private static readonly DiagnosticDescriptor Rule = new(
        Id,
        title: "The function given to RetryWhen limits the retries with Take",
        messageFormat: "This Take completes as the last retry starts, and RetryWhen ends with it: a last try that has not answered yet is cut short, and when every try fails the subscriber hears a completion and no error. Use SelectMany((error, i) => i < n ? Observable.Timer(delay, scheduler) : Observable.Throw<long>(error)).",
        Catalog.Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "RetryWhen ends when the sequence its function returns ends. Limited with Take(n), that sequence completes with the failure that starts the last retry, so a last try that waits is disposed before it answers, and a last failure arrives as a completion.",
        helpLinkUri: Catalog.HelpLink(Id));

    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Rule);

    /// <inheritdoc />
    protected override Scope? EnterScope(Compilation compilation, AnalyzerOptions options, CancellationToken cancellationToken) =>
        compilation.GetTypeByMetadataName(Reactive.Observable) is { } observable ? new Scope(observable) : null;

    /// <inheritdoc />
    protected override void Register(CompilationStartAnalysisContext context, Scope scope) =>
        context.RegisterOperationAction(operationContext => Check(operationContext, scope), OperationKind.Invocation);

    private static void Check(OperationAnalysisContext context, Scope scope)
    {
        var retry = (IInvocationOperation)context.Operation;
        if (retry.TargetMethod.Name != "RetryWhen" || !Reactive.IsDeclaredBy(retry.TargetMethod, scope.Observable))
        {
            return;
        }

        foreach (IArgumentOperation argument in retry.Arguments)
        {
            if (Calls.Function(argument.Value) is not { Symbol.Parameters.Length: 1 } function)
            {
                continue;
            }

            foreach (IOperation operation in function.Body.Descendants())
            {
                if (operation is IReturnOperation { ReturnedValue: { } returned }
                    && Bodies.Nearest(operation) == function
                    && LimitingTake(returned, function.Symbol.Parameters[0], scope) is { } take)
                {
                    context.ReportDiagnostic(Diagnostic.Create(Rule, Calls.NameOf(take)));
                }
            }
        }
    }

    /// <summary>
    /// The <c>Take</c> on the way from the failures to what the function returns, where every other
    /// operator on it ends when its source does; null for any other chain.
    /// </summary>
    private static IInvocationOperation? LimitingTake(IOperation returned, IParameterSymbol failures, Scope scope)
    {
        IInvocationOperation? take = null;
        IOperation current = Bodies.Unwrap(returned);
        while (current is IInvocationOperation { Arguments.Length: > 0 } call && Reactive.IsDeclaredBy(call.TargetMethod, scope.Observable))
        {
            switch (call.TargetMethod.Name)
            {
                case "Take" when call.TargetMethod.Parameters.Length > 1 && call.TargetMethod.Parameters[1].Type.SpecialType == SpecialType.System_Int32:
                    take = call;
                    break;
                case "Delay" or "Select" or "SelectMany" or "Do" or "Where" or "ObserveOn":
                    break;
                default:
                    return null;
            }

            current = Bodies.Unwrap(call.Arguments[0].Value);
        }

        return current is IParameterReferenceOperation reference && SymbolEqualityComparer.Default.Equals(reference.Parameter, failures) ? take : null;
    }

    /// <summary>System.Reactive's operators, as this compilation sees them.</summary>
    internal sealed class Scope
    {
        public Scope(INamedTypeSymbol observable) => Observable = observable;

        public INamedTypeSymbol Observable { get; }
    }
}
