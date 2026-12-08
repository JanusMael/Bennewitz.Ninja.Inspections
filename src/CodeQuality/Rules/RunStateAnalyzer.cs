using System.Collections.Concurrent;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace Bennewitz.Ninja.CodeQuality.Rules;

/// <summary>
/// BNCQ1013: a console app's run leaves state in the process, by plans/00017. A run that tests call case after case in
/// one process reads the console <c>Main</c> hands it, logs through a log it creates, and keeps nothing in a static
/// field that the next run would see.
/// </summary>
/// <remarks>
/// <para>
/// ⭐ <b>Three things the process has and a run must not touch.</b> A member of <c>System.Console</c> used outside
/// <c>Main</c>'s own body, a lambda or a local function declared in it included, since the work it holds runs inside
/// the run; a member of <c>Serilog.Log</c> used anywhere, <c>Main</c> included, since a logger <c>Main</c> sets is one
/// the run may read; and a static field that is not <c>const</c>, not <c>readonly</c> of an immutable type, and not
/// marked <c>Bennewitz.Ninja.SharedAcrossRunsAttribute</c> with a reason. A static auto-property is its backing field,
/// and a field-like event a field of its delegate type that is not <c>readonly</c>.
/// </para>
/// <para>
/// ⚠ <b>A type is immutable only where the rule can see it is.</b> A special type, an enum, a delegate, the named
/// types of plans/00017 decision 7 and those the developer added on 2026-12-08, a <c>Nullable</c>, a value tuple and
/// an immutable or frozen collection of immutable types, and a sealed class or a struct the compilation declares whose
/// instance fields are all immutable, read recursively. A type from another assembly shows the compiler its public
/// members only, so anything else is mutable, and is marked where runs share it by design. A <c>readonly</c> lock,
/// a <c>System.Threading.Lock</c> or an <c>object</c> made by <c>new object()</c> or <c>new()</c>, is immutable, by
/// the developer's decision of 2026-12-08.
/// </para>
/// <para>
/// ⛔ <b>A field-like event's backing field is not among its type's members</b>, as an auto-property's is, so its
/// <c>field:</c> mark is read from its declaration. Measured in plans/00017's step 2.
/// </para>
/// <para>
/// ⛔ <b>Inert unless the compilation can name <c>Bennewitz.Ninja.AppServices.EntryPoint.AppMain</c>, and in a test
/// project</b>, one that references a framework <see cref="TestFrameworks"/> names. Findings are kept as the
/// compilation is read and reported at its end, only where it calls <c>AppMain.RunConsoleAsync</c>: an app that
/// references <c>AppMain</c> for another entry point is not a console run. A file a tool wrote, by its name or its
/// header, is read for that call and never reported.
/// </para>
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
internal sealed class RunStateAnalyzer : ScopedAnalyzer<RunStateAnalyzer.Scope>
{
    /// <summary>The rule's ID. Public API: a consumer's suppressions name it.</summary>
    public const string Id = "BNCQ1013";

    /// <summary>The mark's full name, matched by name since every app declares its own.</summary>
    internal const string MarkName = "Bennewitz.Ninja.SharedAcrossRunsAttribute";

    private const string AppMainName = "Bennewitz.Ninja.AppServices.EntryPoint.AppMain";

    private const string Fix = "make it const, or readonly of an immutable type, or, where runs share it by design, mark the field [SharedAcrossRuns(\"why\")]";

    /// <summary>The types plans/00017 decision 7 names, with those the developer added on 2026-12-08 and <c>Lock</c>.</summary>
    private static readonly ImmutableHashSet<string> Named = ImmutableHashSet.CreateRange(StringComparer.Ordinal, new[]
    {
        "System.TimeSpan", "System.DateTimeOffset", "System.DateOnly", "System.TimeOnly", "System.Guid", "System.Uri",
        "System.Version", "System.Type", "System.Text.RegularExpressions.Regex", "System.Text.CompositeFormat",
        "System.StringComparer", "System.Text.Rune", "System.Xml.Linq.XName", "System.Xml.Linq.XNamespace",
        "System.ComponentModel.PropertyChangedEventArgs", "System.ComponentModel.PropertyChangingEventArgs",
        "System.Threading.Lock",
    });

    private static readonly DiagnosticDescriptor Rule = new(
        Id,
        title: "A console app's run leaves state in the process",
        messageFormat: "{0}",
        Catalog.Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "A console app built on AppMain.RunConsoleAsync is run by its tests case after case in one process, so nothing a run sets may outlive it. A run reads and writes only the streams Main hands it, never System.Console; creates its log and hands it on as an ILogger, never through Serilog.Log; and keeps no state in a static field, which holds a constant, an immutable value, or what runs share by design, marked [SharedAcrossRuns(\"why\")].",
        helpLinkUri: Catalog.HelpLink(Id),
        customTags: WellKnownDiagnosticTags.CompilationEnd);

    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Rule);

    /// <summary>
    /// Generated code is read, so that a call to <c>RunConsoleAsync</c> it makes counts, and nothing is reported in a
    /// file a tool wrote, by its name or its header.
    /// </summary>
    protected override GeneratedCodeAnalysisFlags GeneratedCode => GeneratedCodeAnalysisFlags.Analyze | GeneratedCodeAnalysisFlags.ReportDiagnostics;

    /// <inheritdoc />
    protected override Scope? EnterScope(Compilation compilation, AnalyzerOptions options, CancellationToken cancellationToken)
    {
        foreach (AssemblyIdentity identity in compilation.ReferencedAssemblyNames)
        {
            if (TestFrameworks.Is(identity))
            {
                return null;
            }
        }

        INamedTypeSymbol? appMain = compilation.GetTypeByMetadataName(AppMainName);
        return appMain is null
            ? null
            : new Scope(compilation.Assembly, appMain, compilation.GetTypeByMetadataName("System.Console"), compilation.GetTypeByMetadataName("Serilog.Log"));
    }

    /// <inheritdoc />
    protected override void Register(CompilationStartAnalysisContext context, Scope scope)
    {
        var found = new ConcurrentBag<Found>();
        var consoleUses = new ConcurrentBag<ConsoleUse>();
        int runs = 0;

        context.RegisterOperationAction(
            operationContext =>
            {
                if (Use(operationContext.Operation, scope) is not { } use || InNameOf(operationContext.Operation))
                {
                    return;
                }

                if (use.Kind == UseKind.Run)
                {
                    Interlocked.Increment(ref runs);
                }
                else if (use.Kind == UseKind.Console)
                {
                    consoleUses.Add(new ConsoleUse(use, operationContext.ContainingSymbol, InNestedFunction(operationContext.Operation, operationContext.ContainingSymbol)));
                }
                else
                {
                    found.Add(new Found(use.Location, $"Log.{use.Member.Name} reaches Serilog's static logger, which the process shares, so a logger one run sets is the one the next run writes through. Create the log in the run and hand it on as an ILogger."));
                }
            },
            OperationKind.Invocation,
            OperationKind.MethodReference,
            OperationKind.PropertyReference,
            OperationKind.EventReference);

        context.RegisterSymbolAction(symbolContext => Statics((INamedTypeSymbol)symbolContext.Symbol, scope, found, symbolContext.CancellationToken), SymbolKind.NamedType);
        context.RegisterSyntaxNodeAction(syntaxContext => Events(syntaxContext, scope, found), SyntaxKind.EventFieldDeclaration);

        context.RegisterCompilationEndAction(end =>
        {
            if (Volatile.Read(ref runs) == 0)
            {
                return;
            }

            IMethodSymbol? main = end.Compilation.GetEntryPoint(end.CancellationToken);
            foreach (ConsoleUse use in consoleUses)
            {
                if (use.Nested || main is null || !SymbolEqualityComparer.Default.Equals(use.Owner, main))
                {
                    found.Add(new Found(use.Use.Location, $"Console.{use.Use.Member.Name} reaches the process's console from inside the run, so a test that hands the run its own streams still meets the test host's. Read and write only the streams Main hands the run."));
                }
            }

            var generated = new Dictionary<SyntaxTree, bool>();
            foreach (Found finding in found)
            {
                if (finding.Location.SourceTree is not { } tree)
                {
                    continue;
                }

                if (!generated.TryGetValue(tree, out bool written))
                {
                    generated[tree] = written = GeneratedFiles.Is(tree, end.CancellationToken);
                }

                if (!written)
                {
                    end.ReportDiagnostic(Diagnostic.Create(Rule, finding.Location, finding.Message));
                }
            }
        });
    }

    /// <summary>The use of <c>RunConsoleAsync</c>, <c>Console</c> or <c>Serilog.Log</c> that <paramref name="operation"/> makes, or null.</summary>
    private static MemberUse? Use(IOperation operation, Scope scope)
    {
        ISymbol? member = operation switch
        {
            IInvocationOperation call => call.TargetMethod,
            IMethodReferenceOperation reference => reference.Method,
            IPropertyReferenceOperation property => property.Property,
            IEventReferenceOperation @event => @event.Event,
            _ => null,
        };
        INamedTypeSymbol? type = member?.ContainingType?.OriginalDefinition;
        if (member is null || type is null)
        {
            return null;
        }

        Location location = operation.Syntax.GetLocation();
        if (SymbolEqualityComparer.Default.Equals(type, scope.AppMain))
        {
            return member.Name == "RunConsoleAsync" ? new MemberUse(UseKind.Run, member, location) : null;
        }

        if (scope.Console is not null && SymbolEqualityComparer.Default.Equals(type, scope.Console))
        {
            return new MemberUse(UseKind.Console, member, location);
        }

        return scope.Log is not null && SymbolEqualityComparer.Default.Equals(type, scope.Log)
            ? new MemberUse(UseKind.Log, member, location)
            : null;
    }

    private static bool InNameOf(IOperation operation)
    {
        for (IOperation? parent = operation.Parent; parent is not null; parent = parent.Parent)
        {
            if (parent is INameOfOperation)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Whether <paramref name="operation"/> sits in a lambda or a local function, whose work runs inside the run.</summary>
    private static bool InNestedFunction(IOperation operation, ISymbol owner)
    {
        if (owner is IMethodSymbol { MethodKind: MethodKind.LocalFunction or MethodKind.AnonymousFunction })
        {
            return true;
        }

        for (IOperation? parent = operation.Parent; parent is not null; parent = parent.Parent)
        {
            if (parent is IAnonymousFunctionOperation or ILocalFunctionOperation)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Every static field <paramref name="type"/> declares, a static auto-property's backing field among them.</summary>
    private static void Statics(INamedTypeSymbol type, Scope scope, ConcurrentBag<Found> found, CancellationToken cancellationToken)
    {
        foreach (ISymbol member in type.GetMembers())
        {
            if (member is not IFieldSymbol { IsStatic: true, IsConst: false } field)
            {
                continue;
            }

            ISymbol shown;
            string kind;
            if (field.IsImplicitlyDeclared)
            {
                if (field.AssociatedSymbol is not IPropertySymbol property)
                {
                    continue;
                }

                shown = property;
                kind = "auto-property";
            }
            else
            {
                shown = field;
                kind = "field";
            }

            string? why = Mark(field.GetAttributes()) switch
            {
                { } reason when reason.Length > 0 => null,
                { } => "its SharedAcrossRuns mark gives no reason",
                null when !field.IsReadOnly => "it is not readonly",
                null => IsLock(field, cancellationToken) ? null : MutableBecause(field.Type, scope, new HashSet<ITypeSymbol>(SymbolEqualityComparer.Default)),
            };

            if (why is not null)
            {
                found.Add(new Found(shown.Locations.FirstOrDefault() ?? Location.None, Message(shown, kind, why)));
            }
        }
    }

    /// <summary>A static field-like event: a field of its delegate type that is not readonly, marked only through <c>field:</c>.</summary>
    private static void Events(SyntaxNodeAnalysisContext context, Scope scope, ConcurrentBag<Found> found)
    {
        var declaration = (EventFieldDeclarationSyntax)context.Node;
        if (!declaration.Modifiers.Any(SyntaxKind.StaticKeyword))
        {
            return;
        }

        string? reason = null;
        bool marked = false;
        foreach (AttributeListSyntax list in declaration.AttributeLists)
        {
            if (list.Target?.Identifier.IsKind(SyntaxKind.FieldKeyword) != true)
            {
                continue;
            }

            foreach (AttributeSyntax attribute in list.Attributes)
            {
                if (context.SemanticModel.GetSymbolInfo(attribute, context.CancellationToken).Symbol is IMethodSymbol { ContainingType: { } markType } && IsMark(markType))
                {
                    marked = true;
                    reason = attribute.ArgumentList?.Arguments.FirstOrDefault() is { } argument
                        && context.SemanticModel.GetConstantValue(argument.Expression, context.CancellationToken) is { HasValue: true, Value: string text }
                        ? text.Trim()
                        : null;
                }
            }
        }

        if (marked && reason is { Length: > 0 })
        {
            return;
        }

        foreach (VariableDeclaratorSyntax variable in declaration.Declaration.Variables)
        {
            if (context.SemanticModel.GetDeclaredSymbol(variable, context.CancellationToken) is IEventSymbol @event)
            {
                found.Add(new Found(variable.Identifier.GetLocation(), Message(@event, "event", marked ? "its SharedAcrossRuns mark gives no reason" : "it is not readonly")));
            }
        }
    }

    private static string Message(ISymbol shown, string kind, string why) =>
        $"{shown.ContainingType.Name}.{shown.Name} is a static {kind}, which every run in the process shares, and {why}. Keep a run's state in the run, or {Fix}{(kind == "field" ? string.Empty : ", written [field: SharedAcrossRuns(\"why\")] on a property or an event")}.";

    /// <summary>The reason a <c>SharedAcrossRuns</c> mark gives, trimmed, empty where it gives none, or null where there is no mark.</summary>
    private static string? Mark(ImmutableArray<AttributeData> attributes)
    {
        foreach (AttributeData data in attributes)
        {
            if (data.AttributeClass is { } type && IsMark(type))
            {
                return data.ConstructorArguments.Length == 1 && data.ConstructorArguments[0].Value is string reason ? reason.Trim() : string.Empty;
            }
        }

        return null;
    }

    private static bool IsMark(INamedTypeSymbol type) =>
        type is { Name: "SharedAcrossRunsAttribute", ContainingType: null }
        && type.ContainingNamespace?.ToDisplayString() == "Bennewitz.Ninja";

    /// <summary>
    /// A readonly <c>object</c> field made by <c>new object()</c> or <c>new()</c>, a lock, which the developer decided on
    /// 2026-12-08 is immutable; a <c>Lock</c> is a named type.
    /// </summary>
    private static bool IsLock(IFieldSymbol field, CancellationToken cancellationToken)
    {
        if (field.Type.SpecialType != SpecialType.System_Object)
        {
            return false;
        }

        foreach (SyntaxReference reference in field.DeclaringSyntaxReferences)
        {
            if (reference.GetSyntax(cancellationToken) is VariableDeclaratorSyntax { Initializer.Value: var value })
            {
                return value switch
                {
                    ObjectCreationExpressionSyntax { Type: PredefinedTypeSyntax predefined, Initializer: null } creation =>
                        predefined.Keyword.IsKind(SyntaxKind.ObjectKeyword) && creation.ArgumentList is not { Arguments.Count: > 0 },
                    ImplicitObjectCreationExpressionSyntax { Initializer: null } implicitCreation => implicitCreation.ArgumentList.Arguments.Count == 0,
                    _ => false,
                };
            }
        }

        return false;
    }

    /// <summary>Why <paramref name="type"/> is not immutable, by plans/00017 decision 7, or null where it is.</summary>
    private static string? MutableBecause(ITypeSymbol type, Scope scope, HashSet<ITypeSymbol> reading)
    {
        switch (type.TypeKind)
        {
            case TypeKind.Enum:
            case TypeKind.Delegate:
                return null;
            case TypeKind.Array:
                return $"it holds {Shown(type)}, an array, whose elements can be set";
            case TypeKind.Interface:
                return $"it holds {Shown(type)}, an interface, which a mutable type may implement";
            case TypeKind.TypeParameter:
                return $"it holds {Shown(type)}, a type parameter, which may be any type";
        }

        switch (type.SpecialType)
        {
            case SpecialType.System_Boolean:
            case SpecialType.System_Char:
            case SpecialType.System_SByte:
            case SpecialType.System_Byte:
            case SpecialType.System_Int16:
            case SpecialType.System_UInt16:
            case SpecialType.System_Int32:
            case SpecialType.System_UInt32:
            case SpecialType.System_Int64:
            case SpecialType.System_UInt64:
            case SpecialType.System_Single:
            case SpecialType.System_Double:
            case SpecialType.System_Decimal:
            case SpecialType.System_String:
            case SpecialType.System_IntPtr:
            case SpecialType.System_UIntPtr:
            case SpecialType.System_DateTime:
                return null;
            case SpecialType.System_Object:
                return "it holds an object, which may be anything";
        }

        if (type is not INamedTypeSymbol named || type.TypeKind == TypeKind.Error)
        {
            return $"it holds {Shown(type)}, which the rule cannot read";
        }

        INamedTypeSymbol definition = named.OriginalDefinition;
        string full = FullName(definition);
        if (Named.Contains(full))
        {
            return null;
        }

        if (definition.SpecialType == SpecialType.System_Nullable_T || named.IsTupleType)
        {
            return Arguments(named, scope, reading);
        }

        string space = definition.ContainingNamespace?.ToDisplayString() ?? string.Empty;
        if (definition.ContainingType is null
            && ((space == "System.Collections.Immutable" && definition.Name.StartsWith("Immutable", StringComparison.Ordinal))
                || (space == "System.Collections.Frozen" && definition.Name is "FrozenSet" or "FrozenDictionary")))
        {
            return Arguments(named, scope, reading);
        }

        if (!SymbolEqualityComparer.Default.Equals(definition.ContainingAssembly, scope.Assembly))
        {
            return $"it holds {Shown(type)}, a type from another assembly, whose private fields the compiler cannot see";
        }

        if (!reading.Add(definition))
        {
            return null;
        }

        try
        {
            if (definition.TypeKind == TypeKind.Struct)
            {
                return InstanceFields(named, requireReadOnly: false, scope, reading);
            }

            if (definition.TypeKind != TypeKind.Class || !definition.IsSealed)
            {
                return $"it holds {Shown(type)}, which is not a sealed class or a struct, so a subclass may add a field";
            }

            for (INamedTypeSymbol? level = named; level is not null && level.SpecialType != SpecialType.System_Object; level = level.BaseType)
            {
                if (!SymbolEqualityComparer.Default.Equals(level.OriginalDefinition.ContainingAssembly, scope.Assembly))
                {
                    return $"it holds {Shown(type)}, which derives from {Shown(level)}, a type from another assembly, whose private fields the compiler cannot see";
                }

                if (InstanceFields(level, requireReadOnly: true, scope, reading) is { } why)
                {
                    return why;
                }
            }

            return null;
        }
        finally
        {
            reading.Remove(definition);
        }
    }

    /// <summary>Why one of <paramref name="type"/>'s own instance fields, auto-properties' included, is not immutable, or null.</summary>
    private static string? InstanceFields(INamedTypeSymbol type, bool requireReadOnly, Scope scope, HashSet<ITypeSymbol> reading)
    {
        foreach (ISymbol member in type.GetMembers())
        {
            if (member is not IFieldSymbol { IsStatic: false, IsConst: false } field)
            {
                continue;
            }

            string name = field.AssociatedSymbol?.Name ?? field.Name;
            if (requireReadOnly && !field.IsReadOnly)
            {
                return $"it holds {Shown(type)}, whose {name} is not readonly";
            }

            if (MutableBecause(field.Type, scope, reading) is not null)
            {
                return $"it holds {Shown(type)}, whose {name} is of {Shown(field.Type)}, which is not immutable";
            }
        }

        return null;
    }

    private static string? Arguments(INamedTypeSymbol type, Scope scope, HashSet<ITypeSymbol> reading)
    {
        foreach (ITypeSymbol argument in type.TypeArguments)
        {
            if (MutableBecause(argument, scope, reading) is not null)
            {
                return $"it holds {Shown(type)}, whose {Shown(argument)} is not immutable";
            }
        }

        return null;
    }

    private static string Shown(ITypeSymbol type) => type.ToDisplayString(SymbolDisplayFormat.CSharpShortErrorMessageFormat);

    private static string FullName(INamedTypeSymbol definition) =>
        definition.ContainingNamespace is { IsGlobalNamespace: false } space ? $"{space.ToDisplayString()}.{definition.MetadataName}" : definition.MetadataName;

    private enum UseKind
    {
        Run,
        Console,
        Log,
    }

    /// <summary>One use of a member the rule reads: its kind, the member and where the use is written.</summary>
    private sealed class MemberUse
    {
        public MemberUse(UseKind kind, ISymbol member, Location location)
        {
            Kind = kind;
            Member = member;
            Location = location;
        }

        public UseKind Kind { get; }

        public ISymbol Member { get; }

        public Location Location { get; }
    }

    /// <summary>A use of <c>Console</c>, decided at the compilation's end, once <c>Main</c> is known.</summary>
    private sealed class ConsoleUse
    {
        public ConsoleUse(MemberUse use, ISymbol owner, bool nested)
        {
            Use = use;
            Owner = owner;
            Nested = nested;
        }

        public MemberUse Use { get; }

        /// <summary>The symbol whose body holds the use.</summary>
        public ISymbol Owner { get; }

        /// <summary>Whether a lambda or a local function holds it.</summary>
        public bool Nested { get; }
    }

    /// <summary>A finding, kept until the compilation's end decides whether it is a console run.</summary>
    private sealed class Found
    {
        public Found(Location location, string message)
        {
            Location = location;
            Message = message;
        }

        public Location Location { get; }

        public string Message { get; }
    }

    /// <summary>The symbols the rule compares against, resolved once per compilation.</summary>
    internal sealed class Scope
    {
        public Scope(IAssemblySymbol assembly, INamedTypeSymbol appMain, INamedTypeSymbol? console, INamedTypeSymbol? log)
        {
            Assembly = assembly;
            AppMain = appMain;
            Console = console;
            Log = log;
        }

        /// <summary>The compilation's own assembly, whose types the rule can read.</summary>
        public IAssemblySymbol Assembly { get; }

        /// <summary><c>Bennewitz.Ninja.AppServices.EntryPoint.AppMain</c>.</summary>
        public INamedTypeSymbol AppMain { get; }

        /// <summary><c>System.Console</c>, where the compilation can name it.</summary>
        public INamedTypeSymbol? Console { get; }

        /// <summary><c>Serilog.Log</c>, where the compilation references Serilog.</summary>
        public INamedTypeSymbol? Log { get; }
    }
}
