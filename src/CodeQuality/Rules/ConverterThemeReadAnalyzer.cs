using System.Collections.Concurrent;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace Bennewitz.Ninja.CodeQuality.Rules;

/// <summary>
/// BNCQ3006: a converter reads the application's theme.
/// </summary>
/// <remarks>
/// <para>
/// ⭐ <b>Off the UI thread, the application's theme variant throws.</b> Measured on Avalonia 12.1.3, twice in each of
/// two set-ups, the main thread set up headless and a headless test session: read through
/// <c>Application.Current</c> from a pool thread, <c>ActualThemeVariant</c> and <c>RequestedThemeVariant</c> threw
/// <c>InvalidOperationException</c> from the thread check, and <c>Resources</c>, <c>Styles</c>,
/// <c>TryGetResource</c>, <c>FindResource</c> and <c>TryFindResource</c> read on any thread. A binding calls a
/// converter on the UI thread, so a running application never shows it; a test that calls the converter itself,
/// outside a dispatch, does, and under headless <c>PerAssembly</c> isolation, where every test sees an
/// application, the converter's own null check no longer keeps it away.
/// </para>
/// <para>
/// ⚠ <b>What it reads</b>: in a type that implements <c>IValueConverter</c> or <c>IMultiValueConverter</c>, the
/// <c>Convert</c> or <c>ConvertBack</c> that reads either member on the application, in its own body, or in a
/// method the compilation declares that it calls and that reads <c>Application.Current</c> itself, a property's
/// getter included. From there it follows the application wherever it is handed on, as an argument to a method the
/// compilation declares, at any depth. A call through a virtual or interface method or a delegate, whose target the
/// code does not name, is not followed. The finding is on the method, and names where the member is read.
/// </para>
/// <para>
/// ⛔ <b>Inert where <c>Avalonia.Base</c> is not referenced</b>, directly or through another package or project, or
/// where the compilation cannot name <c>Avalonia.Application</c>.
/// </para>
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
internal sealed class ConverterThemeReadAnalyzer : ScopedAnalyzer<ConverterThemeReadAnalyzer.Scope>
{
    /// <summary>The rule's ID. Public API: a consumer's suppressions name it.</summary>
    public const string Id = "BNCQ3006";

    /// <summary>The origin of a value that holds <c>Application.Current</c> read in the same body; a parameter's is its ordinal.</summary>
    private const int FromCurrent = -1;

    private static readonly ImmutableHashSet<string> ThemeMembers = ImmutableHashSet.Create(new[] { "ActualThemeVariant", "RequestedThemeVariant" });

    private static readonly DiagnosticDescriptor Rule = new(
        Id,
        title: "A converter reads the application's theme",
        messageFormat: "{0} reads Application.{1}{2}, which throws off the UI thread, so the converter fails wherever it is called outside a binding, as a test that calls it does. Take the theme from the binding, as a MultiBinding value or a converter parameter, or resolve the brush in the view.",
        Catalog.Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "Application.ActualThemeVariant and RequestedThemeVariant are Avalonia properties whose getters check the thread, and throw InvalidOperationException off the UI thread. A binding calls its converter on the UI thread, so a running application never shows it, but a test that calls the converter outside a dispatch does, and under headless PerAssembly isolation, where every test sees an application, a converter's own null check on Application.Current no longer keeps it away. Take the theme from the binding, as a MultiBinding value or a converter parameter, or resolve the brush in the view.",
        helpLinkUri: Catalog.HelpLink(Id),
        customTags: WellKnownDiagnosticTags.CompilationEnd);

    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Rule);

    /// <inheritdoc />
    protected override Scope? EnterScope(Compilation compilation, AnalyzerOptions options, CancellationToken cancellationToken)
    {
        IPropertySymbol? current = ApplicationValues.Current(compilation);
        INamedTypeSymbol?[] converters =
        [
            compilation.GetTypeByMetadataName("Avalonia.Data.Converters.IValueConverter"),
            compilation.GetTypeByMetadataName("Avalonia.Data.Converters.IMultiValueConverter"),
        ];
        ImmutableArray<INamedTypeSymbol> found = [.. converters.OfType<INamedTypeSymbol>()];
        return current is null || found.IsEmpty ? null : new Scope(current, found);
    }

    /// <inheritdoc />
    protected override void Register(CompilationStartAnalysisContext context, Scope scope)
    {
        var converters = new ConcurrentBag<INamedTypeSymbol>();
        var bodies = new ConcurrentDictionary<IMethodSymbol, Body>(SymbolEqualityComparer.Default);

        context.RegisterSymbolAction(symbolContext =>
        {
            var type = (INamedTypeSymbol)symbolContext.Symbol;
            if (type.TypeKind == TypeKind.Class && scope.Converters.Any(contract => type.AllInterfaces.Contains(contract, SymbolEqualityComparer.Default)))
            {
                converters.Add(type);
            }
        }, SymbolKind.NamedType);

        context.RegisterOperationBlockAction(blockContext =>
        {
            if (blockContext.OwningSymbol is IMethodSymbol method)
            {
                bodies[method.OriginalDefinition] = Read(blockContext.OperationBlocks, method, scope);
            }
        });

        context.RegisterCompilationEndAction(end => Judge(end, scope, converters, bodies));
    }

    private static void Judge(CompilationAnalysisContext end, Scope scope, ConcurrentBag<INamedTypeSymbol> converters, ConcurrentDictionary<IMethodSymbol, Body> bodies)
    {
        foreach (INamedTypeSymbol type in converters)
        {
            foreach (IMethodSymbol contractMethod in scope.Converters.SelectMany(contract => contract.GetMembers().OfType<IMethodSymbol>()))
            {
                if (type.FindImplementationForInterfaceMember(contractMethod) is not IMethodSymbol method
                    || !SymbolEqualityComparer.Default.Equals(method.ContainingType, type)
                    || !bodies.TryGetValue(method.OriginalDefinition, out Body? body)
                    || method.Locations.FirstOrDefault(location => location.IsInSource) is not { } location)
                {
                    continue;
                }

                if (Find(method, body, bodies) is { } read)
                {
                    string where = SymbolEqualityComparer.Default.Equals(read.In, method) ? string.Empty : $" in {read.In.ContainingType.Name}.{read.In.Name}";
                    end.ReportDiagnostic(Diagnostic.Create(Rule, location, $"{type.Name}.{method.Name}", read.Member, where));
                }
            }
        }
    }

    /// <summary>
    /// The first theme read the method reaches: in its own body, in a method it calls that reads
    /// <c>Application.Current</c> itself, or wherever either hands the application on.
    /// </summary>
    private static ThemeRead? Find(IMethodSymbol method, Body body, ConcurrentDictionary<IMethodSymbol, Body> bodies)
    {
        var visited = new HashSet<(IMethodSymbol, int)>();
        if (Follow(method, body, FromCurrent, bodies, visited) is { } own)
        {
            return own;
        }

        foreach (IMethodSymbol callee in body.Calls)
        {
            if (bodies.TryGetValue(callee, out Body? helper) && Follow(callee, helper, FromCurrent, bodies, visited) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    /// <summary>The first theme read on the value of <paramref name="origin"/> in <paramref name="method"/>, or wherever it hands that value on.</summary>
    private static ThemeRead? Follow(IMethodSymbol method, Body body, int origin, ConcurrentDictionary<IMethodSymbol, Body> bodies, HashSet<(IMethodSymbol, int)> visited)
    {
        if (!visited.Add((method, origin)))
        {
            return null;
        }

        foreach ((int from, string member) in body.Reads)
        {
            if (from == origin)
            {
                return new ThemeRead(method, member);
            }
        }

        foreach ((int from, IMethodSymbol target, int parameter) in body.Handoffs)
        {
            if (from == origin && bodies.TryGetValue(target, out Body? next) && Follow(target, next, parameter, bodies, visited) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    /// <summary>What one body does with the application: the theme members it reads, the calls it hands the application to, and the methods it calls.</summary>
    private static Body Read(ImmutableArray<IOperation> blocks, IMethodSymbol method, Scope scope)
    {
        var body = new Body();
        List<IOperation> operations = [.. blocks.SelectMany(block => block.DescendantsAndSelf())];
        Dictionary<ILocalSymbol, int> locals = Locals(operations, method, scope);

        foreach (IOperation operation in operations)
        {
            switch (operation)
            {
                case IPropertyReferenceOperation { Instance: { } instance } property when ThemeMembers.Contains(property.Property.Name)
                    && Origin(instance, method, locals, scope) is { } from:
                    body.Reads.Add((from, property.Property.Name));
                    break;
                case IInvocationOperation call when Followable(call.TargetMethod):
                    body.Calls.Add(call.TargetMethod.OriginalDefinition);
                    foreach (IArgumentOperation argument in call.Arguments)
                    {
                        if (argument.Parameter is { } parameter && Origin(argument.Value, method, locals, scope) is { } handed)
                        {
                            body.Handoffs.Add((handed, call.TargetMethod.OriginalDefinition, parameter.Ordinal));
                        }
                    }

                    break;
                case IPropertyReferenceOperation { Property.GetMethod: { } getter } when Followable(getter):
                    body.Calls.Add(getter.OriginalDefinition);
                    break;
            }
        }

        return body;
    }

    /// <summary>The locals and pattern variables the body sets from the application, each with where its value came from.</summary>
    private static Dictionary<ILocalSymbol, int> Locals(List<IOperation> operations, IMethodSymbol method, Scope scope)
    {
        var locals = new Dictionary<ILocalSymbol, int>(SymbolEqualityComparer.Default);
        bool grew = true;
        while (grew)
        {
            grew = false;
            foreach (IOperation operation in operations)
            {
                ILocalSymbol? local = null;
                IOperation? value = null;
                switch (operation)
                {
                    case IVariableDeclaratorOperation { Initializer.Value: { } initial } declarator:
                        (local, value) = (declarator.Symbol, initial);
                        break;
                    case ISimpleAssignmentOperation { Target: ILocalReferenceOperation target } assignment:
                        (local, value) = (target.Local, assignment.Value);
                        break;
                    case IRecursivePatternOperation { DeclaredSymbol: ILocalSymbol declared } recursive:
                        (local, value) = (declared, Subject(recursive));
                        break;
                    case IDeclarationPatternOperation { DeclaredSymbol: ILocalSymbol declared } declaration:
                        (local, value) = (declared, Subject(declaration));
                        break;
                }

                if (local is not null && value is not null && !locals.ContainsKey(local) && Origin(value, method, locals, scope) is { } from)
                {
                    locals[local] = from;
                    grew = true;
                }
            }
        }

        return locals;
    }

    /// <summary>The value a pattern is matched against.</summary>
    private static IOperation? Subject(IPatternOperation pattern)
    {
        IOperation? parent = pattern.Parent;
        while (parent is IPatternOperation)
        {
            parent = parent.Parent;
        }

        return parent is IIsPatternOperation isPattern ? isPattern.Value : null;
    }

    /// <summary>Where a value that holds the application came from, or null where it holds none.</summary>
    private static int? Origin(IOperation value, IMethodSymbol method, Dictionary<ILocalSymbol, int> locals, Scope scope)
    {
        IOperation held = ApplicationValues.Receiver(value);
        return held switch
        {
            _ when ApplicationValues.IsCurrent(held, scope.Current) => FromCurrent,
            ILocalReferenceOperation local when locals.TryGetValue(local.Local, out int from) => from,
            IParameterReferenceOperation parameter when SymbolEqualityComparer.Default.Equals(parameter.Parameter.ContainingSymbol, method) => parameter.Parameter.Ordinal,
            ICoalesceOperation coalesce => Origin(coalesce.Value, method, locals, scope),
            _ => null,
        };
    }

    /// <summary>A call whose target the code names: not virtual, abstract or an interface's, and declared in this compilation.</summary>
    private static bool Followable(IMethodSymbol method) =>
        !method.IsVirtual && !method.IsAbstract && !method.IsOverride
        && method.ContainingType?.TypeKind != TypeKind.Interface
        && method.Locations.Any(location => location.IsInSource);

    /// <summary>A theme member read, and the method that reads it.</summary>
    private sealed class ThemeRead
    {
        public ThemeRead(IMethodSymbol @in, string member)
        {
            In = @in;
            Member = member;
        }

        /// <summary>The method whose body reads the member.</summary>
        public IMethodSymbol In { get; }

        /// <summary><c>ActualThemeVariant</c> or <c>RequestedThemeVariant</c>.</summary>
        public string Member { get; }
    }

    /// <summary>What one body does with the application.</summary>
    private sealed class Body
    {
        /// <summary>Each theme member read on a value that holds the application, with where that value came from.</summary>
        public List<(int From, string Member)> Reads { get; } = [];

        /// <summary>Each call that hands the application on, with where it came from and the parameter that takes it.</summary>
        public List<(int From, IMethodSymbol Target, int Parameter)> Handoffs { get; } = [];

        /// <summary>The methods the body calls that the code names, property getters included.</summary>
        public List<IMethodSymbol> Calls { get; } = [];
    }

    /// <summary>The symbols the rule compares against, resolved once per compilation.</summary>
    internal sealed class Scope
    {
        public Scope(IPropertySymbol current, ImmutableArray<INamedTypeSymbol> converters)
        {
            Current = current;
            Converters = converters;
        }

        /// <summary><c>Avalonia.Application.Current</c>.</summary>
        public IPropertySymbol Current { get; }

        /// <summary><c>IValueConverter</c> and <c>IMultiValueConverter</c>, as far as the compilation can name them.</summary>
        public ImmutableArray<INamedTypeSymbol> Converters { get; }
    }
}
