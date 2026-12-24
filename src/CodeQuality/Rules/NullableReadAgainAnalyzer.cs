using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace Bennewitz.Ninja.CodeQuality.Rules;

/// <summary>
/// BNCQ1018: a <c>Nullable&lt;T&gt;</c> field that <c>??=</c> has just filled is read again through
/// <c>.Value</c>, with no lock around both.
/// </summary>
/// <remarks>
/// <para>
/// ⭐ <b>Two reads, and another thread between them.</b> Measured on .NET 10, with one thread calling
/// <c>_field ??= x; return _field.Value;</c> and another setting the field to null: "Nullable object
/// must have a value" about 600,000 times in 3 s. The field is two pieces as well, a flag and a value,
/// so any read of it may give a value nobody stored. The fix is a lock around every use, or one
/// reference to an immutable value; a local copy still tears.
/// </para>
/// <para>
/// ⛔ <b>Off by default, because the form is correct on one thread and the source seldom says which
/// it is.</b> The defect behind the rule was in a class with no lock, no <c>Interlocked</c> call, no
/// timer and no task: the threads were in its owner. So a rule that waited for a sign of threads
/// would have missed it, and one that does not reports correct code: of the three classes found with
/// this form, one was the defect, one is read by one thread, and one never sets its field back to
/// null. Turn it on for code that several threads share.
/// </para>
/// <para>
/// ⚠ <b>Only <c>lock</c> is read as a guard</b>, and only in the same body. A <c>[ThreadStatic]</c>
/// field is left alone.
/// </para>
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
internal sealed class NullableReadAgainAnalyzer : ScopedAnalyzer<NullableReadAgainAnalyzer.Scope>
{
    /// <summary>The rule's ID. Public API: a consumer's suppressions name it.</summary>
    public const string Id = "BNCQ1018";

    private static readonly DiagnosticDescriptor Rule = new(
        Id,
        title: "A nullable field filled by ??= is read again with no lock",
        messageFormat: "'{0}' is read again after ??= filled it. Where another thread can set it to null, this throws, and any read of it may give a value nobody stored. Take one lock around every use of the field, or keep one reference to an immutable value in it.",
        Catalog.Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: false,
        description: "A Nullable<T> field filled by ??= and then read through .Value is read twice, and another thread can set it to null in between. It is also two pieces, a flag and a value, so one read can take the flag from before a write and the value from after. On one thread the form is correct, so the rule is off until it is asked for.",
        helpLinkUri: Catalog.HelpLink(Id));

    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Rule);

    /// <inheritdoc />
    protected override Scope? EnterScope(Compilation compilation, AnalyzerOptions options, CancellationToken cancellationToken) =>
        compilation.GetSpecialType(SpecialType.System_Nullable_T) is { TypeKind: not TypeKind.Error }
            ? new Scope(compilation.GetTypeByMetadataName("System.ThreadStaticAttribute"))
            : null;

    /// <inheritdoc />
    protected override void Register(CompilationStartAnalysisContext context, Scope scope) =>
        context.RegisterOperationAction(operationContext => Check(operationContext, scope), OperationKind.CoalesceAssignment);

    private static void Check(OperationAnalysisContext context, Scope scope)
    {
        var filled = (ICoalesceAssignmentOperation)context.Operation;
        if (filled.Target is not IFieldReferenceOperation { Field: var field, Instance: null or IInstanceReferenceOperation }
            || field.Type.OriginalDefinition.SpecialType != SpecialType.System_Nullable_T
            || scope.IsThreadStatic(field))
        {
            return;
        }

        IOperation body = Bodies.Nearest(filled);
        IOperation? around = LockAround(filled);
        IPropertyReferenceOperation? again = null;
        foreach (IOperation operation in body.Descendants())
        {
            if (operation is IPropertyReferenceOperation { Property.Name: "Value", Instance: IFieldReferenceOperation { Instance: null or IInstanceReferenceOperation } read } value
                && SymbolEqualityComparer.Default.Equals(read.Field, field)
                && value.Syntax.SpanStart > filled.Syntax.Span.End
                && Bodies.Nearest(value) == body
                && (around is null || LockAround(value) != around)
                && (again is null || value.Syntax.SpanStart < again.Syntax.SpanStart))
            {
                again = value;
            }
        }

        if (again is not null)
        {
            Location location = again.Syntax is MemberAccessExpressionSyntax member ? member.Name.GetLocation() : again.Syntax.GetLocation();
            context.ReportDiagnostic(Diagnostic.Create(Rule, location, field.Name));
        }
    }

    /// <summary>The outermost <c>lock</c> statement of its body an operation is in; null for none.</summary>
    private static IOperation? LockAround(IOperation operation)
    {
        IOperation? around = null;
        for (IOperation? current = operation.Parent; current is not null and not (IAnonymousFunctionOperation or ILocalFunctionOperation); current = current.Parent)
        {
            if (current is ILockOperation)
            {
                around = current;
            }
        }

        return around;
    }

    /// <summary>What the rule compares against, as this compilation sees it.</summary>
    internal sealed class Scope
    {
        private readonly INamedTypeSymbol? _threadStatic;

        public Scope(INamedTypeSymbol? threadStatic) => _threadStatic = threadStatic;

        public bool IsThreadStatic(IFieldSymbol field)
        {
            foreach (AttributeData attribute in field.GetAttributes())
            {
                if (_threadStatic is not null && SymbolEqualityComparer.Default.Equals(attribute.AttributeClass, _threadStatic))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
