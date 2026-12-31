# 00020 — The Avalonia gotchas are divided into a root and 31 files

> Status: **draft, awaiting approval**. Supersedes nothing.

**In short.** `docs/avalonia-gotchas.md` keeps its path and becomes a table of 31 files that says when to open each. Its
191 entries move into those files with their headings and their words unchanged, but for link targets and ten
sentences that name another entry by a place it no longer has. A script checks that every entry stands whole in exactly
one file, and a test keeps the table and the links true afterwards. Lessons go on landing on `main` while this is done.

This is step 4 of Bennewitz.Ninja.Templates' `plans/00017`, whose decision 4 settled that the list is divided, and how: a
root that is a table and holds no entry, and files that open with one line linking to it.

## Where the list stands

Read on 2026-12-31, on `main` at `da84f38`. A KB is 1,000 bytes.

| | 2026-12-24, when plan 00017 was approved | 2026-12-31 |
|---|---:|---:|
| The document | 279 KB | 343 KB |
| Its entries | 143 | 191 |
| Their first lines, which is what a search lists | 15 KB | 19 KB |

Plan 00017 asks about dividing any list whose first lines pass 15 KB.

**The trial's 29 files hold the 143 entries of 2026-12-24,** and every one of those headings still stands. Nine entries
have changed since, and 48 are new. So the files are made from today's document, by the trial's placement, and never
copied from the trial.

**The whole division was tried in scratch** at that commit, with the root and the placement below:

- 31 files, from 3.8 to 26.7 KB and 11 KB on average, and a root of 7.4 KB with no line that a search for `^### ` prints.
- Every entry stood whole in exactly one file, link targets aside. A changed word, a dropped entry, an entry in two
  files and lost code indentation, planted one at a time, were each caught.
- Every file had its row, and every link in the new files resolved.
- **18 links in today's document are dead,** all to `../README.md#rules`, a section that moved to `docs/xamlquality.md` when
  the families merged.

## Decisions

| # | Decision | Why |
|---|---|---|
| 1 | **This plan carries its own check, and does not wait for the `lessons` skill.** It departs from plan 00017's order, which puts the skill, its step 2, before this step | The skill has no plan yet, and bb-skills has other work ahead of it. The list grew by 64 KB in its last week. In an earlier trial, over the 143 entries and twelve planted faults, the check of decision 2 caught all twelve |
| 2 | **The division is checked three ways before it merges:** each entry stands in exactly one file, byte for byte but for its link targets and decision 5's sentences; each file has one row and each row its file; and every relative link and every link to the gotchas resolves, its anchor included. Text that stands outside the entries is listed line by line with where it went | Nothing else shows that a move of 343 KB lost nothing |
| 3 | **A test keeps what has to stay true,** in `tests/XamlQuality.Tests`: the rows and the files match; the root holds no line that starts `### `; every file's opening links to the root; no two entries share a heading; decision 6's anchors exist; and every link from, to or between these files resolves | The first check runs once. A lesson added next month can still miss its row, or be put in the root, where a search would then list it as if it were the whole list |
| 4 | **The placement is the trial's, and two files are added:** `avaloniaedit.md`, for the section that has 12 entries since 2026-12-30, and `lifetime.md`. Three of the trial's entries change file: the one on AvaloniaEdit's element generators to `avaloniaedit.md`, `SKSvg`'s from `build-and-startup.md` to `lifetime.md`, and `WindowIcon`'s size from there to `window-state.md` | An editor's entries are read together, by whoever uses the editor. Nobody whose window stays in memory would open a file on builds |
| 5 | **Ten sentences are reworded, and nothing else in an entry is,** as *Sentences that change* sets out | Eight name an entry by a section, or by a place, that it no longer has. The other two were already wrong: an entry added on 2026-12-25 came between them and the one they mean |
| 6 | **The root keeps an anchor for each heading that a page outside this repository links to,** as an `<a id>` in the row of the file that now holds the entry. There are ten: the eight that CodeQuality's README links to, whose released versions nuget.org shows for good, and two more in ClaudeForge's `AGENTS.md` | A released page cannot be changed. A row takes the reader to the file, where the heading is unchanged. The seven links in the drivable-UI guide and the ten in `docs/codequality.md` go straight to the new files |
| 7 | **The text outside the entries goes with what it is about.** The introduction of *Styling / theming* opens `style-precedence.md`, *Trim safety*'s opens `trimming.md`, and *AvaloniaEdit*'s opens `avaloniaedit.md`, its "The entries from here to the next section" becoming "The entries here". The rule that a checkable entry becomes a rule moves from the old opening to `docs/AGENTS.md` | The trial left the first two out. Both are still true of the files they go to |
| 8 | **The section *When in doubt* is removed.** Its four bullets are house rules of the application this document came from: which bindings its codebase prefers, that its build and tests pass, a publish command that sends the reader to a `TRIMMING.md` this repository does not have, and a smoke run for a fault in that codebase's history | None gives a symptom, a cause and a fix, no row could lead to them, and git keeps them. What they say of trimming has an entry of its own |
| 9 | **Lessons go on landing on `main`, and the last step places the late ones.** The division is a script that reads the document as it stands and places each entry by its heading. It stops at a heading it has no file for | No moment to stop is needed, and nobody has to remember one. An entry corrected meanwhile is carried as corrected |

### Sentences that change

| Entry | It says now | It will say, with a link to that entry |
|---|---|---|
| A `TabControl` gives every tab one content view | the entry on `OnDataContextBeginUpdate` under *Bindings / view-model* | the entry on `OnDataContextBeginUpdate` |
| Semi's templates hold interactive parts with no name | by the `TemplateBinding` entry under *Styling / theming* | by the `TemplateBinding` entry |
| A `ListBox` advertises `ScrollPattern` | see the entry on them under Linux platform integration | see the entry on them |
| A two-way binding whose `ConvertBack` throws | as the second entry under *Logging* describes | as the entry on the dropped level describes |
| An exception inside a binding | as the first entry under *Logging* says | as the entry on `LogToTrace()` says |
| With no `Dispatcher.UnhandledException` handler | as the entry on layout overrides under *XAML / layout* says | as the entry on layout overrides says |
| Over AT-SPI, a list that had rows | as the entry on it above says | as the entry on it says |
| A headless application's lifetime | as the entry on render tiers under *Virtualization / perf* says | as the entry on render tiers says |
| Under headless `PerTest` isolation | for the reason the entry below gives | for the reason the entry on blocking on a dispatch gives |
| A headless test that blocks on `Dispatch` | as the fixture in the entry above does | as the fixture in the entry on `PerTest` isolation does |

The other sentences that point at the entry above, below or next, or at the first or last of their section, still find
it there: each entry keeps today's order within its file.

### Dismissed

- **Waiting for the `lessons` skill,** as plan 00017 orders. One script would then check both divided lists, and draw this
  one's chart. But at the pace of the last week each week of waiting adds some 48 entries to place, and the skill can be
  run over the finished files when it comes, which step 5 does.
- **Freezing the list while it is divided.** Lessons arrive most days, and decision 9 makes it needless.
- **A second table in the root, linking each cited heading to its entry.** It saves an outside reader one click, and
  would be read by every session that opens the root.
- **Splitting the largest files further.** `automation-names.md`, at 26.7 KB, and `headless-threads.md`, at 22.2, each
  hold one subject, and a session lists a file's headings before it reads an entry.

## The root

Its opening:

> Foot-guns measured while building Avalonia applications. Each entry gives the symptom, the cause and the fix.
> The scope is Avalonia 12 on .NET 10, with Semi.Avalonia, Fluent or AvaloniaEdit where an entry names it.
>
> **This page is a table of files and holds no entry.** Find the row that fits, list that file's entries by searching
> it for `^### `, then read, by their line numbers, the ones that bear on your work. Where no row fits, search the
> whole folder, `avalonia-gotchas/`, for a word of the symptom.
>
> **Send a new foot-gun, or a correction, to the session of Bennewitz.Ninja.Templates** by message, with the versions and
> the measurement or source that show it. When no session can be reached, open an issue there. A claim is checked before
> it lands, or its entry says it was not reproduced here, and the sender hears the outcome. These files are the only
> copy: cite an entry by its heading, and keep no copy elsewhere.
>
> Two companions: `ai-drivable-ui.md`, how to make a desktop UI that an agent can drive and verify,
> and `exception-resilience.md`, what C# or a .NET library does unexpectedly with no UI involved.

Its table has the first two columns below. The third is how many entries each file holds on 2026-12-31, and how many of
them the trial did not have. Each file opens with its title, then: "Adding a lesson? Start at the root,
avalonia-gotchas.md", with the link.

| File, in `docs/avalonia-gotchas/` | Open it when | Entries (new) |
|---|---|---:|
| `layout.md` | a control has the wrong size or place, text does not wrap, something is cut off or cannot be scrolled to, or a hidden control still takes room or keeps its bounds | 7 (2) |
| `measure-and-arrange.md` | you write `MeasureOverride`, `ArrangeOverride` or `Render`, or a layout pass throws, stops, never runs again or comes too early | 6 (2) |
| `text-and-borders.md` | lines of text sit too high or low, two fonts do not line up, a font is reported that is not there, text is not drawn at all, or a border's stroke looks wrong | 5 (2) |
| `style-precedence.md` | a style or class matches and changes nothing, or changes more than it should | 6 (1) |
| `selectors-and-classes.md` | a selector does not compile, or a style added at run time undoes another | 4 (1) |
| `focus-and-adorners.md` | a focus ring or another adorner is stale, cut off, missing, left behind, or drawn over what should cover it | 4 (2) |
| `resource-lookup.md` | a resource, key or `avares://` address is not found, silently or not, comes from the wrong theme or the wrong copy, or does not follow a change of theme | 8 (2) |
| `resource-dictionaries.md` | you include, merge or read resource dictionaries | 3 |
| `semi-and-fluent.md` | a control looks or measures otherwise under the Semi or Fluent theme | 8 |
| `automation-names.md` | a screen reader or a UI test finds a control with no name or id, the wrong one, or the wrong type, or does not hear a validation error | 9 (2) |
| `automation-patterns.md` | a UI Automation client cannot select, scroll, open or invoke something | 4 |
| `lists-and-selection.md` | a list selects, focuses, extends or drags wrongly, or a row takes no click | 6 |
| `input-routing.md` | keys, the wheel, a pointer press or a request to scroll arrive twice, late, in the wrong order or not at all | 7 (1) |
| `templates-and-tabs.md` | a data template is not picked or freezes the application, or a tab, a page or a drop-down shows the wrong content | 7 (3) |
| `properties.md` | you register, share or read an `AvaloniaProperty` | 3 (1) |
| `menus-dialogs-drops.md` | a tooltip, menu, dialog, pane, toggle or drop does something unexpected | 8 (2) |
| `text-controls.md` | text holds inline controls | 3 (1) |
| `avaloniaedit.md` | the application uses AvaloniaEdit, and its editor scrolls, colours, selects or takes keys wrongly, or throws. Its resources under Semi are in `semi-and-fluent.md` | 12 (11) |
| `virtualization.md` | a long list is slow, loses its scroll place or draws an old item, or a WPF performance setting has no port | 5 |
| `bindings.md` | a bound value does not update, an edit is lost, a binding fails quietly, or a command's button stays disabled | 10 (3) |
| `dispatcher.md` | an exception on the UI thread is lost, reported late or ends the application, or a timer stops | 5 |
| `logging.md` | Avalonia's warnings do not show in a log, or flood it | 3 |
| `build-and-startup.md` | markup or a project does not build, a build leaves a process behind, a named control's field is null, or arguments, cultures or start-up order misbehave | 6 (2) |
| `lifetime.md` | a closed window is still held in memory, a native object is used after it was disposed, or clean-up at exit does not run | 3 (2) |
| `trimming.md` | a trimmed or native build warns, or breaks only once published | 8 (1) |
| `window-state.md` | a window's size, place, icon or state is wrong, above all after a restart or on Linux | 7 (1) |
| `linux-desktop.md` | something differs under X11 or Wayland: emoji, the session's type, errors or warnings at start | 4 |
| `driving-on-linux.md` | you drive the application on Linux with xdotool, a nested X server or AT-SPI | 11 (1) |
| `headless-input.md` | a headless test presses keys, clicks or drags | 6 |
| `headless-threads.md` | a headless test hangs, passes whatever it does, fails over which thread it runs on, or waits for a timer that never ticks | 5 (2) |
| `headless-windows.md` | a headless test needs a window, a popup, a file picker, a lifetime, a picture or the width of a text | 8 (3) |

**Where the 48 new entries go,** by the opening of each heading:

| File | New entries |
|---|---|
| `layout.md` | A height or a width of `Auto`; `MaxHeight` on what a template shows |
| `measure-and-arrange.md` | `InvalidateVisual()` inside `Render`; The first `LayoutUpdated` |
| `text-and-borders.md` | Text whose `Foreground` is null; `TryGetGlyphTypeface` answers true |
| `style-precedence.md` | A binding in a style counts as having a value |
| `selectors-and-classes.md` | After an attached property, a selector takes no further `[` |
| `focus-and-adorners.md` | An adorner added to the layer by hand; An adorner is drawn over whatever covers its control |
| `resource-lookup.md` | Where a resource key is defined twice; A brush a converter looked up |
| `automation-names.md` | `AutomationProperties.HelpText` hides a validation error; Taking an `AutomationId` away |
| `input-routing.md` | From 12.2, `BringIntoView` |
| `templates-and-tabs.md` | A data template that hands out one control twice; A tab shown again; `ItemsControl.ItemsControlFromItemContainer` |
| `properties.md` | A static class cannot own an attached property |
| `menus-dialogs-drops.md` | A tooltip placed above its control; A tooltip on a list |
| `text-controls.md` | A control inline in a text loses the focus |
| `avaloniaedit.md` | The section's other eleven entries, from A drag in an `AvaloniaEdit` editor to A line TextMate has not tokenised yet |
| `bindings.md` | There is no `CommandManager`; A `{Binding}` on a plain CLR property; A `RowDefinition` bound in code |
| `build-and-startup.md` | A constructor that calls `AvaloniaXamlLoader.Load(this)`; Avalonia's build starts a telemetry process |
| `lifetime.md` | A `Border` still held after its window closed; `Shutdown()` never raises `ShutdownRequested` |
| `trimming.md` | Before 12.2.0, a `TrimMode=partial` publish |
| `window-state.md` | A window's bounds read as it closes |
| `driving-on-linux.md` | The X11 window lists leave out Wayland windows |
| `headless-threads.md` | Headless, `RunJobs()` does not tick; `HeadlessUnitTestSession.Dispatch(async () => …)` |
| `headless-windows.md` | Headless without Skia; A `StreamGeometry` can't be read back; A headless frame is `Rgba8888` |

## Scope

**In:** the document, its division, its check and its test; the 35 relative links in the entries that a move breaks or
that are dead already, and the four that then point into another file; the links to it from the guide and
`docs/codequality.md`; the sentences about it in the root `AGENTS.md` and `README.md`, `docs/AGENTS.md` and the opening
of `docs/exception-resilience.md`, which names three of its sections; and, from the same step of plan 00017, one
sentence of the `drivable-ui` skill. In place of "read it before building the first harness in a project", that says to
list the guide's sections by searching for `^## `, then read, by their line numbers, sections 5 to 7 before the first
harness, 8 when a result makes no sense, and 2 to 4 where the skill's own are not enough. The step's other sentence, the
wider scope of `docs/exception-resilience.md`, has stood there since 2026-12-24.

**Out:**

- **Changing what an entry says,** but for decision 5. Fourteen entries pass the 4 KB at which plan 00017 calls an entry
  "usually two". Splitting one is a correction of its own.
- **Dividing `docs/exception-resilience.md`.**
- **Other repositories' files.** ClaudeForge's three links go on working, by decision 6, and Templates keeps the family's
  table of lists.
- **The chart of what each list costs to read,** plan 00017's decision 7, which the `lessons` skill draws.

## Steps

| # | Step | Shown to work by |
|---|---|---|
| 1 | **This plan, approved, committed alone** | The commit |
| 2 | **The division, in one pull request,** a commit for each concern: the entries moved with their link targets, by the script; the ten sentences and the text outside the entries; the links and sentences in the other documents, and the skill's; the test | Decision 2's three checks, and a fresh agent that writes its own version of them from this plan and gets the same answer. Each thing the test holds is broken once in a scratch copy, and the test fails for it. `repo-conventions check` conforms: the root `AGENTS.md` is 842 bytes under the size recorded for it, and stays under |
| 3 | **The lookup test,** on the branch: five fresh agents, five symptoms from incidents that happened, written by an agent that has not worked on the list, each told only to list a file's entries and read the ones that bear | Each reaches the right entry having read no more than 16 KB, plan 00017's bar. After a second failure the document stays whole, and the maintainer decides |
| 4 | **The late lessons.** `main` is merged in, each entry added since gets its file, and the script and its checks run again on the merged document. The session that lands lessons is told that day that a new entry now goes into a file. Then the pull request merges | The same checks, with the count of entries on `main` that day. A pull request still open that adds an entry to the old document conflicts with the new root, and the test fails on an entry put there |
| 5 | **When the `lessons` skill is installed:** its script runs over these files, the root names it, and the chart is drawn, by plan 00017's decisions 6 and 7 | The skill's script reports nothing lost, no file without a row and no dead link |

`PROGRESS.md` is updated with steps 2 to 5. When step 4 has merged, Templates' session is told the outcome, and that this
step went before its step 2, in words the maintainer approves first.

## Risks

| Risk | What holds it |
|---|---|
| An agent opens the wrong file | The lookup test, and the root's advice to search the folder. Each heading keeps its words, so a search for it still finds it |
| The root is 7.4 KB, where the trial's was 4.2, and the entry on `PerTest` isolation is 10.5, so those two alone pass the 16 KB of the lookup test | The other 190 entries are 7.2 KB or less. If the test shows the root costs too much, its opening is cut before any row is |
| A link to an entry from a page nobody searched | It opens the root at its top, where the table is. Decision 6's ten were found on 2026-12-31 in this repository's release tags and on the `main` of AppKit, ClaudeForge, DiffView, AgentForge and Templates, and step 4 searches again |
| The skill, when it comes, expects another layout | Plan 00017 fixes the layout: the root, the rows and each file's opening line are the ones its trial tested |
