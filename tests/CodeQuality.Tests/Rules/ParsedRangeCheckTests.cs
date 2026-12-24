using Bennewitz.Ninja.CodeQuality.Rules;
using Microsoft.CodeAnalysis;

namespace CodeQuality.Tests.Rules;

/// <summary>
/// BNCQ1016 fires on a range check of a value parsed in the same body, and on no value that something
/// may have refused NaN of, none that is not parsed, and no running minimum or maximum.
/// </summary>
public sealed class ParsedRangeCheckTests
{
    private static Task Run(string body) =>
        RuleTest<ParsedRangeCheckAnalyzer>.Run($$"""
            using System;
            using System.Globalization;

            public sealed class Settings
            {
                private double _largest;

                public double Seconds { get; private set; } = 5;

                private static double Sane(double value) => double.IsFinite(value) ? value : 5;

                public double Read(string text, string other, double minimum)
                {
                    {{body}}
                }

                public double Largest => _largest;
            }
            """);

    /// <summary>Each framework spelling of the check, measured to give NaN back.</summary>
    [Theory]
    [InlineData("Math.{|BNCQ1016:Clamp|}(value, 1, 30)")]
    [InlineData("Math.{|BNCQ1016:Max|}(value, minimum)")]
    [InlineData("Math.{|BNCQ1016:Min|}(30, value)")]
    [InlineData("double.{|BNCQ1016:Clamp|}(value, 1, 30)")]
    [InlineData("double.{|BNCQ1016:Max|}(1, value)")]
    [InlineData("Math.Min(Math.{|BNCQ1016:Max|}(value, 1), 30)")]
    [InlineData("(int)Math.{|BNCQ1016:Clamp|}((value), 1, 30)")]
    public Task Each_range_check_of_a_parsed_value_fires(string check) =>
        Run($"return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) ? {check} : 5;");

    [Fact]
    public Task A_float_is_read_too() =>
        Run("""
            if (!float.TryParse(text, out float value)) { return 5; }
            return MathF.{|BNCQ1016:Max|}(value, 1f) + Math.{|BNCQ1016:Clamp|}(value, 1f, 30f);
            """);

    /// <summary>Each way a parsed value reaches the check inside one body.</summary>
    [Theory]
    [InlineData("return Math.{|BNCQ1016:Clamp|}(double.Parse(text), 1, 30);")]
    [InlineData("double value = double.Parse(text); return Math.{|BNCQ1016:Clamp|}(value, 1, 30);")]
    [InlineData("double value; if (!double.TryParse(text, out value)) { value = 5; } return Math.{|BNCQ1016:Clamp|}(value, 1, 30);")]
    [InlineData("return Math.{|BNCQ1016:Clamp|}(double.TryParse(text, out var value) ? value : 5, 1, 30);")]
    [InlineData("return Math.{|BNCQ1016:Clamp|}(!double.TryParse(text, out var value) ? 5 : value, 1, 30);")]
    [InlineData("double value = double.TryParse(text, out var read) ? read : 5; return Math.{|BNCQ1016:Clamp|}(value, 1, 30);")]
    [InlineData("float value = float.Parse(text); return Math.{|BNCQ1016:Clamp|}(value, 1.0, 30.0);")]
    [InlineData("if (double.TryParse(text, out var value)) { Seconds = Math.{|BNCQ1016:Clamp|}(value, 1, 30); } return Seconds;")]
    public Task Each_way_from_the_text_to_the_check_fires(string body) => Run(body);

    /// <summary>A test that refuses infinity alone, or tests another value, refuses no NaN of this one.</summary>
    [Theory]
    [InlineData("double value = double.Parse(text); if (double.IsInfinity(value)) { return 5; } return Math.{|BNCQ1016:Clamp|}(value, 1, 30);")]
    [InlineData("double value = double.Parse(text); if (double.IsNaN(minimum)) { return 5; } return Math.{|BNCQ1016:Max|}(value, minimum);")]
    [InlineData("double value = double.Parse(text); if (value != 0) { return 5; } return Math.{|BNCQ1016:Clamp|}(value, 1, 30);")]
    [InlineData("double value = double.Parse(text); if (minimum > 0) { return 5; } return Math.{|BNCQ1016:Clamp|}(value, 1, 30);")]
    public Task A_test_that_refuses_no_NaN_of_it_changes_nothing(string body) => Run(body);

    /// <summary>The fix, and every other test that may refuse NaN.</summary>
    [Theory]
    [InlineData("return double.TryParse(text, out var value) && double.IsFinite(value) ? Math.Clamp(value, 1, 30) : 5;")]
    [InlineData("double value = double.Parse(text); if (double.IsNaN(value)) { return 5; } return Math.Clamp(value, 1, 30);")]
    [InlineData("double value = double.Parse(text); if (!double.IsNormal(value)) { return 5; } return Math.Clamp(value, 1, 30);")]
    [InlineData("double value = double.Parse(text); if (value is double.NaN) { return 5; } return Math.Clamp(value, 1, 30);")]
    [InlineData("double value = double.Parse(text); if (value is not (>= 0 and <= 99)) { return 5; } return Math.Clamp(value, 1, 30);")]
    [InlineData("double value = double.Parse(text); if (!(value >= 0)) { return 5; } return Math.Clamp(value, 1, 30);")]
    [InlineData("double value = double.Parse(text); if (0 < value) { return Math.Clamp(value, 1, 30); } return 5;")]
    [InlineData("double value = double.Parse(text); if (value != value) { return 5; } return Math.Clamp(value, 1, 30);")]
    [InlineData("double value = double.TryParse(text, out var read) && double.IsFinite(read) ? read : 5; return Math.Clamp(value, 1, 30);")]
    public Task A_test_that_may_refuse_NaN_stays_silent(string body) => Run(body);

    /// <summary>The result tested, instead of the value.</summary>
    [Theory]
    [InlineData("double result = Math.Clamp(double.Parse(text), 1, 30); return double.IsNaN(result) ? 5 : result;")]
    [InlineData("return double.IsFinite(Math.Clamp(double.Parse(text), 1, 30)) ? 1 : 5;")]
    public Task A_test_of_the_result_stays_silent(string body) => Run(body);

    [Fact]
    public Task A_value_a_method_gave_back_stays_silent() =>
        Run("double value = double.Parse(text); value = Sane(value); return Math.Clamp(value, 1, 30);");

    /// <summary>The framework's own arithmetic keeps NaN, so a value it gave back is still followed.</summary>
    [Fact]
    public Task A_value_the_frameworks_arithmetic_gave_back_fires() =>
        Run("double value = double.Parse(text); value = Math.Abs(value); return Math.{|BNCQ1016:Clamp|}(value, 1, 30);");

    /// <summary>What holds no parsed value, a parsed bound of <c>Clamp</c> and a whole number included.</summary>
    [Theory]
    [InlineData("return Math.Clamp(minimum, 1, 30);")]
    [InlineData("double value = 5; return Math.Clamp(value, 1, 30);")]
    [InlineData("return Math.Clamp(int.Parse(text), 1, 30);")]
    [InlineData("return (double)Math.Clamp(decimal.Parse(text), 1m, 30m);")]
    [InlineData("return int.TryParse(text, out var value) ? Math.Max(value, minimum) : 5;")]
    [InlineData("return Math.Round(double.Parse(text));")]
    public Task What_is_not_a_check_of_a_parsed_value_stays_silent(string body) => Run(body);

    /// <summary>A running minimum or maximum, and the larger of two readings, check no range.</summary>
    [Theory]
    [InlineData("_largest = Math.Max(_largest, double.Parse(text)); return _largest;")]
    [InlineData("double most = 0; double value = double.Parse(text); most = Math.Max(value, most); return most;")]
    [InlineData("return Math.Max(double.Parse(text), double.Parse(other));")]
    public Task A_running_maximum_stays_silent(string body) => Run(body);

    /// <summary>
    /// The site the rule began from, in this repository's own names: the parsed value crosses a helper
    /// and a constructor, so no body holds both ends and the rule does not see it. Its fix is in the
    /// helper.
    /// </summary>
    [Fact]
    public Task A_value_that_crosses_a_method_is_not_followed() =>
        RuleTest<ParsedRangeCheckAnalyzer>.Run("""
            using System;

            public sealed class Options
            {
                public Options(double seconds) => Seconds = Math.Clamp(seconds, 1, 30);

                public double Seconds { get; }

                public static double? Parsed(string text) => double.TryParse(text, out var value) ? value : null;

                public static Options Read(string text) => new Options(Parsed(text) ?? 5);
            }
            """);

    [Fact]
    public async Task The_message_names_the_check_and_the_type_to_ask()
    {
        Plain.Run run = await Plain.Analyze(
            new ParsedRangeCheckAnalyzer(),
            "public static class S { public static float Read(string text) => System.Math.Clamp(float.Parse(text), 1f, 30f); }",
            await Plain.Net80());

        Diagnostic finding = Assert.Single(run.Diagnostics);
        Assert.Equal(DiagnosticSeverity.Warning, finding.Severity);
        Assert.Contains("'Clamp' gives NaN back", finding.GetMessage(), StringComparison.Ordinal);
        Assert.Contains("Test float.IsFinite", finding.GetMessage(), StringComparison.Ordinal);
    }

    [Fact]
    public Task Generated_code_is_not_analyzed() =>
        RuleTest<ParsedRangeCheckAnalyzer>.Run("""
            // <auto-generated/>
            public static class S { public static double Read(string text) => System.Math.Clamp(double.Parse(text), 1, 30); }
            """);

    /// <summary>A compilation that cannot name <c>System.Math</c> registers nothing.</summary>
    [Fact]
    public async Task Without_System_Math_the_rule_registers_nothing()
    {
        const string Source = "public static class S { public static double Read(string text) => System.Math.Clamp(double.Parse(text), 1, 30); }";

        Plain.Run inert = await Plain.Analyze(new ParsedRangeCheckAnalyzer(), Source, []);
        Plain.Run control = await Plain.Analyze(new ParsedRangeCheckAnalyzer(), Source, await Plain.Net80());

        Assert.Equal(0, inert.Registrations);
        Assert.Empty(inert.Diagnostics);
        Assert.Empty(control.Errors);
        Assert.True(control.Registrations > 0, "In scope, the rule registered nothing, so a zero proves nothing.");
        Assert.Single(control.Diagnostics);
    }
}
