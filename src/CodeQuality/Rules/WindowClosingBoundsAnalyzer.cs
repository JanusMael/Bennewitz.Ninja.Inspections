using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Bennewitz.Ninja.CodeQuality.Rules;

/// <summary>
/// BNCQ3010: a window's bounds are saved as it closes, with nothing telling a maximised window's from its own.
/// </summary>
/// <remarks>
/// <para>
/// ⭐ <b>A maximised window's <c>Position</c> and size are the screen's, and a minimised one's position is off every
/// screen.</b> Measured on Avalonia 12.1.3 and 12.2.2, Win32: read in <c>Closing</c>, a window maximised by the title
/// bar, by <c>ShowWindow</c> or by its property gave the maximised bounds 9 of 9 on each, and on 12.2.2 a minimised one
/// (-32000, -32000) 3 of 3. Saved as they are, the window reopens so large, or where nobody sees it.
/// </para>
/// <para>
/// ⭐ <b>Unlike <see cref="WindowBoundsAnalyzer"/>, a test of the state is enough here</b>, since no change is under way:
/// the state read the truth in every one of those runs. So the rule is silent where the path reads a window's state, now or
/// from where the type keeps it, or a screen's area. Whether the read decides anything is not asked.
/// </para>
/// <para>
/// ⚠ <b><c>Closed</c> is not read.</b> There the position is lost for every window: measured, <c>Position</c> reads
/// (0, 0) by then, so a test of the state mends nothing and the message would say the wrong thing.
/// </para>
/// <para>
/// ⚠ <b>A window that cannot be maximised is reported all the same.</b> Its <c>CanResize="False"</c> is in markup as a
/// rule, which an analyzer does not see. Of 361 windows of public applications that read both as they close, 54 read no
/// state: 40 had the mistake, 5 could not be maximised or tracked it themselves, and the others kept nothing or were
/// not decided.
/// </para>
/// <para>
/// ⛔ <b>Inert where <see cref="WindowBoundsAnalyzer"/> is</b>: <see cref="WindowBoundsAnalyzer.Scope.Of"/> decides for both.
/// </para>
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
internal sealed class WindowClosingBoundsAnalyzer : ScopedAnalyzer<WindowBoundsAnalyzer.Scope>
{
    /// <summary>The rule's ID. Public API: a consumer's suppressions name it.</summary>
    public const string Id = "BNCQ3010";

    private static readonly DiagnosticDescriptor Rule = new(
        Id,
        title: "A window's bounds are saved as it closes, whether or not it is maximised",
        messageFormat: "{0} keeps the window's position and size here and never reads its WindowState: closed while maximised, the window saves the screen's bounds as its own, and closed while minimised on Windows, a position off every screen. Keep the bounds only where WindowState is Normal, and otherwise leave the last ones saved.",
        Catalog.Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "Avalonia's Position, Width, Height and ClientSize are the window's present ones, and it keeps no normal bounds beside them. An application that saves them as the window closes saves the maximised bounds of a window closed maximised, so the next start opens a normal window as large as the screen, and on Windows a position of (-32000, -32000) for one closed minimised. Read WindowState there too, and save the bounds only where it is Normal.",
        helpLinkUri: Catalog.HelpLink(Id));

    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Rule);

    /// <inheritdoc />
    protected override WindowBoundsAnalyzer.Scope? EnterScope(Compilation compilation, AnalyzerOptions options, CancellationToken cancellationToken) =>
        WindowBoundsAnalyzer.Scope.Of(compilation);

    /// <inheritdoc />
    protected override void Register(CompilationStartAnalysisContext context, WindowBoundsAnalyzer.Scope scope) =>
        WindowBoundsAnalyzer.ReadTypes(context, scope, closes: true, Rule);
}
