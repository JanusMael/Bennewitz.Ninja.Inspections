using Bennewitz.Ninja.CodeQuality.Rules;
using Microsoft.CodeAnalysis;

namespace CodeQuality.Tests.Rules;

/// <summary>
/// BNCQ1018 fires on a <c>Nullable&lt;T&gt;</c> field read through <c>.Value</c> after <c>??=</c> filled
/// it, unless one lock holds both; and it is off until it is asked for.
/// </summary>
public sealed class NullableReadAgainTests
{
    private static Task Run(string members) =>
        RuleTest<NullableReadAgainAnalyzer>.Run($$"""
            using System;
            using System.Threading;

            public sealed class Cache
            {
                private readonly object _gate = new();
                private readonly object _other = new();
                private long? _origin;
                private static int? s_count;
                [ThreadStatic] private static int? t_count;
                private string? _name;
                private long? Kept { get; set; }

                public void Reset() { _origin = null; s_count = null; t_count = null; _name = null; Kept = null; }

                {{members}}
            }
            """);

    [Theory]
    [InlineData("public long Get(long line) { _origin ??= line; return _origin.{|BNCQ1018:Value|}; }")]
    [InlineData("public long Get(long line) { this._origin ??= line; return this._origin.{|BNCQ1018:Value|}; }")]
    [InlineData("public static int Get(int count) { s_count ??= count; return s_count.{|BNCQ1018:Value|}; }")]
    [InlineData("public long Get(long line) { if (line > 0) { _origin ??= line; } return _origin.{|BNCQ1018:Value|} + _origin.Value; }")]
    [InlineData("public Func<long, long> Get() => line => { _origin ??= line; return _origin.{|BNCQ1018:Value|}; };")]
    public Task A_field_read_again_fires_at_its_first_Value(string member) => Run(member);

    /// <summary>A lock around one of the two, or a lock of its own around each, leaves the gap.</summary>
    [Theory]
    [InlineData("public long Get(long line) { lock (_gate) { _origin ??= line; } return _origin.{|BNCQ1018:Value|}; }")]
    [InlineData("public long Get(long line) { _origin ??= line; lock (_gate) { return _origin.{|BNCQ1018:Value|}; } }")]
    [InlineData("public long Get(long line) { lock (_gate) { _origin ??= line; } lock (_gate) { return _origin.{|BNCQ1018:Value|}; } }")]
    public Task A_lock_that_does_not_hold_both_changes_nothing(string member) => Run(member);

    [Theory]
    [InlineData("public long Get(long line) { lock (_gate) { _origin ??= line; return _origin.Value; } }")]
    [InlineData("public long Get(long line) { lock (_gate) { lock (_other) { _origin ??= line; } return _origin.Value; } }")]
    public Task One_lock_around_both_stays_silent(string member) => Run(member);

    /// <summary>One read, a read before the fill, and what is no such field.</summary>
    [Theory]
    [InlineData("public long Get(long line) => _origin ??= line;")]
    [InlineData("public long Get(long line) { long value = _origin ?? line; _origin = value; return value; }")]
    [InlineData("public long Get(long line) { long before = _origin.HasValue ? _origin.Value : 0; _origin ??= line; return before; }")]
    [InlineData("public string Get(string name) { _name ??= name; return _name; }")]
    [InlineData("public long Get(long line) { long? local = null; local ??= line; return local.Value; }")]
    [InlineData("public long Get(long line) { Kept ??= line; return Kept.Value; }")]
    [InlineData("public int Get(int count) { t_count ??= count; return t_count.Value; }")]
    [InlineData("public long Get(long line, Cache other) { other._origin ??= line; return other._origin.Value; }")]
    [InlineData("public long Get(long line) { _origin ??= line; return s_count!.Value; }")]
    [InlineData("public Func<long> Get(long line) { _origin ??= line; return () => _origin.Value; }")]
    public Task One_read_or_no_such_field_stays_silent(string member) => Run(member);

    /// <summary>
    /// The site the rule began from, in this repository's own names. Nothing in the type says that
    /// it is shared: its owner calls the getter from a pool thread and the reset from the UI's.
    /// </summary>
    [Fact]
    public Task The_real_site_fires_though_its_type_shows_no_thread() =>
        RuleTest<NullableReadAgainAnalyzer>.Run("""
            public sealed class Finder
            {
                private long? _landed;
                private long? _start;

                public long StartFor(long? selected, long? first)
                {
                    _start ??= _landed ?? selected ?? first ?? -1;
                    return _start.{|BNCQ1018:Value|};
                }

                public void Landed(long position) => _landed = position;

                public void Reset()
                {
                    _landed = null;
                    _start = null;
                }
            }
            """);

    private const string Source = """
        public sealed class Cache
        {
            private long? _origin;
            public long Get(long line) { _origin ??= line; return _origin.Value; }
        }
        """;

    /// <summary>Off, and on where an <c>.editorconfig</c> says so.</summary>
    [Fact]
    public async Task It_is_off_until_it_is_asked_for()
    {
        Plain.Run silent = await Plain.Analyze(new NullableReadAgainAnalyzer(), Source, await Plain.Net80());
        Plain.Run asked = await Plain.Analyze(
            new NullableReadAgainAnalyzer(), Source, await Plain.Net80(), "[*.cs]\ndotnet_diagnostic.BNCQ1018.severity = warning\n");

        Assert.Empty(silent.Diagnostics);
        Diagnostic finding = Assert.Single(asked.Diagnostics);
        Assert.Contains("'_origin' is read again", finding.GetMessage(), StringComparison.Ordinal);
    }

    [Fact]
    public Task Generated_code_is_not_analyzed() =>
        RuleTest<NullableReadAgainAnalyzer>.Run("// <auto-generated/>\n" + Source);

    /// <summary>A compilation with no <c>Nullable&lt;T&gt;</c> registers nothing.</summary>
    [Fact]
    public async Task Without_Nullable_the_rule_registers_nothing()
    {
        const string On = "[*.cs]\ndotnet_diagnostic.BNCQ1018.severity = warning\n";
        Plain.Run inert = await Plain.Analyze(new NullableReadAgainAnalyzer(), Source, [], On);
        Plain.Run control = await Plain.Analyze(new NullableReadAgainAnalyzer(), Source, await Plain.Net80(), On);

        Assert.Equal(0, inert.Registrations);
        Assert.Empty(inert.Diagnostics);
        Assert.Empty(control.Errors);
        Assert.True(control.Registrations > 0, "In scope, the rule registered nothing, so a zero proves nothing.");
        Assert.Single(control.Diagnostics);
    }
}
