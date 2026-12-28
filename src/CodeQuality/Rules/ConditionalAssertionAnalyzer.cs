using System.Collections.Immutable;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Bennewitz.Ninja.CodeQuality.Rules;

/// <summary>
/// BNCQ1020: a <c>?.</c> before <c>Should()</c>, which skips the assertion where the value is null.
/// </summary>
/// <remarks>
/// <para>
/// ⭐ <b>A <c>?.</c> skips the whole rest of its chain, the assertion included.</b> <c>x?.Text.Should().Be("a")</c>
/// checks nothing where <c>x</c> is null, so the test passes exactly where it should fail, and no compiler says so.
/// <c>(x?.Text).Should().Be("a")</c> ends the chain at the parenthesis and fails, as it should.
/// </para>
/// <para>
/// ⭐ <b>Silent where the value before the <c>?.</c> was already asserted not null</b>, earlier in the same block or one
/// around it: by <c>Should().NotBeNull()</c>, or by a call named <c>NotNull</c> or <c>IsNotNull</c> given the value.
/// The test fails there first, so the <c>?.</c> only quiets the compiler. Values are compared as they are written,
/// <c>?</c> and <c>!</c> aside.
/// </para>
/// <para>
/// ⭐ <b>Silent where a null would pass the assertion too</b>, one that ends the chain and is <c>BeNull</c>,
/// <c>BeNullOrEmpty</c>, <c>BeNullOrWhiteSpace</c> or <c>NotBe</c>: <c>json["errors"]?.Should().BeNull()</c> says the same
/// with the parentheses as without.
/// </para>
/// <para>
/// ⚠ <b>Tied to the name <c>Should</c></b>, on whatever type declares it, so a project's own <c>Should</c> beside the
/// library's counts, and an asserting extension of another name is missed.
/// </para>
/// <para>
/// ⛔ <b>Inert where neither FluentAssertions nor AwesomeAssertions is referenced.</b> AwesomeAssertions kept the first
/// one's namespace up to its version 8.
/// </para>
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
internal sealed class ConditionalAssertionAnalyzer : ScopedAnalyzer<INamedTypeSymbol>
{
    /// <summary>The rule's ID. Public API: a consumer's suppressions name it.</summary>
    public const string Id = "BNCQ1020";

    private static readonly DiagnosticDescriptor Rule = new(
        Id,
        title: "A null-conditional operator before Should() skips the assertion where the value is null",
        messageFormat: "Where '{0}' is null, its ?. skips the rest of the chain, this assertion included, and the test passes having checked nothing. Put what comes before Should() in parentheses, or assert first that '{0}' is not null.",
        Catalog.Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "A null-conditional ?. skips everything after it in its chain when the value before it is null, and an assertion written in that chain is part of what is skipped: x?.Text.Should().Be(\"a\") passes when x is null. Written (x?.Text).Should().Be(\"a\"), the chain ends at the parenthesis and the assertion runs on the null.",
        helpLinkUri: Catalog.HelpLink(Id));

    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Rule);

    /// <inheritdoc />
    protected override INamedTypeSymbol? EnterScope(Compilation compilation, AnalyzerOptions options, CancellationToken cancellationToken) =>
        compilation.GetTypeByMetadataName("AwesomeAssertions.AssertionExtensions") ?? compilation.GetTypeByMetadataName("FluentAssertions.AssertionExtensions");

    /// <inheritdoc />
    protected override void Register(CompilationStartAnalysisContext context, INamedTypeSymbol scope) =>
        context.RegisterSyntaxNodeAction(Check, SyntaxKind.ConditionalAccessExpression);

    private static void Check(SyntaxNodeAnalysisContext context)
    {
        // The outermost of a chain, so that a?.B?.C.Should() is read once, with both its steps.
        var chain = (ConditionalAccessExpressionSyntax)context.Node;
        if (chain.Parent is ConditionalAccessExpressionSyntax outer && outer.WhenNotNull == chain)
        {
            return;
        }

        List<string> skipping = [];
        for (ExpressionSyntax? step = chain; step is ConditionalAccessExpressionSyntax access; step = access.WhenNotNull)
        {
            skipping.Add(Written(chain, access.Expression.Span.End));
            if (Should(access.WhenNotNull) is not { } should)
            {
                continue;
            }

            var call = (InvocationExpressionSyntax)should.Parent!.Parent!;
            if (!PassesOnNull(call)
                && context.SemanticModel.GetSymbolInfo(call, context.CancellationToken).Symbol is IMethodSymbol
                && skipping.FirstOrDefault(value => !IsAsserted(chain, value)) is { } unasserted)
            {
                context.ReportDiagnostic(Diagnostic.Create(Rule, should.GetLocation(), unasserted));
            }

            return;
        }
    }

    /// <summary>The name of a <c>Should()</c> call on the main chain of what a <c>?.</c> leads to, never one in a lambda or an argument.</summary>
    private static IdentifierNameSyntax? Should(ExpressionSyntax whenNotNull)
    {
        ExpressionSyntax? current = whenNotNull is ConditionalAccessExpressionSyntax next ? next.Expression : whenNotNull;
        while (current is not null)
        {
            switch (current)
            {
                case InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name: IdentifierNameSyntax { Identifier.ValueText: "Should" } name } }:
                    return name;
                case InvocationExpressionSyntax { Expression: MemberBindingExpressionSyntax { Name: IdentifierNameSyntax { Identifier.ValueText: "Should" } name } }:
                    return name;
                case InvocationExpressionSyntax call:
                    current = call.Expression;
                    continue;
                case MemberAccessExpressionSyntax member:
                    current = member.Expression;
                    continue;
                default:
                    return null;
            }
        }

        return null;
    }

    /// <summary>Whether what follows a <c>Should()</c> is one assertion, the last of its chain, that a null passes.</summary>
    private static bool PassesOnNull(InvocationExpressionSyntax should) =>
        should.Parent is MemberAccessExpressionSyntax { Name.Identifier.ValueText: "BeNull" or "BeNullOrEmpty" or "BeNullOrWhiteSpace" or "NotBe", Parent: InvocationExpressionSyntax assertion }
        && assertion.Parent is not MemberAccessExpressionSyntax;

    /// <summary>Whether a statement before the one the chain is in, in its block or one around it, asserts that a value is not null.</summary>
    private static bool IsAsserted(ExpressionSyntax chain, string value)
    {
        foreach (StatementSyntax statement in chain.Ancestors().OfType<StatementSyntax>())
        {
            SyntaxList<StatementSyntax> block = statement.Parent switch
            {
                BlockSyntax inBlock => inBlock.Statements,
                SwitchSectionSyntax section => section.Statements,
                _ => default,
            };

            foreach (StatementSyntax before in block.TakeWhile(before => before != statement))
            {
                if (before is ExpressionStatementSyntax { Expression: { } expression } && Asserts(expression, value))
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>Whether an expression is, anywhere on its main chain, an assertion that a value is not null.</summary>
    private static bool Asserts(ExpressionSyntax expression, string value)
    {
        ExpressionSyntax? current = expression;
        while (current is ConditionalAccessExpressionSyntax access)
        {
            // a?.B.Should().NotBeNull() asserts a.B where a is not null, and a is a value the chain has to answer for itself.
            current = access.WhenNotNull;
        }

        while (current is InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax member } call)
        {
            string name = member.Name.Identifier.ValueText;
            if (name is "NotNull" or "IsNotNull" && call.ArgumentList.Arguments.Count > 0 && Written(call.ArgumentList.Arguments[0].Expression) == value)
            {
                return true;
            }

            if (name.StartsWith("NotBeNull", StringComparison.Ordinal)
                && member.Expression is InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Should", Expression: { } asserted } }
                && Written(expression, asserted.Span.End) == value)
            {
                return true;
            }

            // On through .And and .Which to an earlier assertion of the chain.
            current = member.Expression;
            while (current is MemberAccessExpressionSyntax between)
            {
                current = between.Expression;
            }
        }

        return false;
    }

    /// <summary>An expression as it is written, up to a position, with no space, <c>?</c> or <c>!</c>, so that two spellings of one value compare equal.</summary>
    private static string Written(ExpressionSyntax expression, int end = int.MaxValue)
    {
        var text = new StringBuilder();
        foreach (SyntaxToken token in expression.DescendantTokens())
        {
            if (token.SpanStart >= end)
            {
                break;
            }

            if (!token.IsKind(SyntaxKind.QuestionToken) && !token.IsKind(SyntaxKind.ExclamationToken))
            {
                text.Append(token.Text);
            }
        }

        return text.ToString();
    }
}
