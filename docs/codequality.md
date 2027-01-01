# Bennewitz.Ninja.CodeQuality

Roslyn analyzers for the shape of a .NET library's source: a namespace segment that shadows a
referenced root namespace, an implementation type leaking into the public surface, a cancellation
token a caller can leave out, the System.Reactive calls, callbacks and gates where one exception
ends the process, vanishes or leaves a feature shut, the values that pass their checks and fail later, and the tests that pass whatever they check. Three rules are the compile-time counterparts of
[Bennewitz.Ninja.AssemblyQuality](https://github.com/JanusMael/Bennewitz.Ninja.Inspections/blob/main/docs/assemblyquality.md)
rules that read the shipped assembly, and carry their numbers: `BNCQ1004` finds while you type what
`BNAQ1004` finds after the build. A rule with no counterpart takes the next free number, and a rule
about Avalonia the next from `BNCQ3001`, so the rules about a framework you may not use stand apart.
A rule's section names its counterpart, if it has one.

## Install

```bash
dotnet add package Bennewitz.Ninja.CodeQuality
```

A development dependency: the analyzer runs inside the compiler, ships nothing at run time, and is
not passed on to whoever references your package. It needs a compiler from Roslyn 4.14 on, which is
Visual Studio 2022 17.14 or a .NET 9.0.3xx SDK or later. An older compiler, such as the .NET 8
SDK's, reports `CS9057` and skips the analyzer: every rule goes quiet, and the build fails only
where warnings are errors.

## Rules

<!-- BEGIN GENERATED RULES -->
| Id | Default | Reports |
|---|---|---|
| [`BNCQ1001`](#bncq1001) | off | A visible method lets the caller leave the cancellation token out |
| [`BNCQ1002`](#bncq1002) | on | A type from a leak-prone namespace appears in the visible surface |
| [`BNCQ1004`](#bncq1004) | on | A namespace segment shadows the root namespace of a referenced assembly |
| [`BNCQ1005`](#bncq1005) | on | A System.Reactive time operator is given no scheduler |
| [`BNCQ1006`](#bncq1006) | on | An async delegate is given to a System.Reactive operator that does not await it |
| [`BNCQ1007`](#bncq1007) | on | A producer built by Observable.Create catches what OnNext throws |
| [`BNCQ1008`](#bncq1008) | on | A gate taken in a body is released outside a finally clause |
| [`BNCQ1009`](#bncq1009) | on | A callback no caller catches is not wholly inside a try/catch |
| [`BNCQ1011`](#bncq1011) | on | A key given to a marked parameter is not one of its key class's constants |
| [`BNCQ1012`](#bncq1012) | on | A log template is not in the family's one form |
| [`BNCQ1013`](#bncq1013) | on | A console app's run leaves state in the process |
| [`BNCQ1014`](#bncq1014) | on | A view-model names a colour |
| [`BNCQ1015`](#bncq1015) | on | A string resource is read nowhere, or read by name |
| [`BNCQ1016`](#bncq1016) | on | A number parsed from text is range-checked with nothing refusing NaN |
| [`BNCQ1017`](#bncq1017) | on | A stream is moved to its end after the StreamWriter over it is made |
| [`BNCQ1018`](#bncq1018) | off | A nullable field filled by ??= is read again with no lock |
| [`BNCQ1019`](#bncq1019) | on | The function given to RetryWhen limits the retries with Take |
| [`BNCQ1020`](#bncq1020) | on | A null-conditional operator before Should() skips the assertion where the value is null |
| [`BNCQ1021`](#bncq1021) | on | A pattern names a constant where a type has the same name |
| [`BNCQ3001`](#bncq3001) | on | An Avalonia DispatcherTimer's Tick handler is not wholly inside a try/catch |
| [`BNCQ3002`](#bncq3002) | on | A wait blocks on the task a headless dispatch returns |
| [`BNCQ3003`](#bncq3003) | on | An Avalonia resource lookup's key does not come from a marked parameter |
| [`BNCQ3004`](#bncq3004) | on | A headless test assembly does not state its isolation, or states PerAssembly with no warm-up |
| [`BNCQ3005`](#bncq3005) | on | Whether an application exists decides whether work runs on the UI thread |
| [`BNCQ3006`](#bncq3006) | on | A converter reads the application's theme |
| [`BNCQ3007`](#bncq3007) | on | A window's bounds are saved as it moves, with nothing checking them against the screen |
| [`BNCQ3008`](#bncq3008) | on | A test or a fixture ends on the headless session's thread |
| [`BNCQ3009`](#bncq3009) | on | A logically scrolled panel notes the mouse wheel on itself, so never over its scroll bars |
| [`BNCQ3010`](#bncq3010) | on | A window's bounds are saved as it closes, whether or not it is maximised |
| [`BNCQ3011`](#bncq3011) | on | A headless dispatch is given a body whose task nobody awaits |
| [`BNCQ3012`](#bncq3012) | on | A view loads its markup without setting the fields of its named controls |
| [`BNCQ3013`](#bncq3013) | off | A headless test application leaves the tooltip service on |
<!-- END GENERATED RULES -->

The table is rendered from the analyzers' own descriptors, and a test fails if it drifts.
`BNCQ1003` is reserved: its counterpart
[`BNAQ1003`](https://github.com/JanusMael/Bennewitz.Ninja.Inspections/blob/main/docs/assemblyquality.md#bnaq1003) forbids a
reference, and a forbidden use site at compile time is already
[Microsoft.CodeAnalysis.BannedApiAnalyzers](https://www.nuget.org/packages/Microsoft.CodeAnalysis.BannedApiAnalyzers)'
job.

Where a rule comes from is shown by its help link (its section below), its category
(`Bennewitz.Ninja.CodeQuality`) and the package id, not by a longer ID. `BNCQ` is `BN` plus the
product's initials, the scheme across the Bennewitz.Ninja quality packages, and it will not change.

**Every rule decides once per compilation whether it applies**, and registers nothing where it
does not: a project the rule has nothing to compare against pays a few lookups at compilation
start and nothing per file. A build with no findings cannot tell that from "checked and clean",
which is why each rule's tests show it firing on a real violation as well as staying silent.

### BNCQ1001

**A visible method lets the caller leave the cancellation token out.** Off by default. Counterpart:
[`BNAQ1001`](https://github.com/JanusMael/Bennewitz.Ninja.Inspections/blob/main/docs/assemblyquality.md#bnaq1001).

A `CancellationToken` parameter with a default value hands every caller who forgets it
`CancellationToken.None`: an operation that cannot be cancelled, chosen by nobody, visible nowhere.
The call compiles, runs, and hangs on shutdown. An overload that leaves the token out while a
same-named sibling takes it is the same default, moved one overload over, and is reported too:
when its parameters are the sibling's with the token removed, or a leading run of them.

The fix that holds is to require the token **ahead of any optional parameter**, so that a caller
who means `CancellationToken.None` has to write it. Dropping the token's default alone is CS1737
when an optional parameter follows it.

This is a policy, not a defect: the BCL defaults its own tokens everywhere, and a finding is not
evidence of a bug. It is the rule a library adopts when its cancellation contract is load-bearing.
Turn it on in `.editorconfig`:

```ini
[*.cs]
dotnet_diagnostic.BNCQ1001.severity = warning
```

Visible means public or protected at every level, so a protected method counts, and so does a
constructor; `BNAQ1001` reads neither. Compiler-generated members, accessors, operators and
explicit interface implementations are skipped: a caller cannot pass them a token by name. Inert in
a compilation that cannot name `CancellationToken`.

### BNCQ1002

**A type from a leak-prone namespace appears in the visible surface.** Counterpart:
[`BNAQ1002`](https://github.com/JanusMael/Bennewitz.Ninja.Inspections/blob/main/docs/assemblyquality.md#bnaq1002).

Return a `JsonNode` from one public method and every consumer now binds against
`System.Text.Json`, its version, its behaviour and its breaking changes, whether or not they
serialize anything. Swapping the serializer later is then a breaking change to an API that was
never about serialization. The rule reads every visible member's signature, what a type derives
from and implements, and generic constraints. It unwraps generic arguments, including a containing
type's, and array elements, so a `Task<JsonNode>`, a `List<JsonNode>.Enumerator` and a
`where T : JsonNode` leak exactly as much as a bare `JsonNode`.

Unlike `BNAQ1002`, the walk is **transitive through referenced types**: a public `Envelope` from
another package whose `Payload` is a `JObject` binds the consumer to Newtonsoft one hop further,
and the message names the hop. A covered type the signature names itself is reported before any
longer path. Your own types are not opened, because their members are reported where they are
declared. A referenced type is opened only if its assembly can reach a covered namespace, directly
or through its own references, which keeps the walk off `Task<T>`, `List<T>` and most of the
framework.

A C# 14 `extension(...)` block exposes its receiver: calling `node.Touch()` binds the consumer to
`JsonNode` as surely as a classic `this JsonNode` parameter does. So a covered receiver, or a
covered constraint on a generic block, is reported at the block, and the members inside are checked
like any other.

The default namespaces are the ones that leak in practice: `System.Text.Json.Nodes` and
`Newtonsoft.Json.Linq`. The type most likely to leak from your library is one no general list
will name, so `.editorconfig` **replaces** the list with yours, comma or semicolon separated. A
prefix covers the namespace and everything beneath it on a segment boundary.

```ini
[*.cs]
bennewitz_ninja_codequality.BNCQ1002.namespaces = System.Text.Json.Nodes, Newtonsoft.Json.Linq, Acme.Internal
```

The list is read once per compilation, from a global config first and then from the first source
file whose options carry it, so it belongs in the repository's root `.editorconfig`. An empty list
forbids nothing. Inert where no covered namespace is in reach. A library whose surface is JSON on
purpose, such as a JSON editor, exposes these types by design: set the list to the namespaces it
does not mean to expose, or empty it.

### BNCQ1004

**A namespace segment shadows the root namespace of a referenced assembly.** Counterpart:
[`BNAQ1004`](https://github.com/JanusMael/Bennewitz.Ninja.Inspections/blob/main/docs/assemblyquality.md#bnaq1004).

C# resolves the first identifier of a qualified name by walking outward from the current
namespace. Inside `Acme.Widgets.Avalonia`, the name `Avalonia` finds your namespace first, and
`Avalonia.Media.Color` fails to compile looking for `Acme.Widgets.Avalonia.Media.Color`: CS0234,
reported at the use site, about a type that plainly exists, possibly years after the namespace was
declared. The rule reports the segment itself, in every declaration that carries it.

Only segments after the first can shadow. A namespace's own root is the tree it already lives in,
so `Acme.Widgets` beside a referenced `Acme.Other` resolves perfectly. A root is a top-level
namespace a referenced assembly declares a type you can see in; a namespace holding only internal
types counts only where that assembly makes its internals visible to yours, and a reference behind
an `extern alias` counts only when one of its aliases is `global`.

Two fixes, not one. Where namespaces follow the assembly name, renaming only the namespace breaks
that convention, so the fix there renames assembly and namespace together, `.Avalonia` to
`.AvaloniaUI`. The package id takes no part in name resolution and may keep the word. Inert in a
compilation whose references declare no visible namespace.

### BNCQ1005

**A System.Reactive time operator is given no scheduler.** No counterpart.

`Throttle`, `Sample`, `Interval`, `Timer`, `Delay`, `Buffer` and `Window` by time, and `Timeout`,
deliver on Rx's default scheduler when they are given none. A throw there has no caller to go back
to, so it ends the process, and an `onError` does not stop that. `Timeout` with no `onError` ends it
with no code of yours throwing at all. The rule reports the call, at the operator's name, when its
overload takes a `TimeSpan` or a `DateTimeOffset` and no `IScheduler`. What was measured is in
[the time operator's entry](https://github.com/JanusMael/Bennewitz.Ninja.Inspections/blob/main/docs/exception-resilience.md#a-time-operator-with-no-scheduler-ends-the-process-on-a-throw-even-with-an-onerror)
of `docs/exception-resilience.md`.

The fix is to pass a scheduler: the UI scheduler for work that touches the view, a pool scheduler
otherwise. Then guard the handler, because a pool scheduler turns the ending into a subscription
that dies silently.

Only the operators measured to deliver on the scheduler are named: `Replay`, `Skip` and `Take` by
time are not. A scheduler you chose, `Scheduler.Default` included, is not reported either. It ends
the process on a throw too, but choosing one is not a defect the rule can see.

The finding is the shape, and whether a throw can follow is decided by what runs downstream. On a
real application's code, three of its five findings had nothing downstream that could throw on real
input, and two ended the process. Where nothing downstream can throw, suppress the finding there,
with the reason. Inert in a compilation that cannot name `System.Reactive.Linq.Observable`.

### BNCQ1006

**An async delegate is given to a System.Reactive operator that does not await it.** No counterpart.

`Subscribe`, `Do` and `Finally` take an `Action`, so an async lambda given to one is async void: its
exception is rethrown on the thread it resumed on, and off a UI thread that ends the process. An
async `Select` makes each value a task nobody awaits, and a failure in one goes unobserved. The rule
reports an async lambda or anonymous method given to a void delegate parameter of System.Reactive's
`Observable` or `ObservableExtensions`, at its `async` keyword, and a `Select` whose selector returns
`Task` or `Task<T>`, at its name. What was measured is in
[the async lambda's entry](https://github.com/JanusMael/Bennewitz.Ninja.Inspections/blob/main/docs/exception-resilience.md#an-async-lambda-given-where-a-void-delegate-is-expected-is-async-void)
of `docs/exception-resilience.md`.

The fix is `SelectMany` with `Observable.FromAsync`, which awaits the work and carries its failure to
`onError`, or a synchronous handler:

```csharp
source.SelectMany(value => Observable.FromAsync(() => SaveAsync(value)))
    .Subscribe(_ => { }, error => log.Error(error));
```

A `Select` whose tasks go straight to `Concat`, `Merge` or `Switch` is not reported: those take an
observable of tasks and await each. An async lambda given to any other void delegate is
`Microsoft.VisualStudio.Threading.Analyzers`' VSTHRD101, and an async void method passed as a method
group is its VSTHRD100, at the method, so neither is reported here. Inert in a compilation that
cannot name `System.Reactive.Linq.Observable`.

### BNCQ1007

**A producer built by Observable.Create catches what OnNext throws.** No counterpart.

A subscriber's throw comes out of `OnNext` after Rx has disposed the producer's subscription. A catch
around the call keeps that failure to itself, and nothing the producer sends that observer afterwards,
its `OnError` included, reaches anyone: every subscriber of a shared source stops, and none is told why.
A producer that ends itself before the call is reported too, since its catch still speaks to nobody. The rule reports the `OnNext` of the observer
`Observable.Create` hands its delegate, followed into the lambdas and local functions written inside
it, when the call sits in a try block whose catch can carry on: its end can be reached, or it
continues a loop. What was measured is in
[the producer's entry](https://github.com/JanusMael/Bennewitz.Ninja.Inspections/blob/main/docs/exception-resilience.md#a-producer-that-catches-its-subscribers-throws-talks-to-a-dead-observer)
of `docs/exception-resilience.md`.

The fix is to catch only the producer's own work, and call `OnNext` outside the try:

```csharp
string text;
try
{
    text = File.ReadAllText(path);
}
catch (IOException error)
{
    observer.OnError(error);
    return Disposable.Empty;
}

observer.OnNext(text);
```

A catch that rethrows, returns or breaks out is not reported. Neither is one that hands the exception
on: a try around the `OnNext` alone, whose catch always calls a delegate from a parameter, a field or a
property with what it caught. Whoever gave the delegate is told, and can end the producer. A log line does
not count, and neither does `onFailed?.Invoke(error)`, which may tell nobody. That is the form for a
timer's callback, which [`BNCQ1009`](#bncq1009) wants wholly inside a try:

```csharp
timer = new Timer(_ =>
{
    try { observer.OnNext(Read()); }
    catch (Exception error) { onFailed(error); }
});
```

A catch around a `Subject`'s `OnNext` is not reported either: there it is a guard, and the subject's other subscribers kept every value. Inert
in a compilation that cannot name `System.Reactive.Linq.Observable`.

### BNCQ1008

**A gate taken in a body is released outside a finally clause.** No counterpart.

One throw between taking a gate and releasing it leaves the gate taken, and every later caller
waits for good. The rule reports a release outside a `finally` clause in a body that takes the same
field, local or parameter: `SemaphoreSlim` (`Wait`, `WaitAsync`, `Release`), `Semaphore`
(`WaitOne`, `Release`), `Mutex` (`WaitOne`, `ReleaseMutex`), `Monitor` (`Enter`, `TryEnter`,
`Exit`, on the object passed) and `ReaderWriterLockSlim` (its `Enter`, `TryEnter` and `Exit`
methods). What was measured is in
[the semaphore's entry](https://github.com/JanusMael/Bennewitz.Ninja.Inspections/blob/main/docs/exception-resilience.md#a-semaphore-taken-without-tryfinally-stays-taken)
of `docs/exception-resilience.md`.

The fix is to release it in the `finally` of a try that starts once it is taken:

```csharp
await gate.WaitAsync();
try
{
    Save();
}
finally
{
    gate.Release();
}
```

Each lambda, anonymous method and local function is a body of its own, so a gate taken in a method
and released by a continuation it schedules is not reported: the release belongs to the
continuation, and nothing in the method could put it in a `finally`. Inert in a compilation that can
name none of the five types.

### BNCQ1009

**A callback no caller catches is not wholly inside a try/catch.** No counterpart.

Nothing above these callbacks catches, so a throw in one goes where nobody can handle it:

| Callback | A throw there |
|---|---|
| A `System.Threading.Timer` callback, a `Thread`'s start, a `ThreadPool.QueueUserWorkItem` callback | ends the process |
| A `Process` `OutputDataReceived`, `ErrorDataReceived` or `Exited` handler | ends the process |
| A finalizer | ends the process, at the collection that runs it |
| A `FileSystemWatcher` `Created`, `Changed`, `Deleted` or `Renamed` handler | ends the process on Windows, and silences the watcher on Linux |
| A `System.Timers.Timer` `Elapsed` handler | is swallowed for good: the timer keeps ticking and nothing reports it |

The rule reports such a body when it is not wholly inside one try statement whose catch takes
`Exception`, or everything, and does not end in a `throw`, with no filter, or one that lets only a
fatal exception through. It reads a lambda, an
anonymous method, and a method group naming a method or local function written in the same
compilation; a method from a reference is not opened. A delegate passed through a local is read
as what its declaration gives it, and reported at the local's name, unless the block declaring it
assigns it again, passes it by `ref` or `out`, or takes a reference to it. An empty body is not
reported. What was measured is in the timer, thread, watcher, process and finalizer entries of
[`docs/exception-resilience.md`](https://github.com/JanusMael/Bennewitz.Ninja.Inspections/blob/main/docs/exception-resilience.md#timers-and-threads).

The fix is one try/catch that logs, around the whole body:

```csharp
watcher.Created += (_, e) =>
{
    try
    {
        Load(e.FullPath);
    }
    catch (Exception error)
    {
        log.Error(error, "Could not load {Path}", e.FullPath);
    }
};
```

A catch-all that lets a fatal exception through guards the body as well. Use it where a check
reports a catch-all with no filter, as CodeQL's `cs/catch-of-all-exceptions` does. The filter
tests the caught variable with `is not` against fatal types alone: `OutOfMemoryException`,
`StackOverflowException` and `AccessViolationException`. It may be written `e is not F`,
`e is not (F or G)`, `e is not F and not G`, `e is not F && e is not G`, `!(e is F)` or
`!(e is F or G)`:

```csharp
catch (Exception error) when (error is not OutOfMemoryException)
```

On .NET 10 neither a stack overflow nor an access violation reaches a catch, so the exception such a
filter lets past is an `OutOfMemoryException`, which ends the process wherever it surfaces. Any other
filter decides at run time what it lets through, so the body is still reported.

The body is judged as written. A body that only posts to a dispatcher, or calls a method that
catches for itself, is still reported, because the rule cannot see what a call throws; suppress it
there, with the reason. Only the callbacks measured to end the process or swallow the throw are
read. A `DispatcherTimer`'s `Tick` is Avalonia's, and [`BNCQ3001`](#bncq3001)'s.

So the finding is the shape: on the family's repositories and a real application's code, 12 of its
13 findings could not throw on real input, and the one that could was a probe that throws on
purpose. Inert in a compilation that can name none of the six types.

### BNCQ1011

**A key given to a marked parameter is not one of its key class's constants.** Counterpart:
[`BNAQ1011`](https://github.com/JanusMael/Bennewitz.Ninja.Inspections/blob/main/docs/assemblyquality.md#bnaq1011),
whose section shows the attribute and how to declare it once.

A helper marks its key parameter with `Bennewitz.Ninja.ResourceKeyAttribute`, naming the class whose `const string`
fields are its keys, and every value an argument to it can take must be one of them, named, so that renaming a key
changes every use of it:

```csharp
DialogColors.Brush(DialogColors.Accent);   // clean
DialogColors.Brush("Dialog.Accent");       // BNCQ1011: a literal, though it equals the key
```

- **A key is followed** through locals, conditionals, `??`, switch expressions and tuples, and through a parameter
  to every caller in the compilation, to a depth of eight. A path ends clean at a constant of the key class, or at a
  parameter marked with the same class, whose own callers are checked where they call.
- **Anything else is reported at the argument**, and the message names each value and where it arises: a literal,
  a constant of another class, a field that is not a constant, a property, a call's result, a computed or
  interpolated string, an element of an array, a `foreach` variable, a lambda's parameter, and the parameter of a
  method whose callers the compilation cannot all see, one visible outside the assembly, one that overrides or
  implements another, one made into a delegate, and one no call in the compilation makes.
- **A marked method made into a delegate** is reported where it is made, since no call shows its keys.
- ⚠ **Stricter than `BNAQ1011` on a literal.** IL cannot tell `"Dialog.Accent"` from `DialogColors.Accent`, since a
  `const` is compiled into each use; source can, and only the named constant follows a rename.
- **A table of keys is not followed.** A key read out of an array is reported, as `BNAQ1011` reports it in IL. Call
  the helper once per key instead, each line pairing its key with whatever goes with it:

  ```csharp
  Paint(Tokens.Added, DialogColors.Brush(DialogColors.Added));
  Paint(Tokens.Removed, DialogColors.Brush(DialogColors.Removed));
  ```

Whether every constant of the key class is passed somewhere stays with `BNAQ1011`, which reads every project's
calls; a compilation sees its own. A mark whose class the compiler cannot read is not checked. A file a tool wrote,
by its name or its `<auto-generated>` header, is read for the calls it makes and never reported. Inert in a
compilation that cannot name the attribute, declared in it or in an assembly it references.

### BNCQ1012

**A log template is not in the family's one form.** No counterpart: a template exists only in source.

Every log line the family writes takes one form, so one search finds every line of a kind and every value by its
key:

```text
[Backup.Tab] index={Index} tab="{Tab}" elapsedMs={ElapsedMs}
```

- **A tag first:** `[Area.Kind]`, each part an upper-case letter and then letters or digits, one dot, nothing
  before it. `[Area]` alone is not the form.
- **Then key=value pairs only:** one space before each, a camelCase key, `=` and a value, and nothing after the last
  pair. A value is quoted, `tab="{Tab}"`, or a run with no space and no quote, `elapsedMs={Ms}`; free text is quoted.
- **`{{` and `}}`** are literal braces.

The rule reads the template of these calls, by its template parameter, so an overload added later is read too:
- Microsoft.Extensions.Logging's `LogTrace` to `LogCritical` and `Log`.
- `LoggerMessage.Define` in every arity, and the `Message` of `[LoggerMessage]`.
- Serilog's `Verbose` to `Fatal` and `Write`, on `Serilog.Log`, on `Serilog.ILogger` and on every type that
  implements it.

It reports the first place a template leaves the form, and what is there. It also reports:
- **A template that is not a constant**, a literal, a `const` or a concatenation of them, since its form cannot be
  read, and an interpolated template gives a structured sink no holes to keep.
- **A hole whose format is `l`.** The family's `{Message:lj}` sinks already apply it to every string, and on an enum
  it throws or drops the line.
- **An enum, or a nullable one, given to a hole.** Those sinks print it quoted, `level="Warning"`, where every other
  identifier is bare, so pass its name, `mode.ToString()`.

How a hole is matched to its argument:
- by position, or by number where every hole is numbered;
- by parameter name, ignoring case, for `[LoggerMessage]`;
- by type argument for `Define`.

Where holes and arguments do not pair, the compiler's own analyzers say so, and no enum is placed.

Whether a line is one per user action, what a value may hold, and whether a bare hole holds free text are review's.
`BeginScope` writes no line, and is not read.

No template is exempt by its shape. A line that passes on one already written is suppressed where it is, with its
reason, as a sink that writes an already rendered line does:

```csharp
#pragma warning disable BNCQ1012 // Writes a line already rendered in the form.
inner.Write(level, "{RawLine}", line);
#pragma warning restore BNCQ1012
```

Text forwarded from elsewhere that is not yet a line is a quoted value of a line in the form, as
`line="{EventLine}"` after the line's own tag.

A file a tool wrote, by its name or its `<auto-generated>` header, is not read. A `[GeneratedCode]` attribute
decides nothing: Roslyn takes a partial method for generated code where its other half carries one, so the attribute
would hide a consumer's own `[LoggerMessage]` method and the body of an MVVM Toolkit `On…Changed` hook.

Inert in a compilation that names neither `Microsoft.Extensions.Logging.ILogger` nor `Serilog.ILogger`.

### BNCQ1013

**A console app's run leaves state in the process.** No counterpart: an app checks its own compiled fields in its own
tests.

A console app built on AppServices' `AppMain.RunConsoleAsync` hands its work to a run that tests call case after case,
in one process. Whatever one run leaves in the process, the next run meets, so a run keeps its state to itself:

```csharp
internal static class LineCount
{
    private static int counted;                    // BNCQ1013: every run in the process shares it

    public static int Run(TextReader input, TextWriter output)
    {
        Console.Error.WriteLine("counting");       // BNCQ1013: the process's console, not the run's
        Log.Information("[Count.Start] ok=true");  // BNCQ1013: Serilog's static logger
        output.WriteLine(input.ReadToEnd().Length); // clean: the streams the run was handed
        return 0;
    }
}
```

- **The console is the process's.** Every use of a member of `System.Console` is reported outside `Main`'s own body:
  a property read or written, a method called or made into a delegate, an event subscribed, through
  `using static System.Console` too. A lambda or a local function declared in `Main` is not `Main`, since the work it
  holds runs inside the run. Top-level statements are `Main`'s body. Read and write only the streams `Main` hands
  the run.
- **Serilog's static logger is the process's.** Every use of a member of `Serilog.Log` is reported, `Main`
  included: `Log.Logger` read or assigned, a line logged, `ForContext`, `CloseAndFlush`, and a method group of any of
  them. Create the log in the run and hand it on as an `ILogger`.
- **A static field outlives every run.** One is reported unless it is `const`, `readonly` of an immutable type, or
  marked. A static auto-property is its backing field, `readonly` when it has no setter, and a static field-like
  event is a field that is not `readonly`. `[ThreadStatic]` changes nothing.

A type is immutable when it is one of these:
- a special type, `bool`, `char`, a number, `decimal`, `string`, `nint`, `nuint` or `DateTime`, or an enum;
- `TimeSpan`, `DateTimeOffset`, `DateOnly`, `TimeOnly`, `Guid`, `Uri`, `Version`, `Type`, `Regex`,
  `CompositeFormat`, `StringComparer`, `Rune`, `XName`, `XNamespace`, `PropertyChangedEventArgs`,
  `PropertyChangingEventArgs` or `System.Threading.Lock`;
- a delegate;
- a `Nullable<T>` or a value tuple whose type arguments are immutable;
- an `Immutable…` collection, a `FrozenSet<T>` or a `FrozenDictionary<TKey, TValue>` whose type arguments are
  immutable, never a nested `Builder`;
- a sealed class the compilation declares whose instance fields are all `readonly` and immutable, or a struct it
  declares whose instance fields are immutable, read through every type they hold.

A `readonly` field of type `object` made by `new object()` or `new()` is a lock, and immutable too. Anything else is
mutable: an array, an interface, `object`, a type parameter, a class that is not sealed, and every other type from
another assembly, whose private fields the compiler cannot see.

What runs share by design is marked, with the reason they may. Declare the mark once in the app, as
`ResourceKeyAttribute` is declared; it is found by its full name in any assembly the app can see:

```csharp
namespace Bennewitz.Ninja;

[AttributeUsage(AttributeTargets.Field)]
internal sealed class SharedAcrossRunsAttribute(string reason) : Attribute
{
    public string Reason { get; } = reason;
}
```

```csharp
[SharedAcrossRuns("one compiled pattern cache for every run")]
private static readonly ConcurrentDictionary<string, Regex> Patterns = new();

[field: SharedAcrossRuns("set once by the host before any run")]
public static TimeProvider Clock { get; set; } = TimeProvider.System;
```

The mark goes on the field. On an auto-property or a field-like event it is written `field:`, which puts it on the
field the compiled assembly holds, where a test over that assembly reads the same mark. A mark whose reason is blank
is reported.

Findings are reported only in a compilation that calls `AppMain.RunConsoleAsync`, by a call or a method group: an app
that references `AppMain` for `RunHostAsync` or `RunDesktop` is not a console run. A file a tool wrote, by its name or
its `<auto-generated>` header, is read for that call and never reported. Inert in a compilation that cannot name
`Bennewitz.Ninja.AppServices.EntryPoint.AppMain`, and in one that references `xunit.core`, `xunit.v3.core`,
`nunit.framework`, `Microsoft.VisualStudio.TestPlatform.TestFramework` or `MSTest.TestFramework`.

### BNCQ1014

**A view-model names a colour.** No counterpart: a colour is a constant or a call in the source, gone from the
assembly's shape.

A view-model states what it means, and the theme chooses the colour. A colour a view-model names is out of the theme's
reach in every variant at once, and nobody measures its contrast again:

```csharp
internal sealed class SaveChangeEntryViewModel : ObservableObject
{
    public string KindBackground => "#F57C00";            // BNCQ1014: a hex colour
    public Color KindColour => Color.FromRgb(245, 124, 0); // BNCQ1014: the same colour, built
    public IBrush KindBrush => Brushes.Orange;            // BNCQ1014: a colour by name
    public ChangeKind Kind { get; }                       // clean: what the view-model means
}
```

Give the meaning a token in each theme variant, and bind it through a converter over what the view-model states:
`Background="{Binding Kind, Converter={StaticResource ChangeKindToBrush}}"`.

- **A hex string.** A string constant whose whole value is `#` and 3, 4, 6 or 8 hex digits, in any spelling: a
  literal, verbatim, raw or UTF-8, a `const`, a concatenation of constants, or a constant interpolated string. It is
  reported where it is written, but where it is handed straight to a call this rule reports: `Color.Parse("#F57C00")`
  is reported once, at the call. A string that only holds a colour among other text, such as a message, is not one.
- **A colour built, or named.** In Avalonia's `Avalonia.Media` and WPF's `System.Windows.Media`: a `Color` made with
  `new`, its static `From…` methods, `Parse` and `TryParse`, and the members of `Colors` and `Brushes`; and Avalonia's
  `SolidColorBrush` and `ImmutableSolidColorBrush` made from a colour packed in a `uint`,
  `new SolidColorBrush(0xFFF57C00)`. In MAUI: `Microsoft.Maui.Graphics.Color` made with `new`, its static `From…`
  methods, `Parse` and `TryParse`, its conversion from `Vector4`, `Color c = new Vector4(1f, 0.5f, 0f, 1f);`, the
  members of `Microsoft.Maui.Graphics.Colors`, and the named brushes of `Microsoft.Maui.Controls.Brush`, not
  `Brush.Default`. A colour's arithmetic, such as WPF's `Color.Multiply`, names none, and neither does a brush made
  from a colour already made or one looked up from the theme's resources.

A view-model is any of these, and every type nested in one:
- a type whose name ends in `ViewModel`;
- a type declared in a file named `*ViewModel.cs`, or under a folder named `ViewModels`;
- a type whose base chain reaches a class whose name ends in `ViewModel` or `ViewModelBase`, or
  CommunityToolkit.Mvvm's `ObservableObject`, `ObservableRecipient` or `ObservableValidator`, or ReactiveUI's
  `ReactiveObject`, found by full name.

A file a tool wrote, by its name or its `<auto-generated>` header, is never reported, so the MVVM Toolkit's generated
half of a view-model is not; the body of an `On…Changed` hook, which a developer writes, is. Inert in a compilation
with no file path, type name or MVVM library that could hold a view-model, and in one that references `xunit.core`,
`xunit.v3.core`, `nunit.framework`, `Microsoft.VisualStudio.TestPlatform.TestFramework` or `MSTest.TestFramework`.

### BNCQ1015

**A string resource is read nowhere, or read by name.** No counterpart: a resource class's keys are properties the
compiler sees, and the markup that reads them reaches it as additional files.

A key that nothing reads ships unread in every locale, and a key read by name is one no check can see:

```csharp
// Localization/Strings.Designer.cs, which ResXFileCodeGenerator wrote
public static string Save => ResourceManager.GetString("Save", resourceCulture);
public static string Discard => ResourceManager.GetString("Discard", resourceCulture); // BNCQ1015: read nowhere

// Toolbar.cs
string label = Strings.Save;                                          // clean: read through its property
string? text = Strings.ResourceManager.GetString(name);               // BNCQ1015: read by name
```

- **A resource class** is a class the project declares, marked `[GeneratedCode]` by
  `System.Resources.Tools.StronglyTypedResourceBuilder`, which ResXFileCodeGenerator writes, or by
  `Microsoft.Build.Tasks.StronglyTypedResourceBuilder`, which MSBuild's `GenerateResource` writes, with a static
  `ResourceManager` of type `System.Resources.ResourceManager`; whatever its name or folder. Its keys are its other
  static properties but `Culture`.
- **A key is read** where the project's C# names its property outside the class, through an alias, `global::`,
  `using static`, `nameof` or an attribute's argument, in a file a tool wrote too; or where a XAML file the compiler
  is given as an additional file, `.axaml` or `.xaml`, names `Class.Key` outside an XML comment, as
  `{x:Static loc:Strings.Save}` does. A comment or a string that names it reads nothing. In markup the class is
  matched by its name alone, so where two resource classes share a name, a key of one written in markup counts as a
  read of the other's key of that name.
- **An unused key is reported at its property**, in the designer file. The file is regenerated, so a key that is read
  where the rule cannot see is suppressed once, by its property, with `Scope = "member"`, without which the compiler
  ignores the `Target`:
  `[assembly: SuppressMessage("Bennewitz.Ninja.CodeQuality", "BNCQ1015", Scope = "member", Target = "~P:App.Localization.Strings.Save", Justification = "…")]`.
- **A read by name is reported where it is written**: outside the class, a use of its `ResourceManager` or a
  `typeof` of it, in a file no tool wrote. Read each key through its property instead.

The rule reads one project. A key that only a test project or another assembly reads is reported, and suppressed as
above where that is meant.

Avalonia hands its markup to analyzers. WPF and MAUI do not, so in a project that references `PresentationFramework`
or `Microsoft.Maui.Controls` and is given no `.xaml` additional file, no key is reported unused; reads by name still
are. Hand the rule the markup to have the keys checked:

```xml
<ItemGroup>
  <AdditionalFiles Include="@(Page)" />      <!-- WPF -->
  <AdditionalFiles Include="@(MauiXaml)" />  <!-- MAUI -->
</ItemGroup>
```

Inert in a project that declares no resource class, and in one that references `xunit.core`, `xunit.v3.core`,
`nunit.framework`, `Microsoft.VisualStudio.TestPlatform.TestFramework` or `MSTest.TestFramework`.

### BNCQ1016

**A number parsed from text is range-checked with nothing refusing NaN.** No counterpart.

`double.TryParse` takes "NaN", and `Clamp`, `Min` and `Max` give NaN back whichever argument holds it. So a setting
edited by hand to `NaN` gets through its range check, and something far from it throws, or an integer made from it
is 0. What was measured is in
[the entry on NaN](https://github.com/JanusMael/Bennewitz.Ninja.Inspections/blob/main/docs/exception-resilience.md#nan-parses-as-a-number-and-passes-every-range-check)
of `docs/exception-resilience.md`.

```csharp
if (double.TryParse(text, out double seconds))
{
    Interval = TimeSpan.FromSeconds(Math.Clamp(seconds, 1, 30)); // BNCQ1016
}

if (double.TryParse(text, out double seconds) && double.IsFinite(seconds)) // clean
```

The rule reports `Clamp`, `Min` and `Max` of `Math`, `MathF`, `double` and `float`, at the method's name, where the
value is what `double` or `float` `Parse` or `TryParse` made. It follows the value inside one body, through locals, a
conversion and either side of a `?:`. A value that crosses a method, a field or arithmetic on the way is not followed,
so put the test beside the parse, where it guards every later use.

It is silent where something may have refused NaN already: `IsFinite`, `IsNaN`, `IsNormal` or `IsRealNumber` asked of
the value or of the result, a pattern, an ordering comparison, or a method that was given the value and gave it back.
A comparison silences it whichever way it goes, so `if (seconds <= 0) return;`, which lets NaN by, is not reported. A
running minimum or maximum, `most = Math.Max(most, value)`, and one parsed value against another check no range, and
are not reported either.

### BNCQ1017

**A stream is moved to its end after the StreamWriter over it is made.** No counterpart.

A `StreamWriter` leaves its encoding's byte order mark out only when the stream is already past its start as the writer
is constructed. Made first and moved to the end afterwards, it writes a mark inside the file at every append. An editor
does not show it, and a parser or a comparison trips over it. With `AutoFlush` set before the move, the mark goes over
the start of the file instead. What was measured is in
[the entry on the seek](https://github.com/JanusMael/Bennewitz.Ninja.Inspections/blob/main/docs/exception-resilience.md#a-streamwriter-made-before-the-seek-writes-a-byte-order-mark-inside-the-file)
of `docs/exception-resilience.md`.

```csharp
using var file = File.Open(path, FileMode.OpenOrCreate);
using var writer = new StreamWriter(file, encoding);
writer.BaseStream.Seek(0, SeekOrigin.End); // BNCQ1017

using var file = File.Open(path, FileMode.OpenOrCreate);
file.Seek(0, SeekOrigin.End);              // clean: the stream is past its start when the writer looks
using var writer = new StreamWriter(file, encoding);
```

The rule reports a `Seek` to `SeekOrigin.End`, or a `Position` set from a `Length`, on the writer's `BaseStream` or on
the stream it was given, where that is the first thing done after the writer is made, in the same body.

It is silent where the encoding is known to have no mark: none given, or `null`; `Encoding.ASCII`, `Latin1`, `Default`
and `UTF7`; `new UTF8Encoding(false)` and the other constructors with the mark off; and a `readonly` field that holds
one of those, or that another file or assembly declares. Any other encoding, a parameter or one your code detects, may
have a mark and is reported: the fix costs nothing where it has none. It is silent too where the stream was past its
start or empty: read or moved before the writer was made, opened with `FileMode.Append`, `Create`, `CreateNew` or
`Truncate`, or a new `MemoryStream`.

### BNCQ1018

**A nullable field filled by `??=` is read again with no lock.** No counterpart. **Off by default.**

`_origin ??= line; return _origin.Value;` reads the field twice, and another thread can set it to null in between:
"Nullable object must have a value". A `Nullable<T>` is also two pieces, a flag and a value, so any read of one that is
shared may give a value nobody stored. What was measured is in
[the entry on a shared `Nullable<T>`](https://github.com/JanusMael/Bennewitz.Ninja.Inspections/blob/main/docs/exception-resilience.md#-then-value-on-a-shared-nullablet-throws-or-gives-a-value-nobody-stored)
of `docs/exception-resilience.md`.

The fix is one lock around every use of the field, the reset included, or a field that holds one reference to an
immutable value. A local copy, or `return _origin ??= line;`, stops the exception and leaves the wrong number.

On one thread the form is correct, and the source seldom says which it is. The defect behind the rule was in a class
with no lock, timer or task of its own: the threads were in its owner. A rule that waited for a sign of threads would
have missed it, and one that does not wait reports correct code, so this one is off. Of the three classes with this
form that were found on real code, one was the defect, one is read by one thread, and one never sets its field back to
null. Turn it on for the code that several threads share:

```ini
[src/Shared/**.cs]
dotnet_diagnostic.BNCQ1018.severity = warning
```

It reports the first `.Value` read of the same field, of the same object, after the `??=` in the same body, unless one
`lock` statement holds both. No other guard is read, so suppress it under a semaphore, with the reason. A property and
a `[ThreadStatic]` field are left alone.

### BNCQ1019

**The function given to RetryWhen limits the retries with Take.** No counterpart.

`RetryWhen` ends when the sequence its function returns ends. `failures.Take(n)` completes with the failure that starts
the last retry, so a last try that has to wait is disposed before it answers, and the subscriber hears a completion.
When every try fails it hears a completion too, and no error. A try that answers at once is over before that, so a test
with an instant source passes. What was measured is in
[the entry on `RetryWhen`](https://github.com/JanusMael/Bennewitz.Ninja.Inspections/blob/main/docs/exception-resilience.md#retrywhen-over-taken-ends-the-sequence-as-the-last-try-starts-and-no-error-reaches-anyone)
of `docs/exception-resilience.md`.

```csharp
source.RetryWhen(failures => failures.Take(3).Delay(wait, scheduler)); // BNCQ1019

source.RetryWhen(failures => failures.SelectMany((error, i) =>         // clean
    i < 3 ? Observable.Timer(wait, scheduler) : Observable.Throw<long>(error)));
```

The rule reports a `Take` by count, at its name, in a lambda or an anonymous method given to `RetryWhen`, where the
chain from the failures to what the function returns holds nothing else but `Delay`, `Select`, `SelectMany`, `Do`,
`Where` and `ObserveOn`: each was measured to end the retry so. Any other operator, a `Concat` or a `Merge` that may
keep the sequence alive among them, leaves the call unread.

`TakeWhile((_, i) => i < 3)` is not reported. It lets the last try finish, and it hides the last failure on purpose
where the retry sits inside a sequence that must outlive it, as under a `Switch`; report the failure in a `Do` before
the `RetryWhen` there. Inert in a compilation that cannot name `System.Reactive.Linq.Observable`.

### BNCQ1020

**A null-conditional operator before Should() skips the assertion where the value is null.** No counterpart.

A `?.` skips the whole rest of its chain when what comes before it is null, and an assertion written in that chain is
part of the rest. So the test passes exactly where it should fail, and no compiler or .NET analyzer says so:

```csharp
line?.Text.Should().Be("a");     // BNCQ1020: checks nothing where line is null
line?.Should().NotBeNull();      // BNCQ1020: can never fail

(line?.Text).Should().Be("a");   // clean: the chain ends at the parenthesis, and a null fails
line.Should().NotBeNull();       // clean, and so is a line?. after it
```

Measured on .NET 10 with AwesomeAssertions 9.6.0: on a null, both forms marked above pass, and both of their mends fail.

The rule reports the `Should` a `?.` or a `?[` on the same chain can skip, and names the value whose null skips it. It is
silent where:

- the value was asserted not null earlier in the same block or one around it, by `Should().NotBeNull()`, or by a call named
  `NotNull` or `IsNotNull` given the value. A chain with two `?.` needs both values asserted;
- a null would pass the assertion too: `BeNull`, `BeNullOrEmpty`, `BeNullOrWhiteSpace` or `NotBe`, with nothing after it.

In 60 public repositories with such tests it reports 124 assertions. 92 of them are in one repository. Of the other 32, 26 hide a value that is missing, and six skip on purpose. An
assertion skipped on purpose, for a value that may rightly be absent, reads better in an `if`; suppress it otherwise.

It is tied to the name `Should`, on whatever type declares it: Shouldly's `ShouldBe` and an asserting extension of
another name are not read. Inert in a compilation that cannot name `AssertionExtensions` of FluentAssertions or
AwesomeAssertions.

### BNCQ1021

**A pattern names a constant where a type has the same name.** No counterpart.

In a pattern where a constant may stand, the compiler looks a bare name up as a constant before it takes it as a type. So
in a class with a constant named as a type is, the pattern compares with the constant's value, and no compiler or .NET
analyzer says so:

```csharp
private const string Marker = "marker";

if (o is Marker) { }                 // clean: tests for the type
if (o is not Marker) { }             // BNCQ1021: true of every Marker
if (o is Marker or Other) { }        // BNCQ1021: false of a Marker
int n = o switch { Marker => 1, _ => 0 };   // BNCQ1021: the arm is not taken for a Marker

if (o is not Shadow.Marker) { }      // clean: the type, by its namespace
if (o is not Marker { }) { }         // clean: the type
if (o is not Checks.Marker) { }      // clean: the constant, by its class
```

Measured on .NET 10: [the entry in `docs/exception-resilience.md`](https://github.com/JanusMael/Bennewitz.Ninja.Inspections/blob/main/docs/exception-resilience.md#names-and-patterns) has each
pattern beside each kind of member. A property of the type's name is not reported, because the compiler refuses it, with
CS0150.

The rule reports the bare name, in a pattern or a `case` label, wherever it is a constant field or local and a type of
that name is in reach. It is silent where:

- the value tested could never be of that type, as a `string` could not, or always is, so a `switch` over a string with
  constants for its cases is clean;
- the type is static or generic, which the bare name could not test for.

To compare with the constant, name it by its class. Inert below C# 9, where a bare type is no pattern.

### BNCQ3001

**An Avalonia DispatcherTimer's Tick handler is not wholly inside a try/catch.** No counterpart.

One throw from a `Tick` handler stops the timer for good. `IsEnabled` still reads true,
`Dispatcher.UnhandledException` never hears of it, and the exception surfaces only as an unobserved
task's, at some later garbage collection. The rule reports a handler given by `Tick +=` or to the
constructor that takes one, judged as [`BNCQ1009`](#bncq1009) judges a body. `DispatcherTimer.Run`
and `RunOnce` were not measured, and are not read. What was measured is in
[the `DispatcherTimer` entry](https://github.com/JanusMael/Bennewitz.Ninja.Inspections/blob/main/docs/avalonia-gotchas/dispatcher.md#one-throw-from-a-dispatchertimers-tick-stops-the-timer-for-good-while-isenabled-reads-true-and-dispatcherunhandledexception-never-hears-of-it)
of `docs/avalonia-gotchas/dispatcher.md`.

The fix is one try/catch that logs, around the whole body, its catch-all unfiltered or letting only a
fatal exception through, as [`BNCQ1009`](#bncq1009) says. On the family's repositories and a real
application's code the rule reported one handler, which could not throw on real input; suppress such
a finding there, with the reason. The rules about Avalonia are numbered from `BNCQ3001`, so they stand apart from the rest. Inert in a
compilation that cannot name `Avalonia.Threading.DispatcherTimer`.

### BNCQ3002

**A wait blocks on the task a headless dispatch returns.** No counterpart.

Avalonia's `HeadlessUnitTestSession` completes the task `Dispatch` returns on its one consumer thread, so the
rest of a test that awaited a dispatch, and xUnit's start of the next test, can run on that thread. A wait
there for another dispatch waits on the only thread that could run it, and the test run never ends;
Microsoft.Testing.Platform's `--timeout` does not end it either. Whether it happens depends on the order the
tests run in, so a suite can pass locally and hang in CI. Measured on Avalonia 12.1.3, where every wait the
rule reads hung after an awaited dispatch; the source is unchanged at 12.1.6. What was measured is in
[the entry on blocking on `Dispatch`](https://github.com/JanusMael/Bennewitz.Ninja.Inspections/blob/main/docs/avalonia-gotchas/headless-threads.md#a-headless-test-that-blocks-on-headlessunittestsessiondispatch-can-hang-the-run-depending-on-test-order)
of `docs/avalonia-gotchas/headless-threads.md`.

The rule reports the task's `Wait`, in any overload, its `Result`, `GetAwaiter().GetResult()`, through
`ConfigureAwait` too, and `Task.WaitAll` or `Task.WaitAny` given the task, where the task is a call to any
`Dispatch` overload or a local that holds one. It reports a wait wherever it is, in a helper or inside a
dispatched action, which blocks the session's thread on itself every time. A task held in a field, a
parameter or a return value is not followed.

The fix is to await the dispatch and make the test `async Task`; where the assembly has an `[AvaloniaFact]`,
[`BNCQ3008`](#bncq3008) asks for an `await Task.Yield()` after it. A wait inside a
delegate that `Task.Run` runs, before any `await` in it, never runs on the session's thread, and neither
does a `Result` read after the task was awaited: suppress such a finding where it is, with the reason, or
take the value from the `await`. Inert in a compilation that cannot name
`Avalonia.Headless.HeadlessUnitTestSession`, which is every project that does not reference
`Avalonia.Headless`.

### BNCQ3003

**An Avalonia resource lookup's key does not come from a marked parameter.** No counterpart of its own number:
[`BNAQ1010`](https://github.com/JanusMael/Bennewitz.Ninja.Inspections/blob/main/docs/assemblyquality.md#bnaq1010)'s
`KeyParameter` option asks the same of the shipped assembly.

A resource key is a string nothing checks: a misspelt or renamed key finds nothing, and the lookup falls back
without a word. So every lookup goes through a helper whose key parameter is marked with
`Bennewitz.Ninja.ResourceKeyAttribute`, and [`BNCQ1011`](#bncq1011) holds every key the helper is given to the
constants of its key class:

```csharp
internal static IBrush Brush([ResourceKey(typeof(DialogColors))] string key) =>
    Application.Current!.FindResource(key) as IBrush ?? Brushes.Gray;   // clean: the key is the marked parameter
```

The lookups, measured on Avalonia 12.1.3:
- `TryGetResource` on any type that implements `IResourceNode`: an application, a control, a resource dictionary, a
  `Styles` collection;
- the `TryGetResource`, `FindResource`, `TryFindResource` and `GetResourceObservable` extensions;
- a `DynamicResourceExtension` or a `StaticResourceExtension` given a key, by its constructor or its `ResourceKey`.

The key is found by its parameter's name, since two overloads put a theme variant first, and followed as
`BNCQ1011` follows one, directly or through private methods. A lookup is reported wherever a value its key can take
is not a marked parameter: a constant, a literal or a computed key, inside a marked method as anywhere else, and
every lookup of a compilation that marks nothing. Adding a resource to a dictionary is not a lookup.

The fix is to route the lookup through a marked helper, declaring the attribute once in the lowest project that needs
it, as `BNAQ1011`'s section shows. A test project is not read: a test that asserts a theme looks its key up on
purpose. A file a tool wrote, by its name or its `<auto-generated>` header, is read for the calls it makes and never
reported. Inert in a compilation that does not reference `Avalonia.Base`, directly or through another package or
project, and in one that references `xunit.core`, `xunit.v3.core`, `nunit.framework`,
`Microsoft.VisualStudio.TestPlatform.TestFramework` or, from MSTest 4, `MSTest.TestFramework`.

### BNCQ3004

**A headless test assembly does not state its isolation, or states PerAssembly with no warm-up.** No
counterpart.

Under Avalonia's default isolation, `PerTest`, the headless session clears the UI thread as each dispatch
starts and ends, so a thread an earlier test left running can take it, and a dispatch fails in
`VerifyAccess`, now and then, in whichever test comes next. `PerAssembly` avoids that, but gives every test in
the assembly one application, which breaks ordinary tests beside the headless ones, and it needs one dispatch
before any test, or a thread that reads `Dispatcher.UIThread` first owns it for good. Neither level is right
everywhere, so the rule asks that the choice be written. What was measured is in
[the entry on `PerTest` isolation](https://github.com/JanusMael/Bennewitz.Ninja.Inspections/blob/main/docs/avalonia-gotchas/headless-threads.md#under-headless-pertest-isolation-a-thread-that-reads-dispatcheruithread-as-a-dispatch-starts-takes-the-ui-thread-and-the-dispatch-fails-in-verifyaccess)
of `docs/avalonia-gotchas/headless-threads.md`.

A headless test assembly is one that declares `[assembly: AvaloniaTestApplication]`, has an `[AvaloniaFact]` or
`[AvaloniaTheory]` test, or calls `HeadlessUnitTestSession.Dispatch`, as plain `[Fact]`s that run headless do.
With no `[assembly: AvaloniaTestIsolation]`, the finding is on the `AvaloniaTestApplication` attribute, or else
on the first such test or call. State `PerTest` where ordinary tests share the assembly, and `PerAssembly` where
every test runs through the session. Under `PerAssembly`, the finding is on the isolation attribute unless an
`[assembly: AssemblyFixture(typeof(X))]` warms up: `X` calls `Dispatch` in a method or constructor it declares,
or in a method the compilation declares that one of them calls, one call deep, not through a virtual or
interface method or a delegate.

```csharp
[assembly: AvaloniaTestApplication(typeof(TestApp))]
[assembly: AvaloniaTestIsolation(AvaloniaTestIsolationLevel.PerAssembly)]
[assembly: AssemblyFixture(typeof(HeadlessWarmUp))]

public sealed class HeadlessWarmUp : IAsyncLifetime
{
    public async ValueTask InitializeAsync()
    {
        await Session.Dispatch(() => { }, CancellationToken.None);
        await Task.Yield();   // leaves the session's thread, or the first [AvaloniaFact] waits for itself
    }

    public ValueTask DisposeAsync() => default;
}
```

Inert in a compilation that cannot name `Avalonia.Headless.HeadlessUnitTestSession`, which is every project
that does not reference `Avalonia.Headless`, directly or through another package or project.

### BNCQ3005

**Whether an application exists decides whether work runs on the UI thread.** No counterpart.

A branch that runs work inline when `Application.Current` is null, and posts it to a dispatcher otherwise,
takes an application for a running message loop. Under headless `PerAssembly` isolation every test in the
assembly sees the session's application, whose dispatcher runs only inside a dispatch, and after an
application's main loop has ended nobody pumps it either, so the posted work never runs. Such a branch broke
ordinary tests the moment their assembly moved to `PerAssembly`, which
[the entry on `PerTest` isolation](https://github.com/JanusMael/Bennewitz.Ninja.Inspections/blob/main/docs/avalonia-gotchas/headless-threads.md#under-headless-pertest-isolation-a-thread-that-reads-dispatcheruithread-as-a-dispatch-starts-takes-the-ui-thread-and-the-dispatch-fails-in-verifyaccess)
of `docs/avalonia-gotchas/headless-threads.md` records.

The rule reads a condition, in an `if` with an `else` or a conditional expression, that tests
`Application.Current` against null, by `is null`, `is not null`, `== null`, `!= null`, or `is { }` and
`is not { }` with or without a variable, alone or joined to other tests by `&&`, `||` or `!`, where one arm
calls `Post`, `InvokeAsync`, `Invoke` or `RunJobs` on a dispatcher and the other does not. A null-guarded read,
`Application.Current?.PlatformSettings`, or an `is { } app` that guards a use of `app`, chooses no thread and is
not reported, and neither is an `if` with no `else`.

The fix is to decide by the thread, `Dispatcher.UIThread.CheckAccess()`, or to take the dispatcher as a
dependency a test can replace. Inert in a compilation that does not reference `Avalonia.Base`, directly or
through another package or project, or cannot name `Avalonia.Application`.

### BNCQ3006

**A converter reads the application's theme.** No counterpart.

`Application.ActualThemeVariant` and `RequestedThemeVariant` are Avalonia properties whose getters check the
thread. Measured on Avalonia 12.1.3, read through `Application.Current` from a thread other than the UI
thread, both threw `InvalidOperationException`, every time, while `Resources`, `Styles`, `TryGetResource`,
`FindResource` and `TryFindResource` read on any thread. A binding calls its converter on the UI thread, so a
running application never shows it; a test that calls the converter itself, outside a dispatch, does, and under
headless `PerAssembly` isolation, where every test sees an application, the converter's own null check on
`Application.Current` no longer keeps it away.

The rule reports, in a type that implements `IValueConverter` or `IMultiValueConverter`, a `Convert` or
`ConvertBack` that reads either member on the application: in its own body; in a method the compilation
declares that it calls and that reads `Application.Current` itself, a property's getter included; or wherever
either hands the application on, as an argument to a method the compilation declares, at any depth. A call
through a virtual or interface method or a delegate is not followed. The finding is on the method, and its
message names the method that reads the member.

The fix is to take the theme from the binding, as a `MultiBinding` value or a converter parameter, or to
resolve the brush in the view. Inert in a compilation that does not reference `Avalonia.Base`, directly or
through another package or project, or cannot name `Avalonia.Application`.

### BNCQ3007

**A window's bounds are saved as it moves, with nothing checking them against the screen.** No counterpart.

Avalonia keeps no normal bounds of a window, so an application that reopens its window where it was records the
position and the size as they change, usually behind a test that `WindowState` is `Normal`. On Windows that test
lets the wrong ones by: a maximise or a minimise changes the bounds first and the state last. Measured on Avalonia
12.1.3, with a maximise and a minimise asked by the title bar's message or by `ShowWindow`: the handler recorded the
screen's bounds 6 times of 6, and (-32000, -32000) 6 of 6, with the state still `Normal`, and kept them after the
window was restored. The window then reopens as large as the screen, or off every screen.

```csharp
PositionChanged += (_, _) => Remember();
Resized += (_, _) => Remember();

void Remember()
{
    if (WindowState == WindowState.Normal)
        _normal = new PixelRect(Position, PixelSize.FromSize(ClientSize, 1));   // BNCQ3007
}
```

⚠ **A test that maximises by setting `WindowState` passes on this code**, since the state then changes first. Drive
the title bar, or send the window `WM_SYSCOMMAND`.

The fix is to read the bounds and the state together in a job posted to the dispatcher, by when the state has
changed, 18 of 18 measured from a posted job and 18 of 18 from a timer:

```csharp
void Remember() => Dispatcher.UIThread.Post(() =>
{
    if (WindowState == WindowState.Normal)
        _normal = new PixelRect(Position, PixelSize.FromSize(ClientSize, 1));
});
```

⚠ **For Linux, compare the bounds with the screen's working area there too.** On X11 a window restored maximised can
read `Normal` for up to nearly a second, so later is safer and not safe. The comparison is no mend by itself in the
handler, on Windows: the move arrives before the size, so bounds at (-8, -8) with the old size fill nothing.

**What it reads.** A path starts at a handler of a window's `PositionChanged`, `Resized` or `SizeChanged`, at an
override of `OnResized` or `OnSizeChanged` in a window, or at a handler of its `PropertyChanged`, or an override of
`OnPropertyChanged`, that names `ClientSizeProperty`, `BoundsProperty`, `WidthProperty` or `HeightProperty`. It goes on
through the type's own methods, local functions, lambdas and property getters, and ends at a call into another type,
except for a function handed to that call. The rule reports the first place on it that keeps one window's `Position`
and its size, both: in a field, a property, an element or a local the handlers share, or by a call into another type.
One finding for a type.

**What silences it**, and how far to trust the silence:

- **A read of `Screen.WorkingArea` or `Screen.Bounds` anywhere on the path**, whether it checks anything or not. One
  in the handler is taken for a check too, though the comparison alone is not enough there.
- **A read of the window's `WindowState` on a part that runs later**: in a `DispatcherTimer`'s `Tick`, in what is posted
  to the dispatcher, after an `await`, or in a function handed to another type. Right on Windows; on X11, see above.
- **A `WindowState` test in the handler itself never does.** It is the mistake. Nor does handing the state on with the bounds:
  the rule does not follow them into the other type. A type that keeps recent bounds and drops the last ones when the state
  leaves `Normal` was right on Windows and wrong on X11, 3 runs of 3.

**What it does not see:** a handler attached in XAML or by `AddClassHandler`, an Rx subscription, a handler in another
type, a delegate read from a field, a timer handed in, a local given more than one value, the position or size an
event's arguments carry, and bounds saved as one string. Bounds saved as the window closes have no order to get wrong, and
need the state test alone: [`BNCQ3010`](#bncq3010) asks for it.

It is silent where the bounds go to another window, a control, a log or native code. Code that keeps a window's bounds
and never saves them, such as a backdrop that follows its window, a preview placed beside it, or a file compiled for
Linux alone, looks the same as the mistake. Suppress it there, with the reason:

```csharp
#pragma warning disable BNCQ3007 // The glass behind this window follows it; its bounds are never saved.
_backdrop.MoveTo(Position, ClientSize);
#pragma warning restore BNCQ3007
```

Inert in a test project, one that references xUnit, NUnit or MSTest, and where the compilation cannot name
`Avalonia.Controls.Window` and `Avalonia.Platform.Screen`. The order of the events, and how the bounds go wrong under
openbox on X11, are in
[the entry on `WindowState`](https://github.com/JanusMael/Bennewitz.Ninja.Inspections/blob/main/docs/avalonia-gotchas/window-state.md#windowstate-changes-after-a-windows-bounds-on-win32-and-can-change-before-them-on-x11-so-the-last-bounds-seen-while-normal-saves-the-maximised-ones)

### BNCQ3008

**A test or a fixture ends on the headless session's thread.** No counterpart.

Avalonia's `HeadlessUnitTestSession` completes the task `Dispatch` returns on its one thread, so what follows an
awaited dispatch runs there, xUnit's start of the next test included. An `[AvaloniaFact]` or `[AvaloniaTheory]`
blocks on a dispatch of its own as it starts. Started on that thread, it waits for itself, and the run never ends.
Nothing in your code blocks, so [`BNCQ3002`](#bncq3002) has nothing to report. Whether it happens depends on the
order the tests run in.

```csharp
[Fact]
public async Task Shows()
{
    await Session.Dispatch(() => new MainWindow().Show(), CancellationToken.None);   // BNCQ3008
}

[Fact]
public async Task Shows()
{
    await Session.Dispatch(() => new MainWindow().Show(), CancellationToken.None);
    await Task.Yield();   // leaves the session's thread: clean
}
```

Each form was measured on Avalonia 12.1.3, twice, with an `[AvaloniaFact]` run after it:

| The run hung | The run went on |
|---|---|
| The dispatch awaited, or its task returned | `await Task.Yield()` after it |
| `ConfigureAwait(false)`, or `ForceYielding` | A delay, or other work, awaited after it |
| A local that holds the task, `Task.WhenAll`, `Task.Run` around it | A task held in a local that had finished before the test came to it |
| A finished task, or `Task.Delay(0)`, awaited after it | `await Task.Yield()` in a `finally` |
| The same in a helper, or in a fixture's `InitializeAsync` or `DisposeAsync` | `await Task.Yield()` in the helper |

The rule starts from what xUnit calls, a test or a step of an `IAsyncLifetime`, and follows the helpers it ends in.
The finding is on the `Dispatch` call, once however many tests reach it, since a yield after it there mends them all.

It takes the last `await` in the source as what the method ends on, and an `await` of anything it does not know as
leaving the thread. So it misses a dispatch that is last in one branch with another `await` further down, and one in
a helper that is virtual, a local function or in another project. Inert in a compilation that cannot name
`Avalonia.Headless.XUnit.AvaloniaFactAttribute`, and silent in one that has no `[AvaloniaFact]` or
`[AvaloniaTheory]`: where every test awaits its dispatches, nothing blocks.

What was measured is in
[the entry on blocking on `Dispatch`](https://github.com/JanusMael/Bennewitz.Ninja.Inspections/blob/main/docs/avalonia-gotchas/headless-threads.md#a-headless-test-that-blocks-on-headlessunittestsessiondispatch-can-hang-the-run-depending-on-test-order)
of `docs/avalonia-gotchas/headless-threads.md`.

### BNCQ3009

**A logically scrolled panel notes the mouse wheel on itself, so never over its scroll bars.** No counterpart.

A panel that implements `ILogicalScrollable` is scrolled by the `ScrollViewer` around it, and may want to tell a notch of
the wheel from a drag of the bar when its offset changes. A note made in its own `OnPointerWheelChanged` can't do that:
the scroll bars are beside the panel and not in it, so a turn over one moves the offset and never reaches the panel.

```csharp
protected override void OnPointerWheelChanged(PointerWheelEventArgs e)   // BNCQ3009
{
    _wheel = true;                  // no turn over the scroll bar comes here
    base.OnPointerWheelChanged(e);  // left unhandled, so the ScrollViewer scrolls
}

protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
{
    base.OnAttachedToVisualTree(e);
    _viewer = this.FindAncestorOfType<ScrollViewer>();
    _viewer?.AddHandler(PointerWheelChangedEvent, OnWheel, RoutingStrategies.Tunnel);   // OnWheel sets e.Handled: clean
}
```

Measured on Avalonia 12.2.2, headless, alike under Fluent, Simple and Semi:

| The turn is over | The panel's override, or a handler on the panel, tunnelling or not | A tunnelling handler on the `ScrollViewer` |
|---|---|---|
| The panel's own content | hears it | hears it |
| The scroll bar | nothing | hears it |
| The space below the last row drawn | nothing | hears it |

The rule reports an override of `OnPointerWheelChanged`, or a handler the panel adds to itself, that writes a field or a
property of the panel's own and leaves the turn unhandled. It follows the turn into the panel's own methods.

It is silent where:

- the turn is marked handled anywhere in the handler, or handed to code outside the panel or to a method that can be
  overridden, any of which may mark it. A panel that zooms by Ctrl and notes the other turns in one handler is missed;
- all that is written is null, `false` or a default, which clears a note and makes none;
- the panel, or a base of it in the same project, adds a tunnelling handler of the wheel to anything but itself. One that
  another type adds for it is not seen, and is a reason to suppress the finding.

A panel that scrolls by the turn itself and marks it handled misses the bars too, and is not reported: nothing in it is
misled, and its bars scroll by the presenter's own step. Of 20 different public panels that hear the wheel on themselves,
the rule reports one, which moves its own position and leaves the turn to the `ScrollViewer` as well.

Inert in a compilation that cannot name `Avalonia.Controls.Primitives.ILogicalScrollable`.

What was measured is in
[the entry on a wheel turn](https://github.com/JanusMael/Bennewitz.Ninja.Inspections/blob/main/docs/avalonia-gotchas/input-routing.md#a-wheel-turn-bubbles-through-an-ilogicalscrollable-panel-only-over-its-own-content-and-never-over-the-scroll-bars)
of `docs/avalonia-gotchas/input-routing.md`.

### BNCQ3010

**A window's bounds are saved as it closes, whether or not it is maximised.** No counterpart.

`Position`, `Width`, `Height` and `ClientSize` are the window's present ones, and Avalonia keeps no normal bounds beside
them. A window closed while it is maximised saves the screen's bounds as its own, and the next start opens a normal window
as large as the screen, whose restore button does nothing visible. One closed while minimised saves a position off every
screen on Windows. Measured there, on Avalonia 12.1.3 and 12.2.2: the maximised bounds 9 of 9 on each, however the window
was maximised, and on 12.2.2 (-32000, -32000) 3 of 3.

```csharp
protected override void OnClosing(WindowClosingEventArgs e)
{
    _settings.X = Position.X;            // BNCQ3010
    _settings.Y = Position.Y;
    _settings.Width = Width;
    _settings.Height = Height;
    base.OnClosing(e);
}

protected override void OnClosing(WindowClosingEventArgs e)
{
    _settings.Maximized = WindowState == WindowState.Maximized;
    if (WindowState == WindowState.Normal)
    {
        Keep(Position, ClientSize);      // clean
    }
    base.OnClosing(e);
}
```

A test of the state is enough here, unlike in a move or a resize, which [`BNCQ3007`](#bncq3007) reads: nothing is
changing as the window closes, and `WindowState` read right in every run. A window that closes maximised then keeps the
bounds saved before; an application that wants the ones it had just before the maximise records them as it moves, as
that rule's section says.

**What it reads.** A path starts at a handler of a window's `Closing` or at an override of `OnClosing` in a window, and is
followed as [`BNCQ3007`](#bncq3007) follows one. The rule reports the first place on it that keeps the window's `Position`
and its size, both. One finding for a type.

**What silences it:** a read of a `WindowState` anywhere on the path, or of a field or a property that holds one or was
given a value made from one; and a read of `Screen.WorkingArea` or `Screen.Bounds`. It does not ask what the read decides,
so bounds saved beside the state, for a restore that ignores them when it was maximised, are silent as well.

⚠ **`Closed` is too late, and is not read.** By then `Position` reads (0, 0) for every window, whatever its state, so a
handler there saves the screen's corner. Save in `Closing`.

A window that cannot be maximised is reported all the same, since its `CanResize="False"` is in markup, which an
analyzer does not see. Of the 40 windows it reports in 279 projects of public applications, four are such. Suppress it there, with the reason:

```csharp
#pragma warning disable BNCQ3010 // CanResize is False in the markup, so this window is never maximised.
```

Inert where [`BNCQ3007`](#bncq3007) is: in a test project, and where the compilation cannot name
`Avalonia.Controls.Window` and `Avalonia.Platform.Screen`. What was measured is in
[the entry on a window's bounds as it closes](https://github.com/JanusMael/Bennewitz.Ninja.Inspections/blob/main/docs/avalonia-gotchas/window-state.md#a-windows-bounds-read-as-it-closes-are-the-maximised-ones-and-in-closed-its-position-is-gone)
of `docs/avalonia-gotchas/window-state.md`.

### BNCQ3011

**A headless dispatch is given a body whose task nobody awaits.** No counterpart.

`HeadlessUnitTestSession.Dispatch` takes an action, a function that returns a value, or a function that returns a
`Task<TResult>`. An `async` lambda that returns nothing is the second of these, with `Task` as the value, so the call
returns a `Task<Task>`. Awaiting it, or returning it from a test, waits for the outer task alone:

```csharp
[Fact]
public Task Loads() => Session.Dispatch(async () =>   // BNCQ3011: passes whatever it asserts
{
    await vm.LoadAsync();
    Assert.Equal(3, vm.Items.Count);
}, CancellationToken.None);

[Fact]
public Task Loads() => Session.Dispatch(async () =>   // clean: the overload that awaits the body
{
    await vm.LoadAsync();
    Assert.Equal(3, vm.Items.Count);
    return true;
}, CancellationToken.None);
```

Measured headless on Avalonia 12.1.6 and 12.2.2: a body that throws passes, before its first `await` or after it, and what
follows the first `await` may never run. A method group or a `Func<Task>` handed on does the same, so one test helper of
the form `Dispatch(body, …)` hides the failures of every test that goes through it.

The rule reads which overload the compiler took, so whatever returns a `Task`, a `ValueTask` or a `ValueTask<T>` is
reported alike. It is silent where:

- the body is a lambda that is not `async` and returns only tasks that are over, `Task.CompletedTask`, a `FromResult` or a
  `default`. It throws as the session runs it, and the dispatch hears that;
- the body's own task is taken: by `Unwrap()`, or by an `await`, a `GetResult()` or a `Result` whose value is used. Prefer
  the value returned there too: nothing pumps the dispatcher once the outer task is done, so a body with an `await` of its
  own can hang.

In 147 projects of 60 public repositories it reports ten calls, every one of which loses what its body throws: one lambda, and nine
helpers that hand a `Func<Task>` on.

Avalonia's own method alone is read. A project's wrapper of the same name may await its body, and what matters is the
call to Avalonia inside it. Inert in a compilation that cannot name `Avalonia.Headless.HeadlessUnitTestSession`. What was
measured is in
[the entry on an async `Dispatch`](https://github.com/JanusMael/Bennewitz.Ninja.Inspections/blob/main/docs/avalonia-gotchas/headless-threads.md#headlessunittestsessiondispatchasync----passes-whatever-its-body-does)
of `docs/avalonia-gotchas/headless-threads.md`.

### BNCQ3012

**A view loads its markup without setting the fields of its named controls.** No counterpart.

Avalonia's generator declares a field for each control a view's markup names, and writes the `InitializeComponent` that
loads the markup and then sets every field. `AvaloniaXamlLoader.Load(this)` loads the markup alone. A view that calls it
and not the generated method shows its controls, and the first use of a field is a `NullReferenceException`:

```csharp
public partial class SendView : UserControl
{
    public SendView()
    {
        InitializeComponent();                 // calls the one below
        SendButton.Click += OnSend;            // NullReferenceException
    }

    private void InitializeComponent() => AvaloniaXamlLoader.Load(this);   // BNCQ3012
}
```

⚠ **That hand-written method is what older templates had, and the compiler prefers it**: the generated one has an optional
parameter, `bool loadXaml = true`, so a call with no argument binds the one without. Delete it, and the same constructor
calls the generated one.

The rule reports the load, and names the first field the type uses. It is silent where the type calls the generated
`InitializeComponent`, where it sets the field itself, as by `SendButton = this.GetControl<Button>("SendButton")`, and
where it only tests the field for null, by `?.` or `??` included. So a view that finds its controls itself, which is
common and right, is never reported. In 60 public repositories, where 1,270 files call `Load(this)`, it
reports two views, and both use a null field in their constructor.

A field used from another type, and a generated `InitializeComponent` called from one, are not seen. Inert in a
compilation that cannot name `Avalonia.Markup.Xaml.AvaloniaXamlLoader`. What was measured is in
[the entry on `AvaloniaXamlLoader.Load`](https://github.com/JanusMael/Bennewitz.Ninja.Inspections/blob/main/docs/avalonia-gotchas/build-and-startup.md#a-constructor-that-calls-avaloniaxamlloaderloadthis-leaves-every-xname-field-null)
of `docs/avalonia-gotchas/build-and-startup.md`.

### BNCQ3013

**A headless test application leaves the tooltip service on.** No counterpart. **Off by default.**

A control repainted under the pointer arms its tooltip, so a click in a test arms the tip of what it clicked. 400 ms later,
by the real clock and not the test's, the next job the dispatcher runs opens it over what is below the pointer, and the next
press there finds the tip and not the control. The test passes on a fast machine and fails on a slow one.

Measured headless on Avalonia 12.1.6 and 12.2.2 under Fluent, Simple and Semi: with 600 ms between a click on a control that
has a tip and one on a button 30 pixels below it, the second click was lost, and with the service off it arrived. Turn it off
in the test application. The property is inherited, so one setter reaches every control, and a tip that a test opens in code
still opens:

```csharp
public override void Initialize()
{
    Styles.Add(new FluentTheme());
    Styles.Add(new Style(x => x.Is<Window>()) { Setters = { new Setter(ToolTip.ServiceEnabledProperty, false) } });
}

public static AppBuilder BuildAvaloniaApp() =>
    AppBuilder.Configure<TestApp>().UseHeadless(new AvaloniaHeadlessPlatformOptions());   // BNCQ3013 without the second line above
```

It is off because only a test that presses the mouse where a tip may open is harmed, and the application seldom shows
whether one does. Of 104 headless applications in 275 public repositories, counted by text, 72 are in a project that
presses the mouse, and 62 of those never name the service. Turn it on for the test projects that press it:

```ini
# .globalconfig, or a file named in GlobalAnalyzerConfigFiles
is_global = true
dotnet_diagnostic.BNCQ3013.severity = warning
```

The rule reports each call to `UseHeadless` in a project that nowhere names `ToolTip.ServiceEnabledProperty` or
`ToolTip.SetServiceEnabled`, nor `ToolTip.ServiceEnabled` in the markup the build hands to analyzers, which Avalonia's build
does. What the service is set to is not read, so a project that turns it on by name is silent. One turned off in another
project, such as a shared test library, is not seen: suppress the rule there, with the reason. Inert in a compilation that cannot name
`Avalonia.Headless.AvaloniaHeadlessPlatformExtensions`. What was measured is in
[the entry on a tooltip in a headless test](https://github.com/JanusMael/Bennewitz.Ninja.Inspections/blob/main/docs/avalonia-gotchas/headless-input.md#in-a-headless-test-a-tooltip-opens-on-the-real-clock-and-takes-the-next-click)
of `docs/avalonia-gotchas/headless-input.md`.

## Licence

MIT. See [LICENSE](https://github.com/JanusMael/Bennewitz.Ninja.Inspections/blob/main/LICENSE).
