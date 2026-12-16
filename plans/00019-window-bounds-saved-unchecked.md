# 00019 — BNCQ3007, a window's bounds saved with nothing checking them

> Status: **approved 2026-12-16**. Supersedes nothing.

**In short.** Many Avalonia applications that remember where their window was save the wrong bounds on Windows: the size
of the screen after a maximise, or a position off every screen after a minimise. The rule warns where they do. It was
measured before this plan was put up for approval: on Windows the mistake happens as described, and of 50 places in
public applications that a stand-in for the rule reported, 43 save the wrong bounds.

## The mistake

An application that remembers where its window was has to leave out the bounds of a maximised window, and Avalonia
keeps no normal bounds to ask for. The obvious way is to record the position and size whenever `WindowState` is
`Normal`, and it is wrong on Win32: there a maximise changes the position and the size first and the state last, so the
maximised bounds are recorded while the state still reads `Normal`. `docs/avalonia-gotchas.md` has the entry, on
`WindowState` changing after a window's bounds.

A rule that looks for that state test was proposed and dropped on 2026-12-16: code that is right has the test too. The
developer asked the same day for a rule that catches the intent without that trap, chose to plan this one, and then
chose to have it measured before approving it.

Two applications of this family have the mistake, and one of them has since been mended, so there are four shapes to
tell apart. The port's are from its own session, measured by a test that drives the running application and reads the
file it saved; ClaudeForge's was read here at `ceb2fb12`, and not run.

| Shape | What it does | Result | The rule must |
|---|---|---|---|
| **A**, the port's first | A move or a resize calls a method that returns early unless the state is `Normal`, then assigns the bounds to a field | Wrong on Win32: saved 5136 x 1408 for a window of 820 x 560 | Report it |
| **B**, the port's second | The same, handing the bounds to a history that drops the last records when the state leaves `Normal` | Right on Win32, wrong on X11, 3 runs of 3 | Report it |
| **ClaudeForge's** | A move or a resize starts a timer, whose `Tick` hands the bounds to its view model. No state test anywhere | Expected wrong wherever a window is maximised | Report it |
| **The port's fixed code** | The same handlers; the bounds go on with the state and the screen's working area, which decides | In use since 2026-12-15, with no fault reported | Stay silent |

A's and B's class also reads the working area, in a method that snaps the window to half the screen. So "the type reads
it somewhere" is no check.

## What was measured, 2026-12-16

### On Windows

Avalonia 12.1.3 on Windows 10.0.26100, in Windows Sandbox. Nine windows of 820 x 560 at (140, 100): three each
maximised and minimised by setting `WindowState`, by the title bar's own message, and by `ShowWindow`.

| How the bounds are stored | On a maximise | On a minimise |
|---|---|---|
| In the handler, if the state is `Normal` | **Wrong 6 of 6** by the title bar's message or `ShowWindow`: (-8, -8), 4080 x 1040. Right 3 of 3 by `WindowState` | The same: **wrong 6 of 6**, at (-32000, -32000), and right 3 of 3 |
| From a 300 ms timer, with no test | **Wrong 9 of 9** | **Wrong 9 of 9** |
| From a 300 ms timer, if the state is `Normal` | Right 9 of 9 | Right 9 of 9 |
| From a job the handler posts, if the state is `Normal` | Right 9 of 9 | Right 9 of 9 |

- **The wrong bounds stay.** When the title bar restores the window, the state changes last again, so a handler that
  tests it stores nothing, and the maximised bounds are kept until the next move.
- **A test that maximises by setting `WindowState` hides the mistake,** since the state then changes first.
- **Comparing the bounds with the working area in the handler is not enough by itself.** The move arrives before the
  size, 12 of 12 by the title bar's message or `ShowWindow`: (-8, -8) with the old 820 x 560, the state still
  `Normal`. Those bounds fill nothing, so a comparison would let them by and keep the wrong position. The order of the
  events was measured; no comparison was run.

### In public applications

A stand-in for the rule, which reads syntax alone, ran over 783 files of 657 public repositories that a code search
found. It reported 133 places in 121 repositories, and stayed silent at 79: 47 that test the state later and 32 that
read the screen's area. The stand-in was tuned on 15 places, which are not counted. Of the rest of the 133, 50 were
drawn at random, 30 from all of them and then 20 from those that test the state in the handler, at most one from any
owner. Each was judged from its source; none was run.

| Judged | Places | What they are |
|---|---|---|
| Saves the wrong bounds on Win32 | 43 | 39 test the state in the handler, as A does, or write the state down beside the bounds; 4 test nothing. At least four of the 43 are small windows with no title bar, where a minimise is the likelier way to it |
| Not a mistake, and silent under decision 6 | 3 | Two write the bounds to a log, one shows them in a text block |
| Not a mistake, and the rule would report it | 4 | A glass backdrop that follows its window, a framework's window that mirrors it, a preview placed beside it, and a file for Linux alone |

So 7 of 50 reports were wrong, and 4 of 47 with decision 6 as it stands: under the one in five that was set as the
limit. The 30 drawn from every report, the fairer figure, give 5 of 30, and 3 of 28 with decision 6. Several of the 43
carry a comment saying that only normal bounds are kept.

**The silence costs something too.** Of the 32 places that read the screen, 12 were drawn at random and judged. Two
save the wrong bounds all the same: one reads the working area only in the branch for a maximised window, the other
only saves it beside the bounds. One hands it on with the bounds to another type, which may decide or not. No fault
was seen in the other nine. The 47 that test the state later were not judged.

**Not counted:** applications that save only as the window closes, with no state test. The search asked for a move or a
resize and so never fetched one. Measured on Windows, closing a maximised window that way stores the maximised bounds,
9 of 9.

## Decisions

| # | Decision | Why |
|---|---|---|
| 1 | **One rule, `BNCQ3007`, "A window's bounds are saved as it moves, with nothing checking them against the screen", a warning on by default** | The next free number for a rule about Avalonia. The bounds it reports reopen a window at the wrong size, and nothing in a build or a log says so |
| 2 | **The gate opens where the compilation can name `Avalonia.Controls.Window` and `Avalonia.Platform.Screen`, and references no test framework**, by the list `BNCQ3003` reads | A test moves a window and stores its bounds to compare them |
| 3 | **A path starts at a move or a resize of a window:** <ul><li>a handler added to a `Window`'s `PositionChanged`, `Resized` or `SizeChanged`;</li><li>an override of `OnResized` or `OnSizeChanged` in a window;</li><li>a handler added to its `PropertyChanged`, or an override of `OnPropertyChanged` in a window, that names `ClientSizeProperty`, `BoundsProperty`, `WidthProperty` or `HeightProperty`</li></ul> | These are what a maximise raises before the state changes. A and B come in by `PropertyChanged` |
| 4 | **A path goes on through the members of the same type**, its partial halves included: each method, local function, lambda and property getter it calls. A call into another type ends it. These parts of it run *later*: <ul><li>the `Tick` handlers of a `DispatcherTimer` it starts;</li><li>what it hands to `Dispatcher.Post` or `InvokeAsync`;</li><li>what follows an `await`</li></ul> | All four shapes decide inside the type that holds the handler. A view model's method in another file would otherwise have to be followed to a file on disk. An `await` of something already finished does not leave the handler; the rule cannot see that, and takes it as later |
| 5 | **A store is reported where the path reaches no read of `Screen.WorkingArea` or `Screen.Bounds`.** On a part that runs *later*, a read of the window's `WindowState` is enough too; in the handler itself it never is | Reaching it, not having it in the type, is what tells the port's fixed code from A and B, whose snap is on no path from a handler. A later test was right 18 of 18 on Win32. On X11 a window restored maximised still read `Normal` for up to nearly a second, so later is safer and not safe. A screen read that checks nothing silences the rule as well, 2 of the 12 judged: telling it from a check would need the meaning of the code. So does a comparison made in the handler, which is not enough alone. The rule stays silent on all three and the documentation says so |
| 6 | **A store is one window's `Position` and its size, both, leaving the path:** assigned to a field, a property, an element of either, or a local declared outside the handler; or passed to a call into another type. The size is `Width` and `Height`, `ClientSize`, `FrameSize` or `Bounds`. A value may come through a local that holds one value, a tuple or an object made from it, or a parameter or a return value of the type's own members. <br><br>No store: a property Avalonia declares, as another window's `Position` or a `Canvas`'s `Width`; a call on another control; and bounds that have become text. A property the window's own class declares is a store | Both, since a size alone is what any layout code passes on. A helper that tracks a window keeps its bounds in a captured local as often as in a field. A control's layout is excluded so that a tool window that follows its owner is not a saved one, and text so that a log line is not. An application that saves its bounds as one string is then missed, and the documentation says so |
| 7 | **One finding for a type, at its first store in source order**, whose message names the handler the path starts from, and gives the mend: read the bounds and the state together in a posted job, and, for Linux, compare the bounds with the screen's working area there too. It never gives the comparison alone | B has two stores for one mistake. The posted job was right 9 of 9 on Windows. X11 needs the comparison as well, and in the handler the comparison alone would keep the wrong position, by the order measured above |
| 8 | **The facts are collected for each member and joined when the type ends**, by `RegisterSymbolStartAction` | A type's halves are in several files, and an analyzer should not ask another file's semantic model |
| 9 | **Nothing is followed that the rule cannot see:** a handler attached in XAML or by `AddClassHandler`, an Rx subscription, a handler in another type, a delegate read from a field, a timer handed in. The documentation lists them | A guess either way is worse than silence that is written down. Of 298 handlers of a move or a resize in the files searched, 12 are named nowhere else in their file, as one attached in XAML is |
| 10 | **The four wrong kinds that remain are for a suppression**, which the documentation shows | Nothing in the code of a backdrop or a preview says that its bounds are not saved, and nothing in a file says that only Linux compiles it |

### Dismissed

- **Reporting a `WindowState` test in the handler.** The fixed code has one.
- **Following the bounds through other types to where they are written to disk.** It would tell B from the fixed code by
  what their helpers do, and need the whole program for it. Decision 5 tells them apart inside one type.
- **Calling B right, since it was on Win32.** It was measured wrong on X11.
- **Reporting a size without a position.** A view that hands its size to a view model for layout does the same.
- **Covering a save in `Closing` alone.** A state test is enough there, and leaving it out is another mistake, with no
  event order in it. It goes to the backlog as a candidate of its own, with the measurement above.
- **Leaving the rule off by default.** Nobody turns on a rule for a mistake they do not know they make.
- **A code fix.** What the normal bounds are is the application's to decide.

## Scope

**In:** the analyzer and its line in `AnalyzerReleases.Unshipped.md`; its tests; its mutation set,
`tests/CodeQuality.Tests/Mutations/bncq3007.json`; its section and the regenerated table in `docs/codequality.md`; in
`docs/avalonia-gotchas.md`, the entry's line naming the rule, that minimising does the same, that a test which sets
`WindowState` hides it, that reading the state later is safer and not safe, and the order measured on Win32;
`PROGRESS.md`.

**Out:** changing ClaudeForge, which was told on 2026-12-16; telling the public applications; a helper that tracks
normal bounds, which would be AppKit's; WPF, whose `RestoreBounds` answers this; the release, which happens on the
developer's word.

## Steps

| # | Step | Verified by |
|---|---|---|
| 1 | This plan, approved, in a commit of its own | The pull request's required checks pass |
| 2 | **The rule**, its tests, its mutation set and its documentation | **Tests:** <ul><li>the four shapes, written anew from their descriptions, three reported and the fixed one silent;</li><li>each start of decision 3, and each step of decision 4, across partial files too;</li><li>a working area read in a member no handler reaches, reported; a state test in the handler, reported; one after the timer, in a posted job and after an `await`, silent;</li><li>each store of decision 6, a property of the window's own class among them; a size alone, the position of one window with the size of another, a tool window, a `Popup`, a log line and a text block, silent;</li><li>each item of decision 9, silent;</li><li>inert without Avalonia and in a test project, beside a control in scope.</li></ul>**Mutation set:** kills as declared, within 30 minutes. <br><br>**Real code:** over ClaudeForge, DiffView, AppKit and GraphVizDotNet, at commits recorded then, one finding, ClaudeForge's, or none if it has mended it, its earlier commit then giving the one |
| 3 | **The rule itself over public applications:** the window's source files from 10 of the 43 places, and from 5 where the stand-in was silent and the code is right, compiled in scratch against Avalonia's own assemblies. None of their builds is run. It is done on step 2's branch, before that merges | `PROGRESS.md` records each finding and each place missed, with the reason. If the rule misses more than 2 of the 10, or reports one of the 5 that is right, the developer decides before it merges |

Each step updates `PROGRESS.md` in the same change. CodeQuality releases on the developer's word.
