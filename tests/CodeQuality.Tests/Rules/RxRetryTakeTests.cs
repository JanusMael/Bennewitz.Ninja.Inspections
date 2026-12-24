using Bennewitz.Ninja.CodeQuality.Rules;
using Microsoft.CodeAnalysis;

namespace CodeQuality.Tests.Rules;

/// <summary>
/// BNCQ1019 fires on a <c>Take</c> by count that ends what <c>RetryWhen</c>'s function returns, and on
/// no limit that lets the last try finish, no other <c>Take</c>, and no other operator.
/// </summary>
public sealed class RxRetryTakeTests
{
    private static Task Run(string function) =>
        Rx.Run<RxRetryTakeAnalyzer>($$"""
            using System;
            using System.Reactive.Concurrency;
            using System.Reactive.Linq;

            public static class Retrying
            {
                public static IObservable<string> Read(IObservable<string> source, TimeSpan wait, IScheduler pool, int n) =>
                    source.RetryWhen({{function}});
            }
            """);

    /// <summary>Each chain measured to cut a last try that waits.</summary>
    [Theory]
    [InlineData("f => f.{|BNCQ1019:Take|}(n)")]
    [InlineData("f => f.{|BNCQ1019:Take|}(2).Delay(wait, pool)")]
    [InlineData("f => f.Delay(wait, pool).{|BNCQ1019:Take|}(2)")]
    [InlineData("f => f.Select(e => e.Message).{|BNCQ1019:Take|}(2).Delay(wait, pool)")]
    [InlineData("f => f.{|BNCQ1019:Take|}(2).SelectMany(_ => Observable.Timer(wait, pool))")]
    [InlineData("f => f.{|BNCQ1019:Take|}(2).Do(_ => { }).Where(_ => true).ObserveOn(pool)")]
    [InlineData("f => { return f.{|BNCQ1019:Take|}(2).Delay(wait, pool); }")]
    [InlineData("delegate (IObservable<Exception> f) { return f.{|BNCQ1019:Take|}(2); }")]
    public Task Each_chain_that_Take_ends_fires_at_Take(string function) => Run(function);

    /// <summary>
    /// The fix; <c>TakeWhile</c>, right under a longer-lived sequence; and each limit measured to let
    /// the last try finish, or that the rule does not read.
    /// </summary>
    [Theory]
    [InlineData("f => f.SelectMany((e, i) => i < n ? Observable.Timer(wait, pool) : Observable.Throw<long>(e))")]
    [InlineData("f => f.TakeWhile((_, i) => i < 2).Delay(wait, pool)")]
    [InlineData("f => f.Take(2).Select(_ => 0L).Delay(wait, pool).Concat(f.SelectMany(e => Observable.Throw<long>(e)))")]
    [InlineData("f => f.Take(2).Select(_ => 0L).Merge(Observable.Never<long>())")]
    [InlineData("f => f.Zip(Observable.Range(1, 2), (e, i) => i).SelectMany(_ => Observable.Timer(wait, pool))")]
    [InlineData("f => f.SelectMany((e, i) => i < 2 ? Observable.Timer(wait, pool).Take(1) : Observable.Throw<long>(e))")]
    [InlineData("f => f.Take(wait, pool)")]
    [InlineData("f => f.Delay(wait, pool)")]
    [InlineData("f => source.Take(2)")]
    [InlineData("f => Observable.Range(1, 3).Take(2)")]
    [InlineData("f => { Func<IObservable<Exception>> limited = () => { return f.Take(2); }; return f; }")]
    public Task A_limit_that_does_not_cut_the_last_try_stays_silent(string function) => Run(function);

    /// <summary>A <c>Take</c> outside <c>RetryWhen</c>, and a method of one's own by that name.</summary>
    [Fact]
    public Task Another_Take_and_another_RetryWhen_stay_silent() =>
        Rx.Run<RxRetryTakeAnalyzer>("""
            using System;
            using System.Reactive.Linq;

            public static class Mine
            {
                public static IObservable<T> RetryWhen<T>(IObservable<T> source, Func<IObservable<Exception>, IObservable<Exception>> when) => source;

                public static IObservable<int> First(IObservable<int> source) => source.Retry(3).Take(2);

                public static IObservable<int> Own(IObservable<int> source) => Mine.RetryWhen(source, f => f.Take(2));
            }
            """);

    /// <summary>
    /// The site the rule began from, in this repository's own names. SAFE as it stood: its source
    /// answers at once, so the last try was over before <c>Take</c> could end it. It became a fault
    /// when the retry had to cover a wait too.
    /// </summary>
    [Fact]
    public Task The_real_site_fires() =>
        Rx.Run<RxRetryTakeAnalyzer>("""
            using System;
            using System.Reactive.Concurrency;
            using System.Reactive.Linq;

            public static class Jumping
            {
                private const int Reads = 5;

                public static IObservable<long> Position(Func<long> read, Action<Exception>? onFailed, TimeSpan between, IScheduler scheduler) =>
                    Observable.Defer(() => Observable.Return(read()))
                        .Do(_ => { }, error => onFailed?.Invoke(error))
                        .RetryWhen(failures => failures.{|BNCQ1019:Take|}(Reads - 1).Delay(between, scheduler));
            }
            """);

    private const string Source = """
        using System;
        using System.Reactive.Linq;
        public static class S { public static IObservable<int> Read(IObservable<int> source) => source.RetryWhen(f => f.Take(2)); }
        """;

    [Fact]
    public Task Generated_code_is_not_analyzed() => Rx.Run<RxRetryTakeAnalyzer>("// <auto-generated/>\n" + Source);

    /// <summary>Where the compilation cannot name <c>System.Reactive.Linq.Observable</c>, nothing is registered.</summary>
    [Fact]
    public async Task Without_System_Reactive_the_rule_registers_nothing()
    {
        Plain.Run inert = await Plain.Analyze(new RxRetryTakeAnalyzer(), Source, await Plain.Net80());
        Plain.Run control = await Plain.Analyze(new RxRetryTakeAnalyzer(), Source, await Rx.References());

        Assert.Equal(0, inert.Registrations);
        Assert.Empty(inert.Diagnostics);
        Assert.Empty(control.Errors);
        Assert.True(control.Registrations > 0, "In scope, the rule registered nothing, so a zero proves nothing.");
        Assert.Equal(DiagnosticSeverity.Warning, Assert.Single(control.Diagnostics).Severity);
    }
}
