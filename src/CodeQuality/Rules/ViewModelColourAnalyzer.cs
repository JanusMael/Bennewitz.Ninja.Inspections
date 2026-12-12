using System.Collections.Concurrent;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace Bennewitz.Ninja.CodeQuality.Rules;

/// <summary>
/// BNCQ1014: a view-model names a colour, by a hex string or with a framework's colour types. No counterpart.
/// </summary>
/// <remarks>
/// <para>
/// ⭐ <b>A view-model states what it means, and the theme chooses the colour.</b> A colour a view-model names is out of
/// the theme's reach in every variant at once, and nobody measures its contrast again: the guard this rule replaces was
/// written after a view-model shipped <c>#F57C00</c> under a white glyph, 2.70:1. By plans/00018 decisions 4 and 5 a
/// view-model names one by a string constant whose whole value is <c>#</c> and 3, 4, 6 or 8 hex digits, in any
/// spelling C# has, or by building one with Avalonia's, WPF's or MAUI's colour types: <c>Color</c>'s constructors and
/// its static methods that make a colour, the members of <c>Colors</c> and <c>Brushes</c>, and MAUI's named brushes.
/// A brush looked up from the theme's resources names none.
/// </para>
/// <para>
/// ⭐ <b>Beyond decision 5, by the developer's decision of 2026-12-11:</b> Avalonia's <c>SolidColorBrush</c> and
/// <c>ImmutableSolidColorBrush</c> made from a colour packed in a <c>uint</c>, and a conversion a colour type declares
/// into itself, which MAUI's <c>Color</c> declares from <c>Vector4</c>. A hex string handed straight to a call or a
/// construction this rule reports, as <c>Color.Parse("#F57C00")</c> hands it, is reported once, at the call.
/// </para>
/// <para>
/// ⚠ <b>A view-model is told by its name, its file, or its bases</b>, by decision 3: a type whose name ends in
/// <c>ViewModel</c>; one declared in a file named <c>*ViewModel.cs</c> or under a folder named <c>ViewModels</c>; one
/// whose base chain reaches a class whose name ends in <c>ViewModel</c> or <c>ViewModelBase</c>, or one of the MVVM
/// libraries' bases, found by full name; and every type nested in one.
/// </para>
/// <para>
/// ⛔ <b>Generated code is read, and nothing is reported in a file a tool wrote</b>, told by <see cref="GeneratedFiles"/>.
/// Roslyn's own heuristic reads an MVVM Toolkit <c>On…Changed</c> hook's body, which a developer writes, as generated,
/// as plans/00014 measured, so a colour written there would go unread under it.
/// </para>
/// <para>
/// ⛔ <b>Inert where nothing could be a view-model, and in a test project</b>, one that references a framework
/// <see cref="TestFrameworks"/> names. The gate asks what decision 3 asks, cheaply: a syntax tree's path, the
/// declaration table's type names, and the references to CommunityToolkit.Mvvm or ReactiveUI.
/// </para>
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
internal sealed class ViewModelColourAnalyzer : ScopedAnalyzer<ViewModelColourAnalyzer.Scope>
{
    /// <summary>The rule's ID. Public API: a consumer's suppressions name it.</summary>
    public const string Id = "BNCQ1014";

    private static readonly DiagnosticDescriptor Rule = new(
        Id,
        title: "A view-model names a colour",
        messageFormat: "{0} names a colour in the view-model {1}, out of the theme's reach in every variant and never measured for contrast again. A view-model states what it means: give that meaning a token in each theme variant, and bind it through a converter over what the view-model states.",
        Catalog.Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "A colour a view-model names is beyond the theme's reach in both variants at once, and nobody re-measures its contrast. Reported in a view-model: a string constant whose whole value is a hex colour, '#' and 3, 4, 6 or 8 hex digits, and a colour built with Avalonia's, WPF's or MAUI's colour types: Color's constructors and its From…, Parse and TryParse methods, the members of Colors and Brushes, MAUI's named brushes, Avalonia's solid brushes made from a packed uint, and a colour type's own conversion into it, as MAUI's from Vector4. A hex string handed straight to one of those calls is reported once, at the call.",
        helpLinkUri: Catalog.HelpLink(Id));

    /// <summary>The bases of the MVVM libraries a view-model derives from, by full name.</summary>
    /// <remarks>
    /// ⛔ <b>Built from an array, never a <c>params</c> list</b>, which binds to the <c>ReadOnlySpan</c> overload and
    /// makes the analyzer reference System.Memory, which the compiler host does not load beside it.
    /// </remarks>
    private static readonly ImmutableArray<string> LibraryBases = ImmutableArray.CreateRange(new[]
    {
        "CommunityToolkit.Mvvm.ComponentModel.ObservableObject",
        "CommunityToolkit.Mvvm.ComponentModel.ObservableRecipient",
        "CommunityToolkit.Mvvm.ComponentModel.ObservableValidator",
        "ReactiveUI.ReactiveObject",
    });

    /// <summary>The MVVM libraries whose reference opens the gate, by assembly name.</summary>
    private static readonly ImmutableHashSet<string> Libraries = ImmutableHashSet.CreateRange(StringComparer.OrdinalIgnoreCase, new[] { "CommunityToolkit.Mvvm", "ReactiveUI" });

    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Rule);

    /// <summary>Generated code is read, and nothing is reported in a file a tool wrote, by its name or its header.</summary>
    protected override GeneratedCodeAnalysisFlags GeneratedCode => GeneratedCodeAnalysisFlags.Analyze | GeneratedCodeAnalysisFlags.ReportDiagnostics;

    /// <inheritdoc />
    protected override Scope? EnterScope(Compilation compilation, AnalyzerOptions options, CancellationToken cancellationToken)
    {
        bool library = false;
        foreach (AssemblyIdentity identity in compilation.ReferencedAssemblyNames)
        {
            if (TestFrameworks.Is(identity))
            {
                return null;
            }

            library |= Libraries.Contains(identity.Name);
        }

        bool mayHold = library
            || compilation.SyntaxTrees.Any(tree => IsViewModelPath(tree.FilePath))
            || compilation.ContainsSymbolsWithName(name => name.EndsWith("ViewModel", StringComparison.Ordinal) || name.EndsWith("ViewModelBase", StringComparison.Ordinal), SymbolFilter.Type, cancellationToken);
        if (!mayHold)
        {
            return null;
        }

        ImmutableArray<INamedTypeSymbol> Types(IEnumerable<string> names) =>
            ImmutableArray.CreateRange(names.Select(compilation.GetTypeByMetadataName).OfType<INamedTypeSymbol>());

        return new Scope(
            Types(new[] { "Avalonia.Media.Color", "System.Windows.Media.Color", "Microsoft.Maui.Graphics.Color" }),
            Types(new[] { "Avalonia.Media.Colors", "System.Windows.Media.Colors", "Microsoft.Maui.Graphics.Colors", "Avalonia.Media.Brushes", "System.Windows.Media.Brushes" }),
            compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.Brush"),
            Types(new[] { "Avalonia.Media.SolidColorBrush", "Avalonia.Media.Immutable.ImmutableSolidColorBrush" }),
            Types(LibraryBases));
    }

    /// <inheritdoc />
    protected override void Register(CompilationStartAnalysisContext context, Scope scope)
    {
        var viewModels = new ConcurrentDictionary<INamedTypeSymbol, bool>(SymbolEqualityComparer.Default);
        var generated = new ConcurrentDictionary<SyntaxTree, bool>();

        context.RegisterOperationAction(
            operation =>
            {
                string? named = Named(operation.Operation, scope);
                if (named is null)
                {
                    return;
                }

                INamedTypeSymbol? type = operation.ContainingSymbol as INamedTypeSymbol ?? operation.ContainingSymbol.ContainingType;
                if (type is null || !IsViewModel(type, scope, viewModels))
                {
                    return;
                }

                SyntaxTree tree = operation.Operation.Syntax.SyntaxTree;
                if (generated.GetOrAdd(tree, written => GeneratedFiles.Is(written, operation.CancellationToken)))
                {
                    return;
                }

                operation.ReportDiagnostic(Diagnostic.Create(Rule, operation.Operation.Syntax.GetLocation(), named, type.ToDisplayString()));
            },
            OperationKind.Literal,
            OperationKind.Binary,
            OperationKind.InterpolatedString,
            OperationKind.Utf8String,
            OperationKind.ObjectCreation,
            OperationKind.Invocation,
            OperationKind.PropertyReference,
            OperationKind.FieldReference,
            OperationKind.Conversion);
    }

    /// <summary>What <paramref name="operation"/> names a colour as, for the message, or null where it names none.</summary>
    private static string? Named(IOperation operation, Scope scope)
    {
        switch (operation)
        {
            case IUtf8StringOperation utf8 when IsHex(utf8.Value):
                return $"The string \"{utf8.Value}\"";
            case ILiteralOperation or IBinaryOperation or IInterpolatedStringOperation
                when operation.ConstantValue is { HasValue: true, Value: string text } && IsHex(text) && !WithinTheSameConstant(operation, text) && !HandedToAMaker(operation, scope):
                return $"The string \"{text}\"";
            case IObjectCreationOperation { Type: INamedTypeSymbol created } when Contains(scope.ColorTypes, created):
                return $"new {created.ToDisplayString()}";
            case IObjectCreationOperation { Type: INamedTypeSymbol brush, Constructor: { } constructor } when Contains(scope.PackedColourBrushes, brush) && TakesAPackedColour(constructor):
                return $"new {brush.ToDisplayString()}(uint)";
            case IConversionOperation { OperatorMethod: { } conversion }
                when Contains(scope.ColorTypes, conversion.ContainingType) && SymbolEqualityComparer.Default.Equals(conversion.ReturnType.OriginalDefinition, conversion.ContainingType.OriginalDefinition):
                return $"The conversion from {conversion.Parameters[0].Type.ToDisplayString()} to {conversion.ContainingType.ToDisplayString()}";
            case IInvocationOperation { TargetMethod: { IsStatic: true } method } when Contains(scope.ColorTypes, method.ContainingType) && MakesAColour(method.Name):
                return $"{method.ContainingType.ToDisplayString()}.{method.Name}";
            case IPropertyReferenceOperation { Property: { IsStatic: true } property } when NamesByName(property.ContainingType, property.Type, scope):
                return $"{property.ContainingType.ToDisplayString()}.{property.Name}";
            case IFieldReferenceOperation { Field: { IsStatic: true } field } when NamesByName(field.ContainingType, field.Type, scope):
                return $"{field.ContainingType.ToDisplayString()}.{field.Name}";
            default:
                return null;
        }
    }

    /// <summary>
    /// Whether a constant that holds <paramref name="operation"/>, such as a concatenation or an interpolation of it,
    /// has the same value, so that it is reported there once instead. An interpolation's hole holds no constant of its
    /// own, and is passed through.
    /// </summary>
    private static bool WithinTheSameConstant(IOperation operation, string text)
    {
        for (IOperation? parent = operation.Parent; parent is IInterpolationOperation || parent?.ConstantValue is { HasValue: true, Value: string }; parent = parent!.Parent)
        {
            if (parent is IBinaryOperation or IInterpolatedStringOperation && (string)parent.ConstantValue.Value! == text)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Whether <paramref name="operation"/> is handed straight to a call or a construction this rule reports, as
    /// <c>Color.Parse("#F57C00")</c> hands it: the call is reported there once instead, and names what made the colour.
    /// Every such method takes the string as a <c>string</c>, so no conversion stands between.
    /// </summary>
    private static bool HandedToAMaker(IOperation operation, Scope scope) =>
        operation.Parent is IArgumentOperation { Parent: IInvocationOperation or IObjectCreationOperation } argument && Named(argument.Parent!, scope) is not null;

    /// <summary>A brush's constructor that takes a colour packed in one <c>uint</c>, as Avalonia's <c>SolidColorBrush(uint)</c> does.</summary>
    private static bool TakesAPackedColour(IMethodSymbol constructor) =>
        constructor.Parameters.Length == 1 && constructor.Parameters[0].Type.SpecialType == SpecialType.System_UInt32;

    /// <summary>A static method of a colour type that makes a colour: its <c>From…</c> methods, <c>Parse</c> and <c>TryParse</c>.</summary>
    private static bool MakesAColour(string name) =>
        name.StartsWith("From", StringComparison.Ordinal) || name is "Parse" or "TryParse";

    /// <summary>
    /// A colour or a brush by name: a static member of <c>Colors</c> or <c>Brushes</c>, or a static member of MAUI's
    /// <c>Brush</c> that is a brush of its own type, which <c>Brush.Default</c> is not.
    /// </summary>
    private static bool NamesByName(INamedTypeSymbol? owner, ITypeSymbol type, Scope scope) =>
        owner is not null
        && (Contains(scope.NamedColourTypes, owner)
            || (scope.MauiBrush is { } brush && SymbolEqualityComparer.Default.Equals(owner, brush) && !SymbolEqualityComparer.Default.Equals(type, brush)));

    private static bool Contains(ImmutableArray<INamedTypeSymbol> types, INamedTypeSymbol? type) =>
        type is not null && types.Contains(type.OriginalDefinition, SymbolEqualityComparer.Default);

    /// <summary>A string whose whole value is <c>#</c> and 3, 4, 6 or 8 hex digits.</summary>
    internal static bool IsHex(string text)
    {
        if (text.Length is not (4 or 5 or 7 or 9) || text[0] != '#')
        {
            return false;
        }

        for (int i = 1; i < text.Length; i++)
        {
            char c = text[i];
            if (!(c is >= '0' and <= '9' or >= 'a' and <= 'f' or >= 'A' and <= 'F'))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>A file named <c>*ViewModel.cs</c>, or one under a folder named <c>ViewModels</c>, as the guard's file test reads it.</summary>
    internal static bool IsViewModelPath(string? path)
    {
        if (string.IsNullOrEmpty(path))
        {
            return false;
        }

        string[] segments = path!.Split('/', '\\');
        if (segments[segments.Length - 1].EndsWith("ViewModel.cs", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        for (int i = 0; i < segments.Length - 1; i++)
        {
            if (segments[i].Equals("ViewModels", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Whether <paramref name="type"/>, or a type it is nested in, is a view-model by decision 3.</summary>
    private static bool IsViewModel(INamedTypeSymbol type, Scope scope, ConcurrentDictionary<INamedTypeSymbol, bool> known) =>
        known.GetOrAdd(type, candidate =>
        {
            for (INamedTypeSymbol? current = candidate; current is not null; current = current.ContainingType)
            {
                if (IsOne(current, scope))
                {
                    return true;
                }
            }

            return false;
        });

    private static bool IsOne(INamedTypeSymbol type, Scope scope)
    {
        if (type.Name.EndsWith("ViewModel", StringComparison.Ordinal)
            || type.DeclaringSyntaxReferences.Any(reference => IsViewModelPath(reference.SyntaxTree.FilePath)))
        {
            return true;
        }

        for (INamedTypeSymbol? baseType = type.BaseType; baseType is not null; baseType = baseType.BaseType)
        {
            if (baseType.Name.EndsWith("ViewModel", StringComparison.Ordinal)
                || baseType.Name.EndsWith("ViewModelBase", StringComparison.Ordinal)
                || Contains(scope.LibraryBases, baseType))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The symbols the rule compares against, resolved once per compilation.</summary>
    internal sealed class Scope
    {
        public Scope(ImmutableArray<INamedTypeSymbol> colorTypes, ImmutableArray<INamedTypeSymbol> namedColourTypes, INamedTypeSymbol? mauiBrush, ImmutableArray<INamedTypeSymbol> packedColourBrushes, ImmutableArray<INamedTypeSymbol> libraryBases)
        {
            ColorTypes = colorTypes;
            NamedColourTypes = namedColourTypes;
            MauiBrush = mauiBrush;
            PackedColourBrushes = packedColourBrushes;
            LibraryBases = libraryBases;
        }

        /// <summary>Avalonia's, WPF's and MAUI's <c>Color</c>, as far as the compilation can name them.</summary>
        public ImmutableArray<INamedTypeSymbol> ColorTypes { get; }

        /// <summary>Their <c>Colors</c>, and Avalonia's and WPF's <c>Brushes</c>, whose static members are colours by name.</summary>
        public ImmutableArray<INamedTypeSymbol> NamedColourTypes { get; }

        /// <summary>MAUI's <c>Microsoft.Maui.Controls.Brush</c>, whose static brushes are colours by name.</summary>
        public INamedTypeSymbol? MauiBrush { get; }

        /// <summary>Avalonia's <c>SolidColorBrush</c> and <c>ImmutableSolidColorBrush</c>, each with a constructor that takes a colour packed in a <c>uint</c>.</summary>
        public ImmutableArray<INamedTypeSymbol> PackedColourBrushes { get; }

        /// <summary>The MVVM libraries' view-model bases the compilation can name.</summary>
        public ImmutableArray<INamedTypeSymbol> LibraryBases { get; }
    }
}
