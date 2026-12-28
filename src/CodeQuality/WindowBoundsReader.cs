using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;
using Scope = Bennewitz.Ninja.CodeQuality.Rules.WindowBoundsAnalyzer.Scope;

namespace Bennewitz.Ninja.CodeQuality;

/// <summary>
/// One type, read whole for <c>BNCQ3007</c> and <c>BNCQ3010</c>: the paths from its move and resize handlers, or from
/// what runs as a window closes, and the first place on one of them that keeps a window's position and size with nothing
/// on the way telling a maximised window's from its own.
/// </summary>
/// <remarks>
/// <para>
/// ⭐ <b>A path starts at a move or a resize of a window</b>: a handler added to its <c>PositionChanged</c>,
/// <c>Resized</c> or <c>SizeChanged</c>; an override of <c>OnResized</c> or <c>OnSizeChanged</c> in a window; and a
/// handler of its <c>PropertyChanged</c>, or an override of <c>OnPropertyChanged</c>, that names one of the properties
/// the bounds are in. What runs there for another property alone is no move: by the time <c>WindowState</c> is told, the
/// bounds have changed. So a finding needs one of the two, the position or the size, kept where a move or a resize runs.
/// </para>
/// <para>
/// ⭐ <b>Or, for <c>BNCQ3010</c>, where a window closes</b>: a handler added to its <c>Closing</c>, or an override of
/// <c>OnClosing</c> in a window. No change is under way there, so any read of a window's state on the path is a check:
/// the <c>WindowState</c> itself, or a field or a property that holds one or was given a value made from one.
/// </para>
/// <para>
/// ⭐ <b>It goes on through the type's own members</b>: each method, local function, property getter and lambda it
/// calls, and ends at a call into another type, but for the functions handed to that call. The handlers of a
/// <c>DispatcherTimer</c> it starts, what it posts to the dispatcher, and what follows an <c>await</c> run later; so
/// does a function handed to another type, which may run it then, but for LINQ, which runs it there.
/// </para>
/// <para>
/// ⭐ <b>A store is a window's position and its size, both, leaving the path</b>: assigned to a field, to a property
/// Avalonia does not declare, to an element, or to a local of another function; or passed to a call into another type.
/// The value is followed from where it is read: through arithmetic, a local that holds one value, an object or a tuple
/// made from it, and the parameters and returned values of the type's own members. It ends where it becomes text, a
/// yes or no, or an object of Avalonia's.
/// </para>
/// <para>
/// ⚠ <b>Not followed, and so silent</b>: a handler attached in XAML or by <c>AddClassHandler</c>, an Rx subscription, a
/// handler in another type, a delegate read from a field, a timer handed in, and the position or the size an event's
/// arguments carry.
/// </para>
/// </remarks>
internal sealed class WindowBoundsReader
{
    private static readonly ImmutableHashSet<string> BoundsEvents = ImmutableHashSet.CreateRange(new[] { "PositionChanged", "Resized", "SizeChanged" });

    private static readonly ImmutableHashSet<string> BoundsOverrides = ImmutableHashSet.CreateRange(new[] { "OnResized", "OnSizeChanged" });

    private static readonly ImmutableHashSet<string> BoundsProperties = ImmutableHashSet.CreateRange(new[] { "ClientSizeProperty", "BoundsProperty", "WidthProperty", "HeightProperty" });

    private static readonly ImmutableHashSet<string> Sizes = ImmutableHashSet.CreateRange(new[] { "Width", "Height", "ClientSize", "FrameSize", "Bounds" });

    private static readonly ImmutableHashSet<string> Logs = ImmutableHashSet.CreateRange(new[] { "Serilog", "NLog", "log4net", "Microsoft.Extensions.Logging", "System.Diagnostics" });

    private readonly INamedTypeSymbol _type;
    private readonly Scope _scope;
    private readonly bool _closes;
    private readonly List<(ISymbol Member, IOperation Operation)> _all = [];
    private readonly Dictionary<IOperation, ISymbol> _owners = [];
    private readonly Dictionary<IMethodSymbol, List<IOperation>> _bodies = new(SymbolEqualityComparer.Default);
    private readonly Dictionary<ISymbol, List<IOperation>> _references = new(SymbolEqualityComparer.Default);
    private readonly Dictionary<ISymbol, List<IOperation>> _values = new(SymbolEqualityComparer.Default);

    /// <summary>Reads <paramref name="type"/> from its moves and resizes, or, where <paramref name="closes"/>, from its closing.</summary>
    public WindowBoundsReader(INamedTypeSymbol type, IEnumerable<(ISymbol Member, ImmutableArray<IOperation> Blocks)> members, Scope scope, bool closes = false)
    {
        _type = type;
        _scope = scope;
        _closes = closes;
        foreach ((ISymbol member, ImmutableArray<IOperation> blocks) in members)
        {
            foreach (IOperation block in blocks)
            {
                _all.Add((member, block));
                _owners[block] = member;
            }
        }
    }

    /// <summary>The first store, in source order, that nothing checks, and the handler whose path reaches it; null where there is none.</summary>
    public Store? FirstUnchecked()
    {
        List<(string Handler, IOperation Body)> starts = Starts();
        if (starts.Count == 0)
        {
            return null;
        }

        Index();
        Store? first = null;
        foreach ((string handler, IReadOnlyList<IOperation> bodies) in Resolve(starts))
        {
            var path = new Path(this);
            foreach (IOperation body in bodies)
            {
                path.Go(body, default);
            }

            if (path.FirstUnchecked() is { } found && (first is null || Before(found, first.Location)))
            {
                first = new Store(found, handler);
            }
        }

        return first;
    }

    /// <summary>The handlers a path starts at, each as the value that attaches it or, for an override, its body.</summary>
    private List<(string Handler, IOperation Body)> Starts()
    {
        List<(string, IOperation)> starts = [];
        bool isWindow = IsWindow(_type);
        foreach ((ISymbol member, IOperation block) in _all)
        {
            if (isWindow && member is IMethodSymbol { IsOverride: true } method
                && (_closes ? method.Name == "OnClosing" : BoundsOverrides.Contains(method.Name) || method.Name == "OnPropertyChanged" && NamesBounds(block)))
            {
                starts.Add(($"The override of {method.Name}", block));
            }

            foreach (IOperation operation in block.DescendantsAndSelf())
            {
                if (operation is IEventAssignmentOperation { Adds: true, EventReference: IEventReferenceOperation { Instance: { } instance } reference } assignment
                    && IsWindow(Unwrap(instance).Type)
                    && (_closes ? reference.Event.Name == "Closing" : BoundsEvents.Contains(reference.Event.Name) || reference.Event.Name == "PropertyChanged"))
                {
                    starts.Add((reference.Event.Name, assignment.HandlerValue));
                }
            }
        }

        return starts;
    }

    /// <summary>Each start with the bodies its handler runs, and the handler named as the message names it.</summary>
    private IEnumerable<(string Handler, IReadOnlyList<IOperation> Bodies)> Resolve(List<(string Handler, IOperation Body)> starts)
    {
        foreach ((string handler, IOperation body) in starts)
        {
            if (body is IBlockOperation)
            {
                yield return (handler, [body]);
                continue;
            }

            List<IOperation> bodies = Delegates(body);
            if (bodies.Count == 0 || handler == "PropertyChanged" && !bodies.Any(NamesBounds))
            {
                continue;
            }

            yield return (Calls.MethodGroup(body) is { Method.Name: { } name } ? $"{name}, a handler of {handler}," : $"A handler of {handler}", bodies);
        }
    }

    private static bool NamesBounds(IOperation body) =>
        body.DescendantsAndSelf().Any(operation => operation is IFieldReferenceOperation { Field: { IsStatic: true } field } && BoundsProperties.Contains(field.Name));

    /// <summary>The type's bodies by the method or local function they are, every reference by the symbol it names, and every value a local or a timer is given.</summary>
    private void Index()
    {
        foreach ((ISymbol member, IOperation block) in _all)
        {
            if (member is IMethodSymbol method)
            {
                Add(_bodies, Method(method), block);
            }

            if (member is IFieldSymbol or IPropertySymbol)
            {
                // A field's or a property's initializer.
                Add(_values, member, block is ISymbolInitializerOperation initializer ? initializer.Value : block);
            }

            foreach (IOperation operation in block.DescendantsAndSelf())
            {
                switch (operation)
                {
                    case ILocalFunctionOperation { Body: { } body } function:
                        Add(_bodies, Method(function.Symbol), body);
                        break;
                    case IVariableDeclaratorOperation { Initializer.Value: { } value } declarator:
                        Add(_values, declarator.Symbol, value);
                        break;
                    case IAssignmentOperation assignment:
                        foreach (IOperation target in Targets(assignment.Target))
                        {
                            if (Named(target) is { } assigned)
                            {
                                Add(_values, assigned, assignment.Value);
                            }
                        }

                        break;
                    case IIncrementOrDecrementOperation { Target: { } counted } when Named(counted) is { } symbol:
                        Add(_values, symbol, operation);
                        break;
                    case IArgumentOperation { Parameter.RefKind: RefKind.Ref or RefKind.Out, Value: { } handed } when Named(handed) is { } symbol:
                        Add(_values, symbol, operation);
                        break;
                    case IInvocationOperation call:
                        Add(_references, Method(call.TargetMethod), operation);
                        break;
                }

                if (Named(operation) is { } named)
                {
                    Add(_references, named, operation);
                }
            }
        }
    }

    private static void Add<TKey>(Dictionary<TKey, List<IOperation>> index, TKey key, IOperation operation)
        where TKey : notnull
    {
        if (!index.TryGetValue(key, out List<IOperation>? held))
        {
            index[key] = held = [];
        }

        held.Add(operation);
    }

    /// <summary>The one definition of a method: a partial method's halves are one, and so are a generic one's uses.</summary>
    private static IMethodSymbol Method(IMethodSymbol method) =>
        (method.PartialDefinitionPart ?? method.ReducedFrom ?? method).OriginalDefinition;

    /// <summary>The local, parameter, field or property a reference names; null for any other operation.</summary>
    private static ISymbol? Named(IOperation operation) => operation switch
    {
        ILocalReferenceOperation local => local.Local,
        IParameterReferenceOperation parameter => parameter.Parameter,
        IFieldReferenceOperation field => field.Field.OriginalDefinition,
        IPropertyReferenceOperation property => property.Property.OriginalDefinition,
        IDeclarationExpressionOperation declaration => Named(declaration.Expression),
        _ => null,
    };

    /// <summary>What an assignment writes: its target, or each element of the tuple a deconstruction writes.</summary>
    private static IEnumerable<IOperation> Targets(IOperation target) => target switch
    {
        ITupleOperation tuple => tuple.Elements.SelectMany(Targets),
        IDeclarationExpressionOperation declaration => Targets(declaration.Expression),
        _ => [target],
    };

    /// <summary>The bodies a delegate runs: a lambda's, a method of this type's, or a local function's, read through a local that holds one value.</summary>
    private List<IOperation> Delegates(IOperation value)
    {
        for (int hops = 0; hops < 8; hops++)
        {
            if (Calls.Function(value) is { } function)
            {
                return [function.Body];
            }

            if (Calls.MethodGroup(value) is { } group)
            {
                return BodiesOf(group.Method);
            }

            if (Calls.LocalReference(value) is not { } local || !_values.TryGetValue(local.Local, out List<IOperation>? held) || held.Count != 1)
            {
                break;
            }

            value = held[0];
        }

        return [];
    }

    private List<IOperation> BodiesOf(IMethodSymbol method) =>
        _bodies.TryGetValue(Method(method), out List<IOperation>? bodies) ? bodies : [];

    /// <summary>
    /// The handlers of a timer's <c>Tick</c>, found by the field, property or local that holds the timer, and by any
    /// other that is given it: those added to <c>Tick</c>, and the callback its constructor takes.
    /// </summary>
    private IEnumerable<IOperation> Ticks(IOperation timer)
    {
        if (Named(Unwrap(timer)) is not { } named)
        {
            yield break;
        }

        var held = new HashSet<ISymbol>(SymbolEqualityComparer.Default) { named };
        bool grew = true;
        while (grew)
        {
            grew = false;
            foreach (KeyValuePair<ISymbol, List<IOperation>> given in _values)
            {
                foreach (IOperation value in given.Value)
                {
                    if (Named(Unwrap(value)) is { } source && (held.Contains(given.Key) ? held.Add(source) : held.Contains(source) && held.Add(given.Key)))
                    {
                        grew = true;
                    }
                }

                if (grew)
                {
                    break;
                }
            }
        }

        foreach ((ISymbol _, IOperation block) in _all)
        {
            foreach (IOperation operation in block.DescendantsAndSelf())
            {
                if (operation is IEventAssignmentOperation { Adds: true, EventReference: IEventReferenceOperation { Event.Name: "Tick", Instance: { } instance } } assignment
                    && Named(Unwrap(instance)) is { } ticking && held.Contains(ticking))
                {
                    foreach (IOperation body in Delegates(assignment.HandlerValue))
                    {
                        yield return body;
                    }
                }
            }
        }

        foreach (ISymbol holder in held)
        {
            if (!_values.TryGetValue(holder, out List<IOperation>? values))
            {
                continue;
            }

            foreach (IObjectCreationOperation creation in values.Select(Unwrap).OfType<IObjectCreationOperation>())
            {
                foreach (IOperation body in creation.Arguments.SelectMany(argument => Delegates(argument.Value)))
                {
                    yield return body;
                }
            }
        }
    }

    /// <summary>The value under any conversion, and under the placeholder a conditional access stands for.</summary>
    private static IOperation Unwrap(IOperation operation)
    {
        while (true)
        {
            switch (operation)
            {
                case IConversionOperation conversion:
                    operation = conversion.Operand;
                    continue;
                case IConditionalAccessInstanceOperation instance:
                    IOperation? access = instance.Parent;
                    for (IOperation child = instance; access is not null; child = access, access = access.Parent)
                    {
                        if (access is IConditionalAccessOperation conditional && conditional.WhenNotNull == child)
                        {
                            break;
                        }
                    }

                    if (access is not IConditionalAccessOperation found)
                    {
                        return operation;
                    }

                    operation = found.Operation;
                    continue;
                default:
                    return operation;
            }
        }
    }

    private bool IsWindow(ITypeSymbol? type) => Is(type, _scope.Window);

    /// <summary>Whether an operation reads a window's state: one, or a field or a property that was given a value made from one.</summary>
    private bool ReadsState(IOperation operation)
    {
        if (operation is not (IFieldReferenceOperation or IPropertyReferenceOperation) || IsWritten(operation))
        {
            return false;
        }

        return IsState(operation)
            || Named(operation) is { } held && _values.TryGetValue(held, out List<IOperation>? values) && values.Any(value => value.DescendantsAndSelf().Any(IsState));
    }

    /// <summary>A read of a <c>WindowState</c>, but for the enumeration's own members, which every test of one names.</summary>
    private bool IsState(IOperation operation) =>
        operation is IMemberReferenceOperation member
        && !IsWritten(operation)
        && SymbolEqualityComparer.Default.Equals(operation.Type, _scope.State)
        && !SymbolEqualityComparer.Default.Equals(member.Member.ContainingType, _scope.State);

    private static bool Is(ITypeSymbol? type, INamedTypeSymbol? @base)
    {
        for (ITypeSymbol? current = type is ITypeParameterSymbol parameter ? parameter.ConstraintTypes.FirstOrDefault() : type; current is not null && @base is not null; current = current.BaseType)
        {
            if (SymbolEqualityComparer.Default.Equals(current, @base))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsAvalonias(ISymbol symbol) =>
        symbol.ContainingAssembly?.Name is { } name && (name == "Avalonia" || name.StartsWith("Avalonia.", StringComparison.Ordinal));

    private static bool IsWritten(IOperation reference) =>
        reference.Parent is ISimpleAssignmentOperation assignment && assignment.Target == reference;

    /// <summary>Whether <paramref name="location"/> comes before <paramref name="other"/>, by file and then by place.</summary>
    private static bool Before(Location location, Location other)
    {
        int byFile = string.CompareOrdinal(location.SourceTree?.FilePath, other.SourceTree?.FilePath);
        return byFile < 0 || byFile == 0 && location.SourceSpan.Start < other.SourceSpan.Start;
    }

    /// <summary>A store nothing checks, and the handler whose path reaches it, as the message names it.</summary>
    internal sealed class Store
    {
        public Store(Location location, string handler)
        {
            Location = location;
            Handler = handler;
        }

        /// <summary>The name assigned, or the method called.</summary>
        public Location Location { get; }

        public string Handler { get; }
    }

    /// <summary>When a part of a path runs, beside the handler.</summary>
    private readonly struct When
    {
        public When(bool late, bool elsewhere)
        {
            Late = late;
            Elsewhere = elsewhere;
        }

        /// <summary>After the handler: from a timer, a posted job, past an <c>await</c>, or where another type runs it.</summary>
        public bool Late { get; }

        /// <summary>Only for a change of a property the bounds are not in.</summary>
        public bool Elsewhere { get; }

        public When Or(bool late) => new(Late || late, Elsewhere);
    }

    /// <summary>What one handler reaches.</summary>
    private sealed class Path
    {
        private readonly WindowBoundsReader _reader;
        private readonly HashSet<(IOperation Body, bool Late, bool Elsewhere)> _read = [];
        private readonly HashSet<IOperation> _now = [];
        private readonly HashSet<IOperation> _later = [];
        private readonly HashSet<IOperation> _moving = [];
        private readonly List<IPropertyReferenceOperation> _positions = [];
        private readonly List<IPropertyReferenceOperation> _sizes = [];
        private bool _readsScreen;
        private bool _readsState;
        private bool _readsStateLater;

        public Path(WindowBoundsReader reader) => _reader = reader;

        /// <summary>Reads one body, and whatever it calls in the type, as what runs <paramref name="when"/>.</summary>
        public void Go(IOperation body, When when)
        {
            if (!_read.Add((body, when.Late, when.Elsewhere)))
            {
                return;
            }

            List<(IOperation Operation, bool Elsewhere)> operations = [.. InThisFunction(body, when.Elsewhere)];
            int awaited = operations.Where(read => read.Operation is IAwaitOperation).Select(read => read.Operation.Syntax.Span.End).DefaultIfEmpty(int.MaxValue).Min();
            foreach ((IOperation operation, bool elsewhere) in operations)
            {
                var here = new When(when.Late || operation.Syntax.SpanStart >= awaited, elsewhere);
                (here.Late ? _later : _now).Add(operation);
                if (!elsewhere)
                {
                    _moving.Add(operation);
                }

                _readsState |= _reader._closes && _reader.ReadsState(operation);
                switch (operation)
                {
                    case IPropertyReferenceOperation property:
                        Read(property, here);
                        break;
                    case IInvocationOperation call:
                        Call(call, here);
                        break;
                    case IObjectCreationOperation creation:
                        Later(Handed(creation.Arguments), here);
                        break;
                    case ISimpleAssignmentOperation { Target: IPropertyReferenceOperation { Property.Name: "IsEnabled", Instance: { } timer } enabled } assignment
                        when IsTimer(enabled.Property.ContainingType) && assignment.Value.ConstantValue is { HasValue: true, Value: true }:
                        Later(_reader.Ticks(timer), here);
                        break;
                }
            }
        }

        /// <summary>
        /// The body's operations, but for those of a lambda or a local function in it, each with whether it runs only when
        /// a property the bounds are not in has changed.
        /// </summary>
        private static IEnumerable<(IOperation Operation, bool Elsewhere)> InThisFunction(IOperation body, bool elsewhere)
        {
            var waiting = new Stack<(IOperation Operation, bool Elsewhere)>();
            waiting.Push((body, elsewhere));
            while (waiting.Count > 0)
            {
                (IOperation operation, bool other) = waiting.Pop();
                yield return (operation, other);
                IOperation? branch = operation is IConditionalOperation conditional && IsForAnotherProperty(conditional.Condition) ? conditional.WhenTrue : null;
                foreach (IOperation child in operation.ChildOperations)
                {
                    if (child is not (IAnonymousFunctionOperation or ILocalFunctionOperation))
                    {
                        waiting.Push((child, other || child == branch));
                    }
                }
            }
        }

        /// <summary>Whether a condition holds only for a change of a property the bounds are not in, as <c>e.Property == WindowStateProperty</c> does.</summary>
        private static bool IsForAnotherProperty(IOperation condition) => condition switch
        {
            IBinaryOperation { OperatorKind: BinaryOperatorKind.ConditionalAnd } both => IsForAnotherProperty(both.LeftOperand) || IsForAnotherProperty(both.RightOperand),
            IBinaryOperation { OperatorKind: BinaryOperatorKind.ConditionalOr } either => IsForAnotherProperty(either.LeftOperand) && IsForAnotherProperty(either.RightOperand),
            IBinaryOperation { OperatorKind: BinaryOperatorKind.Equals } equal => NamesAnother(equal.LeftOperand, equal.RightOperand) || NamesAnother(equal.RightOperand, equal.LeftOperand),
            _ => false,
        };

        private static bool NamesAnother(IOperation changed, IOperation property) =>
            Unwrap(changed) is IPropertyReferenceOperation { Property: { Name: "Property", ContainingType.Name: "AvaloniaPropertyChangedEventArgs" } }
            && Unwrap(property) is IFieldReferenceOperation { Field: { IsStatic: true } field } && !BoundsProperties.Contains(field.Name);

        private void Read(IPropertyReferenceOperation property, When when)
        {
            IPropertySymbol named = property.Property;
            if (SymbolEqualityComparer.Default.Equals(named.ContainingType, _reader._scope.Screen) && named.Name is "WorkingArea" or "Bounds")
            {
                _readsScreen = true;
            }

            if (!IsWritten(property) && named.GetMethod is { } getter)
            {
                foreach (IOperation body in _reader.BodiesOf(getter))
                {
                    Go(body, when);
                }
            }

            if (IsWritten(property) || !IsAvalonias(named) || property.Instance is not { } instance || !_reader.IsWindow(Unwrap(instance).Type))
            {
                return;
            }

            if (named.Name == "WindowState")
            {
                _readsStateLater |= when.Late;
            }
            else if (named.Name == "Position")
            {
                _positions.Add(property);
            }
            else if (Sizes.Contains(named.Name))
            {
                _sizes.Add(property);
            }
        }

        private void Call(IInvocationOperation call, When when)
        {
            IMethodSymbol method = call.TargetMethod;
            foreach (IOperation body in _reader.BodiesOf(method))
            {
                Go(body, when);
            }

            bool runsNow = method.ContainingNamespace?.ToDisplayString() == "System.Linq"
                || method.Name == "Invoke" && SymbolEqualityComparer.Default.Equals(method.ContainingType, _reader._scope.Dispatcher);
            foreach (IOperation body in Handed(call.Arguments))
            {
                Go(body, when.Or(!runsNow));
            }

            if (method.MethodKind == MethodKind.DelegateInvoke && call.Instance is { } invoked)
            {
                foreach (IOperation body in _reader.Delegates(invoked))
                {
                    Go(body, when);
                }
            }

            if (method.Name == "Start" && IsTimer(method.ContainingType) && call.Instance is { } timer)
            {
                Later(_reader.Ticks(timer), when);
            }
        }

        /// <summary>The functions among the arguments of a call.</summary>
        private List<IOperation> Handed(ImmutableArray<IArgumentOperation> arguments) =>
            [.. arguments.Where(argument => argument.Value.Type is null or { TypeKind: TypeKind.Delegate }).SelectMany(argument => _reader.Delegates(argument.Value))];

        private void Later(IEnumerable<IOperation> bodies, When when)
        {
            foreach (IOperation body in bodies.ToList())
            {
                Go(body, when.Or(late: true));
            }
        }

        private bool IsTimer(INamedTypeSymbol? type) => type is not null && SymbolEqualityComparer.Default.Equals(type, _reader._scope.Timer);

        /// <summary>The first place, in source order, that keeps one window's position and size and that nothing on the path checks.</summary>
        public Location? FirstUnchecked()
        {
            if (_readsScreen || _readsState || _positions.Count == 0 || _sizes.Count == 0)
            {
                return null;
            }

            var positions = new Dictionary<ISymbol, List<IOperation>>(SymbolEqualityComparer.Default);
            foreach (IPropertyReferenceOperation position in _positions)
            {
                Keep(positions, position);
            }

            var sizes = new Dictionary<string, Dictionary<ISymbol, List<IOperation>>>();
            foreach (IPropertyReferenceOperation size in _sizes)
            {
                if (!sizes.TryGetValue(size.Property.Name, out Dictionary<ISymbol, List<IOperation>>? kept))
                {
                    sizes[size.Property.Name] = kept = new Dictionary<ISymbol, List<IOperation>>(SymbolEqualityComparer.Default);
                }

                Keep(kept, size);
            }

            Location? first = null;
            foreach (KeyValuePair<ISymbol, List<IOperation>> position in positions)
            {
                List<IOperation> Of(string name) =>
                    sizes.TryGetValue(name, out Dictionary<ISymbol, List<IOperation>>? kept) && kept.TryGetValue(position.Key, out List<IOperation>? stores) ? stores : [];

                // A width alone is no size, and neither is a height.
                List<IOperation> sides = Of("Width").Count > 0 && Of("Height").Count > 0 ? [.. Of("Width"), .. Of("Height")] : [];
                List<IOperation> size = [.. sides, .. Of("ClientSize"), .. Of("FrameSize"), .. Of("Bounds")];
                if (position.Value.Count == 0 || size.Count == 0)
                {
                    continue;
                }

                foreach (Location location in position.Value.Concat(size).Where(_moving.Contains).Select(Place))
                {
                    if (first is null || Before(location, first))
                    {
                        first = location;
                    }
                }
            }

            return first;
        }

        /// <summary>Adds the stores one read reaches, under the window it is read from, those a later read of the state checks left out.</summary>
        private void Keep(Dictionary<ISymbol, List<IOperation>> kept, IPropertyReferenceOperation read)
        {
            ISymbol window = Named(Unwrap(read.Instance!)) ?? _reader._type;
            List<IOperation> stores = [];
            Follow(read, stores, []);
            foreach (IOperation store in stores)
            {
                if (_now.Contains(store) || !_readsStateLater)
                {
                    Add(kept, window, store);
                }
            }
        }

        private bool IsOnPath(IOperation operation) => _now.Contains(operation) || _later.Contains(operation);

        /// <summary>Follows a value from where it is read to every place on the path that keeps it.</summary>
        private void Follow(IOperation read, List<IOperation> stores, HashSet<IOperation> followed)
        {
            if (!followed.Add(read) || !IsOnPath(read))
            {
                return;
            }

            IOperation value = read;
            while (value.Parent is { } parent && !IsText(value.Type) && value.Type?.SpecialType != SpecialType.System_Boolean)
            {
                switch (parent)
                {
                    case IConversionOperation or IUnaryOperation or IBinaryOperation or ICoalesceOperation or IConditionalOperation or ITupleOperation:
                    case IConditionalAccessOperation or IAwaitOperation or IParenthesizedOperation:
                    case IObjectCreationOperation or IAnonymousObjectCreationOperation or IObjectOrCollectionInitializerOperation or IMemberInitializerOperation or IWithOperation:
                    case IArrayCreationOperation or IArrayInitializerOperation or ICollectionExpressionOperation:
                    case ISwitchExpressionArmOperation or ISwitchExpressionOperation:
                        break;
                    case IPropertyReferenceOperation component when component.Instance == value:
                    case IFieldReferenceOperation field when field.Instance == value:
                        break;
                    case IInvocationOperation call when call.Instance == value:
                        if (call.Type is not { IsValueType: true } || call.Type.SpecialType == SpecialType.System_Void)
                        {
                            return;
                        }

                        break;
                    case IAssignmentOperation assignment when assignment.Value == value:
                        if (assignment is ISimpleAssignmentOperation { Target: IMemberReferenceOperation { Instance: IInstanceReferenceOperation { ReferenceKind: InstanceReferenceKind.ImplicitReceiver } } })
                        {
                            // A member of the object being made, which goes on with the value in it.
                            break;
                        }

                        Assigned(assignment, stores, followed);
                        return;
                    case IVariableInitializerOperation { Parent: IVariableDeclaratorOperation declarator }:
                        FollowLocal(declarator.Symbol, stores, followed);
                        return;
                    case IArgumentOperation { Parent: IObjectCreationOperation creation }:
                        value = creation;
                        continue;
                    case IArgumentOperation { Parent: IInvocationOperation call } argument:
                        if (!Passed(call, argument, stores, followed))
                        {
                            return;
                        }

                        value = call;
                        continue;
                    case IReturnOperation returned:
                        foreach (IOperation use in CallsOf(returned))
                        {
                            Follow(use, stores, followed);
                        }

                        return;
                    default:
                        return;
                }

                value = parent;
            }
        }

        /// <summary>A value assigned: kept, or followed on through a local of the same function.</summary>
        private void Assigned(IAssignmentOperation assignment, List<IOperation> stores, HashSet<IOperation> followed)
        {
            foreach (IOperation target in Targets(assignment.Target))
            {
                switch (target)
                {
                    case ILocalReferenceOperation local when SymbolEqualityComparer.Default.Equals(local.Local.ContainingSymbol, FunctionOf(assignment)):
                        FollowLocal(local.Local, stores, followed);
                        break;
                    case ILocalReferenceOperation or IFieldReferenceOperation or IArrayElementReferenceOperation:
                    case IPropertyReferenceOperation property when !IsAvalonias(property.Property):
                        stores.Add(target);
                        break;
                }
            }
        }

        /// <summary>The lambda or local function an operation is in; the member that holds it otherwise.</summary>
        private ISymbol? FunctionOf(IOperation operation)
        {
            for (IOperation? current = operation; current is not null; current = current.Parent)
            {
                switch (current)
                {
                    case IAnonymousFunctionOperation lambda:
                        return lambda.Symbol;
                    case ILocalFunctionOperation function:
                        return function.Symbol;
                }

                // The block the compiler hands over is not the top of its tree.
                if (_reader._owners.TryGetValue(current, out ISymbol? member))
                {
                    return member;
                }
            }

            return null;
        }

        /// <summary>Follows a local on where it holds one value.</summary>
        private void FollowLocal(ILocalSymbol local, List<IOperation> stores, HashSet<IOperation> followed)
        {
            if (_reader._values.TryGetValue(local, out List<IOperation>? values) && values.Count == 1)
            {
                FollowUses(local, stores, followed);
            }
        }

        private void FollowUses(ISymbol symbol, List<IOperation> stores, HashSet<IOperation> followed)
        {
            if (!_reader._references.TryGetValue(symbol, out List<IOperation>? uses))
            {
                return;
            }

            foreach (IOperation use in uses)
            {
                if (!IsWritten(use))
                {
                    Follow(use, stores, followed);
                }
            }
        }

        /// <summary>
        /// A value passed to a call: followed into a member of the type; kept, where another type takes it; and neither
        /// where it is written to a log, handed to Avalonia or to another control, or to native code. Whether the call's
        /// own value carries it on.
        /// </summary>
        private bool Passed(IInvocationOperation call, IArgumentOperation argument, List<IOperation> stores, HashSet<IOperation> followed)
        {
            IMethodSymbol method = call.TargetMethod;
            if (_reader.BodiesOf(method).Count > 0)
            {
                if (argument.Parameter is { } parameter)
                {
                    foreach (IParameterSymbol taken in Declared(method, parameter.Ordinal))
                    {
                        FollowUses(taken, stores, followed);
                    }
                }

                return false;
            }

            INamedTypeSymbol? type = method.ContainingType;
            if (call.Instance is IInstanceReferenceOperation { ReferenceKind: InstanceReferenceKind.ImplicitReceiver })
            {
                // An element of the collection being made.
                return true;
            }

            if (IsAvalonias(method) || IsArithmetic(type))
            {
                return call.Type is { IsValueType: true } or { SpecialType: SpecialType.System_String } && call.Type.SpecialType != SpecialType.System_Void;
            }

            bool isKept = !method.IsExtern
                && !IsLog(type)
                && type?.ToDisplayString() != "System.Text.StringBuilder"
                && (call.Instance is null or IInstanceReferenceOperation || !Is(Unwrap(call.Instance).Type, _reader._scope.Control));
            if (isKept)
            {
                stores.Add(call);
            }

            return false;
        }

        /// <summary>The parameter at <paramref name="ordinal"/> as the method's body names it: a partial method's halves each declare one.</summary>
        private static IEnumerable<IParameterSymbol> Declared(IMethodSymbol method, int ordinal)
        {
            IMethodSymbol definition = Method(method);
            yield return definition.Parameters[ordinal];
            if (definition.PartialImplementationPart is { } implementation)
            {
                yield return implementation.Parameters[ordinal];
            }
        }

        /// <summary>The calls on the path that take what a member, a property's getter or a local function returns.</summary>
        private IEnumerable<IOperation> CallsOf(IReturnOperation returned)
        {
            ISymbol? function = FunctionOf(returned) is IMethodSymbol method ? method.AssociatedSymbol?.OriginalDefinition ?? Method(method) : null;
            return function is not null && _reader._references.TryGetValue(function, out List<IOperation>? uses) ? uses.Where(use => !IsWritten(use)) : [];
        }

        /// <summary>A type whose static members turn numbers into numbers, or into text.</summary>
        private static bool IsArithmetic(INamedTypeSymbol? type) =>
            type is { ContainingNamespace: { Name: "System", ContainingNamespace.IsGlobalNamespace: true } }
            && (type.SpecialType != SpecialType.None || type.Name is "Math" or "MathF" or "Convert" or "FormattableString" or "ValueTuple" or "Tuple" or "Half" or "HashCode");

        private static bool IsText(ITypeSymbol? type) => type?.SpecialType == SpecialType.System_String;

        private static bool IsLog(INamedTypeSymbol? type)
        {
            if (type is null || type is { Name: "Console", ContainingNamespace.Name: "System" })
            {
                return type is not null;
            }

            string space = type.ContainingNamespace.ToDisplayString();
            return Logs.Any(log => space == log || space.StartsWith(log + ".", StringComparison.Ordinal));
        }

        /// <summary>Where a finding about a store goes: the name assigned, or the method called.</summary>
        private static Location Place(IOperation store) => store switch
        {
            IInvocationOperation call => Calls.NameOf(call),
            _ => store.Syntax is MemberAccessExpressionSyntax member ? member.Name.GetLocation() : store.Syntax.GetLocation(),
        };
    }
}
