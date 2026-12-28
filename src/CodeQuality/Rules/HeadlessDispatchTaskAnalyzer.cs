using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace Bennewitz.Ninja.CodeQuality.Rules;

/// <summary>
/// BNCQ3011: a headless dispatch is given a body whose task nobody awaits, so what the body throws is lost.
/// </summary>
/// <remarks>
/// <para>
/// ⭐ <b><c>Dispatch(async () =&gt; { … })</c> passes whatever its body does.</b> <c>HeadlessUnitTestSession.Dispatch</c>
/// has no overload for a <c>Func&lt;Task&gt;</c>, so an <c>async</c> lambda that returns nothing binds
/// <c>Dispatch&lt;TResult&gt;(Func&lt;TResult&gt;, …)</c> with <c>TResult</c> as <c>Task</c>, and the call returns a
/// <c>Task&lt;Task&gt;</c>. A test that awaits or returns it waits for the outer task alone. Measured headless on Avalonia
/// 12.1.6 and 12.2.2: a body that throws passes, before its first <c>await</c> or after, and what follows the first
/// <c>await</c> may never run.
/// </para>
/// <para>
/// ⭐ <b>What is read is the overload the compiler took, and not the lambda</b>: <c>TResult</c> a <c>Task</c>, a
/// <c>ValueTask</c> or a <c>ValueTask&lt;T&gt;</c>. So a method group, a <c>Func&lt;Task&gt;</c> and a lambda that is not
/// <c>async</c> and returns a task are read alike, and a body that returns a value, which binds the overload for a
/// <c>Func&lt;Task&lt;TResult&gt;&gt;</c>, is silent.
/// </para>
/// <para>
/// ⚠ <b>Silent where the body is over when it returns</b>: a lambda that is not <c>async</c> and returns nothing but
/// <c>Task.CompletedTask</c>, a <c>FromResult</c> or a <c>default</c>. What it throws is thrown as the session runs it,
/// and the dispatch hears that. Of the 64 findings a draft without this made in the public projects read, 54 were such
/// a helper, <c>() =&gt; { body(); return Task.CompletedTask; }</c>, most of them in one project.
/// </para>
/// <para>
/// ⚠ <b>Silent where the inner task is taken</b>: <c>Unwrap()</c>, or an <c>await</c>, a <c>GetResult()</c> or a
/// <c>Result</c> whose value is used. Nothing is lost there. A body with an <c>await</c> of its own can still hang so,
/// since nothing pumps the dispatcher once the outer task is done, and a hang is not a test that passes.
/// </para>
/// <para>
/// ⛔ <b>Avalonia's own method only.</b> A project's wrapper of the same name often takes a <c>Func&lt;Task&gt;</c> and
/// awaits it. Inert where <c>Avalonia.Headless</c> is not referenced.
/// </para>
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
internal sealed class HeadlessDispatchTaskAnalyzer : ScopedAnalyzer<HeadlessDispatchTaskAnalyzer.Scope>
{
    /// <summary>The rule's ID. Public API: a consumer's suppressions name it.</summary>
    public const string Id = "BNCQ3011";

    private static readonly DiagnosticDescriptor Rule = new(
        Id,
        title: "A headless dispatch is given a body whose task nobody awaits",
        messageFormat: "This dispatch ends as its body reaches its first await, and nothing hears what the body throws, so a test passes whatever it asserts here: Dispatch has no overload for a function that returns a task without a value, and its result holds the body's task unawaited. Return a value from the body, as 'return true;' does.",
        Catalog.Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "Avalonia's HeadlessUnitTestSession.Dispatch takes an action, a function that returns a value, or a function that returns a Task<TResult>. An async lambda that returns nothing is none of these but the second, with Task as the value, so the call returns a Task<Task>. Awaiting it, or returning it from a test, waits for the outer task alone: an assertion that fails in the body is never heard, and the code after the body's first await may never run. Return a value from the lambda, so that the overload for a Func<Task<TResult>> is taken, which awaits the body.",
        helpLinkUri: Catalog.HelpLink(Id));

    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Rule);

    /// <inheritdoc />
    protected override Scope? EnterScope(Compilation compilation, AnalyzerOptions options, CancellationToken cancellationToken)
    {
        INamedTypeSymbol? session = compilation.GetTypeByMetadataName("Avalonia.Headless.HeadlessUnitTestSession");
        if (session is null)
        {
            return null;
        }

        var tasks = ImmutableArray.CreateBuilder<INamedTypeSymbol>();
        foreach (string name in new[] { "System.Threading.Tasks.Task", "System.Threading.Tasks.ValueTask", "System.Threading.Tasks.ValueTask`1" })
        {
            if (compilation.GetTypeByMetadataName(name) is { } task)
            {
                tasks.Add(task);
            }
        }

        return new Scope(session, tasks.ToImmutable());
    }

    /// <inheritdoc />
    protected override void Register(CompilationStartAnalysisContext context, Scope scope) =>
        context.RegisterOperationAction(operationContext =>
        {
            var call = (IInvocationOperation)operationContext.Operation;
            IMethodSymbol method = call.TargetMethod;
            if (method is { Name: "Dispatch", TypeArguments: { Length: 1 } results }
                && SymbolEqualityComparer.Default.Equals(method.ContainingType, scope.Session)
                && scope.Tasks.Contains(results[0].OriginalDefinition, SymbolEqualityComparer.Default)
                && !call.Arguments.Any(argument => Calls.Function(argument.Value) is { } body && IsOverAtReturn(body))
                && !IsInnerTaken(call))
            {
                operationContext.ReportDiagnostic(Diagnostic.Create(Rule, Calls.NameOf(call)));
            }
        }, OperationKind.Invocation);

    /// <summary>Whether a lambda does all its work before it returns: it is not <c>async</c>, and every task it returns is one that is over.</summary>
    private static bool IsOverAtReturn(IAnonymousFunctionOperation body) =>
        !body.Symbol.IsAsync
        && body.Body.Descendants().OfType<IReturnOperation>()
            .Where(returned => Bodies.Nearest(returned) == body)
            .All(returned => returned.ReturnedValue is { } value && IsOver(Bodies.Unwrap(value)));

    private static bool IsOver(IOperation task) => task switch
    {
        IPropertyReferenceOperation { Property: { Name: "CompletedTask", IsStatic: true } } => true,
        IInvocationOperation { TargetMethod: { Name: "FromResult", IsStatic: true } } => true,
        IDefaultValueOperation => true,
        _ => false,
    };

    /// <summary>
    /// Whether the body's task is taken out of the dispatch's: by <c>Unwrap</c>, or as the value of an <c>await</c>, a
    /// <c>GetResult</c> or a <c>Result</c>, which something then uses.
    /// </summary>
    private static bool IsInnerTaken(IOperation call)
    {
        IOperation current = call;
        while (current.Parent is { } parent)
        {
            switch (parent)
            {
                case IArgumentOperation { Parent: IInvocationOperation { TargetMethod.Name: "Unwrap" } }:
                    return true;
                case IInvocationOperation { TargetMethod.Name: "GetResult" } result:
                    return IsUsed(result);
                case IAwaitOperation awaited:
                    return IsUsed(awaited);
                case IPropertyReferenceOperation { Property.Name: "Result" }:
                    return true;
                case IInvocationOperation { TargetMethod.Name: "ConfigureAwait" or "GetAwaiter" }:
                case IParenthesizedOperation:
                    current = parent;
                    continue;
                default:
                    return false;
            }
        }

        return false;
    }

    /// <summary>Whether a value goes anywhere but into a statement of its own or a discard.</summary>
    private static bool IsUsed(IOperation value) =>
        value.Parent is not (null or IExpressionStatementOperation or ISimpleAssignmentOperation { Target: IDiscardOperation });

    /// <summary>The types the rule compares against, resolved once per compilation.</summary>
    internal sealed class Scope
    {
        public Scope(INamedTypeSymbol session, ImmutableArray<INamedTypeSymbol> tasks)
        {
            Session = session;
            Tasks = tasks;
        }

        /// <summary><c>Avalonia.Headless.HeadlessUnitTestSession</c>.</summary>
        public INamedTypeSymbol Session { get; }

        /// <summary>The types a body may return that hold work and no value to bind the overload that awaits it.</summary>
        public ImmutableArray<INamedTypeSymbol> Tasks { get; }
    }
}
