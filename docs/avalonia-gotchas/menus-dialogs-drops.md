# Menus, dialogs and drops

Adding a lesson? Start at the root, [Avalonia gotchas](../avalonia-gotchas.md).

### A tooltip covers its host's children, so set it once, on the parent

**Symptom:** Advice written for Avalonia 11.0 says a `ToolTip.Tip` on a parent does not show while the pointer is over one of its children, so markup sets the same tip again on every child. On 12.x that repetition does nothing, and a different tip on a child replaces the parent's while the pointer is over that child.

**Cause:** Since Avalonia 11.1.0, `ToolTipService` walks up from the element under the pointer to the nearest control with `ToolTip.Tip` set; 11.0 did not. Measured on 12.1.3, headless: with a tip on a `Border` only, the pointer over its child `TextBlock` opened the `Border`'s tip, and with a tip on both, the child's opened and the `Border`'s did not.

**Fix:** Set `ToolTip.Tip` once, on the element whose whole area should show it, and on a child only where that child should say something else.

⚠ **A tip that never opens still hides the ones above it.** The walk stops at the nearest tip that is not null. A child whose `ToolTipOpening` was cancelled showed nothing, and neither did its parent; an empty string opened, empty; a null tip let the parent's show. To show the parent's, clear the child's tip and do not cancel it.

`ToolTip.ShowOnDisabled` and `ToolTip.ServiceEnabled` are inherited, so they may be set once on a page. `Placement`, the offsets and the delays are not: they are read from the control that has the tip. Both measured on Avalonia 12.1.6 and 12.2.2, headless, on Windows and Linux.

### A tooltip placed above its control lies over it, and one placed below does at the window's lower edge

**Symptom:** With `ToolTip.Placement="Top"` the tip covers the upper part of its control. With `Bottom` it covers the
control only near the window's lower edge.

**Cause:** Read in the source at 12.2.2: where a popup does not fit, `ManagedPopupPositioner` turns its anchor and gravity over and adds the same offset, with the same sign. A tooltip's `VerticalOffset` is 20 unless set, which is right for one at the pointer and pushes any other 20 pixels down: a tip above its control, or one turned up, over it.

**Measured**, on a button 30 high and a tip 30 high in a window of 200:

| `VerticalOffset` | The button | The tip |
|---|---|---|
| 20, not set | 0 to 30, at the top | 50 to 80 |
| 20, not set | 170 to 200, at the lower edge | **160 to 190** |
| 0 | 170 to 200 | 140 to 170 |

**And by placement**, in the middle of a window and at each edge of it:

| `Placement` | Covers the control with 20 | With 0 |
|---|---|---|
| `Top`, and its two aligned to an edge | **everywhere but at the upper edge**, which turns it down | nowhere |
| `Bottom`, and its two | **at the lower edge** | nowhere |
| `Left`, `Right`, and their four | nowhere | nowhere |
| `Center`, `AnchorAndGravity` | everywhere | everywhere |

**Fix:** Set `ToolTip.VerticalOffset="0"` with a `Placement` above or below. `BNXQ1023` reports one without it. Any popup with an offset of its own turns the same way.

Measured on Avalonia 12.1.6 and 12.2.2, headless with Skia, on Windows and Linux, alike.

### A tooltip on a list covers the next row and takes the press meant for it

**Symptom:** With a tip on a `ListBox`, a click on a row below the pointer's first one selects nothing.

**Cause:** A tip opens at the pointer, 20 pixels below it, and stays there while the pointer moves over the same control. The next rows lie under it, and it takes the press.

**Measured**, with the pointer first on row 0: the tip lay over rows 1 and 2, and a press on row 2 left row 1 selected. Placed below the list, with no offset, it covered none, and each press selected its row.

**Fix:** `ToolTip.Placement="Bottom"` and `ToolTip.VerticalOffset="0"` on the list.

Measured on Avalonia 12.1.6 and 12.2.2, headless with Skia, on Windows and Linux, alike.

### A `ContextMenu` inherits its target's `DataContext`, and `ContextRequested` BUBBLES

**Symptom:** A context menu needs a command that lives outside the data context of the control it is attached to. The WPF habit is a `Tag` on the target plus a `PlacementTarget.Tag.Foo` walk.

**Cause:** This inverts the WPF workaround rather than merely differing from it. A WPF `ContextMenu` is not in the visual tree, so reaching outward costs that dance. In Avalonia the menu inherits the `DataContext` of the control it is set on, and the right-click **bubbles** from the child.

**Fix:** Hang the menu on an **ancestor** that still has the context you need and let the target sit inside it. No `$parent` cast, no `ElementName`, no `Tag`.

```xml
<!-- The menu lives on the wrapper, which still has the outer context.
     A right-click on the inner pane bubbles up to it. -->
<Border DataContext="{Binding Outer}">
    <Border.ContextMenu>
        <ContextMenu>
            <MenuItem Header="Outer command" Command="{Binding DoOuterThing}" />
        </ContextMenu>
    </Border.ContextMenu>
    <local:InnerPane DataContext="{Binding Inner}" />
</Border>
```

⛔ **The whole arrangement rests on one attribute's placement.** Moving `DataContext` up onto that ancestor — the tidying any reader would reach for — silently takes the outer commands away. With compiled bindings it is at least a build error rather than a null at runtime.

⚠ **Corollary: `IsVisible` belongs on the wrapper, not the inner control.** Left on the child, a collapsed pane is a *visible* host holding an invisible child — a live context menu floating over a pane that is not there.

### Avalonia 12 removed `DragEventArgs.Data` and `IDataObject`, so drop data comes through `DataTransfer`

**Symptom:** Drag-and-drop code written for Avalonia 11 does not compile: `DragEventArgs.Data`, `IDataObject` and `DataFormats.Files` are gone.

**Cause:** Avalonia 12 replaced the payload API. `DragEventArgs` carries an `IDataTransfer DataTransfer`, formats are `DataFormat` values such as `DataFormat.File`, and `DataFormats` survives only as an empty class marked `[Obsolete(..., true)]`, so any use of it is a compile error. Read in Avalonia's source at tag 12.1.3, and confirmed from the metadata of the 12.1.3 assemblies.

**Fix:** Read dropped files through the extension method:

```csharp
private void OnDrop(object? sender, DragEventArgs e)
{
    if (e.DataTransfer.TryGetFiles() is { } files)
    {
        // files is IStorageItem[]
    }
}
```

`DataTransferExtensions.TryGetFiles` returns `IStorageItem[]?`, and `AsyncDataTransferExtensions.TryGetFilesAsync` does the same for an `IAsyncDataTransfer`.

### A `SplitView` closes its overlay pane on Escape only when focus is inside it

**Symptom:** A `SplitView` in `Overlay` or `CompactOverlay` mode, opened from a button or a view-model outside it, ignores Escape, though a click outside the pane closes it.

**Cause:** `SplitView.OnKeyDown` closes an overlay pane on Escape, and has since 11.0.0, but a key reaches it only when the focused element is inside the `SplitView`, in its pane or its content. With focus outside it, or on nothing, the key never arrives. The click takes another route: while the pane is open, the `SplitView` listens for pointer releases on the whole window. Measured on 12.1.3, headless, with a real key press and `IsPaneOpen` bound two-way to a view-model: with focus on a button in the pane or in the content, Escape closed the pane in both overlay modes, and the view-model followed. With focus on a button outside the `SplitView`, or on nothing, it stayed open, and a pointer released on the content closed it.

**Fix:** Move focus into the pane when it opens, or close it from a tunnelling `KeyDown` handler on the window, which sees the key wherever focus is. `SetCurrentValue` is what the `SplitView` itself uses, so a binding on `IsPaneOpen` keeps working:

```csharp
AddHandler(KeyDownEvent, (_, e) =>
{
    if (e.Key == Key.Escape && split.IsPaneOpen)
    {
        split.SetCurrentValue(SplitView.IsPaneOpenProperty, false);
        e.Handled = true;
    }
}, RoutingStrategies.Tunnel);
```

### A dialog shown with `ShowDialog` takes Enter for its own default button, never its owner's, and is listed in its owner's `OwnedWindows` while open

**Symptom:** A test of a modal dialog has to find the dialog, know when it has closed, and know where a key pressed on it goes. The owner's default button, which had focus before the dialog opened, looks as though it might take the dialog's Enter.

**Cause:** Not read in the source. Measured: a dialog shown with `ShowDialog` over a shown window is listed in that window's `OwnedWindows` and reports `IsDialog` while it is open, and the task `ShowDialog` returns completes as the dialog closes. Enter on the dialog presses the dialog's own default button, never the owner's, though the owner's had focus.

**Fix:** Find the dialog through its owner's `OwnedWindows`, check `IsDialog`, press keys on the dialog itself, and await the task `ShowDialog` returned to know that it closed. The owner's default button needs no guard against the dialog's Enter.

Measured on Avalonia 12.1.3 and .NET 10, headless on Windows 11, not reproduced here.

### Dragging a `ToggleSwitch`'s knob changes it without a click, so its `Command` never runs

**Symptom:** A `ToggleSwitch` whose `Command` applies the change it shows turns on or off when its knob is dragged, and the command never runs, so the switch shows a state nothing applied. A UI Automation test that toggles the switch passes either way.

**Cause:** A drag of the knob sets `IsChecked` through `SetCurrentValue`, with no click (`ToggleSwitch.cs`, lines 227 to 252, at 12.1.3), and a `Command` runs only on a click. UI Automation's `Toggle` clicks the switch, so the command runs there, and the drag is never tested.

**Fix:** Act on the switch's state, through `IsCheckedChanged`, not on its click, and test the drag headless, each way, beside a tap.

Measured on Avalonia 12.1.3 with Semi.Avalonia 12.1.0, headless, not reproduced here: wired through `IsCheckedChanged`, a test that drags the knob each way and taps the switch held, and with the `Command` put back it failed at the drag. The drag that found it was made with real pointer input.

⭐ **Checked by [`BNXQ1013`](../xamlquality.md#rules)**: every `ToggleSwitch` with a `Command`, in its own markup or from a style or theme in the scan. Measured here for the rule on 12.1.3, headless under Simple and Semi: a drag checked the switch and ran no command, and a click ran it.
