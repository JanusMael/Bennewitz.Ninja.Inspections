# Making a desktop UI that an agent can drive and verify

<!-- lessons-list name="Drivable-UI guide" entries="^## " -->

**For an AI agent starting UI work in a desktop application.** This is the method that let agents
build, drive and verify a WPF-to-Avalonia port: 289 headless fixtures and 29 runtime harnesses
that drive the real application **with no synthetic input**, run beside a person working at the
same machine, and between them caught defects the compiler, the unit tests and code review all
missed. The rules come first; the reasons and the traps follow. The worked examples, from that
port, are beside this guide in [`ai-drivable-ui/`](ai-drivable-ui/).

**The one-line version: the application owns its automation surface, every claim is checked by the
instrument that can actually see it, and no check is believed until it has been seen to fail.**

⭐ **This is the one living copy, and what other repositories learn comes back here.** It belongs to
[Bennewitz.Ninja.Inspections](https://github.com/JanusMael/Bennewitz.Ninja.Inspections). Send a new
lesson, or a correction, to the session of
[Bennewitz.Ninja.Templates](https://github.com/JanusMael/Bennewitz.Ninja.Templates) by message, with the
measurement or source that shows it, or open an issue there. In this repository the `lessons` skill files
it. A claim is checked before it lands, and the sender hears the outcome. Keep no copy elsewhere; cite
this file by path or URL.

⭐ **An agent can load this method as a skill.** This repository serves it as a Claude Code plugin,
`drivable-ui`, which condenses this guide and sends its reader here. Add the repository as a
marketplace once and install the plugin, from a shell or with `/plugin` in a session:

```bash
claude plugin marketplace add JanusMael/Bennewitz.Ninja.Inspections
claude plugin install drivable-ui@xamlquality
```

A marketplace added this way does not update on its own unless its auto-update is turned on under
`/plugin`. To bring a changed skill to the next session:

```bash
claude plugin marketplace update xamlquality
claude plugin update drivable-ui@xamlquality
```

---

## 1. The stance: fix the application, not the harness

**When the automation tree cannot answer a question honestly, the fix goes in the application —
not in the test script.** A clever read in a harness (a raw-tree walk, a regex over a composed name,
a pattern that happens to answer) is invisible to everyone but the next reader of that harness. An
automation peer is part of the product: every later harness gets it free.

**Everything an agent needs to drive a UI is part of the application**: a stable identity per
control, an honest name, patterns that do what they advertise, nothing present in the tree that is
not on screen. Treat each gap as a defect in the application, with a test, not as test plumbing.
Fill in what a screen reader would read as well: a control's `Name`, not only the `AutomationId` a
harness finds it by (rule 2). Nothing in this method tests screen-reader use.

**Why it is not a preference**: in the port every one of these gaps produced a *false result*
before it was closed — a number that looked like a defect in the application and was an artefact
of how it was read.

| Gap | The false result it produced |
|---|---|
| A list row's `Name` fell back to its data object's `ToString()`, `"{Number}: {Text}"` | A wrapped line read as 5 characters short — "the port strands the end of every long line". It was the `"270: "` prefix |
| The drawn text of a custom control reachable only in the RAW view | A control-view search matched nothing, **which reads exactly like the control not existing** |
| `ListBox` advertised `SelectionPattern`; `GetSelection()` returned nothing | "No row selected" while the row was visibly painted selected |
| `ListBox` advertised `ScrollPattern`; every value was 0 or -1 and `Scroll()` did nothing | Every scroll harness failed for a reason unrelated to scrolling |
| A collapsed pane stayed in the tree at full size | A harness reported a pane present that no user could see |

**From Avalonia 12, the same peers are published on Linux from the X11 backend, and, measured
under GNOME, a harness can drive them there.** `Avalonia.FreeDesktop.AtSpi` puts them on the
AT-SPI bus, one node per `AutomationPeer`, and an application built on `Avalonia.Desktop` carries
it through `Avalonia.X11`, which starts it with the application. nuget.org lists it from
12.0.0-preview2 and in no 11.x release. Measured on Avalonia 12.1.3 under GNOME Shell 50.1, run
headless with a virtual monitor, the application under Xwayland: from libatspi, a client finds
the peers by role and name, toggles a check box with `DoAction`, selects rows with `SelectChild`
and a combo's items with their `select` action, and opens a combo with its `expand or collapse`
action. `UsePlatformDetect()` chooses the X11 backend on Linux, under a Wayland session too, and
an application that chooses the Wayland backend, with `UseWayland()` or `UseWaylandWithFallback()`,
is not on the bus at all, so a harness runs it on X11
([gotchas](avalonia-gotchas/driving-on-linux.md#on-the-wayland-backend-an-application-is-not-on-the-at-spi-bus)). The
bridge departs from UI Automation where a harness written for Windows first is least likely to
look, and the [gotchas](avalonia-gotchas/driving-on-linux.md) list each departure
measured: a node that keeps the children it was first asked for, the scroll bars missing from a
list that had rows when it was first asked, `SelectChild` adding to a multiple selection,
`GetActions` naming actions by their localised names, and a frame that is always `active`.

---

## 2. Rules for the application

1. **Every control a test or a user needs to reach has an explicit `AutomationId`.** Do not rely on
   a framework deriving one from `x:Name`, and never find a control by its visible text.
   XamlQuality's `BNXQ1007` checks this for the controls it knows and the ones you name.
2. **Every control's `Name` is the value a person would read aloud**, set explicitly. Never let a
   peer fall back to a data object's `ToString()` — that is a debugging string nobody chose.
   XamlQuality's `BNXQ1009` checks this for the rows a list, a tab control or a tree generates from
   `ItemsSource`.
3. **A custom control gets a peer.** A bare `Control`/`TemplatedControl` subclass has no peer a
   control-view search can reach, so an `AutomationId` on it appears nowhere. Override
   `OnCreateAutomationPeer`; name the peer with what the control *shows*; put it beside the control.
   `internal` is fine — grant `InternalsVisibleTo` to the test projects from one shared file.
   XamlQuality's `BNXQ1006` checks this for every control your markup themes.
4. **Never advertise a pattern the peer does not honour.** Answering "not supported" is the truth;
   advertising `Selection` or `Scroll` and answering nothing is the defect. Honour it or withdraw it.
5. **An automation property must not be sourced from the thing it will be used to check.** Naming a
   row with its *visible character window* would make every wrap assertion compare the drawn text
   with itself — green for ever. Name it with the raw data; let the drawn text be a second, separate
   property.
6. **What is not on screen is not in the tree.** A collapsed pane, a shut drawer, a zero-width
   column: hide it (`IsVisible=false` / `Visibility.Collapsed`), do not merely shrink or clip it.
   Clipping stops the paint and changes neither the layout bounds nor the automation tree.
   XamlQuality's `BNXQ1008` checks this for a control in a `Grid` row or column of no size.
   **Custom-drawn is not a proxy for decorative.** Whether something is a control element depends
   on whether a person can act on it. In a control library the custom-drawn surfaces are often the
   interactive ones — that is why they were custom-drawn — and hiding them as decoration removes
   exactly what most needs driving.
7. **The application says what state the desktop left it in.** Publish session type, whether the
   window holds the foreground, and any test-mode placement on the main window's automation
   `HelpText` (the port's `ShellEnvironment`), updated on activation changes. A harness then reports
   *why* it could not decide instead of failing opaquely.
8. **State can be seeded without input.** If settings, saved searches, layouts or selections persist
   to files, a harness writes those files before launch and gets the application into any state
   without driving a single control. This was the cheapest instrument the port had.
9. **Test-mode behaviour is gated on environment variables a harness sets and restores**, so the
   application a person runs is untouched: an isolated settings folder (never the user's real one),
   and window placement that keeps harness windows out of the way (below).
10. **Only a modal dialog is a top-level element of its own.** Popups, menus and flyouts belong in the
    main window's tree, reachable from it. A popup drawn in a window of its own is not necessarily
    outside that tree: measured in Windows Sandbox at Avalonia 12.1.3, the items of a menu and of a
    context menu are under the main window's element, in the raw and the control view alike, while
    each submenu and context menu is drawn in a popup window of its own. (Avalonia's
    `OverlayPopups = true` draws popups inside the main window instead.)

---

## 3. Three instruments, three different questions

**Name which one you are reading before asserting.** Substituting one for another produced the only
wrong finding the port ever published.

| Instrument | Answers | Blind to |
|---|---|---|
| **Layout bounds** (`Visual.Bounds`, `ActualWidth`) — in a headless fixture | Where layout put a control, relative to its **parent** | Paint, clipping, visibility (**a hidden control keeps the bounds it was last arranged at**), and anything relative to the window unless you translate |
| **The automation peer's bounding rectangle** — in a runtime harness | What a harness perceives | Clipping: **a clipped control keeps its full rectangle** |
| **A capture** — `PrintWindow` with `PW_RENDERFULLCONTENT`, or headless rendering | What actually reached the pixels | Anything not drawn |

- A claim about **what is drawn** needs a capture. A property assertion is not a pixel: unwiring a
  border's brush leaves the property test green and only the pixel test goes red.
- A layout detector that compares each control with its **parent** cannot see a whole column pushed
  past the window's edge while every control sits neatly inside it. **A detector's frame of
  reference is part of its claim** — add a window-relative check for anything that must stay
  on screen.
- `PrintWindow` asks the window to draw itself, so capture works with the window behind others,
  parked at a screen edge, or partly off screen. That fact is what makes a shared desktop workable.

---

## 4. Five layers of verification, and which to reach for

| Layer | Needs | Use it for |
|---|---|---|
| **Headless fixtures** — the real views, real container, real rendering (Avalonia.Headless with Skia, `UseHeadlessDrawing = false`) | Nothing | Bindings, peers, layout at several sizes, pixels, key bindings (a headless keypress goes through the real input stack), view-model wiring. Fast; run on every change |
| **Runtime harnesses through UI Automation, no input** | A running app and a desktop | What only a real window says: real sizes, real OS, the real file system, the command line, multi-process behaviour. **Runs beside a working person** |
| **Runtime harnesses that need the foreground** | The window holding focus | Light-dismissing controls (combo boxes, menus, overlay drawers) and activation-dependent behaviour; an Avalonia menu, which offers no pattern that opens it, needs real input as well. **Needs an undisturbed machine** |
| **Runtime harnesses that send real input** | An isolated session (Windows Sandbox, Xvfb, a nested compositor) | Keyboard and mouse paths that genuinely need a keystroke. Keep this set small |
| **Attended runs that send real input on the person's own desktop** | The person's go, at the machine, and the window unobstructed and focused, checked before every event | An application whose peers offer no pattern for the path, where no isolated session is to hand. Refuse to run when the check fails, and guard every event as section 5 says |

**An attended run is never part of an unattended sweep**, and its summary names the person who watched
it.

**Ask the machine which of these it can run.**
[`Probe-UiTestEnvironment.ps1`](ai-drivable-ui/Probe-UiTestEnvironment.ps1) prints the session, the
display server and the scaling, then which approaches the machine supports. The same host can be a
console session one hour and a Remote Desktop session the next, with different answers.

**Windows Sandbox, for the few harnesses that must send real input**, has its own account, from the
host takedowns to the GPU setting suspected of them, which is spelled `<vGPU>` and must be checked in
the guest, not in the configuration:
[SandboxHarnessJournal.md](ai-drivable-ui/SandboxHarnessJournal.md).

**Prefer the first two, and count the rest by what each harness DOES, not by which helper it calls.**
The port's Avalonia set is 29 harnesses; none sends input and two need the foreground. The count
was wrong for weeks when it was taken by grepping for a tool's name.

**Drive through patterns, not input**: `InvokePattern` (buttons), `TogglePattern`,
`SelectionItemPattern.Select()`, `ValuePattern`, `ExpandCollapsePattern`, `WindowPattern`
(minimise, restore, close), `RangeValuePattern.SetValue` on a scrollbar, which before Avalonia 12.1.5 moves the
view and then [never follows it again](avalonia-gotchas/automation-patterns.md#setting-a-scrollbar-through-automation-leaves-it-behind-its-scrollviewer-for-good):
read the rows after it. None needs the foreground, none touches the user's keyboard or mouse.
**Check what a pattern actually returns before building on it** — see rule 4.

**Survey every pattern the running application advertises before deciding what is assertable**, on
every element, not only on those a filter picked. Measured in Windows Sandbox at Avalonia 12.1.3 with
the Fluent theme: a `ListBox` advertises `Scroll` and answers nothing, while two parts of its template
answer for it, as the
[gotchas](avalonia-gotchas/automation-patterns.md#a-listbox-advertises-scrollpattern-but-its-scroll-provider-never-resolves--unfixed-as-of-1213)
say: its `ScrollViewer`'s `Scroll`, in the raw view only, and its `PART_VerticalScrollBar`'s
`RangeValue`, in the control view, which read 0 of 0 to 7860 at the top of a 200-row list. A
`MenuItem` offers no `Invoke`, no `ExpandCollapse` and, when checkable, no `Toggle`
([gotchas](avalonia-gotchas/automation-patterns.md#a-menuitem-offers-ui-automation-no-way-to-open-or-run-it-and-on-windows-a-checkable-one-no-toggle-either)).
Every element Avalonia publishes advertises `ScrollItem`, though the title bar's, which are Windows'
own, do not, so a pattern's presence alone says nothing. A template part's name belongs to the
framework and can change with it: name each part a harness relies on in one place, so that an upgrade
renaming it fails there.

**The foreground is a second gate, separate from input.** A combo box will not open its dropdown for
a background window even when driven purely through automation. A window an agent's shell starts
takes the foreground only while the session is unlocked and nobody is typing or clicking: the person
can stay at the desk with their hands off, and a locked session leaves it with LockApp. **Hand
foreground-needing harnesses to the person as a command to run** rather than folding them into an
unattended sweep, and make them report INCONCLUSIVE, naming the foreground state, when they cannot
decide.

**To reach "the window was active and then was not" without input**, minimise it through
`WindowPattern` — that deactivates a window that really was active. A second, parked launch is not
the same state: it was never activated.

---

## 5. Writing a harness

**Skeleton, in order:**

1. **Isolate.** Point the application at a fresh settings folder through an environment variable;
   verify on exit that the user's real settings folder is unchanged (the port compares a manifest
   of it taken on entry), and fail the run over any other verdict if it is not. Refuse to start if the application is already running.
2. **Seed state from files** (rule 8), then start the application with its arguments.
3. **Find the window by process id**, and scope every search to it. `RootElement` is the whole
   desktop: an unscoped search for a control named `Close` found and invoked **a button in another
   application**. When a popup must be found from the root, AND in the process id. (PowerShell:
   never name the variable `$pid` — that is the harness's own process.)
   Never search `RootElement` with `TreeScope.Descendants`: it visits every application on the
   desktop, so a harness's time measures what else is open. One first search took 17 s, and one
   harness ran 94 s on a quiet desktop and 406 s on a busy one, with the same code.
4. **Scope to the container that owns the part.** Template part names (`PART_VerticalScrollBar`) are
   shared by every scroll viewer in the window; take the one inside the list you mean, never the
   first in the window.
5. **Poll with a deadline, never sleep once.** The predicate must still hold, and the last observed
   value is what gets asserted — this does not weaken the check, and a fixed sleep is the flake.
   **Wait for the effect, not for the tree to go quiet**: poll for the element or the file the action is
   meant to produce, about every 200 ms, under a deadline that throws. A harness that waited before every
   action for the window's descendant count to hold over three samples 700 ms apart walked the whole tree
   each time; keep a stability check only before a dump of content that loads in the background.
6. **Assert preconditions as INCONCLUSIVE, claims as FAIL.** "The file never opened" is not "the
   feature is broken". Three verdicts with three exit codes: PASS 0, FAIL 1, INCONCLUSIVE 2. **A run
   that stops early is not a pass**: set a flag as the run's last statement and lead the summary with
   DID NOT FINISH while it is unset, and count a reading never taken as INCONCLUSIVE.
7. **Guard every negative.** "No bell appeared" is also what a view that never read the new line
   reports — prove the line arrived before "nothing happened" means anything. **A test of a guard
   included**: a harness moved a window over its target, assumed the move had landed, clicked, and
   read the click being allowed as a hole in the guard, without having shown the obstruction was at
   that pixel. Measure the condition the guard is for before reading its answer, here the obstruction
   topmost at the click point by `WindowFromPoint`, and report a run whose premise failed as
   INCONCLUSIVE, never FAIL. Pair a refusal with the same click allowed once the obstruction is gone:
   a guard that refuses everything refuses the case under test too.
8. **Give every claim a control arm.** A second launch that differs in exactly one thing (the option
   off, the file not empty) and must come out differently. A harness whose control also fails is
   measuring itself — or, occasionally, a shared path in the application; check which.
9. **Assert after the SECOND value.** A binding or an invalidation proved on first paint proves
   nothing about a change. Re-point, re-set, append — then assert.
10. **Re-find after anything that can remove an element.** A stale automation element answers from
    cache with its last rectangle instead of throwing; assert absence as `FindFirst` returning null.
11. **Assert in device-independent pixels, and print the display metrics, the DPI awareness and the
    session type at the top of every transcript.** A figure that looks doubled or halved is a DPI
    story. Or make the claim a ratio that cancels the scale. **Every process that reads a rectangle,
    a one-off script beside the driver too**: one written beside a per-monitor aware driver was
    itself unaware, and on a Windows console at 200% its `GetWindowRect` read a 2200 × 1440 window as
    1113 × 756, which it fed back to `SetWindowPos`. So put the check in the driver's own refusals, not only in prose. ⚠
    Another, launched the same way in the same session, printed that it was not per-monitor aware,
    its `SetProcessDpiAwarenessContext` having been refused, and read physical coordinates all the
    same; what differed was not established.
12. **Count pixels by structure, not by colour alone.** ClearType fringing makes a raw coloured-pixel
    count meaningless; count scanlines at least 60% filled, or compare two regions of the same row,
    and make any blankness guard sample the same pixels the assertion reads.
13. **Read many elements through a `CacheRequest`.** Reading `.Current` on each list row makes two
    cross-process calls per row, each waiting on the application's UI thread; cache `Name` and
    `BoundingRectangle` and fetch them in one call. One harness went from 250 s to 166 s, with
    identical readings.
    Make it one `FindAll` under the cache request, its `AutomationElementMode` `Full` so a row's patterns
    can still be invoked, and read `.Cached` and `GetCachedPropertyValue` after it. ⚠ **Read a pattern's
    cached property only where its `Is…PatternAvailable` property is true.** Without the pattern,
    `GetCachedPropertyValue(ValuePattern.ValueProperty)` returned the property's default, an empty string,
    which reads as a real empty value; only the overload taking `ignoreDefaultValue: true` returned
    `AutomationElement.NotSupported`. Measured on Windows 11 on .NET 10.0.15 and 11.0.0.
14. **One process for the run.** Starting `pwsh -File` for each action loads pwsh and the UI Automation
    assemblies again every time; write the run as one long-lived script with its steps as functions. With
    rule 13's cached walk and rule 5's wait for the effect, one Avalonia application's dump of a 165-row
    page went from 9.1 s to 3.1 s, start-up included, and a scope switch with eight page dumps and two tabs
    from several minutes to 38 s, the same rows read. Measured on Windows 11 from pwsh 7.7.0, not
    reproduced here. [`UiaHarness.ps1`](ai-drivable-ui/UiaHarness.ps1) is the shape: dot-source it once and
    build the steps on its `Get-HarnessWindow`, `Get-Rows`, `Wait-Row` and `Save-Dump`.

**A harness that sends real input guards every event**, because Windows delivers it to whatever is
on top or in focus, in whatever application. Each of these was measured in Windows Sandbox at
Avalonia 12.1.3, with the Fluent theme, from a driver that is per-monitor DPI aware:

- **A click goes to the window on top at that pixel.** A click sent over another application's
  window reached that application, and the target logged nothing, while `SendInput` reported every
  event sent. Before clicking, take `WindowFromPoint` at the point, then `GetAncestor(…, GA_ROOT)`,
  and refuse, naming what is in the way, unless it is the element's own window: its nearest ancestor
  with a window handle, walked in the raw view. For a menu item that is the popup it is drawn in, not
  the main window it was found under; by Avalonia's source the popup's own element is no control
  element, so a walk in the control view passes it. Against something covering the element inside
  its own window, check too that UI Automation's element at the point is the element itself, as it
  was for every menu item measured.
- **A key goes to whatever holds focus.** Send one only while the target holds the foreground, and
  check `GetForegroundWindow` after asking for it: `SetForegroundWindow` was refused to a process
  that held no foreground and had sent no input, and granted to one that had just sent some.
- **Holding the foreground is not having anything focused in it.** In a window nobody had touched,
  keys reached the window's own key bindings and not the view's; after one click on the view, its
  bindings ran too.
- **An open menu lasts only while its window holds the foreground.** When another application took
  the foreground, by a call or by a click, the window was deactivated and its menu closed at once, so
  raising the window back found the menu closed. A window that held the foreground kept its menu open
  through `BringWindowToTop`, `SetForegroundWindow`, `SetWindowPos(HWND_TOP)`, and `AttachThreadInput`
  followed by both, whether a click or its access key had opened it, and a click on its own title bar
  closed it. Open a menu once its window holds the foreground, and click the item without raising or
  clicking the window in between. A window behind another needs no raise first: a click on its menu
  header, where the guard above found the header uncovered, activated the window and opened the menu
  in one click.
- **A gesture's success is not its effect.** A drag that `SendInput` reported fully sent moved nothing
  when it began on a button in a splitter's column, and widened the pane by 150 px from the column's empty
  part. Assert the state the gesture should change, such as a pane's `BoundingRectangle`, never that
  the input was sent.
- **Moving the pointer is input too.** Synthetic motion raised a tooltip, from `SetCursorPos` alone.

**Driving a real desktop from SSH.** Each of these was measured on a real Windows desktop at 200% from a driver that is per-monitor aware V2 and
injects with `SendInput`, started over Windows OpenSSH: Windows 10.0.26300, one 2560 × 1600 panel, pwsh
7.6.9, .NET 10.0.14 and Avalonia 12.1.2, not reproduced here.

- **A scheduled task can run a driven pass in the console session.** Give it a principal with
  `-LogonType Interactive`, which stores no password, on a laptop `-AllowStartIfOnBatteries` too, and
  unregister it in a `finally`. The script ran in the console session, `Process.SessionId` matching
  `query user`, `GetDpiForMonitor` read 192, a full pass of clicks, drags, keys and tooltips exited 0,
  and `LastTaskResult` carried the script's exit code. Take the account from
  `[Security.Principal.WindowsIdentity]::GetCurrent().Name`: `$env:USERDOMAIN\$env:USERNAME` failed in
  the SSH session with "No mapping between account names and security IDs was done". ⚠
  `-WindowStyle Hidden` did not hide the task's console, why was not established: it was read visible
  at 2372 × 1236, and once it held the foreground, so a task shows on the screen of whoever is at the
  machine. `query user` over SSH is a read that cannot be seen there.
- **`AppliedDPI` lags Settings, so it cannot say what scale a run is at.**
  `HKCU\Control Panel\Desktop\WindowMetrics\AppliedDPI` read `0x90`, 150%, with the panel at 200% and
  `GetDpiForMonitor` inside the session reading 192 at the same time, and read `0xC0` only after a restart, which fits
  its being written at sign-in. The per-monitor `DpiValue` did move at once, from -2 to 0, but it is
  relative to the panel's recommended scale, so it names no percentage. What held is `RenderScaling` as
  the application reports it, which that pass went on to assert, or `GetDpiForMonitor` from inside the
  session, which an SSH session is not in, so it cannot make that reading.
- **The foreground lock can be effectively permanent, which matters to anything a task starts.**
  `SPI_GETFOREGROUNDLOCKTIMEOUT` read 2,147,484 s on that machine, about 25 days, with 1,754 s of idle already past. So
  the lock does not lapse, and an application a task starts should not expect the foreground. A window
  over the application then refuses every click, if the driver checks what is under the pixel: a
  full-screen window held the foreground from the first click on, every click and key was refused, and
  nothing reached it. That run had called `Shell.Application.MinimizeAll` first, and what brought that
  window back was not established. After a restart, with nothing else open, the same steps passed, and
  the first injected click on an uncovered window is what activated it. Two small readings helped:
  `GetLastInputInfo` inside the session says whether anyone is at the machine, and a minimised window can keep the foreground:
  Settings held it, 237 × 39 at -32000, -32000.

**Keep harness windows out of the person's way**: when a harness environment variable is set, the
application parks its window against a screen edge and sends it to the bottom of the Z-order once it
has a handle (`SetWindowPos(HWND_BOTTOM, NOMOVE|NOSIZE|NOACTIVATE)`), for **every** window it opens,
through one helper. Windows clamps a top-level window back on screen, so "off screen" is not
available; parking plus Z-order is. Leave an opt-out for harnesses that need the foreground.

**Or give the application a desktop of its own, where nothing reaches the person's screen.** On Windows,
`CreateDesktopW(name, NULL, NULL, 0, GENERIC_ALL, NULL)` makes a second desktop in the process's own window
station. Start the application with `STARTUPINFOW.lpDesktop` set to that name, and call `CloseDesktop` once it
has ended. Its windows and dialogs are created and work, its child processes inherit the desktop, and since
nothing switches to it, nothing shows and nothing can be clicked by accident. Measured with a Qt 6
application, IDA Pro 9.3, on Windows 11, not reproduced here:

- **Drive it from inside, never by input.** The hidden desktop is never the input desktop, so no real mouse
  or keyboard event reaches it, and nothing in it is active: `QApplication.activeWindow()` was null. Timers
  inside the process answered its modal dialogs, a form and a yes/no, and pasted into a dock window, by
  setting values and calling `click()`. The same runs on the person's desktop had shown them every window.
- ⚠ **A native dialog blocks invisibly.** Windows' own file-open dialog, which the toolkit's code cannot
  answer, held the run with nothing on any screen. Bound every run: wait with a timeout, then
  `TerminateProcess`. A 90-second bound is what ended the probe of exactly this.
- **Every language makes the same calls.** Python's `subprocess.STARTUPINFO` has no `lpDesktop`, so it takes
  `ctypes`; C# and PowerShell reach the same functions through P/Invoke. An environment passed to
  `CreateProcessW` is a Unicode block, flagged `CREATE_UNICODE_ENVIRONMENT`, sorted by name ignoring case.

Measured with an Avalonia application on Windows 11, driven from pwsh 7.7.0 on .NET 11.0.0, not reproduced here:

- **A UI Automation driver works there when it runs on that desktop too.** With the application and the
  driver both started on it, patterns answered with nothing in the foreground, a `ComboBox`'s `Expand` and
  its item's `Select` included. The run was about 3.5 times slower than on the person's desktop: eight page
  dumps took 104 s there and 26 to 30 s on the visible one. The single-process cached flow of rule 14 kept
  its lead there, about 20 s a dump against 39 s for one process per action.
- ⚠ **The launcher holds the desktop until the application has attached to it.** One that exited straight
  after `CreateProcess`, holding the desktop's only handle, left the application dying in initialisation
  with no log line and no event-log entry. Waiting for the application's first log line fixed it.
- **A Windows file dialog can be answered by window messages, with no focus.** In the Vista-style Save and
  Open dialogs the file-name box is an `Edit` whose parent is a `ComboBox`, under `DUIViewWndClassName`,
  `DirectUIHWND` and `FloatNotifySink`, so `GetDlgItem(0x47C)` finds nothing. Find it with
  `EnumChildWindows`, set the path with `WM_SETTEXT`, read it back with `WM_GETTEXT`, then
  `PostMessage(dialog, WM_COMMAND, IDOK)`. That completed Save and Open dialogs on the person's desktop
  and on a hidden one; UI Automation sees such a dialog as bare panes (section 8).
- **Over a single-screen RDP session the person's screen is the only screen**, so a harness window launched
  the ordinary way appears on it and takes focus. A desktop of its own keeps it off that screen.

**On Linux, give each harness an X display of its own.** Start an X server that shows on no screen, TigerVNC's `Xvnc`
among them, then a small window manager on it, then the application with `DISPLAY` set to it. The window under test then
holds the foreground of its own display, so a light-dismiss menu, a drop-down and an activation test work with nobody at
the machine, and nothing appears on the person's screen. Measured with an Avalonia 12.1.3 application and a driver that
finds controls over AT-SPI, on a Debian 13 derivative under GNOME on Wayland, with TigerVNC 1.15.0 and openbox 3.6.1, not
reproduced here: all 31 harnesses passed unchanged, where 28 could run beside somebody working. One after another they
took 15.9 minutes, against 15.6 on the desktop; three at a time, 5.6 minutes with no harness slower. Three at a time on
the desktop itself took the person's focus and gave one false failure.

[`offscreen-run.sh`](ai-drivable-ui/offscreen-run.sh) is that setup: `offscreen-run.sh -- <command>` runs one command on
such a display, with a D-Bus session of its own, and ends both with it. It sees to the traps below but the run's id, which
is the harness's to give, with `--env`, and the picture comparison. `--help` lists its options, its exit codes and the packages it needs. It
was run on that one machine alone: no other distribution, and no machine without a desktop session, such as a CI runner.
The copy here differs from the one that was run only in a comment and two messages, and has not been run itself.

- **Start a window manager too.** With none, a harness that looks for a window finds none at all. openbox was ready in
  0.1 s.
- ⚠ **Give `Xvnc` a socket if you take its port away.** With `-rfbport -1` alone it refuses to start, "No path or port
  configured for incoming connections"; `-rfbunixpath` gives it one.
- ⚠ **Set `WAYLAND_DISPLAY` to nothing; leaving it out is not enough.** With the variable absent, libwayland looks for
  `wayland-0` in `XDG_RUNTIME_DIR` and finds the person's desktop. GTK 3 and GTK 4 programs both did.
- ⚠ **Keep the display's cookie off the command line.** `xauth add :N . <cookie>` shows it to every user in the process
  list, 20 times of 20. Give it on standard input, `xauth -f <file> source -`, and none saw it.
- **Let the kernel clean up.** `setpriv --pdeathsig TERM` ends the server when its launcher is killed outright, and an
  Avalonia application ends with its display, so nothing needs a record of what to stop. `setpriv` does not notice a parent
  that is already gone, about 1 start in 80 when killed at random moments of the start, so have the shell compare its
  parent's process id first.
- ⛔ **Give each run an id that the application inherits, and end only what holds it.** Two sweeps at once ended each
  other's applications, because the whole test was "a harness started it". A name or a path does not tell them apart
  either: the person's own copy may be the same file.
- **It is a second window manager as well as a second display.** The first maximise there found a defect no run on the
  desktop had shown, the one the [gotchas](avalonia-gotchas/window-state.md#windowstate-changes-after-a-windows-bounds-on-win32-and-can-change-before-them-on-x11-so-the-last-bounds-seen-while-normal-saves-the-maximised-ones) list under `WindowState`.
- **Move the pointer into a corner before the program starts**, `xdotool mousemove 0 <height - 1>`. On a new `Xvnc`
  display it stands in the middle of the screen, at 960,600 of 1920 × 1200, so a window that opened there had one row
  drawn in its pointer-over style. No harness failed for it: a picture compared with the desktop's showed it, and with
  the pointer moved the difference was gone.
- ⚠ **Compare a picture with one from the same kind of display, or allow a tolerance.** Of one build showing the same
  content, three cropped views of a log drawn on `Xvnc` without a GPU and on GNOME with one differed in 6 to 15 percent of
  their pixels, nearly all at the edges of text and icons and by 5 levels of 255 or fewer. The largest difference was 20
  levels, in one pixel at the corner of each highlighted word. The renderer was not separated from whatever else differs
  between the two.
- **Give the run a D-Bus session that can start the accessibility service and nothing else.** On a
  session that could start every service, the application's start alone brought up services that mounted two folders the
  run could not remove. With the one service, a file dialog asked for 16 to 20 changes to the desktop's stored settings,
  nothing was there to make them, and the toolkit drew the dialog itself, on the display.
- ⚠ **Start that session with `setsid`.** A closed terminal's SIGHUP ended the accessibility service's parent and not the
  service's own bus, which then stayed. Away from the run's process group neither hears the signal, and both end when the
  run ends the session.
- ⚠ **Read what was asked of it with two things in mind.** `dbus-send` sends a signal unless it is given
  `--type=method_call`. And `dbus-monitor` shows a service asked for by name alone as `StartServiceByName` on the bus
  itself, with the name in the argument, so a search by destination misses it.
- **What it leaves out is the GPU and the desktop's own window manager.** Run the set on the real desktop once in each
  plan, with somebody's leave.

**Real mouse and keyboard input belongs on such a display, where nobody is working.** Measured with the same application
and display, through `xdotool` and the X server's test input, not reproduced here: a key took 18 ms and a click 106 ms.
Three of that application's 34 harnesses send input, and the rest still work through the accessibility tree; all 34 pass
three at a time, in 6.0 minutes.

- **Aim at a control found in the tree at that moment, at its middle, never at a position.** Refuse a target that is not
  shown exactly once, or whose middle is outside the window.
- ⛔ **Refuse the person's desktop in the function that sends, not only in the script that calls it, and do not take a
  variable's word for it.** A setting that says "off screen" can be made by hand. The launcher gives the display's own name
  a second time, as `OFFSCREEN_DISPLAY`, and the sender compares it with `DISPLAY`.
- **Show that input arrives before saying what it did.** A parked window opens without the focus, so the click that gives
  it the focus is the proof. Without one, "nothing happened" has two meanings.
- **Start each act from something else, and check that it did.** A drag harness clicked elsewhere before each drag and did
  not check the click. A build deaf to every press after its first drag passed eight drags, on the selection the first had
  left.
- **The tree shows only the rows on the page, so it cannot say that nothing else is selected.** A build in which a plain
  click kept a row selected off the page passed. What Ctrl+C copies shows it.
- **Send a key only while a window of the application holds the focus, and count its own dialogs**: under a file dialog the
  active window is another window of the same process.
- **Keep a list of the controls that open something outside the application, and refuse them** unless the test is about
  that. Derive the list from the source by the commands, not by how a view writes the binding: a first search missed five
  ways of writing one. Refuse a key by the key and not by its spelling, since `ctrl+o` has several.
- **Wait for the answer, read until it is right and then once more**, so that a state only passed through is not taken. A
  reading that throws is no answer yet: rows being removed vanish between being listed and being asked about.
- ⚠ **Type printable ASCII only.** A character the keyboard layout lacks, an e with an acute accent, was lost in 2 of 4
  rounds on a busy machine. The loss is measured. The cause, `xdotool` giving it a spare key for the moment, is a reading
  and not proved.
- ⚠ **Never pipe into `xclip` from PowerShell**: it leaves a child holding the pipe, and the call does not return. Start it
  with a `ProcessStartInfo`.

Reach for a display of its own only where the application cannot run headless. The toolkit's own offscreen platform comes
first, Avalonia.Headless or Qt's `QT_QPA_PLATFORM=offscreen`, and on Linux a display of its own, as above, or the
offscreen platform does this job.
The port's helper, [`HarnessWindowPlacement.cs`](ai-drivable-ui/HarnessWindowPlacement.cs), does all
of this and the paragraph below.

**And make the parked window impossible to activate: add `WS_EX_NOACTIVATE`.** Opening without
activation (`ShowActivated = false`) only stops the window activating itself. When the person's own
window closes or minimises and nothing of theirs sits above the harness window, Windows hands
activation to the next window down the Z-order, and in the port a harness window took keyboard
focus that way now and then, with nothing asking for it. `WS_EX_NOACTIVATE` in the extended style
(`SetWindowLongPtr(GWL_EXSTYLE, …)`) is the flag Windows skips when it chooses, and it also stops a
click from activating the window. Harnesses that drive through automation patterns never need
activation, so set it on every parked window the application owns, never on one opened under the
foreground opt-out. **A modal dialog is the one case it cannot cover**: `ShowDialog` activates its
window whatever it is asked, so a harness that opens one takes focus once per dialog.

**Never maximise a parked window.** A maximised window fills the screen, so the parked position no
longer applies, and it takes the foreground whatever `ShowActivated` says. Avalonia's Windows backend
shows a normal window without activating it when asked (`SW_SHOWNOACTIVATE`), but a maximised one
with `SW_MAXIMIZE` either way, which the `ShowWindow` documentation says activates the window; and
setting `WindowState` to `Maximized` on a window already shown asks for activation outright. Both
are read in Avalonia's source at 12.1.3. Parking comes too late to help: it runs on `Opened`, after
the show. In the port, on Windows 11, a window restored from a layout saved maximised came up full
screen in front of the person's work every time, and so did a harness that maximised the window
through `WindowPattern.SetWindowVisualState`. So while the window is parked, hold it normal, publish
the state it would have taken on its automation `HelpText`, as rule 7 publishes placement (the port
writes `restored=Maximized`), and have the harness assert that. Run a step that maximises the window
only when someone is there to see it.

**Resize without taking focus**: `SetWindowPos(..., SWP_NOMOVE | SWP_NOZORDER | SWP_NOACTIVATE)`.

---

## 6. No check is believed until it has been seen to fail

**Break the code under a new test on purpose, see the test go red, then restore.** In the port this
refuted a claimed guard several times — a fixture that "would have caught" a bug it could not reach,
a colour assertion satisfied by a failed capture, a flag test that passed against the old code
because the old code happened to share its outcome.

- **Rebuild on both legs** of the break/restore cycle. An incremental build can leave the restore
  stale and green — or the break stale, which reads as "this assertion does not discriminate" and
  gets a real assertion deleted.
- **Restore by the inverse edit, never by `git checkout --`** while the file holds other uncommitted
  work — it reverts everything, silently.
- **A mutation harness is code: an edit that matches nothing must fail, or a no-op mutation reads as
  a surviving one.**
- **To prove a runtime harness discriminates**, build the base commit in a detached worktree and
  point the harness at that executable. A harness that has only ever passed has not been shown to
  test anything.
- ⛔ **A break can do real harm, so put a decoy behind what it removes.** A copy of the launcher with its stand-in for
  `x-www-browser` taken out started the machine's real browser, off screen but with the person's home, and left a new profile
  there.
- **Know which branch of the check failed.** A harness that failed only through its "not inside the
  window" branch has still not shown that its ink branch can fail.
- **A test that passes either way says so in its own comment** — the whole-row viewport sizes that
  pass before and after a rounding fix are there as controls, and are labelled as such.
- **When a probe clears a suspect, start it from where the failing run started.** A rounding bug was
  once "ruled out" by evaluating the arithmetic from the top of the file; the failing harness began
  tailing at the bottom, where the two roundings differ.

**A mechanism no fixture can drive is a mechanism nobody is watching.** A headless `DispatcherTimer`
never fires — not under `RunJobs`, not under a real main loop — so the scheduler branch built on it
had no test, and it was broken in the running application. Replacing it with a thread-pool timer
that *posts* to the dispatcher made it testable (and needed the timer rooted until it fires, or it
can be collected first).

---

## 7. Running them, and the person at the machine

- **A sweep runner runs every harness as a set**, with a per-harness timeout, stray-process cleanup
  before and after each, output redirected to one file per harness, a summary CSV, and **an exit
  code equal to the number that were not PASS**. Nothing else will tell you which change broke which
  harness.
- **Serial by default.** Run harnesses in parallel only once a parallel sweep's verdicts have matched
  a serial sweep's. A harness that finds its window by its own process id is safe beside another by
  inspection, which is not the same as reliable under load.
- **A harness the sweep leaves out is a row, not a footnote.** When a background sweep skips the ones
  that need the foreground, list them in the summary as not run and not counted, so a sweep that
  skipped two does not read as complete.
- **Never pipe a harness or a sweep through `tail`/`head`.** The shell reports the last element of a
  pipeline, so a sweep with three failures reported exit 0.
- **Name the known non-green in the runner or the project's rules**, with the reason each is
  non-green by construction, so a new red is noticed rather than excused.
- **Host time belongs to the person.** Ask before running, and ask for **one bucket** — what each
  run answers, how long, the total — rather than a run at a time. One approval does not authorise
  the next run.
- **Measure the rate before attributing anything intermittent.** At one freeze in thirteen runs, six
  clean runs are what you would expect whether or not a change helped.
- **Re-probe the environment rather than remember it.** Console or remote session, display server,
  scaling — the same machine changed all three between one hour and the next.
- **The long account is
  [SharedDesktopHarnessJournal.md](ai-drivable-ui/SharedDesktopHarnessJournal.md)**: choosing an
  approach from the environment, the foreground gate, parking a window, and the DPI traps, each
  measured.

---

## 8. Traps, each of which cost a false result

| Trap | What to do |
|---|---|
| A search rooted at the desktop found another application's `Close` button | Scope by process id, always |
| A popup is a top-level element of its own; a search from the main window finds none of it | Keep popups in the window's tree, or search from the root AND the process id. Avalonia's menus, measured on Windows, are under the main window's element although each submenu and context menu is drawn in a window of its own (rule 10) |
| A stale element returns its last rectangle | Re-find; assert absence as null |
| An element hidden with `IsVisible=false` is absent from the tree, in the raw view too | Make the harness's "not found" say so: it looks exactly like an element that does not exist |
| A clipped element keeps its full automation rectangle | Hide rather than clip; claims about drawing use a capture |
| A peer advertises a pattern and answers nothing | Check what it returns; withdraw or honour it in the application |
| A row's `Name` is its data object's `ToString()` | Set the name explicitly |
| A bare custom control is absent from the control view | Give it a peer |
| A virtualised list reads selection only on realised rows; opening a pane scrolls a tail-anchored list | Select after the viewport settles |
| A parent-relative layout detector cannot see a column pushed off the window | Add a window-relative assertion for anything that must stay on screen |
| A Grid never shrinks an `Auto` column | Give the must-stay controls an outer `*,Auto` of their own |
| A shut overlay pane closed by light-dismiss never reached a one-way binding | Two-way binding for anything the control can change itself |
| A fixed sleep before an assertion | Poll with a deadline |
| A figure halved or doubled between runs | DPI; assert in DIPs; print the metrics |
| Counting coloured pixels | Count filled scanlines, or compare regions of one row |
| A headless timer never fires | Build on something a fixture can drive |
| A harness left red right after your change | Rebuild the base, run both arms at the same commit, several times, before attributing it |
| A Windows file dialog reads as bare panes to the managed UI Automation client: its file-name box and its button offer no Value or Invoke pattern | Answer it by window messages (section 5, a desktop of its own), or seed the state it would have chosen (rule 8) |
| `ClientSettings.RegisterClientSideProviderAssembly` throws "Cannot find type 'UIAutomationClientSideProviders.UIAutomationClientSideProviders'": the assembly spells its namespace `UIAutomationClientsideProviders` | Pass its `ClientSideProviderDescriptionTable` to `RegisterClientSideProviders` instead, from C#: measured on .NET 10.0.15 and 11.0.0, the call succeeds from C# and throws `NullReferenceException` in `ProxyManager.LoadDefaultProxies` from pwsh 7.7.0. Whether the dialog's parts then offer their patterns is not measured |
| A cached pattern property of an element without that pattern reads as an empty string | Read it only where `Is…PatternAvailable` is true (rule 13) |
| A launcher exited right after starting the application on a desktop of its own, and the application died with no log | Hold the desktop until the application's first log line (section 5) |
| A program started on a display of its own opened on the person's desktop, `WAYLAND_DISPLAY` having been left out of its environment | Set `WAYLAND_DISPLAY` empty (section 5) |
| Two sweeps at once ended each other's applications | End only what carries the run's own id (section 5) |
| Under Xwayland, a window that a Wayland window covered took up to 5.2 s to draw what had changed, against 0.57 s uncovered | Poll with a deadline well past that, or have the application draw itself ([gotchas](avalonia-gotchas/driving-on-linux.md#under-x11-a-grab-cannot-say-whether-an-action-took)) |
| `_NET_CLIENT_LIST_STACKING` showed nothing over a window that a Wayland window covered, and `_NET_WORKAREA` is one rectangle over every monitor | Use a display of its own; read a monitor's work area from `_GTK_WORKAREAS_D0` ([gotchas](avalonia-gotchas/driving-on-linux.md#the-x11-window-lists-leave-out-wayland-windows-and-_net_workarea-is-one-rectangle-over-every-monitor)) |

---

## 9. Adopting this in a new project

1. **Decide the automation surface is product.** Write the rules in section 2 into the project's
   agent instructions, and keep a record of every automation gap closed with what it cost.
2. **Add the three hooks**: an environment variable for an isolated settings folder, one for harness
   window placement, and the environment report on the main window's `HelpText`.
3. **Make state seedable from files** wherever the application already persists it.
4. **Stand up headless fixtures over the real views** — the real container, real rendering — and a
   parent-relative overflow detector plus window-relative checks, run at several window sizes.
5. **Write the harness helper** (isolation, process-scoped search, three verdicts, display metrics)
   and the sweep runner **before** the second harness, starting from
   [`UiaHarness.ps1`](ai-drivable-ui/UiaHarness.ps1), in one long-lived process per run (section 5, rule 14).
6. **Classify every harness** into no-input, foreground, or real-input, and route each to the
   machine state it needs.
7. **For every new check: break it, see it fail, restore, rebuild.** For every new runtime harness:
   run it once against the base commit.
