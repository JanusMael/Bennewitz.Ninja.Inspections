# Exception resilience in .NET applications

<!-- lessons-list name="Exception resilience" entries="^### " -->

Where **one** exception, from ordinary input — a file that went away, a setting edited by hand, text typed
or pasted — silently kills a long-lived feature, vanishes with nothing logged, or ends the process. Each
entry gives the symptom, the cause, what was measured, and the fix.

It also holds what C# or a .NET library does unexpectedly in an application's own code with no exception at all: a
timer that never fires, a pushed value that waits for a slow subscriber, a file that is not what was read.

Scope is plain .NET, System.Reactive and DynamicData. The Avalonia shapes — the dispatcher's global
handler, `DispatcherTimer`, `Dispatcher.InvokeAsync`, a throw from layout, converters and setters under a
binding — are among the [Avalonia gotchas](avalonia-gotchas.md), in [dispatcher.md](avalonia-gotchas/dispatcher.md),
[bindings.md](avalonia-gotchas/bindings.md) and [measure-and-arrange.md](avalonia-gotchas/measure-and-arrange.md).

**Measured on** Windows 11 (10.0.26300), .NET 10.0.14 (SDK 10.0.403), System.Reactive 6.1.0 and
DynamicData 9.4.33, 2026-10-31 and 2026-11-01. The entries on retries, on a shared `Nullable<T>`, on
values read from text and on saved data were measured on .NET 10.0.16, 2026-12-23 and 2026-12-24. So were, on
2026-12-24, those on gates, a first value, an empty cache, a disposed subscription, unkept and overlapping timers,
typed patterns, enums, rewritten and followed files and `OrderBy`, all but the first three on .NET 10.0.12 under WSL 2 as
well, and alike there but where an entry says otherwise. Those first three ran as cases of one program. Each other case
ran in its own process, and ran twice, with the same outcome both times but for the counts and times an
entry gives as about; each of the first set threw once. The entries on `ObserveOn`'s threads,
on a scheduler that wraps another, on a shared signal and on `SetAndRaise` were measured on 2026-12-25, on the same two
systems and versions as those, twice on each, and alike. So were, later that day, those
on two subscribers that edit one list, a step left off a `TestScheduler`, an `[ObservableProperty]`, a `static readonly` path and
`ExtractToFile`, alike but for the counts the second gives, and the one on a reader that reads past
what a poll saw. On 2026-12-26, on the same two systems, so were those on a poll disposed in the middle of its
body, `TakeUntil` with `Repeat`, a decoder's `Fallback`, UTF-16's line ends, a shared `FileInfo`, a memory map and a `MemoryStream`'s
overloads, twice on each, and alike but where an entry says otherwise. On 2026-12-30, on the same two, so were the one on a region
read while the file is cut short, the one on a file read in the wrong
encoding, the two questions added to UTF-16's line ends, the one on an async method that finishes before its call returns, and the one
on a member with a type's name, which was built with SDK 11.0.101 on Windows and 10.0.401 on Linux. On 2027-01-01, on the same two, so were the forms of
pattern added to that entry, and the one on a late subscriber to `Replay(1)`. Every case installs handlers that print a line when
`AppDomain.UnhandledException` or `TaskScheduler.UnobservedTaskException` fires, and a case that expects
the second forces a garbage collection first. So:

- **"the process ends"** means `AppDomain.UnhandledException` fired with `IsTerminating` true and the
  process exited with `0xE0434352` (-532462766), the runtime's code for an unhandled exception. On Linux
  the same ending is exit 134 (SIGABRT).
- **"nothing reported it"** means neither handler printed a line.

Where a shape behaves differently on Linux, its entry says so. One that ends the process on Windows does not there:
[a `FileSystemWatcher` handler](#a-filesystemwatcher-handler-that-throws-ends-the-process-on-windows-and-silences-the-watcher-on-linux).

## What one exception can do

| Outcome | Meaning |
|---|---|
| **DEAD** | the feature stops for good: a subscription disposed, a loop ended, a timer stopped, a watcher silent |
| **SILENT** | nothing reports it, or only a later garbage collection does, whenever that is |
| **ENDS** | the process ends |
| **WRONG** | no exception at all: a wrong result, or a wait nobody expects |

The worst are DEAD and SILENT together: the feature stops and nothing says so.

## Where it surfaces: the caller decides

A throw goes to whoever called the code that threw. That one fact predicts most of this document.

| Who called the code that threw | What happens |
|---|---|
| An Rx operator delivering a value synchronously: `Subject.OnNext`, a cache's `AddOrUpdate`, a property setter | thrown back to whoever pushed the value; the subscription is disposed |
| `Subscribe`, delivering a value a `ReplaySubject` or `Replay` holds, or a `BehaviorSubject`'s behind an operator | **swallowed**: nothing reports it, and the subscription is dead |
| Rx's default scheduler, `ThreadPoolScheduler`, `NewThreadScheduler`, an `EventLoopScheduler` | the process ends |
| The task pool: `TaskPoolScheduler`, `Task.Run`, a task nobody awaits, `ContinueWith` | unobserved until a garbage collection finalises the task |
| A `System.Threading.Timer`, `ThreadPool.QueueUserWorkItem`, a `Thread`, a finalizer, `Process.OutputDataReceived`, `ErrorDataReceived` and `Exited`, async void with no synchronisation context | the process ends |
| A `System.Timers.Timer` | swallowed; the timer keeps ticking |
| A `FileSystemWatcher` | Windows: the process ends. Linux: the watcher's `Error` event, and the watcher goes silent |

```mermaid
flowchart TD
    T["A throw in a subscription's handler or operator"] --> W{"Which thread delivered the value?"}
    W -->|"the producer's, synchronously"| P["Thrown to whoever called OnNext; subscription disposed"]
    W -->|"Subscribe, replaying a held value behind an operator"| R["Swallowed; nothing reports it"]
    W -->|"the task pool"| K["Unobserved until a later GC"]
    W -->|"Rx default, thread pool, new thread, event loop"| E["The process ends"]
    P --> D["The feature is dead for the owner's life"]
    R --> D
    K --> D
```

## The shapes at a glance

The analyzer column is the .NET SDK's own analyzers and the compiler with `AnalysisMode=All`, run over one
sample of each shape.

| Shape | Outcome | Built-in analyzers |
|---|---|---|
| A subscription's handler or operator throws | DEAD; where it surfaces follows the thread | none |
| A time operator with no scheduler, or a thread or pool scheduler | ENDS (task pool: DEAD and SILENT) | none |
| A source that replays at subscription | DEAD and SILENT | none |
| A shared source: `Publish`, `Replay`, `RefCount` | DEAD for every subscriber | none |
| A producer whose `OnNext` sits in a try/catch | DEAD for every subscriber, SILENT | none |
| A DynamicData operator's lambda, a cache subscriber | DEAD; thrown into the writer, or behind `AsObservableCache` not told at all | none |
| `WhenValueChanged` and its kin | DEAD; thrown into the setter | none |
| `RetryWhen` over `Take(n)` | the last try cut short, SILENT | none |
| A retry that captured its first value | an older value applied last, SILENT | none |
| A retry limit over a try that never answers | DEAD and SILENT | none |
| A slow subscriber behind `Throttle` or another gate | WRONG: the producer waits, or deadlocks | none |
| `ObserveOn` a pool scheduler, many times over | WRONG: a thread for each subscription | none |
| A scheduler that wraps another and passes the action on | ENDS on a throw it was to catch | none |
| A signal shared by `Publish`, read against a field a later subscriber sets | WRONG: one value behind | none |
| Two subscribers of one signal that each edit one list | WRONG: the state in between is seen | none |
| A step left off a test's `TestScheduler` | WRONG: the test fails now and then | none |
| `Throttle` over a value already held | WRONG: the value comes late | none |
| `CombineLatest` with an empty DynamicData cache | WRONG: nothing comes | none |
| `SetAndRaise` over a type whose `Equals` compares a key | WRONG: the old object stays | none |
| A handler still running as its subscription is disposed | ENDS (task pool: SILENT) | none |
| A poll replaced by `Switch` in the middle of its body | WRONG: its news is lost, its state stays | none |
| `TakeUntil(x).Repeat()` over a `RefCount` source, one subscriber | WRONG: built anew without end | none |
| async void | ENDS | none |
| An async lambda where a void delegate is expected | ENDS, or SILENT | none |
| A task nobody awaits | SILENT until a GC; a loop in it DEAD | CS4014, only inside async methods |
| A continuation that ignores the fault | SILENT until a GC | CA2008, about schedulers |
| Awaiting `Task.WhenAll` | SILENT for every exception but one | none |
| A field set from the async call that clears it | WRONG now and then: it stays set | none |
| A `System.Threading.Timer` callback | ENDS | none |
| A `System.Timers.Timer` `Elapsed` handler | SILENT | none |
| A `System.Threading.Timer` nothing keeps | WRONG: it never fires | none |
| A timer callback longer than its period, or running at `Dispose()` | WRONG: callbacks overlap, and outlive the timer | `CA1849`, on a `Dispose()` in an async method alone |
| A `Thread`, a thread-pool work item | ENDS | none |
| A catch that neither rethrows nor logs | SILENT | CA1031, a different question |
| Raising a multicast event | later handlers skipped | none |
| A `finally` or `Dispose` that can throw | the first exception lost; teardown stops | CA2219, throw statements only |
| `Lazy<T>` whose factory can throw | DEAD: the exception is cached | none |
| A static initialiser that can throw | DEAD: the type is unusable | CA1810, a performance rule |
| `??=` then `.Value` on a shared `Nullable<T>` | throws, or gives a value nobody stored | none |
| A semaphore taken without try/finally | DEAD: every later caller waits | none |
| A busy flag reset without finally | DEAD: the feature is skipped | none |
| An `[ObservableProperty]` used as a signal, set to the value it holds | WRONG: nobody is told | none |
| A `static readonly` path a test redirects | WRONG: the first one read stays | none |
| `NaN` from text, then a range check | passes it, and something later throws | none |
| A `StreamWriter` made before the seek | SILENT: a byte order mark inside the text | none |
| One bad item in a saved list | every item lost at the next save, SILENT | CA1031, on the catch |
| A catch that answers null, then `OfType` | the item lost at the next save, SILENT | CA1031, on the catch |
| Text XML cannot hold | throws past a catch of `IOException`; a file saved over is cut short | none |
| A match timeout and `Regex.Matches` | throws outside the `try` | none |
| A typed pattern with `IgnorePatternWhitespace`, or no timeout | WRONG, or never ends | none |
| `Enum.TryParse` of text from a file | WRONG: a value nobody wrote | none |
| A file read in the wrong encoding, then saved | WRONG, and the letters lost for good | none |
| Lines read and written back; lengths taken from text; a reader begun part way; a file followed by lines | WRONG | none |
| A reader that reads past the length a poll took, or a poll that remembers what it never compared | WRONG: lines that are gone stay | none |
| A region read while the file is cut short and written again | WRONG: lines missing, or one in two halves | none |
| A `Fallback` set on a two-byte code page's decoder | WRONG: never asked, and an LF after half a letter goes | none |
| UTF-16 told from bytes by its line ends | WRONG for Chinese and Czech | none |
| A `const` with a type's name, in a pattern | WRONG: compared with its value | none |
| `OrderBy` read more than once | WRONG: sorted each time | none |
| One `FileInfo` asked from two threads | WRONG on Linux: a length of 0 | none |
| A poll of a file's write time, where the file is mapped | WRONG: the change is missed | none |
| Both `Read` overloads of a `MemoryStream` overridden | WRONG: a span read counted twice | none |
| `ExtractToFile`, then a comparison of write times | WRONG: the time is the entry's | none |
| A `FileSystemWatcher` handler | Windows: ENDS. Linux: DEAD, told only to `Error` | none |
| A `FileSystemWatcher` on Linux with no inotify watch left | DEAD, told only to `Error` | none |
| A `Process` event handler | ENDS | none |
| A finalizer | ENDS | none |
| A cancellation callback | thrown into whoever cancels | none |

---

## Rx and DynamicData

### A throw in a subscription disposes it, and an `onError` does not catch the handler's own throw

**Symptom:** A feature that worked stops: a key does nothing, a list stops updating, a writer stops saving.
Nothing is on screen, and whether anything is in the log depends on the thread.

**Cause:** A throw in the `Subscribe` handler disposes the subscription and goes back up to whoever called
`OnNext`. A throw in an operator's lambda (`Select`, `Where`, `Do`) becomes `OnError`, which
`Subscribe(onNext)` rethrows to the same caller.

**Measured:**

- A handler behind `Select` threw on 1: `OnNext(1)` threw to its caller, the subject had no observers
  left, and 2 never arrived.
- **Given an `onError`, the handler's own throw still went to the caller.** `onError` was never called,
  and the subscription was still dead.
- A `Retry`, DynamicData's `RetryWithBackOff` or a `Catch` ahead of the handler changed nothing: they cover what is
  upstream of them, never the handler.
- A `Subscribe` straight on a `Subject`, with no operator, survived its own throw and took 2. But the throw
  stopped the subject's loop for that value: of three subscribers, the one subscribed after the throwing
  one never saw 1.
- `Observable.FromEventPattern` behind a throwing handler detached itself from the event.

**Fix:** Guard inside the handler: one try/catch that logs, around whatever it calls. Put work that can
fail in an operator ahead of a `Retry`, which resubscribes: there the next value arrived. `Catch` is not
that. Ahead of a throwing `Select` it switched to its fallback and the subscription completed, so 2 never
arrived. Give every `Subscribe` an `onError` that logs, for the operators' failures, but never rely on it
for the handler's.

### A time operator with no scheduler ends the process on a throw, even with an `onError`

**Symptom:** The application closes on input that should only have failed one feature.

**Cause:** An operator that waits — `Throttle`, `Sample`, `Interval`, `Timer`, `Delay`, a time `Buffer` or
`Window`, `Timeout` — emits on Rx's default scheduler when it is given none. A throw there has no caller to
go back to.

**Measured:** A throwing handler ended the process behind each of those operators, behind
`ObserveOn(Scheduler.Default)`, `ThreadPoolScheduler`, `NewThreadScheduler` and an `EventLoopScheduler`,
and from an action scheduled straight on `Scheduler.Default`. **With an `onError` given, the process still
ended.** `Timeout` with no `onError` ended the process **with no user code throwing at all**: its own
`TimeoutException` was rethrown on the timer's thread. Given an `onError`, it reached it.

`TaskPoolScheduler` is the exception: there a throw was unobserved until a forced collection, and the
subscription was dead. A one-shot action scheduled on it failed alone, and the next one ran.

**Fix:** Give every time operator an explicit scheduler: the UI scheduler for work that touches the view, a
pool scheduler otherwise. Then guard the handler, because the pool only turns ENDS into DEAD and SILENT. Do
not leave `scheduler ?? Scheduler.Default` as the production default.

⚠ **A pool scheduler does not free whoever pushes the values.** Behind `Throttle` and its kind a slow handler still makes the
next `OnNext` wait, a UI thread's included, as
[the entry on gates](#an-operator-with-a-gate-delivers-inside-the-lock-its-producer-needs-so-a-slow-subscriber-stops-the-producer) says.

⭐ **Checked by [`BNCQ1005`](codequality.md#bncq1005)**: each operator above called
with no scheduler. A scheduler that was chosen, `Scheduler.Default` included, is not reported.

### A source that replays at subscription swallows a throw on the held value

**Symptom:** A subscription made at construction never runs past its first value, and nothing says why.

**Cause:** A `ReplaySubject` delivers its held value to a new subscriber inside `Subscribe`. If the
handler, or an operator between them, throws on that value, `Subscribe` **returns normally**.

**Measured:** Behind `ReplaySubject(1).AsObservable()`, a throwing handler or a throwing `Select`:
`Subscribe` returned normally, nothing reported it, and 2 never arrived. The same held for a
`BehaviorSubject` behind an operator, and for a late subscriber to a shared `Replay(1).RefCount()`, whose
first subscriber was unaffected.

Not every replaying source swallows. A `BehaviorSubject` subscribed directly, `StartWith`,
`WhenValueChanged`'s initial value and a DynamicData `Connect` over items already held all threw to the
caller of `Subscribe`. A throw on a later value went to the writer, and the other subscribers kept every
value.

**Fix:** Guard the handlers of anything subscribed to a replaying source. Validate a value before it enters
the subject: a setting's write that refuses a value it cannot hold is cheaper than every subscriber
guarding against it.

### One subscriber's throw silences every other subscriber of a shared source

**Symptom:** Every view fed by one source freezes at once.

**Cause:** `Publish().RefCount()`, `Replay(n).RefCount()` and their kin share one upstream subscription. A
source built by `Observable.Create` disposes that subscription when a downstream throw passes through it.

**Measured:** Two subscribers to `Observable.Create(...).Publish().RefCount()`, one throwing on 1: the
producer's subscription was disposed, `OnNext(1)` threw to the producer, and the other subscriber never got
2.

**Fix:** Guard every subscriber of a shared source. One unguarded subscriber is everyone's problem.

### A producer that catches its subscribers' throws talks to a dead observer

**Symptom:** A polling source — a file watcher, a poller — stops for every subscriber, and whatever shows
its state keeps showing the last good one.

**Cause:** The producer catches the exception one subscriber threw out of `OnNext`. By then Rx has disposed
the producer's subscription, so the catch talks to a dead observer.

**Measured:** A producer polling every 50 ms on the task pool, with `OnNext` inside a try/catch, shared
through `Replay(1).RefCount()`. One subscriber threw on poll 3: the producer caught it, and then **polled
no more**: three polls in 600 ms. The other subscriber saw 1, 2 and 3, and nothing after.

A producer that ended itself before the call, and then sent an `OnNext` and an `OnError` from its catch,
reached nobody with either. One whose catch gave the exception to its caller's callback told the caller
once; the other subscriber still saw nothing after 3.

**Fix:** Catch only the producer's own work (the read), outside the `OnNext` call. Never call `OnNext`
inside a try whose catch carries on. Where a timer drives the producer, its callback needs a catch around
everything: hand the exception to a callback the caller gives, and stop the timer.

⭐ **Checked by [`BNCQ1007`](codequality.md#bncq1007)**: the `OnNext` of the observer
`Observable.Create` hands its delegate, in a try whose catch can carry on and does not hand the exception on.

### A DynamicData lambda's throw goes to whoever wrote to the cache

**Symptom:** A list stops updating. Writing to the cache throws somewhere unrelated.

**Cause:** A `Transform` or a cache subscriber runs inside the write.

**Measured:**

- A `Transform` that threw on item 1: `AddOrUpdate(1)` threw to its caller. The chain's subscriber saw item
  2 and nothing after, and a `Bind` behind it kept only item 2. The cache itself held all three.
- A cache subscriber that threw: `AddOrUpdate` threw, the subscriber connected after it missed that change,
  and the others went on. `SourceList` behaved the same.
- On items already in the cache at `Connect`, the throw went to the caller of `Subscribe`.
- **Behind `AsObservableCache()` the writer was not told at all.** `AddOrUpdate(1)` returned normally, the
  derived cache's subscriber got `OnError`, and the derived cache never changed again: it held one item
  while the source held three.
- A cache used after `Dispose` did not throw.

**Fix:** `TransformSafe`, which takes an error handler and, by DynamicData's documentation, hands it the
factory's exceptions instead of ending the stream. Guard cache subscribers, so a subscriber's failure never
becomes the writer's.

### A throw on a `WhenValueChanged` value goes into the property's setter

**Symptom:** Setting a property throws an exception that has nothing to do with the property, or a
binding's write is lost.

**Cause:** `WhenValueChanged` delivers inside `PropertyChanged`, which the setter raises.

**Measured:** Three subscribers, the middle one throwing on 1: `Value = 1` threw to whoever set it, the
property already held 1, and the subscriber after the throwing one missed it. On the initial value the
throw went to the caller of `Subscribe`. When the setter is a two-way binding's, the binding swallows the
exception (see [the entry on an exception inside a binding](avalonia-gotchas/bindings.md#an-exception-inside-a-binding-never-reaches-the-application-a-converters-is-a-warning-a-setters-a-validation-error-or-nothing)).

**Fix:** Guard the handlers. A view model's property must never be a channel for its subscribers'
failures.

### An operator with a gate delivers inside the lock its producer needs, so a slow subscriber stops the producer

**Symptom:** The window freezes while a background search runs, though the search was given a pool scheduler. Or two
threads stop for good, and nothing is logged.

**Cause:** `Throttle`, and every operator that has to serialise what reaches it, delivers while it holds a lock that
`OnNext` takes too. While a subscriber works, the next `OnNext` waits for it. A scheduler moves the work off the
producer's thread, and the producer still waits for the lock.

**Measured:** A subscriber took 1500 ms over one value. 300 ms into that a second value was pushed from another
thread, and the push was timed, three times for each operator:

| The second `OnNext` | Behind |
|---|---|
| waited for the rest, about 1200 ms | `Throttle`, with a scheduler or with none, `Sample`, `Buffer` by time, `Merge`, `CombineLatest`, `Select` then `Switch`, `Synchronize` |
| came back at once | a `Subject` alone, `Select`, `Delay`, `ObserveOn`, and `Throttle` followed by `ObserveOn` |

**It can deadlock too.** A `Throttle` behind `Subject.Synchronize`, whose subscriber pushed a value back into that
subject while another thread was pushing one: that thread had not come back after 5 s. With an `ObserveOn` after
the `Throttle` it did.

**Fix:** For work that can be stopped, `Throttle`, then
`Select(x => Observable.FromAsync(ct => Work(x, ct)))`, then `Switch()`. The producer was free, and of two values
only the newer one's work finished. The work has to honour its token. For work that cannot, an `ObserveOn` after
the gate frees the producer, but the work for every stale value still runs to its end, one after another: three values
120 ms apart, with 600 ms of work each, ended at about 680, 1280 and 1890 ms.

### `Throttle` holds back the first value too

**Symptom:** A view shows its unset state for a moment as it opens: a new dialog's field is drawn as an error, then is
not.

**Cause:** `Throttle` waits for quiet before it gives any value, the one a `BehaviorSubject` already holds included.

**Measured:** Through `Throttle(250 ms)`, the value a `BehaviorSubject` already held came after about 260 ms.

**Fix:** Let the first value by: `source.Publish(p => p.Take(1).Merge(p.Skip(1).Throttle(quiet, scheduler)))` gave it
within 20 ms. Or begin the view from a state that means "not known yet".

### An empty DynamicData cache says nothing, and neither does what is combined with it

**Symptom:** A feature works once the user has one item of some kind, and not before: settings are not saved, or lines
are not formatted, until the first search exists.

**Cause:** By default `Connect()` suppresses an empty change set, the first one included. `CombineLatest` gives nothing
until each of its sources has given a value.

**Measured**, on an empty `SourceCache`:

| | Values |
|---|---|
| `Connect()` | 0 |
| `Connect().QueryWhenChanged()` | 0 |
| a `BehaviorSubject` in `CombineLatest` with `Connect()` | **0** |
| `Connect(suppressEmptyChangeSets: false)` | 1 |

**Fix:** `Connect(suppressEmptyChangeSets: false)`, or a `StartWith` of an empty value. Where the cache only says
"look again", `Merge` the triggers rather than combine them.

### DynamicData's `SetAndRaise` drops a new object that equals the one held

**Symptom:** A row goes on showing a value that has been replaced, or holds an object its owner has already disposed.

**Cause:** `SetAndRaise` compares with the type's own `Equals`. For an equal value it raises nothing, and does not store it either.
A type whose `Equals` compares a key alone calls two objects equal that show different things.

**Measured:** A line that is equal by its position was set twice, with the number 1818 and then 2994800. `PropertyChanged` was raised
once, and the property still held the first object.

**Fix:** Compare what is shown. `SetAndRaise(ref _line, value, ReferenceEqualityComparer.Instance)` raised twice and held the second
object. Or make the type's `Equals` cover everything a view reads.

### Disposing a subscription does not wait for its handler

**Symptom:** The application closes, now and then, as a view does.

**Cause:** A handler behind a time operator runs on the scheduler's thread. `Dispose()` stops the next value and
returns, while a handler that has begun goes on, over whatever the teardown disposes next.

**Measured:** A handler behind `Throttle` had begun when its subscription was disposed. `Dispose()` returned with it
running, a `BehaviorSubject` was disposed, and the handler then read its `Value`, which threw an
`ObjectDisposedException`. On Rx's default scheduler the process ended. On `TaskPoolScheduler` the exception was
unobserved until a forced collection. The subscription had an `onError`, which was not called.

**Fix:** `ObserveOn` the UI scheduler ahead of a handler that reads what the view owns, and tear down on that thread:
the read then runs before the teardown or not at all. The handler keeps its own try/catch.

### A poll disposed in the middle of its body keeps what it wrote, and its news goes unheard

**Symptom:** A watch that is replaced by another, as `Switch` does, misses a change now and then, for good.

**Cause:** Disposing a recurring action does not end the one under way, as [the entry above](#disposing-a-subscription-does-not-wait-for-its-handler)
says of a handler. What the old poll says goes to a disposed observer, but the "last seen" it writes stays written. The new
poll starts from that and finds nothing changed.

**Measured** on both systems, with the old poll held in its body while `Switch` moved to the new one, and a size that went from 10
to 20:

| "Last seen" is stored | Heard |
|---|---|
| before the change is told | **nothing** |
| after it is told, and only by the watch that is still the current one | 20 |

**Fix:** The second row. Better still, let the state travel with the message and never change in place.

⚠ **Virtual time cannot show it:** a cancelled item on a `HistoricalScheduler` or a `TestScheduler` is not run at all. Hold the
body with an event, or use a scheduler driven by hand that still runs an item after it was cancelled.

### `ObserveOn` a pool scheduler holds a thread for each subscription, idle or not

**Symptom:** The process has a thread for every open document or row, most of them doing nothing.

**Cause:** `Scheduler.Default` and `TaskPoolScheduler` both offer Rx long-running work, and `ObserveOn` takes it: a thread
that waits for the next value until the subscription ends.

**Measured**, 50 subscriptions that heard one value each and then nothing for 3 s:

| `ObserveOn` | More threads |
|---|---|
| `Scheduler.Default` | **50** |
| `TaskPoolScheduler.Default` | **50** |
| either, with `.DisableOptimizations()` | 1 |

The threads came with the first value and not with the subscription, and were gone once the subscriptions were disposed.

**Fix:** `ObserveOn(scheduler.DisableOptimizations())` wherever there are many subscriptions. An idle one then holds no thread.

### A scheduler that wraps another sees only the first item of a burst

**Symptom:** A scheduler written to catch, log or time what runs on it misses most of it. The process ends on a throw that
the wrapper was there to catch.

**Cause:** Scheduled work is handed a scheduler to go on with. A wrapper that passes the action straight on lets it be handed
the inner one, and every later item then goes round the wrapper.

**Measured**, with a wrapper of `Scheduler.Default` under `ObserveOn`:

| The wrapper | `Schedule` calls for 100 items at once | The 5th of 10 items throws |
|---|---|---|
| passes the action on | **1** | **the process ends**, though the wrapper has a try/catch |
| hands the action itself | 100 | caught |
| Rx's own `Scheduler.Default.Catch<Exception>(…)` | not counted | caught |

⚠ **Items that come one at a time hide it.** Five items 50 ms apart were five calls either way.

**Fix:** Hand the action the wrapper: `inner.Schedule(state, (_, s) => action(this, s))`, in all three overloads. For
catching alone, use Rx's `Catch`.

### A signal shared by `Publish` arrives before a later subscriber has stored the value

**Symptom:** What is shown is always one change behind.

**Cause:** Subscribers of a shared source are called in the order they subscribed. One that hears only "something changed", and
reads a field that a later one sets, reads the value before.

**Measured**, with `Publish().RefCount()` and the values 1, 2 and 3: the listener read 0, 1 and 2 where it subscribed before the one
that stores, and 1, 2 and 3 where it subscribed after.

**Fix:** Carry the value in the signal. Where that cannot be, subscribe the one that stores first, and say in a comment that the
order matters.

### A late subscriber to `Replay(1)` hears the last value, not the last change, so one that waits for a change can wait for good

**Symptom:** A busy indicator stays on for as long as its view model lives, now and then. Nothing throws and nothing is logged.

**Cause:** Several parts subscribe to one `Replay(1).RefCount()`, one after another. The first connects the source, and if one between them is slow, the source has gone from true to false before the last subscribes. `Replay(1)` gives that one the false alone. Whatever looks for a change then waits for a true that has been and gone.

**Measured:** A source that says true, and false 20 ms later from another thread; a second subscriber that takes longer than that; and a third that waits for true and then false. Twice each:

| The source is shared by | The third part heard | Busy at the end |
|---|---|---|
| `Replay(1).RefCount()` | false | **true** |
| `Publish().RefCount()` | nothing | **true** |
| `Publish()`, with one `Connect()` after the last subscription | true, false | false |

Each of these, subscribed after the change, never reported it: `SkipWhile`, `Buffer(2, 1)`, `Zip` with `Skip(1)`, `Scan` over the value before, and `DistinctUntilChanged().Skip(1)`.

**Fix:** Share it by `Publish()`, and call `Connect()` once, after the last subscription, its disposable first in the `CompositeDisposable`. Every part then hears every value. To test it, send the second value from a thread that the slow part starts and waits for.

### Two subscribers that each edit one list show the state in between

**Symptom:** What is worked out from a list is wrong for a moment, and something acts on it: a count is taken for final, a
badge is shown.

**Cause:** One shared signal has two subscribers, and each edits the same `SourceList`. Each `Edit` is a change set of its own, so
everything below hears the list after the first and again after the second.

**Measured.** One subscriber cleared the list and added a finished part, and another added a placeholder for what was still
being counted. A reader asked, at each change, whether any item was a placeholder:

| | What the reader heard for each signal |
|---|---|
| the one that clears subscribed first | **no**, then yes |
| the one that clears subscribed last | yes, then **no**, and the placeholder is gone |
| both changes in one `Edit` | yes |

**Fix:** Make both changes in one `Edit`. Where they cannot be brought together, judge from what the data says, such as whether
the first part begins at the start, and never from a placeholder being absent.

### A `TestScheduler` moves only what was given it

**Symptom:** A test passes alone and fails now and then in a full run. It reads as if it had no real time in it.

**Cause:** The test moves virtual time and asserts at once, while one step of the code under test runs on a real thread. Nothing in
the test names that second scheduler.

**Measured**, 200 rounds of a `Throttle` on the test's scheduler, then one more step, asserted on right after `AdvanceBy`, twice on
each system:

| The step | There at once, Windows | There at once, Linux |
|---|---|---|
| on the test's scheduler | 200, 200 | 200, 200 |
| `Observable.Start` in a `SelectMany` | **195, 196** | 139, 147 |
| `ObserveOn(Scheduler.Default)` | 123, 178 | 104, 96 |
| the same, with `DisableOptimizations()` | 0, 0 | 0, 0 |
| `Delay` with no scheduler | 0, 0 | 0, 0 |

The one that is nearly always there is the one that gets through review.

⚠ **Waiting is not a cure on a busy machine.** With every pool thread held by other work, the step on
`DisableOptimizations()` had not come after 5 s on either system, nor `Observable.Start` on Linux.

**Fix:** Take the scheduler as a parameter, in every step that takes one, so that the test has one clock. Where a step has to
stay on a real thread, wait with a limit for the state it brings about, and only then assert.

### `TakeUntil(x).Repeat()` over a `RefCount` source goes round for ever with one subscriber

**Symptom:** A shared source that restarts on a change works with two readers, tests included, and with one it pegs a core and shows
nothing.

**Cause:** With one subscriber the count falls to 0 between the end and the repeat, so the source is torn down and built anew. Where
building it is what raises the change, that ends the new one as well.

**Measured** on both systems, with a source that raises the change as it is built, stopped at 5,000:

| Subscribers | Built, `Publish().RefCount()` | Built, `Replay(1).RefCount()` |
|---|---|---|
| the repeating one alone | **5,000, and no value came** | **5,000** |
| the repeating one and another | 1 | 1 |

**Fix:** Keep the source connected for as long as its owner lives, with `Publish()` or `Replay(1)` and one `Connect()`, or see that
building it raises no change. Test it with one reader.

### `RetryWhen` over `Take(n)` ends the sequence as the last try starts, and no error reaches anyone

**Symptom:** An operation that should have been retried a last time gives nothing: no value, no error, only a
completion.

**Cause:** The sequence `RetryWhen` hands its function decides when it all ends. `f.Take(n)` completes with the
n-th failure, the one that starts the last retry, and `RetryWhen` completes with it, disposing a try that is
still waiting. Whatever limits the failures by completing also turns the last failure into a completion.

**Measured:** Two retries allowed, each after 30 ms, so three tries. All three were started every time.

| The function | Third try succeeds at once | Third try succeeds after 60 ms | Every try fails |
|---|---|---|---|
| `f.Take(2).Delay(…)` | its value | **completed, no value** | completed, no error |
| `f.TakeWhile((_, i) => i < 2).Delay(…)` | its value | its value | completed, no error |
| `f.SelectMany((e, i) => i < 2 ? Observable.Timer(…) : Observable.Throw<long>(e))` | its value | its value | `onError`, with the last failure |

**Fix:** The third form: wait while retries are left, and throw the failure on when they are not. `TakeWhile`
lets the last try finish, but still ends in a completion that reads as success. A test whose tries fail or
succeed at once passes on all three.

⚠ **Inside a sequence that must outlive the operation, `TakeWhile` is the right one.** With
`requests.Select(r => Work(r).RetryWhen(…)).Switch()`, a request that failed every try and then one that would
succeed: the third form's error ended the outer sequence, and the second request never ran. With `TakeWhile` the
second gave its value. Its failures were not lost where a `Do(_ => { }, log)` stood before the `RetryWhen`: it was
told of all three, the last included.

⭐ **Checked by [`BNCQ1019`](codequality.md#bncq1019)**: a `Take` by count that ends what `RetryWhen`'s function
returns. `TakeWhile` is not reported.

### A retry that captured its first value applies it after a newer one

**Symptom:** After a failure and a recovery, the screen shows the older of two values.

**Cause:** `source.SelectMany(v => Work(v).RetryWhen(…))` retries with the `v` it began with, however long it
waits, and nothing stops it when the source moves on.

**Measured:** A failed once and waited 150 ms for its retry; B arrived 50 ms in and succeeded at once.

| Form | Applied, in order |
|---|---|
| `source.SelectMany(v => Work(v))` | B, **then A** |
| `source.Select(v => Work(v)).Switch()` | B |
| `SelectMany`, each try reading the latest value | B, B |

**Fix:** `Select(…).Switch()`, which drops the older value's retry as the newer one arrives. Where every value
must be tried, have each try read the latest value rather than close over the first.

### A limit on retries does not limit a try that never answers

**Symptom:** An operation with a retry limit waits for ever.

**Cause:** `Retry(n)` counts failures. A try that neither succeeds nor fails is never counted.

**Measured:** A first try that failed and later ones that never answered:

| Form | Ended |
|---|---|
| `Work().Retry(3)` | not within 3 s, on its second try |
| `Work().Timeout(300 ms).Retry(3)` | `TimeoutException` after the third try, at about 600 ms |
| `Work().Retry(3).Timeout(300 ms)` | `TimeoutException` at about 300 ms, on its second try |

**Fix:** Bound the wait as well as the count. A `Timeout` ahead of the `Retry` bounds each try, so the whole can
take that long for each of them; one after it bounds the time to the first value, retries included, which is
what whoever is waiting notices. Give it a scheduler, and an `onError`.

### A `CompositeDisposable` stops at the first member that throws, and reads disposed

**Symptom:** Teardown leaves something running: a timer, a watcher, a subscription.

**Measured:** A `CompositeDisposable` of three, the second throwing on `Dispose`: the first was disposed,
the third was not, the exception reached the caller, and `IsDisposed` read true, so nothing will try
again. A subject completed inside an owner's `Dispose` runs its subscribers' `onCompleted` there, and a
throw in one escaped the `Dispose`.

**Fix:** Nothing in a disposable that can fail on input without its own catch that logs. Order a
composite's members so the ones that must not be missed come first.

---

## Async and tasks

### async void ends the process, and the caller's try/catch never sees it

**Symptom:** With no synchronisation context, the process ends. On a UI thread, the exception goes to the
dispatcher's global handler (see [the entry on that handler](avalonia-gotchas/dispatcher.md#with-no-dispatcherunhandledexception-handler-the-first-throw-from-a-posted-action-ends-the-application-and-with-one-that-marks-it-handled-every-ui-thread-failure-is-a-log-line)), and the click did nothing.

**Cause:** An async void method has no task to carry its exception, so it is rethrown on the context it
started on, or on the thread pool when there is none.

**Measured:** The caller's try/catch returned normally and the process ended, whether the method threw
after its first await **or before it**.

**Fix:** Return `Task` and await it. Where the signature must be void (an event handler), wrap the whole
body in one try/catch that logs.

### An async lambda given where a void delegate is expected is async void

**Symptom:** As async void, because it is async void: a command given an `Action`, `Subscribe`,
`List.ForEach`, an event `+=`.

**Measured:**

- Given to a method that runs an `Action` inside try/catch: the catch saw nothing, and the process ended.
- Given to Rx's `Subscribe` off a UI thread: the process ended.
- Given to `Select`: each value became a task nobody awaited, and the failure was unobserved until a forced
  collection.
- Given to `Task.Factory.StartNew`: the returned `Task<Task>` completed normally while the inner task
  faulted, unobserved until a forced collection.

**Fix:** Use APIs that take `Func<Task>` and await it: an async command that awaits and logs, `Task.Run`
rather than `StartNew`, and in Rx `SelectMany` with `Observable.FromAsync` in place of an async
`Subscribe` or `Select`.

⭐ **Checked by [`BNCQ1006`](codequality.md#bncq1006)** for System.Reactive's operators: an async
delegate given to `Subscribe`, `Do` or `Finally`, and a `Select` whose tasks nothing awaits. The
other void delegates are `Microsoft.VisualStudio.Threading.Analyzers`' ground.

### A task nobody awaits reports its failure only when a collection finalises it

**Symptom:** Work silently does not happen. If it was a loop, it silently stopped.

**Measured:** A faulted `Task.Run` and a discarded async method's task reported nothing until a forced
collection; then `TaskScheduler.UnobservedTaskException` fired, and the process carried on. A loop inside
such a task, meant to run every 20 ms, stopped at its first throw: three passes, then nothing.

**Fix:** Await it. Where it truly runs alone, attach a continuation that logs the fault, or use a helper
that does; never rely on `UnobservedTaskException`.

CS4014 fired only on the call inside an async method. The same call in a synchronous method, a `Task.Run`
nobody awaits and a `_ =` discard drew nothing.

### A continuation that ignores the fault leaves it unobserved

**Measured:** A continuation that looked only at `Status` completed, and the antecedent's exception was
unobserved until a forced collection. Reading `Result` moved the fault into the continuation, which faulted,
unobserved in turn. `OnlyOnRanToCompletion` cancelled the continuation, and the antecedent's exception was
again unobserved.

**Fix:** `await`. Or read `t.Exception` and log it, as an `OnlyOnFaulted` continuation does.

CA2008 fired on the `ContinueWith`. It asks for a `TaskScheduler`; it says nothing about the fault.

### Awaiting `Task.WhenAll` throws one exception and drops the rest

**Measured:** Two tasks failed. `await` (as `GetAwaiter().GetResult()`) threw the first; the `WhenAll`
task held both, and nothing reported the second.

**Fix:** Catch, then log the `WhenAll` task's `Exception`, an `AggregateException` holding every failure.

### An async method can finish before the call that started it returns, so a field set from that call stays set for good

**Symptom:** A feature reads as busy for ever, now and then. Its test is green on a desk and red on a CI runner.

**Cause:** `InFlight = RunAsync(work)`, where `RunAsync` awaits the work and then sets `InFlight` to null. An await of a task that has already
finished does not leave the method, with `ConfigureAwait(false)` or without. So the null is written first, and the finished task over it.

**Measured:** with work already finished, the field was still set 200 ms later; with work still running, it was null. How often
`Task.Run(() => { })` had finished by the await:

| Between the start and the await | Windows | Linux |
|---|---|---|
| nothing | 1.5% of 200,000 | 1.4% |
| `Thread.Sleep(0)` | 50% of 200,000 | 82% |
| `Thread.Sleep(1)` | 499 of 500 | 499 of 500 |

**Fix:** Do not clear the field, ask the task: `InFlight is { IsCompleted: false }`.

---

## Timers and threads

### A `System.Threading.Timer` callback that throws ends the process

**Measured:** A throw on the second tick ended the process.

**Fix:** One try/catch around the whole callback body, logging.

⭐ **Checked by [`BNCQ1009`](codequality.md#bncq1009)**, with every timer, thread, watcher, process
and finalizer entry below: a body not wholly inside one try/catch that takes everything.

### A `System.Threading.Timer` that nothing keeps never fires

**Symptom:** Something that should happen later never does, or only sometimes.

**Cause:** Nothing roots a timer but its handle. Dropped, it goes at the next collection, and its callback with it.

**Measured**, 20 timers of 300 ms, their handles dropped and a collection forced:

| | Fired |
|---|---|
| `new Timer(callback, null, 300, Timeout.Infinite)` | **0 of 20** |
| the same, each handle kept | 20 of 20 |
| `new Timer(callback)`, then `Change(300, Timeout.Infinite)` | 20 of 20 |
| a `PeriodicTimer` awaited in a loop | 20 of 20 |

⚠ **The third row hides the mistake.** That constructor makes the timer its own state, which roots it while it is
running, so a change of overload brings the defect in.

A scheduler of your own over this timer has the same duty. With the handle `Schedule` returned dropped, 0 of 20
actions ran where the scheduler rooted nothing, and 20 of 20 where it held its timers, as on `TaskPoolScheduler`, on
Windows alone.
`Observable.Timer` over the first one ran 20 of 20, so a test through it does not show the mistake.

**Fix:** Keep the handle in a field, or in a collection, until the timer has fired or is disposed.

### A timer's callbacks overlap, and `Dispose()` does not wait for one that is running

**Symptom:** Work that should run once at a time runs several times over. Or it writes to something its owner has already
torn down.

**Cause:** `System.Threading.Timer` queues a callback at every tick, whether or not the last one has ended.
`Dispose()` stops the next one alone.

**Measured:** Every 20 ms, with 200 ms of work in the callback, up to 12 ran at once on Windows and 11 on Linux.
`Dispose()` returned with 8 to 11 of them running, and each finished after it. `DisposeAsync()` and
`Dispose(WaitHandle)` came back once the callback had finished.

**Fix:** A loop over a `PeriodicTimer`, which cannot overlap itself. Or a timer that fires once and is set again at the end
of its callback. Await `DisposeAsync()` before disposing what the callback uses.

### A `System.Timers.Timer` swallows a throw from `Elapsed` and keeps ticking

**Measured:** A 50 ms timer with two `Elapsed` handlers, the first throwing on its second call. No handler
anywhere reported it, even after a forced collection, and the timer kept ticking: in 600 ms the first
handler ran 11 times and **the second ran 10**, the tick that threw being the one it missed.

**Fix:** A try/catch that logs, inside every `Elapsed` handler. The timer will never tell you.

⭐ **Checked by [`BNCQ1009`](codequality.md#bncq1009).**

### A throw on a `Thread` or a thread-pool work item ends the process

**Measured:** A throw ended the process, from a `new Thread` and from `ThreadPool.QueueUserWorkItem`.

**Fix:** A try/catch that logs, at the top of the thread's method or the work item.

⭐ **Checked by [`BNCQ1009`](codequality.md#bncq1009).**

---

## Catches

### A catch that neither rethrows nor logs hides the failure from everything

**Symptom:** Whatever the try was for silently did not happen.

**Measured:** An empty catch around a save that threw: nothing reported the exception anywhere, even after
a forced collection.

**Fix:** Log it, even at a low level, with the exception. Where silence is the right answer — a probe, a
`Try` method, a timeout that means "no match" — narrow the caught type to that failure and say why.
`Debug.WriteLine` is `[Conditional("DEBUG")]`, so a catch that writes only with it writes nothing in a
Release build.

CA1031 asks a different question. It flagged the catch of `Exception` that logged as well as the bare
`catch`, and said nothing about an `IOException` caught and dropped.

---

## Events and teardown

### A throwing event handler skips the handlers after it

**Measured:** Three handlers, the second throwing: the third was skipped for that raise, and the raiser got
the exception. The same held among a `System.Timers.Timer`'s `Elapsed` handlers.

**Fix:** Where handlers are not yours to trust, invoke each one from `GetInvocationList()` inside its own
try/catch, logging. Otherwise document that handlers must not throw, and guard them. A hand-written raise
loop over stored handlers is the same shape.

### A throw from `Dispose` or `finally` replaces the exception that was already in flight

**Measured:** A `using` whose body threw and whose `Dispose` threw: the caller saw only `Dispose`'s
exception. The same held for a `finally` that threw.

**Fix:** Nothing in `Dispose` or `finally` that can fail on input without its own catch that logs.

CA2219 fired on a `throw` statement in `finally`, and not on a call there that can throw.

### A cancellation callback's throw reaches whoever cancels

**Measured:** Two callbacks, one throwing: `Cancel()` threw an `AggregateException` to its caller, after
the other callback had run. Teardown that calls `Cancel()` stops at that point.

**Fix:** Guard the callbacks. Treat `Cancel()` in teardown as something that can throw.

---

## Caches, gates and flags

### `Lazy<T>` caches its factory's exception for good

**Measured:** In the default mode the factory ran once, and **the second `Value` rethrew the same
exception**, the cause long gone. With `LazyThreadSafetyMode.PublicationOnly` the second `Value` ran the
factory again and got 42.

**Fix:** `PublicationOnly`, or a factory that catches and answers a fallback.

### A static initialiser that throws leaves the type unusable for the life of the process

**Measured:** `TypeInitializationException` on the first use, and **again on the second, after the cause
was gone**.

**Fix:** No input or output in static initialisers. Load on first use, with retry. CA1810 fires on a static
constructor, but for performance: it would move the same work into a field initialiser.

### `??=` then `.Value` on a shared `Nullable<T>` throws, or gives a value nobody stored

**Symptom:** "Nullable object must have a value", now and then, from a cached number that the line above has just
filled.

**Cause:** `_field ??= x; return _field.Value;` reads the field again after filling it, and another thread can
set it to null in between. A `Nullable<long>` is also two pieces, a flag and a value, so one read of it can take
the flag from before a write and the value from after.

**Measured:** One thread calling the getter while another set the field to null, for 3 s, twice:

| Getter | Threw `InvalidOperationException` | Gave 0, which nobody stored |
|---|---|---|
| `_field ??= x; return _field.Value;` | about 600,000 times, the first within 20 ms | about 230,000 times |
| `long v = _field ?? x; _field = v; return v;` | never | **about 9 million times** |
| One reference to an immutable object that holds the value | never | never, in over 140 million calls each run |

**Fix:** A lock around both the getter and the reset, or a field that holds one reference to an immutable
value, read once into a local. A local copy of the `Nullable<T>` itself stops the exception and leaves the torn
read, which is the worse half: a wrong number and nothing thrown. `return _field ??= x;` is the same: it never
threw, and gave 0 about 350,000 times in 3 s.

⭐ **Checked by [`BNCQ1018`](codequality.md#bncq1018)**, off by default, since on one thread the form is correct and
the source seldom says which it is.

### A semaphore taken without try/finally stays taken

**Measured:** One throw between `WaitAsync` and `Release` left the semaphore held. The next call had not
completed half a second later, and `CurrentCount` read 0.

**Fix:** `try { … } finally { gate.Release(); }`, or a releaser in a `using`.

⭐ **Checked by [`BNCQ1008`](codequality.md#bncq1008)**: a `SemaphoreSlim`, `Semaphore`, `Mutex`,
`Monitor` or `ReaderWriterLockSlim` released outside a `finally` in a body that takes it.

### A busy flag reset without finally stays set

**Measured:** One throw left `busy` true, and every later refresh was skipped.

**Fix:** Reset it in `finally`.

### An `[ObservableProperty]` set to the value it holds tells nobody

**Symptom:** An edit is not saved, or a Save button stays disabled, for an item that was already marked as changed.

**Cause:** The setter CommunityToolkit.Mvvm generates compares first. For an equal value it raises no `PropertyChanged` and calls no
`On…Changed`, so a flag used as a signal, `IsModified = true`, says nothing the second time.

**Measured**, with 8.4.0: a flag that was already true was set to true. `PropertyChanged` was raised 0 times, and
`OnIsModifiedChanged` was called 0 times.

**Fix:** Do not signal through a flag. Give the edit a method of its own that sets the flag and then runs what has to follow,
whatever the flag was.

### A `static readonly` path is worked out once, before a test can redirect it

**Symptom:** A test writes into the developer's real home folder, or into another test's. It reads as a flaky test, since it
depends on which ran first.

**Cause:** The field is set when its type is first used and never again. An override that the test puts in place later does not
reach it.

**Measured**, with a folder that a test may override:

| First read | Then read under | `static readonly` field | Property |
|---|---|---|---|
| with no override | sandbox 1 | **the real home** | sandbox 1 |
| under sandbox 1 | sandbox 2 | **sandbox 1** | sandbox 2 |

**Fix:** A property, `static string StatePath => …`. One character makes the difference, so say why beside it. A table that is
itself `static readonly` holds a `Func<string>`, and not the path.

---

## Values read from text, and saved data

### `NaN` parses as a number and passes every range check

**Symptom:** A setting edited by hand to `NaN` gets through its validation, and something far from it throws.

**Cause:** `double.TryParse` takes "NaN" and "nan". Every comparison with NaN is false, so a check that asks
whether the value is out of range finds that it is not.

**Measured:**

- `Math.Clamp(NaN, 1, 30)` is NaN, and so is `Math.Min(Math.Max(NaN, 1), 30)`. `float` behaves the same.
- `v < 1 || v > 30` is false for NaN, so it passes. `!(v >= 1 && v <= 30)` is true, so it is refused.
- `TimeSpan.FromSeconds(NaN)` threw an `ArgumentException`, where the value was used and not where it was read.
- `(int)Math.Clamp(NaN, 1, 30)` was 0, below the minimum.
- "Infinity" and "1e999" parse too, as infinity, which `Math.Clamp` brings to 30.
- `decimal.TryParse` and `int.TryParse` refuse "NaN", and `System.Text.Json` refuses it for a `double` by default.

**Fix:** Test `double.IsFinite` before the clamp, and treat a value that fails it as one that did not parse.

⭐ **Checked by [`BNCQ1016`](codequality.md#bncq1016)**, where the parse and the check are in one body.

### A `StreamWriter` made before the seek writes a byte order mark inside the file

**Symptom:** A line appended to a file does not equal the same text, or a parser refuses it. In an editor it
looks right.

**Cause:** A `StreamWriter` leaves the mark out only when the stream is already past its start as the writer is
constructed. Made first and moved to the end afterwards, it takes the file for a new one.

**Measured:** A file of one line, appended to twice, with UTF-8 with a mark (`Encoding.UTF8` is that) and with
UTF-16:

| How it was opened | Marks inside the text |
|---|---|
| `new StreamWriter(stream, encoding)`, then `BaseStream.Seek(0, SeekOrigin.End)` | **2, one for each append** |
| the seek first, then the writer | 0 |
| `FileMode.Append` | 0 |
| `new StreamWriter(path, append: true, encoding)` | 0 |

Each marked line read back with U+FEFF as its first character. With `new UTF8Encoding(false)`, which has no
mark, all four were alike. With `AutoFlush` set to true before the seek, the mark was written at once, over the
first bytes of the file.

**Fix:** Move the stream to its end before making the writer, or open it with `FileMode.Append`.

⭐ **Checked by [`BNCQ1017`](codequality.md#bncq1017)**: a stream moved to its end after the writer over it is made.

### `Regex.Matches` is lazy, so a match timeout is thrown outside the `try` around it

**Symptom:** A pattern the user typed ends the operation, although the call to `Matches` is in a try that catches
`RegexMatchTimeoutException`.

**Cause:** `Matches` returns before it matches anything. The work, and the exception, come with `Count` or the loop.

**Measured**, with `(a|aa)+$`, 60 a's and a b, and a timeout of 300 ms: `Matches()` returned, and `Count` then threw, as a
`foreach` did. `IsMatch` threw at the call.

**Fix:** Do the reading inside the try as well, `ToList()` included.

### A pattern a user types needs a timeout, and not `IgnorePatternWhitespace`

**Symptom:** A search for text that is on the screen finds nothing. Or a search never ends, with one core busy.

**Cause:** `RegexOptions.IgnorePatternWhitespace` takes the spaces out of the pattern, and makes `#` begin a comment. And
a pattern whose parts overlap is tried in every combination.

**Measured:**

| Pattern | Text | Plain | `IgnorePatternWhitespace` |
|---|---|---|---|
| `Request completed` | "Request completed" | matches | **does not** |
| `Request completed` | "Requestcompleted" | does not | **matches** |
| `issue #12` | "issue #99" | does not | **matches** |

`(a|aa)+$` over a's and then a b took about 0.1 s for 26 of them, 0.6 to 1 s for 30 and 6 to 13 s for 34. For 60 it was
not done after 5 s. With `RegexOptions.NonBacktracking` that one answered in under 0.1 s.

**Fix:** Leave the option for patterns written in code. Give a typed pattern a match timeout, or `NonBacktracking`, which
refuses the constructs it cannot run, such as a backreference.

### `Enum.TryParse` takes numbers and lists, and `Enum.IsDefined` does not catch them all

**Symptom:** A setting edited by hand loads as a value nobody wrote, or as one the code has no case for.

**Cause:** `TryParse` reads a number as the value, defined or not, and a list with commas as the values combined, whether or
not the enum has `[Flags]`.

**Measured**, with `DayOfWeek`:

| Text | `TryParse` | Value | `Enum.IsDefined` |
|---|---|---|---|
| "99" | true | 99 | false |
| "3" | true | Wednesday | **true** |
| "Monday,Tuesday" | true | **Wednesday** | **true** |
| " Monday " | true | Monday | true |

**Fix:** For text that should be a name, compare it with the names: `Enum.GetNames<T>()` holds none of the four. `IsDefined`
is enough only where a number or a list is welcome.

### Reading a file's lines and writing them back changes the file

**Symptom:** A tool that changed one line shows every line as changed, or another program no longer takes the file.

**Cause:** Lines are read without their endings, and written with the platform's, the last one included. The encoding
written is UTF-8 with no byte order mark, whatever was read.

**Measured**, with a mark, `one`, CRLF and `two`:

| | Written back |
|---|---|
| `WriteAllLines(p, ReadAllLines(p))` on Windows | the mark gone, a final CRLF added |
| the same on Linux | the mark gone, CRLF turned into LF, a final LF added |
| `WriteAllText(p, ReadAllText(p))`, on both | the mark gone |
| `WriteAllText`, with the `CurrentEncoding` a `StreamReader` had found | unchanged |

A byte that was not valid UTF-8 came back as the three bytes of U+FFFD, from the third form as from any that decodes.

**Fix:** Change the bytes, or the one span that changes. Where the text has to be decoded, read it whole, and write it in the
encoding the reader found.

### A file read in the wrong encoding is not an error, and saving it makes the damage permanent

**Symptom:** Letters beyond ASCII show as U+FFFD, or text that looks right matches no search. Once the program has saved the file, no other
program reads those letters either.

**Cause:** .NET reads as UTF-8 where the file has no mark that says otherwise, puts U+FFFD for each byte that does not fit, and throws nothing. What
is written back is U+FFFD, and the bytes it stood for are gone.

**Measured** on both systems, alike, on `café` and an LF. Reading with no encoding given and with `Encoding.UTF8` came out the same in every row:

| The file | Read | Read with `new UTF8Encoding(false, true)` | `WriteAllText(p, ReadAllText(p))` |
|---|---|---|---|
| UTF-8, no mark | right | right | the same bytes |
| UTF-8 with its mark | right | right | the mark gone |
| UTF-16 with its mark, either byte order | right | right | now UTF-8 |
| UTF-16, no mark, either byte order | U+FFFD | throws `DecoderFallbackException` | **the é lost** |
| Latin-1 | U+FFFD | throws `DecoderFallbackException` | **the é lost** |
| UTF-16, no mark, and all of it ASCII, as `coffee` | **a nought beside each letter, and no U+FFFD** | **the same** | the same bytes |

**Fix:** In this order:

1. Trust a mark at the file's start. `ReadAllText` and a `StreamReader` do.
2. With no mark, read as strict UTF-8, as in the third column. Text in another encoding seldom passes: of some 32,500 lines beyond ASCII, the C#
   compiler's messages in 13 languages, each in the Windows code page of its language, 11 passed, one Polish and ten Chinese, and no language's lines did as one file.
3. If noughts come out, or it throws, guess, by [the entry on UTF-16's line ends](#counting-line-ends-does-not-tell-utf-16-from-bytes) or by a
   setting. Show which encoding was chosen, and let it be changed. Every reader of the file uses that one answer: two that each
   guess can read one file differently.

Write UTF-8, and say so in the call. `new UTF8Encoding(false)` writes no mark, as leaving it out does; `Encoding.UTF8` writes one. To keep a
file's own encoding, write with the one the reader found, as
[the entry on lines written back](#reading-a-files-lines-and-writing-them-back-changes-the-file) says.

⚠ **Do not judge a file by its first bytes with `GetString`.** They may end within a letter. Of 200 lengths about 4 KB of good Chinese UTF-8,
strict `GetString` threw on 122; a strict `Decoder` given `flush: false` took all 200.

⚠ **Nor while showing it.** A strict `StreamReader` gave 4,933 of the 5,000 good lines before a bad byte, and then threw. Decide first,
then read.

### A line's length in bytes cannot be worked out from its text

**Symptom:** A viewer that keeps positions in a file opens at the wrong place after some line, and at every line after it.

**Cause:** A damaged byte is decoded as U+FFFD, which is three bytes long when it is encoded again.

**Measured:** The line `61 E9` is 2 bytes. `Encoding.UTF8.GetByteCount` of the string read from it said 4.

**Fix:** Count the bytes as they are read, and never the text's.

### A `StreamReader` looks for a byte order mark wherever it begins

**Symptom:** A log opened part way through reads as nonsense, for one file and not for the next.

**Cause:** By default the reader takes the first bytes it sees for a file's start, and changes its encoding if they look like
a mark.

**Measured:** Begun at byte 6 of a Latin-1 file, where a line starts with `FF FE`, `CurrentEncoding` became utf-16 and
the line's six characters were read as three. At a line that starts with `EF BB BF` it became utf-8, and those three
characters were lost. With `detectEncodingFromByteOrderMarks: false`, both lines were read whole.

**Fix:** Pass `false` for any start but 0. It is the reading side of
[the entry on a `StreamWriter` and the seek](#a-streamwriter-made-before-the-seek-writes-a-byte-order-mark-inside-the-file).

### A decoder of a two-byte code page ignores the `Fallback` set on it

**Symptom:** `decoder.Fallback = mine` compiles and reads back as set, and `mine` is never asked: a bad byte still comes out as `?`.
The same line works for UTF-8.

**Measured** on both systems, with the encodings of `CodePagesEncodingProvider`, decoding `A`, a lead byte with no second half, an LF and `B`:

| Code page | A fallback set on the decoder | Came out | One set on a cloned `Encoding` |
|---|---|---|---|
| 936, 949, 950, 51949 | **never asked** | `A?B`, **the LF gone** | asked, with the lead byte and the LF |
| 932, 20932 | **never asked** | `A・B`, **the LF gone** | asked, with the lead byte and the LF |
| 54936 (GB18030) | **never asked** | `A?`, the LF, `B` | asked, with the lead byte |
| 65001 (UTF-8) | asked | what the fallback gives, the LF, `B` | asked |

874, 1250, 1252 and 1258 gave each byte a letter, so no fallback is asked of them.

⚠ **Half a letter takes the byte after it along**, but for GB18030. A log line cut to a length in bytes is then joined to the next
line, and a byte position counted back from the letters is one short from there on.

**Fix:** Set it on the encoding, then take the decoder. To keep the LF, let the fallback give a plain second byte back as a letter of
its own, where `bytesUnknown is [_, < 0x80]`:

```csharp
Encoding own = (Encoding)encoding.Clone();
own.DecoderFallback = mine;
Decoder decoder = own.GetDecoder();
```

Test it with a lead byte of the page in hand: `D6` is a letter by itself in 932.

### Counting line ends does not tell UTF-16 from bytes

**Symptom:** A log in UTF-16 with no byte order mark is read as one-byte text, but only in some languages.

**Cause:** A rule that weighs `0A 00` pairs against every other `0A` or `0D` at the same place in a letter is beaten by ordinary text.
U+4E0D and U+4E0A, both very common in Chinese, and U+010D in Czech, hold one of those bytes, and a line has more of them than ends.

**Measured** on both systems, on 20 lines of each, in both byte orders:

| Text | That rule sees UTF-16 | The rule below does |
|---|---|---|
| English | yes | yes |
| Chinese with U+4E0D and U+4E0A | **no** | yes |
| Czech with U+010D | **no** | yes |
| One-byte text with noughts after each line | **yes, wrongly** | no |

**Fix:** Count a line end only where the letters on both sides of it are not nought, and count against it only a `0A` or a `0D` at the
other place in the letter.

⚠ **It is still a guess.** One-byte lines with a single nought before and after each were taken for UTF-16 by both rules: `00 0A`
between two other bytes is a line end in one reading and a nought and a line end in the other. A byte order mark, or a setting, is no guess.

Two more questions make it a better guess. Of 140 such logs, seven kinds of line of 1 to 400 lines with the noughts in four places,
the rule above takes 78 for UTF-16, and with these two 39:

- **Do the same byte values fall on even and odd places alike?** Leave out 0 and the digit 0, and add up twice the smaller of each
  value's two counts. Where that is more than 3/8 of the bytes counted, it is one byte a letter. Ask this first.
- **Are there letters that text seldom holds**, U+2900 to 2AFF, 2C00 to 2FFF, 3400 to 4DFF or E000 to F8FF? Capitals and digits read two
  at a time fall there: "IN" is U+494E. Ask for more than four line ends to each, in place of what is counted against them above.

Neither was wrong on UTF-16 itself: the C# compiler's messages in 13 languages, in both byte orders, 1 to 400 lines at a time,
where the share of the first was never above 0.27.

⚠ A test with English text alone passes the wrong rule.

### Following a file with `ReadLine` splits a line that is still being written

**Symptom:** A log viewer shows a line in two halves, or an empty line that is not in the file.

**Cause:** `ReadLine` ends a line at the end of the file too, and takes a CR as an ending without waiting for the LF.

**Measured**, read after each of two writes, by a new reader each time and by one that stayed open, alike:

| Written | Lines given |
|---|---|
| `par`, then `tial` and an LF | "par", "tial" |
| `one` and a CR, then an LF, `two` and an LF | "one", "", "two" |

**Fix:** Take what comes before the last line ending, and keep the rest for the next read. A CR that is the last
character there is has not ended its line yet.

### A reader that reads past what the poll saw keeps lines that are gone

**Symptom:** A viewer of a growing file shows a line or two too many, or a line in the wrong place, and never puts it right.
It happens seldom, and only while the file is being written fast.

**Cause:** Some logs end in lines that each entry writes over, such as closing XML tags. A poll takes the length, compares the
last bytes with those it remembered, remembers the new ones, and tells its readers "grown" or "written over from here". Two
mistakes let a write in between the steps go unseen:

- the reader reads to the end of the file, and not to the length the poll took, so it keeps lines no poll has compared;
- the poll compares first, and then reads the bytes to remember, so it remembers bytes it never compared.

After either, the next poll finds what it remembered unchanged, says "grown", and the reader goes on from its own end.

**Measured**, by putting four writes in every place they can fall among the steps of the polls, 5,985 orders, and by 200 runs of
a real writer of 150 entries, twice on each system:

| | Wrong for good, of the 5,985 | Of 200 runs, Windows | Of 200 runs, Linux |
|---|---|---|---|
| both mistakes | 2,948 | 184, 117 | 199, 200 |
| the reader reads to the end | 803 | 188, 134 | 200, 200 |
| the poll remembers late | 1,471 | **0, 0** | **0, 1** |
| neither | 0 | 0, 0 | 0, 0 |

**Fix:** What is remembered is never newer than what was compared, and no reader keeps anything beyond the length the poll took.
Read the bytes to remember before comparing, and hand the poll's length to every reader. A line that ends after that length is
an unfinished one: read it again with the next poll.

A notice made anew is the first mistake by another road: one held back by a pause, and built on resuming from the file's size at that
moment, covers a part no poll compared. Pass on what the poll found.

⚠ **A stress run does not prove the fix**, as the third row shows, and virtual time cannot show either mistake, since nothing is
written between two reads there. Give the code a source whose content changes just before its n-th read, for each n. Compare
the number of lines as well as their text.

### A read of one region that meets the end of the file early looks like a finished one

**Symptom:** A log viewer that reads the part before the end once, in the background, shows too few lines, and a filter misses
matches, until the file is opened again. Nothing is thrown and nothing is logged.

**Cause:** The program that writes the log empties the file and writes all of it again, so for a moment the file is shorter than the
region. `ReadLine` gives null at the file's end just as a loop stops at the region's, and `FileStream.Seek` goes past the end
without an error. The next poll finds the file as long as it was, or longer, so a poll that compares lengths never sends anybody
back to that region.

**Measured** on both systems, alike, on lines of 11 bytes, the region being bytes 0 to 11,000 and the file cut before the read:

| The file, as the read meets its end | Lines given, of 1,000 | `stream.Position < end` |
|---|---|---|
| whole, or cut to 11,000 | 1,000 | no |
| cut to 0 | 0 | yes |
| cut to 2,750, between two lines | 250 | yes |
| cut to 2,755, within a line | 251, the last one cut short | yes |
| cut to 2,755, and whole again a moment later | **1,001, one line in two halves** | **no** |

The last row is the reader's own doing. `ReadLine` gives the half line it has, the loop asks again, and by then there is more to
read. Beside a writer that emptied the file and wrote it again without a pause, twice 6 seconds on each system:

| The stream | Reads | Wrong, and `Position < end` | Wrong, and not |
|---|---|---|---|
| a `FileStream` | 164,754 | 29,674 | **94** |
| one that ends for good | 201,708 | 24,059 | 0 |

**Fix:** Two things. Give the reader a stream that ends for good, and after the read ask whether the region was reached:

```csharp
// In a Stream around the FileStream: once a read has given nothing, every later one does too.
public override int Read(Span<byte> buffer)
{
    if (_ended) return 0;
    int n = _file.Read(buffer);
    _ended = n == 0 && buffer.Length > 0;
    return n;
}
```

If `file.Position < end`, the region was not whole. Keep the old answer, and read it again after a pause, until it is whole or the
file is known to be another one. Read so, every cut above was mended once the file was back. Take the `Position` of the stream and
not a place worked out from the lines. The reader buffers, so it can be past `end`, and that does no harm. A reader of your own that
knows whether a line had an ending can stop at the first without one instead; `StreamReader` does not say.

⚠ **It asks only whether enough bytes were there.** A file written again with other text, as long or longer, passes: 1,000 lines,
none of them right. It goes beside what finds a replaced file, and not in its place.

⚠ **Do not begin at 0 where the file is shorter than the region's start.** A region from 5,500 of a file cut to 2,750 then gave the
file's first 250 lines, as if they were its own.

To test it without timing, cut the file with `SetLength`, let the read run, write the file back, and poll. Cut it to 0, to 1 byte,
between two lines and within one, since each takes another path.

### One bad saved item loses them all, and the next save makes it permanent

**Symptom:** After an update or an edit by hand, a list the user had saved is empty, and then it is gone from
the file too.

**Cause:** `items.Select(Make).ToArray()` inside a catch that answers an empty list. One item that cannot be
made ends the whole load, and the next save writes what was loaded.

**Measured:** Four saved lines, the third of them bad: nothing loaded. The user added one and it was saved, and
the file then held that one and none of the four.

**Fix:** Make each item inside its own try, and log the one that failed. That alone still drops the bad item at
the next save, as the next entry says.

### A catch that answers null, then `OfType`, drops the item and the count

**Symptom:** A saved list comes back one shorter, and nothing says so.

**Cause:** `Select(MakeOrNull).OfType<T>()` turns a failure into an absence, which nothing downstream can tell
from an item that was never there.

**Measured:** The same four lines: three loaded, nothing was reported, and the next save wrote the three and the
new one. The bad line's text was gone from the file.

**Fix:** Log each failure with the text that caused it, and count them. Keep the text of an item that could not
be read and write it back with the rest, or copy the file aside before the first save after a load that failed
in part.

### XML cannot hold every string, and says so only as it is written

**Symptom:** Saving a setting throws once a user has pasted text from a terminal, or the settings file will not
load again.

**Cause:** XML 1.0 has no way to hold ESC, NUL, most other control characters or half of a surrogate pair.
`XElement` takes the string without a word and throws an `ArgumentException` as it is written, which is not the
`IOException` a save's catch usually expects.

**Measured**, with a string holding ESC:

- `new XElement("s", text)` did not throw. `ToString()` did, for an element's text and for an attribute.
- `string xml = element.ToString(); try { File.WriteAllText(path, xml); } catch (Exception) { … }`: the
  exception went past the catch, because the conversion ran before the try.
- Converted inside a try that catches `IOException`: it went past that too.
- **`XDocument.Save(path)` over a good file left it cut short**, and `XDocument.Load` then threw an
  `XmlException`: the settings that were good went with the one that was not.
- `System.Text.Json` wrote the same string and read it back unchanged.

**Fix:** Put the conversion inside the try, with a catch that takes `ArgumentException`. Convert the whole
document to a string, or to a temporary file, before touching the good one. To keep such text in XML, encode it,
as Base64 does; `XmlConvert.IsXmlChar` tells which characters it can hold, a surrogate pair being asked about
with `XmlConvert.IsXmlSurrogatePair`.

---

## Names and patterns

### A member with a type's name takes the type's place in some patterns, and a `const` does it in silence

**Symptom:** `o is not Marker` fails to compile with CS0150, "A constant value is expected", which names neither the member nor the type, or, in a
static member, with CS0120, "An object reference is required for the non-static field, method, or property". Or it compiles, and is true of a `Marker`.

**Cause:** In a pattern where a constant may stand, a bare name is looked up as a value before it is taken as a type. A property or constant of the
class around it that has the type's name is found first, whatever its own type is. So the member takes the type's place wherever a pattern is that
name alone, but for a plain `is Marker`.

**Measured**, in a class with a member named `Marker`, over an object of the type `Marker`:

| Pattern | The member is a property | The member is a `const string` | No such member |
|---|---|---|---|
| `o is Marker`, `o is Marker m`, `o is Marker { }`, `o is Marker { V: true }` | compiles | true | true |
| the switch arm `Marker m => …`, and `case Marker m:` | compiles | taken | taken |
| `o is global::N.Marker` | compiles | true | true |
| `o is not Marker` | CS0150 | **true** | false |
| `o is (Marker)` | CS0150 | **false** | true |
| `o is Marker or Other` | CS0150 | **false** | true |
| `o is Marker and not null` | CS0150 | **false** | true |
| `o is Marker and Base`, a base class | CS0150 | CS8121 | true |
| the switch arm `Marker => …`, and `case Marker:` | CS0150 | **not taken** | taken |

An instance property gives CS0120 in place of CS0150 where the pattern stands in a static member.

With a constant the pattern compares with its value. No analyzer of the SDK's says so, with `AnalysisMode=All`.

**Fix:** Qualify the type, `is not Shadow.Marker`, or give the member another name.

⭐ **Checked by [`BNCQ1021`](codequality.md#bncq1021)**, for the constant.

---

## Sequences

### `OrderBy` sorts again every time it is read

**Symptom:** A list is slow to scroll, or its sort key is read far more often than it has items.

**Cause:** `OrderBy` returns a query, and not a list. Each enumeration asks every item for its key and sorts again.

**Measured**, over 1,000 items: one loop asked for 1,000 keys, a second loop took that to 2,000, and `First()` to 3,000.
`Count()` asked for none. With `ToList()` it was 1,000 for all of them together.

**Fix:** `ToList()` or `ToArray()`, once, wherever the result is read more than once. A property that a view reads is
read more than once.

---

## Files, processes and finalizers

### A `FileSystemWatcher` handler that throws ends the process on Windows, and silences the watcher on Linux

**Symptom:** On Windows, the application closes when a watched file appears, changes, goes or is renamed.
On Linux, it stops noticing files, and nothing says so.

**Measured** with a handler for `Created`, `Changed`, `Deleted` or `Renamed`, each in a case of its own,
that threw on the first of three files, each created, appended to, deleted or renamed 400 ms apart. All
four events behaved alike:

| Platform | What happened |
|---|---|
| Windows 11, .NET 10.0.14 | the handler ran on a thread-pool thread, and the process ended |
| Linux (Ubuntu 26.04.1 under WSL 2), .NET 10.0.13 | the exception went to the watcher's **`Error` event**, and the watcher raised **nothing for the second or third file**, with `EnableRaisingEvents` still true |

The control for each event, the same watcher with a handler that never throws, saw all three files on
both.

**Fix:** A try/catch that logs, inside every handler. Subscribe to `Error`, and rebuild the watcher there.

⭐ **Checked by [`BNCQ1009`](codequality.md#bncq1009)**, for the four events above.

### A `FileSystemWatcher` on Linux says only to `Error` that it is watching nothing

**Symptom:** On Linux, on one user's machine, the application never notices a file that changed. Nothing is logged.

**Cause:** Each folder watched takes one of the user's inotify watches, which every program shares. When they have run
out, turning the watcher on does not throw.

**Measured** on Linux (Ubuntu 26.04 under WSL 2), .NET 10.0.12, with the limits lowered in a user namespace, a folder
holding six others, and a file written into each:

| Left to take | Turning it on | Files heard | `Error` |
|---|---|---|---|
| no watch | threw nothing, `EnableRaisingEvents` true | 0 of 7 | an `IOException` that names the limit |
| 3 watches, with `IncludeSubdirectories` | threw nothing, true | **3 of 7** | the same |
| no inotify instance | **threw** the `IOException` | | |

**Fix:** Subscribe to `Error` before turning the watcher on, log it, and fall back to a poll. Catch the `IOException` around
turning it on as well. A watcher that has raised `Error` may still be hearing some of its folders.

### One `FileInfo` asked from two threads gives a length of 0, on Linux

**Symptom:** A file that never changes is said, now and then, to be empty or cut short.

**Cause:** A `FileInfo` keeps what its last look found, and is not safe to share between threads. `Refresh()` drops that, so another
thread that asks in between reads a length of 0, with no exception.

**Measured** on a file of 1,000 bytes that never changed, while a second thread called `Refresh()` in a loop, twice on each system:

| The first thread | Wrong lengths of 200,000, Linux | Windows |
|---|---|---|
| calls `Refresh()`, then `Length` | **9,515, 8,224**, each 0 | 0, 0 |
| calls `Length` alone | **192,696, 192,951**, each 0 | 0, 0 |
| makes a `FileInfo` for each look | 0, 0 | 0, 0 |

With a lock around the one `FileInfo`, 0 of 20,000 on both. `Exists`, read after each `Length`, was right every time.

**Fix:** Make a new `FileInfo(path)` for each look.

### A write through a memory map moves a file's write time late, or never

**Symptom:** A watcher that polls a file's length and its last write time misses what a program writes into a file it has mapped. The
length does not move either, where the program made the file longer ahead.

**Measured** with `MemoryMappedFile` and four single-byte writes to one page, 1.2 s apart, each read by another handle within 0.2 s:

| | Windows (NTFS) | Linux, ext4 | Linux, tmpfs |
|---|---|---|---|
| the first write | **stands still** | moves | moves |
| the three after it | **stand still** | **stand still** | **stand still** |
| a write after `Flush()` | **stands still** | moves | **stands still** |
| 10 s after the map and the file were closed | **stands still** | no further move | no further move |

So on Windows the time never told of any of it. On Linux it moves when a clean page is first written to, and not again until that
page has been written back to a disk, which tmpfs has none of.

**Fix:** Compare the content of a file that may be mapped, whatever its time says. One that ends in several noughts, so with room left
for more, is a likely one.

### Overriding both `Read` overloads of a `MemoryStream` counts each span read twice

**Symptom:** A test's stream that adds up what is read says 20 for a read of 10.

**Cause:** In a type derived from `MemoryStream`, `Read(Span<byte>)` goes to the virtual `Read(byte[], int, int)`, so each override counts it.

**Measured** on both systems, reading 10 bytes:

| Overridden | `Read(Span)` | `Read(byte[], …)` | `ReadExactly` | `ReadAsync(Memory)` |
|---|---|---|---|---|
| both | **20** | 10 | **20** | 10 |
| the array overload alone | 10 | 10 | 10 | 10 |
| the span overload alone | 10 | **0** | 10 | **0** |

**Fix:** Override the array overload alone.

### `ExtractToFile` gives the file the entry's time, not the time it was written

**Symptom:** Code, or a test, that compares write times to tell whether a file was written again says that it was not.

**Cause:** `ZipArchiveEntry.ExtractToFile` sets the file's last write time to the entry's.

**Measured:** One entry was extracted twice, 1.5 s apart, over the same file. The write time was the same both times, from 2020 as
in the archive, and so was the creation time. `ExtractToDirectory` gave the entry's time as well. An entry holds its time to two
seconds: one written with 5 s came back with 4.

**Fix:** Compare the contents, or a hash of them. Where the write time must say when the file was written, copy the entry's
stream into the file: that one had the current time.

### A `Process` event handler that throws ends the process

**Measured:** A throw in `OutputDataReceived`, in `ErrorDataReceived` or in `Exited` ended the process, on
Windows and on Linux. Each handler ran on a thread-pool thread, and each control, a handler that never
throws, saw every line or the exit.

`WaitForExit` raises `Exited` itself, on its caller's thread, when the event has not been raised yet: a
throw from the handler then reaches whoever called `WaitForExit`, as measured on both platforms.

**Fix:** A try/catch that logs, inside the handler.

⭐ **Checked by [`BNCQ1009`](codequality.md#bncq1009)**, for the three events above.

### A finalizer that throws ends the process

**Measured:** A throw from a finalizer ended the process at the collection that ran it.

**Fix:** Never throw from a finalizer.

⭐ **Checked by [`BNCQ1009`](codequality.md#bncq1009)**: a finalizer whose body is not wholly inside
one try/catch.
