using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace Bennewitz.Ninja.CodeQuality;

/// <summary>
/// What the rules about Avalonia's <c>Application.Current</c> share: the gate, the property, and the values in a body
/// that hold the application it returns.
/// </summary>
/// <remarks>
/// <para>
/// ⭐ <b>The gate is the reference to <c>Avalonia.Base</c></b>, which every Avalonia package brings, directly or
/// through another package or a project, so a compilation whose code can run under Avalonia is in scope and no
/// other is. <c>Application</c> itself is declared in <c>Avalonia.Controls</c>; a compilation that references
/// <c>Avalonia.Base</c> alone cannot name it, and has nothing for these rules to read.
/// </para>
/// <para>
/// ⚠ <b>A value holds the application</b> where it is <c>Application.Current</c>, seen through a conversion, a
/// <c>?.</c> or a <c>??</c>, or a local or a pattern variable a body sets from one, followed through other locals.
/// A field, a property or a return value that holds it is not followed.
/// </para>
/// </remarks>
internal static class ApplicationValues
{
    /// <summary><c>Avalonia.Application.Current</c>, where the compilation references <c>Avalonia.Base</c> and can name it; otherwise null.</summary>
    public static IPropertySymbol? Current(Compilation compilation)
    {
        if (!compilation.ReferencedAssemblyNames.Any(identity => identity.Name == "Avalonia.Base"))
        {
            return null;
        }

        return compilation.GetTypeByMetadataName("Avalonia.Application")?
            .GetMembers("Current").OfType<IPropertySymbol>().FirstOrDefault(property => property.IsStatic);
    }

    /// <summary>Whether <paramref name="operation"/> reads <paramref name="current"/>.</summary>
    public static bool IsCurrent(IOperation operation, IPropertySymbol current) =>
        operation is IPropertyReferenceOperation reference
        && SymbolEqualityComparer.Default.Equals(reference.Property.OriginalDefinition, current);

    /// <summary>The value an operation passes on, seen through conversions.</summary>
    public static IOperation Unconverted(IOperation operation)
    {
        IOperation current = operation;
        while (current is IConversionOperation conversion)
        {
            current = conversion.Operand;
        }

        return current;
    }

    /// <summary>
    /// The value a <c>?.</c> is taken on, for the instance a conditional access hands its member; the value itself
    /// for anything else.
    /// </summary>
    public static IOperation Receiver(IOperation operation)
    {
        IOperation value = Unconverted(operation);
        if (value is not IConditionalAccessInstanceOperation)
        {
            return value;
        }

        // The access whose WhenNotNull holds the instance: in a?.b?.c, the instance b is read on is a's.
        IOperation child = value;
        for (IOperation? parent = value.Parent; parent is not null; child = parent, parent = parent.Parent)
        {
            if (parent is IConditionalAccessOperation access && access.WhenNotNull == child)
            {
                return Unconverted(access.Operation);
            }
        }

        return value;
    }
}
