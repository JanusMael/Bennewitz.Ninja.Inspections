# 00017 — BNCQ1013, a console app's run leaves nothing in the process

> Status: **approved 2026-12-07**. Supersedes nothing.

Bennewitz.Ninja.Templates' `plans/00015`, approved by the developer on 2026-12-07, makes a family console app's
entry a run method that tests call case after case in one process (its decision 1), and holds that nothing a run sets
outlives it (its decision 2). Its decision 7 gives that to a CodeQuality rule, planned and released here, in the
developer's words: "if it does not have such a rule, but it is the appropriate home for one, it should consider making
one". Its session brought the request the same day. None of CodeQuality's rules covers it.

What the rule holds, from Templates' decision 7:

- **The console is the process's.** A run reads and writes only the streams `Main` hands it, so a test can hand it
  its own and run cases side by side.
- **Serilog's static logger is the process's.** A run creates its log and hands it on as an `ILogger`.
- **A static field outlives every run.** It holds a constant, an immutable value, or what runs may share by design,
  marked with an attribute that says why. The template's own test over the compiled assembly accepts the same marked
  fields, so the rule and the test keep one list.

Measured by Templates at `9d43544`: a bare `CliStem.exe --version` launch takes 0.23 s, median of 10, and `bbconsole`'s
six command-line tests are 3.8 s of a 4.1 s suite. Read here on 2026-12-07, at Templates `ac39e86` and AppServices
`bd1e4d3`: `AppMain` has three entry points, `RunConsoleAsync`, `RunHostAsync` and `RunDesktop`; only `bbconsole`'s
`Program.Main` calls the first.

## Decisions

| # | Decision | Why |
|---|---|---|
| 1 | **One rule, `BNCQ1013`, "A console app's run leaves state in the process", a warning on by default.** One id, with a message for each of decisions 4 to 6 | Templates' decision 7 asks for one id, on at warning. A run's state is one concern, and a line that must touch the console is suppressed where it is written. The rule has no `BNAQ` counterpart; `BNCQ1010` is kept for `BNAQ1010`'s, and `BNCQ1013` is the next number free in both families |
| 2 | **The gate opens where the compilation can name `Bennewitz.Ninja.AppServices.EntryPoint.AppMain` and references no test framework**, the list `BNCQ3003` reads: `xunit.core`, `xunit.v3.core`, `nunit.framework`, `Microsoft.VisualStudio.TestPlatform.TestFramework` | Cheap, as every gate must be. A test project runs the app's entry on purpose, and its fixtures are not a run |
| 3 | **Findings are reported only in a compilation that calls `AppMain.RunConsoleAsync`**, any overload, by a call or a method group. The findings are kept as the compilation is analysed and reported at its end | Templates' decision 7 applies the rule to an assembly that calls it. `bbweb` and `bbapi` reference `AppMain` for `RunHostAsync`, and `bbavalonia` for `RunDesktop`, and Templates' decision 6 leaves them out. Whether the call is made is known only once every body has been read |
| 4 | **Every use of a member of `System.Console` outside `Main` is reported**: a property read or written, a method called or made into a delegate, an event subscribed. `Main` is the method `Compilation.GetEntryPoint` returns, its own body only; a lambda or a local function declared in it is not `Main`, since the work it holds runs inside the run. With no entry point, nothing is `Main` | `Main` hands the run the process's streams, and no other code may reach the process's console. Templates' decision 7 lists `Out`, `Error`, `In`, `Write*`, `Read*` and `SetOut`, `SetError`, `SetIn`; the rest of `Console` is the process's too: `OpenStandardOutput` writes past the streams a test hands in, `IsOutputRedirected` answers for the test host, `CancelKeyPress` is a process-wide hook that `AppMain` already owns, and a colour set outlives the run. Reading the whole type also covers `using static System.Console` |
| 5 | **Every use of a member of `Serilog.Log`, anywhere, `Main` included, is reported**: `Log.Logger` read or assigned, a line logged through `Verbose` to `Fatal` or `Write`, `ForContext`, `CloseAndFlush`, and a method group of any of them | Templates' decision 7 reports an assignment to `Log.Logger` and a line logged through `Log`. Everything else on `Log` reads the logger one of those set, so a run that calls `Log.ForContext` or flushes through `Log.CloseAndFlush` shares it all the same. `Main` is not exempt: under Templates' decision 2 the run creates its own log, and a `Log.Logger` that `Main` sets is one the run may read |
| 6 | **A static field is reported unless it is `const`, `readonly` of an immutable type, or marked.** A static auto-property is its backing field, `readonly` when it has no setter; a static field-like event is a field of its delegate type that is not `readonly`. `[ThreadStatic]` changes nothing. Reported where it is declared, naming why: not `readonly`, or the type that is not immutable | What one run puts in a static field, the next run in the process sees. A static auto-property and a field-like event compile to static fields, which Templates' test over the assembly reads as such |
| 7 | **A type is immutable** when it is: <ul><li>a special type, `bool`, `char`, a number, `decimal`, `string`, `nint`, `nuint` or `DateTime`, or an enum;</li><li>`TimeSpan`, `DateTimeOffset`, `DateOnly`, `TimeOnly`, `Guid`, `Uri`, `Version`, `System.Type`, `System.Text.RegularExpressions.Regex` or `System.Text.CompositeFormat`;</li><li>a delegate;</li><li>a `Nullable<T>` or a `ValueTuple` whose type arguments are immutable;</li><li>a type of `System.Collections.Immutable` named `Immutable…`, or `FrozenSet<T>` or `FrozenDictionary<TKey, TValue>`, whose type arguments are immutable, never a nested `Builder`;</li><li>a sealed class this compilation declares whose instance fields, auto-properties' included, are all `readonly` and of immutable types, or a struct it declares whose instance fields are of immutable types, read recursively, a type already being read counting as immutable.</li></ul> Anything else is mutable: an array, an interface, `object`, a type parameter, a class that is not sealed, and every other type from another assembly | A type from another assembly shows the compiler its public members only, so the rule cannot see what its private fields hold, and names those it knows instead. An unsealed class may be a subclass with a field of its own. A `readonly` field of a struct cannot have its fields assigned, so a struct is as immutable as what its fields hold. A lambda in a static field's initializer can capture only statics, which the rule checks on their own. `Lazy<T>`, `AsyncLocal<T>`, `JsonSerializerOptions` and the like hold what changes, and are marked where runs may share them |
| 8 | **The mark is `Bennewitz.Ninja.SharedAcrossRunsAttribute`, declared once in the app, `internal`, and found by its full name**, as `ResourceKeyAttribute` is, in any assembly the compilation can see. It takes the reason runs may share the field, and a mark whose reason is not a constant string with something in it is reported. It is declared for fields only, so an auto-property or a field-like event is marked `[field: SharedAcrossRuns("…")]`, which puts it on the field the compiled assembly holds: <br><br>`[AttributeUsage(AttributeTargets.Field)]`<br>`internal sealed class SharedAcrossRunsAttribute(string reason) : Attribute`<br>`{ public string Reason { get; } = reason; }` | Templates' decision 2 asks for an attribute that states why, declared once in the app as `[ResourceKey]` is, whose name is ours to choose. On the field and nowhere else, the template's test, which reads the compiled assembly's fields, and the rule read one mark on one place. Written on a property without `field:`, the compiler refuses it, CS0592 |
| 9 | **Generated code is read, and nothing is reported in a file a tool wrote**, by its name or its header, through `GeneratedFiles`, as `BNCQ1012`, `BNCQ1011` and `BNCQ3003` read it. A call to `RunConsoleAsync` in such a file still counts | Roslyn's heuristic takes a partial method whose other half carries `[GeneratedCode]` for generated, as plans/00014 measured, and a consumer's own half must be read. What a source generator declares is Templates' test's to see, by its decision 2 |
| 10 | **The rule is proved on real code before it lands**: it runs in scratch, injected as plan 00014 ran `BNCQ1012`, over an app generated from each of Templates' `bbconsole`, `bbweb`, `bbapi` and `bbavalonia`, and over AppKit's AppServices, at commits recorded then. `bbconsole`'s findings are the 8 read here, or the difference is explained: in `Program.Main`, 4 uses of `Serilog.Log` (the assignment, the read handed to `SerilogLoggerFactory`, `Information` and `CloseAndFlush` as method groups); in `AppLog.Create`, 2 of `Console.Error`; in `LineCount`, 1 of `Console.Out` and 1 of `Console.In`; and no static field, `LineCount.Usage` being `const` and `AppLog.LogsDirectory` a `string`. The rest report nothing | The rule exists for the one app that calls `RunConsoleAsync`, and must stay silent in the apps that reference `AppMain` for another entry point |
| 11 | **Decisions 6 to 8 are measured on code that has more statics than `bbconsole`**: the static-field check alone, with the gate forced open, over AppKit, ClaudeForge, DiffView and GraphVizDotNet, its findings counted by reason and by type | `bbconsole` has no static field to find, so it proves nothing of decision 7. These count what a console app built on them would have to make immutable or mark, and show any type decision 7 misjudges before it ships |
| 12 | **A mutation set of the rule's own, `tests/CodeQuality.Tests/Mutations/bncq1013.json`**, run with `mutate --swap src/CodeQuality/CodeQuality.csproj` | Each test must be shown to fail |

### Dismissed

- **Templates' list of `Console` members alone.** Every member left out reaches the same process-wide console, and a
  run that writes through `OpenStandardOutput` passes the rule and differs in-process, as decision 4 says.
- **A gate on the reference to `AppMain` alone.** `bbweb`, `bbapi` and `bbavalonia` reference it for their own entry
  points.
- **Leaving `Main` free to use `Serilog.Log`.** It is where `bbconsole` sets the static logger today, which the run
  then reads.
- **Judging a type from another assembly by its fields.** The compiler imports a referenced assembly's public members
  only, so the rule would call a type immutable on fields it cannot see.
- **Reporting only the static fields a run reaches.** It needs the whole program, and a field no run reaches today is
  one the next command may; Templates' test lists every static field too.
- **An id for each of the three checks.** One concern, one id; the mark and a suppression where a line needs one serve
  every case Templates names.
- **A `BNAQ` counterpart for the static-field check.** Templates' decision 2 keeps that test in the template, and no
  other repository has asked for it.
- **A code fix.** Moving state into a run is a design choice a fix cannot make.

## Scope

**In:** the analyzer and its line in `AnalyzerReleases.Unshipped.md`; its tests, with a stand-in `AppMain` named as AppServices'
is, as plan 00013's fixtures stand in for Avalonia's, and the real Serilog `LoggingReferences` already brings; its mutation set; its section and the regenerated
table in `docs/codequality.md`, with decision 8's declaration; `PROGRESS.md`; the message to Templates with the id and
decision 8's attribute once this plan is approved, and with the release once it is out, whose text the developer
approves.

**Out:** changing `bbconsole`, `AppMain` or any other repository's app, which each does when the release reaches it
(Templates' plan, and AppKit's for `AppMain`'s streams, Templates' decision 3); `bbweb`, `bbapi` and `bbavalonia`
(Templates' decision 6); the template's static-field test; Serilog's other process-wide state, such as `SelfLog`; the
release itself, which happens on the developer's word.

## Steps

Three pull requests. The approved plan's own commit comes first, before any implementation.

| # | Step | Verified by |
|---|---|---|
| 1 | This plan, approved, in a commit of its own; Templates is told the id and the attribute | The pull request's required checks pass |
| 2 | **Measure, in scratch.** A scratch analyzer with decisions 2 to 9 runs over decision 10's apps and decision 11's repositories, at commits recorded then, and reports, by message: <ul><li>every finding over decision 10's apps, and which of them the gate or decision 3 left inert;</li><li>every static field decision 11's repositories hold, by reason and by type, and each type decision 7 calls immutable</li></ul> | The counts recorded in `PROGRESS.md`. `bbconsole`'s set against decision 10's 8, each difference explained. A type decision 7 misjudges, or a decision a measurement refutes, is put to the developer before step 3 |
| 3 | **The rule**: the analyzer, its release line, tests, the mutation set, the docs and `PROGRESS.md` | **Tests:** each `Console` member kind of decision 4, through `using static` too, silent in `Main`'s own body and reported in a lambda or local function in it, and with top-level statements; each use of `Serilog.Log` in decision 5, in `Main` too; each kind of static of decision 6, each clause of decision 7 both ways, a recursive and a cyclic type among them; the mark on a field and through `field:`, a blank reason reported, a mark declared in a referenced assembly; nothing reported in a file a tool wrote; nothing reported with `AppMain` named and `RunConsoleAsync` never called; inert without `AppMain`, and in a test project, beside a control in scope. <br><br>**Mutation set:** kills as declared, within 30 minutes. <br><br>**Real code:** in scratch, the findings over decision 10's apps are step 2's counts, and the analyzer reaches each one's compiler |

Each step updates `PROGRESS.md` in the same change. CodeQuality releases on the developer's word, after which
Templates is told the version, with text the developer approves.
