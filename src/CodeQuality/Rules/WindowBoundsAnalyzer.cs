using System.Collections.Concurrent;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Bennewitz.Ninja.CodeQuality.Rules;

/// <summary>
/// BNCQ3007: a window's bounds are saved as it moves, with nothing checking them against the screen.
/// </summary>
/// <remarks>
/// <para>
/// ⭐ <b>On Win32 a maximise changes the position and the size first, and the state last.</b> Measured on Avalonia
/// 12.1.3, nine windows: a move or resize handler that stores the bounds while <c>WindowState</c> reads <c>Normal</c>
/// stored the maximised ones 6 of 6 where the title bar's message or <c>ShowWindow</c> asked, and the same on a
/// minimise, at (-32000, -32000). A maximise asked by setting <c>WindowState</c> changes the state first, so a test
/// written that way hides it. Read from a timer or a posted job behind the same test, the bounds were right 18 of 18.
/// </para>
/// <para>
/// ⭐ <b>What tells right from wrong is what the path from the handler reaches</b>, not what the type has: a read of
/// <c>Screen.WorkingArea</c> or <c>Screen.Bounds</c> anywhere on it, or, on a part that runs later, a read of the
/// window's <c>WindowState</c>. A test of the state in the handler is the mistake itself, so it never silences the
/// rule. <see cref="WindowBoundsReader"/> follows the path and says what it does not follow.
/// </para>
/// <para>
/// ⚠ <b>The message never gives the comparison with the screen alone as the mend.</b> Measured: the move arrives
/// before the size, at (-8, -8) with the old size, so those bounds fill nothing and a comparison made in the handler
/// would let them by. The rule is silent on such code all the same, and the documentation says so.
/// </para>
/// <para>
/// ⭐ <b>A type is read whole, when it ends.</b> Its halves are in several files, whose operations the compiler hands
/// over member by member, so no file's semantic model is asked for another's.
/// </para>
/// <para>
/// ⛔ <b>Inert where the compilation cannot name <c>Avalonia.Controls.Window</c> and <c>Avalonia.Platform.Screen</c>,
/// and in a test project</b>, one that references a framework <see cref="TestFrameworks"/> names: a test moves a window
/// and keeps its bounds to compare them.
/// </para>
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
internal sealed class WindowBoundsAnalyzer : ScopedAnalyzer<WindowBoundsAnalyzer.Scope>
{
    /// <summary>The rule's ID. Public API: a consumer's suppressions name it.</summary>
    public const string Id = "BNCQ3007";

    private static readonly DiagnosticDescriptor Rule = new(
        Id,
        title: "A window's bounds are saved as it moves, with nothing checking them against the screen",
        messageFormat: "{0} keeps the window's position and size here, and nothing on the way tells a maximised or minimised window's from its own: on Windows the bounds change before WindowState does, so a test of it in the handler lets them by. Read the bounds and WindowState together in a job posted to the dispatcher, and, for Linux, compare the bounds with the screen's working area there too.",
        Catalog.Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "Avalonia keeps no normal bounds of a window, so an application that remembers where its window was records the position and the size as they change. On Windows a maximise or a minimise asked by the title bar changes them before it changes WindowState, so a handler that records them while the state reads Normal records the maximised bounds, or a position off every screen, and the window reopens there. Read the bounds and the state together in a job posted to the dispatcher, by when the state has changed; on X11 the state can be late by more than that, so compare the bounds with the screen's working area there too.",
        helpLinkUri: Catalog.HelpLink(Id));

    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Rule);

    /// <inheritdoc />
    protected override Scope? EnterScope(Compilation compilation, AnalyzerOptions options, CancellationToken cancellationToken) => Scope.Of(compilation);

    /// <inheritdoc />
    protected override void Register(CompilationStartAnalysisContext context, Scope scope) =>
        ReadTypes(context, scope, closes: false, Rule);

    /// <summary>Reads each type whole, as it ends, and reports the first store nothing checks: what this rule and <c>BNCQ3010</c> share.</summary>
    internal static void ReadTypes(CompilationStartAnalysisContext context, Scope scope, bool closes, DiagnosticDescriptor rule) =>
        context.RegisterSymbolStartAction(typeContext =>
        {
            var type = (INamedTypeSymbol)typeContext.Symbol;
            var members = new ConcurrentBag<(ISymbol Member, ImmutableArray<IOperation> Blocks)>();

            // A nested type's members do not come here: it is a type of its own, with an action of its own.
            typeContext.RegisterOperationBlockAction(block => members.Add((block.OwningSymbol, block.OperationBlocks)));

            typeContext.RegisterSymbolEndAction(end =>
            {
                if (new WindowBoundsReader(type, members, scope, closes).FirstUnchecked() is { } store)
                {
                    end.ReportDiagnostic(Diagnostic.Create(rule, store.Location, store.Handler));
                }
            });
        }, SymbolKind.NamedType);

    /// <summary>The symbols the rule compares against, resolved once per compilation.</summary>
    internal sealed class Scope
    {
        private Scope(INamedTypeSymbol window, INamedTypeSymbol screen, INamedTypeSymbol? state, INamedTypeSymbol? control, INamedTypeSymbol? dispatcher, INamedTypeSymbol? timer)
        {
            Window = window;
            Screen = screen;
            State = state;
            Control = control;
            Dispatcher = dispatcher;
            Timer = timer;
        }

        /// <summary>The types, or null in a test project and where a window or a screen cannot be named.</summary>
        public static Scope? Of(Compilation compilation)
        {
            foreach (AssemblyIdentity identity in compilation.ReferencedAssemblyNames)
            {
                if (TestFrameworks.Is(identity))
                {
                    return null;
                }
            }

            INamedTypeSymbol? window = compilation.GetTypeByMetadataName("Avalonia.Controls.Window");
            INamedTypeSymbol? screen = compilation.GetTypeByMetadataName("Avalonia.Platform.Screen");
            return window is null || screen is null
                ? null
                : new Scope(
                    window,
                    screen,
                    compilation.GetTypeByMetadataName("Avalonia.Controls.WindowState"),
                    compilation.GetTypeByMetadataName("Avalonia.Controls.Control"),
                    compilation.GetTypeByMetadataName("Avalonia.Threading.Dispatcher"),
                    compilation.GetTypeByMetadataName("Avalonia.Threading.DispatcherTimer"));
        }

        /// <summary><c>Avalonia.Controls.Window</c>.</summary>
        public INamedTypeSymbol Window { get; }

        /// <summary><c>Avalonia.Platform.Screen</c>.</summary>
        public INamedTypeSymbol Screen { get; }

        /// <summary><c>Avalonia.Controls.WindowState</c>.</summary>
        public INamedTypeSymbol? State { get; }

        /// <summary><c>Avalonia.Controls.Control</c>.</summary>
        public INamedTypeSymbol? Control { get; }

        /// <summary><c>Avalonia.Threading.Dispatcher</c>.</summary>
        public INamedTypeSymbol? Dispatcher { get; }

        /// <summary><c>Avalonia.Threading.DispatcherTimer</c>.</summary>
        public INamedTypeSymbol? Timer { get; }
    }
}
