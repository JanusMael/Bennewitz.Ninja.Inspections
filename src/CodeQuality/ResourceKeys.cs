using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Globalization;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace Bennewitz.Ninja.CodeQuality;

/// <summary>What a value a key takes turned out to be.</summary>
internal enum KeyKind
{
    /// <summary>A named <c>const string</c> field; which class declares it is the rule's to judge.</summary>
    Constant,

    /// <summary>A parameter marked with the key attribute, whose own callers give its keys.</summary>
    Marked,

    /// <summary>Anything else: a literal, a field that is not a constant, a computed value, or what cannot be followed.</summary>
    Other,
}

/// <summary>One value a key takes, and where it arises.</summary>
internal sealed class KeyValue
{
    public KeyValue(KeyKind kind, string text, Location location, IFieldSymbol? field, IParameterSymbol? parameter)
    {
        Kind = kind;
        Text = text;
        Location = location;
        Field = field;
        Parameter = parameter;
    }

    /// <summary>What it is.</summary>
    public KeyKind Kind { get; }

    /// <summary>A constant as <c>Type.Name</c>, a marked parameter as <c>Type.Method(name)</c>, or what the value is and why it was not followed.</summary>
    public string Text { get; }

    /// <summary>Where the value arises.</summary>
    public Location Location { get; }

    /// <summary>The constant, for <see cref="KeyKind.Constant"/>.</summary>
    public IFieldSymbol? Field { get; }

    /// <summary>The marked parameter, for <see cref="KeyKind.Marked"/>.</summary>
    public IParameterSymbol? Parameter { get; }
}

/// <summary>
/// Follows a key from the argument a call is given back to what it was made from, for <c>BNCQ1011</c> and
/// <c>BNCQ3003</c>, by plans/00013 decision 3, as <c>BNAQ1011</c>'s <c>KeyFlow</c> follows one in IL.
/// </summary>
/// <remarks>
/// <para>
/// ⭐ <b>A value is followed within its method, and through a parameter to every caller in the compilation.</b> A local
/// through each of its stores, a conditional, a <c>??</c> or a switch expression through each arm, a tuple's element to
/// the element that built it, and a parameter through every call to its method, to a depth of eight. A named
/// <c>const string</c> ends a path, and so does a parameter marked <c>Bennewitz.Ninja.ResourceKeyAttribute</c>, whose
/// own callers give its keys. A parameter of a method no call in the compilation makes ends a path unfollowed, as
/// plans/00013's step 2 measured it, so that a key nothing can be shown to give is never taken as checked.
/// </para>
/// <para>
/// ⚠ <b>What it cannot follow is a value of its own, never assumed.</b> A literal, a field that is not a constant, a
/// property, a call's result, a computed or interpolated string, an element of an array, a lambda's parameter, a local
/// a pattern, a <c>foreach</c>, a compound assignment or a <c>ref</c> or <c>out</c> argument sets, and the parameter
/// of a method whose callers the compilation cannot all see, one visible outside its assembly, one that overrides or
/// implements another, and one made into a delegate, each end a path as <see cref="KeyKind.Other"/>, with why.
/// </para>
/// <para>
/// ⛔ <b>Bodies are recorded as the compilation is analysed, and followed at its end</b>, since a parameter's callers
/// may be in any body; so the following reads no semantic model of its own (RS1030). Only calls to a method this
/// compilation declares and nothing outside it can call are kept, since only those can be followed.
/// </para>
/// </remarks>
internal sealed class ResourceKeys
{
    /// <summary>The key attribute's full name, matched by name since every consumer declares its own.</summary>
    internal const string AttributeName = "Bennewitz.Ninja.ResourceKeyAttribute";

    /// <summary>How many callers deep a parameter is followed.</summary>
    internal const int Depth = 8;

    private readonly IAssemblySymbol _assembly;
    private readonly ConcurrentDictionary<ISymbol, ConcurrentBag<Store>> _stores = new(SymbolEqualityComparer.Default);
    private readonly ConcurrentDictionary<IMethodSymbol, ConcurrentBag<IOperation?[]>> _calls = new(SymbolEqualityComparer.Default);
    private readonly ConcurrentDictionary<IMethodSymbol, byte> _delegated = new(SymbolEqualityComparer.Default);

    public ResourceKeys(IAssemblySymbol assembly) => _assembly = assembly;

    /// <summary>Whether the compilation can name the attribute, declared in it or in an assembly it references.</summary>
    public static bool CanName(Compilation compilation) => !compilation.GetTypesByMetadataName(AttributeName).IsEmpty;

    /// <summary>The key attribute <paramref name="parameter"/> carries, matched by its full name, or null.</summary>
    public static AttributeData? Mark(IParameterSymbol parameter)
    {
        foreach (AttributeData data in parameter.GetAttributes())
        {
            if (data.AttributeClass is { Name: "ResourceKeyAttribute" } type
                && type.ContainingNamespace?.ToDisplayString() == "Bennewitz.Ninja"
                && type.ContainingType is null)
            {
                return data;
            }
        }

        return null;
    }

    /// <summary>The class a mark names, whose <c>const string</c> fields are the keys, or null where it names none the compiler can read.</summary>
    public static INamedTypeSymbol? KeyClass(AttributeData mark) =>
        mark.ConstructorArguments.Length == 1
        && mark.ConstructorArguments[0] is { Kind: TypedConstantKind.Type, Value: INamedTypeSymbol { TypeKind: not TypeKind.Error } keys }
            ? keys
            : null;

    /// <summary>A method as its callers name it: its definition, the defining half of a partial one.</summary>
    public static IMethodSymbol Normal(IMethodSymbol method)
    {
        IMethodSymbol definition = (method.ReducedFrom ?? method).OriginalDefinition;
        return definition.PartialDefinitionPart ?? definition;
    }

    /// <summary>A method as a message names it: <c>Type.Method</c>, or the type's name for a constructor.</summary>
    public static string Named(IMethodSymbol method) =>
        method.MethodKind is MethodKind.Constructor or MethodKind.StaticConstructor
            ? method.ContainingType.Name
            : $"{method.ContainingType?.Name}.{method.Name}";

    /// <summary>A place as a message names it: the file's name and the line.</summary>
    public static string At(Location location)
    {
        FileLinePositionSpan span = location.GetLineSpan();
        return $"{Path.GetFileName(span.Path)}:{span.StartLinePosition.Line + 1}";
    }

    /// <summary>Records what one operation of a body does that the following needs: a store, a call, a delegate.</summary>
    public void Note(IOperation operation)
    {
        switch (operation)
        {
            case IVariableDeclaratorOperation { Initializer.Value: { } initial } declarator:
                Add(declarator.Symbol, Store.Of(initial));
                break;
            case ISimpleAssignmentOperation assignment when Variable(assignment.Target) is { } variable:
                Add(variable, Store.Of(assignment.Value));
                break;
            case IDeconstructionAssignmentOperation deconstruction:
                Deconstruct(deconstruction.Target, deconstruction.Value);
                break;
            case ICompoundAssignmentOperation compound when Variable(compound.Target) is { } variable:
                Add(variable, Store.Unknown("which a compound assignment changes", operation));
                break;
            case IArgumentOperation { Parameter.RefKind: RefKind.Ref or RefKind.Out } argument when Variable(argument.Value) is { } variable:
                Add(variable, Store.Unknown("which a call sets through ref or out", operation));
                break;
            case IDeclarationPatternOperation { DeclaredSymbol: ILocalSymbol local }:
                Add(local, Store.Unknown("which a pattern sets", operation));
                break;
            case IRecursivePatternOperation { DeclaredSymbol: ILocalSymbol local }:
                Add(local, Store.Unknown("which a pattern sets", operation));
                break;
            case IForEachLoopOperation loop:
                foreach (ILocalSymbol local in loop.Locals)
                {
                    Add(local, Store.Unknown("an element of the collection a foreach walks", operation));
                }

                break;
            case IInvocationOperation call:
                Record(call.TargetMethod, call.Arguments);
                break;
            case IObjectCreationOperation { Constructor: { } constructor } creation:
                Record(constructor, creation.Arguments);
                break;
            case IMethodReferenceOperation reference:
                _delegated.TryAdd(Normal(reference.Method), 0);
                break;
        }
    }

    /// <summary>Every value <paramref name="value"/> can take, each once.</summary>
    public IReadOnlyList<KeyValue> ValuesOf(IOperation value)
    {
        var into = new List<KeyValue>();
        Trace(value, 0, new Visited(), into);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        return [.. into.Where(found => seen.Add(found.Kind + "|" + found.Text + "|" + At(found.Location) + "|" + found.Location.SourceSpan.Start))];
    }

    private void Add(ISymbol variable, Store store) => _stores.GetOrAdd(variable, _ => []).Add(store);

    /// <summary>The local or parameter an assignment writes, seen through a declaration.</summary>
    private static ISymbol? Variable(IOperation target) => target switch
    {
        IDeclarationExpressionOperation declaration => Variable(declaration.Expression),
        ILocalReferenceOperation local => local.Local,
        IParameterReferenceOperation parameter => parameter.Parameter,
        _ => null,
    };

    private void Deconstruct(IOperation target, IOperation value)
    {
        IOperation targets = target is IDeclarationExpressionOperation declared ? declared.Expression : target;
        if (targets is not ITupleOperation tuple)
        {
            return;
        }

        for (int item = 0; item < tuple.Elements.Length; item++)
        {
            IOperation element = tuple.Elements[item] is IDeclarationExpressionOperation one ? one.Expression : tuple.Elements[item];
            if (Variable(element) is { } variable)
            {
                Add(variable, Store.Element(value, item));
            }
            else
            {
                foreach (IOperation nested in element.DescendantsAndSelf())
                {
                    if (Variable(nested) is { } inner)
                    {
                        Add(inner, Store.Unknown("which a nested deconstruction sets", nested));
                    }
                }
            }
        }
    }

    /// <summary>Keeps a call's arguments by ordinal, where its method is one the following can take a parameter of.</summary>
    private void Record(IMethodSymbol method, ImmutableArray<IArgumentOperation> arguments)
    {
        IMethodSymbol target = Normal(method);
        if (!SymbolEqualityComparer.Default.Equals(target.ContainingAssembly, _assembly) || Surface.IsVisibleOutside(target))
        {
            return;
        }

        var values = new IOperation?[target.Parameters.Length];
        foreach (IArgumentOperation argument in arguments)
        {
            if (argument.Parameter is { } parameter && parameter.Ordinal < values.Length)
            {
                values[parameter.Ordinal] = argument.Value;
            }
        }

        _calls.GetOrAdd(target, _ => []).Add(values);
    }

    private void Trace(IOperation value, int depth, Visited visited, List<KeyValue> into)
    {
        switch (value)
        {
            case IConversionOperation conversion:
                Trace(conversion.Operand, depth, visited, into);
                return;
            case IFieldReferenceOperation { Field: { IsConst: true, Type.SpecialType: SpecialType.System_String } field } reference:
                into.Add(new KeyValue(KeyKind.Constant, $"{field.ContainingType.Name}.{field.Name}", reference.Syntax.GetLocation(), field, null));
                return;
            case IFieldReferenceOperation { Instance: { } tuple } element when TupleItem(element.Field) is int item:
                Element(tuple, item, depth, visited, into);
                return;
            case IConditionalOperation { WhenFalse: { } whenFalse } conditional:
                Trace(conditional.WhenTrue, depth, visited, into);
                Trace(whenFalse, depth, visited, into);
                return;
            case ICoalesceOperation coalesce:
                Trace(coalesce.Value, depth, visited, into);
                Trace(coalesce.WhenNull, depth, visited, into);
                return;
            case ISwitchExpressionOperation switched:
                foreach (ISwitchExpressionArmOperation arm in switched.Arms)
                {
                    Trace(arm.Value, depth, visited, into);
                }

                return;
            case ILocalReferenceOperation local:
                Local(local.Local, local, depth, visited, into);
                return;
            case IParameterReferenceOperation parameter:
                Parameter(parameter.Parameter, parameter, depth, visited, into);
                return;
        }

        Other(Describe(value), value, into);
    }

    private void Local(ILocalSymbol local, IOperation at, int depth, Visited visited, List<KeyValue> into)
    {
        if (!visited.Symbols.Add(local))
        {
            return;
        }

        if (local.IsRef)
        {
            Other($"the local {local.Name}, a reference to a variable it does not name", at, into);
            return;
        }

        if (!_stores.TryGetValue(local, out ConcurrentBag<Store>? stores))
        {
            Other($"the local {local.Name}, which nothing the rule follows sets", at, into);
            return;
        }

        Stored($"the local {local.Name}", stores, depth, visited, into);
    }

    private void Stored(string named, ConcurrentBag<Store> stores, int depth, Visited visited, List<KeyValue> into)
    {
        foreach (Store store in stores)
        {
            if (store.Why is { } why)
            {
                Other($"{named}, {why}", store.At, into);
            }
            else if (store.Tuple is { } tuple)
            {
                Element(tuple, store.Item, depth, visited, into);
            }
            else
            {
                Trace(store.At, depth, visited, into);
            }
        }
    }

    private void Parameter(IParameterSymbol parameter, IOperation at, int depth, Visited visited, List<KeyValue> into)
    {
        if (Mark(parameter) is not null)
        {
            into.Add(new KeyValue(KeyKind.Marked, $"{OwnerOf(parameter)}({parameter.Name})", at.Syntax.GetLocation(), null, parameter));
            return;
        }

        if (!visited.Symbols.Add(parameter))
        {
            return;
        }

        string named = $"the parameter {OwnerOf(parameter)}({parameter.Name})";
        if (_stores.TryGetValue(parameter, out ConcurrentBag<Store>? stores))
        {
            Stored(named, stores, depth, visited, into);
        }

        if (parameter.ContainingSymbol is not IMethodSymbol method || method.MethodKind is MethodKind.AnonymousFunction)
        {
            Other($"the parameter {parameter.Name} of a lambda, which whoever invokes the delegate gives", at, into);
            return;
        }

        if (parameter.RefKind is RefKind.Ref or RefKind.Out)
        {
            Other($"{named}, which takes a reference its callers may set later", at, into);
            return;
        }

        if (WhyCallersUnseen(method) is { } why)
        {
            Other($"{named}, {why}, so the compilation cannot see every caller", at, into);
            return;
        }

        if (depth >= Depth)
        {
            Other($"{named}, followed through {Depth} callers and no further", at, into);
            return;
        }

        if (!_calls.TryGetValue(Normal(method), out ConcurrentBag<IOperation?[]>? calls))
        {
            Other($"{named}, which no call in the compilation gives a value", at, into);
            return;
        }

        foreach (IOperation?[] call in calls)
        {
            if (parameter.Ordinal < call.Length && call[parameter.Ordinal] is { } argument)
            {
                Trace(argument, depth + 1, visited, into);
            }
        }
    }

    /// <summary>Follows element <paramref name="item"/> of a tuple value back to what built it.</summary>
    private void Element(IOperation tuple, int item, int depth, Visited visited, List<KeyValue> into)
    {
        switch (tuple)
        {
            case IConversionOperation conversion:
                Element(conversion.Operand, item, depth, visited, into);
                return;
            case ITupleOperation built when item < built.Elements.Length:
                Trace(built.Elements[item], depth, visited, into);
                return;
            case IConditionalOperation { WhenFalse: { } whenFalse } conditional:
                Element(conditional.WhenTrue, item, depth, visited, into);
                Element(whenFalse, item, depth, visited, into);
                return;
            case ISwitchExpressionOperation switched:
                foreach (ISwitchExpressionArmOperation arm in switched.Arms)
                {
                    Element(arm.Value, item, depth, visited, into);
                }

                return;
            case ILocalReferenceOperation { Local: var local } when !local.IsRef:
                if (!visited.Element(local, item))
                {
                    return;
                }

                if (!_stores.TryGetValue(local, out ConcurrentBag<Store>? stores))
                {
                    Other($"the tuple {local.Name}, which nothing the rule follows sets", tuple, into);
                    return;
                }

                foreach (Store store in stores)
                {
                    if (store.Why is { } why)
                    {
                        Other($"the tuple {local.Name}, {why}", store.At, into);
                    }
                    else if (store.Tuple is not null)
                    {
                        Other($"the tuple {local.Name}, which a deconstruction sets", store.At, into);
                    }
                    else
                    {
                        Element(store.At, item, depth, visited, into);
                    }
                }

                return;
        }

        Other($"an element of {Describe(tuple)}", tuple, into);
    }

    /// <summary>Why a method may have callers the compilation cannot see, or null where every caller is in it.</summary>
    private string? WhyCallersUnseen(IMethodSymbol method)
    {
        if (!SymbolEqualityComparer.Default.Equals(method.ContainingAssembly, _assembly))
        {
            return "of a method another assembly declares";
        }

        if (Surface.IsVisibleOutside(method))
        {
            return "of a method visible outside its assembly";
        }

        if (method.IsOverride || !method.ExplicitInterfaceImplementations.IsEmpty || ImplementsAnInterface(method))
        {
            return "of a method that overrides or implements another";
        }

        return _delegated.ContainsKey(Normal(method)) ? "of a method made into a delegate" : null;
    }

    private static bool ImplementsAnInterface(IMethodSymbol method) =>
        !method.IsStatic
        && method.MethodKind == MethodKind.Ordinary
        && method.ContainingType.AllInterfaces
            .SelectMany(contract => contract.GetMembers(method.Name))
            .Any(member => SymbolEqualityComparer.Default.Equals(method.ContainingType.FindImplementationForInterfaceMember(member), method));

    /// <summary>The element a tuple's field names, from zero, or null for a field of anything but a tuple.</summary>
    private static int? TupleItem(IFieldSymbol field)
    {
        if (field.ContainingType is not { IsTupleType: true })
        {
            return null;
        }

        string name = (field.CorrespondingTupleField ?? field).Name;
        return name.Length == 5 && name.StartsWith("Item", StringComparison.Ordinal) && name[4] is >= '1' and <= '7'
            ? name[4] - '1'
            : null;
    }

    /// <summary>What declares a parameter, as a message names it.</summary>
    public static string OwnerOf(IParameterSymbol parameter) =>
        parameter.ContainingSymbol is IMethodSymbol method ? Named(method) : parameter.ContainingSymbol?.Name ?? "?";

    private static string Describe(IOperation value) => value switch
    {
        ILiteralOperation { ConstantValue: { HasValue: true, Value: string text } } => $"the literal \"{text}\"",
        ILiteralOperation { ConstantValue: { HasValue: true, Value: null } } => "null",
        ILiteralOperation { ConstantValue: { HasValue: true, Value: var other } } => $"the literal {Convert.ToString(other, CultureInfo.InvariantCulture)}",
        IDefaultValueOperation => "a default value",
        INameOfOperation => "a nameof expression",
        IFieldReferenceOperation { Field: var field } when field.IsConst => $"the constant {field.ContainingType.Name}.{field.Name}, which is not a string",
        IFieldReferenceOperation { Field: var field } => $"the field {field.ContainingType.Name}.{field.Name}, which is not a constant",
        IPropertyReferenceOperation { Property: var property } => $"the property {property.ContainingType.Name}.{property.Name}",
        IInvocationOperation { TargetMethod: var method } => $"what {Named(method)} returns",
        IInterpolatedStringOperation => "an interpolated string",
        IBinaryOperation => "a value an operator computes",
        IArrayElementReferenceOperation => "an element read out of an array",
        IConditionalAccessOperation => "a value read through ?.",
        _ => $"a value the rule does not follow ({value.Kind})",
    };

    private static void Other(string why, IOperation at, List<KeyValue> into) =>
        into.Add(new KeyValue(KeyKind.Other, why, at.Syntax.GetLocation(), null, null));

    /// <summary>One way a body sets a local or a parameter: a value, an element of a tuple, or a way the rule does not follow.</summary>
    private sealed class Store
    {
        private Store(IOperation at, IOperation? tuple, int item, string? why)
        {
            At = at;
            Tuple = tuple;
            Item = item;
            Why = why;
        }

        /// <summary>The value stored; for a tuple's element or a way not followed, where it is set.</summary>
        public IOperation At { get; }

        /// <summary>The tuple whose element is stored, for a deconstruction.</summary>
        public IOperation? Tuple { get; }

        /// <summary>Which element, from zero.</summary>
        public int Item { get; }

        /// <summary>Why the store is not followed, or null.</summary>
        public string? Why { get; }

        public static Store Of(IOperation value) => new(value, null, 0, null);

        public static Store Element(IOperation tuple, int item) => new(tuple, tuple, item, null);

        public static Store Unknown(string why, IOperation at) => new(at, null, 0, why);
    }

    /// <summary>What one following has already been through, so a cycle ends it.</summary>
    private sealed class Visited
    {
        private readonly Dictionary<ISymbol, HashSet<int>> _elements = new(SymbolEqualityComparer.Default);

        public HashSet<ISymbol> Symbols { get; } = new(SymbolEqualityComparer.Default);

        /// <summary>Whether element <paramref name="item"/> of <paramref name="tuple"/> is new to this following.</summary>
        public bool Element(ISymbol tuple, int item)
        {
            if (!_elements.TryGetValue(tuple, out HashSet<int>? items))
            {
                _elements[tuple] = items = [];
            }

            return items.Add(item);
        }
    }
}
