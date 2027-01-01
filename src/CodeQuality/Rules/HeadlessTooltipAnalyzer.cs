using System.Collections.Concurrent;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace Bennewitz.Ninja.CodeQuality.Rules;

/// <summary>
/// BNCQ3013: a headless test application leaves the tooltip service on, so a tip may open between two steps of a test.
/// </summary>
/// <remarks>
/// <para>
/// ⭐ <b>A tooltip opens on the real clock, whatever the test does.</b> Read in Avalonia's source at 12.2.2: a control
/// repainted under the pointer arms its tooltip, so a click arms the tip of what it clicked, and the first job the
/// dispatcher runs after <c>ToolTip.ShowDelay</c>, 400 ms, opens it. Measured headless on 12.1.6 and 12.2.2: with 600 ms
/// between two clicks the tip was open over the second control and took the click, and with
/// <c>ToolTip.ServiceEnabled</c> off on the window the click arrived. So the test fails on a slow machine and passes on a
/// fast one.
/// </para>
/// <para>
/// ⚠ <b>Reported where <c>UseHeadless</c> is called, in a compilation that never names <c>ServiceEnabled</c></b>: neither
/// <c>ToolTip.ServiceEnabledProperty</c> nor <c>ToolTip.SetServiceEnabled</c> in its code, nor
/// <c>ToolTip.ServiceEnabled</c> in the markup the build hands to analyzers. What the name is given is not read, so an
/// application that turns the service on by name has made its choice.
/// </para>
/// <para>
/// ⛔ <b>Off by default,</b> by the developer's decision of 2027-01-01. Only a test that presses the mouse where a tip may
/// open is harmed, and that is seldom in the project that builds the application. A service turned off in a project this
/// one references is not seen. Inert where <c>Avalonia.Headless</c> is not referenced, and before Avalonia had the property.
/// </para>
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
internal sealed class HeadlessTooltipAnalyzer : ScopedAnalyzer<HeadlessTooltipAnalyzer.Scope>
{
    /// <summary>The rule's ID. Public API: a consumer's suppressions name it.</summary>
    public const string Id = "BNCQ3013";

    private static readonly DiagnosticDescriptor Rule = new(
        Id,
        title: "A headless test application leaves the tooltip service on",
        messageFormat: "This headless application leaves the tooltip service on, so a tooltip opens on the real clock, over what is below the pointer, and takes the next press a slow test makes there. Turn it off in the application's Initialize, with a style for Window that sets ToolTip.ServiceEnabledProperty to false.",
        Catalog.Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: false,
        description: "A control repainted under the pointer arms its tooltip, so a click in a test arms the tip of what it clicked. 400 ms later by the real clock, the next job the dispatcher runs opens it in the window's overlay, 20 pixels below the pointer, and a press there finds the tip and not the control under it. The test fails on a slow machine and passes on a fast one. ToolTip.ServiceEnabled is inherited, so one setter on the window reaches every control; a tip a test opens in code still opens.",
        helpLinkUri: Catalog.HelpLink(Id),
        customTags: WellKnownDiagnosticTags.CompilationEnd);

    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Rule);

    /// <inheritdoc />
    protected override Scope? EnterScope(Compilation compilation, AnalyzerOptions options, CancellationToken cancellationToken)
    {
        INamedTypeSymbol? headless = compilation.GetTypeByMetadataName("Avalonia.Headless.AvaloniaHeadlessPlatformExtensions");
        INamedTypeSymbol? tooltip = compilation.GetTypeByMetadataName("Avalonia.Controls.ToolTip");
        return headless is null || tooltip is null || tooltip.GetMembers("ServiceEnabledProperty").IsEmpty ? null : new Scope(headless, tooltip);
    }

    /// <inheritdoc />
    protected override void Register(CompilationStartAnalysisContext context, Scope scope)
    {
        var applications = new ConcurrentBag<Location>();
        int named = 0;

        context.RegisterOperationAction(operationContext =>
        {
            ISymbol member = operationContext.Operation switch
            {
                IInvocationOperation call => call.TargetMethod,
                IMethodReferenceOperation method => method.Method,
                _ => ((IFieldReferenceOperation)operationContext.Operation).Field,
            };

            if (member.Name is "ServiceEnabledProperty" or "SetServiceEnabled" && SymbolEqualityComparer.Default.Equals(member.ContainingType, scope.Tooltip))
            {
                Interlocked.Exchange(ref named, 1);
            }
            else if (member.Name == "UseHeadless"
                     && SymbolEqualityComparer.Default.Equals(member.ContainingType, scope.Headless)
                     && operationContext.Operation is IInvocationOperation use)
            {
                applications.Add(Calls.NameOf(use));
            }
        }, OperationKind.Invocation, OperationKind.MethodReference, OperationKind.FieldReference);

        context.RegisterCompilationEndAction(end =>
        {
            if (Volatile.Read(ref named) != 0 || applications.IsEmpty || MarkupNamesIt(end.Options.AdditionalFiles, end.CancellationToken))
            {
                return;
            }

            foreach (Location application in applications)
            {
                end.ReportDiagnostic(Diagnostic.Create(Rule, application));
            }
        });
    }

    private static bool MarkupNamesIt(ImmutableArray<AdditionalText> files, CancellationToken cancellationToken) =>
        files.Any(file => ResourceStringAnalyzer.IsMarkup(file.Path)
                          && file.GetText(cancellationToken)?.ToString().Contains("ToolTip.ServiceEnabled") is true);

    /// <summary>The types the rule compares against, resolved once per compilation.</summary>
    internal sealed class Scope
    {
        public Scope(INamedTypeSymbol headless, INamedTypeSymbol tooltip)
        {
            Headless = headless;
            Tooltip = tooltip;
        }

        /// <summary><c>Avalonia.Headless.AvaloniaHeadlessPlatformExtensions</c>, which declares <c>UseHeadless</c>.</summary>
        public INamedTypeSymbol Headless { get; }

        /// <summary><c>Avalonia.Controls.ToolTip</c>.</summary>
        public INamedTypeSymbol Tooltip { get; }
    }
}
