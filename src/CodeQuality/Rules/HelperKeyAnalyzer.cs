using System.Collections.Concurrent;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace Bennewitz.Ninja.CodeQuality.Rules;

/// <summary>
/// BNCQ1011: a key given to a marked parameter is not one of its key class's constants. The compile-time counterpart of
/// <c>BNAQ1011</c>.
/// </summary>
/// <remarks>
/// <para>
/// ⭐ <b>A helper marks its key parameter with <c>Bennewitz.Ninja.ResourceKeyAttribute</c>, naming the class whose
/// <c>const string</c> fields are its keys</b>, and every value an argument to it can take must be one of them, named.
/// The value is followed by <see cref="ResourceKeys"/>, through locals, conditionals, <c>??</c>, switch expressions,
/// tuples and a parameter's callers, to a depth of eight; a path ends clean at a constant of the key class, or at a
/// parameter marked with the same class, whose own callers are checked where they call. Anything else is reported at
/// the argument, with each value and where it arises. A marked method made into a delegate is reported too, since no
/// call shows its keys.
/// </para>
/// <para>
/// ⚠ <b>Stricter than <c>BNAQ1011</c> on a literal, by the developer's decision of 2026-12-03.</b> A <c>const</c> is
/// compiled into each use, so IL cannot tell <c>"Dialog.Accent"</c> from <c>DialogColors.Accent</c>; source can, and a
/// renamed key stays true only where the constant is named. Whether every constant is passed somewhere stays with
/// <c>BNAQ1011</c>, which sees every project's calls.
/// </para>
/// <para>
/// ⛔ <b>Inert where the compilation cannot name the attribute</b>, declared in it or in an assembly it references.
/// A mark whose class the compiler cannot read is not checked.
/// </para>
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
internal sealed class HelperKeyAnalyzer : ScopedAnalyzer<HelperKeyAnalyzer.Scope>
{
    /// <summary>The rule's ID. Public API: a consumer's suppressions name it.</summary>
    public const string Id = "BNCQ1011";

    private static readonly DiagnosticDescriptor Rule = new(
        Id,
        title: "A key given to a marked parameter is not one of its key class's constants",
        messageFormat: "{0}",
        Catalog.Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "A parameter marked with Bennewitz.Ninja.ResourceKeyAttribute takes the keys its key class declares as const string fields, and every value an argument to it can take must be one of them, named, so that renaming a key changes every use of it. A literal equal to a key, a constant of another class, a field that is not a constant, a computed key, and a value that comes through a parameter whose callers the compilation cannot all see are reported, and so is a marked method made into a delegate.",
        helpLinkUri: Catalog.HelpLink(Id),
        customTags: WellKnownDiagnosticTags.CompilationEnd);

    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Rule);

    /// <summary>
    /// Generated code is read, so that a call it makes is followed, and nothing is reported in a file a tool wrote, by its
    /// name or its header.
    /// </summary>
    protected override GeneratedCodeAnalysisFlags GeneratedCode => GeneratedCodeAnalysisFlags.Analyze | GeneratedCodeAnalysisFlags.ReportDiagnostics;

    /// <inheritdoc />
    protected override Scope? EnterScope(Compilation compilation, AnalyzerOptions options, CancellationToken cancellationToken) =>
        ResourceKeys.CanName(compilation) ? new Scope(compilation.Assembly) : null;

    /// <inheritdoc />
    protected override void Register(CompilationStartAnalysisContext context, Scope scope)
    {
        var keys = new ResourceKeys(scope.Assembly);
        var arguments = new ConcurrentBag<IArgumentOperation>();
        var delegates = new ConcurrentBag<IMethodReferenceOperation>();

        context.RegisterOperationBlockAction(blockContext =>
        {
            foreach (IOperation operation in blockContext.OperationBlocks.SelectMany(block => block.DescendantsAndSelf()))
            {
                keys.Note(operation);
                switch (operation)
                {
                    case IArgumentOperation { Parameter: { } parameter } argument when ResourceKeys.Mark(parameter) is not null:
                        arguments.Add(argument);
                        break;
                    case IMethodReferenceOperation reference when reference.Method.Parameters.Any(parameter => ResourceKeys.Mark(parameter) is not null):
                        delegates.Add(reference);
                        break;
                }
            }
        });

        context.RegisterCompilationEndAction(end => Judge(end, keys, arguments, delegates));
    }

    private static void Judge(CompilationAnalysisContext end, ResourceKeys keys, ConcurrentBag<IArgumentOperation> arguments, ConcurrentBag<IMethodReferenceOperation> delegates)
    {
        var generated = new Dictionary<SyntaxTree, bool>();
        bool Generated(SyntaxTree tree)
        {
            if (!generated.TryGetValue(tree, out bool written))
            {
                generated[tree] = written = GeneratedFiles.Is(tree, end.CancellationToken);
            }

            return written;
        }

        foreach (IArgumentOperation argument in arguments)
        {
            IParameterSymbol parameter = argument.Parameter!;
            if (Generated(argument.Syntax.SyntaxTree) || ResourceKeys.KeyClass(ResourceKeys.Mark(parameter)!) is not { } keyClass)
            {
                continue;
            }

            string[] wrong = [.. keys.ValuesOf(argument.Value)
                .Where(value => !Passes(value, keyClass))
                .Select(value => $"{Why(value, keyClass)} ({ResourceKeys.At(value.Location)})")
                .OrderBy(text => text, StringComparer.Ordinal)];
            if (wrong.Length == 0)
            {
                continue;
            }

            string helper = ResourceKeys.OwnerOf(parameter);
            end.ReportDiagnostic(Diagnostic.Create(Rule, argument.Syntax.GetLocation(),
                $"{helper}'s parameter '{parameter.Name}' takes {keyClass.Name}'s keys, but the key given here can be {string.Join("; ", wrong)}. Name one of {keyClass.Name}'s constants, adding one if the key is new, or take the key from a parameter marked with {keyClass.Name} too."));
        }

        foreach (IMethodReferenceOperation reference in delegates)
        {
            if (Generated(reference.Syntax.SyntaxTree))
            {
                continue;
            }

            IParameterSymbol parameter = reference.Method.Parameters.First(candidate => ResourceKeys.Mark(candidate) is not null);
            string keyClass = ResourceKeys.KeyClass(ResourceKeys.Mark(parameter)!)?.Name ?? "its key class";
            string helper = ResourceKeys.Named(reference.Method);
            end.ReportDiagnostic(Diagnostic.Create(Rule, reference.Syntax.GetLocation(),
                $"{helper}'s parameter '{parameter.Name}' takes {keyClass}'s keys, but {helper} is made into a delegate here, so no call shows the keys it is given. Call it with one of {keyClass}'s constants named instead."));
        }
    }

    /// <summary>A constant the key class declares, or a parameter marked with the same class.</summary>
    private static bool Passes(KeyValue value, INamedTypeSymbol keyClass) => value.Kind switch
    {
        KeyKind.Constant => SymbolEqualityComparer.Default.Equals(value.Field!.ContainingType.OriginalDefinition, keyClass.OriginalDefinition),
        KeyKind.Marked => ResourceKeys.KeyClass(ResourceKeys.Mark(value.Parameter!)!) is { } other
            && SymbolEqualityComparer.Default.Equals(other.OriginalDefinition, keyClass.OriginalDefinition),
        _ => false,
    };

    private static string Why(KeyValue value, INamedTypeSymbol keyClass) => value.Kind switch
    {
        KeyKind.Constant => $"the constant {value.Text}, which is not one of {keyClass.Name}'s",
        KeyKind.Marked => $"the parameter {value.Text}, which takes {ResourceKeys.KeyClass(ResourceKeys.Mark(value.Parameter!)!)?.Name ?? "another class"}'s keys",
        _ => value.Text,
    };

    /// <summary>What the rule needs of a compilation it is in: the assembly whose methods it follows into.</summary>
    internal sealed class Scope
    {
        public Scope(IAssemblySymbol assembly) => Assembly = assembly;

        /// <summary>The compilation's own assembly.</summary>
        public IAssemblySymbol Assembly { get; }
    }
}
