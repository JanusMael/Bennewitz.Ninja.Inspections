using System.Collections.Concurrent;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace Bennewitz.Ninja.CodeQuality.Rules;

/// <summary>
/// BNCQ3009: a type that scrolls logically, an <c>ILogicalScrollable</c>, notes a turn of the mouse wheel it hears on
/// itself, so never one over its scroll bars, and leaves the turn to the <c>ScrollViewer</c>.
/// </summary>
/// <remarks>
/// <para>
/// ⭐ <b>The scroll bars are not in the panel.</b> They are the presenter's siblings in the <c>ScrollViewer</c>'s
/// template, so a turn over one never routes through the panel. Measured on Avalonia 12.2.2, headless, under Fluent,
/// Simple and Semi: over the panel's own content its <c>OnPointerWheelChanged</c> override, a handler on itself and
/// a tunnelling handler on its <c>ScrollViewer</c> each heard the turn; over the scroll bar, and below the last row
/// it drew, the last one alone did.
/// </para>
/// <para>
/// ⭐ <b>Only a note of the turn is reported</b>, by the developer's decision of 2026-12-26: a handler that writes the
/// type's own state and marks nothing handled, so that the offset the presenter then writes is told from a drag of the
/// bar by a note that no turn over the bar makes. A panel that zooms, that clears a tooltip or that scrolls and marks
/// the turn handled misses the bars too, and 19 of the 20 public panels a broader draft reported were such.
/// </para>
/// <para>
/// ⛔ <b>Tunnelling on the panel itself is no cure.</b> It heard exactly what the override heard. The cure is on
/// something the turn passes on its way to the bar, which any receiver but the type itself is taken to be.
/// </para>
/// <para>
/// ⚠ <b>What may mark the turn handled is taken to.</b> A handler that hands the turn on to code outside the type, or to
/// one of its methods that can be overridden, is silent, and so is one that marks it handled in one branch alone. The
/// type's own methods the turn, or a part of it, is handed to are followed.
/// </para>
/// <para>
/// ⭐ <b>The cure is read from the syntax</b>, in the type and in each base type the compilation declares: a call that
/// names <c>PointerWheelChangedEvent</c> and <c>Tunnel</c>. A base's bodies belong to another action, whose operations
/// are not at hand here. A cure that another type puts in place is not seen.
/// </para>
/// <para>
/// ⛔ <b>Inert where Avalonia is not referenced.</b>
/// </para>
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
internal sealed class ScrolledPanelWheelAnalyzer : ScopedAnalyzer<ScrolledPanelWheelAnalyzer.Scope>
{
    /// <summary>The rule's ID. Public API: a consumer's suppressions name it.</summary>
    public const string Id = "BNCQ3009";

    private const string RoutedEvent = "PointerWheelChangedEvent";

    private static readonly DiagnosticDescriptor Rule = new(
        Id,
        title: "A logically scrolled panel notes the mouse wheel on itself, so never over its scroll bars",
        messageFormat: "{0} sets '{1}' on a turn of the mouse wheel and leaves the turn unhandled, so its ScrollViewer acts on it as well; and a turn over the scroll bars, or below its content, moves the offset and never comes here. Take the turn on the ScrollViewer instead, with AddHandler(PointerWheelChangedEvent, handler, RoutingStrategies.Tunnel), and mark it handled.",
        Catalog.Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "A type that implements ILogicalScrollable is scrolled by the ScrollViewer around it, whose scroll bars are beside the type and not in it. A wheel turn over a bar therefore never reaches the type's OnPointerWheelChanged, nor any handler on the type itself, tunnelling or not, while the presenter still moves the offset. A type that notes the turn there, to tell a notch from a drag of the bar when the offset changes, takes such a notch for a drag. A handler added to the ScrollViewer with RoutingStrategies.Tunnel hears every turn, and marking the turn handled keeps the presenter from acting on it as well.",
        helpLinkUri: Catalog.HelpLink(Id));

    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Rule);

    /// <inheritdoc />
    protected override Scope? EnterScope(Compilation compilation, AnalyzerOptions options, CancellationToken cancellationToken) =>
        compilation.GetTypeByMetadataName("Avalonia.Controls.Primitives.ILogicalScrollable") is { } scrollable
        && compilation.GetTypeByMetadataName("Avalonia.Input.InputElement") is { } element
        && compilation.GetTypeByMetadataName("Avalonia.Input.PointerWheelEventArgs") is { } turn
            ? new Scope(scrollable, element, turn)
            : null;

    /// <inheritdoc />
    protected override void Register(CompilationStartAnalysisContext context, Scope scope) =>
        context.RegisterSymbolStartAction(typeContext =>
        {
            var type = (INamedTypeSymbol)typeContext.Symbol;
            if (type.TypeKind != TypeKind.Class || !type.AllInterfaces.Contains(scope.Scrollable, SymbolEqualityComparer.Default))
            {
                return;
            }

            var heard = new ConcurrentBag<(Location Location, ISymbol Handler)>();
            var bodies = new ConcurrentDictionary<ISymbol, Body>(SymbolEqualityComparer.Default);
            Body BodyOf(OperationAnalysisContext operation) =>
                bodies.GetOrAdd(Holder(operation.Operation, operation.ContainingSymbol), _ => new Body());

            typeContext.RegisterOperationAction(operation =>
            {
                var assignment = (IEventAssignmentOperation)operation.Operation;
                if (assignment.Adds
                    && assignment.EventReference is IEventReferenceOperation { Event: { Name: "PointerWheelChanged" } wheel } reference
                    && SymbolEqualityComparer.Default.Equals(wheel.ContainingType, scope.Element)
                    && IsItself(reference.Instance)
                    && HandlerIn(assignment.HandlerValue) is { } handler)
                {
                    heard.Add((assignment.Syntax.GetLocation(), handler));
                }
            }, OperationKind.EventAssignment);
            typeContext.RegisterOperationAction(operation =>
            {
                var call = (IInvocationOperation)operation.Operation;
                if (HearsOnItself(call, type, scope))
                {
                    foreach (IArgumentOperation argument in call.Arguments)
                    {
                        if (HandlerIn(argument.Value) is { } handler)
                        {
                            heard.Add((call.Syntax.GetLocation(), handler));
                        }
                    }
                }

                ReadCall(call, type, scope, BodyOf(operation));
            }, OperationKind.Invocation);
            typeContext.RegisterOperationAction(operation =>
            {
                (IOperation target, IOperation? value) = operation.Operation switch
                {
                    IAssignmentOperation assignment => (assignment.Target, assignment.Value),
                    IIncrementOrDecrementOperation step => (step.Target, null),
                    _ => (operation.Operation, null),
                };
                ReadWrite(target, value, type, scope, BodyOf(operation));
            }, OperationKind.SimpleAssignment, OperationKind.CompoundAssignment, OperationKind.CoalesceAssignment, OperationKind.Increment, OperationKind.Decrement);

            typeContext.RegisterSymbolEndAction(end =>
            {
                foreach (ISymbol member in type.GetMembers("OnPointerWheelChanged"))
                {
                    if (member is IMethodSymbol { IsOverride: true } method && Declares(method, scope.Element))
                    {
                        heard.Add((method.Locations[0], method));
                    }
                }

                bool? cured = null;
                foreach ((Location location, ISymbol handler) in heard)
                {
                    if (NoteLeftBy(handler, bodies) is { } note && !(cured ??= IsCured(type, end.CancellationToken)))
                    {
                        end.ReportDiagnostic(Diagnostic.Create(Rule, location, type.Name, note));
                    }
                }
            });
        }, SymbolKind.NamedType);

    /// <summary>The innermost lambda or local function <paramref name="operation"/> is in, else the member.</summary>
    private static ISymbol Holder(IOperation operation, ISymbol member)
    {
        for (IOperation? current = operation.Parent; current is not null; current = current.Parent)
        {
            switch (current)
            {
                case IAnonymousFunctionOperation lambda:
                    return lambda.Symbol;
                case ILocalFunctionOperation local:
                    return local.Symbol;
            }
        }

        return member;
    }

    /// <summary>The method or lambda a delegate is made from, or null where the source does not show it here.</summary>
    private static ISymbol? HandlerIn(IOperation? value)
    {
        value = Unconverted(value);
        if (value is IDelegateCreationOperation made)
        {
            value = Unconverted(made.Target);
        }

        return value switch
        {
            IAnonymousFunctionOperation lambda => lambda.Symbol,
            IMethodReferenceOperation { Method: { IsVirtual: false, IsAbstract: false, IsOverride: false } method } => method.OriginalDefinition,
            _ => null,
        };
    }

    /// <summary>Reads what a call does with the turn: hands it to a method of the type's own, or to code not read.</summary>
    private static void ReadCall(IInvocationOperation call, INamedTypeSymbol type, Scope scope, Body body)
    {
        bool whole = false;
        bool part = false;
        foreach (IArgumentOperation argument in call.Arguments)
        {
            IOperation? value = Unconverted(argument.Value);
            whole |= IsTheTurn(value, scope);
            foreach (IOperation inside in argument.Value.DescendantsAndSelf())
            {
                part |= IsTheTurn(inside, scope);
            }
        }

        if (!part)
        {
            return;
        }

        IMethodSymbol method = call.TargetMethod.OriginalDefinition;
        if (method.Name == "OnPointerWheelChanged" && SymbolEqualityComparer.Default.Equals(method.ContainingType, scope.Element))
        {
            // The framework's own, which does nothing.
            return;
        }

        bool own = method.MethodKind == MethodKind.LocalFunction
            || (SymbolEqualityComparer.Default.Equals(method.ContainingType, type.OriginalDefinition) && !method.IsVirtual && !method.IsAbstract && !method.IsOverride);
        if (own)
        {
            body.Calls.Add(method);
        }
        else if (whole)
        {
            body.MayHandle = true;
        }
    }

    /// <summary>Reads a write: of the turn's <c>Handled</c>, or of the type's own state, but for one that clears it.</summary>
    private static void ReadWrite(IOperation target, IOperation? value, INamedTypeSymbol type, Scope scope, Body body)
    {
        if (target is not IMemberReferenceOperation { Member: IFieldSymbol or IPropertySymbol } reference)
        {
            return;
        }

        if (reference.Member.Name == "Handled" && IsTheTurn(Unconverted(reference.Instance), scope))
        {
            body.MayHandle |= !IsCleared(value);
            return;
        }

        if (!IsCleared(value) && (IsItself(reference.Instance) || IsParameterOf(reference.Instance, type)))
        {
            body.Notes.Add(reference.Member.Name);
        }
    }

    /// <summary>Whether a value written is null, a default or <see langword="false"/>, which clears a note and makes none.</summary>
    private static bool IsCleared(IOperation? value)
    {
        value = Unconverted(value);
        return value is IDefaultValueOperation || value is { ConstantValue: { HasValue: true, Value: null or false } };
    }

    /// <summary>Whether a value is the event's arguments, whatever the parameter or local that holds them is called.</summary>
    private static bool IsTheTurn(IOperation? value, Scope scope)
    {
        if (value is not (IParameterReferenceOperation or ILocalReferenceOperation))
        {
            return false;
        }

        for (ITypeSymbol? current = value.Type; current is not null; current = current.BaseType)
        {
            if (SymbolEqualityComparer.Default.Equals(current, scope.Turn))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsParameterOf(IOperation? value, INamedTypeSymbol type) =>
        Unconverted(value) is IParameterReferenceOperation parameter && SymbolEqualityComparer.Default.Equals(parameter.Type, type);

    /// <summary>
    /// The state a handler, or a method of the type's own it hands the turn to, writes; null where there is none, or
    /// where one of them may mark the turn handled.
    /// </summary>
    private static string? NoteLeftBy(ISymbol handler, ConcurrentDictionary<ISymbol, Body> bodies)
    {
        var seen = new HashSet<ISymbol>(SymbolEqualityComparer.Default) { handler };
        var next = new Queue<ISymbol>(seen);
        string? note = null;
        while (next.Count > 0)
        {
            if (!bodies.TryGetValue(next.Dequeue(), out Body? body))
            {
                continue;
            }

            if (body.MayHandle)
            {
                return null;
            }

            foreach (string name in body.Notes)
            {
                note = note is null || StringComparer.Ordinal.Compare(name, note) < 0 ? name : note;
            }

            foreach (ISymbol called in body.Calls)
            {
                if (seen.Add(called))
                {
                    next.Enqueue(called);
                }
            }
        }

        return note;
    }

    /// <summary>Whether the method the override goes back to is declared by <paramref name="element"/>.</summary>
    private static bool Declares(IMethodSymbol method, INamedTypeSymbol element)
    {
        IMethodSymbol root = method;
        while (root.OverriddenMethod is { } overridden)
        {
            root = overridden;
        }

        return SymbolEqualityComparer.Default.Equals(root.ContainingType, element);
    }

    /// <summary>
    /// Whether a call adds a handler of the wheel to the type itself: <c>AddHandler</c> or
    /// <c>AddDisposableHandler</c> on <c>this</c>, or a class handler for the type.
    /// </summary>
    private static bool HearsOnItself(IInvocationOperation call, INamedTypeSymbol type, Scope scope)
    {
        switch (call.TargetMethod.Name)
        {
            case "AddHandler":
                return IsItself(call.Instance) && Names(call.Arguments, scope);
            case "AddDisposableHandler":
                return call.Arguments.Length > 0 && IsItself(call.Arguments[0].Value) && Names(call.Arguments, scope);
            case "AddClassHandler":
                return call.TargetMethod.TypeArguments.Length > 0
                    && SymbolEqualityComparer.Default.Equals(call.TargetMethod.TypeArguments[0], type)
                    && (IsTheWheel(call.Instance, scope) || Names(call.Arguments, scope));
            default:
                return false;
        }
    }

    private static bool Names(ImmutableArray<IArgumentOperation> arguments, Scope scope)
    {
        foreach (IArgumentOperation argument in arguments)
        {
            if (IsTheWheel(argument.Value, scope))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsTheWheel(IOperation? value, Scope scope) =>
        Unconverted(value) is IFieldReferenceOperation { Field: { Name: RoutedEvent } field }
        && SymbolEqualityComparer.Default.Equals(field.ContainingType, scope.Element);

    private static bool IsItself(IOperation? value) =>
        Unconverted(value) is IInstanceReferenceOperation { ReferenceKind: InstanceReferenceKind.ContainingTypeInstance };

    private static IOperation? Unconverted(IOperation? value)
    {
        while (value is IConversionOperation conversion)
        {
            value = conversion.Operand;
        }

        return value;
    }

    /// <summary>
    /// Whether the type, or a base type the compilation declares, adds a tunnelling handler of the wheel to something
    /// other than itself.
    /// </summary>
    private static bool IsCured(INamedTypeSymbol type, CancellationToken cancellationToken)
    {
        for (INamedTypeSymbol? current = type; current is not null; current = current.BaseType)
        {
            foreach (SyntaxReference declaration in current.DeclaringSyntaxReferences)
            {
                foreach (SyntaxNode node in declaration.GetSyntax(cancellationToken).DescendantNodes())
                {
                    if (node is InvocationExpressionSyntax call && TunnelsElsewhere(call, current.Name))
                    {
                        return true;
                    }
                }
            }
        }

        return false;
    }

    private static bool TunnelsElsewhere(InvocationExpressionSyntax call, string type)
    {
        SimpleNameSyntax? name;
        switch (call.Expression)
        {
            case MemberAccessExpressionSyntax { Expression: not (ThisExpressionSyntax or BaseExpressionSyntax) } access:
                name = access.Name;
                break;
            case MemberBindingExpressionSyntax binding:
                name = binding.Name;
                break;
            default:
                return false;
        }

        // A class handler for the type itself hears what the type hears, whatever its route.
        bool forItself = name is GenericNameSyntax { Identifier.ValueText: "AddClassHandler" } generic
            && generic.TypeArgumentList.Arguments[0] is SimpleNameSyntax argument
            && argument.Identifier.ValueText == type;

        return !forItself
            && name.Identifier.ValueText.StartsWith("Add", StringComparison.Ordinal)
            && Mentions(call, RoutedEvent)
            && Mentions(call.ArgumentList, "Tunnel");
    }

    private static bool Mentions(SyntaxNode node, string name)
    {
        foreach (SyntaxNode descendant in node.DescendantNodes())
        {
            if (descendant is IdentifierNameSyntax identifier && identifier.Identifier.ValueText == name)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The symbols the rule compares against, resolved once per compilation.</summary>
    internal sealed class Scope
    {
        public Scope(INamedTypeSymbol scrollable, INamedTypeSymbol element, INamedTypeSymbol turn)
        {
            Scrollable = scrollable;
            Element = element;
            Turn = turn;
        }

        /// <summary><c>Avalonia.Controls.Primitives.ILogicalScrollable</c>.</summary>
        public INamedTypeSymbol Scrollable { get; }

        /// <summary><c>Avalonia.Input.InputElement</c>, which declares the wheel's event and its override.</summary>
        public INamedTypeSymbol Element { get; }

        /// <summary><c>Avalonia.Input.PointerWheelEventArgs</c>.</summary>
        public INamedTypeSymbol Turn { get; }
    }

    /// <summary>What one method or lambda of the type does with a turn of the wheel.</summary>
    private sealed class Body
    {
        /// <summary>The type's own state it writes, by name.</summary>
        public ConcurrentBag<string> Notes { get; } = new();

        /// <summary>The type's own methods it hands the turn, or a part of it, to.</summary>
        public ConcurrentBag<ISymbol> Calls { get; } = new();

        /// <summary>Whether it marks the turn handled, or hands it to code that may.</summary>
        public volatile bool MayHandle;
    }
}
