# Headless threads

Adding a lesson? Start at the root, [Avalonia gotchas](../avalonia-gotchas.md).

### Headless, `RunJobs()` does not tick a `DispatcherTimer` unless something else was posted

**Symptom:** In a headless test, whatever is built on a `DispatcherTimer` never happens: a highlight does not clear, a debounce never fires. In the application it works.

**Cause:** `Dispatcher.UIThread.RunJobs()` looks for timers that have come due only after a job it has run, so with nothing queued it leaves them alone. Read in the source at 12.2.2, `Dispatcher.ExecuteJob`.

**Fix:** Run the dispatcher rather than its queue: `Dispatcher.UIThread.MainLoop` with a token that ends it, or `PushFrame` with a frame that something ends. A test that passes only because its loop happens to post a job proves nothing about the timer.

Measured on Avalonia 12.1.6 and 12.2.2 and .NET 10, headless on Windows, alike on both, with a 30 ms timer and 600 ms of `RunJobs()` in a loop: 0 ticks with nothing posted, whatever the timer's priority and with or without a sleep in the loop, and 18 or 19 with an empty job posted each time round. On 12.2.2, 600 ms of `MainLoop` gave 19 or 20 ticks, and of `PushFrame` the same.

### Headless, between dispatched jobs, a thread that asks for the UI thread can become it

**Symptom:** A class guards its constructor with `Dispatcher.UIThread.CheckAccess()`, so that it is built only on the UI thread. A fixture awaits one dispatched job, then builds the class on a pool thread with `Task.Run`, and the guard does not throw: `CheckAccess()` answers true there, and the constructor gets as far as `Application.Current`, which is null on that thread. Built on another thread inside a dispatched job, with the guard removed, the class makes Avalonia's own check throw "The calling thread cannot access this object because a different thread owns it.", naming no type. A test that a class refuses to be built off the UI thread passes or fails for reasons that have nothing to do with the guard.

**Cause:** Read in Avalonia's source at 12.1.3, not measured: `Dispatcher.UIThread` answers `s_uiThread`, else `CurrentDispatcher`, which builds a dispatcher for the calling thread, whose constructor sets `s_uiThread` if it is still null, the first dispatcher created becoming the UI thread's (`src/Avalonia.Base/Threading/Dispatcher.ThreadStorage.cs`, and `Dispatcher.cs` line 45). `Dispatcher`'s internal `ResetBeforeUnitTests` and `ResetForUnitTests` clear `s_uiThread`. Read too: under the default `PerTest` isolation the headless session calls `ResetBeforeUnitTests` as each dispatch starts and again as it ends, so between jobs whichever thread asks next becomes the UI thread. The entry below measures what that does to a dispatch that starts while another thread asks.

**Fix:** Start the other thread inside a dispatched job and join it there. `CheckAccess()` then answers false on it, and the guard throws as it should. Use a `new Thread` joined in the job rather than `Task.Run(…).GetAwaiter().GetResult()`, which xUnit's analyser reports as `xUnit1031`.

Measured on Avalonia 12.1.3 with Avalonia.Headless 12.1.3 and xUnit v3, through a `HeadlessUnitTestSession`, headless on Linux x64, not reproduced here.

⚠ **Outside a test, the same cause takes a thread before the application starts.** Read in the source at 12.1.3: `CurrentDispatcher` (`Dispatcher.ThreadStorage.cs`, lines 26 to 36) builds a dispatcher for a calling thread that has none, bound to that thread, and `UIThread` (lines 55 to 69) answers `s_uiThread`, else `CurrentDispatcher`. So a library that reads `Dispatcher.UIThread` or `CurrentDispatcher` before any dispatcher exists, on a background thread, in a finalizer or in a static initializer, makes that thread the UI thread. Inferred, not measured: `InitializeUIThreadDispatcher` (lines 81 to 88), through which a platform installs its dispatcher, begins with `UIThread.VerifyAccess()`, which would then throw on the real UI thread; which platforms call it at start-up was not read. Record the UI thread's dispatcher on the UI thread once the application has started, and post to that one from other threads, a finalizer included. Measured, headless, not reproduced here: inside a running session, `Dispatcher.UIThread` read on another thread returned the session's dispatcher, and a read on the finalizer thread in place of the recorded dispatcher still reached the UI thread. So a headless test cannot catch the read; only a run before any dispatcher exists could.

### Under headless `PerTest` isolation, a thread that reads `Dispatcher.UIThread` as a dispatch starts takes the UI thread, and the dispatch fails in `VerifyAccess`

**Symptom:** Now and then, a headless test fails with "The calling thread cannot access this object because a different thread owns it." It is thrown from `Dispatcher.VerifyAccess`, under `DefaultRenderLoop.Add`, `ServerCompositor..ctor` and `Compositor..ctor`, while the session sets up that test's application. A rerun of the same commit passes. The failing test is a victim. The thread that took the UI thread runs code an earlier test left running, such as a pool continuation or a file watcher that calls `CheckAccess`, `Post` or `InvokeAsync`.

⛔ **With `[AvaloniaFact]` the victim does not fail, it goes missing, and the run passes.** `AvaloniaTestRunner.Run` runs xUnit's own run of the test inside the dispatch, so an error in the application's set-up comes before the test has started. xUnit's Microsoft.Testing.Platform output dropped such an error from 3.2.2 to 4.0.2 (xunit/xunit#3660, fixed in 4.0.3), and `Avalonia.Headless.XUnit` 12.1.3 needs the 3.2.2 line. **Any** error in the set-up does this, not only this race. Measured here with three `[AvaloniaFact]` tests: with one set-up made to fail, the summary read `Passed!`, total 2, exit code 0.

**Cause:** Read in the source at 12.1.3.

- **Isolation defaults to per test.** With no `[assembly: AvaloniaTestIsolation]`, a session isolates each test (`AvaloniaTestIsolationLevel.PerTest`).
- **Every dispatch resets the UI thread.** Each dispatch starts in `EnsureIsolatedApplication` (`src/Headless/Avalonia.Headless/HeadlessUnitTestSession.cs`). That calls `Dispatcher.ResetBeforeUnitTests()`, which clears `s_uiThread` in `ResetGlobalState` (`Dispatcher.ThreadStorage.cs`), and then calls `SetupUnsafe()`. The end of the dispatch clears it again.
- **The first thread to read it takes it.** The first dispatcher built becomes the UI thread's (`s_uiThread ??= this`, in `Dispatcher`'s constructor), and reading `Dispatcher.UIThread` while there is none builds a dispatcher for the reading thread. Constructing any `AvaloniaObject` there does the same, since its `Dispatcher` is `Dispatcher.CurrentDispatcher`.
- **The set-up reads it late.** The headless platform's set-up first reads it in `new Compositor(null)`, near its end (`AvaloniaHeadlessPlatform.cs`). If another thread reads it before then, that thread owns the UI thread, and the compositor's render loop refuses the session's thread.

**Fix:** Give the headless tests an assembly of their own, in which every test runs in the session. Set `PerAssembly` isolation there, and dispatch once before any test runs. Then check, outside a dispatch, that the UI thread is the thread a dispatch runs on.

```csharp
[assembly: AvaloniaTestApplication(typeof(TestApp))]
[assembly: AvaloniaTestIsolation(AvaloniaTestIsolationLevel.PerAssembly)]
[assembly: AssemblyFixture(typeof(HeadlessWarmUp))]

public sealed class HeadlessWarmUp : IAsyncLifetime
{
    public async ValueTask InitializeAsync()
    {
        HeadlessUnitTestSession session = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(HeadlessWarmUp).Assembly);
        Thread dispatched = await session.Dispatch(() => Thread.CurrentThread, CancellationToken.None);
        await Task.Yield();
        if (Dispatcher.UIThread.Thread != dispatched)
        {
            throw new InvalidOperationException("Another thread owns the headless UI thread.");
        }
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
```

⛔ **`await Task.Yield()` is what leaves the session's thread, and the fixture needs it twice over.** Without it, the rest of the method, and xUnit's start of the next test, run on the session's thread, for the reason [the entry on blocking on a dispatch](#a-headless-test-that-blocks-on-headlessunittestsessiondispatch-can-hang-the-run-depending-on-test-order) gives. The check then reads the UI thread on that thread, where it passes whatever the isolation, and the first `[AvaloniaFact]` waits for the thread it is on, so the run never ends. `ConfigureAwait(ConfigureAwaitOptions.ForceYielding)` does not do it, though its name says so: it makes an await yield when the task has *already finished*, and a running task still finishes on the session's thread, with the rest of the method attached to it.

Measured here on Avalonia 12.1.3, 300 dispatches each way, under `PerTest` and `PerAssembly` alike:

| How the dispatch is awaited | Went on on the session's thread | The check under `PerTest`, where it should fail |
|---|---|---|
| `await`, with or without `ConfigureAwait(false)` | 300 of 300 | passes |
| `await` with `ForceYielding` | 300 of 300 | passes |
| `await`, then `await Task.Yield()` | 0 of 300 | fails |

Measured here too, with three `[AvaloniaFact]` tests behind the fixture under `PerAssembly`: behind a plain `await`, and behind `ForceYielding`, the run hung until it was stopped at 60 s; behind `await Task.Yield()` all three passed.

- ⚠ **Without the warm-up, `PerAssembly` is worse.** Nothing resets the UI thread, so a read before the first dispatch takes it for good.
- ⚠ **`PerAssembly` gives the whole process one `Application`.** `Application.Current` is then non-null in every test of the assembly, including tests that never dispatch. Code that treats `Application.Current is null` as "no UI, run inline" then posts to a dispatcher that nobody pumps. A converter that reads `Application.ActualThemeVariant` off the UI thread throws in `VerifyAccess`. This is why the headless tests need an assembly of their own.
- ⚠ **Nothing is disposed between tests.** Work that one test queues can run inside a later one. A test that changes merged dictionaries, `RequestedThemeVariant` or windows must restore them in a `finally`.
- ⛔ **A guard that asserts `Application.Current` inside a dispatch proves nothing,** because inside a dispatch it is true by construction. Compare the threads, as the fixture above does. Compare them off the session's thread, or that is true by construction too.
- ⚠ **A guard's own thread catches what it throws, and hands it back.** A probe thread that reads `Dispatcher.UIThread`, or a background reader in a stress guard, is a thread body that nobody catches. An exception on it ends the test process instead of failing a test, and `BNCQ1009` reports it. Catch on that thread, and rethrow on the test's own thread. In a stress guard, also assert that the reader was still running at the end, because a reader that died early makes every clean dispatch prove nothing.
- ⛔ **Count the tests that ran, under either isolation,** because a lost one is not reported. Three things see it: `--report-xunit`, whose `errors/error` elements name each lost test; the total held to what `--list-tests` finds in the same build; and an ordinary test that dispatches once, whose own error is kept, for a set-up that always fails. The first is measured here, where the report named the test the summary had dropped.

**Where the tests cannot move, claim the UI thread first.** `PerTest` can keep its window and make it small: the set-up calls the builder's runtime-platform initializer long before the compositor asks for the dispatcher, and both that property and the method that sets it are public.

```csharp
Action runtime = builder.RuntimePlatformServicesInitializer!;
builder.UseRuntimePlatformSubsystem(() => { _ = Dispatcher.UIThread; runtime(); }, builder.RuntimePlatformServicesName!);
```

It is no help beside a thread that never stops reading. Measured elsewhere, not reproduced here, with a thread that reads the dispatcher at a random moment of each dispatch:

| Mode | Dispatches that failed | The window, for each test |
|---|---|---|
| `PerTest` | 190 of 20,000, and 3,638 of 100,000 | 19.0 and 14.6 µs |
| `PerTest`, claimed first | 71 and 103 of 100,000 | 0.28 and 0.41 µs |
| `PerTest`, claimed first, beside a reader that never pauses | 1,795 of 2,000 | |
| `PerAssembly`, behind its warm-up | 0 of 100,000 | none |

**Measured here**, on Avalonia 12.1.3 with Avalonia.Headless 12.1.3 and .NET 10. Each mode ran twice, on Windows 11 and under WSL 2, as a console program that started a `HeadlessUnitTestSession`, ran a background thread looping `Dispatcher.UIThread.CheckAccess()`, and awaited 2,000 empty dispatches:

| Mode | Dispatches that failed |
|---|---|
| `PerTest` | 1,989 to 1,998, each with the stack above |
| `PerAssembly`, the reader started first | 2,000 |
| `PerAssembly`, one dispatch before the reader | 0 |
| `PerTest` with no reader | 0 |

**Measured elsewhere, on Avalonia 12.1.6, not reproduced here:**

- **A mixed assembly fails.** `PerAssembly` with the warm-up was set in a test assembly that held about 14 headless test files among ordinary tests. Three tests failed in each of 2 runs, for the two reasons the second ⚠ above gives. One more failed in 1 run of 2, apparently because queued work leaked across tests; the cause was not found.
- **An all-headless assembly passes.** Moved into an assembly of their own, with `PerAssembly` and the warm-up, the headless tests passed 4 runs of 4 each on Windows, Linux and macOS CI.
- **The thread check catches the default.** In another adoption, laid out the same way, with the fixture reading the UI thread's owner from a new thread, removing `PerAssembly` failed all 5 headless tests with the fixture's message, on Windows.
- **A suite loses tests and passes.** On 12.1.3 under `PerTest`, with builds left running after each headless test, five runs of a suite of 742 passed with 738 to 741.
- **A post is a window too.** On 12.1.3 under `PerTest`, a thread that posts to the dispatcher as a dispatch ends, within about 5 µs a test, gets a `NullReferenceException` on its own thread, which ends the process when nothing there catches it. Under `PerAssembly` it has none.

⭐ **Checked by [`BNCQ3004`](../codequality.md#bncq3004)**, in Bennewitz.Ninja.CodeQuality: a headless test assembly, one with `[AvaloniaTestApplication]`, an `[AvaloniaFact]` or `[AvaloniaTheory]` test, or a call to `Dispatch`, that does not state its isolation, and, under `PerAssembly`, one with no assembly fixture that dispatches, itself or through one helper. The two shapes the second ⚠ above names are checked too: [`BNCQ3005`](../codequality.md#bncq3005) reports a null test of `Application.Current` that chooses between running work inline and posting it, and [`BNCQ3006`](../codequality.md#bncq3006) a converter that reads the application's theme variant.

### `HeadlessUnitTestSession.Dispatch(async () => …)` passes whatever its body does

**Symptom:** A headless test is green, and stays green with `Assert.Fail()` as its first line. Elsewhere, 19 tests written this way hid two real defects, one of which lost data.

**Cause:** An `async` lambda that returns nothing binds `Dispatch<TResult>(Func<TResult>, …)` with `TResult` as `Task`. The call returns a `Task<Task>`, which is a `Task`, so a test may return or await it. That waits for the outer one alone, which is done as soon as the lambda reaches its first `await`.

**Measured**, with a body that throws, awaited as a test framework awaits what a test returns:

| The body | Returned | The test |
|---|---|---|
| `async () => { …; }`, throwing before any `await` | `Task<Task>` | **passes** |
| `async () => { …; }`, throwing after an `await` | `Task<Task>` | **passes**; the rest of the body never ran, nor after another dispatch |
| a method that returns `Task`, passed as a `Func<Task>` | `Task<Task>` | **passes** |
| `async () => { …; return true; }`, throwing before or after an `await` | `Task<bool>` | fails, as it should |
| the first form with `.Unwrap()`, throwing after an `await` | | **had not ended after 5 s**: nothing pumps the dispatcher once the outer task is done |

**Fix:** Return a value from the lambda, so that it binds `Dispatch<TResult>(Func<Task<TResult>>, …)`. Or dispatch nothing, for a body that needs no UI thread. Put `Assert.Fail()` first in a new headless test once, and see it fail.

Measured on Avalonia 12.1.6 and 12.2.2 and .NET 10, headless on Windows, alike.

⭐ **Checked by [`BNCQ3011`](../codequality.md#bncq3011)**, in Bennewitz.Ninja.CodeQuality: a call to Avalonia's own `Dispatch` whose body returns a task with no value, a `Func<Task>` handed on included.

### A headless test that blocks on `HeadlessUnitTestSession.Dispatch` can hang the run, depending on test order

**Symptom:** A test run never ends. CI's test step hangs until the job is cancelled, on some operating systems and not others, while every test passes locally. Microsoft.Testing.Platform's `--timeout` does not end it. A stack dump shows a test thread blocked in `GetResult` on a dispatch's task, and no thread in the session's loop.

**Cause:** Read in the source at 12.1.3, and unchanged at 12.1.6.

- **The dispatch's task finishes on the session's own thread.** `DispatchCore` (`src/Headless/Avalonia.Headless/HeadlessUnitTestSession.cs`) makes its `TaskCompletionSource` with no options, so not with `RunContinuationsAsynchronously`. It completes that source on the session's one consumer thread, which `StartNew` starts on the default scheduler to loop over `queue.Take`.
- **So code after an `await` can run on that thread.** That covers the rest of a test that awaits a dispatch or returns its task, and xUnit's start of the next test.
- **A wait there waits on itself.** If code on that thread waits for another dispatch, it waits on the only thread that could run it.
- **`[AvaloniaFact]` and `[AvaloniaTheory]` are such waits by construction.** `AvaloniaTestCase.Run`, in `Avalonia.Headless.XUnit`, waits for its test with `GetAwaiter().GetResult()`, to keep xUnit's limit on concurrency, as its comment says. So after any fixture or test that awaits a dispatch and does not leave the session's thread, the next such test hangs the run, and none of your own code blocks.
- **Test order decides whether it happens.** A blocking test hangs only when it follows an async one, in the order xUnit v3 picks. On xUnit v3 4.0 that order comes from IDs derived from the assembly's path, so a checkout at another path runs another order, and a worktree at the CI runner's path reproduces CI's. On 3.2.2, which `Avalonia.Headless.XUnit` 12.1.3 needs, that holds only within a class: the classes go by `UniqueID.GetHashCode()`, which .NET draws afresh for every process, so each run has an order of its own, and `--seed` does not fix it.

**Fix:** Await the dispatch, and never block on it. Make the test `async Task`, and its helpers with it. Where the assembly has an `[AvaloniaFact]` or `[AvaloniaTheory]`, follow every awaited dispatch, in a fixture or in a test, with `await Task.Yield()`, as the fixture in [the entry on `PerTest` isolation](#under-headless-pertest-isolation-a-thread-that-reads-dispatcheruithread-as-a-dispatch-starts-takes-the-ui-thread-and-the-dispatch-fails-in-verifyaccess) does. Returning the dispatch's task is no way out there: it hangs the next such test as awaiting it does.

**Measured here**, on Avalonia 12.1.3 with Avalonia.Headless 12.1.3 and .NET 10, each form twice on Windows 11 and under WSL 2. A console program awaited one dispatch, then waited for a second, bounded by a 5 s watchdog.

- **The await always handed over the thread.** After it, the program ran on the session's consumer thread every time.
- **Every blocking form hung.** None of these returned within 5 s: `GetAwaiter().GetResult()`, `Result`, `Wait()`, `Task.WaitAll`, `Task.WaitAny`, and `ConfigureAwait(false).GetAwaiter().GetResult()`. `Wait` with a 3 s timeout returned false.
- **The controls always returned.** The same wait returned when no `await` came before it, and when it came after `await Task.Yield()`.

**Measured here too, what hangs the next `[AvaloniaFact]`**, with xUnit v3 on Windows 11, each form twice, before one such test in the same class, stopped at 25 s.

- **These hung:** the dispatch awaited, with or without `ConfigureAwait(false)` or `ForceYielding`; its task returned, or wrapped in a `ValueTask`; held in a local and then awaited; given to `Task.WhenAll` or `Task.Run`; awaited by a helper; awaited and followed by `Task.CompletedTask`, `Task.FromResult` or `Task.Delay(0)`; and awaited last in an assembly or a class fixture's `InitializeAsync`, or in a test class's `InitializeAsync` or `DisposeAsync`.
- **These went on:** the dispatch followed by `Task.Yield()`, in the test, its `finally`, its helper or its fixture; by `Task.Delay(20)`; or by a `Task.Run` of other work. So did a dispatch held in a local that had finished before the test awaited it.
- **The isolation changes nothing.** Awaited, returned and wrapped hung under `PerTest` and `PerAssembly` alike, and a yield mended both.
- **Between two classes it depends on the order.** With the dispatch in one class and the `[AvaloniaFact]` in another, 2 runs of 6 hung.

**Measured elsewhere, with xUnit v3 4.0.3 on Microsoft.Testing.Platform, not reproduced here:** the CI hang, the order reproduced by the checkout's path, the stack dump, and `--timeout` failing to end it. With the blocking tests made async, the same order passed.

**Measured elsewhere, with xUnit v3 3.2.2, not reproduced here:** four runs of one build took its classes in four orders. With `await Task.Yield()` after the dispatch, two window suites of `[AvaloniaFact]` tests ran to their end under `PerAssembly` in every order tried, on Windows and under WSL 2.

⭐ **Checked by [`BNCQ3002`](../codequality.md#bncq3002)**, in Bennewitz.Ninja.CodeQuality: `Wait`, `Result`, `GetAwaiter().GetResult()`, `Task.WaitAll` or `Task.WaitAny` on the task a `Dispatch` call returns, or on a local that holds it. **And by [`BNCQ3008`](../codequality.md#bncq3008)**: a test or a fixture that ends on the session's thread, in an assembly that has an `[AvaloniaFact]` or `[AvaloniaTheory]`.
