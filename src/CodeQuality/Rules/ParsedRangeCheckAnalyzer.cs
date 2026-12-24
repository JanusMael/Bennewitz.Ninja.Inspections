using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace Bennewitz.Ninja.CodeQuality.Rules;

/// <summary>
/// BNCQ1016: a number parsed from text goes through <c>Clamp</c>, <c>Min</c> or <c>Max</c> with nothing
/// refusing <c>NaN</c>.
/// </summary>
/// <remarks>
/// <para>
/// ⭐ <b>"NaN" is a number to the parser and to no range.</b> Measured on .NET 10:
/// <c>double.TryParse("NaN")</c> succeeds under every <c>NumberStyles</c>, <c>None</c> included, and
/// <c>Clamp</c>, <c>Min</c> and <c>Max</c> of <c>Math</c>, <c>MathF</c>, <c>double</c> and
/// <c>float</c> give NaN back, whichever argument holds it. The value that looks checked throws, or
/// becomes 0 as an integer, somewhere else. The fix is visible in the body: <c>IsFinite</c> first.
/// </para>
/// <para>
/// ⚠ <b>One body, and only what is written in it.</b> The value is <c>Parse</c>'s result or a local
/// that <c>TryParse</c> or <c>Parse</c> fills, seen through a conversion and either branch of a
/// <c>?:</c>. One that crosses a method, a field or arithmetic on the way is not followed.
/// </para>
/// <para>
/// ⚠ <b>Any test that may refuse NaN silences it:</b> <c>IsFinite</c>, <c>IsNaN</c>, <c>IsNormal</c>
/// or <c>IsRealNumber</c> on the value or on the result, a pattern, or an ordering comparison, since
/// <c>v &gt; 0</c> is false of NaN. <c>if (v &lt;= 0) return;</c> lets NaN by and is silent too: which
/// branch the check runs in is not read. So is a value handed to a method that gives it back.
/// </para>
/// <para>
/// ⚠ <b>A running minimum or maximum is no range check</b>: <c>max = Math.Max(max, v)</c>, and one
/// parsed value against another, are not reported.
/// </para>
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
internal sealed class ParsedRangeCheckAnalyzer : ScopedAnalyzer<ParsedRangeCheckAnalyzer.Scope>
{
    /// <summary>The rule's ID. Public API: a consumer's suppressions name it.</summary>
    public const string Id = "BNCQ1016";

    /// <summary>How many locals and branches a value is followed through before the rule stops.</summary>
    private const int MaxHops = 8;

    private static readonly DiagnosticDescriptor Rule = new(
        Id,
        title: "A number parsed from text is range-checked with nothing refusing NaN",
        messageFormat: "This value is parsed from text, which may say \"NaN\", and '{0}' gives NaN back for it, so it passes the check and fails wherever it is used next. Test {1}.IsFinite before the check, and treat a value that fails it as one that did not parse.",
        Catalog.Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "double.TryParse and Parse take \"NaN\", and Clamp, Min and Max give NaN back whichever argument holds it. A setting edited to NaN gets through its range check, and then something far from it throws, or an integer made from it is 0.",
        helpLinkUri: Catalog.HelpLink(Id));

    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Rule);

    /// <inheritdoc />
    protected override Scope? EnterScope(Compilation compilation, AnalyzerOptions options, CancellationToken cancellationToken) =>
        compilation.GetTypeByMetadataName("System.Math") is { } math
            ? new Scope(math, compilation.GetTypeByMetadataName("System.MathF"))
            : null;

    /// <inheritdoc />
    protected override void Register(CompilationStartAnalysisContext context, Scope scope) =>
        context.RegisterOperationAction(operationContext => Check(operationContext, scope), OperationKind.Invocation);

    private static void Check(OperationAnalysisContext context, Scope scope)
    {
        var check = (IInvocationOperation)context.Operation;
        if (!scope.IsRangeCheck(check.TargetMethod))
        {
            return;
        }

        IOperation body = Bodies.Outermost(check);
        List<ISymbol> followed = [];
        if (check.TargetMethod.Name == "Clamp")
        {
            if (!IsParsed(Argument(check, 0), body, scope, followed, 0))
            {
                return;
            }
        }
        else
        {
            bool first = IsParsed(Argument(check, 0), body, scope, followed, 0);
            bool second = IsParsed(Argument(check, 1), body, scope, followed, 0);

            // Both parsed, the larger of two readings; or neither.
            if (first == second)
            {
                return;
            }

            if (KeptIn(check) is { } kept && SymbolEqualityComparer.Default.Equals(kept, Bodies.Source(Argument(check, first ? 1 : 0))))
            {
                return;
            }
        }

        if (KeptIn(check) is { } result)
        {
            followed.Add(result);
        }

        if (!MayRefuseNaN(check, body, scope, followed))
        {
            context.ReportDiagnostic(Diagnostic.Create(
                Rule,
                Calls.NameOf(check),
                check.TargetMethod.Name,
                check.TargetMethod.ReturnType.SpecialType == SpecialType.System_Single ? "float" : "double"));
        }
    }

    private static IOperation? Argument(IInvocationOperation call, int ordinal)
    {
        foreach (IArgumentOperation argument in call.Arguments)
        {
            if (argument.Parameter?.Ordinal == ordinal)
            {
                return argument.Value;
            }
        }

        return null;
    }

    /// <summary>
    /// Whether a value may be one <c>Parse</c> or <c>TryParse</c> made, adding each local it is
    /// followed through to <paramref name="followed"/>.
    /// </summary>
    private static bool IsParsed(IOperation? value, IOperation body, Scope scope, List<ISymbol> followed, int hops)
    {
        if (value is null || hops > MaxHops)
        {
            return false;
        }

        switch (Bodies.Unwrap(value))
        {
            case IInvocationOperation call:
                return call.TargetMethod.Name == "Parse" && Scope.IsNumber(call.TargetMethod.ContainingType);
            case IConditionalOperation either:
                // Both, so that a local on each side is followed.
                return IsParsed(either.WhenTrue, body, scope, followed, hops + 1)
                    | IsParsed(either.WhenFalse, body, scope, followed, hops + 1);
            case ILocalReferenceOperation { Local: var local }:
                bool parsed = false;
                foreach (IOperation operation in body.Descendants())
                {
                    switch (operation)
                    {
                        case IVariableDeclaratorOperation declarator when Is(declarator.Symbol, local):
                            parsed |= IsParsed(declarator.GetVariableInitializer()?.Value, body, scope, followed, hops + 1);
                            break;
                        case ISimpleAssignmentOperation assignment when Is(Bodies.Source(assignment.Target), local):
                            if (GivenBackByAMethod(assignment.Value, local, scope))
                            {
                                return false;
                            }

                            parsed |= IsParsed(assignment.Value, body, scope, followed, hops + 1);
                            break;
                        case IArgumentOperation { Parameter.RefKind: RefKind.Out, Parent: IInvocationOperation call } argument
                            when Is(Bodies.Source(argument.Value), local):
                            parsed |= call.TargetMethod.Name == "TryParse" && Scope.IsNumber(call.TargetMethod.ContainingType);
                            break;
                    }
                }

                if (parsed)
                {
                    followed.Add(local);
                }

                return parsed;
            default:
                return false;
        }
    }

    /// <summary>Whether a local is assigned what a method that is no arithmetic of the framework's made of it.</summary>
    private static bool GivenBackByAMethod(IOperation value, ISymbol local, Scope scope)
    {
        if (Bodies.Unwrap(value) is not IInvocationOperation call || scope.IsArithmetic(call.TargetMethod.ContainingType))
        {
            return false;
        }

        foreach (IArgumentOperation argument in call.Arguments)
        {
            if (Is(Bodies.Source(argument.Value), local))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The variable, field or property the check's result is stored in, seen through the calls around it.</summary>
    private static ISymbol? KeptIn(IInvocationOperation check)
    {
        IOperation current = check;
        while (current.Parent is { } parent)
        {
            switch (parent)
            {
                case IConversionOperation or IParenthesizedOperation or IArgumentOperation or IInvocationOperation or IVariableInitializerOperation:
                    current = parent;
                    continue;
                case IVariableDeclaratorOperation declarator:
                    return declarator.Symbol;
                case ISimpleAssignmentOperation assignment when assignment.Value == current:
                    return Bodies.Source(assignment.Target);
                default:
                    return null;
            }
        }

        return null;
    }

    private static bool MayRefuseNaN(IInvocationOperation check, IOperation body, Scope scope, List<ISymbol> followed)
    {
        foreach (IOperation operation in body.Descendants())
        {
            switch (operation)
            {
                case IInvocationOperation { Arguments.Length: 1 } test
                    when test.TargetMethod.Name is "IsFinite" or "IsNaN" or "IsNormal" or "IsRealNumber"
                    && Scope.IsNumber(test.TargetMethod.ContainingType)
                    && (IsFollowed(test.Arguments[0].Value) || Holds(test.Arguments[0].Value, check)):
                case IIsPatternOperation pattern when IsFollowed(pattern.Value):
                case IBinaryOperation order
                    when order.OperatorKind is BinaryOperatorKind.LessThan or BinaryOperatorKind.LessThanOrEqual
                        or BinaryOperatorKind.GreaterThan or BinaryOperatorKind.GreaterThanOrEqual
                    && (IsFollowed(order.LeftOperand) || IsFollowed(order.RightOperand)):
                case IBinaryOperation { OperatorKind: BinaryOperatorKind.Equals or BinaryOperatorKind.NotEquals } self
                    when IsFollowed(self.LeftOperand) && Is(Bodies.Source(self.LeftOperand), Bodies.Source(self.RightOperand)):
                    return true;
            }
        }

        return false;

        bool IsFollowed(IOperation value)
        {
            ISymbol? read = Bodies.Source(value);
            return read is not null && followed.Exists(symbol => Is(symbol, read));
        }
    }

    private static bool Holds(IOperation value, IOperation held)
    {
        for (IOperation? current = held; current is not null; current = current.Parent)
        {
            if (current == value)
            {
                return true;
            }
        }

        return false;
    }

    private static bool Is(ISymbol? symbol, ISymbol? expected) =>
        symbol is not null && SymbolEqualityComparer.Default.Equals(symbol, expected);

    /// <summary>The framework's arithmetic, as this compilation sees it.</summary>
    internal sealed class Scope
    {
        private readonly INamedTypeSymbol _math;
        private readonly INamedTypeSymbol? _mathF;

        public Scope(INamedTypeSymbol math, INamedTypeSymbol? mathF)
        {
            _math = math;
            _mathF = mathF;
        }

        public static bool IsNumber(ITypeSymbol? type) =>
            type?.SpecialType is SpecialType.System_Double or SpecialType.System_Single;

        public bool IsArithmetic(ITypeSymbol? type) => IsNumber(type) || Is(type, _math) || Is(type, _mathF);

        public bool IsRangeCheck(IMethodSymbol method) =>
            method.Name is "Clamp" or "Min" or "Max" && IsNumber(method.ReturnType) && IsArithmetic(method.ContainingType);
    }
}
