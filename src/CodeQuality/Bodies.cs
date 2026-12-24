using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace Bennewitz.Ninja.CodeQuality;

/// <summary>
/// What the rules that compare two places in one body share: which body an operation belongs to, and
/// what a value is read from.
/// </summary>
internal static class Bodies
{
    /// <summary>The body an operation belongs to: its nearest lambda, anonymous method or local function, or the member's.</summary>
    public static IOperation Nearest(IOperation operation)
    {
        IOperation current = operation;
        while (current.Parent is { } parent)
        {
            if (parent is IAnonymousFunctionOperation or ILocalFunctionOperation)
            {
                return parent;
            }

            current = parent;
        }

        return current;
    }

    /// <summary>The whole member an operation is written in, the lambdas and local functions in it included.</summary>
    public static IOperation Outermost(IOperation operation)
    {
        IOperation current = operation;
        while (current.Parent is { } parent)
        {
            current = parent;
        }

        return current;
    }

    /// <summary>A value seen through the conversions and parentheses around it.</summary>
    public static IOperation Unwrap(IOperation value)
    {
        IOperation current = value;
        while (true)
        {
            switch (current)
            {
                case IConversionOperation conversion:
                    current = conversion.Operand;
                    continue;
                case IParenthesizedOperation parenthesized:
                    current = parenthesized.Operand;
                    continue;
                default:
                    return current;
            }
        }
    }

    /// <summary>The field, property, local or parameter a value is read from; null for anything else.</summary>
    public static ISymbol? Source(IOperation? value) => value is null ? null : Unwrap(value) switch
    {
        IFieldReferenceOperation field => field.Field,
        IPropertyReferenceOperation property => property.Property,
        ILocalReferenceOperation local => local.Local,
        IParameterReferenceOperation parameter => parameter.Parameter,
        IDeclarationExpressionOperation declaration => Source(declaration.Expression),
        _ => null,
    };
}
