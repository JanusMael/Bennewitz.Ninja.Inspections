# Measure and arrange

Adding a lesson? Start at the root, [Avalonia gotchas](../avalonia-gotchas.md).

### A `MeasureOverride` decision taken from the template's inner layout is not revisited when content inside the template changes and the control's desired size does not

**Symptom:** A control that decides something in `MeasureOverride` from how its template's parts measure keeps its first decision after the content inside the template changes, as long as the control's own desired size does not change.

**Cause:** Inferred: `ChildDesiredSizeChanged` stops climbing where a desired size stops changing, and the template's star column absorbs the change, so the control's measure is never invalidated.

**Fix:** Invalidate the control's measure when the part changes size. In the case measured, `PART_ScrollViewer.SizeChanged` calls `InvalidateMeasure()` when the width changes. The second pass moves nothing.

Measured on Avalonia 12.1.3 with Avalonia.Headless 12.1.3 and Semi.Avalonia 12.1.0.1, headless on Linux with Skia, not reproduced here: a floor the control kept for the typed text never ran, and the text was 0 px wide in a box 624 wide. A fixture in which the box grew hid it.

### Measuring the template again inside one `MeasureOverride`, after changing a descendant's `MaxWidth`, changes nothing unless every visual ancestor between them is invalidated too

**Symptom:** A control's `MeasureOverride` measures its template, changes the `MaxWidth` of an element inside it, and measures the template again, and the second measure does nothing.

**Cause:** Inferred: only the descendant's measure is invalidated, and the ancestors between it and the control, still valid, return at once for the same constraint.

**Fix:** Invalidate the measure of every visual ancestor between the descendant and the control before measuring again.

Measured by mutation on Avalonia 12.1.3 with Avalonia.Headless 12.1.3 and Semi.Avalonia 12.1.0.1, headless on Linux with Skia, not reproduced here.

### One throw from `MeasureOverride` or `ArrangeOverride` stops all later layout in that window, a resize included

**Symptom:** After a control's layout override throws once, nothing in its window is measured or arranged again. A control invalidated afterwards keeps its old size and place, the one that threw included, and resizing the window changes nothing. The exception reaches `Dispatcher.UnhandledException` once, so an application whose handler logs it and marks it handled carries on with a window that no longer lays out, and a log line is the only sign.

**Cause:** Not read in the source. Measured: the layout pass that threw is the last one that window runs.

**Fix:** Keep code that can fail on input out of `MeasureOverride`, `ArrangeOverride` and `Render`. Where an override must call out, catch at that boundary and log; a panel that tells its view model its bounds is the usual way in.

Measured on Avalonia 12.1.3 and .NET 10.0.14, headless with headless drawing, on Linux and here on Windows 11, each case twice in its own process with the same result: a `StackPanel` in a 400×300 window held a control that throws `FileNotFoundException` once from `ArrangeOverride` and a control that counts its passes. Before the throw, invalidating the counting control arranged it again, 1 to 2. After it, neither control was arranged again: invalidating either, and widening the window to 500, left both at 2. The same with `MeasureOverride` throwing: neither control was measured or arranged again. Not checked in a running application on a real platform. Two more results, measured headless on Linux and not reproduced here: a window opened after the throw laid out normally, and an explicit `UpdateLayout()` on a control of the stuck window forced a pass; and a throw from `Render`, drawn with Skia, stopped that window drawing.

### Moving a control from one shown window to another in one go throws in the layout pass of the window it left

**Symptom:** A control removed from a panel in one shown window and added to a panel in another, with no dispatcher jobs run between, throws when the jobs next run: the layout pass of the window it left raises `ArgumentException: Attempt to call InvalidateArrange on wrong LayoutManager.` A plain `TextBlock`, a plain `Button` and a `Button` subclass all do it.

**Cause:** Not read in the source. Measured: the throw comes from the window the control left, and only when the remove and the add fall in one run of the jobs.

**Fix:** Let the dispatcher's jobs run between the remove and the add; measured, that throws nothing.

Measured on Avalonia 12.1.3 with Semi.Avalonia 12.1.0, headless, not reproduced here.

### A clip pushed in `Render` smooths its edges, and `ClipToBounds` cuts at whole pixels

**Symptom:** A control that draws inside `using (context.PushClip(new Rect(Bounds.Size)))` matches another control pixel for pixel in a window's corner, and has other edges in a flyout or a drawer, where the layout put it at a fraction of a pixel.

**Cause:** Read in the source at 12.2.2: a rectangle pushed in `Render` is kept as a rounded one, which Skia clips with antialiasing. `ClipToBounds` clips a plain rectangle, without it.

**Fix:** Let the control clip by `ClipToBounds`, as `ClipToBoundsProperty.OverrideDefaultValue<T>(true)` in its static constructor, and push a clip only for a region that is not its bounds.

**Any clip changes a curve inside it too.** Where an icon's curve has control points outside the clip, its edge differs by a few pixels from the same icon drawn with none, as against one in a `Viewbox`, which clips. Why Skia does that was not read.

Measured on Avalonia 12.1.6 and 12.2.2, headless with Skia, on Windows and Linux, alike, at scales of 1 and 1.5 and sizes of 12 to 24:

| Compared | At a whole pixel | At 0.25 or 0.5 of one |
|---|---|---|
| A pushed clip with `ClipToBounds` | the same | a shape that reaches its box differs along its edges, by 24 to 95 of 255 |
| A pushed clip with none, a thermometer icon | 1 to 4 pixels differ, by up to 32, at 14, 18, 20, 22 and 24 and a scale of 1; none at 12 and 16 | |

⚠ A test that compares pictures needs a case at a fraction of a pixel, or it cannot see the first.

### `InvalidateVisual()` inside `Render` throws "Visual was invalidated during the render pass"

**Symptom:** An `InvalidOperationException` out of a control's `Render`, often far from any `InvalidateVisual()` you wrote.

**Cause:** `CompositingRenderer.AddDirty` and `RecalculateChildren` throw while the pass runs. So whatever `Render` reaches counts: setting a property registered with `AffectsRender`, or raising an event whose listener asks for a repaint.

**Fix:** Work out the state before `Render`. Where the drawing itself finds that another is needed, post it: `Dispatcher.UIThread.Post(InvalidateVisual)`. Posted once from the first `Render`, it ran a second time and nothing threw.

Measured on Avalonia 12.1.6 and 12.2.2, headless with Skia, on Windows and Linux, alike.

### The first `LayoutUpdated` comes before `Loaded`, inside `Show()`

**Symptom:** Work that waits in `LayoutUpdated` for `IsLoaded` is not done when the window opens. It is done at some later layout, such as the first resize, or never.

**Cause:** `Loaded` is posted to the dispatcher, at `DispatcherPriority.Loaded`, and the first layout runs inside `Show()`.

**Measured** order: `LayoutUpdated` with `IsLoaded` false, `Show()` returned, `Loaded`.

**Fix:** Try it from both events.

Measured on Avalonia 12.1.6 and 12.2.2, headless with Skia, on Windows and Linux, alike.
