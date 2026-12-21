using System.Collections.Concurrent;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace Bennewitz.Ninja.CodeQuality.Rules;

/// <summary>
/// BNCQ3008: a test or a fixture ends on the headless session's thread, where the next <c>[AvaloniaFact]</c> waits for itself.
/// </summary>
/// <remarks>
/// <para>
/// ⭐ <b>What follows an awaited dispatch runs on the session's one thread, xUnit's start of the next test included</b>,
/// for the reason <see cref="HeadlessDispatchWaitAnalyzer"/> gives. An <c>[AvaloniaFact]</c> or <c>[AvaloniaTheory]</c>
/// blocks on a dispatch of its own as it starts, so started there it waits for the thread it is on, and the run never
/// ends. Measured on Avalonia 12.1.3, each form before an <c>[AvaloniaFact]</c>, twice: a dispatch awaited, returned,
/// held in a local, given to <c>Task.WhenAll</c> or <c>Task.Run</c>, awaited by a helper, and awaited under
/// <c>ConfigureAwait(false)</c> or <c>ForceYielding</c> hung, and so did one followed by a finished task or
/// <c>Task.Delay(0)</c>; one followed by <c>Task.Yield</c>, a delay or other work, in the test or in the helper, did not,
/// nor did one held in a local that had finished before the test came to it.
/// </para>
/// <para>
/// ⭐ <b>It starts from what xUnit calls and reports where the thread is taken.</b> A test, and the
/// <c>InitializeAsync</c> and <c>DisposeAsync</c> of an <c>IAsyncLifetime</c>, are followed through the helpers they end
/// in, and the finding is on the <c>Dispatch</c> call, once, since a yield after it there mends every test that calls it.
/// </para>
/// <para>
/// ⚠ <b>The last await in the source decides.</b> One of anything but a dispatch, a finished task or a helper that ends in
/// a dispatch is taken to leave the thread, whether or not it does, and one in another branch counts too. A helper in
/// another project, a virtual one and a local function are not followed.
/// </para>
/// <para>
/// ⛔ <b>Inert where <c>Avalonia.Headless.XUnit</c> is not referenced</b>, and silent where the compilation has no
/// <c>[AvaloniaFact]</c> or <c>[AvaloniaTheory]</c>: between tests that all await their dispatches, nothing blocks.
/// </para>
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
internal sealed class HeadlessThreadKeptAnalyzer : ScopedAnalyzer<HeadlessThreadKeptAnalyzer.Scope>
{
    /// <summary>The rule's ID. Public API: a consumer's suppressions name it.</summary>
    public const string Id = "BNCQ3008";

    private static readonly DiagnosticDescriptor Rule = new(
        Id,
        title: "A test or a fixture ends on the headless session's thread",
        messageFormat: "{0} ends on the headless session's thread after this dispatch, so an [AvaloniaFact] that xUnit starts next waits for the thread it is on, and the run never ends. Await the dispatch, then 'await Task.Yield();'.",
        Catalog.Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "Avalonia's HeadlessUnitTestSession completes the task Dispatch returns on its one thread, so the rest of a test or a fixture that awaited it, and xUnit's start of the next test, run there. An [AvaloniaFact] or [AvaloniaTheory] blocks on a dispatch of its own, so started on that thread it waits for itself, and the run never ends; whether one is started there depends on the order the tests run in. ConfigureAwait, with any option, does not leave the thread, and neither does returning the task. Await the dispatch and then await Task.Yield(), in the helper where there is one.",
        helpLinkUri: Catalog.HelpLink(Id),
        customTags: WellKnownDiagnosticTags.CompilationEnd);

    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Rule);

    /// <inheritdoc />
    protected override Scope? EnterScope(Compilation compilation, AnalyzerOptions options, CancellationToken cancellationToken)
    {
        INamedTypeSymbol? session = compilation.GetTypeByMetadataName("Avalonia.Headless.HeadlessUnitTestSession");
        INamedTypeSymbol? task = compilation.GetTypeByMetadataName("System.Threading.Tasks.Task");
        INamedTypeSymbol? fact = compilation.GetTypeByMetadataName("Xunit.v3.IFactAttribute");
        INamedTypeSymbol? lifetime = compilation.GetTypeByMetadataName("Xunit.IAsyncLifetime");
        return session is null || task is null || fact is null || lifetime is null
            || compilation.GetTypeByMetadataName("Avalonia.Headless.XUnit.AvaloniaFactAttribute") is null
            ? null
            : new Scope(session, task, fact, lifetime);
    }

    /// <inheritdoc />
    protected override void Register(CompilationStartAnalysisContext context, Scope scope)
    {
        var headless = new ConcurrentBag<IMethodSymbol>();
        var called = new ConcurrentBag<IMethodSymbol>();
        var endings = new ConcurrentDictionary<IMethodSymbol, ImmutableArray<Ending>>(SymbolEqualityComparer.Default);

        context.RegisterSymbolAction(symbolContext =>
        {
            var method = (IMethodSymbol)symbolContext.Symbol;
            if (method.GetAttributes().Any(attribute => HeadlessIsolationAnalyzer.IsHeadlessTest(attribute.AttributeClass)))
            {
                headless.Add(method);
            }
            else if (IsCalledByXunit(method, scope))
            {
                called.Add(method);
            }
        }, SymbolKind.Method);

        context.RegisterOperationBlockAction(block =>
        {
            if (block.OwningSymbol is IMethodSymbol owner)
            {
                ImmutableArray<Ending> found = EndingsOf(owner.IsAsync, block.OperationBlocks, scope);
                if (!found.IsEmpty)
                {
                    endings[owner.OriginalDefinition] = found;
                }
            }
        });

        context.RegisterCompilationEndAction(end =>
        {
            if (headless.IsEmpty)
            {
                return;
            }

            var reported = new HashSet<Location>();
            foreach (IMethodSymbol start in called.OrderBy(method => method.ToDisplayString(), StringComparer.Ordinal))
            {
                Follow(start, start, []);
            }

            void Follow(IMethodSymbol method, IMethodSymbol start, HashSet<IMethodSymbol> seen)
            {
                if (!seen.Add(method) || !endings.TryGetValue(method.OriginalDefinition, out ImmutableArray<Ending> found))
                {
                    return;
                }

                foreach (Ending ending in found)
                {
                    if (ending.Helper is { } helper)
                    {
                        Follow(helper, start, seen);
                    }
                    else if (ending.Dispatch is { } dispatch && reported.Add(dispatch))
                    {
                        end.ReportDiagnostic(Diagnostic.Create(Rule, dispatch, $"'{start.ContainingType.Name}.{start.Name}'"));
                    }
                }
            }
        });
    }

    /// <summary>Whether xUnit awaits the method itself: a test that is no headless one, or a step of an <c>IAsyncLifetime</c>.</summary>
    private static bool IsCalledByXunit(IMethodSymbol method, Scope scope)
    {
        if (method.GetAttributes().Any(attribute => Implements(attribute.AttributeClass, scope.Fact)))
        {
            return true;
        }

        return method.Name.EndsWith("Async", StringComparison.Ordinal)
            && Implements(method.ContainingType, scope.Lifetime)
            && scope.Lifetime.AllInterfaces.Add(scope.Lifetime)
                .SelectMany(contract => contract.GetMembers())
                .Any(step => SymbolEqualityComparer.Default.Equals(method.ContainingType.FindImplementationForInterfaceMember(step), method));
    }

    private static bool Implements(INamedTypeSymbol? type, INamedTypeSymbol contract) =>
        type is not null && type.AllInterfaces.Contains(contract, SymbolEqualityComparer.Default);

    /// <summary>
    /// What leaves the method on the session's thread: the last thing an async method awaits, finished tasks passed
    /// over, or what any other returns. Empty where that is nothing the rule knows to stay there.
    /// </summary>
    private static ImmutableArray<Ending> EndingsOf(bool isAsync, IEnumerable<IOperation> blocks, Scope scope)
    {
        List<IOperation> operations = [.. blocks.SelectMany(InThisFunction)];
        if (!isAsync)
        {
            return [.. operations.OfType<IReturnOperation>().SelectMany(returned => returned.ReturnedValue is { } value ? Of(value, scope) : [])];
        }

        // An 'await using' or an 'await foreach' awaits what the rule does not read, at a place it does not either.
        if (operations.Any(operation => operation is IUsingOperation { IsAsynchronous: true } or IUsingDeclarationOperation { IsAsynchronous: true } or IForEachLoopOperation { IsAsynchronous: true }))
        {
            return [];
        }

        List<IAwaitOperation> awaits = [.. operations.OfType<IAwaitOperation>()
            .Where(awaited => !IsFinished(awaited.Operation, scope))
            .OrderBy(awaited => awaited.Syntax.Span.End)];
        if (awaits.Count == 0)
        {
            return [];
        }

        // A dispatch held in a local may have finished while something else was awaited, and awaiting it then goes
        // straight on, off the session's thread.
        ImmutableArray<Ending> found = Of(awaits[awaits.Count - 1].Operation, scope);
        int started = found.Select(ending => ending.Start).DefaultIfEmpty(0).Min();
        return awaits.Take(awaits.Count - 1).Any(awaited => awaited.Syntax.Span.End > started && Of(awaited.Operation, scope).IsEmpty) ? [] : found;
    }

    /// <summary>The dispatches and the helpers a task finishes with, or none where one of them may finish elsewhere.</summary>
    private static ImmutableArray<Ending> Of(IOperation task, Scope scope)
    {
        switch (Unconverted(task))
        {
            case IInvocationOperation { TargetMethod.Name: "ConfigureAwait", Instance: { } configured }:
                return Of(configured, scope);
            case IInvocationOperation call when HeadlessIsolationAnalyzer.IsDispatch(call.TargetMethod, scope.Session):
                return [new Ending(call.Syntax.SpanStart, Calls.NameOf(call), null)];
            case IInvocationOperation { TargetMethod: { Name: "WhenAll", IsStatic: true } } all
                when SymbolEqualityComparer.Default.Equals(all.TargetMethod.ContainingType, scope.Task) && all.Arguments.Length == 1:
                List<ImmutableArray<Ending>> each = [.. Elements(all.Arguments[0].Value).Select(element => Of(element, scope))];
                return each.Any(ending => ending.IsEmpty) ? [] : [.. each.SelectMany(ending => ending)];
            case IInvocationOperation { TargetMethod: { Name: "Run", IsStatic: true } } run
                when SymbolEqualityComparer.Default.Equals(run.TargetMethod.ContainingType, scope.Task) && Calls.Function(run.Arguments[0].Value) is { } function:
                return [.. EndingsOf(function.Symbol.IsAsync, [function.Body], scope).Select(ending => new Ending(run.Syntax.SpanStart, ending.Dispatch, ending.Helper))];
            case IInvocationOperation call when HeadlessIsolationAnalyzer.Followable(call.TargetMethod):
                return [new Ending(call.Syntax.SpanStart, null, call.TargetMethod.OriginalDefinition)];
            case ILocalReferenceOperation held when Locals.OnlyValueOf(held) is { } value:
                return Of(value, scope);
            case IObjectCreationOperation { Type.Name: "ValueTask", Arguments.Length: 1 } wrapped:
                return Of(wrapped.Arguments[0].Value, scope);
            default:
                return [];
        }
    }

    /// <summary>
    /// Whether awaiting the value goes straight on, where it is: <c>Task.CompletedTask</c>, <c>Task.FromResult</c>,
    /// <c>Task.Delay(0)</c> or a default.
    /// </summary>
    private static bool IsFinished(IOperation task, Scope scope) => Unconverted(task) switch
    {
        IPropertyReferenceOperation { Property.Name: "CompletedTask" } => true,
        IInvocationOperation { TargetMethod.Name: "FromResult" } call => SymbolEqualityComparer.Default.Equals(call.TargetMethod.ContainingType, scope.Task),
        IInvocationOperation { TargetMethod.Name: "Delay" } call => SymbolEqualityComparer.Default.Equals(call.TargetMethod.ContainingType, scope.Task)
            && call.Arguments[0].Value.ConstantValue is { HasValue: true, Value: 0 },
        IDefaultValueOperation => true,
        _ => false,
    };

    private static IEnumerable<IOperation> Elements(IOperation value) => Unconverted(value) switch
    {
        IArrayCreationOperation { Initializer: { } initializer } => initializer.ElementValues,
        ICollectionExpressionOperation collection => collection.Elements,
        _ => [value],
    };

    /// <summary>The body's operations, but for those of a lambda or a local function in it.</summary>
    private static IEnumerable<IOperation> InThisFunction(IOperation body)
    {
        var waiting = new Stack<IOperation>();
        waiting.Push(body);
        while (waiting.Count > 0)
        {
            IOperation operation = waiting.Pop();
            yield return operation;
            foreach (IOperation child in operation.ChildOperations)
            {
                if (child is not (IAnonymousFunctionOperation or ILocalFunctionOperation))
                {
                    waiting.Push(child);
                }
            }
        }
    }

    private static IOperation Unconverted(IOperation value)
    {
        IOperation current = value;
        while (current is IConversionOperation conversion)
        {
            current = conversion.Operand;
        }

        return current;
    }

    /// <summary>One thing a method ends in: a <c>Dispatch</c> call, by its place, or a helper whose own endings say.</summary>
    private readonly struct Ending
    {
        public Ending(int start, Location? dispatch, IMethodSymbol? helper)
        {
            Start = start;
            Dispatch = dispatch;
            Helper = helper;
        }

        /// <summary>Where the call begins, in the function that awaits it.</summary>
        public int Start { get; }

        public Location? Dispatch { get; }

        public IMethodSymbol? Helper { get; }
    }

    /// <summary>The types the rule compares against, resolved once per compilation.</summary>
    internal sealed class Scope
    {
        public Scope(INamedTypeSymbol session, INamedTypeSymbol task, INamedTypeSymbol fact, INamedTypeSymbol lifetime)
        {
            Session = session;
            Task = task;
            Fact = fact;
            Lifetime = lifetime;
        }

        /// <summary><c>Avalonia.Headless.HeadlessUnitTestSession</c>.</summary>
        public INamedTypeSymbol Session { get; }

        /// <summary><c>System.Threading.Tasks.Task</c>.</summary>
        public INamedTypeSymbol Task { get; }

        /// <summary><c>Xunit.v3.IFactAttribute</c>, which every attribute that makes a test implements.</summary>
        public INamedTypeSymbol Fact { get; }

        /// <summary><c>Xunit.IAsyncLifetime</c>.</summary>
        public INamedTypeSymbol Lifetime { get; }
    }
}
