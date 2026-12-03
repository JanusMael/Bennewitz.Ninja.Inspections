using Bennewitz.Ninja.CodeQuality.Rules;
using Microsoft.CodeAnalysis;

namespace CodeQuality.Tests.Rules;

/// <summary>
/// BNCQ1011 fires on each value a marked parameter is given that is not one of its key class's constants, named, and
/// on a marked method made into a delegate; and stays silent on a named constant reached by each path the rule
/// follows, on a parameter marked with the same class, and wherever the compilation cannot name the attribute.
/// </summary>
public sealed class HelperKeyTests
{
    /// <summary>The attribute as a consumer declares it, once, in its own source.</summary>
    internal const string Attribute = """
        namespace Bennewitz.Ninja
        {
            [System.AttributeUsage(System.AttributeTargets.Parameter)]
            internal sealed class ResourceKeyAttribute : System.Attribute
            {
                public ResourceKeyAttribute(System.Type keys) => Keys = keys;

                public System.Type Keys { get; }
            }
        }
        """;

    private const string Helper = """
        public static class DialogColors
        {
            public const string Accent = "Dialog.Accent";
            public const string Fill = "Dialog.Fill";

            public static string Brush([Bennewitz.Ninja.ResourceKey(typeof(DialogColors))] string key) => key;
        }

        public static class Other
        {
            public const string Accent = "Other.Accent";
            public static readonly string Field = "Other.Field";

            public static string Property => "Other.Property";

            public static string Make() => "Other.Make";
        }
        """;

    private static Task Run(string source) => RuleTest<HelperKeyAnalyzer>.Run(source + "\n" + Helper + "\n" + Attribute);

    /// <summary>
    /// A literal that equals a key, which <c>BNAQ1011</c> passes, a constant of another class, a field, a property, a
    /// call's result, an interpolated and a concatenated string, an element of an array, a <c>foreach</c> variable, a
    /// local a pattern sets, and <c>null</c>.
    /// </summary>
    [Fact]
    public async Task Each_value_that_is_not_a_named_constant_of_the_key_class_fires() =>
        await Run("""
            internal static class Uses
            {
                public static void All(string[] keys, int n, object boxed)
                {
                    DialogColors.Brush({|BNCQ1011:"Dialog.Accent"|});
                    DialogColors.Brush({|BNCQ1011:Other.Accent|});
                    DialogColors.Brush({|BNCQ1011:Other.Field|});
                    DialogColors.Brush({|BNCQ1011:Other.Property|});
                    DialogColors.Brush({|BNCQ1011:Other.Make()|});
                    DialogColors.Brush({|BNCQ1011:$"Dialog.{n}"|});
                    DialogColors.Brush({|BNCQ1011:"Dialog." + n|});
                    DialogColors.Brush({|BNCQ1011:keys[0]|});
                    foreach (string key in keys)
                    {
                        DialogColors.Brush({|BNCQ1011:key|});
                    }

                    if (boxed is string text)
                    {
                        DialogColors.Brush({|BNCQ1011:text|});
                    }

                    DialogColors.Brush({|BNCQ1011:null|});
                }
            }
            """);

    /// <summary>
    /// A key that comes through a parameter whose callers the compilation cannot all see: a lambda's, a method's visible
    /// outside the assembly, one that implements an interface or overrides another, and one made into a delegate.
    /// </summary>
    [Fact]
    public async Task A_parameter_whose_callers_the_compilation_cannot_all_see_fires() =>
        await Run("""
            using System;

            public interface IPaint
            {
                string Paint(string key);
            }

            public abstract class Painter
            {
                internal abstract string Fill(string key);
            }

            public sealed class Visible : Painter, IPaint
            {
                public static string Show(string key) => DialogColors.Brush({|BNCQ1011:key|});

                string IPaint.Paint(string key) => DialogColors.Brush({|BNCQ1011:key|});

                internal override string Fill(string key) => DialogColors.Brush({|BNCQ1011:key|});
            }

            internal static class Delegated
            {
                public static void Use()
                {
                    Func<string, string> lambda = key => DialogColors.Brush({|BNCQ1011:key|});
                    Func<string, string> made = Paint;
                    Paint(DialogColors.Accent);
                }

                private static string Paint(string key) => DialogColors.Brush({|BNCQ1011:key|});
            }
            """);

    /// <summary>A private method that nothing calls gives its parameter no value the rule can show to be a key.</summary>
    [Fact]
    public async Task A_parameter_no_call_gives_a_value_fires() =>
        await Run("""
            internal static class Unused
            {
                private static string Header(string colour) => DialogColors.Brush({|BNCQ1011:colour|});
            }
            """);

    /// <summary>A marked method made into a delegate is reported where it is made, since no call shows its keys.</summary>
    [Fact]
    public async Task A_marked_method_made_into_a_delegate_fires() =>
        await Run("""
            using System;

            internal static class Made
            {
                public static Func<string, string> Paint() => {|BNCQ1011:DialogColors.Brush|};
            }
            """);

    /// <summary>A parameter marked with another key class gives that class's keys, which are not this one's.</summary>
    [Fact]
    public async Task A_parameter_marked_with_another_class_fires() =>
        await Run("""
            internal static class Crossed
            {
                public static string Paint([Bennewitz.Ninja.ResourceKey(typeof(Other))] string key) => DialogColors.Brush({|BNCQ1011:key|});
            }
            """);

    /// <summary>
    /// A named constant of the key class, directly and through each path the rule follows: a local, a constant local, a
    /// conditional, <c>??</c>, a switch expression, a deconstructed tuple and a tuple's named element, a parameter set
    /// again, a private method's callers, and a parameter marked with the same class, whose own callers are checked
    /// where they call.
    /// </summary>
    [Fact]
    public async Task A_named_constant_reached_by_each_path_the_rule_follows_stays_silent() =>
        await Run("""
            internal static class Clean
            {
                public static void Paths(bool dark, int kind)
                {
                    DialogColors.Brush(DialogColors.Accent);

                    string local = DialogColors.Fill;
                    DialogColors.Brush(local);

                    const string Same = DialogColors.Accent;
                    DialogColors.Brush(Same);

                    DialogColors.Brush(dark ? DialogColors.Accent : DialogColors.Fill);

                    string? maybe = DialogColors.Accent;
                    DialogColors.Brush(maybe ?? DialogColors.Fill);

                    DialogColors.Brush(kind switch { 0 => DialogColors.Accent, _ => DialogColors.Fill });

                    (string glyph, string colour) = dark ? ("+", DialogColors.Accent) : ("-", DialogColors.Fill);
                    DialogColors.Brush(colour);

                    var pair = (Glyph: "*", Colour: DialogColors.Fill);
                    DialogColors.Brush(pair.Colour);

                    Header(DialogColors.Accent);
                    Header(DialogColors.Fill);
                    Reset(DialogColors.Fill);
                    Marked(DialogColors.Accent);
                }

                private static string Header(string colour) => DialogColors.Brush(colour);

                private static string Reset(string colour)
                {
                    colour = DialogColors.Accent;
                    return DialogColors.Brush(colour);
                }

                private static string Marked([Bennewitz.Ninja.ResourceKey(typeof(DialogColors))] string key) => DialogColors.Brush(key);
            }
            """);

    /// <summary>A conditional with a literal arm fires, and so does a private method's caller that passes one.</summary>
    [Fact]
    public async Task One_wrong_value_among_right_ones_fires() =>
        await Run("""
            internal static class Mixed
            {
                public static void Paths(bool dark)
                {
                    DialogColors.Brush({|BNCQ1011:dark ? DialogColors.Accent : "Dialog.Fill"|});
                    Header(DialogColors.Accent);
                    Header("Dialog.Fill");
                }

                private static string Header(string colour) => DialogColors.Brush({|BNCQ1011:colour|});
            }
            """);

    /// <summary>A key passed down through eight private methods is followed to its constant; through nine it is not.</summary>
    [Fact]
    public async Task A_path_eight_callers_deep_is_followed_and_nine_is_reported() =>
        await Run("""
            internal static class Deep
            {
                public static void Start()
                {
                    A1(DialogColors.Accent);
                    B1(DialogColors.Accent);
                }

                private static string A1(string key) => A2(key);
                private static string A2(string key) => A3(key);
                private static string A3(string key) => A4(key);
                private static string A4(string key) => A5(key);
                private static string A5(string key) => A6(key);
                private static string A6(string key) => A7(key);
                private static string A7(string key) => A8(key);
                private static string A8(string key) => DialogColors.Brush(key);

                private static string B1(string key) => B2(key);
                private static string B2(string key) => B3(key);
                private static string B3(string key) => B4(key);
                private static string B4(string key) => B5(key);
                private static string B5(string key) => B6(key);
                private static string B6(string key) => B7(key);
                private static string B7(string key) => B8(key);
                private static string B8(string key) => B9(key);
                private static string B9(string key) => DialogColors.Brush({|BNCQ1011:key|});
            }
            """);

    /// <summary>The message names the helper, the key class, and each value with where it arises.</summary>
    [Fact]
    public async Task The_message_names_each_value_and_where_it_arises()
    {
        string source = """
            internal static class Named
            {
                public static void Use()
                {
                    Header("Dialog.Fill");
                }

                private static string Header(string colour) => DialogColors.Brush(colour);
            }
            """ + "\n" + Helper + "\n" + Attribute;

        Plain.Run run = await Plain.Analyze(new HelperKeyAnalyzer(), source, await Plain.Net80());

        Assert.Empty(run.Errors);
        string message = Assert.Single(run.Diagnostics).GetMessage(System.Globalization.CultureInfo.InvariantCulture);
        Assert.StartsWith(
            "DialogColors.Brush's parameter 'key' takes DialogColors's keys, but the key given here can be the literal \"Dialog.Fill\" (Test0.cs:5). Name one of DialogColors's constants",
            message,
            StringComparison.Ordinal);
    }

    /// <summary>The message says why a parameter's callers were not followed.</summary>
    [Fact]
    public async Task The_message_says_why_a_parameter_is_not_followed()
    {
        string source = """
            using System;

            public interface IPaint
            {
                string Paint(string key);
            }

            public sealed class Visible
            {
                public static string Show(string key) => DialogColors.Brush(key);
            }

            internal sealed class Implemented : IPaint
            {
                public string Paint(string key) => DialogColors.Brush(key);
            }

            internal static class Lambdas
            {
                public static Func<string, string> Make() => key => DialogColors.Brush(key);
            }
            """ + "\n" + Helper + "\n" + Attribute;

        Plain.Run run = await Plain.Analyze(new HelperKeyAnalyzer(), source, await Plain.Net80());

        Assert.Empty(run.Errors);
        string[] messages = [.. run.Diagnostics.Select(finding => finding.GetMessage(System.Globalization.CultureInfo.InvariantCulture))];
        Assert.Equal(3, messages.Length);
        Assert.Contains(messages, message => message.Contains("the parameter Visible.Show(key), of a method visible outside its assembly, so the compilation cannot see every caller", StringComparison.Ordinal));
        Assert.Contains(messages, message => message.Contains("the parameter Implemented.Paint(key), of a method that overrides or implements another", StringComparison.Ordinal));
        Assert.Contains(messages, message => message.Contains("the parameter key of a lambda, which whoever invokes the delegate gives", StringComparison.Ordinal));
    }

    /// <summary>
    /// The attribute, the key class and the helper declared in a referenced assembly, as a test project sees them in the
    /// project it tests: the rule is in scope, and a literal fires where a constant does not.
    /// </summary>
    [Fact]
    public async Task The_attribute_declared_in_a_reference_opens_the_rule()
    {
        Images.Image library = await Images.Compile("Library", Helper + "\n" + Attribute.Replace("internal sealed", "public sealed", StringComparison.Ordinal));
        const string source = """
            internal static class Consumer
            {
                public static void Use()
                {
                    DialogColors.Brush(DialogColors.Accent);
                    DialogColors.Brush("Dialog.Fill");
                }
            }
            """;

        Plain.Run run = await Plain.Analyze(new HelperKeyAnalyzer(), source, [.. await Plain.Net80(), library.Reference]);

        Assert.Empty(run.Errors);
        Diagnostic finding = Assert.Single(run.Diagnostics);
        Assert.Equal(6, finding.Location.GetLineSpan().StartLinePosition.Line + 1);
    }

    [Fact]
    public async Task A_suppressed_finding_stays_silent() =>
        await Run("""
            internal static class Suppressed
            {
            #pragma warning disable BNCQ1011 // The fixture passes a bad key on purpose.
                public static string Use() => DialogColors.Brush("Dialog.Fill");
            #pragma warning restore BNCQ1011
            }
            """);

    /// <summary>A call in a file a tool wrote is not reported, by its header or by its name.</summary>
    [Fact]
    public async Task Generated_code_is_not_reported()
    {
        const string header = """
            // <auto-generated/>
            internal static class ByHeader
            {
                public static string Use() => DialogColors.Brush("Dialog.Fill");
            }
            """;
        const string named = """
            internal static class ByName
            {
                public static string Use() => DialogColors.Brush("Dialog.Fill");
            }
            """;

        Plain.Run run = await Plain.Analyze(
            new HelperKeyAnalyzer(),
            [("/Header.cs", header), ("/Named.g.cs", named), ("/Helper.cs", Helper + "\n" + Attribute)],
            await Plain.Net80());

        Assert.Empty(run.Errors);
        Assert.Empty(run.Diagnostics);
        Assert.True(run.Registrations > 0, "The rule registered nothing, so its silence proves nothing.");
    }

    private const string Literal = """
        internal static class Uses
        {
            public static string Use() => DialogColors.Brush("Dialog.Fill");
        }
        """;

    /// <summary>On by default, as a warning, by plans/00013 decision 1.</summary>
    [Fact]
    public async Task By_default_a_wrong_key_is_a_warning()
    {
        Plain.Run run = await Plain.Analyze(new HelperKeyAnalyzer(), Literal + "\n" + Helper + "\n" + Attribute, await Plain.Net80());

        Assert.Empty(run.Errors);
        Diagnostic finding = Assert.Single(run.Diagnostics);
        Assert.Equal(HelperKeyAnalyzer.Id, finding.Id);
        Assert.Equal(DiagnosticSeverity.Warning, finding.Severity);
    }

    /// <summary>
    /// Where the compilation cannot name the attribute, nothing is registered: here an attribute of the same name in
    /// another namespace marks the parameter.
    /// </summary>
    [Fact]
    public async Task Where_the_compilation_cannot_name_the_attribute_the_rule_registers_nothing()
    {
        string elsewhere = Attribute.Replace("namespace Bennewitz.Ninja", "namespace Elsewhere", StringComparison.Ordinal);
        string helper = Helper.Replace("Bennewitz.Ninja.ResourceKey", "Elsewhere.ResourceKey", StringComparison.Ordinal);

        Plain.Run inert = await Plain.Analyze(new HelperKeyAnalyzer(), Literal + "\n" + helper + "\n" + elsewhere, await Plain.Net80());
        Plain.Run control = await Plain.Analyze(new HelperKeyAnalyzer(), Literal + "\n" + Helper + "\n" + Attribute, await Plain.Net80());

        Assert.Empty(inert.Errors);
        Assert.Equal(0, inert.Registrations);
        Assert.Empty(inert.Diagnostics);
        Assert.Empty(control.Errors);
        Assert.True(control.Registrations > 0, "In scope, the rule registered nothing, so a zero proves nothing.");
        Assert.Single(control.Diagnostics);
    }
}
