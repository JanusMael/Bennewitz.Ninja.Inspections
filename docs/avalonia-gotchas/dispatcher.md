# Dispatcher

Adding a lesson? Start at the root, [Avalonia gotchas](../avalonia-gotchas.md).

### With no `Dispatcher.UnhandledException` handler the first throw from a posted action ends the application, and with one that marks it handled every UI-thread failure is a log line

**Symptom:** Without a handler, one exception from an action on the UI thread closes the application: a `Post`, a layout pass, and, measured on Linux only, an `ObserveOn` the dispatcher or an async void method. With a handler that logs and sets `Handled`, the application lives on, and the feature that threw is dead with nothing on screen to say so.

**Cause:** Measured: under `Dispatcher.UIThread.RunJobs()`, which headless tests pump, the exception escapes `RunJobs` to its caller and the next post still runs, so a headless suite does not show the application ending. Under `Dispatcher.UIThread.MainLoop`, which a running application is inside, it reaches `AppDomain.UnhandledException` with `IsTerminating` true and the process ends.

**Fix:** Keep the handler: it is the difference between losing a feature and losing the application. Treat it as a reporter, not as error handling. Tell the user something failed, with a status line or a notice, and fix each site it reports.

Measured on Avalonia 12.1.3 and .NET 10.0.14, headless, on Linux and here on Windows 11, each case twice in its own process with the same result: with no handler, a post that throws `InvalidOperationException` escaped `RunJobs`, a second post ran, and the same throw posted inside `MainLoop` ended the process, exit 134 on Linux and `0xE0434352` on Windows. With a handler marking it handled, a throwing post was logged and the next post ran, measured on Linux and not reproduced here; here, a throw from `ArrangeOverride` under such a handler was logged once and the process lived on, as [the entry on layout overrides](measure-and-arrange.md#one-throw-from-measureoverride-or-arrangeoverride-stops-all-later-layout-in-that-window-a-resize-included) says.

### One throw from a `DispatcherTimer`'s `Tick` stops the timer for good, while `IsEnabled` reads true and `Dispatcher.UnhandledException` never hears of it

**Symptom:** A periodic refresh, a poll or an autosave driven by a `DispatcherTimer` stops after its handler throws once. The timer still reads `IsEnabled` true. No `Dispatcher.UnhandledException` is raised, so an application that logs through that handler logs nothing. The exception surfaces only as `TaskScheduler.UnobservedTaskException`, at some later garbage collection.

**Cause:** Not read in the source. That the exception arrives as an unobserved task's suggests the tick runs inside a task whose fault nothing observes; inferred, not read.

**Fix:** Wrap every `Tick` handler's body in one `try`/`catch` that logs. The timer will not tell you.

Measured on Avalonia 12.1.3 and .NET 10.0.14, headless, on Linux and here on Windows 11, each case twice in its own process: a 30 ms `DispatcherTimer` whose handler throws on its first tick ticked once in 600 ms of `MainLoop`, `IsEnabled` true afterwards; the same timer with a handler that never throws ticked 20 times on Linux and 14 to 19 times here, across four runs. The throwing timer's exception was reported only after a forced collection, as `TaskScheduler.UnobservedTaskException`; the control's run reported none. Not checked in a running application on a real platform.

⭐ **Checked by [`BNCQ3001`](../codequality.md#bncq3001)**, in Bennewitz.Ninja.CodeQuality: a `Tick` handler, given by `+=` or to the constructor, whose body is not wholly inside one `try`/`catch` that takes everything.

### `Dispatcher.InvokeAsync` is not `Post`: an operation that throws, never awaited, does not reach `Dispatcher.UnhandledException`

**Symptom:** Work handed to the UI thread with `InvokeAsync` and not awaited fails with nothing in the log, even with a dispatcher handler in place. The exception surfaces only as `TaskScheduler.UnobservedTaskException`, at some later garbage collection.

**Cause:** Inferred, not read in the source: `InvokeAsync` returns an operation whose task carries the exception, and nothing observes it, where a `Post` returns nothing to carry it, so its exception goes to `Dispatcher.UnhandledException`, as the first entry in this section says. A posted job's operation keeps the exception on a task of its own as well, which nothing observes either, as the next entry reads in the source.

**Fix:** Await the operation, or observe its task and log the fault. Use `Post` where the work truly runs on its own and the dispatcher's handler should see its failure.

Measured on Avalonia 12.1.3 and .NET 10.0.14, headless, on Linux and here on Windows 11, each case twice in its own process with the same result: `InvokeAsync(Action)` and `InvokeAsync(Func<Task>)`, the second throwing after an `await Task.Yield()`, each throwing `InvalidOperationException` and never awaited. With a dispatcher handler installed, neither reached it; after a forced collection both arrived as `TaskScheduler.UnobservedTaskException`.

### Every exception a `Dispatcher.Post` job throws is reported twice, the second time late, as an unobserved task's

**Symptom:** An application that handles UI-thread exceptions through `Dispatcher.UnhandledException` and logs `TaskScheduler.UnobservedTaskException` reports every UI-thread failure twice. The second report arrives at some later garbage collection, wrapped in an `AggregateException`, whether or not the first handler set `Handled`. In headless tests, a test that throws from a posted job leaves an unobserved task exception that a later test's collection raises, inside whatever that test is doing.

**Cause:** Read in Avalonia's source at 12.1.3: `DispatcherOperation.InvokeCore`, `src/Avalonia.Base/Threading/DispatcherOperation.cs` lines 303 to 318, on a throw calls `GetTaskCore()`, which creates the operation's task, sets the exception on it, and only then rethrows into `Dispatcher.UnhandledException`, which a `Post` asks for. Nothing reads a posted job's task, so once the operation is collected the runtime raises `TaskScheduler.UnobservedTaskException` with an `AggregateException` wrapping the same exception object.

**Fix:** Have the UI-thread handler remember each exception it handles, in a `ConditionalWeakTable`, with an aggregate's flattened inner exceptions, and treat an unobserved `AggregateException` whose inner exceptions are all remembered as the second report: keep it out of the log and off stderr. In tests, collect, `GC.Collect()` then `GC.WaitForPendingFinalizers()`, at the end of every test that throws on the dispatcher, so its second report arrives inside it.

Measured on Avalonia 12.1.3, headless, the cause read in the source at the tag, not reproduced here: a throwing job posted inside an application's run hosting a headless session, not an application on a real platform, then collections until the second report arrived carrying the same exception object, in 11 cases of about 15 to 30 ms each. On a Windows CI's test order, one surfaced inside an unrelated test as a warning on stderr, and a recorder of `UnobservedTaskException` found 40 in one suite run.

⚠ **A cancellation thrown from a posted job is reported as a failure, twice, and never as a cancellation.** Read in the source at 12.1.3: `InvokeCore` catches every exception, `OperationCanceledException` included, and calls `SetException`, which faults the job's task rather than cancelling it, before `Dispatcher.UnhandledException` is raised. A cancelled task raises no unobserved exception; a faulted one does. Measured, headless, on Windows 11 and in CI on Linux, macOS and Windows, not reproduced here: five more cases, each throwing `OperationCanceledException` or `TaskCanceledException` from a posted job, alone or inside an aggregate, each reached the UI-thread handler as a failure and came back at a later collection as an unobserved task exception wrapping the same object.

### A `Post` to a dispatcher that has shut down is dropped, and nothing says so

**Symptom:** Work posted from a background thread or a finalizer as the application closes, such as a dialog, a save or a log flush, never runs, and the caller cannot tell.

**Cause:** Read in Avalonia's source at 12.1.3, not measured: `Dispatcher.InvokeAsyncImpl` (`src/Avalonia.Base/Threading/Dispatcher.Invoke.cs`, lines 399 to 451) enqueues an operation only while `_hasShutdownFinished` is false; after that it marks the operation `Aborted` and returns, without a throw. `Post` (lines 616 to 632) returns nothing, so the job is lost and its caller cannot know. Shutting down, `StartShutdownImpl` and then `ShutdownImpl` (`Dispatcher.MainLoop.cs`, lines 106 to 125 and 128 to 156) first abort every job still queued, and only then set `_hasShutdownFinished`. With `InvokeAsync`, the operation's task is then the already-cancelled `s_abortedTask` (`DispatcherOperation.cs`, lines 344 to 351), so awaiting it throws `TaskCanceledException`.

**Fix:** Where the caller needs to know that the work ran, use `InvokeAsync` and await it: a `TaskCanceledException` then says it never did. Work that must happen before the application exits belongs on the UI thread before shutdown starts, not posted to it from elsewhere as the application closes.

Read only, not measured: a headless suite shares one dispatcher across its tests, so no test shut it down.
