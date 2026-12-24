using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace Bennewitz.Ninja.CodeQuality.Rules;

/// <summary>
/// BNCQ1017: a stream is moved to its end after the <c>StreamWriter</c> over it is made.
/// </summary>
/// <remarks>
/// <para>
/// ⭐ <b>A writer decides on its byte order mark as it is constructed.</b> It leaves the mark out only
/// when the stream is already past its start. Measured on .NET 10: made first and then moved to the
/// end, by <c>Seek</c> or by <c>Position</c>, on the writer's <c>BaseStream</c> or on the stream, it
/// wrote the mark inside the text, once for each append; with <c>AutoFlush</c> set before the move it
/// wrote the mark over the start of the file. The fix is visible in the body: move the stream first.
/// </para>
/// <para>
/// ⚠ <b>An encoding is silent only where it is known to have no mark:</b> none given, or null;
/// <c>Encoding.ASCII</c>, <c>Latin1</c>, <c>Default</c> and <c>UTF7</c>; and a constructor called with
/// its mark off. A parameter, a field that detection fills, or one side of a <c>??</c> may have one,
/// and the fix costs nothing where it does not.
/// </para>
/// <para>
/// ⚠ <b>Silent where the stream is past its start already, or empty:</b> anything read from it or
/// done to it before the writer is made, a <c>FileMode</c> of <c>Append</c>, <c>Create</c>,
/// <c>CreateNew</c> or <c>Truncate</c>, <c>File.Create</c>, or a new <c>MemoryStream</c>. And the move
/// has to be the first thing done after the writer is made: one that follows a write is not read.
/// </para>
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
internal sealed class WriterBeforeSeekAnalyzer : ScopedAnalyzer<WriterBeforeSeekAnalyzer.Scope>
{
    /// <summary>The rule's ID. Public API: a consumer's suppressions name it.</summary>
    public const string Id = "BNCQ1017";

    private const int MaxHops = 8;

    private static readonly DiagnosticDescriptor Rule = new(
        Id,
        title: "A stream is moved to its end after the StreamWriter over it is made",
        messageFormat: "The writer over this stream is already made, and it chose then, at the stream's start, to write its encoding's byte order mark, which now lands inside the text. Move the stream to its end before making the writer, or open the file with FileMode.Append.",
        Catalog.Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "A StreamWriter leaves its encoding's byte order mark out only when the stream is past its start as the writer is constructed. Made first and moved to the end afterwards, it writes a mark inside the file at every append, which an editor does not show and a parser or a comparison trips over.",
        helpLinkUri: Catalog.HelpLink(Id));

    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Rule);

    /// <inheritdoc />
    protected override Scope? EnterScope(Compilation compilation, AnalyzerOptions options, CancellationToken cancellationToken) =>
        compilation.GetTypeByMetadataName("System.IO.StreamWriter") is { } writer
            && compilation.GetTypeByMetadataName("System.IO.Stream") is { } stream
            && compilation.GetTypeByMetadataName("System.Text.Encoding") is { } encoding
            ? new Scope(writer, stream, encoding)
            : null;

    /// <inheritdoc />
    protected override void Register(CompilationStartAnalysisContext context, Scope scope) =>
        context.RegisterOperationAction(operationContext => Check(operationContext, scope), OperationKind.ObjectCreation);

    private static void Check(OperationAnalysisContext context, Scope scope)
    {
        var creation = (IObjectCreationOperation)context.Operation;
        if (!Is(creation.Type, scope.Writer)
            || Given(creation, scope.Stream) is not { } given
            || Given(creation, scope.Encoding) is not { } encoding
            || !MayHaveMark(encoding, scope, 0)
            || StartsEmptyOrAtTheEnd(given))
        {
            return;
        }

        ISymbol? writer = KeptIn(creation);
        ISymbol? stream = Bodies.Source(given);
        IOperation body = Bodies.Nearest(creation);
        int made = creation.Syntax.Span.End;

        List<IOperation> uses = [];
        foreach (IOperation operation in body.Descendants())
        {
            if (operation is ILocalReferenceOperation or IParameterReferenceOperation or IFieldReferenceOperation or IPropertyReferenceOperation
                && Bodies.Source(operation) is { } symbol
                && (Is(symbol, writer) || Is(symbol, stream)))
            {
                uses.Add(operation);
            }
        }

        uses.Sort((left, right) => left.Syntax.SpanStart.CompareTo(right.Syntax.SpanStart));

        foreach (IOperation use in uses)
        {
            bool ofStream = Is(Bodies.Source(use), stream);
            if (use.Syntax.SpanStart < creation.Syntax.SpanStart)
            {
                // The stream moved, or was read, before the writer looked at where it stood.
                if (ofStream && !IsStored(use) && use.Parent is not (IUsingOperation or IPropertyReferenceOperation { Property.Name: not "Position" }))
                {
                    return;
                }

                continue;
            }

            if (use.Syntax.SpanStart < made)
            {
                continue;
            }

            IOperation moved = use;
            if (!ofStream)
            {
                if (use.Parent is not IPropertyReferenceOperation property)
                {
                    if (IsStored(use))
                    {
                        continue;
                    }

                    return;
                }

                if (property.Property.Name != "BaseStream")
                {
                    continue;
                }

                moved = property;
            }

            switch (MoveOf(moved, out Location? location))
            {
                case Move.ToTheEnd:
                    context.ReportDiagnostic(Diagnostic.Create(Rule, location));
                    return;
                case Move.None:
                    continue;
                default:
                    return;
            }
        }
    }

    /// <summary>What is done to a stream where it is read: moved to its end, looked at, or anything else.</summary>
    private static Move MoveOf(IOperation stream, out Location? location)
    {
        location = null;
        switch (stream.Parent)
        {
            case IInvocationOperation { TargetMethod.Name: "Seek" } seek:
                location = Calls.NameOf(seek);
                foreach (IArgumentOperation argument in seek.Arguments)
                {
                    if (argument.Value is IFieldReferenceOperation { Field: { Name: "End", ContainingType.Name: "SeekOrigin" } })
                    {
                        return Move.ToTheEnd;
                    }
                }

                return Move.Other;
            case IPropertyReferenceOperation { Property.Name: "Position", Parent: ISimpleAssignmentOperation assignment } position
                when assignment.Target == position:
                location = position.Syntax is MemberAccessExpressionSyntax member ? member.Name.GetLocation() : position.Syntax.GetLocation();
                foreach (IOperation operation in assignment.Value.DescendantsAndSelf())
                {
                    if (operation is IPropertyReferenceOperation { Property.Name: "Length" })
                    {
                        return Move.ToTheEnd;
                    }
                }

                return Move.Other;
            case IPropertyReferenceOperation:
                return Move.None;
            default:
                return Move.Other;
        }
    }

    private static bool IsStored(IOperation target) =>
        target.Parent is ISimpleAssignmentOperation assignment && assignment.Target == target;

    /// <summary>The argument given for the constructor's parameter of <paramref name="type"/>; null where none is written.</summary>
    private static IOperation? Given(IObjectCreationOperation creation, INamedTypeSymbol type)
    {
        foreach (IArgumentOperation argument in creation.Arguments)
        {
            if (argument.ArgumentKind != ArgumentKind.DefaultValue && Is(argument.Parameter?.Type, type))
            {
                return argument.Value;
            }
        }

        return null;
    }

    /// <summary>The variable or member the new writer is kept in; null where nothing names it.</summary>
    private static ISymbol? KeptIn(IObjectCreationOperation creation)
    {
        IOperation current = creation;
        while (current.Parent is IConversionOperation or IParenthesizedOperation or IVariableInitializerOperation)
        {
            current = current.Parent;
        }

        return current.Parent switch
        {
            IVariableDeclaratorOperation declarator => declarator.Symbol,
            ISimpleAssignmentOperation assignment when assignment.Value == current => Bodies.Source(assignment.Target),
            _ => null,
        };
    }

    /// <summary>Whether what opens the stream leaves it empty, or at its end, where the source shows it.</summary>
    private static bool StartsEmptyOrAtTheEnd(IOperation stream)
    {
        IOperation opened = Bodies.Unwrap(stream);
        if (opened is ILocalReferenceOperation local && Locals.OnlyValueOf(local) is { } initial)
        {
            opened = Bodies.Unwrap(initial);
        }

        if (opened is IObjectCreationOperation { Type.Name: "MemoryStream", Arguments.Length: 0 })
        {
            return true;
        }

        foreach (IOperation operation in opened.DescendantsAndSelf())
        {
            switch (operation)
            {
                case IFieldReferenceOperation { Field: { ContainingType.Name: "FileMode", Name: "Append" or "Create" or "CreateNew" or "Truncate" } }:
                case IInvocationOperation { TargetMethod: { Name: "Create", ContainingType.Name: "File" or "FileInfo" } }:
                    return true;
            }
        }

        return false;
    }

    /// <summary>Whether an encoding may have a byte order mark: false only where the source shows that it has none.</summary>
    private static bool MayHaveMark(IOperation encoding, Scope scope, int hops)
    {
        IOperation value = Bodies.Unwrap(encoding);
        if (value.ConstantValue is { HasValue: true, Value: null })
        {
            return false;
        }

        if (hops > MaxHops)
        {
            return true;
        }

        switch (value)
        {
            case IPropertyReferenceOperation { Property: { IsStatic: true } property } when Is(property.ContainingType, scope.Encoding):
                return property.Name is not ("ASCII" or "Latin1" or "Default" or "UTF7");
            case IObjectCreationOperation creation:
                return creation.Type?.Name switch
                {
                    // Off unless asked for.
                    "UTF8Encoding" => creation.Arguments.Length > 0 && !IsFalse(creation, 0),

                    // The byte order first, then the mark, on unless refused.
                    "UnicodeEncoding" or "UTF32Encoding" => !IsFalse(creation, 1),
                    "ASCIIEncoding" or "UTF7Encoding" => false,
                    _ => true,
                };
            case ICoalesceOperation coalesce:
                return MayHaveMark(coalesce.Value, scope, hops + 1) || MayHaveMark(coalesce.WhenNull, scope, hops + 1);
            case IConditionalOperation { WhenFalse: { } whenFalse } either:
                return MayHaveMark(either.WhenTrue, scope, hops + 1) || MayHaveMark(whenFalse, scope, hops + 1);
            case ILocalReferenceOperation local:
                return Locals.OnlyValueOf(local) is not { } initial || MayHaveMark(initial, scope, hops + 1);
            case IFieldReferenceOperation { Field: { IsReadOnly: true } field }:
                return OfReadOnly(field, value.SemanticModel, scope, hops);
            default:
                return true;
        }
    }

    /// <summary>
    /// The same for a <c>readonly</c> field: what its initializer gives it. One declared in another file
    /// or another assembly is not read, and is taken to have no mark.
    /// </summary>
    private static bool OfReadOnly(IFieldSymbol field, SemanticModel? model, Scope scope, int hops)
    {
        if (field.DeclaringSyntaxReferences.Length != 1
            || field.DeclaringSyntaxReferences[0].GetSyntax() is not VariableDeclaratorSyntax declarator
            || model is null
            || declarator.SyntaxTree != model.SyntaxTree)
        {
            return false;
        }

        return declarator.Initializer is not { } initializer
            || model.GetOperation(initializer.Value) is not { } initial
            || MayHaveMark(initial, scope, hops + 1);
    }

    private static bool IsFalse(IObjectCreationOperation creation, int ordinal)
    {
        foreach (IArgumentOperation argument in creation.Arguments)
        {
            if (argument.Parameter?.Ordinal == ordinal)
            {
                return argument.Value.ConstantValue is { HasValue: true, Value: false };
            }
        }

        return false;
    }

    private static bool Is(ISymbol? symbol, ISymbol? expected) =>
        symbol is not null && SymbolEqualityComparer.Default.Equals(symbol, expected);

    private enum Move
    {
        None,
        ToTheEnd,
        Other,
    }

    /// <summary>The writer, the stream and the encoding, as this compilation sees them.</summary>
    internal sealed class Scope
    {
        public Scope(INamedTypeSymbol writer, INamedTypeSymbol stream, INamedTypeSymbol encoding)
        {
            Writer = writer;
            Stream = stream;
            Encoding = encoding;
        }

        public INamedTypeSymbol Writer { get; }

        public INamedTypeSymbol Stream { get; }

        public INamedTypeSymbol Encoding { get; }
    }
}
