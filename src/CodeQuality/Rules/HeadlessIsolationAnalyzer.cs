using System.Collections.Concurrent;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace Bennewitz.Ninja.CodeQuality.Rules;

/// <summary>
/// BNCQ3004: a headless test assembly does not state its isolation, or states <c>PerAssembly</c> with no warm-up.
/// </summary>
/// <remarks>
/// <para>
/// ⭐ <b>The default isolation resets the UI thread at every dispatch, so a thread left running takes it.</b>
/// Read in Avalonia's source at 12.1.3: under <c>PerTest</c>, the default, a session clears the UI thread as each
/// dispatch starts and ends, and the first thread to read <c>Dispatcher.UIThread</c> next owns it. Measured here,
/// 2,000 empty dispatches beside a thread looping <c>CheckAccess()</c>, twice on Windows 11 and under WSL 2:
/// <c>PerTest</c> failed 1,989 to 1,998 in <c>VerifyAccess</c>, <c>PerAssembly</c> with the reader first 2,000, and
/// <c>PerAssembly</c> after one dispatch none. Neither level is right everywhere: <c>PerAssembly</c> gives every
/// test one application, which breaks ordinary tests beside the headless ones. So the rule asks that the choice be
/// written, and that <c>PerAssembly</c> come with the dispatch before any test that makes it safe.
/// </para>
/// <para>
/// ⚠ <b>A headless test assembly</b> is one that declares <c>[assembly: AvaloniaTestApplication]</c>, has a method
/// carrying <c>[AvaloniaFact]</c> or <c>[AvaloniaTheory]</c>, or calls <c>HeadlessUnitTestSession.Dispatch</c>, which
/// is how the family's plain <c>[Fact]</c>s run headless. Without a level stated, the finding is on the
/// <c>AvaloniaTestApplication</c> attribute, or else on the first such test or call.
/// </para>
/// <para>
/// ⚠ <b>A warm-up</b> is an <c>[assembly: AssemblyFixture(typeof(X))]</c> whose type <c>X</c> calls <c>Dispatch</c>
/// in a method or constructor it declares, or in a method the compilation declares that one of them calls: one call
/// deep, and never through a virtual or interface method or a delegate, whose target the code does not name. Under
/// <c>PerAssembly</c> without one, the finding is on the <c>AvaloniaTestIsolation</c> attribute.
/// </para>
/// <para>
/// ⛔ <b>Inert where <c>Avalonia.Headless</c> is not referenced</b>, directly or through another package or
/// project: a compilation that cannot name <c>Avalonia.Headless.HeadlessUnitTestSession</c> registers nothing.
/// </para>
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
internal sealed class HeadlessIsolationAnalyzer : ScopedAnalyzer<HeadlessIsolationAnalyzer.Scope>
{
    /// <summary>The rule's ID. Public API: a consumer's suppressions name it.</summary>
    public const string Id = "BNCQ3004";

    private const string Unstated =
        "This headless test assembly does not state its isolation, and the default, PerTest, resets the UI thread at every dispatch, so a thread an earlier test left running can take it. State it: [assembly: AvaloniaTestIsolation(AvaloniaTestIsolationLevel.PerTest)] where ordinary tests share the assembly, or PerAssembly where every test runs through the session, with a warm-up fixture that dispatches once.";

    private const string NoWarmUp =
        "Under PerAssembly isolation nothing resets the UI thread, so a thread that reads Dispatcher.UIThread before the first dispatch owns it for good. Add an [assembly: AssemblyFixture(typeof(…))] whose fixture calls HeadlessUnitTestSession.Dispatch before any test runs.";

    private static readonly DiagnosticDescriptor Rule = new(
        Id,
        title: "A headless test assembly does not state its isolation, or states PerAssembly with no warm-up",
        messageFormat: "{0}",
        Catalog.Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "Under Avalonia's default PerTest isolation the headless session clears the UI thread as each dispatch starts and ends, so a thread left running by an earlier test can take it, and a dispatch fails in VerifyAccess. PerAssembly avoids that, but gives every test in the assembly one application, which breaks ordinary tests beside the headless ones, and needs one dispatch before any test, or a thread that reads Dispatcher.UIThread first owns it for good. Write the choice: [assembly: AvaloniaTestIsolation(...)], and under PerAssembly an [assembly: AssemblyFixture(typeof(X))] whose X calls HeadlessUnitTestSession.Dispatch.",
        helpLinkUri: Catalog.HelpLink(Id),
        customTags: WellKnownDiagnosticTags.CompilationEnd);

    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Rule);

    /// <inheritdoc />
    protected override Scope? EnterScope(Compilation compilation, AnalyzerOptions options, CancellationToken cancellationToken)
    {
        INamedTypeSymbol? session = compilation.GetTypeByMetadataName("Avalonia.Headless.HeadlessUnitTestSession");
        return session is null ? null : new Scope(session);
    }

    /// <inheritdoc />
    protected override void Register(CompilationStartAnalysisContext context, Scope scope)
    {
        var tests = new ConcurrentBag<Location>();
        var dispatches = new ConcurrentBag<Location>();
        var bodies = new ConcurrentDictionary<IMethodSymbol, Body>(SymbolEqualityComparer.Default);

        context.RegisterSymbolAction(symbolContext =>
        {
            var method = (IMethodSymbol)symbolContext.Symbol;
            if (method.GetAttributes().Any(attribute => IsHeadlessTest(attribute.AttributeClass)) && method.Locations.FirstOrDefault() is { IsInSource: true } location)
            {
                tests.Add(location);
            }
        }, SymbolKind.Method);

        context.RegisterOperationBlockAction(blockContext =>
        {
            var body = new Body();
            foreach (IOperation block in blockContext.OperationBlocks)
            {
                foreach (IInvocationOperation call in block.DescendantsAndSelf().OfType<IInvocationOperation>())
                {
                    if (IsDispatch(call.TargetMethod, scope.Session))
                    {
                        body.Dispatches = true;
                        dispatches.Add(Calls.NameOf(call));
                    }
                    else if (Followable(call.TargetMethod))
                    {
                        body.Calls.Add(call.TargetMethod.OriginalDefinition);
                    }
                }
            }

            if (blockContext.OwningSymbol is IMethodSymbol owner)
            {
                bodies[owner.OriginalDefinition] = body;
            }
        });

        context.RegisterCompilationEndAction(end => Judge(end, scope, tests, dispatches, bodies));
    }

    private static void Judge(
        CompilationAnalysisContext end,
        Scope scope,
        ConcurrentBag<Location> tests,
        ConcurrentBag<Location> dispatches,
        ConcurrentDictionary<IMethodSymbol, Body> bodies)
    {
        AttributeData? application = null;
        AttributeData? isolation = null;
        var fixtures = new List<INamedTypeSymbol>();
        foreach (AttributeData attribute in end.Compilation.Assembly.GetAttributes())
        {
            switch (attribute.AttributeClass?.ToDisplayString())
            {
                case "Avalonia.Headless.AvaloniaTestApplicationAttribute":
                    application = attribute;
                    break;
                case "Avalonia.Headless.AvaloniaTestIsolationAttribute":
                    isolation = attribute;
                    break;
                case "Xunit.AssemblyFixtureAttribute" when attribute.ConstructorArguments.Length == 1
                    && attribute.ConstructorArguments[0].Value is INamedTypeSymbol fixture:
                    fixtures.Add(fixture);
                    break;
            }
        }

        if (isolation is null)
        {
            Location? where = SourceOf(application) ?? First(tests) ?? First(dispatches);
            if (where is not null)
            {
                end.ReportDiagnostic(Diagnostic.Create(Rule, where, Unstated));
            }

            return;
        }

        if (IsPerAssembly(isolation) && !fixtures.Any(fixture => WarmsUp(fixture, scope, bodies)))
        {
            end.ReportDiagnostic(Diagnostic.Create(Rule, SourceOf(isolation) ?? Location.None, NoWarmUp));
        }
    }

    /// <summary>Whether a method or constructor the fixture declares dispatches, or calls a method the compilation declares that does.</summary>
    private static bool WarmsUp(INamedTypeSymbol fixture, Scope scope, ConcurrentDictionary<IMethodSymbol, Body> bodies)
    {
        foreach (IMethodSymbol method in fixture.GetMembers().OfType<IMethodSymbol>())
        {
            if (!bodies.TryGetValue(method.OriginalDefinition, out Body? body))
            {
                continue;
            }

            if (body.Dispatches || body.Calls.Any(callee => bodies.TryGetValue(callee, out Body? helper) && helper.Dispatches))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsPerAssembly(AttributeData isolation) =>
        isolation.ConstructorArguments.Length == 1
        && isolation.ConstructorArguments[0] is { Type: INamedTypeSymbol level, Value: { } value }
        && level.GetMembers("PerAssembly").OfType<IFieldSymbol>().Any(field => field.HasConstantValue && Equals(field.ConstantValue, value));

    /// <summary>Whether an attribute is <c>[AvaloniaFact]</c>, <c>[AvaloniaTheory]</c> or one derived from either.</summary>
    internal static bool IsHeadlessTest(INamedTypeSymbol? attribute)
    {
        for (INamedTypeSymbol? type = attribute; type is not null; type = type.BaseType)
        {
            if (type.Name is "AvaloniaFactAttribute" or "AvaloniaTheoryAttribute"
                && type.ContainingNamespace?.ToDisplayString() == "Avalonia.Headless.XUnit")
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Whether the method is one of <c>HeadlessUnitTestSession</c>'s <c>Dispatch</c> overloads.</summary>
    internal static bool IsDispatch(IMethodSymbol method, INamedTypeSymbol session) =>
        method.Name == "Dispatch" && SymbolEqualityComparer.Default.Equals(method.ContainingType, session);

    /// <summary>A call whose target the code names: not virtual, abstract or an interface's, and declared in this compilation.</summary>
    internal static bool Followable(IMethodSymbol method) =>
        !method.IsVirtual && !method.IsAbstract && !method.IsOverride
        && method.ContainingType?.TypeKind != TypeKind.Interface
        && method.Locations.Any(location => location.IsInSource);

    private static Location? SourceOf(AttributeData? attribute) =>
        attribute?.ApplicationSyntaxReference is { } reference ? reference.GetSyntax().GetLocation() : null;

    /// <summary>The first location in source order, so that a finding lands on the same line on every build.</summary>
    private static Location? First(IEnumerable<Location> locations) =>
        locations
            .OrderBy(location => location.SourceTree?.FilePath, StringComparer.Ordinal)
            .ThenBy(location => location.SourceSpan.Start)
            .FirstOrDefault();

    /// <summary>What one method's body does that the rule reads: whether it dispatches, and the methods it calls that the code names.</summary>
    private sealed class Body
    {
        public bool Dispatches { get; set; }

        public List<IMethodSymbol> Calls { get; } = [];
    }

    /// <summary>The type the rule compares against, resolved once per compilation.</summary>
    internal sealed class Scope
    {
        public Scope(INamedTypeSymbol session) => Session = session;

        /// <summary><c>Avalonia.Headless.HeadlessUnitTestSession</c>.</summary>
        public INamedTypeSymbol Session { get; }
    }
}
