# Input routing

Adding a lesson? Start at the root, [Avalonia gotchas](../avalonia-gotchas.md).

### A tunnelling `PageDown` handler that scrolls a page, left unhandled, moves two pages

**Symptom:** One PageDown moves a list two pages, so every other page is skipped.

**Cause:** A handler that scrolls a list by a page from the tunnelling `KeyDown`, and does not mark the key handled, lets it go on to the list's own handling, which pages again. In a stock `ListBox` that is the `ScrollViewer` in its template, whose `OnKeyDown` pages on `PageUp` and `PageDown`. One PageDown moved one 270-pixel viewport with no handler, two with the handler, and one again once the handler set `Handled`, while focus stayed on the first row each time. `ListBox.OnKeyDown` also offers the key to its panel's navigation, which the stock `VirtualizingStackPanel` does not answer for a page, by its source. A custom panel that does answer it moves the selection a page on, so it can scroll a further page as well.

**Fix:** Set `Handled` for `PageUp` and `PageDown` in the handler that scrolls by a page. Leave the keys it does not handle to the list.

Measured on Avalonia 12.1.3, headless with Skia and the Fluent theme: a `ListBox` of 400 strings, 270 pixels tall, with its first row focused and the key pressed through `KeyPressQwerty`.

### A wheel turn bubbles through an `ILogicalScrollable` panel only over its own content, and never over the scroll bars

**Symptom:** A panel that implements `ILogicalScrollable` inside a `ScrollViewer` hears `PointerWheelChanged` on itself, as an `OnPointerWheelChanged` override, to tell a notch from a drag of the bar, and still mistakes one for the other. Over the bar it never hears the turn, so in a word-wrapped view a notch that reached the foot of the bar was taken for a drag to the end: rows 273-287 to 286-300 in one notch. And a turn that moved nothing left its note standing, so the next move of the bar was taken for a notch.

**Cause:** Bubbling, the turn reaches the panel only when the pointer is over the panel's own content, and then on its way up to `ScrollContentPresenter`. Unless the panel handles it, the presenter's `OnPointerWheelChanged` moves the offset, `Offset - delta * ScrollSize` for an `ILogicalScrollable`, read at the 12.1.3 tag, so a panel that leaves the move to the presenter has to pair a note of the turn with the offset write that follows. Over the scroll bars the event never routes through the panel, since the bars are the presenter's siblings in the `ScrollViewer`'s template; nor does it over empty space the panel does not hit-test. So no note is made there.

**Fix:** Take the turn as it tunnels through the `ScrollViewer`, and mark it handled:

```csharp
_viewer = this.FindAncestorOfType<ScrollViewer>();
_viewer?.AddHandler(PointerWheelChangedEvent, OnWheel, RoutingStrategies.Tunnel);   // OnWheel sets e.Handled
```

That gets every turn over the rows, over the bars and over any band below the last row, before the presenter. A bubbling handler on the panel, even one that marks the turn handled, never sees the bars or the space below the last row. Leave sideways turns to the presenter: a turn with no vertical part, and Shift with a purely vertical turn, which the presenter turns sideways. A touchpad's diagonal turn keeps its sideways part. Ctrl+wheel never arrives if the window zooms on the way down.

Measured on Avalonia 12.1.3 with the Semi theme, not reproduced here: in headless fixtures on the same pin, whose wheel cases go through Avalonia's input stack, and by hand on Linux (GNOME on Wayland, the application under Xwayland), over the rows and over Semi's auto-hiding bar, with and without word wrap. The application's own log of 1,577 scroll requests showed one row a notch, or two or three where notches came faster than a frame. The end was reached with no overshoot, and the bar's last notch stepped rather than jumped.

Measured here on Avalonia 12.2.2 and .NET 10, headless on Windows under the Fluent, Simple and Semi themes, alike. Over the panel's own content, its `OnPointerWheelChanged` override, a handler on the panel itself and a tunnelling handler on the `ScrollViewer` each heard the turn. Over the scroll bar, and below the last row the panel drew, only the `ScrollViewer`'s did.

⚠ **A tunnelling handler on the panel itself is no fix**: it heard what the override heard, and no more.

⚠ **Over the scroll bar, a turn left unhandled reaches the `ScrollViewer`'s handler twice**, the second time from the `ScrollContentPresenter`, so code that counts notches counts two. Marked handled, it came once.

⭐ **Checked by [`BNCQ3009`](../codequality.md#bncq3009)**, in Bennewitz.Ninja.CodeQuality: an override, or a handler the panel adds to itself, that sets something of the panel's own and leaves the turn unhandled, where the panel takes no turn as it tunnels through anything else. A panel that handles the turn itself is not reported.

### A `ScrollViewer` writes offsets back into an `ILogicalScrollable`, so not every offset write is the user

**Symptom:** A panel that reads every write of its `Offset` as the user scrolling acts on its own echoes and on the framework's coercions.

**Cause:** `ScrollContentPresenter` binds the scrollable's offset both ways, at 12.1.3 `Skip(1).Subscribe(x => scrollable.Offset = x)`, so a panel's own change of offset comes back to it as a write. The scroll viewer also writes offsets of its own: it coerces the offset to the range as the extent or the viewport changes, and it writes one when a tab's view is shown again, while the panel's data context is being updated.

**Fix:** Treat an offset write as a move of the bar, by thumb, track, automation or touch, and nothing else. Ignore a write made while the panel itself is changing, as on a data context update or its own move. Where the panel's receiver refuses a move, put the offset back.

Measured on Avalonia 12.1.3, headless, not reproduced here, across a whole application's test suite with the wheel taken out of offsets as the entry above takes it: with the panel ignoring the offset write made while its data context is being updated, 29 writes moved something, 28 of them a test setting the `ScrollViewer`'s `Offset` and one an automation peer's scroll percent; without that guard, 31. Touch still arrives as offsets, and no case covered it.

### From 12.2, `BringIntoView` on a control whose layout is not valid is heard later, and not inside the call

**Symptom:** A handler of `RequestBringIntoView` that knows its own requests by a flag set around the call takes them for somebody else's after the upgrade.

**Cause:** Read in the source at 12.2.2: with the control's measure and arrange valid, the event is raised at once. Otherwise the request is queued, and raised once a layout pass has made them valid. Before, it was raised at once either way.

**Measured**, by whether the handler ran inside the call:

| Asked | 12.1.6 | 12.2.2 |
|---|---|---|
| with a valid layout | inside | inside |
| after `InvalidateArrange()` on the control, outside any layout pass | inside | **after** |
| in a panel's `ArrangeOverride`, before it arranges the control | inside | **after** |
| in a panel's `ArrangeOverride`, once it has arranged the control | inside | inside |

**Fix:** Know a request by its `TargetObject` and `TargetRect`, not by when it comes.

Measured headless with Skia, on Windows and Linux, alike. The change was first reported of 12.2.1.

### In the tunnel phase, one element's handlers run last added first

**Symptom:** Two tunnelling handlers on one element: the one added second hears a key first, and when it marks the key handled the first never hears it. In a log view, PageUp and PageDown reached only the newest handler, while Home, End and the arrows, which it left unhandled, reached all of them.

**Cause:** Read in Avalonia's source at 12.1.3. `EventRoute.RaiseEventImpl` walks the route backwards for `RoutingStrategies.Tunnel` (`src/Avalonia.Base/Interactivity/EventRoute.cs`, lines 121 to 139), and an element's handlers sit in the route in the order they were added, so walking it backwards reverses them too.

**Fix:** Do not depend on the order of two handlers on one element. With `handledEventsToo: false`, the newest one decides for the rest.

Measured on Avalonia 12.1.3 and .NET 10, headless on Linux with Skia, not reproduced here, red in a headless fixture before the fix and green after it.

### `RemoveHandler` removes every subscription of an equal delegate

**Symptom:** A component that re-attaches its handlers to a control it already holds, adding the new ones and then disposing the old, ends up with none, and nothing says so. A tab shown a second time recorded none of its clicks.

**Cause:** Read in Avalonia's source at 12.1.3. `Interactive.RemoveHandler(RoutedEvent, Delegate)` walks the subscriptions and removes each whose `Handler == handler` (`src/Avalonia.Base/Interactivity/Interactive.cs`, lines 81 to 98), and a routed event's CLR `remove` goes there too, as `SelectingItemsControl.SelectionChanged`'s does (`src/Avalonia.Controls/Primitives/SelectingItemsControl.cs`, lines 175 to 179). Two delegates of one instance method on one target are equal, so removing the old subscription removes the new one as well.

**Fix:** Let go of what was attached before attaching again.

Measured on Avalonia 12.1.3 and .NET 10, headless on Linux with Skia, not reproduced here, both ways: handlers that were instance methods went deaf after a second attach, and a local function capturing a per-call local, which makes a delegate of its own on each call, survived it.

### Key bindings run before `KeyDown`, so a handler first on the key's route sees whether a command ran

**Symptom:** A window that records which command each key ran records one for a key that ran nothing: Escape, pressed to dismiss a context menu with no find bar open, was recorded as `CloseFind`, because the record took any key that matched one of the view's gestures. Asking the command's `CanExecute` from the key handler instead comes too late: `CloseFind`, having closed the bar, answers no.

**Cause:** `KeyboardDevice`, on the raw-key path, tries the key bindings of the focused element and its visual ancestors before it raises `KeyDown`, with the same `KeyEventArgs`, and `KeyBinding.TryHandle` marks the key handled only when its command could execute and did. So by the time any `KeyDown` handler runs, the binding has already run its command. Read with a decompiler in Avalonia 12.1.2's `Avalonia.Base` and `Avalonia.Controls`, not reproduced here.

**Fix:** Read `Handled` in a tunnelling `KeyDown` handler on the window, added with `handledEventsToo: true`, so that it is first on the key's route: it is true exactly when a binding ran a command.

### `KeyEventArgs` does not say that a held key repeats

**Symptom:** Something meant to happen once for each press happens again and again while the key is held.

**Cause:** A held key raises `KeyDown` each time it repeats, with no `KeyUp` between, and the event has nothing that tells a repeat from a press. Nor does the `PlatformKeyInfo` that 12.2 adds: on Windows it gives the scan code, the virtual key and the modifiers, and leaves out the flag Windows sends with a repeat.

**Fix:** Keep the keys that are down yourself: a `KeyDown` of one already there is a repeat, and `KeyUp` takes it out. Empty the set when the keyboard focus is lost, since the `KeyUp` then goes elsewhere.

Measured on Avalonia 12.2.2 on Windows, with a key's own messages sent to a window: three `KeyDown`s, alike in every property, then one `KeyUp`. On X11 a held `PageDown` did the same on 12.1.6, not reproduced here; read in the source at 12.2.2, Avalonia asks X11 for a repeat with no release between.

### A `ScrollContentPresenter` loses a wheel notch when an `ILogicalScrollable`'s position moved before it raised `ScrollInvalidated`

**Symptom:** One notch of the mouse wheel over a logically scrolled list does nothing.

**Cause:** Read in the source at 12.1.3, `Presenters/ScrollContentPresenter.cs`. `OnPointerWheelChanged` computes the new offset from the presenter's own cached `Offset`, `y += -delta.Y * ScrollSize.Height`, clamped to `Extent.Height - Viewport.Height`. The cache is refreshed only in `UpdateFromScrollable`, on `ScrollInvalidated`, and the presenter pushes an offset to the scrollable only when its own `OffsetProperty` changes (`GetObservable(OffsetProperty).Skip(1)`). So a scrollable whose position moved before it raised `ScrollInvalidated`, through a bound `StartIndex` in the case measured, gets a notch computed from the old offset; at a stale maximum the notch clamps to the same value, nothing changes, and the notch is lost. Not part of that reading: in a running application rendering runs at a higher priority than input, so the exposure is a headless test that turns the wheel straight after `RunJobs()`, or a scrollable whose own position lags.

**Fix:** Raise `ScrollInvalidated` when the scrollable's position changes.

Measured on Avalonia 12.1.3 with Avalonia.Headless 12.1.3 and Semi.Avalonia 12.1.0.1, headless on Linux, not reproduced here: a 300-line log was scrolled to its end, sent to its start with Home, and turned one notch down in the first `RunJobs()` that showed line 1, with no `ForceRenderTimerTick()` between. The notch was lost in 7 runs of 30, the presenter at 5454, which is 6000 − 546, each time. Waiting until the view model's first index agreed with the rows, pumping `RunJobs()` and `ForceRenderTimerTick()`, and then turning the wheel lost it in none of 15. A render tick alone was not measured.
