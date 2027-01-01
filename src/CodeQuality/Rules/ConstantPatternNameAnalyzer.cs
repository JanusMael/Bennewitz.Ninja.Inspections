using System.Collections.Immutable;
using System.Globalization;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Bennewitz.Ninja.CodeQuality.Rules;

/// <summary>
/// BNCQ1021: a pattern's bare name that is a constant, where a type of the same name could be tested for.
/// </summary>
/// <remarks>
/// <para>
/// ⭐ <b>Where a constant may stand, a bare name is a constant before it is a type.</b> In a class with
/// <c>const string Marker</c>, <c>o is not Marker</c> compares with the string, so it is true of every <c>Marker</c>,
/// and the switch arm <c>Marker =&gt;</c> is never taken for one. It compiles, and no compiler or .NET analyzer says so.
/// <c>o is Marker</c> tests for the type, which is why the two disagree.
/// </para>
/// <para>
/// ⭐ <b>Silent where the type could not have been meant</b>: the value tested can never be one, as a string cannot, or
/// always is one, or the type is static. So a <c>switch</c> over a string with constants for its arms is clean, whatever
/// types share their names.
/// </para>
/// <para>
/// ⚠ <b>Only a bare name is read.</b> <c>Names.Marker</c> says which it is, and is how to say that the constant is
/// meant. A property of a type's name is not reported: the compiler refuses it, with CS0150.
/// </para>
/// <para>
/// ⛔ <b>Inert below C# 9</b>, where a bare type is no pattern, so the name can only have been meant as the constant.
/// </para>
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
internal sealed class ConstantPatternNameAnalyzer : ScopedAnalyzer<CSharpCompilation>
{
    /// <summary>The rule's ID. Public API: a consumer's suppressions name it.</summary>
    public const string Id = "BNCQ1021";

    private static readonly DiagnosticDescriptor Rule = new(
        Id,
        title: "A pattern names a constant where a type has the same name",
        messageFormat: "'{0}' is the constant {1} here and not the type {2}, so this compares with the constant's value. Write the type's qualified name, or '{0} {{ }}', to test for the type, or qualify the constant to compare with it.",
        Catalog.Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "In a pattern where a constant may stand, a bare name is looked up as a constant before it is taken as a type. Where a class has a constant with a type's name, 'o is not Marker', 'o is Marker or Other', the switch arm 'Marker =>' and 'case Marker:' compare with the constant's value, while 'o is Marker' tests for the type.",
        helpLinkUri: Catalog.HelpLink(Id));

    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Rule);

    /// <inheritdoc />
    protected override CSharpCompilation? EnterScope(Compilation compilation, AnalyzerOptions options, CancellationToken cancellationToken) =>
        compilation is CSharpCompilation { LanguageVersion: >= LanguageVersion.CSharp9 } csharp ? csharp : null;

    /// <inheritdoc />
    protected override void Register(CompilationStartAnalysisContext context, CSharpCompilation scope) =>
        context.RegisterSyntaxNodeAction(node => Check(node, scope), SyntaxKind.ConstantPattern, SyntaxKind.CaseSwitchLabel);

    private static void Check(SyntaxNodeAnalysisContext context, CSharpCompilation compilation)
    {
        ExpressionSyntax written = context.Node is ConstantPatternSyntax pattern ? pattern.Expression : ((CaseSwitchLabelSyntax)context.Node).Value;
        while (written is ParenthesizedExpressionSyntax inside)
        {
            written = inside.Expression;
        }

        if (written is not IdentifierNameSyntax name)
        {
            return;
        }

        SemanticModel model = context.SemanticModel;
        ISymbol? constant = model.GetSymbolInfo(name, context.CancellationToken).Symbol;
        if (constant is not (IFieldSymbol { HasConstantValue: true } or ILocalSymbol { HasConstantValue: true }) || Tested(context) is not { } tested)
        {
            return;
        }

        foreach (ISymbol candidate in model.LookupNamespacesAndTypes(name.SpanStart, name: name.Identifier.ValueText))
        {
            if (candidate is INamedTypeSymbol { Arity: 0, IsStatic: false } type && MayBe(compilation, tested, type))
            {
                context.ReportDiagnostic(Diagnostic.Create(Rule, name.GetLocation(), name.Identifier.ValueText, Value(model, name), type.ToDisplayString()));
                return;
            }
        }
    }

    /// <summary>The type of the value a pattern or a case label tests.</summary>
    private static ITypeSymbol? Tested(SyntaxNodeAnalysisContext context) =>
        context.Node is PatternSyntax pattern
            ? (context.SemanticModel.GetOperation(pattern, context.CancellationToken) as Microsoft.CodeAnalysis.Operations.IPatternOperation)?.InputType
            : context.Node.FirstAncestorOrSelf<SwitchStatementSyntax>() is { } over
                ? context.SemanticModel.GetTypeInfo(over.Expression, context.CancellationToken).Type
                : null;

    /// <summary>
    /// Whether a value of one type may or may not be of another, so that testing for it says something. A type parameter
    /// has no conversion of its own to most types, though a pattern tests it for any, so its constraints are asked.
    /// </summary>
    private static bool MayBe(CSharpCompilation compilation, ITypeSymbol tested, ITypeSymbol type)
    {
        if (tested is ITypeParameterSymbol open)
        {
            return open.ConstraintTypes.All(constraint => MayBe(compilation, constraint, type));
        }

        // Every conversion of a dynamic is made at run time, where it is an object.
        Conversion conversion = compilation.ClassifyConversion(tested.TypeKind == TypeKind.Dynamic ? compilation.ObjectType : tested, type);
        return conversion.IsExplicit && (conversion.IsReference || conversion.IsUnboxing);
    }

    /// <summary>A constant's value as code would write it.</summary>
    private static string Value(SemanticModel model, ExpressionSyntax name) => model.GetConstantValue(name).Value switch
    {
        null => "null",
        string text => SymbolDisplay.FormatLiteral(text, quote: true),
        char letter => SymbolDisplay.FormatLiteral(letter, quote: true),
        IFormattable number => number.ToString(null, CultureInfo.InvariantCulture),
        { } other => other.ToString() ?? "",
    };
}
