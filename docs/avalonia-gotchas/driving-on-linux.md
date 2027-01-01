# Driving on linux

Adding a lesson? Start at the root, [Avalonia gotchas](../avalonia-gotchas.md).

### Driving an Avalonia app with `xdotool`: a popup is its own X window, and accelerators do not arrive

**Symptom:** A harness driving an Avalonia application under X11, with `xdotool` and window grabs, cannot find a menu's items in a grab of the main window, and a popup it does find can be an empty box, or not the popup at all, so a click meant for a menu item lands elsewhere on the screen. It cannot open a menu by its keyboard accelerator, while clicks and plain keys work, and after it opens a context menu with a right-click, a key it sends can reach nothing.

**Cause:** Measured on GNOME Shell 48.7 on Wayland with XWayland 24.1.6. The application was on Avalonia 12.1.2 through its X11 backend, and so was an XWayland client. `xdotool` was 3.20160805.1, and frames were grabbed with ffmpeg's `x11grab` by window id. Not reproduced here.

- **A popup, a menu or a tooltip, is its own X window**: an override-redirect, unnamed child of the root. A grab of the main window never contains it.
- **A popup opens on one layout pass and lays itself out on the next**, so a frame taken between them is an empty box.
- **Mutter keeps override-redirect windows of its own that are not popups**: a screen-sized guard window and a 1 × 1 at (−100, −100). A finder that took the tallest override-redirect window picked each of them in turn, and the 1 × 1, polled before the real popup was mapped, sent a menu click to (5, 729) on the screen.
- **Keyboard accelerators sent with `xdotool` did not reach the menu.** `alt+v`, then the item's letter, did nothing, while clicking the menu worked. Plain keys such as `F7` and `ctrl+Down` reached a focused pane in the same session.
- **After a synthetic right-click opened a context menu, X keyboard focus was on mutter's 1 × 1 window**, as `xdotool getwindowfocus` showed, so `xdotool key Escape` and `F7` reached nothing and the menu stayed open.
- **Synthetic pointer motion raises a tooltip.** `xdotool mousemove` onto a line number, and onto a change marker in a margin, raised its tooltip in ten trials of ten on 2026-09-28, the pointer coming from outside the window, from its far corner, from another line of the same margin, and from the screen's (5, 5), and with the application in `pt-BR` too; the script behind an earlier attempt captured the same tooltip, pixel for pixel. On 2026-09-13 that attempt, on the same Avalonia, had raised none, and what made it fail was never established.

**Fix:** Find a popup by diffing the root's children, `xwininfo -root -children`, against a mark taken before the action, never by counting or by name. Leave mutter's own windows out by their size, one as wide as the screen and one narrower than about 100 pixels, and wait until the popup's geometry holds still before grabbing it. Click at the popup's screen origin plus the item's offset, and refuse a click that falls outside the popup's own size. A popup shorter than its items scrolls under `xdotool click 5`, and every item then moves, so grab again after scrolling. Open menus by clicking, not by accelerator. After a right-click opens a context menu, run `xdotool windowactivate --sync` on the application's window before sending a key: Escape then reached it. A tooltip is found by the same diff, so its layout at its real size and in a locale can be judged from a driven frame; the headless tests that assert its text stay the evidence for the text.

### Under X11, a grab cannot say whether an action took

**Symptom:** A frame grabbed after a synthetic action shows the window as it was before the action, though the action happened. Or a grab succeeds, and every pixel of it is black.

**Cause:** Measured in the environment of the entry above, not reproduced here. A frame grabbed with `x11grab` about 1 to 2 seconds after a synthetic action showed the window from before it, a fold and a copy both absent, while the application's log already held both; a grab moments later showed them. A grab that succeeds and comes back solid black means the session is not presenting: a closed remote-desktop connection leaves XWayland up with nothing composited.

**Fix:** Read whether an action took from the application, from its log or its automation tree, and take a grab as a look at the result, never as the verdict. Check a grab's pixels before trusting it: one with no pixel brighter than black is a session not presenting, not the application's state.

⚠ **A window that a Wayland window covers can take five seconds to draw.** Measured on GNOME on Wayland, the application under Xwayland, in October 2026, not reproduced here: an appended line reached a capture of the covered window up to 5.2 s late, in 3 of 8 tries more than 2 s, against 0.57 s uncovered. So the short wait that serves on a clear desktop is not enough beside a person's own windows, and the harness cannot see that it is covered, as the entry below on the X11 lists says. Poll for the state with a deadline well past that, or have the application draw itself, with a `RenderTargetBitmap`, on request.

### Under X11, `xdotool getwindowgeometry` counts a window frame twice, and `xwininfo` lists windows in free text

**Symptom:** Positions a harness takes from `xdotool getwindowgeometry` are off by the offset of the window's frame. A harness that parses `xwininfo`'s list of the root's children breaks when the session's language changes.

**Cause:** Found in the environment of the entries above, not reproduced here. A reparenting window manager's frame is a window of its own, and `xdotool getwindowgeometry` counts its offset twice. `xwininfo`'s per-window field labels are fixed strings and are not translated, but each line of the root's child list holds the window's name, which is free text.

**Fix:** Take positions from `xwininfo`'s absolute upper-left, and grab the client window, not the frame. Read each line of the root's child list by its two ends, the window id first and the geometry last. A harness that parses English text breaks exactly when someone is checking a translation.

### The X11 window lists leave out Wayland windows, and `_NET_WORKAREA` is one rectangle over every monitor

**Symptom:** On GNOME under Wayland, a harness reads `_NET_CLIENT_LIST_STACKING` to learn whether something covers its window, and is told that nothing does while a terminal lies over it. Or it places a window by `_NET_WORKAREA`, and with two monitors the window is under a panel or across the gap between them.

**Cause:** Read in mutter's source at 48.7. It writes only X11 clients into both lists (`meta-x11-stack.c`, `x11_stack_sync_to_xserver`), and a window that talks to the compositor by Wayland is none. And it writes one rectangle to `_NET_WORKAREA` for each workspace, made of all the monitors together (`meta-x11-display.c`, `set_work_area_hint`).

**Fix:**

- **What covers a window** cannot be asked over X11 there. Run the application on [a display of its own](../ai-drivable-ui.md#5-writing-a-harness), where every window is an X11 one.
- **The work area of each monitor** is in `_GTK_WORKAREAS_D0`, with the workspace's number for the 0, four numbers a monitor, which mutter writes beside the other. Avalonia reads that one first, so `Screen.WorkingArea` in the application is right where `_NET_WORKAREA` is not. Read in its source at 12.2.2.

Both failings were met on GNOME on Wayland in October 2026, and not reproduced here; `_GTK_WORKAREAS_D0` is read in the two sources and not measured.

### A nested X server takes `xdotool`'s input without touching the desktop, and the AT-SPI tree still answers from it

**Symptom:** A harness that drives an application with `xdotool` on the desktop's own display moves the person's pointer and types into whatever has their keyboard.

**Cause:** A nested X server takes the X server's test input that `xdotool` sends without touching the desktop's pointer or keyboard, and drives the application through X11's input path. Xephyr shows a window; Xvfb, which shows none, should do the same, though only Xephyr was driven. The accessibility tree answered for the application on the nested display, found by its process id, and the rows found there gave coordinates that the nested display's test input landed on. That the AT-SPI bus is the session's, not the display's, is the likely reason, inferred and not traced. The nested display has no window manager, so a window lookup through `_NET_CLIENT_LIST`, which only a window manager keeps, has nothing to find, and nothing gives the window keyboard focus.

**Fix:** Start the application on a nested display and send its test input there. Find the window through AT-SPI by the application's process id, or walk the X tree for `_NET_WM_PID`, as `xdotool search --pid` does. Focus it with `xdotool windowfocus` before sending keys.

Measured once on Avalonia 12.1.3 on Linux, on a nested Xephyr display, not reproduced here: 120 drag-selections, each checked in the list and in what Ctrl+C copied, the rows' coordinates from the tree landing where they should on every one. A break leg stopped each drag one row short of its target: both drags, up and down, were reported wrong, each missing exactly that row in the list and in the copy, and the run exited 1.

### On the Wayland backend, an application is not on the AT-SPI bus

**Symptom:** An application started with `UseWayland()` raises `Opened` on its window, and no AT-SPI client finds it: it is not among the desktop's applications, so nothing reaches its peers over AT-SPI. The same application on the X11 backend, which `UsePlatformDetect()` chooses on Linux, is on the bus with its window. Measured on Avalonia 12.1.3 under GNOME Shell 50.1, run headless with a virtual monitor: a window holding a button and a check box, started with `UsePlatformDetect()`, under Xwayland, and with `UsePlatformDetect().UseWayland()`, on Wayland itself, three runs of each. A client polling libatspi for 20 seconds found the first every time and the second never, and `Avalonia.FreeDesktop.AtSpi` was loaded when the first window opened and not when the second did.

**Cause:** Only the X11 backend starts the bridge. In the source at 12.1.3, `Avalonia.X11` is the one project that references `Avalonia.FreeDesktop.AtSpi`, and nothing under `src/Avalonia.Wayland` mentions it. `UsePlatformDetect()` chooses X11 on Linux, under a Wayland session too, and only `UseWayland()`, or `UseWaylandWithFallback()` where the Wayland backend can start, chooses Wayland.

**Fix:** Run the application on the X11 backend wherever it is driven or audited over AT-SPI: under a Wayland session that offers Xwayland, as the measured GNOME session did, it runs through Xwayland, as `UsePlatformDetect()` alone gives it. An application that ships on the Wayland backend, through `UsePlatformDetect().UseWayland()` or `UsePlatformDetect().UseWaylandWithFallback()`, can leave that last call out when its harness starts it, as the measurement left out `UseWayland()`. Measured at 12.1.3 only.

### Over AT-SPI, a node keeps the children it was first asked for

**Symptom:** A client asks a `ListBox` for its children and gets the same nodes for good, one for each row realised when it first asked. A scroll that recycles those rows' containers renames each node after the row its container holds now, in the order the list first answered them, and a node whose container holds no row answers `ListBoxItem`: scrolled from line 1 to line 145, its eleven children read `Line 155` down to `Line 145`, and scrolled back to line 1, `Line 2` to `Line 11` and `ListBoxItem`. A row realised in a container the list did not have when first asked never appears among its children, so a list first asked before its items were set answers one panel, its template's `Border`, for good, though the rows can still be reached by walking down from that panel. A `ComboBox` lists its items as its children only if it was first asked while open; first asked while closed, it keeps answering its template's root after it opens. Measured on Avalonia 12.1.3 under GNOME Shell 50.1, run headless with a virtual monitor, the application under Xwayland, read through libatspi 2.60: a list filled three seconds after its window opened, and asked before that, still answered one panel 13 to 15 seconds after it was first asked, three runs of three, and clearing libatspi's cache and finding the list again from the desktop changed nothing; the scroll to line 145, seven runs of seven, and back to line 1, three of three.

**Cause:** Read in the bridge's source at 12.1.3. `AtSpiNode` caches a node's children at the first request, inside the application, so the first client to ask fixes the answer for every client. It refreshes them only when the peer raises `ChildrenChanged`, which a list's or a combo's peer raises only when its own visual children change, and a list's rows are its panel's children, never the list's. A selection container answers with its realised selection items, or, with none, with its template's root. The bridge keeps one node per peer, and a recycled container keeps its peer, so a cached node names whichever row its container holds now, and, when it holds none, the container's class name. UI Automation on Windows asks the peer afresh at every step, so the same peer is right there, which hides the problem from anybody testing on Windows first.

**Fix:** Give the list a peer that tells the bridge when its rows change: a `ListBoxAutomationPeer` subclass that calls `InvalidateChildren()` from the list's `ContainerPrepared` and `ContainerClearing`, posted to the dispatcher once per pass, since a page realises dozens of rows at once. Measured: a client that asked before the rows saw them once they were prepared. For a combo, search the application's tree for its items after opening. Each has a `select` action, which measured selected the item in the combo; since the bridge keeps one node per peer, an item is the same node wherever a search finds it.

### Over AT-SPI, a list that had rows when first asked has no scroll bars in the tree

**Symptom:** A list whose rows existed when it was first asked lists those rows as its children and nothing else: no `scroll bar` is anywhere in the application's tree, and no node offers `Value`. So nothing reads or sets that list's scroll position over AT-SPI. A list first asked before it had rows answers its template's `Border` instead, as the entry above says, and a scroll bar is among that panel's descendants. Measured as the entry above.

**Cause:** A node whose peer offers `ISelectionProvider` lists only its selection-item descendants, when it has any, and drops everything between: the scroll bars, and the `ScrollViewer` whose own scroll provider works. The list's own `ScrollPattern` answers nothing, as [the entry on it](automation-patterns.md#a-listbox-advertises-scrollpattern-but-its-scroll-provider-never-resolves--unfixed-as-of-1213) says. Read in the bridge's source at 12.1.3.

**Fix:** Surface the bars from a parent. Give the control that hosts the list a peer whose `GetChildrenCore` appends the `ScrollBar` peers found under the list's `ScrollViewer`, and that calls `InvalidateChildren()` once the list's template is applied. The bridge gives each bar `Value`, and writing half the vertical bar's maximum scrolled a 300-line list to its 145th line. Do it off Windows only: UI Automation's control view already shows the bars under the list, since the template parts between them are not control elements, so surfacing them would list them twice, which was not measured. Measured on Windows, in Windows Sandbox: a list's children in the control view were its realised rows and its `PART_VerticalScrollBar`.

⚠ **A write leaves the bar behind,** for the reason [the entry on setting a `ScrollBar`](automation-patterns.md#setting-a-scrollbar-through-automation-leaves-it-behind-its-scrollviewer-for-good) gives. Measured: after the application scrolled the list back to line 21, the bar still answered 5500, over AT-SPI and in the application. After writing a bar, read the position from the rows, never from the bar.

### Over AT-SPI, `SelectChild` adds to a multiple-selection list's selection

**Symptom:** Selecting row 3 and then row 5 through `SelectChild` leaves both selected in a list whose `SelectionMode` is `Multiple`, where UI Automation's `SelectionItemPattern.Select()` replaces the selection. A harness written against Windows first then tests a two-row selection on Linux without knowing it. In a `Single` list the second replaces the first. Measured as above.

**Cause:** The bridge implements `SelectChild` with the row's `AddToSelection`, which AT-SPI's own specification allows: it adds, and only a single-selection implementor may replace.

**Fix:** `ClearSelection`, then `SelectChild`; or the row's `select` action, which replaces: measured, it left one row selected where `SelectChild` had left two. A self-test that selects twice and asserts one selected row catches the difference. ⚠ By the source, `SelectChild(i)` counts the rows realised now, not the children the list answered when first asked (the first entry above), so after a scroll the two indexes can name different rows.

### Over AT-SPI, `GetActions` names each action by its localised name

**Symptom:** A harness looks for `toggle` among the names `GetActions` returns and finds nothing, even on an English machine. For a `CheckBox`, `GetActions` answers `Toggle`, a description and an empty key binding, while `GetName(0)` answers `toggle`. Measured over D-Bus as above.

**Cause:** AT-SPI defines `GetActions` as each action's localised name, localised description and key binding. The bridge's localised names are fixed English strings, such as `Toggle` for `toggle`.

**Fix:** Read each action's name with `GetName(i)`, libatspi's `atspi_action_get_action_name`, and call `DoAction(i)` by index. From Python, `Atspi.Action.get_action_name` warns that it is deprecated, since the typelib binds that name to the deprecated `atspi_action_get_name`, and still answers `toggle`.

### Over AT-SPI, every window's frame is `active`

**Symptom:** Asked whether a window is the active one, AT-SPI answers yes whatever holds focus: both of an application's two frames answered `active` while Avalonia reported neither window active. Measured as above.

**Cause:** The bridge gives every window's node the `active` state, whatever its window's activation. Activation goes out only as events: `object:state-changed:active`, and `window:activate` or `window:deactivate`. Read in its source at 12.1.3.

**Fix:** Follow those events, or ask the window manager: EWMH's `_NET_ACTIVE_WINDOW`, on the root window, names the window that has focus. Neither is measured: no window became active in the headless session, so neither could be watched changing.
