using System.Globalization;
using Bennewitz.Ninja.CodeQuality.Rules;
using Microsoft.CodeAnalysis;

namespace CodeQuality.Tests.Rules;

/// <summary>
/// BNCQ1013, by plans/00017: in a console app that calls <c>AppMain.RunConsoleAsync</c>, every use of
/// <c>System.Console</c> outside <c>Main</c>'s own body, every use of <c>Serilog.Log</c>, and every static field that is
/// not <c>const</c>, <c>readonly</c> of an immutable type or marked fires; nothing fires in a file a tool wrote, nor
/// where <c>RunConsoleAsync</c> is never called; and the rule is inert without <c>AppMain</c> and in a test project.
/// </summary>
public sealed class RunStateTests
{
    /// <summary>A stand-in for AppServices' <c>AppMain</c>, named as its own is, with its three entry points.</summary>
    internal const string StandIn = """

        namespace Bennewitz.Ninja.AppServices.EntryPoint
        {
            public static class AppMain
            {
                public static System.Threading.Tasks.Task<int> RunConsoleAsync(System.Func<System.IO.TextWriter, System.Threading.Tasks.Task<int>> run) => run(System.IO.TextWriter.Null);

                public static System.Threading.Tasks.Task<int> RunHostAsync() => System.Threading.Tasks.Task.FromResult(0);

                public static int RunDesktop() => 0;
            }
        }
        """;

    /// <summary>An app's <c>Main</c> that hands its run to <c>RunConsoleAsync</c>.</summary>
    internal const string Program = """

        internal static class Program
        {
            public static System.Threading.Tasks.Task<int> Main() =>
                Bennewitz.Ninja.AppServices.EntryPoint.AppMain.RunConsoleAsync(_ => System.Threading.Tasks.Task.FromResult(0));
        }
        """;

    /// <summary>The mark, declared once in the app as plans/00017 decision 8 declares it.</summary>
    internal const string Mark = """

        namespace Bennewitz.Ninja
        {
            [System.AttributeUsage(System.AttributeTargets.Field)]
            internal sealed class SharedAcrossRunsAttribute(string reason) : System.Attribute
            {
                public string Reason { get; } = reason;
            }
        }
        """;

    /// <summary>Runs the rule over <paramref name="source"/> built as a console app, with Serilog and the stand-in.</summary>
    private static Task Run(string source, Action<RuleTest<RunStateAnalyzer>>? arrange = null)
    {
        var test = new RuleTest<RunStateAnalyzer>(source + StandIn) { ReferenceAssemblies = LoggingReferences.SerilogOnly };
        test.TestState.OutputKind = OutputKind.ConsoleApplication;
        arrange?.Invoke(test);
        return test.Run();
    }

    /// <summary>Each kind of use of <c>Console</c> decision 4 names, outside <c>Main</c>, through <c>using static</c> too.</summary>
    [Fact]
    public async Task Each_use_of_the_console_outside_Main_fires() =>
        await Run("""
            using System;
            using System.IO;
            using static System.Console;

            internal static class Commands
            {
                public static void Run()
                {
                    {|BNCQ1013:Console.Out|}.WriteLine("read");
                    {|BNCQ1013:Console.ForegroundColor|} = ConsoleColor.Red;
                    {|BNCQ1013:Console.WriteLine("called")|};
                    Action<string> write = {|BNCQ1013:Console.WriteLine|};
                    {|BNCQ1013:Console.CancelKeyPress|} += (_, _) => { };
                    using Stream raw = {|BNCQ1013:Console.OpenStandardOutput()|};
                    bool redirected = {|BNCQ1013:Console.IsOutputRedirected|};
                    {|BNCQ1013:WriteLine("static")|};
                    {|BNCQ1013:Error|}.WriteLine("static");
                    {|BNCQ1013:SetOut(TextWriter.Null)|};
                    string named = nameof(Console.Out) + nameof(Serilog.Log.Logger);
                }
            }
            """ + Program);

    /// <summary>
    /// <c>Main</c>'s own body may use the console, which it hands to the run; a lambda or a local function declared in it
    /// may not, since the work it holds runs inside the run.
    /// </summary>
    [Fact]
    public async Task Main_may_use_the_console_but_not_a_lambda_or_local_function_in_it() =>
        await Run("""
            using System;
            using System.IO;
            using System.Threading.Tasks;
            using Bennewitz.Ninja.AppServices.EntryPoint;

            internal static class Program
            {
                public static Task<int> Main()
                {
                    TextWriter output = Console.Out;
                    Console.CancelKeyPress += (_, _) => {|BNCQ1013:Console.Error|}.WriteLine("stop");
                    return AppMain.RunConsoleAsync(_ => Local());

                    Task<int> Local()
                    {
                        {|BNCQ1013:Console.Error|}.WriteLine("local");
                        return Task.FromResult(0);
                    }
                }
            }
            """);

    /// <summary>Top-level statements are <c>Main</c>'s own body; a lambda in them is not.</summary>
    [Fact]
    public async Task Top_level_statements_are_Main() =>
        await Run("""
            using System;
            using System.IO;
            using System.Threading.Tasks;
            using Bennewitz.Ninja.AppServices.EntryPoint;

            TextWriter output = Console.Out;
            return await AppMain.RunConsoleAsync(_ =>
            {
                {|BNCQ1013:Console.Error|}.WriteLine("run");
                return Task.FromResult(0);
            });
            """);

    /// <summary>Each use of <c>Serilog.Log</c> decision 5 names, in <c>Main</c> too.</summary>
    [Fact]
    public async Task Each_use_of_Serilogs_static_log_fires_in_Main_too() =>
        await Run("""
            using System;
            using System.Threading.Tasks;
            using Bennewitz.Ninja.AppServices.EntryPoint;
            using Serilog;
            using Serilog.Events;

            internal static class Program
            {
                public static Task<int> Main()
                {
                    {|BNCQ1013:Log.Logger|} = new LoggerConfiguration().CreateLogger();
                    ILogger logger = {|BNCQ1013:Log.Logger|};
                    {|BNCQ1013:Log.Information("[App.Start] ok=true")|};
                    {|BNCQ1013:Log.Write(LogEventLevel.Debug, "[App.Write] ok=true")|};
                    ILogger child = {|BNCQ1013:Log.ForContext(typeof(Commands))|};
                    Action flush = {|BNCQ1013:Log.CloseAndFlush|};
                    return AppMain.RunConsoleAsync(_ => Task.FromResult(0));
                }
            }

            internal static class Commands
            {
                public static void Run()
                {
                    {|BNCQ1013:Log.Fatal("[App.Fail] ok=false")|};
                    Action<string> info = {|BNCQ1013:Log.Information|};
                }
            }
            """);

    /// <summary>
    /// A static field, a static auto-property with a setter and a static field-like event fire; a constant, a readonly
    /// field and a get-only auto-property of an immutable type, a computed property and an event with accessors do not.
    /// <c>[ThreadStatic]</c> changes nothing.
    /// </summary>
    [Fact]
    public async Task Each_kind_of_static_is_its_field() =>
        await Run("""
            using System;

            internal static class State
            {
                private static int {|BNCQ1013:count|};
                private static readonly int Fixed = 1;
                private const int Constant = 2;
                public static int {|BNCQ1013:Settable|} { get; set; }
                public static int GetOnly { get; } = 3;
                public static int Computed => count + Fixed + Constant;
                public static event EventHandler? {|BNCQ1013:Changed|};
                public static event EventHandler Accessors { add { } remove { } }
                [ThreadStatic] private static int {|BNCQ1013:perThread|};
                [ThreadStatic] private static readonly string? PerThreadName;
            }
            """ + Program);

    /// <summary>Every clause of decision 7, with the types the developer added on 2026-12-08, holds a static immutable.</summary>
    [Fact]
    public async Task Each_immutable_type_is_clean() =>
        await Run("""
            using System;
            using System.Collections.Frozen;
            using System.Collections.Immutable;
            using System.ComponentModel;
            using System.Text;
            using System.Text.RegularExpressions;
            using System.Threading;
            using System.Xml.Linq;

            internal enum Mode { One, Two }

            internal delegate int Measure(string text);

            internal sealed class Leaf
            {
                private readonly string name = "leaf";
                public int Size { get; } = 1;
            }

            internal sealed class Branch
            {
                private readonly Leaf leaf = new();
                private readonly Branch? next;
            }

            internal class Base
            {
            }

            internal sealed class OnOwnBase : Base
            {
            }

            internal struct Point
            {
                public int X;
                public Leaf Leaf;
            }

            internal static class Immutable
            {
                private static readonly bool Flag = true;
                private static readonly char Letter = 'a';
                private static readonly int Number = 1;
                private static readonly double Ratio = 0.5;
                private static readonly decimal Money = 1m;
                private static readonly string Text = "text";
                private static readonly nint Native = 1;
                private static readonly nuint NativeUnsigned = 1;
                private static readonly DateTime Moment = DateTime.MinValue;
                private static readonly Mode Chosen = Mode.Two;
                private static readonly DayOfWeek Day = DayOfWeek.Monday;
                private static readonly TimeSpan Span = TimeSpan.Zero;
                private static readonly DateTimeOffset Offset = DateTimeOffset.MinValue;
                private static readonly DateOnly Date = DateOnly.MinValue;
                private static readonly TimeOnly Time = TimeOnly.MinValue;
                private static readonly Guid Id = Guid.Empty;
                private static readonly Uri Address = new("https://example.com");
                private static readonly Version Number2 = new(1, 0);
                private static readonly Type Kind = typeof(int);
                private static readonly Regex Pattern = new("a");
                private static readonly CompositeFormat Format = CompositeFormat.Parse("{0}");
                private static readonly StringComparer Comparer = StringComparer.Ordinal;
                private static readonly Rune Character = new('a');
                private static readonly XName Name = "name";
                private static readonly XNamespace Space = "urn:a";
                private static readonly PropertyChangedEventArgs Changed = new("A");
                private static readonly PropertyChangingEventArgs Changing = new("A");
                private static readonly Func<int> Delegate = () => 1;
                private static readonly Measure Own = text => text.Length;
                private static readonly int? Maybe = null;
                private static readonly (int, string) Pair = (1, "a");
                private static readonly ImmutableArray<string> Array = ImmutableArray<string>.Empty;
                private static readonly ImmutableDictionary<string, int> Map = ImmutableDictionary<string, int>.Empty;
                private static readonly FrozenSet<string> Set = FrozenSet<string>.Empty;
                private static readonly FrozenDictionary<string, Leaf> Frozen = FrozenDictionary<string, Leaf>.Empty;
                private static readonly Leaf OwnSealed = new();
                private static readonly Branch Recursive = new();
                private static readonly OnOwnBase SealedOnOwnBase = new();
                private static readonly Point OwnStruct = default;
                private static readonly object Gate = new object();
                private static readonly object TargetTyped = new();
                private static readonly Lock Locked = new();
            }

            namespace System.Threading
            {
                public sealed class Lock
                {
                    private int owner;

                    public void Enter() => owner++;
                }
            }
            """ + Program);

    /// <summary>Every type decision 7 does not call immutable fires, held readonly, naming why.</summary>
    [Fact]
    public async Task Each_mutable_type_fires() =>
        await Run("""
            using System;
            using System.Collections.Generic;
            using System.Collections.Immutable;
            using System.Text;

            internal class Open
            {
            }

            internal sealed class Changing
            {
                private int count;
            }

            internal sealed class Holding
            {
                private readonly List<int> items = new();
            }

            internal sealed class Derived : Exception
            {
            }

            internal struct Cells
            {
                public int[] Values;
            }

            internal static class Generic<T>
            {
                private static readonly T? {|BNCQ1013:value|};
            }

            internal static class Mutable
            {
                private static readonly int[] {|BNCQ1013:Numbers|} = [];
                private static readonly IReadOnlyList<int> {|BNCQ1013:Listed|} = [];
                private static readonly object {|BNCQ1013:Boxed|} = 1;
                private static readonly object {|BNCQ1013:Unset|};
                private static readonly List<int> {|BNCQ1013:Items|} = new();
                private static readonly StringBuilder {|BNCQ1013:Builder|} = new();
                private static readonly Lazy<int> {|BNCQ1013:Later|} = new(() => 1);
                private static readonly ImmutableArray<int[]> {|BNCQ1013:Nested|} = ImmutableArray<int[]>.Empty;
                private static readonly ImmutableArray<int>.Builder {|BNCQ1013:Building|} = ImmutableArray.CreateBuilder<int>();
                private static readonly Cells? {|BNCQ1013:MaybeCells|} = null;
                private static readonly (int, List<int>) {|BNCQ1013:Pair|} = (1, new List<int>());
                private static readonly Open {|BNCQ1013:Unsealed|} = new();
                private static readonly Changing {|BNCQ1013:NotReadOnly|} = new();
                private static readonly Holding {|BNCQ1013:HoldsMutable|} = new();
                private static readonly Derived {|BNCQ1013:ExternalBase|} = new();
                private static readonly Cells {|BNCQ1013:StructOfArray|} = default;
                private static object {|BNCQ1013:gate|} = new object();
            }
            """ + Program);

    /// <summary>
    /// A mark with a reason makes any static clean, on a field and through <c>field:</c> on an auto-property and an
    /// event; a blank reason fires, and so does an attribute of the same name in another namespace.
    /// </summary>
    [Fact]
    public async Task A_mark_with_a_reason_is_clean_and_a_blank_one_fires() =>
        await Run("""
            using System;
            using System.Collections.Generic;
            using Bennewitz.Ninja;

            internal static class Shared
            {
                [SharedAcrossRuns("one cache for every run")] private static readonly List<int> Cache = new();
                [SharedAcrossRuns("counts every run")] private static int runs;
                [field: SharedAcrossRuns("a hook every run sets")] public static int Hook { get; set; }
                [field: SharedAcrossRuns("every run listens")] public static event EventHandler? Changed;
                [SharedAcrossRuns("")] private static int {|BNCQ1013:blank|};
                [SharedAcrossRuns("   ")] private static int {|BNCQ1013:spaces|};
                [field: SharedAcrossRuns(" ")] public static int {|BNCQ1013:BlankHook|} { get; set; }
                [field: SharedAcrossRuns("")] public static event EventHandler? {|BNCQ1013:BlankEvent|};
                [Other.SharedAcrossRuns("elsewhere")] private static int {|BNCQ1013:other|};
            }

            namespace Other
            {
                [AttributeUsage(AttributeTargets.Field)]
                internal sealed class SharedAcrossRunsAttribute(string reason) : Attribute
                {
                    public string Reason { get; } = reason;
                }
            }
            """ + Mark + Program);

    /// <summary>A mark declared in an assembly the app references is found by its full name.</summary>
    [Fact]
    public async Task A_mark_declared_in_a_referenced_assembly_counts()
    {
        Images.Image marks = await Images.Compile("Marks", """
            namespace Bennewitz.Ninja
            {
                [System.AttributeUsage(System.AttributeTargets.Field)]
                public sealed class SharedAcrossRunsAttribute(string reason) : System.Attribute
                {
                    public string Reason { get; } = reason;
                }
            }
            """);

        await Run("""
            using System.Collections.Generic;
            using Bennewitz.Ninja;

            internal static class Shared
            {
                [SharedAcrossRuns("one cache for every run")] private static readonly List<int> Cache = new();
                private static readonly List<int> {|BNCQ1013:Unmarked|} = new();
            }
            """ + Program, test => test.TestState.AdditionalReferences.Add(marks.Reference));
    }

    /// <summary>
    /// A file a tool wrote reports nothing, by its name or its header, and a call to <c>RunConsoleAsync</c> in one still
    /// makes the compilation a console run.
    /// </summary>
    [Fact]
    public async Task A_file_a_tool_wrote_reports_nothing_and_its_call_counts() =>
        await Run("""
            internal static class State
            {
                private static int {|BNCQ1013:count|};
            }
            """, test =>
            {
                test.TestState.Sources.Add(("Program.g.cs", Program + """

                    internal static class Written
                    {
                        private static int count;

                        public static void Write()
                        {
                            System.Console.WriteLine(count);
                            Serilog.Log.Information("[App.Written] ok=true");
                        }
                    }
                    """));
                test.TestState.Sources.Add(("Header.cs", """
                    // <auto-generated/>
                    internal static class Headed
                    {
                        private static int count;

                        public static void Write() => System.Console.WriteLine(count);
                    }
                    """));
            });

    /// <summary>A call by a method group makes a console run too.</summary>
    [Fact]
    public async Task A_method_group_of_RunConsoleAsync_makes_a_console_run() =>
        await Run("""
            using System;
            using System.IO;
            using System.Threading.Tasks;
            using Bennewitz.Ninja.AppServices.EntryPoint;

            internal static class Program
            {
                private static int {|BNCQ1013:count|};

                public static Task<int> Main()
                {
                    Func<Func<TextWriter, Task<int>>, Task<int>> run = AppMain.RunConsoleAsync;
                    return run(_ => Task.FromResult(count));
                }
            }
            """);

    /// <summary>
    /// An app that names <c>AppMain</c> for another entry point, and calls <c>RunConsoleAsync</c> only in a
    /// <c>nameof</c>, is not a console run.
    /// </summary>
    [Fact]
    public async Task Without_a_call_to_RunConsoleAsync_nothing_fires() =>
        await Run("""
            using System;
            using System.Threading.Tasks;
            using Bennewitz.Ninja.AppServices.EntryPoint;
            using Serilog;

            internal static class Program
            {
                private static int count;

                public static Task<int> Main()
                {
                    Console.WriteLine(nameof(AppMain.RunConsoleAsync));
                    Log.Information("[App.Host] ok=true");
                    return Task.FromResult(AppMain.RunDesktop() + count);
                }
            }

            internal static class Commands
            {
                public static void Run() => Console.WriteLine("run");
            }
            """);

    /// <summary>The message names the member and why, and every finding is a warning by default.</summary>
    [Fact]
    public async Task The_message_names_the_member_and_why()
    {
        const string source = """
            using System;
            using System.Collections.Generic;
            using Serilog;

            internal static class State
            {
                private static readonly List<int> Items = new();
                public static int Hook { get; set; }

                public static void Run()
                {
                    Console.WriteLine("a");
                    Log.Information("[App.Run] ok=true");
                }
            }
            """ + Program + StandIn;

        Plain.Run run = await Plain.Analyze(new RunStateAnalyzer(), source, await LoggingReferences.Resolve(LoggingReferences.SerilogOnly));

        Assert.Empty(run.Errors);
        Assert.All(run.Diagnostics, diagnostic => Assert.Equal(DiagnosticSeverity.Warning, diagnostic.Severity));
        string[] messages = [.. run.Diagnostics.Select(diagnostic => diagnostic.GetMessage(CultureInfo.InvariantCulture)).Order(StringComparer.Ordinal)];
        Assert.Equal(4, messages.Length);
        Assert.StartsWith("Console.WriteLine reaches the process's console from inside the run", messages[0], StringComparison.Ordinal);
        Assert.StartsWith("Log.Information reaches Serilog's static logger", messages[1], StringComparison.Ordinal);
        Assert.StartsWith("State.Hook is a static auto-property, which every run in the process shares, and it is not readonly.", messages[2], StringComparison.Ordinal);
        Assert.EndsWith("written [field: SharedAcrossRuns(\"why\")] on a property or an event.", messages[2], StringComparison.Ordinal);
        Assert.StartsWith("State.Items is a static field, which every run in the process shares, and it holds List<int>, a type from another assembly", messages[3], StringComparison.Ordinal);
        Assert.EndsWith("mark the field [SharedAcrossRuns(\"why\")].", messages[3], StringComparison.Ordinal);
    }

    /// <summary>Without <c>AppMain</c> the rule registers nothing, beside a control that names it.</summary>
    [Fact]
    public async Task Without_AppMain_the_rule_registers_nothing()
    {
        const string state = """
            internal static class State
            {
                private static int count;
            }
            """;
        var references = await LoggingReferences.Resolve(LoggingReferences.SerilogOnly);

        Plain.Run inert = await Plain.Analyze(new RunStateAnalyzer(), state, references);
        Plain.Run control = await Plain.Analyze(new RunStateAnalyzer(), state + Program + StandIn, references);

        Assert.Empty(inert.Errors);
        Assert.Equal(0, inert.Registrations);
        Assert.Empty(control.Errors);
        Assert.True(control.Registrations > 0, "In scope, the rule registered nothing, so a zero proves nothing.");
        Assert.Single(control.Diagnostics);
    }

    /// <summary>A test project registers nothing: it runs the app's entry on purpose, and its fixtures are not a run.</summary>
    [Fact]
    public async Task In_a_test_project_the_rule_registers_nothing()
    {
        const string state = """
            internal static class State
            {
                private static int count;
            }
            """ + Program + StandIn;
        var references = await LoggingReferences.Resolve(LoggingReferences.SerilogOnly);
        Images.Image framework = await Images.Compile("MSTest.TestFramework", "namespace Framework { public sealed class Marker { } }");

        Plain.Run inert = await Plain.Analyze(new RunStateAnalyzer(), state, [.. references, framework.Reference]);
        Plain.Run control = await Plain.Analyze(new RunStateAnalyzer(), state, references);

        Assert.Empty(inert.Errors);
        Assert.Equal(0, inert.Registrations);
        Assert.True(control.Registrations > 0, "Outside a test project, the rule registered nothing, so a zero proves nothing.");
        Assert.Single(control.Diagnostics);
    }
}
