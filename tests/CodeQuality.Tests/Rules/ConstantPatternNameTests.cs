using System.Collections.Immutable;
using Bennewitz.Ninja.CodeQuality.Rules;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;

namespace CodeQuality.Tests.Rules;

/// <summary>
/// BNCQ1021 fires on a pattern whose bare name is a constant while a type of that name could be tested for, and stays
/// silent where the name is the type, where the constant is qualified, and where the value could never be of the type.
/// </summary>
public sealed class ConstantPatternNameTests
{
    private const string Types = """

        public class Marker { }
        public class Other { }
        public interface IPart { }
        public struct Size { }
        public static class Tool { }
        public class Box<T> { }
        public static class Names
        {
            public const string Marker = "marker";
        }
        """;

    private static Task Run(string body) => Run("const string Marker = \"marker\";", body);

    private static Task Run(string members, string body) =>
        RuleTest<ConstantPatternNameAnalyzer>.Run($$"""
            using System;

            public class Checks
            {
                private {{members}}

                public void Check(object o, string text, bool flag)
                {
            {{body}}
                }
            }
            """ + Types);

    /// <summary>Every place a pattern takes a constant before a type: under <c>not</c>, in <c>or</c> and <c>and</c>, an arm, a case, a property.</summary>
    [Fact]
    public async Task A_constant_taken_for_a_type_fires() =>
        await Run("""
                    flag = o is not {|BNCQ1021:Marker|};
                    flag = o is {|BNCQ1021:Marker|} or Other;
                    flag = o is Other or {|BNCQ1021:Marker|};
                    flag = o is not null and {|BNCQ1021:Marker|};
                    flag = o is not ({|BNCQ1021:Marker|});
                    flag = o is ({|BNCQ1021:Marker|});
                    flag = o is {|BNCQ1021:Marker|} and not null;
                    flag = (o, text) is ({|BNCQ1021:Marker|}, _);
                    dynamic late = o;
                    flag = late is not {|BNCQ1021:Marker|};
                    flag = new Tuple<object>(o) is { Item1: {|BNCQ1021:Marker|} };
                    int arm = o switch { {|BNCQ1021:Marker|} => 1, _ => 0 };
                    switch (o)
                    {
                        case {|BNCQ1021:Marker|}:
                            break;
                    }

                    switch (o)
                    {
                        case {|BNCQ1021:Marker|} when flag:
                            break;
                    }
            """);

    /// <summary>The type alone after <c>is</c>, one with a designation or braces, and either name qualified, say which is meant.</summary>
    [Fact]
    public async Task A_name_that_says_which_it_is_is_silent() =>
        await Run("""
                    flag = o is Marker;
                    flag = o is Marker found;
                    flag = o is not Marker { };
                    int named = o switch { Marker m => 1, _ => 0 };
                    switch (o)
                    {
                        case Marker m:
                            break;
                    }

                    flag = o is global::Marker;
                    flag = o is not global::Marker;
                    flag = o is not Names.Marker;
                    flag = o is not Checks.Marker;
                    flag = o is not "marker";
                    flag = o is not Other;
                    flag = o is not (Other);
            """);

    /// <summary>A constant with no type of its name, or only a generic or a static one, which no pattern could name.</summary>
    [Theory]
    [InlineData("const string Label = \"a\";", "flag = o is not Label;")]
    [InlineData("const string Box = \"a\";", "flag = o is not Box;")]
    [InlineData("const string Tool = \"a\";", "flag = o is not Tool;")]
    [InlineData("const string System = \"a\";", "flag = o is not System;")]
    public async Task A_constant_no_type_shares_its_name_with_is_silent(string members, string body) => await Run(members, body);

    /// <summary>A value that can never be of the type, or always is, is not tested for it.</summary>
    [Fact]
    public async Task A_value_that_cannot_be_of_the_type_is_silent() =>
        await Run("""
                    flag = text is not Marker;
                    int arm = text switch { Marker => 1, _ => 0 };
                    switch (text)
                    {
                        case Marker:
                            break;
                    }
            """);

    /// <summary>A type parameter whose constraint is the type always is one, and the constant can only be a null.</summary>
    [Fact]
    public async Task A_type_parameter_that_always_is_the_type_is_silent() =>
        await RuleTest<ConstantPatternNameAnalyzer>.Run("""
            public class Checks
            {
                private const Marker Marker = null;

                public bool Check<T>(T value) where T : Marker => value is not Marker;
            }
            """ + Types);

    /// <summary>A nullable enum given a constant of its own name can be nothing but that enum.</summary>
    [Fact]
    public async Task A_nullable_value_of_the_constants_own_type_is_silent() =>
        await Run("const DayOfWeek DayOfWeek = global::System.DayOfWeek.Friday;", "DayOfWeek? day = null; flag = day is not DayOfWeek;");

    /// <summary>An interface and a struct are types a value may be, and a constant may be a local, a number, a null or an enum's.</summary>
    [Theory]
    [InlineData("const string IPart = \"a\";", "flag = o is not {|BNCQ1021:IPart|};")]
    [InlineData("const int Size = 4;", "flag = o is not {|BNCQ1021:Size|};")]
    [InlineData("const DayOfWeek DayOfWeek = global::System.DayOfWeek.Friday;", "flag = o is not {|BNCQ1021:DayOfWeek|};")]
    [InlineData("const int Unused = 4;", "const string Marker = \"b\"; flag = o is not {|BNCQ1021:Marker|};")]
    [InlineData("const Marker Marker = null;", "flag = o is not {|BNCQ1021:Marker|};")]
    public async Task Any_constant_and_any_type_a_value_may_be_fires(string members, string body) => await Run(members, body);

    /// <summary>A base's constant, one a <c>using static</c> brings, and the value a type parameter stands for.</summary>
    [Fact]
    public async Task A_constant_from_elsewhere_and_a_type_parameter_fire() =>
        await RuleTest<ConstantPatternNameAnalyzer>.Run("""
            using static Names;

            public class Base
            {
                protected const string Other = "other";
            }

            public class Checks : Base
            {
                public bool Inherited(object o) => o is not {|BNCQ1021:Other|};
                public bool Generic<T>(T value) => value is not {|BNCQ1021:Other|};
                public bool Constrained<T>(T value) where T : IPart => value is not {|BNCQ1021:Other|};
            }

            namespace Apart
            {
                public class Marker { }

                public class Imported
                {
                    public bool Check(object o) => o is not Marker;
                }
            }
            """ + Types);

    private const string Shadowed = """
        public class Marker { }

        public class Checks
        {
            private const string Marker = "a\"b";

            public bool Check(object o) => o is not Marker;
        }
        """;

    /// <summary>On by default, as a warning that names the constant's value and the type, and writes the mend.</summary>
    [Fact]
    public async Task By_default_it_is_a_warning_that_names_both()
    {
        Plain.Run run = await Plain.Analyze(new ConstantPatternNameAnalyzer(), Shadowed, await Plain.Net80());

        Assert.Empty(run.Errors);
        Diagnostic finding = Assert.Single(run.Diagnostics);
        Assert.Equal(ConstantPatternNameAnalyzer.Id, finding.Id);
        Assert.Equal(DiagnosticSeverity.Warning, finding.Severity);
        Assert.StartsWith("'Marker' is the constant \"a\\\"b\" here and not the type Marker, so", finding.GetMessage(), StringComparison.Ordinal);
        Assert.Contains("'Marker { }'", finding.GetMessage(), StringComparison.Ordinal);
    }

    /// <summary>Below C# 9 a bare type is no pattern, so nothing is registered.</summary>
    [Theory]
    [InlineData(LanguageVersion.CSharp8, 0)]
    [InlineData(LanguageVersion.CSharp9, 1)]
    public async Task Below_csharp_9_the_rule_registers_nothing(LanguageVersion version, int expected)
    {
        SyntaxTree tree = CSharpSyntaxTree.ParseText(Shadowed, new CSharpParseOptions(version), cancellationToken: TestContext.Current.CancellationToken);
        CSharpCompilation compilation = CSharpCompilation.Create("Test", [tree], await Plain.Net80(), new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        ConstantPatternNameAnalyzer rule = new();
        CompilationWithAnalyzers run = compilation.WithAnalyzers(ImmutableArray.Create<DiagnosticAnalyzer>(rule));

        int actions = (await run.GetAnalyzerTelemetryInfoAsync(rule, TestContext.Current.CancellationToken)).SyntaxNodeActionsCount;

        Assert.Equal(expected, actions);
    }
}
