# Avalonia + .NET 10 gotchas

<!-- lessons-list name="Avalonia gotchas" entries="^### " -->

Foot-guns measured while building Avalonia applications, recorded so the next contributor — or the
next AI session — does not rediscover them. Each entry gives the symptom, the cause, and the fix.

Scope is Avalonia 12 on .NET 10, plus Semi.Avalonia wherever a theme is involved.

Its companion is [ai-drivable-ui.md](ai-drivable-ui.md), the method for making a desktop UI that an
agent can drive and verify through its automation tree.

⭐ **This is the one living copy, and what other repositories learn comes back here.** It belongs to
[Bennewitz.Ninja.Inspections](https://github.com/JanusMael/Bennewitz.Ninja.Inspections). Send a new
foot-gun, or a correction to an entry, to the session working in that repository by message (it
answers as `XamlQuality`), with the versions and the measurement or source that show it. When no
such session is running, open an issue there instead. A claim is checked before it lands, or its
entry says it was not reproduced here, and the sender hears the outcome. Keep no copy elsewhere; cite
this file by path or URL.

⭐ **An entry that can be checked mechanically belongs as a RULE in this library, not as prose
here.** `BNXQ1004`, `BNXQ1005` and `BNXQ1010` began as entries below. `BNXQ1001` and `BNXQ1002` began as guards
hand-rolled in application test suites, and each turned out to be stricter than the guard it
replaced in ways nobody predicted. Prose is for what a markup scan cannot see — template
internals, runtime behaviour, platform differences. When an entry becomes checkable, promote it
and leave a line here pointing at the rule id.

⚠ **This document is Avalonia-specific; the library hosting it deliberately is not.** The rules read
markup as XML and work against WPF and MAUI just as well — see the [README](../README.md). Keeping
framework-specific notes beside framework-neutral code is a deliberate split, not an oversight.

---

## XAML / layout

### `Orientation="Horizontal" StackPanel` doesn't constrain children — `TextWrapping="Wrap"` never engages

**Symptom:** Long text overflows the right edge of a horizontal `StackPanel` even with `TextWrapping="Wrap"` set on the inner `TextBlock`.

**Cause:** `StackPanel.MeasureOverride` passes `double.PositiveInfinity` in its stack direction (horizontal in this case). The child receives infinite available width during measure, so wrapping never has a width to wrap against.

**Fix:** Use `DockPanel LastChildFill="True"` instead. Dock the bullet glyph (or icon) `Left`, the wrappable text takes the constrained remaining width.

```xml
<!-- BAD: text overflows -->
<StackPanel Orientation="Horizontal" Spacing="6">
    <TextBlock Text="•" />
    <TextBlock Text="long text..." TextWrapping="Wrap" />
</StackPanel>

<!-- GOOD: text wraps -->
<DockPanel LastChildFill="True">
    <TextBlock DockPanel.Dock="Left" Text="•" Margin="0,0,6,0" />
    <TextBlock Text="long text..." TextWrapping="Wrap" />
</DockPanel>
```

Same caveat applies to `Orientation="Vertical" StackPanel` in the vertical direction — child gets infinite available height. Less commonly a problem because vertical scrolling is the usual escape hatch.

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

### XML-comment double-dash (`--`) breaks AXAML

**Symptom:** Build fails with `Avalonia error AVLN1001: An XML comment cannot contain '--'`.

**Cause:** XML 1.0 disallows `--` inside `<!-- ... -->`. Easy to hit when writing comment text that mentions a CLI flag (`--showAllNew`).

**Fix:** Reword to avoid the literal `--`. e.g. "the showAllNew flag" instead of "the `--showAllNew` flag".

### `IsVisible="False"` collapses to zero space inside `StackPanel`

This one is GOOD — it's how the nav-tree icon column hides on sub-items without leaving an indent. Documented here so contributors don't reach for `Visibility=Collapsed` (WPF idiom) which doesn't exist in Avalonia.

```xml
<!-- Hides the icon column AND collapses width to zero -->
<TextBlock Text="{Binding Icon}"
           IsVisible="{Binding IsTopLevel}"
           Width="18" />
```

### A height or a width of `Auto` does not build, and `NaN` is what says it

**Symptom:** `Height="Auto"` on a control, or a style's setter with `Value="Auto"`, fails to build with `AVLN1000: The input string 'Auto' was not in a correct format.`

**Cause:** `Width` and `Height` are plain numbers whose default, `NaN`, means "as the content asks". `Auto` belongs to a `Grid`'s row and column definitions, not to a control's size.

**Fix:** Leave the property out. Where a style must undo a size another style gives, set it to `NaN`: a `Border` styled 40 high went back to its content's 17.

Measured on Avalonia 12.1.6 and 12.2.2, in a build on Windows, and headless through the runtime loader on Windows and Linux, alike.

### A hidden control keeps the `Bounds` it was last arranged at, and so does every child of a hidden parent

**Symptom:** A check that walks `GetVisualDescendants()` and reads each control's `Bounds`, such as a detector for controls that overflow their parent, reports a hidden control where it used to be. A bar centred while the window was 1000 wide, then hidden, is reported at `425..575` inside a parent 480 wide once the window is resized.

**Cause:** Layout sets `Bounds` in `ArrangeCore`, and only while the control is visible. Hiding it resets its desired size, not its `Bounds`, which keep the last arranged rectangle until the control is shown and arranged again. The children of a hidden parent are not arranged either, and their own `IsVisible` stays `true`. Measured on 12.1.3, headless: a `ProgressBar` with `MinWidth="150"` and `HorizontalAlignment="Center"` sat at `425..575` in a window 1000 wide, stayed there when hidden and after the window was resized to 480, and moved to `165..315` when shown again. Inside a hidden `Border` it also stayed at `425..575`, with `IsVisible` `true` and `IsEffectivelyVisible` `false`.

**Fix:** Skip a control whose `IsEffectivelyVisible` is `false` before reading its `Bounds`. Checking `IsVisible` misses the children of a hidden parent.

### A hit-test answers from the last frame drawn, so right after a layout change it finds what was there before

**Symptom:** A control is shown that pushes others aside, layout is run, and `InputHitTest` at the centre of the control's new bounds returns the control that used to be drawn there. The control's `Bounds` have moved already. Code that hit-tests to learn what a click would reach is told the old answer. Before a window's first frame, a hit-test finds nothing at all.

**Cause:** `InputHitTest` asks the renderer, through `GetVisualAt` and the presentation source's `HitTester`, and the renderer tests each composition visual against its readback: the transform and bounds it had in the frame last composed. `CompositionTarget.HitTestVisual` passes over a visual with no valid readback, or whose last bounds miss the point. Layout moves the controls at once; their composition visuals take the new layout only in the UI thread's render pass, which runs as a dispatcher job, and their readback moves only when the compositor renders the frame that pass committed. Before its first frame a visual has no draw list, and `CompositionDrawListVisual.HitTest` never hits a visual without one. The headless platform renders only at the ticks of a `DispatcherTimer` a frame apart (`HeadlessRenderTimer`), so whether a frame has come by the time a test hit-tests depends on how long the test took to get there. Read in the source at 12.1.3.

Measured on Avalonia 12.1.3 with the Fluent theme: a bar 60 tall was shown in an `Auto` row above a pane, `UpdateLayout()` was called, and the bar's centre was hit-tested.

- Headless with Skia: the pane at once, in 30 rounds of 30; after `Dispatcher.UIThread.RunJobs()`, still the pane in 8 of 10; after `AvaloniaHeadlessPlatform.ForceRenderTimerTick()` with no `RunJobs()` before it, still the pane in 10 of 10, and after a second tick; after `RunJobs()` and then a forced tick, or after `CaptureRenderedFrame()` alone, the bar, in 10 of 10 each.
- Headless, under Semi.Avalonia 12.1.0 and Avalonia.Themes.Fluent 12.1.3, not reproduced here: `InputHitTest` right after `Show()` and `RunJobs()` found nothing, in a test that passed in one checkout and failed, 16 ms long, in a copy at another path. A transparent `Border` 120 by 40 was then hit-tested at its centre right after `Show()`, each order 5 times, each in a fresh process. At `Fps = 1`, where the platform's own timer cannot come due within a run, `RunJobs()` and then a forced tick found it in 5 of 5, with or without a `RunJobs()` after the tick; nothing, `RunJobs()` alone, the tick alone, and the tick and then `RunJobs()` found it in 0 of 5 each. At the default 60, `RunJobs()` alone and the tick and then `RunJobs()` also found it in 5 of 5, because each run took 150 to 260 ms from `Show()` and the platform's timer came due inside `RunJobs()`.
- On a real window on Windows, in Windows Sandbox with the host's GPU shared, in one run: the pane at once and after a `RequestAnimationFrame` callback, in 10 of 10; the bar 50 ms after that callback, in 10 of 10.

**Fix:** Hit-test only once the next frame has been composed. In a headless test, draw one first: `CaptureRenderedFrame()`, or `Dispatcher.UIThread.RunJobs()` and then `AvaloniaHeadlessPlatform.ForceRenderTimerTick()`. Neither alone is enough: the forced tick composes only what the UI thread's render pass has committed, and that pass runs as a dispatcher job. On a real window a `RequestAnimationFrame` callback is still too early, so poll the hit-test, with a deadline, until it answers what the layout says is there. Where the question is only where layout put a control, ask the layout, through `Bounds` or `TranslatePoint`, not a hit-test.

⚠ **The same holds for anything a control records as it draws.** A test that reads what a renderer drew, with no frame drawn since the change, reads the frame before it. `PerTest` isolation hides it, because a new application's first commit is never held back (`MediaContext.CommitCompositorsWithThrottling`), so the record is never empty. With one application for every test, the last test's commit may still wait for a tick. Measured elsewhere, not reproduced here: such a test failed 3 runs of 6 under WSL 2 and none of 5 on Windows at the default 60 ticks a second, and 4 of 4 on both at `Fps = 1`, which makes a low rate a way to find them. At a low rate, wait in real time, with `await Task.Delay(50)`; pumping `RunJobs()` for as long is not enough, since the dispatcher looks at its timers only after it has run a job.

### There is no automatic LAYOUT CLIP — a control too big for its slot is laid out anyway, and whether it is *drawn* depends on the container

**Symptom:** a child inside a `Grid` row or column smaller than the child wants does not disappear. Depending on what is above it, it is either painted on top of its neighbours or invisible-but-still-present — and in both cases it keeps its full size in the automation tree, so a UI test or a screen reader sees a pane the user cannot.

**Cause:** WPF arranges such a child at the size it asked for and then **clips it to the slot** — `FrameworkElement.ArrangeCore` raises `needsClipBounds`, `GetLayoutClip` returns the slot rectangle. Avalonia has no equivalent step. Its substitute is `ClipToBounds`, which is opt-in per control, and **the defaults are not the ones a WPF developer would guess**:

| Defaults `ClipToBounds="True"` | Defaults `"False"` |
|---|---|
| `ContentControl` — so every `UserControl` and every `ListBox` | `Control`, `Border`, `Grid` and the panels |

So the same over-sized child paints over its neighbours inside a `Border`, and is contained inside a `UserControl`. There is no single answer to "will I see it".

Read in the source at 12.1.3, the `True` is `TemplatedControl`'s, which `ContentControl` inherits, so every templated control clips, a `CheckBox` and an `ItemsControl` among them, as the entry on an adorner whose root has a `Margin` says.

**Two details that make the numbers confusing:**

- **The overflow is CENTRED on the slot, not spilled downward.** A 50-high child in a zero-high row reports `Bounds.Top = -25`, height 50 — 25 above and 25 below. A measurement that looks like it straddles a boundary probably is.
- **`ClipToBounds` does not touch the automation tree.** Clipping is a render concern. The clipped child's `AutomationPeer.GetBoundingRectangle()` still reports the full 50.

**Fix:** `IsVisible`, which WPF never needed — it removes the element from layout *and* from the automation tree together, which clipping does not. Bind it alongside whatever zeroes the row.

```xml
<!-- The row height alone is not enough: the child's own MinHeight overrides it. -->
<RowDefinition Height="0" />
...
<local:SomePane Grid.Row="3" IsVisible="{Binding #TheSplitter.IsVisible}" />
```

⭐ **The statically-decidable half of this is [`BNXQ1004`](xamlquality.md#rules)** — a control declaring a `MinHeight`/`Height` larger than the FIXED `Grid` row or column it sits in. The rule stops there on purpose: a `*` row resolves against its siblings and `Auto` against content, so neither is knowable from markup, and whether anything clips depends on a container type a scan cannot identify once a consumer's own control is involved. Everything in this entry beyond that one check is why the prose stays.

⭐ **The fix above has a check of its own, [`BNXQ1008`](xamlquality.md#rules)** — a control that asks for no size, in a fixed row or column of no size, with nothing hiding it. Measured on 12.1.3, such a `Button` is arranged 0 tall and stays in the automation tree, and a `TextBox` there is arranged at its theme's minimum over its neighbours. A row whose size is bound, as a collapsing pane's usually is, is named in the rule's `Skipped` rather than decided.

Do **not** reach for `ClipToBounds="True"` across the tree. It costs a clip push per element, it leaves the automation half of the problem untouched, and it re-hides the class of bug you just gained the ability to see.

**The reframe, which is the reason this is worth fixing rather than papering over:** WPF's layout clip was silently rescuing layouts that were already wrong. A port does not create these — it surfaces them. So the answer is usually to fix the layout, not to restore the net.

> **⚠ The trap underneath this one, and it is the expensive part.** `Visual.Bounds` and an automation peer's bounding rectangle are **not the same object**, and it is very easy to assert on one while reasoning about the other. This entry exists because a port measured a 50px overlap through UI Automation, reasoned about it as layout, and concluded the pane was painting over its neighbours. It was not — a `UserControl` was clipping it. The defaults table above is what to expect; *which object you interrogate* is what actually decides the answer.

<sub>Measured on Avalonia 12.1.2, .NET 10, in a WPF→Avalonia port (`LayoutClipFixture`, 10 tests). The `ClipToBounds` defaults, the centring and the automation bounds are captures and peer reads under the **headless** platform — Avalonia's own peers, not the Windows UIA provider; the original field measurement came through real UIA and agreed. The WPF half is stated from `ArrangeCore`'s documented behaviour and is **not** measured here.</sub>

### `MaxHeight` on what a template shows cuts it off, and the page's scroller cannot reach the rest

**Symptom:** The last rows of an editor or a list cannot be reached. The page's scroll bar is at its end, and nothing shows that more exists.

**Cause:** `MaxHeight` limits what the control asks for, and does not scroll. The page's `ScrollViewer` is told the limited height, so its extent ends there, and what the control lays out below that is outside it.

**Measured**, with ten rows of 50 in a page's `ScrollViewer`, everything scrolled to its end, in a window 150 tall:

| The template's root | The page's extent | The last row |
|---|---|---|
| the rows alone | 500 | reached |
| the rows, a `Border` or a `StackPanel` with `MaxHeight="200"` | 200 | **400 down, not reached** |
| a `ScrollViewer` with `MaxHeight="200"` around the rows | 200 | reached |

**Fix:** Put the `MaxHeight` on a `ScrollViewer`, or leave it out.

⚠ **The tree does not show it.** The rows are there, with bounds and names, so a test that finds the last row passes. Compare its position with the window's, once everything is scrolled to its end. A quick look: a page that has `MaxHeight` on its templates and one vertical scroller has this.

Measured on Avalonia 12.1.6 and 12.2.2 and .NET 10, headless on Windows with the Simple theme, twice on each, alike.

### Two `TextBlock`s in different fonts do not share a baseline, but the `Run`s of one `TextBlock` do

**Symptom:** A label and a value side by side, each in its own vertically centred `TextBlock` with a different `FontFamily`, sit visibly off one line.

**Cause:** Centring aligns each block's box, and different fonts put the baseline at different heights in the box. Measured on 12.1.3 with Skia on Windows, at 14 px: Segoe UI's baseline and Consolas's sat 1.51 px apart. The `Run`s of one `TextBlock` are laid out on one line with one baseline, whatever their fonts.

**Fix:** Put both in one `TextBlock` as `Run`s, each with its own `FontFamily`. `Run.Text` takes a binding.

```xml
<TextBlock>
    <Run Text="Label: " />
    <Run Text="{Binding Value}" FontFamily="Consolas" />
</TextBlock>
```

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

### A `TextBlock`'s `LineHeight` centres the glyphs in the taller line; `LineSpacing` puts the extra below

**Symptom:** Text given a `LineHeight` above its face's natural height to fit a row pitch sits lower in each line than expected, or higher than text laid out with `LineSpacing`. A comment that says `LineHeight` adds the extra below the glyphs is wrong.

**Cause:** Measured, not read in the source: `LineHeight` makes each line box that tall and centres the glyphs in it, half the extra above the baseline and half below. `LineSpacing` adds its amount below each line, the last line included, and leaves the baseline where the face puts it. Either way the layout is as tall: each line grows by the extra.

**Fix:** Choose by where the text should sit. `LineHeight` set to the pitch keeps each line's text centred in the pitch; `LineSpacing` set to the pitch less the natural height keeps it at the top of each line, as text at the natural height would be.

Measured on Avalonia 12.1.3, headless with Skia drawing, on Linux in JetBrains Mono at 12 pt, a natural line of 15.84 with its baseline at 12.24: `LineHeight` 20 gave lines of 20 with the baseline at 14.32, 2.08 lower, half the 4.16 extra; `LineSpacing` 4.16 gave lines of 20 with the baseline still at 12.24, and five wrapped lines took 100. Here on Windows, each twice, a three-line `TextBlock` at 16 px in Consolas and in Cascadia Mono: `LineHeight` at the natural height plus 4 moved every baseline down by 2, from 13.25 to 15.25 in Consolas, and `LineSpacing` 4 left it at 13.25; both made each line 4 taller and the layout 12 taller.

### A `Border`'s translucent stroke lies half over its own `Background` and half over what is beneath it

**Symptom:** A contrast figure worked out for a `Border`'s translucent `BorderBrush` composited over the border's `Background` disagrees with the pixels drawn. A stroke of black at 0.87, `#DD000000`, over a yellow row's fill drew `#121102`, where the ink over the fill alone gives `#221F00`.

**Cause:** The background is drawn only to the middle of the stroke, so the inner half of the stroke lies over the `Background` and the outer half over whatever is beneath the border. Avalonia's own documentation of `BackgroundSizing.CenterBorder` says the background is visible underneath half of the border where the border is translucent. Inferred from the pixel, not read in the source: `CenterBorder` is `Border`'s default at 12.1.3.

**Fix:** Score a translucent stroke over both grounds, the `Background` and what lies beneath the border, and take the worse. An opaque stroke reads the same either way.

Measured on Avalonia 12.1.3 with Avalonia.Headless 12.1.3 and Semi.Avalonia 12.1.0.1, headless on Linux with Skia, not reproduced here: a plain `Border` with `BorderThickness="0,1,0,0"` and `BackgroundSizing` unset, its `BorderBrush` `#DD000000`, its `Background` a yellow row's fill, over a window ground of `#17151C`. The stroke drew `#121102`: the ink over the fill at an alpha of `0x80`, over the ground.

### A gradient's `Transform` turns about the filled shape's corner, not about 0,0, unless `TransformOrigin` says so

**Symptom:** A gradient copied from an SVG, with its points in pixels and its `gradientTransform` as the brush's `Transform`, is drawn in the wrong place or as one flat colour. Nothing is logged.

**Cause:** Read in the source at 12.2.2: points in pixels are used as they are, in the geometry's own coordinates, but a relative `TransformOrigin` is worked out from the bounds of the shape being filled. Left out, it is relative, `0%,0%`: the shape's top left corner. An SVG's transform turns about 0,0.

**Fix:** Write `TransformOrigin="0,0"`, which markup reads as pixels. In code, `new RelativePoint(0, 0, RelativeUnit.Absolute)`, and not `RelativePoint.TopLeft`, which is relative.

Measured on Avalonia 12.1.6 and 12.2.2, headless with Skia, on Windows and Linux, alike: a black to white gradient from 0 to 200, halved by its transform, in a shape from 50 to 150. At 75 it should be at three quarters, 191 of 255:

| `TransformOrigin` | Drawn at 75 |
|---|---|
| left out, in markup, on a `LinearGradientBrush` or as `RelativePoint.TopLeft` | **129** |
| `0,0` in markup, or absolute in code | 193 |

⚠ One point in the middle of a soft gradient may not tell right from wrong. Compare a second one near its edge.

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

---

## Styling / theming

> The first two entries below are the *value-precedence* traps that make a correct-looking style silently do nothing.

### A local value OUTRANKS every Style setter — a styled property must not also be set as an attribute

**Symptom:** A conditional class (`Classes.foo="{Binding Bool}"`) is applied correctly and the selector matches, but the visual never changes. Selector specificity, `!important`-style tricks, and reordering all fail to help.

**Cause:** Avalonia's value precedence, as `BindingPriority` orders it at 12.1.3, is **Animation > LocalValue > StyleTrigger > Template > Style > Inherited**, then the property's default: a style whose selector has an activator, such as a class or a pseudo-class, sets at `StyleTrigger`, and one without at `Style`, as the next entry shows. A control theme's setter is at `Style` as well, so it beats an inherited value: in a window with a `FontSize` of 30, a control whose theme sets 12 has 12, and one whose theme sets none has 30. Writing `BorderBrush="Transparent"` as an *attribute* sets a **LocalValue**, which beats **every** Style setter regardless of selector. The style isn't losing on specificity — it's outranked by category, so it can never win.

This is the same priority rule that forces `MarkdownBodyView` to re-colour Markdown.Avalonia's output with a tree-walk: the package writes `Foreground` inline at LocalValue priority, so no Style setter can override it.

**Fix:** Put **both** states in styles. The element declares no attribute for that property; the default comes from a base-class style and the active state from a more specific one.

```xml
<!-- BAD: BorderBrush="Transparent" below is a LocalValue, so it outranks the
     setter above no matter what. The orange can never appear. -->
<StackPanel.Styles>
    <Style Selector="Border.nav-filter">
        <Setter Property="BorderBrush" Value="#FFF57C00" />
    </Style>
</StackPanel.Styles>
<Border Classes.nav-filter="{Binding FilterFromNavigation}"
        BorderBrush="Transparent"
        BorderThickness="2" />

<!-- GOOD: default AND active both come from styles -->
<StackPanel.Styles>
    <Style Selector="Border.filter-frame">
        <Setter Property="BorderBrush" Value="Transparent" />
    </Style>
    <Style Selector="Border.filter-frame.nav-filter">
        <Setter Property="BorderBrush" Value="#FFF57C00" />
    </Style>
</StackPanel.Styles>
<Border Classes="filter-frame"
        Classes.nav-filter="{Binding FilterFromNavigation}"
        BorderThickness="2" />          <!-- BorderThickness is fine: no style sets it -->
```

Note `BorderThickness` may stay an attribute — nothing styles it, so there's no conflict. The rule is only about properties a style also sets. Keeping a constant thickness with a transparent default is what stops the layout shifting when the frame appears.

Working reference: `Button.hint-segment` / `.active` in `GuidedRuleBuilderView.axaml` — its default `Background="Transparent"` is a *Style setter*, which is exactly why its conditional `.active` override works.

### A `TemplateBinding` is held at `Template` priority: a conditional style aimed at the part beats it, an unconditional one does not

**Symptom:** A style aimed into a control's template at a named part, such as `MyControl /template/ Border#Part` setting the part's `Background`, changes nothing where the template gives the part that property by `TemplateBinding`. The same style with a class or a pseudo-class in its selector, `MyControl.marked /template/ Border#Part` or `MyControl:focus /template/ Border#Part`, applies.

**Cause:** Read in Avalonia's source: `BindingPriority` orders Animation, LocalValue, StyleTrigger, Template, Style and Inherited, `StyleTrigger`'s own remark being a `:pointerover` that overrides a template's background, and `StyleInstance` gives a style `StyleTrigger` priority when it has an activator and `Style` otherwise. The template's binding holds the part's value at `Template`, so an unconditional style, at `Style`, sits below it, and a conditional one, at `StyleTrigger`, above it.

**Fix:** Make a style that must beat the template's binding conditional, with a class or a pseudo-class; that is how WPF's trigger that paints a part by name ports. Semi's own `TextBox` does so: its `^:focus /template/ Border#PART_ContentPresenterBorder` setter beats the template's `BorderBrush="{TemplateBinding BorderBrush}"`.

Measured on Avalonia 12.1.3 with Avalonia.Headless and Skia, and Semi.Avalonia 12.1.0.1, dark variant, headless on Linux, not reproduced here: in a templated control whose compiled `ControlTheme` gives it a template of one `Border#Part` with `Background="{TemplateBinding Background}"`, its own `Background` set by its theme, `MyControl /template/ Border#Part` setting magenta left the part the template's green, all 4,800 px, and the part's `GetDiagnostic(Border.BackgroundProperty)` reported `Template` priority, the style's frame attached and active at `Style`, below the template's. With the class set, or `IsFocused` asserted, the part was magenta, all 4,800 px, at `StyleTrigger`. 12 processes in three passes read the same. Semi's own `TextBox`, focused, with its `BorderBrush` `Transparent`, drew its part `#54A9FF`, 448 px. Not measured: the unconditional form nested in a `ControlTheme`, `^ /template/ …`, and a template built in code.

⚠ **A value the template writes itself is held at `Template` as well, not only one it binds.** Measured on Avalonia 12.1.3 with Avalonia.Headless and Semi.Avalonia 12.1.0, headless, not reproduced here: Semi's scroll bar template names its buttons in English, `AutomationProperties.Name="Column left"` among them. `ScrollBar /template/ RepeatButton#PART_LineUpButton` setting `AutomationProperties.Name` left Semi's name. `ScrollBar:not(.never) /template/ RepeatButton#PART_LineUpButton` and `ScrollBar /template/ RepeatButton#PART_LineUpButton:not(.never)` set the style's: a `:not()` is an activator too, wherever it stands in the selector, so it serves as one that always holds. `ScrollBar:horizontal /template/ RepeatButton#PART_LineUpButton` set the style's name on the horizontal bar and left Semi's on the vertical one. So a style that names, or otherwise sets, a theme's template parts needs an activator wherever the template sets that value, and with a plain selector it fails without a word.

⭐ **Checked by [`BNXQ1018`](xamlquality.md#rules)**: a style with no condition, in its selector or in one it is nested in, that sets a property every template the scan holds for the control gives the part itself. Measured here for the rule on 12.1.3, headless: the template's value stood whether it was a `TemplateBinding`, a literal, a `StaticResource`, a `DynamicResource`, a `Binding` or an attached property, and whether the style stood in the application's styles or nested in the control's own `ControlTheme`, `^ /template/ …`; a class, a pseudo-class, a `:not()` or a `ContainerQuery` around the style made the style's win. Where the template is not in the scanned markup, as a framework theme's is not, the style is named in `Skipped`.

### A binding in a style counts as having a value before it has one, so what lies beneath does not show

**Symptom:** A control falls back to a property's default, and not to what its theme or a lower style gives, for as long as a style's binding waits for its value.

**Cause:** Read in the source at 12.2.2: for a binding in a style, `HasValue()` is true from the start (`UntypedBindingExpressionBase`), so it takes the property, with the default for want of a value. A binding set on the control itself does not.

**Measured**, with a `MaxWidth` of 50 in a lower style, or in a control theme, alike:

| The binding, which has no value yet | `MaxWidth` before its value |
|---|---|
| in a style, on a null `DataContext` or an observable that has given nothing | **infinity, the default** |
| in a style, with `FallbackValue=7` | 7 |
| set on the control itself | 50 |

**Fix:** Give a style's binding a `FallbackValue`, the value that should show until then. A package cannot offer a fallback at a low priority under a host's style whose value comes late.

Measured on Avalonia 12.1.6 and 12.2.2, headless with Skia, on Windows and Linux, alike.

### A control's `Styles` apply to the control itself, as well as to its descendants

**Symptom:** A style meant for the controls inside another, such as `<Style Selector="Border">` in a
`Border`'s own `<Border.Styles>`, restyles that `Border` too.

**Cause:** A control applies the styles in each ancestor's `Styles` collection, the outermost first,
and then the styles in its own (`StyledElement.ApplyStyles`, read at 12.1.3), so its own collection is
matched against it like any other. Measured on 12.1.3, headless, under Fluent, Simple and Semi
12.1.0.1: a `Border` whose own `Border.Styles` held `Border.foo`, with `Classes.foo` bound to a
property that is `true`, took that style's `Background`, and so did a `Border` in a control template
styled from its own `Border.Styles`.

**Fix:** Give a style meant only for what a control holds a selector the control itself does not
match, such as a class only those controls carry. A style for the control itself reaches it from its
own `Styles` as well as from an ancestor's. If a class-driven style does nothing, look for a local
value first: an attribute that sets the same property outranks every style, as the first entry of
this section explains.

```xml
<!-- Restyles the outer Border as well as the inner one -->
<Border>
    <Border.Styles>
        <Style Selector="Border">
            <Setter Property="Background" Value="Transparent" />
        </Style>
    </Border.Styles>
    <Border />
</Border>

<!-- Restyles only the inner Border -->
<Border>
    <Border.Styles>
        <Style Selector="Border.inner">
            <Setter Property="Background" Value="Transparent" />
        </Style>
    </Border.Styles>
    <Border Classes="inner" />
</Border>
```

### In a selector with a comma, an unqualified setter property is looked up on the alternatives' common base

**Symptom:** A style for two controls that both have a `ShowMinimap`, `<Style Selector="local|A, local|B">` with `<Setter Property="ShowMinimap" …/>`, fails to build with `AVLN2000: Unable to resolve suitable regular or attached property ShowMinimap on type …TemplatedControl`, and the runtime loader throws the same. Qualified with one control's name it builds, and can leave the other control unstyled without a word.

**Cause:** The XAML compiler takes a selector with a comma to target the nearest base class its alternatives share, and resolves an unqualified setter property on that type. A qualified property, `local:A.ShowMinimap` or `(local:A.ShowMinimap)`, resolves on the named type. The setter reaches `B` only when `B` shares that property through `AddOwner`, which for a styled property registers the same property object; a `ShowMinimap` that `B` registers on its own is never set. Measured on 12.1.3, headless, with two `TemplatedControl`s: unqualified, the build failed with `AVLN2000` and the runtime loader threw the same message. Loaded at runtime, `local:A.ShowMinimap`, `local:B.ShowMinimap` and `(local:A.ShowMinimap)` each set both controls when they shared the property, as did the first when compiled, and `local:A.ShowMinimap` set only `A` when `B` registered its own.

**Fix:** Qualify the setter's property with its owner, and share the property with `AddOwner` so that one setter styles every control in the selector. Where each control registers its own, give each its own style.

⚠ **A direct property can be styled the same way**, when it has a setter and the style has no activator such as `:pointerover`: one setter set it on both controls. With an activator the style builds, and applying it throws `InvalidOperationException`: "Cannot set direct property … because the style has an activator." Measured the same way.

### A style that selects by a class alone does not compile once it has a setter

**Symptom:** `<Style Selector=".accent">` with `<Setter Property="Foreground" …/>` fails to build with `AVLN2200: Can not find parent Style Selector or ControlTemplate TargetType. If setter is not part of the style, you can set x:SetterTargetType directive on its parent.` The setter is part of the style, so the message's own advice reads as if it does not apply.

**Cause:** The XAML compiler types a setter by its style's selector, and a selector that names no type gives it none: the selector's first part has no target type, and a class, like any part that names no type, passes on the target type of the part before it (`AvaloniaXamlIlSelectorTransformer`, `XamlIlSelectorInitialNode.TargetType` and `XamlIlStringSelector.TargetType`). `AvaloniaXamlIlSetterTransformer` then finds the style with no target type and throws. Read in the source at 12.1.3.

**Fix:** Put `x:SetterTargetType="StyledElement"`, or a narrower type every element the class marks derives from, on the `Style`: the directive gives the style the target type the selector does not, and leaves the selector as it is. An unqualified setter property is then looked up on that type; one that names its owner, `TextElement.Foreground`, is found through the owner whatever the target type. Where every element the class marks is one type, `TextBlock.accent` gives the selector a type instead.

Measured on Avalonia 12.1.3 with Semi.Avalonia 12.1.0 and Avalonia.Themes.Fluent 12.1.3, not reproduced here: 22 such styles failed the build, and each built with the directive.

### A class in a selector takes letters, digits, `-` and `_`, and an unclosed `[` crashes the parser

**Symptom:** A class name holding punctuation, written into a selector such as `Border.scope/a`, fails to parse with "Expected an identifier", or a character such as `.` or `:` silently splits it into two selector parts. An unclosed `[`, as in `Border.scope[b`, fails with `IndexOutOfRangeException`, "Index was outside the bounds of the array.", where the parser's own message would say "Expected '='". At build time the compiler reports any such failure as "Unable to parse selector: " followed by the exception's message.

**Cause:** A class is an identifier: letters, digits, `-`, `_`, and the connectors, joiners and combining marks of other scripts. `#`, `,`, `.`, `:`, `>`, `^`, a space and a tab end it and start another part of the selector; most other punctuation is refused, `/` with "Expected 'template'". A `[` after a class opens a property selector, and at the end of the text `SelectorGrammar.ParseProperty` calls `CharacterReader.TakeIf('(')`, whose `Peek` reads the first character of an empty span. The compiler parses with the same grammar and wraps any exception from it (`AvaloniaXamlIlSelectorTransformer`). Read in the source at 12.1.3.

**Fix:** Name classes with letters, digits, `-` and `_` only, including classes added in code that a selector must match. Read "Index was outside the bounds of the array" from a selector as an unclosed `[`.

Measured on Avalonia 12.1.3, not reproduced here: of 108 characters tried in `Border.Scope-a<c>b` through `SelectorGrammar.Parse` at run time, 71 left the class whole, 8 split it, and 29 were refused, 27 with "Expected an identifier", `/` with "Expected 'template'" and `[` with the exception. The compiler's message for `[` is read from the source, not seen in a build.

⭐ **Checked by [`BNXQ1014`](xamlquality.md#rules)**, for a class markup sets: one no selector can name. A control takes it without a word, since `Classes` refuses only a name that starts with `:`. Measured here for the rule on 12.1.3: `scope/a`, `a.b`, `a:b`, `2col`, `-wide`, `a#b` and `a+b` were each set, and none was picked by a selector that spells it. A class added in code, and the selector itself, are outside its reach.

### After an attached property, a selector takes no further `[`, unless a class or `:is()` stands between

**Symptom:** A style for a control with two attached properties set, `Border[(a|Own.Flag)=True][(a|Own.Other)=True]`, fails to build with `AVLN2201: Unable to parse selector: Expected an identifier, got '['`. Two plain properties in a row, `Border[IsEnabled=True][IsVisible=True]`, build.

**Cause:** Read in the source at 12.2.2: after a type, a class, a name, `:is()` or a plain property, the parser looks for a `[`; after an attached property, or a `:not()`, it does not, and reads the `[` as the start of a type's name (`SelectorGrammar`, `ParseAttachedProperty` returning `State.Middle` where `ParseProperty` returns `State.CanHaveType`). So it is not two attached properties that are refused but anything in `[` after one.

**Fix:** Any of these:

- Put the attached property last: `Border[IsEnabled=True][(a|Own.Flag)=True]`.
- Put an `:is()` of the type, which changes nothing else, or a class the control has, between two: `Border[(a|Own.Flag)=True]:is(Border)[(a|Own.Other)=True]`.
- Nest one style in the other: `^[(a|Own.Other)=True]` inside `Border[(a|Own.Flag)=True]`.

⚠ **The parentheses go round the owner and the property**, `[(a|Own.Flag)=True]`. `[(a|Own).Flag=True]` is refused with "Expected '.', got ')'", and `[a|Own.Flag=True]` with "Expected '=', got '|'".

Measured on Avalonia 12.1.6 and 12.2.2, in a build on Windows, and headless through the runtime loader on Windows and Linux, alike: each selector of the fix picked exactly the controls with the properties it names.

### Text whose `Foreground` is null is not drawn: null does not mean "inherit"

**Symptom:** A text disappears, while its layout, its automation name and its `Text` are as they should be. Its `Foreground`, or its `Run`'s, comes from a converter that returns null to say "no colour of its own".

**Cause:** Null is a value, and a value set on the element outranks the one it would inherit. A run of text with no brush is not drawn. The two other answers a converter may give do not say "inherit" either, except one of them in one place:

| What the converter returns | Bound on the element | Bound in a style's setter |
|---|---|---|
| null | nothing drawn | nothing drawn |
| `AvaloniaProperty.UnsetValue` | the property's default, black | black |
| `BindingOperations.DoNothing` | the inherited colour, where the binding had given none before | black |

**Fix:** Leave the property unset where the text is to inherit: put the setter in a style that a class picks, and set the class only where there is a colour. Or say the colour outright, with `TargetNullValue` where the converter returns null and `FallbackValue` where it returns `UnsetValue`. `TargetNullValue` does nothing for an `UnsetValue`.

Measured on Avalonia 12.1.6 and 12.2.2, headless with Skia, on Windows and Linux, alike, on a `TextBlock` and on a `Run`, under a parent whose ink is yellow: with nothing set, 919 pixels of ink on Windows and 929 on Linux; with null, 0 on both; in each cell above, the colour it names.

### A style added to the application while a text is shown takes its `Run`s' styles away for good

**Symptom:** A `Run` coloured by a style, through its class, falls back to its text's colour once a style is added to `Application.Styles` while the text is shown. It stays that way, through a change of theme too, until the text is built again.

**Cause:** Adding a style invalidates every element's styles, and `StyledElement.InvalidateStyles` removes the values its styles gave it. Only a layoutable element applies them again: `Layoutable` overrides `InvalidateStyles` to invalidate its measure, and its measure calls `ApplyStyling()`. A `Run` is a `TextElement`, a styled element and not a layoutable one, so nothing applies its styles again. Read in the source at 12.1.3.

**Fix:** Add styles before the text is shown. Where that cannot be arranged, a `TextBlock` subclass that calls `ApplyStyling()` on each of its inlines in `MeasureOverride`, before measuring, keeps their styles.

Measured on Avalonia 12.1.3, in an application, under Semi.Avalonia 12.1.0 and under Avalonia.Themes.Fluent 12.1.3, not reproduced here.

### A subclass that borrows its base's theme through `StyleKeyOverride` is not selected by a type selector naming its own type

**Symptom:** A style that reaches into a custom control through the control's own type, such as `controls|MessageTextBox TextBlock.message`, never applies, and nothing is logged. The control derives from a framework control and returns the base's type from `StyleKeyOverride`, to borrow its theme. Written with the base's type, `TextBox TextBlock.message`, the same style applies. A style through `:is()` of the control's own type misses it the same way.

**Cause:** A type selector and `:is()` both read the control's style key, which `StyleKeyOverride` makes the base's. `TypeNameAndClassSelector.Evaluate` takes `control.StyleKey ?? control.GetType()`; a type selector then requires exactly that type, and `:is(T)` requires that `T` be that type or one of its bases. A subclass is never a base of its own base, so `:is()` of its type selects nothing either. Read in the source at 12.1.3.

**Fix:** Name the type the style key gives, the base, in the selector, or give the control a style class and select by that.

Measured on Avalonia 12.1.3 with Semi.Avalonia 12.1.0.1, headless on Linux, not reproduced here: for a `MessageTextBox : TextBox` returning `typeof(TextBox)`, the styles `controls|MessageTextBox TextBlock.message`, setting `Opacity` to 0.56, and `controls|MessageTextBox TextBlock.message.error`, setting a `Foreground` from the palette, never applied, and written with `TextBox` they did. Two fixtures held it, one reading the effective `Opacity` and `Foreground` and one the captured pixels, each checked by mutation. Measured again on Avalonia 12.1.3 with Semi.Avalonia 12.1.0, headless, not reproduced here: for a `Button` subclass returning `typeof(Button)`, a style whose selector is `OfType` of the subclass and one whose selector is `Is` of it each selected nothing, while a style for `Button`, and one for the control's style class, reached it.

### A focus ring is built once, when keyboard focus arrives, so a `FocusAdorner` a style varies by state goes stale

**Symptom:** A control whose theme gives it one `FocusAdorner` and another under a state, as a `ListBoxItem` theme with a second ring under `^:selected`, keeps the ring it had when focus arrived: Space selects the row and the ring stays the first one, and so it does when Space deselects it. Semi's own `ToggleButton` goes stale both ways. Its theme sets a solid ring under `^:checked`, yet after Space checks the toggle the ring is still the unchecked one; focus moved away and back while it is checked builds the solid ring, and that ring stays after Space unchecks it.

**Cause:** Read in Avalonia's source at 12.1.3, `Control.cs` lines 392 to 436: `OnGotFocus` builds the ring only when focus arrives by Tab or by a direction key, from the control's `FocusAdorner` where that is set and otherwise from the adorner layer's default; it sets `AdornerLayer.AdornedElement` on the ring and adds it to the window's adorner layer, and `OnLostFocus` removes it. Nothing builds it again when `FocusAdorner` changes, `OnPropertyChanged` handling only `Bounds`. So a setter that changes `FocusAdorner` while the control has focus changes the template the next ring is built from, not the ring on screen. And setting a pseudo-class by hand builds no ring at all, so a test that reads a ring that way measures nothing.

**Fix:** Build one ring, and vary a property it reads from the control it adorns. In the fix measured, a `FocusAdornerTemplate` holds a `Border` whose `BorderBrush` is `{Binding $self.(AdornerLayer.AdornedElement).(local:Ring.Brush)}`, a compiled binding, which built with no warning; `Ring.Brush` is an attached `IBrush`, registered on a static class through the overload of `RegisterAttached<Visual, IBrush?>` that takes the owner's type, and set by the control's styles or bound to its data. To replace a ring a theme varies by state, as Semi's `ToggleButton`'s, give the application's styles a pair, `ToggleButton` and `ToggleButton:checked`, each setting `FocusAdorner` to that one ring, from one keyed `FocusAdornerTemplate` resource. Inferred, not measured: the `:checked` half is needed, since a plain style sets at `Style` priority, below the theme's conditional setter at `StyleTrigger`.

Measured on Avalonia 12.1.3 and Semi.Avalonia 12.1.0.1, dark variant, headless on Linux with Skia drawing, not reproduced here, each case in a process of its own after a full rebuild. Focus was given by `Focus(NavigationMethod.Tab)`, the state changed by real key presses or by the item's data, and after each change the ring adorning the control was read from the adorner layer, its identity, type, classes, brush and the brush's opacity, with the frame's pixels. In a `ListBox` in `Multiple` and `Toggle` mode, the row's ring was the same object, still the unconditional lime, after Space selected the row, 2,176 lime pixels and no magenta, and so after Space deselected it and after its data changed. Semi's `ToggleButton`, focused while unchecked, drew Semi's default ring, `AdornerLayerBorderBrush` `#54A9FF` at an opacity of 0.4; after Space checked it, the ring was the same object, with no `Solid` class and none of 420 pixels near-white, each channel 240 or more, in the toggle's outer 2 px. Focus moved to another button and back while it was checked built a new ring, of class `Solid`, `#F9F9F9` from `AdornerLayerSolidBorderBrush` through `SemiColorText0`, 393 of 420 near-white, which stayed when Space unchecked it, 392 of 420. The bound ring followed every change, selected, deselected, a colour the data asked for and selected again, the same adorner object throughout and all 2,176 of its pixels the new colour each time, and a `Border` subclass that binds its own `BorderBrush` in code, when `AdornerLayer.AdornedElement` changes on it, did the same. The application's pair beat Semi's ring: focus returned to a checked toggle drew the application's, with no `Solid` class, 808 px of its colour, and it followed Space both ways. Read in Semi's source at `v12.1.0.1`: `Controls/ToggleButton.axaml` lines 73 to 79 set `FocusAdorner` under `^:checked`, and the only other ring Semi varies by state is `SplitButton`'s, in `Controls/SplitButton.axaml` lines 149 to 155, under `^:checked` on its inner `Button`, which a `ToggleSplitButton` would meet, not measured. Not measured either: a ring in a theme that declares `x:DataType`, a ring `Border` that takes Semi's `AdornerLayerBorder` theme, and a virtualising list.

⭐ **Checked by [`BNXQ1015`](xamlquality.md#rules)**: a `FocusAdorner` setter under a state that can change while the control has focus, in its selector or in a style it is nested in. The fix above is silent, one keyed ring set both plainly and under the state. Measured here for the rule on 12.1.3, headless under Simple: a ring given under `:checked`, or under a class, was not put on a focused toggle that took the state, and one given under `:focus`, `:focus-visible` or `:focus-within` was the ring built. The plain half of the fix has to be for the type alone: the same keyed ring given to a class, or under `:disabled`, left a toggle checked under focus without it. A ring an application inherits from a theme outside the scanned markup, as Semi's `ToggleButton`'s, it does not see.

### An adorner whose root has a `Margin` is clipped short by that margin on its right and bottom

**Symptom:** A focus ring drawn outside its control, its template's root a `Border` with `Margin="-4"`, is cut 4 px short on its right and bottom wherever a clipping ancestor's edge is near, while its left and top reach that edge. A check box brought into view at the foot of a `ScrollViewer` loses the bottom of its ring 4 px above the viewer's edge.

**Cause:** Read in Avalonia's source at 12.1.3: an adorner is clipped twice. The compositor walks the adorned element's clipping ancestors and pushes each one's `ClipToBounds` rectangle and `Clip` in its own coordinates (`ServerCompositionVisual.Adorners.cs`, `AdornerHelper_RenderPreGraphPushAdornerClip` and `AdornerLayer_WalkAdornerParentClipRecursive`, lines 83 to 146), which is right. And `AdornerLayer.ArrangeOverride` sets the adorner's `Clip` to `AdornerHelper.CalculateAdornerClip(adorned)` (`AdornerLayer.cs`, `UpdateClip`, lines 297 to 306), a geometry worked out in the adorned element's coordinates (`AdornerHelper.cs`, lines 119 to 181), which the adorner applies in its own. `ArrangeOverride` compensates the adorner's transform for a position other than (0,0), lines 261 to 267, but not the clip, so a margin of -4 moves the clip 4 px up and to the left. Together the two clips cut the right and bottom 4 px early and leave the left and top where the walk puts them.

**Fix:** Keep the adorner's root the size of the adorned element, a `Panel`, and put the margin on a child, so that both clips agree.

```xml
<FocusAdornerTemplate>
    <Panel>
        <Border Margin="-4" BorderThickness="2" BorderBrush="{DynamicResource RingBrush}" />
    </Panel>
</FocusAdornerTemplate>
```

Measured on Avalonia 12.1.3 and .NET 10, headless on Linux with Skia, the cause read in the source at the tag, not reproduced here: a check box's ring drawn 4 px outside its 16 px box, its root a `Border` with `Margin="-4"`, the box brought into view at the foot of a `ScrollViewer` whose presenter ends at y=700. The ring's `Bounds` were (-4,-4,24,24) and its `Clip.Bounds`, in the adorned element's coordinates, (-209,-675,428,697), so the clip's own bottom was y=700; the ring's pixels stopped at y=696, exactly the margin short. With the margin on a child of a `Panel` root, the same ring was drawn whole at the viewer's foot. This fix and the two below were each red in a headless pixel fixture before and green after, the fixture failing against a break of each fix in turn.

⚠ **A templated control clips what reaches past it.** Read in the source at 12.1.3: `TemplatedControl` sets `ClipToBounds` to true (`TemplatedControl.cs`, line 130), so a `CheckBox`, an `ItemsControl` and every other templated control clip, through the compositor's walk, a ring that reaches past them. Measured: a box flush with an `ItemsControl`'s left edge lost its ring's left side. A ring outside a control needs `ClipToBounds="False"` on the control and on any templated ancestor it stands flush against.

⚠ **A `ScrollViewer` brings a focused control into view by the control's own bounds,** so a ring reaching past the control is cut at the viewer's edge when the control lands flush with it. Read in the source at 12.1.3: `ScrollViewer.OnGotFocus`, lines 789 to 794, calls `ControlExtensions.BringIntoView` with `new Rect(Bounds.Size)`. `RequestBringIntoViewEventArgs.TargetRect` is settable, so a class handler on `Control.RequestBringIntoViewEvent` for the control's type, inflating `TargetRect` when `TargetObject` is the control, brings the ring in too. Measured: the box then arrived 6 px inside the edge, its ring whole.

⚠ **A `ToggleButton` style does not reach a `CheckBox`, and a check box's ring adorns its template's focus target.** A type selector matches the exact type, as the entry on a `ListBox` bound to `ItemsSource` says, so `Selector="ToggleButton"` never reaches a `CheckBox`, which then draws the adorner layer's default ring, the theme's. Measured: the check boxes drew Semi's ring in every state, never the checked ring the application's `ToggleButton` style gives its toggles. Read, not measured: `Control.OnGotFocus` adorns `GetTemplateFocusTarget()` (`Control.cs`, lines 392 to 422), and Semi marks a `CheckBox`'s `PART_GlyphPanel` with `TemplatedControl.IsTemplateFocusTarget`, so a ring template that binds to properties of the element it adorns, as the fix in the entry above does, reads them from that panel and not from the `CheckBox`.

⭐ **Checked by [`BNXQ1016`](xamlquality.md#rules)**: an adorner's root whose left or top margin is negative. Measured here for the rule on 12.1.3, headless under Simple, a ring around a 40 px control in an ancestor that clips 4 px outside it: with `Margin="-4"` on the root only the left and top edges were drawn; with the margin on a child of a `Panel`, with `AdornerLayer.IsClipEnabled="False"`, with `Margin="0,0,-4,-4"` and with `Margin="4"`, all four were. A 10 px badge aligned to a corner with a margin of -4 over it was drawn whole, so a root aligned or sized that way is named in `Skipped`. A margin the root's theme gives it, as Fluent's default ring takes one from a resource, is not decided.

### An adorner added to the layer by hand outlives its control, and any adorner is still drawn over a control that is hidden

**Symptom:** An overlay put on a control, a badge or a highlight, stays on the screen when the control, or a panel around it, is hidden. And one added with `AdornerLayer.GetAdornerLayer(control).Children.Add(adorner)` stays in the layer once the control is gone from the window, where `IsEffectivelyVisible` answers true for it.

**Cause:** Read in the source at 12.2.2: the layer lays an adorner out by the adorned control's bounds and position and never asks whether that control is visible. A hidden control keeps [the bounds it was last arranged at](#a-hidden-control-keeps-the-bounds-it-was-last-arranged-at-and-so-does-every-child-of-a-hidden-parent). For a control that has left the window there is no position, so the adorner is drawn at a scale of nothing, but it is still a child of the layer, and it holds the control.

**Fix:** Give the adorner with `AdornerLayer.SetAdorner(control, adorner)`, or `AdornerLayer.Adorner` in markup, which adds it as the control enters the window and takes it out as it leaves. Whoever adds one to `Children` takes it out. For a control that may be hidden, bind the adorner's `IsVisible` to the control's; that does not see a panel around it being hidden, so there, take the adorner off with `SetAdorner(control, null)` in the code that hides the panel.

Measured on Avalonia 12.1.6 and 12.2.2, headless with Skia, on Windows and Linux, alike, a red adorner over a control of 30 × 20:

| What became of the control | Added to `Children` | Given with `SetAdorner` |
|---|---|---|
| Removed | in the layer, not drawn, and the control still held after five full collections | out of the layer, the control collected |
| Removed and put back | drawn | drawn |
| Hidden, or its panel hidden | drawn, all 600 pixels | drawn, all 600 pixels |

A focus ring is not caught by this: Avalonia takes it off as the control loses the focus.

### An adorner is drawn over whatever covers its control, and the `VisualLayerManager` that mends it keeps popups open

**Symptom:** Marks drawn over a scroll bar as an adorner show through a drawer that opens over them, and stay at full colour under a half-transparent panel that dims everything else.

**Cause:** Read in the source at 12.2.2: a window has one adorner layer, above all of its content, so what covers the control lies under its adorner. `AdornerLayer.GetAdornerLayer` takes the layer of the nearest `VisualLayerManager` around the control, which is the window's unless there is one nearer.

**Fix:** Put a `VisualLayerManager` round the control, inside what may be covered. Its adorner layer is on by default and its overlay layer off, so popups are still drawn where they were.

```xml
<VisualLayerManager>
    <ListBox ItemsSource="{Binding Rows}" />
</VisualLayerManager>
```

⛔ **A popup opened from inside that manager no longer closes on a click outside it.** The layer that hears such a click belongs to the nearest manager around the popup's placement target, and is only as large as that manager (`LightDismissOverlayLayer.GetLightDismissOverlayLayer`). The popup is drawn as before, so it looks right until somebody clicks away from it, and then what they clicked acts while the popup stays. So:

- Put the manager round as little as may be, and keep a `ComboBox`, or anything else that opens a popup of its own, out of it.
- Give a popup the manager itself as its target: `Popup.PlacementTarget`, `Flyout.ShowAt(manager)`, or the `ContextMenu` set on the manager and not on what it holds. The search starts above the target, and so finds the window's.

Measured on Avalonia 12.1.6 and 12.2.2, headless with Skia, on Windows and Linux, alike. A red adorner of 2,400 pixels over a control, and what covers it laid over that:

| Pixels still full red | Under an opaque panel | Under a half-black one |
|---|---|---|
| In the window's layer | 2,400 | 2,400 |
| In a manager of its own | 0 | 0 |
| In a manager with `EnableAdornerLayer="False"` | 2,400 | 2,400 |

And what a click outside the manager did, on an empty part of the window or on a button there:

| Opened | From a control outside the manager | From one inside it | With the manager as its target |
|---|---|---|---|
| `Popup` with `IsLightDismissEnabled`, `Flyout` | closed | still open | closed |
| `MenuFlyout`, `ComboBox` | closed | still open | not tried |
| `ContextMenu`, popups in windows of their own | closed | still open | closed |
| `ContextMenu`, popups in the overlay layer | closed | closed | closed |

⚠ **A headless test says a `ContextMenu` closes, and on the desktop it need not.** A menu also closes on any press it hears in the window it is in (`DefaultMenuInteractionHandler.RootPointerPressed`). In the overlay layer, where headless popups open unless `OverlayPopups` is false, that window is the application's. On Windows and X11 it is the menu's own, unless the application sets `OverlayPopups` in `Win32PlatformOptions` or `X11PlatformOptions`, which is off by default. The last two rows are headless with `OverlayPopups` true and false; a real desktop window was not tried.

---

### An unresolvable `DynamicResource` is silent in FOUR places at once

**Symptom:** A control renders unstyled — plain text where a warning colour belongs, or an invisible border — and nothing anywhere reports a problem.

`LE.DangerText` was referenced 7 times and `LE.DangerBorder` twice by `OpenCodeKeybindEditorView.axaml`, while `EditorColors.axaml` declared neither. Every conflict / incomplete / held / capturing banner in that editor rendered as ordinary text inside an invisible border. What made it survive:

1. **Not a build error.** XamlX resolves `StaticResource` at build time but defers `DynamicResource` to runtime — so it compiles, *including under the Release trim publish*, which is otherwise this repo's strictest AXAML gate.
2. **Not a runtime error.** Avalonia leaves the property at its default value.
3. **Nothing is logged.** No warning, no trace.
4. **A screenshot pass can miss it entirely** — all nine elements were conditional on a keybind conflict, and the sandbox config used for a live UIA/screenshot pass had none, so not one was ever on screen.

**Fix:** a static guard, not vigilance. `ThemeResourceIntegrityTests` asserts every `LE.*` key referenced in AXAML is declared, and every declared key is referenced from AXAML **or C#** — six of the eight are resolved from code (`BoolToStatusBrushConverter`, `LinkifiedTextBlock`), so an AXAML-only scan calls them all dead.

### A `{DynamicResource}` on an object in a resource dictionary is looked up from the application, and follows its theme

**Symptom:** A converter declared in a `Styles` file's resources, outside its theme dictionaries, with `Brush="{DynamicResource Key}"`, takes each theme variant's value as the application's variant changes. A `Key` a window declares in its own resources does not reach it, though the window uses the converter.

**Cause:** A converter is no resource host. `DynamicResourceExtension` anchors a target that is not a `StyledElement` to the nearest parent that is one, or else to the nearest resource provider holding it, here the `Styles`, and `DynamicResourceExpression` then looks the key up from that provider's owner, here the application, which searches its own resources before its styles'. It follows the owner's actual theme variant unless the object sits in a theme dictionary, whose variant it keeps. Read in the source at 12.1.3.

**Fix:** Rely on it: such an object follows the application's theme variant. Declare a key it reads where the application finds it, not on a window or a control.

Measured on Avalonia 12.1.3 under Semi.Avalonia 12.1.0 and under Avalonia.Themes.Fluent 12.1.3, compiled and loaded at run time, not reproduced here.

### Where a resource key is defined twice, `{StaticResource}` and `{DynamicResource}` can read different copies

**Symptom:** An application writes a setting into its resources, `app.Resources["Both"] = 3`, and some of what reads `Both` follows while the rest keeps another value. A file the application merges defines `Both` too. Nothing is thrown or logged.

**Cause:** Each looks from its own place. `{DynamicResource}` starts at the control it ends up on and goes up through the controls' own resources to the application, whatever file it was written in. `{StaticResource}` starts in the file it was written in, so a theme finds the copy that stands beside it first, and keeps that value for good. Read in the source at 12.2.2: a dictionary answers from its own entries first, then its theme dictionaries, then the dictionaries it merges, the last one first; and the application answers from its resources before its styles.

So a merged copy does not hide what is written into the application's own resources. A copy nearer the control does.

**Fix:** Define a key that is to change in one place, and read it with `{DynamicResource}`. Where a file has to carry a default for it, no theme in that file may read it with `{StaticResource}`.

Measured on Avalonia 12.1.6 and 12.2.2, in a compiled application, headless, on Windows and Linux, alike. The application's own entry is 1. It merges two files, the first with a copy of 2 and the second with 4, and its styles hold a file with 6. The first and the last of those files each have a theme that reads the key either way, for a control in a view:

| | At the start | After `app.Resources["Both"] = 3` | After the application's own entry is removed |
|---|---|---|---|
| `{DynamicResource}`, in either theme or in the view | 1 | 3 | 4, the copy merged last |
| The same, in a view whose own resources hold 5 | 5 | 5 | 5 |
| `{StaticResource}` in the merged file's theme | 2 | 2 | 2 |
| `{StaticResource}` in the theme in the styles | 6 | 6 | 6 |
| `{StaticResource}` in the view | 1 | 1, and 3 in a view made after the write | 1 |

For a theme, the [theme audit](xamlquality.md#the-theme-audit) reports each key an application redefines that the theme's own reads never see.

### A dangling `StaticResource` alias compiles, and `TryGetResource` throws for its key

**Symptom:** A dictionary entry `<StaticResource x:Key="ButtonSolidForeground" ResourceKey="AppAccentInkThatIsNot" />`, whose `ResourceKey` names nothing, builds with no `AVLN` error or warning. Asking the application for the entry's key, `Application.Current.TryGetResource("ButtonSolidForeground", ThemeVariant.Dark, out var value)`, throws `KeyNotFoundException: Static resource 'AppAccentInkThatIsNot' not found.` the first time: a `Try` method that throws rather than answering false.

**Cause:** Such an alias is a deferred entry, resolved the first time anything looks it up, as the entry on Semi's palette keys reads in the source, so a key it cannot find is found missing then and not at build. That the miss surfaces as this exception from `TryGetResource` is measured, not read.

**Fix:** Ask for every alias in a test. Look each alias's key up on the application, under each variant, and catch `KeyNotFoundException` to name the alias whose target is missing.

Measured on Avalonia 12.1.3 with Avalonia.Headless 12.1.3 and Semi.Avalonia 12.1.0.1, dark variant, headless on Linux with Skia, not reproduced here: such an entry, in a dictionary the application merges by `ResourceInclude`, built clean with `-t:Rebuild`, and the lookup threw. Measured here too, by the runtime theme check's tests, `ThemeRuntimeCheckTests`, on Avalonia 12.1.3 headless: `Application.TryGetResource` throws for an alias whose target neither its variant's dictionary nor `Default` holds. Not tested: `FindResource`, `TryFindResource`, and a control's `DynamicResource` to the key.

### A `<DynamicResource>` entry in a dictionary works by `{StaticResource}` and throws by `{DynamicResource}`

**Symptom:** A dictionary names one brush by another's key, `<DynamicResource x:Key="B" ResourceKey="T" />`, and the build is clean. A control with `Background="{StaticResource B}"` is drawn in `T`'s colour. One with `Background="{DynamicResource B}"` throws `InvalidCastException`.

**Cause:** The entry the dictionary holds is the `DynamicResourceExtension` itself. `{StaticResource}` hands it to the property as a binding, which then looks `T` up; `{DynamicResource}` looks `B` up and takes what it finds as the value, and the extension is no brush.

**Fix:** Write the entry as `<StaticResource x:Key="B" ResourceKey="T" />`, which both take. Where the target must be looked up again as the theme changes, take `T` itself, or make the entry a brush of its own whose `Color` is a `{DynamicResource}` of a colour.

Measured on Avalonia 12.1.3, headless on Windows, drawn by `DrawnColourTests`, each use of the entry. The cause is inferred from the exception and from what the lookup returns, not read in the source.

⭐ **Checked by [`BNXQ1022`](xamlquality.md#rules)**: every such entry in the markup, however it is taken.

---

### An unresolvable `avares://` URI fails in FOUR different ways, and only the fallback list is silent

**Symptom:** A URI that stopped resolving is caught by the build in one place, throws from layout in another, and in a third draws the wrong font without a word. The usual trigger is an assembly rename: `avares://` names the ASSEMBLY, not the package id or the namespace, so a rename breaks every URI a consumer wrote against the old name.

**Cause:** Each consumer resolves the URI at a different time, and only one of them has anything to fall back on. Measured with one URI naming a renamed assembly's OLD name:

| Where the URI is | What happens |
|---|---|
| `StyleInclude` in AXAML | **Build error** `AVLN2000`: `Assembly "…" was not found`, or for the right assembly and a missing file, `Unable to resolve XAML resource`. The XAML compiler resolves it. |
| A `StyleInclude` built in code | **Throws** `XamlLoadException` when it loads: `No precompiled XAML found for …` |
| `FontFamily` naming one family | **Throws** `InvalidOperationException` the first time text in it is laid out: `Could not create glyphTypeface`. It throws from `TextLayout`, and from a `TextBlock` in a shown `Window`. A wrong family name in the right assembly throws the same way. |
| `FontFamily` with a fallback list, `…#JetBrains Mono NL, Consolas` | **Silent.** Text shapes with the next family and nothing reports it. |
| `AssetLoader.Exists` on the file | `false`, no exception |

⛔ **"A bad avares path fails silently" is the common belief, and it is wrong for the common case.** One family per `FontFamily` is what hosts write, and that is loud — but only at runtime, and only when a view using the family first measures text. A family used in one rarely opened view throws there and nowhere else.

⚠ **A fallback list trades the exception for the wrong face.** That suits a font that may legitimately be missing. For a font the package ships, it hides the one failure worth seeing.

**Fix:** a guard that does what the app does. **Lay out text** in every bundled family by the URI consumers are told to use, and assert the family the text was shaped with. `AssetLoader.Exists` is weaker: it proves the file is there, not that the name after the `#` matches the font inside it. The headless platform's default drawing (`UseHeadlessDrawing = true`) is enough — every case above behaved identically under it and under Skia, except for which font a fallback list lands on.

<sub>Measured on Avalonia 12.1.0, Windows, on the headless platform under both Skia and headless drawing, using a library's bundled JetBrains Mono NL and that library's pre-rename assembly name. The fallback list shaped with `Consolas` under Skia, and with the stub's `BareMinimum` under headless drawing.</sub>

### A `ResourceInclude` of a file whose root is `Styles` is a build error

**Symptom:** Merging a styles file as a dictionary, `<ResourceInclude Source="avares://…/Themes/Controls.axaml" />` in `Application.Resources`, fails the build with `AVLN2000: Resource "avares://…/Themes/Controls.axaml" is defined as "Avalonia.Styling.Styles" type in the "…" assembly, but expected "Avalonia.Controls.IResourceDictionary".`

**Cause:** The XAML compiler resolves the include and checks its root's type against what a `ResourceInclude` loads.

**Fix:** A file whose root is `Styles` goes in `Application.Styles`, by `StyleInclude`; a `ResourceDictionary` goes in `MergedDictionaries`, by `ResourceInclude`. The compiler enforces the split.

Measured on Avalonia 12.1.3, building a compiled application, not reproduced here.

### At run time an application holds no `ResourceInclude`: its merged dictionaries are plain `ResourceDictionary` objects

**Symptom:** A test or a tool looks for a merged file among `Application.Current.Resources.MergedDictionaries` by its URI, as a `ResourceInclude` with a `Source`, and finds nothing, though the application merges it.

**Cause:** Measured: for four `<ResourceInclude Source="avares://…" />` in a compiled application's `Application.Resources`, `MergedDictionaries` held four plain `Avalonia.Controls.ResourceDictionary` objects, with no `ResourceInclude` and no `Source`, each with its file's own keys. Semi's own merged dictionaries read the same way. Inferred, not measured: the XAML compiler puts the included dictionary in the include's place at build time, which fits the `XamlLoadException` a `StyleInclude` built in code throws, in the entry on an unresolvable `avares://` URI.

**Fix:** Read the file's keys from the file, and ask the application for each key.

Measured on Avalonia 12.1.3 with Avalonia.Headless 12.1.3 and Semi.Avalonia 12.1.0.1, headless on Linux, not reproduced here, with a probe printing each merged entry's type, `Source` and key count: 30, 178, 2 and 12 keys, matching the four files.

---

### A `ResourceInclude` in `ThemeDictionaries` can vanish when a `MergeResourceInclude` brings a dictionary for the same variant

**Symptom:** A dictionary includes its dark palette, `<ResourceInclude x:Key="Dark" Source="Dark.axaml" />` under `ThemeDictionaries`, and merges a file by `MergeResourceInclude` that has a `Dark` theme dictionary of its own. The build is clean, and none of `Dark.axaml`'s keys is found.

**Cause:** A `MergeResourceInclude` is no include at run time. The XAML compiler puts the merged file's content into the including dictionary, before most of what that dictionary holds itself, so the merged file's `Dark` comes first. Of two theme dictionaries for one variant it keeps the first: it adds a later inline `<ResourceDictionary x:Key="Dark">`'s entries to that one, and drops a later `ResourceInclude`. Read in `XamlMergeResourceGroupTransformer` at 12.1.3, and measured.

⚠ **Two dictionaries brought together that share a key throw `ArgumentException` when they load,** where two merged dictionaries would let the last one win.

**Fix:** Include the second file with `ResourceInclude` in `MergedDictionaries`, which keeps it a dictionary of its own, or write the variant's theme dictionaries inline on both sides. The theme audit reads merged files as the compiler does, so a key lost this way is undefined in its report, which lists each theme dictionary dropped from a theme, or from a consumer's `tokens`, with its file, line and variant.

Measured on Avalonia 12.1.3, headless on Windows, each group of files compiled together at run time by `AvaloniaRuntimeXamlLoader.LoadGroup`, and drawn by `DrawnColourTests`.

### A THEMED resource looked up with a null variant resolves to NOTHING

**Symptom:** A brush token you just added produces a plausible colour that is nonetheless the wrong one, and is identical in light and dark.

`BrushHelper.Resolve` calls `TryGetResource(key, null, out …)`. That is correct for the `LE.*` tokens, which are declared **flat** and documented theme-neutral. Every `App*Brush` is declared inside `ResourceDictionary.ThemeDictionaries` with `Light` / `Dark` children — and a themed key looked up with a **null** variant is not found. The caller then falls back to its hardcoded hex, which is one literal for both themes: precisely the problem the token was introduced to remove, now invisible.

**Fix:** `BrushHelper.ResolveThemed`, which passes `Application.Current.ActualThemeVariant`. Kept as a **separate method** rather than an optional parameter, because an optional parameter is a thing somebody forgets and the failure is silent. A brush looked up once does not follow a later change of theme: see [the entry on a converter's brush](#a-brush-a-converter-looked-up-does-not-follow-the-theme).

⚠ **Off the UI thread, the variant read throws.** `ActualThemeVariant` and `RequestedThemeVariant` check the thread, so `ResolveThemed` called from a converter that a test calls outside a dispatch throws `InvalidOperationException`; `Resources`, `TryGetResource` and `FindResource` do not. Measured on Avalonia 12.1.3, headless on Windows 11, each read twice from a pool thread. ⭐ **Checked by [`BNCQ3006`](codequality.md#bncq3006)**, in Bennewitz.Ninja.CodeQuality: a converter whose `Convert` or `ConvertBack` reads either, itself, through a helper that reads `Application.Current`, or wherever the application is handed on.

⚠ **This is untestable without a headless app.** In ordinary unit tests `Application.Current` is null or resource-less, so the flat and themed lookups both land on the fallback and both look correct. `AppSeverityThemedLookupTests` installs a themed dictionary whose sentinel colours match no fallback, so the flat lookup fails instead of passing. Canary confirmed: swapping `ResolveThemed` → `Resolve` reddens it, and reddens nothing else in the suite.

⭐ **Checked by [`BNXQ1021`](xamlquality.md#rules)**: a lookup in compiled code, by a literal key and with no variant or a null one, of a key the scanned markup defines only in a variant's theme dictionary. Measured here for the rule on 12.1.3, headless: such a lookup found nothing in a `Light` or `Dark` dictionary, and found `Default`'s value where there was one. A key only a theme outside the scan defines it cannot see.

⚠ **The null need not be written, and the answer need not be nothing.** `FindResource(key)` and `TryFindResource(key, out …)` pass a null variant themselves, on a control as on the application, whatever the control's own `ActualThemeVariant` is. And where a theme keeps a value for the key where a null variant lands, outside its dark dictionary, as Semi does, the lookup finds that value: a real colour, the light one, so no fallback fires and nothing looks missing. In a dark application, `Application.Current.FindResource("FlyoutBackground")` answers White while every flyout draws Semi's dark grey `#43444A`, and a control in a dark window, asked the same way, answers White too. A style, a `DynamicResource` and a control template resolve in the control's variant, which is why what is drawn is right and only code that looks a key up by name is wrong. Pass the variant: `control.FindResource(control.ActualThemeVariant, key)`, or `Application.Current.ActualThemeVariant` for the application.

Read in Avalonia's source at 12.1.3: `ResourceNodeExtensions.FindResource(this IResourceHost, object key)` and `TryFindResource(this IResourceHost, object key, out object?)` call `TryFindResource(key, null, out value)` (`src/Avalonia.Base/Controls/ResourceNodeExtensions.cs`, lines 18 to 44); and `ResourceDictionary.TryGetResource(key, theme, out value)` looks in the variant's theme dictionary only when the variant is neither null nor `Default`, and then falls to the `Default` theme dictionary (`src/Avalonia.Base/Controls/ResourceDictionary.cs`, lines 188 to 221).

Measured once on Avalonia 12.1.3 with Semi.Avalonia 12.1.0.1 and .NET 10, headless on Linux with Skia, the application's `RequestedThemeVariant` being `Dark`, not reproduced here:

| Lookup | Answer |
|---|---|
| `app.FindResource(key)` | `White` |
| `app.FindResource(null, key)`, `Default`, `Light` | `White` |
| `app.FindResource(ThemeVariant.Dark, key)` | `#FF43444A` |
| `app.FindResource(app.ActualThemeVariant, key)` | `#FF43444A` |
| `window.FindResource(key)`, the window's `ActualThemeVariant` being `Dark` | `White` |
| `window.FindResource(window.ActualThemeVariant, key)` | `#FF43444A` |
| A templated `FlyoutPresenter`'s `Background` | `#FF43444A` |
| `SemiTheme` (`app.Styles[0]`) asked directly | no variant: `White`; `Dark`: `#FF43444A` |

### A `{StaticResource}` of a key only the `Light` and `Dark` dictionaries hold sets nothing on a control, and throws in a setter or a binding

**Symptom:** A flat palette is moved under `ThemeDictionaries`, and the build is clean. A control with `Background="{StaticResource Card}"` loses its background, with nothing thrown or logged. Elsewhere the view throws `KeyNotFoundException: Static resource 'Card' not found.` as it is made.

**Cause:** Read in the source at 12.2.2: the extension looks the key up in the variant of the theme dictionary it is written in, and outside one with no variant, which finds neither `Light`'s nor `Dark`'s, as the entry above says. On a control it then tries again once the control is in the tree, with `FindResource(key)`, no variant again, and sets the "unset" that gives.

**Fix:** Read a key that varies by theme with `{DynamicResource}`.

Measured on Avalonia 12.1.6 and 12.2.2, compiled, headless, on Windows and Linux, alike, with the application in `Light` and in `Dark`:

| Where `{StaticResource}` stands | What happens |
|---|---|
| On a control in a view | nothing is set, and **nothing is said** |
| In a setter, of a style or a control theme | `KeyNotFoundException` |
| In a binding's `TargetNullValue` | `KeyNotFoundException` |
| On an element of a control template | `InvalidCastException: Specified cast is not valid.` |
| `{DynamicResource}`, in a setter | the variant's brush |

---

### A brush a converter looked up does not follow the theme

**Symptom:** After a change of theme, part of a screen keeps the old palette, and which part changes as one navigates.

**Cause:** A converter runs when its binding's source changes. The theme is not the source, so a control keeps the brush it was given, while one built later gets the new one.

**Measured**, a row's `Background` under `Light`, then with the application's `RequestedThemeVariant` set to `Dark`:

| The background | `Light` | then `Dark` |
|---|---|---|
| by a converter that looks the key up with `ActualThemeVariant` | the light one | **the light one**; `Convert` was not called again |
| by a class the binding sets, and a style with a `DynamicResource` | the light one | the dark one |

The converter's gave the dark one only when the source was raised again.

**Fix:** Let the binding choose a class, and a style choose the brush: `Classes.high="{Binding …}"` with a setter of `{DynamicResource …}`. Where a converter has to give the brush, give one shared brush for each key and set its `Color` on `ActualThemeVariantChanged`; elements that hold it are drawn again. That second way was measured elsewhere, not reproduced here. A brush shared like that is read-only to everyone else.

⚠ **A test that calls `Convert` again passes on the broken code**: a fresh call under `Dark` gave the dark brush. The test that catches it keeps the brush, or the control, changes the variant, and does not convert again.

Measured on Avalonia 12.1.6 and 12.2.2 and .NET 10, headless on Windows, alike.

### AvaloniaEdit under Semi resolves only with the compat dictionaries

**Symptom:** Hosting an `AvaloniaEdit` `TextEditor` under `Semi.Avalonia` throws a
`KeyNotFoundException` as its template loads, or renders parts of the editor and its search panel
invisible. This is why the codebase carried a blanket "AvaloniaEdit is incompatible with
Semi.Avalonia" note for a long time.

**Cause:** AvaloniaEdit ships per-theme resource dictionaries keyed for Fluent and for Simple, and
Semi defines neither family. `docs/theme-audit-report.md` measures it: under bare Semi the Fluent
theme leaves **6** keys undefined and the Simple theme **9**. The distinction that matters is the
reference kind, not the count — a `DynamicResource` to a missing key paints an invisible control,
while a `StaticResource` **throws when the template loads**:

| Theme | Undefined under Semi | `StaticResource` (throws) |
|---|---:|---|
| AvaloniaEdit Fluent | 6 | `ContentControlThemeFontFamily`, `ControlContentThemeFontSize`, `ToolTipBorderThemeThickness` |
| AvaloniaEdit Simple | 9 | `ContentControlThemeFontFamily`, `FontSizeNormal`, `ThemeBackgroundBrush`, `ThemeBorderMidBrush`, `ThemeBorderThickness`, `ThemeForegroundColor` |

**Fix:** Nothing to do — `Resources/Compat/FluentKeys.Semi.axaml` and `SimpleKeys.Semi.axaml`,
merged in `App.axaml`, define every one of them, and the report scores both themes at **0**
undefined keys under "Semi + compat" across all six Semi variants. The blanket incompatibility
claim is therefore **stale**: it was accurate before those dictionaries landed and is not
accurate now.

Two things follow. Do not cite the old claim to reject AvaloniaEdit — re-read the report instead;
its "Undefined keys" table is regenerated by the `theme-audit` tool and is the authority. And if
the compat dictionaries are ever dropped from `App.axaml`, AvaloniaEdit is one of the hosts that
breaks **loudly** rather than subtly, because three of its missing keys are static.

---

### Semi's own strings are Chinese until `SemiTheme.Locale` is set, and the UI culture is never read

**Symptom:** Semi's built-in strings, such as the date and time pickers' field names, appear in Chinese in an English application, and setting `CultureInfo.CurrentUICulture` before the application starts does not change them.

**Cause:** Semi.Avalonia 12.1.0.1's `SemiTheme.axaml` includes `Locale/zh-cn.axaml` unconditionally, and only its `Locale` property swaps the strings; nothing in the theme reads `CurrentUICulture`. Measured on 12.1.3, headless, with Semi 12.1.0.1: `STRING_DATEPICKER_DAY_TEXT` read `日` with the UI culture set to `en-US` or `de-DE` before the application was built, and `day` with `Locale` set to `en-US`.

**Fix:** Set the locale on the theme, from the UI culture if that is what the application wants:

```xml
<semi:SemiTheme Locale="en-US" />
```

In code, `SemiTheme.OverrideLocaleResources` applies a locale's strings to an application or to one element.

### Semi's `TextBox` puts `InnerRightContent` in an `Auto` column, so wide inner content squeezes the text to nothing

**Symptom:** A `TextBox` with wide `InnerRightContent` leaves no room for its text.

**Cause:** Semi's `TextBox` template lays out its parts in a `Grid` whose columns are `Auto,*,Auto,Auto,Auto`, with `InnerRightContent` in column 4, an `Auto` column, beside the text's star column.

**Fix:** Cap the inner content's `MaxWidth` in `MeasureOverride`, from the width the box is offered, half of it in the case measured, and not from the box's own width, which sizes to its content. Invalidating the ancestors after setting the cap changed nothing visible there.

Measured on Avalonia 12.1.3 with Semi.Avalonia 12.1.0.1, headless on Linux, not reproduced here: a 183 px `TextBlock` as `InnerRightContent` left `PART_ScrollViewer` 0 px wide when the box was offered 220, 204 or 159 px, and 98 px wide at 319.

### Semi's `TextBox` pads its inner content whenever it is not null, hidden content included

**Symptom:** A `TextBox` whose `InnerLeftContent` is hidden still gives its text less room.

**Cause:** Semi's template pads the presenter of `InnerLeftContent` by the resource `TextBoxInnerLeftContentPadding`, `0,0,12,0`, whenever the content is not null, `IsVisible="False"` included; only null removes the padding. `InnerRightContent` is padded the same way, by `TextBoxInnerRightContentPadding`, `12,0,0,0`.

**Fix:** The padding resource resolves dynamically, so set it to 0 in the box's own resources and give the content a `Margin` for the gap, since a hidden control's margin is not measured. Or set the content to null while there is nothing to show, since only null removes the padding.

```xml
<TextBox.Resources>
    <Thickness x:Key="TextBoxInnerLeftContentPadding">0</Thickness>
</TextBox.Resources>
```

Measured on Avalonia 12.1.3 with Avalonia.Headless 12.1.3 and Semi.Avalonia 12.1.0.1, headless on Linux with Skia, not reproduced here: a hidden 22 px button as `InnerLeftContent` left the text 22 px wide where it had 34, in a box 143 wide, and the resource set to 0 in the box's resources removed the padding.

### Semi's `Button` has a `MinHeight` of 32, so a smaller `Height` is laid out at 32

**Symptom:** A `Button` given `Height="24"` is laid out 32 tall, and a short button inside a `TextBox` makes the box taller than expected.

**Cause:** Semi's `Button` sets `MinHeight` to 32, which wins over a local `Height`.

**Fix:** Set `MinHeight="0"` on a button meant to be smaller.

Measured on Avalonia 12.1.3 with Avalonia.Headless 12.1.3 and Semi.Avalonia 12.1.0.1, headless on Linux with Skia, not reproduced here: `Height="24"` laid out at 32, and a `Height="22"` button as a `TextBox`'s `InnerLeftContent` made the box 34 tall, not 32.

### Semi draws a `Button`'s label at weight 600, so a button set inline in text takes the text's weight only when it sets it

**Symptom:** A button set inline in a line of text, as a 📋 copy button after a path, draws its label heavier than the text around it.

**Cause:** Semi draws a button's label at `FontWeight` 600, `SemiBold`, whatever the weight of the text the button sits in.

**Fix:** Set `FontWeight` on a button set inline in text to the text's own weight.

Measured on Avalonia 12.1.3 and .NET 10 with Semi.Avalonia 12.1.0, headless on Windows 11, not reproduced here.

### Fluent's `Button` theme repaints the label as well as the fill when pointed at or pressed, so a style that sets only the fill shows Fluent's label on it

**Symptom:** Under the Fluent theme, a destructive button styled with a red fill shows a dark label while it is pointed at or pressed. Under Semi the same style keeps its label.

**Cause:** Read in the source: Fluent's `Button` theme, in its `Button.xaml` at lines 48 and 58, sets the content presenter's `Foreground` as well as its `Background` in `:pointerover` and in `:pressed`, and the `Foreground` it sets is dark on a destructive red fill. A style that sets only the fill in those states leaves Fluent's label. Semi's theme leaves the label alone in those states.

**Fix:** Set the label in the same states as the fill: a destructive style gives its `:pointerover` and `:pressed` states a `Foreground` beside each `Background`. Inferred, not measured: a `Foreground` set on the button alone does not win there, since Fluent's setters are conditional and aim at the part, for the reason the entry on a `TemplateBinding`'s priority gives.

Read in Avalonia 12.1.3's Fluent theme, not reproduced here; a headless test on Windows 11 that paints the label as Fluent does turned red with the destructive style's label setter removed.

### `TryGetGlyphTypeface` answers true for a font that is not installed

**Symptom:** A check that a font is there passes on a machine without it, and text is measured or drawn in another font.

**Cause:** `FontManager.TryGetGlyphTypeface` falls back to the platform's default face, and says it succeeded.

**Fix:** Compare the `FamilyName` of the face it gives with the name that was asked. Equality alone is too strict, since some installed families answer with a longer name.

Measured on Avalonia 12.2.2 with Skia and .NET 10, headless on Windows: a name no font has gave true and `Segoe UI`, the default. 35 of the 198 installed families answered with another name, as `Bernard MT` did with `Bernard MT Condensed`. On 12.1.6 on Linux the made-up name gave `DejaVu Sans`, not reproduced here.

### A window's `FontFamily` does not reach its flyouts, context menus and tooltips

**Symptom:** A window sets `FontFamily`, and whatever opens over it is drawn in the theme's font. Nothing says so.

**Cause:** A popup's own root is given a font by its control theme: `PopupRoot` and `OverlayPopupHost` each set `FontFamily` to a resource of the theme, as `Window` does. Read in the themes' markup at 12.2.2, and Semi's at 12.2.0. What they hold inherits that, and not the window's. A `ComboBox`'s drop-down takes the window's all the same.

**Fix:** Set the theme's own key in the application's resources, and not the window's property: `ContentControlThemeFontFamily` under Fluent and Simple, `DefaultFontFamily` under Semi.

```xml
<FontFamily x:Key="ContentControlThemeFontFamily">avares://App/Assets/Fonts#Inter</FontFamily>
```

Measured on Avalonia 12.1.6 and 12.2.2, headless with Skia, on Windows and Linux, alike but for the fonts, with popups in the window's overlay and, under Fluent and Semi, in a root of their own. The face was read from the glyphs:

| Under | Flyout, context menu, tooltip | Drop-down | In a `ThemeVariantScope` |
|---|---|---|---|
| Fluent, Simple | the theme's font | the window's | the window's |
| Semi | the theme's font | the window's | the theme's font |
| any of them, with its key redefined | the window's | the window's | the window's |

⚠ **A test reads the face, not the property,** which still names a font that was not found: `TextLayout.TextLines`, each line's `ShapedTextRun`s, and `GlyphRun.GlyphTypeface.FamilyName`.

### Redefining Semi's palette keys does not recolour Semi's controls; redefining their component tokens does

**Symptom:** An application redefines a key of Semi's palette in its own resources, such as the colour `SemiBlue5Color` or the brush `SemiColorPrimary`, and Semi's controls keep Semi's colour, though `Application.TryGetResource` returns the redefinition.

**Cause:** Read in Semi's source at `v12.1.0.1`: its control themes reference component tokens, such as `ButtonDefaultPrimaryForeground`, by `DynamicResource`, and each is a `StaticResource` alias, in Semi's own `Themes/Dark/*.axaml`, of a palette key, as `<StaticResource x:Key="ButtonDefaultPrimaryForeground" ResourceKey="SemiColorPrimary" />`. `SemiTheme.axaml` merges both the palette, `Tokens/_index.axaml`, and the dark tokens, and no Semi control template references the blue family directly. 92 dark component tokens derive from `SemiBlue*`, all aliasing the `SemiColorPrimary` family: Primary, Pointerover, Active, Disabled, Light, LightPointerover and LightActive. Read in Avalonia 12.1.3's source and the XamlX it pins: such an alias is a deferred entry of its dictionary. When it is added, it takes a snapshot of the resource nodes on the XAML parent stack, which runs through the theme's include chain, here `Themes/Dark/Button.axaml`, the dark `_index.axaml`, `SemiTheme`'s dictionary and `SemiTheme` itself, and ends with `Application.Current`. The first time anything looks the alias up, it searches that snapshot innermost first, and the first hit replaces the entry for good. Inside one dictionary, its own entries come first, then its theme dictionary for the variant, those that variant inherits, `Default`'s, and then its merged dictionaries, the last first. Semi defines the palette key in its own dictionaries, so the search ends there and never reaches the application, though the application is on the stack. Inferred from a text check of Semi's source: all 557 `StaticResource` references in its 51 dark theme files name keys defined inside Semi's own dark chain, so none falls through to the application. A control's `DynamicResource`, by contrast, climbs its styling parents to the application, whose `Resources` it searches before its `Styles`, so a component token the application redefines wins. Drawn here on Avalonia 12.1.3 by the theme audit's pixel tests, `DrawnColourTests`: an alias reads its own dictionaries before the application's resources, in the variant of the theme dictionary around it.

**Fix:** Redefine the component tokens the controls read, such as `ButtonDefaultPrimaryForeground`, `CheckBoxCheckedDefaultBackground` and `TextBoxFocusBorderBrush`, not the palette keys behind them. Rewriting Semi's own palette dictionary at startup was not tried.

Measured on Avalonia 12.1.3 with Avalonia.Headless and Skia, and Semi.Avalonia 12.1.0.1, dark variant, headless on Linux, not reproduced here: magenta redefinitions of `SemiBlue5Color` or `SemiColorPrimary`, put directly in `Application.Current.Resources` or in a `ResourceDictionary` added to `Application.Resources.MergedDictionaries` whose `ThemeDictionaries` held the key under `ThemeVariant.Dark`, before any window existed, changed nothing: a default `Button`'s `Foreground`, a checked `CheckBox`'s `Border#NormalRectangle` background and a focused `TextBox`'s `Border#PART_ContentPresenterBorder` border all stayed `#54A9FF`, 0 magenta pixels against 111, 205 and 448 blue ones. Redefining the three component tokens instead turned all three magenta, 100, 156 and 452 px, with 0, 40 and 0 blue left, the 40 being the checked box's border, a fourth token left alone, alike in both places. Each case ran in a process of its own, and one process running all seven in turn read the same, so it is not a once-per-process cache. At baseline the `Button`'s `Foreground` is the very brush the application resolves for `SemiColorPrimary`.

---

## Templates / controls

### `DataTemplate`s match in DECLARATION ORDER — a subclass template must be declared BEFORE the base type's

**Symptom:** A new view-model that derives from an existing one renders with the *base* type's template; the new template appears to be ignored.

**Cause:** Avalonia walks the `DataTemplates` collection in order and takes the first template whose type matches. A `DataTemplate` for the base type matches derived instances too, so whichever is declared first wins.

**Fix:** Declare the most-derived template first.

```xml
<!-- ModelPropertyEditorViewModel : EnumPropertyEditorViewModel -->
<DataTemplate x:DataType="vm:ModelPropertyEditorViewModel"> ... </DataTemplate>   <!-- FIRST -->
<DataTemplate x:DataType="libvm:EnumPropertyEditorViewModel"> ... </DataTemplate> <!-- base, after -->
```

Reference: `PropertyEditorWrapper.axaml` — the `model` picker template sits immediately above the generic enum template for exactly this reason.

### A data template that hands out one control twice can freeze the application, or end it

**Symptom:** "The control … already has a visual parent". The application handles the exception, and then stops answering. Or it is gone, with "Stack overflow" and no exception at all.

**Cause:** Read in the source at 12.2.2: `ContentPresenter` makes itself the child's inheritance parent before it adds the child, which is what throws. After the throw the child still inherits from the second presenter. Where that presenter lies inside the child, the child inherits from itself.

**Measured**, with a template that returns the same `ContentControl` each time:

| The second presenter | What came |
|---|---|
| beside the first | the exception; the control then inherits from the second, whose child it is not |
| inside the control, with an inherited value set on the way, `FontSize` on its owner | the exception; then reading an inherited value that nobody set **never returned** |
| inside the control, with none | **the process ended by a stack overflow**, which nothing can catch |

**Fix:** Build a new control each time a template is asked. Where one instance must be shown, set it as the `Content` of one presenter, and take it out there before it goes elsewhere. To see a cycle, follow `((IStyleHost)control).StylingParent` with a limit.

Measured on Avalonia 12.1.6 and 12.2.2, headless with Skia, on Windows and Linux, alike.

### Opening an `AutoCompleteBox` filters by its current text, so after a selection it lists one item

**Symptom:** After the user picks an item, opening the drop-down again, from a chevron or in code, lists only that item, or only the items whose text matches it.

**Cause:** Opening the drop-down repopulates it with the current `Text` as the search, through `FilterMode`, or through the `ItemFilter` delegate when `FilterMode` is `Custom`, which setting an `ItemFilter` makes it. The delegate applies only in `Custom` mode, so `FilterMode = None` switches it off too. A mode changed while the drop-down is open waits for the next time it is populated. Measured on 12.1.3, headless, with four items after selecting `banana`: `StartsWith` shows 1; `FilterMode = None` set before opening shows 4, with an `ItemFilter` set or without one; set while the drop-down is already open, it still shows 1 until the drop-down is closed and reopened.

**Fix:** Set `FilterMode = None` before opening, and restore the original mode, which is `Custom` when an `ItemFilter` is set, when the drop-down closes:

```csharp
AutoCompleteFilterMode original = box.FilterMode;
box.FilterMode = AutoCompleteFilterMode.None;       // an ItemFilter applies only in Custom mode
EventHandler? restore = null;
restore = (_, _) => { box.FilterMode = original; box.DropDownClosed -= restore; };
box.DropDownClosed += restore;
box.IsDropDownOpen = true;
```

Measured the same way with an `ItemFilter` set: 4 shown while open, `Custom` again after it closes, and 1 on the next open.

---

### A `TabControl` bound to `ItemsSource` names its `TabItem`s from the ITEM, not the `ItemTemplate`

**Symptom:** A screen reader announces `Namespace.Type.FullName` for every tab, while the AXAML plainly contains an `AutomationProperties.Name`.

Avalonia takes a generated container's automation name from the bound **item**. Putting `AutomationProperties.Name` inside the `ItemTemplate` names the `TextBlock` *inside* the header and leaves the focusable `TabItem` falling back to `ToString()`. When the template renders more than one element there is no single header text to infer from either.

**Both of this repo's `ItemsSource`-bound TabControls had it — a 100% hit rate on the pattern.** Measured through UI Automation on the running apps:

| View | Announced |
|---|---|
| `OpenCodeArtifactsPageView` (5 tabs) | `…Artifacts.OpenCodeArtifactTabViewModel` |
| `SettingsGroupEditorView` (6 tabs) | `…Settings.GroupTab` |

⛔ **`AxamlAccessibilityCoverageTests` cannot catch this and scored both files clean.** It asserts on `AutomationProperties.Name` attributes present in the markup — and in both cases the attribute *was* present, on the wrong element. The name that reaches the user comes from a view-model, which no scan of the markup can evaluate.

**Fix:** override `ToString()` on the item type, returning an explicit automation name and falling back to the visible header. `ItemsSourceBoundTabsTests` resolves each such TabControl's `ItemTemplate` `x:DataType`, finds the file declaring it, and fails without the override.

> The "name comes from the item" rule applies to any `ItemsSource`-generated container — but ⛔ **the FALLBACK does not, and neither does the fix.** An application's nav `TreeViewItem`s were audited afterwards and were broken too; see the next entry. Do not assume `ToString()` is the answer for a container that is not a `TabItem`.

⭐ **Checked by [`BNXQ1009`](xamlquality.md#rules)**, which reads what names each generated row: a container style or theme, the item template's root, and last the `ToString()` of the type the template's `x:DataType` names. Measured on 12.1.3 for the rule: a `TextBlock` root with text names a tab, and so does a panel root that declares `AutomationProperties.Name`. The second holds from 12.1.2 on; before it, the framework's source reads only a `TextBlock` root's text.

---

### A `TabControl` gives every tab one content view, and only its `DataContext` changes

**Symptom:** Whatever the content view holds belongs to the tab control, not to a tab. In a log viewer with a tab per open file, one log view served every tab: its scroll position, sideways offset, splitter heights and focus went with the tab control, so switching tabs showed the next file at the last one's place. And anything a tab handed the view through an attached property stayed attached after the tab was left, so keys pressed in one file moved another.

**Cause:** Read in Avalonia's source at 12.1.3. With no `PageTransition`, the selected content goes to the one `PART_SelectedContentHost` (`src/Avalonia.Controls/TabControl.cs`, lines 285 to 287 and 312 to 321). A `DataTemplate` is an `IRecyclingDataTemplate`, and `ContentPresenter.CreateChild` hands it the old child (`src/Avalonia.Controls/Presenters/ContentPresenter.cs`, lines 641 to 644), which `DataTemplate.Build` returns as it is (`src/Markup/Avalonia.Markup.Xaml/Templates/DataTemplate.cs`, line 33, `existing ?? ...`). So one view is built, and each tab only moves its `DataContext`.

**Fix:** Keep per-tab state out of the view, or keep it per data context and save and restore it when the data context changes; the entry on `OnDataContextBeginUpdate` under *Bindings / view-model* says where the data context being left can be read. An attached property that hands a control to something must release `args.OldValue` before handing it to `args.NewValue`, or every earlier tab's handler stays on the control.

Measured on Avalonia 12.1.3 and .NET 10, headless on Linux with Skia, not reproduced here, red in a headless fixture before the fix and green after it: with two files open the window held one instance of the log view, its `DataContext` moving between the two files' view models.

### A tab shown again joins no logical tree and inherits nothing anew, so only its visual parent tells

**Symptom:** Code that starts work in `AttachedToLogicalTree`, or when an inherited property changes, runs once for a tab's content, and never again as the tab is left and shown.

**Cause:** A tab's content stays the logical child of its `TabItem` while another tab is shown. It leaves and joins the visual tree alone.

**Measured**, with a control in each of two tabs. As the control was first shown: a logical and a visual join. As its tab was left and shown again: `DetachedFromVisualTree` and `AttachedToVisualTree`, with `VisualParent` going to null and back, and nothing else.

The same holds, more so, of a container written as an item itself, a `ListBoxItem` in `Items`, in a virtualizing panel. Scrolled away, it stays in the panel with `IsVisible` false; back, it is made visible. `ContainerPrepared` came once and `ContainerClearing` never, where a row made for an item had both each time.

**Fix:** Use the visual tree's events, and for a container that is its own item, `IsVisible`.

Measured on Avalonia 12.1.6 and 12.2.2, headless with Skia, on Windows and Linux, alike. That `MultiPage` and `NavigationPage` do as a `TabControl` does was reported with it, measured on 12.1.3, and not reproduced here.

### `ItemsControl.ItemsControlFromItemContainer` finds no list for a `CarouselPage`'s pages

**Symptom:** It gives null for a page that is plainly shown by an items control.

**Cause:** Read in the source at 12.2.2: it walks logical parents. A page's logical parent is the `CarouselPage`, and the list, `PART_Carousel`, is in that page's template.

**Fix:** Ask the panel: the page's `GetVisualParent()` is a `VirtualizingCarouselPanel`, whose `TemplatedParent` is the list. The list's own `IndexFromContainer` knows the page. For a `ListBoxItem` the method works.

Measured on Avalonia 12.1.6 and 12.2.2, headless with Skia, on Windows and Linux, alike.

### A `TreeViewItem` generated from `ItemsSource` has NO automation name — not from the template, not from `ToString()`

**Symptom:** A screen reader announces *nothing at all* for every row of a navigation tree, while the AXAML plainly contains `AutomationProperties.Name` and the `TreeView` itself is correctly named.

Same underlying rule as the `TabControl` entry above — the container's name does not come from the `ItemTemplate` — but the fallback is different, and that changes the fix:

| Container | Fallback when the template root is not a lone text element | Fix |
|---|---|---|
| `TabItem` | the item's `ToString()` → announces the **type name** | override `ToString()` |
| `TreeViewItem` | **nothing — an empty name** | `AutomationProperties.Name` on the container, via a `Style` |
| `ListBoxItem` | the item's `ToString()` → announces the **type name** | either works — see the `ListBox` entry below |
| `ComboBoxItem` | the item's `ToString()` → announces the **type name**, and a `record`'s synthesized one announces **every property** | override `ToString()` |
| `ItemsControl` | **not in this class** — its `ContentPresenter` takes no focus, so the name comes from whatever focusable control the template contains | name that control |

⚠ **A `record` used as an `ItemsSource` item is the worst case of the `ToString()` fallback**, because the synthesized implementation is plausible-looking text rather than an obviously-wrong type name: `EssentialsEnumOption { Value = NotSet, Label = Not set, Description = Writes nothing… }` announced for every row. Measured on `OpenCodeEssentialsView`'s picker: with `public override string ToString() => Label;` the four rows announce `Not set` / `Never update` / `Notify only` / `Update automatically`. ⭐ Return the **label**, never the committed value — the value is an internal discriminator.

⛔⛔ **A `ToString()` override does NOT fix a `TreeViewItem`.** Measured: a probe override returning `"PROBE-" + Title` on `NavigationNodeViewModel` never reached UIA — all 26 rows stayed empty. The empty name is itself the tell, because `ToString()` can never *return* empty.

⛔⛔ **A lone bound `TextBlock` as the template root does NOT supply the name either.** Both `ItemsSource`-bound navigation trees in two applications were broken, measured via a UIA `ControlViewWalker` census on both running apps:

| View | Template root | Rows before | Rows after |
|---|---|---|---|
| the first app's `Views/MainWindow.axaml` | `Panel` (divider `Border` + icon/title `StackPanel`) | 26 × `[]` | 24 × `[Essentials]`, `[Claude Code]`, `[General]`, … |
| the second app's `Views/MainWindow.axaml` | a single `<TextBlock Text="{Binding Title}" />` | 3 × `[]` | `[OpenCode]`, `[OpenCode TUI]`, `[Artifacts]` |

Each tree's own `Tree` element was already named `Settings navigation` in both apps, which is part of why this survived so long — the container is named, so a spot check looks healthy.

⚠⚠ **Beware the harness recipe that hid this.** The UIA navigation recipe in the applications' notes locates a page by finding the `Text` **leaf** whose name is the page title and walking **up** to its `TreeItem` ancestor. That works, and it made the second app's tree look correctly labelled when only the inner `TextBlock` ever was. A first draft of the guard below trusted that and passed any lone-text template — an escape hatch that would have vouched for a tree announcing nothing. **Read the container's own `Name`, not a descendant's.**

**Fix** — a style setter on the generated container:

```xml
<Style Selector="TreeViewItem" x:DataType="libvm:NavigationNodeViewModel">
    <Setter Property="AutomationProperties.Name" Value="{Binding Title}" />
</Style>
```

⚠ **`x:DataType` on the `Style` is required**, not decorative: without it the setter's binding is a reflection binding, which is an `IL2026` trim error in this repo. It compiles clean with it.

⚠ **Do not name a decorative row.** The two divider nodes carry the vestigial `Title` `"─────────────"` — thirteen box-drawing characters the template has never rendered (it draws a 1px `Border`) — so binding `Name` to `Title` made them announce thirteen glyphs each. `AutomationProperties.AccessibilityView="Raw"` drops an element from the control view; applying it to every row took the census from 26 to 0, confirming the lever. `BoolToAccessibilityViewConverter` applies it to dividers only, so a screen reader walks 24 rows rather than 26.

⛔ **`AxamlAccessibilityCoverageTests` scored both files clean, and a baseline of zero was quoted as evidence.** Guarded instead by `ItemsSourceBoundTreeViewsTests`, which requires every `ItemsSource`-bound `TreeView` to declare a container-naming `Style` — no exceptions, for the reason above. Canaried in both directions and per-file: dropping either app's style reds only that app, dropping both names both, and a *scoped* `TreeView > TreeViewItem` selector is still accepted (the `>` inside the attribute value breaks a naive tag regex — the guard skips quoted strings).

⭐ **Checked by [`BNXQ1009`](xamlquality.md#rules)**: a `TreeView` generated from `ItemsSource` is reported, whatever its template shows, unless its `ItemContainerTheme` or a `Style` for `TreeViewItem` that reaches it sets `AutomationProperties.Name`. Measured on 12.1.3 for the rule: either way names the nested levels too.

---

### A `ListBox` bound to `ItemsSource` announces the item's type name for every row

**Symptom:** A screen reader reads `Bennewitz.Ninja.<…>.SomeViewModel` for each row of a list, once per row, while the rows render perfectly on screen.

Third container type, same rule, and **all four `ItemsSource`-bound ListBoxes across the same two applications had it** — the pattern's hit rate is now 8 for 8 across `TabControl`, `TreeView` and `ListBox`. Found by running one of them and reading the search results after building an unrelated feature on that surface:

| View | Item type | Rows before | Rows after |
|---|---|---|---|
| `Views/MainWindow.axaml` (search results) | `SearchResultViewModel` | 5 × `[…Search.SearchResultViewModel]` | `[share, OpenCode › Sharing. Critical: On auto, every session is uploaded to a shareable link.]` |
| `Views/HooksEditorView.axaml` | `HookEventGroup` | type name | `[PreToolUse, 2 hooks]` |
| `Views/McpServersEditorView.axaml` | `McpServerEntry` | type name | `[my-server, stdio]` |
| `Keybinds/OpenCodeKeybindEditorView.axaml` | `OpenCodeKeybindActionViewModel` | type name | `[Share current session, <leader>s]` |

⚠ **Only the first row of that table was measured before and after.** The other three are the same container type generated the same way and were fixed by the same mechanism; the guard proves the override is present, but they have not individually been seen on screen.

**Fix** — either the `ToString()` override (as for a `TabItem`) or a container-naming `Style` (as for a `TreeViewItem`). Both genuinely work here, which is why `ItemsSourceBoundListBoxesTests` accepts either while its two sibling guards each require exactly one. The convention is an `AccessibleName` property with `public override string ToString() => AccessibleName;`, matching `OpenCodeArtifactTabViewModel`.

⭐ **Put in the announcement whatever the row conveys visually and only visually.** Each fix above carries a count, a transport, a key summary, or a severity, because those are rendered beside the label and a reader gets none of them otherwise. A row whose dot says "Critical" is the clearest case: the dot's own `HelpText` is on an inner `TextBlock`, and a reader announcing the **container** does not necessarily read a child's help text.

⚠ **An `ItemsControl` is not in this class and is deliberately not scanned.** It generates non-focusable `ContentPresenter`s, so the announced name comes from the focusable control inside the template. One app's search popup is an `ItemsControl` of `Button`s carrying an explicit `AutomationProperties.Name`, which is why the *same view-model* was broken in one app and correct in the other — a per-app difference no view-model test can see.

⭐ **Checked by [`BNXQ1009`](xamlquality.md#rules)**, for a `ListBoxItem` and a `ComboBoxItem` as for a `TabItem`. ⚠ A `Style` whose selector is `ListBoxItem` alone does not reach a `ComboBoxItem`, although one derives from the other, because a type selector matches exactly: write `:is(ListBoxItem)` or `ComboBoxItem`. Measured on 12.1.3. ⚠ So a type selector naming `Control` matches no real control at all, every one being a subclass: in a `Grid`'s `Styles`, `Control.x` setting `VerticalAlignment` to `Top` left a `TextBlock` with the class at `Stretch`, where `:is(Control).x` and `TextBlock.x` set it. Measured on 12.1.3 headless on Linux, in a row template where such a style had matched nothing since a port, and here on Windows, each twice.

---

### `AutomationProperties.Name` is IGNORED on a `TextBlock` — its `Text` always wins

**Symptom:** A screen reader announces a glyph, an icon character, or the visible text, no matter what `AutomationProperties.Name` is bound to. No warning, no binding error.

Avalonia's `TextBlock` peer reports the control's own `Text` as its automation name. An explicit `AutomationProperties.Name` does not override it. Measured through UIA on the running app: a severity dot bound to a full sentence announced `▲`, and a banner bound to `"Critical: …"` announced its visible sentence instead.

⛔ **This makes a whole class of markup a silent no-op.** One application had **15** `AutomationProperties.Name="{Binding DisplayName}"` attributes on `TextBlock`s; every one is dead. Nobody noticed because in each case the `Text` *already* equals `DisplayName`, so the announced result was accidentally correct.

⚠ **Wrapping the `TextBlock` to carry the name makes it worse, two ways** — both measured:

| Wrapper | Result |
|---|---|
| `Border` | **no automation peer at all**, so the element vanishes from the control view |
| `ContentControl` | same — no peer, element absent |

Combined with `AutomationProperties.AccessibilityView="Raw"` on the inner glyph, the indicator became *invisible* to assistive tech — strictly worse than announcing the glyph.

**Fix:** use `AutomationProperties.HelpText` for the sentence and let `Text` be the name. UIA announces name then help text, so the user hears `"▲, Critical: Filesystem snapshots are your undo."` This is also already the convention in `PropertyEditorWrapper.axaml`, where each property's description rides `HelpText` on its label.

⭐ **A UIA dump reports `Name` by default, so `HelpText` looks absent unless you ask for it** — read `element.Current.HelpText` explicitly before concluding the annotation did not apply.

**Where the announcement must differ from the text**, `HelpText` is not enough, since what is announced still begins with the text. A `TextBlock` of the application's own does it, with a peer that prefers the name:

```csharp
public sealed class NamedTextBlock : TextBlock
{
    protected override Type StyleKeyOverride => typeof(TextBlock);   // so styles for TextBlock still reach it

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    private sealed class Peer(NamedTextBlock owner) : TextBlockAutomationPeer(owner)
    {
        protected override string? GetNameCore() =>
            AutomationProperties.GetName(Owner) is { Length: > 0 } name ? name : base.GetNameCore();
    }
}
```

Measured on Avalonia 12.1.6 and 12.2.2, in a window on Windows read through UI Automation, alike. With the text `Hello, Grace.` and the name `Greeting: Hello, Grace.`, a stock `TextBlock` gave the text and this one the name. With no name, or an empty one, it gave the text. A name set later was read as set, a style for `TextBlock` reached it, and it was in the control view and the content view. A screen reader itself was not tried.

---

### `AutomationProperties.HelpText` hides a validation error from a screen reader

**Symptom:** An input shows its error on the screen, and a screen reader never says it.

**Cause:** Read in the source at 12.2.2: `ControlAutomationPeer.GetHelpTextCore` gives the first of these that is not blank: the help text, the validation errors, a tooltip that is a string, the placeholder.

**Measured**, by the peer's `GetHelpText()` on a `TextBox` with a tooltip and a placeholder: with a help text, "help", error or not. With none, the error; with neither, the tooltip.

⚠ An error that is an `Exception` is read by its `ToString()`: "System.Exception: too long". One that is a string is read as it is.

**Fix:** Give the help text only while `DataValidationErrors.HasErrors` is false.

Measured on Avalonia 12.1.6 and 12.2.2, headless with Skia, on Windows and Linux, alike. A screen reader itself was not tried.

### Taking an `AutomationId` away changes nothing where the control has a `Name`

**Symptom:** A test finds a control by its automation id. To see the test fail, the `AutomationId` is taken out of the markup, and the test still passes.

**Cause:** A control's peer answers `AutomationProperties.AutomationId`, and where none is set, its `Name`. With `x:Name="Copy"` beside an id of `Copy`, the answer is `Copy` with or without the id.

**Fix:** To break it, give the control a different id, not none. An empty one breaks it too, since a peer answers the empty id and not the name. A test can tell the two apart first by reading the attached property: `AutomationProperties.GetAutomationId(control)` is null where only the name answers. For the control itself, [`BNXQ1007`](xamlquality.md#rules) reports one with a name and no id.

Measured on Avalonia 12.1.6 and 12.2.2, headless, on Windows and Linux, alike.

### A `ContentControl` names itself with its content's raw text, the mnemonic underscore and any emoji included

**Symptom:** A `Button` whose content is `_Save` reports the automation name `_Save`, and one whose content starts with an emoji reports the emoji as part of its name. A UI test that looks the button up by its visible text, `Save`, does not find it.

**Cause:** With no `AutomationProperties.Name`, `ContentControlAutomationPeer` takes the name from the presented text, and a string is presented by an `AccessText` whose `Text` keeps the underscore that marks the access key. Measured on 12.1.3, headless: `Button` `_Save` gave `_Save`, `CheckBox` `_Remember me` gave `_Remember me`, `Button` `💾 Save` gave `💾 Save`, and `Label` `_Name` gave `Name`, since a `Label` strips it. With `AutomationProperties.Name="Save"`, the `Button` gave `Save`.

**Fix:** Set `AutomationProperties.Name` on every content control whose content carries an access key or a glyph. `BNXQ1002` requires it on interactive controls.

---
---

### An `AutoCompleteBox` reports `ControlType.Group`, and a `NumericUpDown`'s inner `TextBox` is a separate element that needs its own name

**Symptom:** A UIA sweep that queries the obvious control types — `Edit`, `ComboBox`, `CheckBox` — finds the free-form pickers **missing** and reports several unnamed `Edit` elements instead. It reads exactly like `AutomationProperties.Name` having been ignored.

**It has not been.** Measured on an application's Essentials page, where three `AutoCompleteBox`es and three `NumericUpDown`s each carry `AutomationProperties.Name="{Binding Title}"`:

| Control in markup | What UIA actually exposes |
|---|---|
| `AutoCompleteBox` | one `ControlType.Group`, **correctly named**, keyboard-focusable — plus one `ControlType.Edit` child (its templated `TextBox`), which was unnamed and is the element that actually takes focus |
| `NumericUpDown` | one `ControlType.Spinner`, **correctly named** — plus one `Edit` child that was unnamed and takes the focus, and two `Button`s that announced their own type name |

So the name arrives — but it arrives on the composite's own peer, and the inner `TextBox` is a distinct element that had no name of its own. Both apps behaved identically, and had since the first `NumericUpDown` shipped.

⛔ **That distinction is the whole defect, because the composite never HOLDS focus.** Measured with `HasKeyboardFocusProperty`: True on the inner `Edit`, False on the correctly-named `Spinner` above it. So the `AutomationProperties.Name` every view carefully binds sat on an element a screen-reader user never lands on — 6 number fields and 8 pickers. **Fixed 2026-09-08** by copying the host's name down to the part, in the same theme file as the spin buttons below. No new string: the name is the host's own, already localised by whatever the view bound.

```xml
<Style Selector="NumericUpDown /template/ TextBox#PART_TextBox">
    <Setter Property="AutomationProperties.Name"
            Value="{Binding $parent[NumericUpDown].(AutomationProperties.Name)}" />
</Style>
```

⚠ **Scope such a selector to the control whose `TemplatedParent` OWNS the part, which is not always the one it renders inside.** `PART_TextBox` draws within the `ButtonSpinner` but belongs to the `NumericUpDown`'s template, so a `ButtonSpinner /template/` selector — the natural guess from the UIA tree — matches nothing. UIA shows nesting; it never shows template ownership. Read `TemplatedParent` from a headless dump instead of reasoning about it; the guard asserts it so the selector and the test cannot drift apart.

A host the view left unnamed copies down an empty string and stays unnamed — deliberately, so this cannot paper over a genuinely missing name. One `AutoCompleteBox` on an application's Model & Effort page is in exactly that state, and the app-wide count of blank-named focusable `PART_TextBox` instances went 15 → 1 rather than to zero for that reason. The container and the focused field now carry the same name, so a screen reader may say it twice; that verbosity is the right side of the trade against a focused field with no name at all.

⛔ **The trap is the probe, not the app.** Enumerate by `TrueCondition` and read `Current.ControlType.ProgrammaticName`, or filter to `Current.IsKeyboardFocusable` — the focus targets are what a screen reader actually lands on. ⛔ They did **not** line up with the markup one-for-one, which an earlier revision of this entry claimed: the composite reports itself focusable yet never holds focus, so the focusable set included both it and its unnamed inner `Edit`. `IsKeyboardFocusable` tells you what *can* take focus; only `HasKeyboardFocusProperty` tells you what *does*. `AutomationElement.FocusedElement` is no substitute — it is global, and from an agent session the app usually cannot be brought foreground, so it returns the desktop's `Pane class=#32769`. Querying a hand-picked list of control types produced a confident false conclusion here, and the count of unnamed `Edit`s (six) happened to look like a plausible defect: 3 + 3.

⚠ **A `NumericUpDown`'s spin buttons announced `Avalonia.Controls.PathIcon`** — same `ToString()` fallback as the `ItemsSource` container cases above, because Avalonia's default template gives them no name and their content is a `PathIcon`. Twelve of them in one application (Essentials, General, Sandbox, Backup / Restore) and six on another's Essentials page. **Fixed 2026-09-08.**

⛔ **On Avalonia 12.2.2 they announce nothing at all**, so a guard that looks for a type's name passes on them. Measured headless on 2026-12-23, on 12.1.3 and 12.2.2 under Fluent, Simple and Semi: a button whose content is a control is named by the first text that control shows, and has an empty name when it shows none. Both spin buttons, whose content is a `PathIcon`, or a `Path` under Simple, went from the type's full name to an empty one, and so did a `Button` holding a `PathIcon`; a `Button` holding a panel with an icon and a `TextBlock` went from `Avalonia.Controls.StackPanel` to the text. Content that is data still falls to `ToString()`: Semi's clear button, whose content is a geometry, announces `Avalonia.Media.StreamGeometry` on both. Look for an empty name as well as a type's. The fix below names the button on either version.

This one cannot be fixed from a view, and no widening of the AXAML scan reaches it: the buttons exist only inside `ButtonSpinner`'s control template, so there is no element in any markup to annotate or to scan. They are named from the theme instead — `src/ScopedEditors.AvaloniaUI/Themes/AccessibilityNames.axaml` in [`Bennewitz.Ninja.AppKit`](https://github.com/JanusMael/Bennewitz.Ninja.AppKit), included by `SemiBundle.axaml`, which is the one line both apps' `App.axaml` already take from the shared library:

```xml
<Style Selector="ButtonSpinner /template/ RepeatButton#PART_IncreaseButton">
    <Setter Property="AutomationProperties.Name"
            Value="{x:Static loc:WrapperStrings.LabelSpinnerIncrease}" />
</Style>
```

The `/template/` combinator is not optional — a selector without it does not reach an element that lives inside a control template. The two strings come from `WrapperStrings` so a host localises them through the same `Resolver` hook as the wrapper chrome.

**Guard:** ScopedEditors' `tests/ScopedEditors.Tests/Themes/TemplatePartAutomationNameTests.cs` builds a real templated `NumericUpDown` on the headless UI thread — in an app that loads exactly the host's `SemiBundle.axaml` include — and reads its automation PEERS, because the `ToString()` fallback lives in the peer and only the peer can show it is gone. It asserts its own premise first (one `ButtonSpinner`, one button per part name), since a template whose parts get renamed would otherwise hand the test an empty set to pass over.

⭐ **Related:** `CopyFromScreen` captures the **physical screen**, so screenshotting a background window silently yields whatever is on top of it — for one run here, the editor that launched the harness. Force the window foreground first (`ShowWindow` + `SetWindowPos` topmost + `SetForegroundWindow`) or treat the UIA dump, not the image, as the evidence.

### Semi's templates hold interactive parts with no name, tooltip or id of their own

**Symptom:** A walk of the automation tree, or of the visual tree, that holds every `Button`, `ToggleButton`, `RepeatButton` and `TextBox` to a name, a tooltip and an id reports parts that appear in no view's markup, however carefully every view names its controls.

**Cause:** Semi.Avalonia 12.1.0's templates write interactive parts and give them none of the three:

| Control | Parts with no name, tooltip or id |
|---|---|
| `TextBox` | `PART_ClearButton`, a `Button`, and `PART_RevealButton`, a `ToggleButton`, or from 12.1.0.2 a `ToggleSwitch`, both hidden by default |
| `NumericUpDown` | `PART_TextBox`, and its `ButtonSpinner`'s `PART_IncreaseButton` and `PART_DecreaseButton` |
| `AutoCompleteBox` | `PART_TextBox` |
| `ComboBox` | `ClearButton` and `PART_EditableTextBox`, hidden while it is not editable |
| `Expander` | `ExpanderHeader`, a `ToggleButton` |

A `ScrollBar`'s four `RepeatButton`s and its `Thumb` are the exception: the template names them, in English, as "Line up", "Column left", "Position" and the rest.

**Fix:** Name a part from the theme, with a style that reaches into the template, as the `NumericUpDown` entry above does for its inner `TextBox` and its spin buttons, scoped to the control whose template owns the part. Where the template sets the value itself, as the scroll bar's does its names, the style needs an activator, by the `TemplateBinding` entry under *Styling / theming*. A walker that treats these parts as findings needs either the names or a list of the parts it leaves to the theme.

Measured on Avalonia 12.1.3 with Avalonia.Headless and Semi.Avalonia 12.1.0, headless, `new SemiTheme()` on the application, not reproduced here. The theme's markup is not in a consumer's scanned markup, so no rule in this repository can see these parts.

⚠ **A selector by the exact type loses `PART_RevealButton` from Semi 12.1.0.2**, silently. Measured there and on 12.2.0: `ToggleButton#PART_RevealButton` picks nothing, since a type selector asks for the style key itself, and `:is(ToggleButton)#PART_RevealButton` picks it in every version. On 12.1.0 both do.

### Before 12.1.3, a list's selection reaches a Windows UIA client EMPTY — and no headless test can show it

**Symptom:** A UI Automation client asks a list what is selected and gets nothing. `SelectionPattern.GetCurrentSelection()` returns 0 items while a row is selected, painted, and its own `SelectionItemPattern.IsSelected` reads True. Every selecting control on Windows, in Avalonia 12.0.0 through 12.1.2.

**Cause:** The peers are right; the array is lost on its way to the client. `SafeArrayRef.CreateFromObjects` sized the SAFEARRAY to the buffer it rented from `ArrayPool` rather than to the selection, so a one-item selection became a 16-slot array, and it filled a slot only when `ComWrappers.TryGetComInstance` succeeded, which it never does for Avalonia's plain managed peers. The client received an array of nulls. A `ComboBox` hides this, because it also exposes `ValuePattern` with the selected text; a `ListBox` has no such fallback. The same path carried `ITableProvider`'s row and column headers, `ITableItemProvider`, and `ITextProvider`'s selection and visible ranges, so those came back empty too. Fixed upstream in [AvaloniaUI/Avalonia#22151](https://github.com/AvaloniaUI/Avalonia/pull/22151), released in 12.1.3.

⛔ **A headless fixture cannot catch it.** The headless platform never goes through the Win32 marshalling where the bug lived. Measured on a WPF-to-Avalonia port: `headless=1, live=0` with the same peer. A green headless test says nothing about what a screen reader or a UIA-driven test sees on Windows.

**Fix:** Avalonia 12.1.3 or later. From `2026.3.924`, `Bennewitz.Ninja.AppServices.Avalonia` and `Bennewitz.Ninja.ScopedEditors.Avalonia` require it, so a host that references Avalonia directly at an earlier version fails restore with `NU1605` until it raises that reference.

### A `ListBox` advertises `ScrollPattern`, but its scroll provider never resolves — unfixed as of 12.1.3

**Symptom:** A UIA client scrolls a list through the list, and nothing happens. The `ListBox` advertises `ScrollPattern`, yet answers `VerticallyScrollable=False`, `VerticalScrollPercent=-1` and `VerticalViewSize=0`, and `Scroll()` and `SetScrollPercent()` do nothing. Measured headless and live on Windows. The list's own `ScrollViewer` peer answers correctly: `True`, `0`, and the real view size.

**Cause:** In `ItemsControlAutomationPeer`, every `IScrollProvider` member reads a private `_scroller` field, and the only assignment to it is inside the `protected virtual Scroller` getter, which nothing in `ItemsControlAutomationPeer`, `SelectingItemsControlAutomationPeer` or `ListBoxAutomationPeer` calls. The field stays null, so every member falls back to its default. The same getter holds a second defect: it marks the search done even when `ListBox.Scroll` is still null, so a peer created before its template is applied would stay inert even if the getter were called. Read in Avalonia's source at tag 12.1.3. Reported upstream as [AvaloniaUI/Avalonia#22038](https://github.com/AvaloniaUI/Avalonia/issues/22038), which its author closed without a fix.

**Fix:** Drive scrolling through the `ScrollViewer`'s peer, never through the list's `ScrollPattern`. The scrollbar's `RangeValue` pattern scrolls too, but before 12.1.5 a write through it [leaves the bar behind for good](#setting-a-scrollbar-through-automation-leaves-it-behind-its-scrollviewer-for-good). A test that reads the list's scroll values is reading constants. Over AT-SPI, a list that had rows when it was first asked leaves its scroll bars out of the tree; see the entry on them under Linux platform integration.

### Setting a `ScrollBar` through automation leaves it behind its `ScrollViewer` for good

**Symptom:** Before Avalonia 12.1.5, and in 11.3 before 11.3.23, an assistive tool or a UI test sets a list's scroll bar once, through `RangeValue`. The view moves there. From then on the view scrolls and the bar stands still: its thumb is drawn where it was set, and its value reads what was set, wherever the view is. Setting the same value again does nothing, though the view has moved, so a test's second "scroll to the top" is ignored while the bar still reads 0 from the first. Paging from the bar starts at the bar's stale value, so the view jumps: with the list back at the top and the bar left at 3727, Page Down on the bar moved the view to 4027, a page past the stale value (4025 under Simple, whose page is shorter).

**Cause:** Read in the source at 12.1.3. `RangeBaseAutomationPeer.SetValue` is `Owner.Value = value`, a local value. A `ScrollBar` binds its own `Value` to its `ScrollViewer`'s offset, in `AttachToScrollViewer`, at `BindingPriority.Template`, which a local value outranks. Dragging the thumb, the line buttons and the paging keys all use `SetCurrentValue`, which keeps the binding, so only a write through the peer does this. Fixed upstream in [AvaloniaUI/Avalonia#22608](https://github.com/AvaloniaUI/Avalonia/pull/22608), released in 12.1.5, 12.2.0 and 11.3.23.

**Fix:** Avalonia 12.1.5 or later. Before it, on Windows, scroll through the `ScrollViewer`'s peer, by `IScrollProvider.SetScrollPercent`, which moves the offset and leaves the bar following. Where a client can reach only the bar, read the position from the rows after it, never from the bar. An application can undo it with `bar.ClearValue(RangeBase.ValueProperty)`, or keep it from happening with a `ScrollBar` subclass in its own `ScrollViewer` template, whose peer writes as the thumb does:

```csharp
public sealed class FollowingScrollBarPeer(ScrollBar owner) : ScrollBarAutomationPeer(owner), IRangeValueProvider
{
    void IRangeValueProvider.SetValue(double value) => Owner.SetCurrentValue(RangeBase.ValueProperty, value);
}
```

Measured here on Avalonia 12.1.3, headless, with a list of 400 rows under Fluent, Simple and Semi.Avalonia 12.1.0.1, all three alike. The peer above was run on the list's own bar, not through a `ScrollBar` subclass in a template:

| Step | View | Bar |
|---|---|---|
| The bar set to 3727 through its peer | 3727 | 3727 |
| The view then moved to 0, to 2000 and to its end | follows | 3727 each time |
| `ClearValue` with the view at 1000, then the view moved to 1500 | 1500 | 1000, then 1500 |
| The `ScrollViewer`'s peer set to 50 percent, then the view moved to 1000 | 1000 | 1000 |
| The peer above set to 3727, then the view moved to 1000 | 1000 | 1000 |

The same steps on Avalonia 12.1.5, under the same three themes: the bar follows the view after every one, and Page Down starts from where the view is.

⚠ **Over AT-SPI no client can scroll through the `ScrollViewer`'s peer, so before 12.1.5 a fix on Linux has to be in the application.** Read in the bridge's source at 12.1.3: nothing in it calls `SetScrollPercent`. It offers `IScrollProvider` only as the actions "scroll up", "scroll down" and their sideways pair, a line at a time, on a node whose view could scroll when the bridge built the node. A list offers none, since its own scroll provider [answers nothing](#a-listbox-advertises-scrollpattern-but-its-scroll-provider-never-resolves--unfixed-as-of-1213), and a list that has rows [leaves its `ScrollViewer` out of the tree](#over-at-spi-a-list-that-had-rows-when-first-asked-has-no-scroll-bars-in-the-tree). A UI test suite run on both platforms found the same: on Linux only the bars' values moved a list.

⚠ **Any `RangeBase` whose `Value` is bound below local priority loses its binding the same way,** by a style or a template. At 12.1.3 a `Slider` whose `Value` a style binds kept 40 after its peer set it, when its model went to 70; at 12.1.5 it went to 70. A binding written on the `Slider` itself, one-way or two-way, is at local priority and went on working.

⚠ **Other peers set a local value too, until the same release.** Read in that pull request, not measured: those of `TextBox`, `AutoCompleteBox`, `NumericUpDown`, `ColorSpectrum`, the date and time pickers, `Expander`, `ComboBox`, `DrawerPage`, `RadioButton`, `TreeViewItem`, a calendar's days and `ScrollViewer`. So a template's or a style's binding on an `Expander`'s `IsExpanded`, or on a `TextBox`'s `Text`, is at the same risk from a client that opens the one or fills in the other.

Measured elsewhere, not reproduced here: the same on a real display, on Linux over AT-SPI, with the thumb drawn halfway down while the last row showed. A UI Automation client on Windows goes through the same peer, which was not measured.

### A `MenuItem` offers UI Automation no way to open or run it, and on Windows a checkable one no `Toggle` either

**Symptom:** Through UI Automation on Windows, an Avalonia `MenuItem` advertises `ScrollItem` and nothing else, alike in a menu declared in XAML, one built in code and a context menu. There is no `Invoke` to run an item and no `ExpandCollapse` to open a submenu, and a `ToggleType="CheckBox"` item has no `Toggle`, so its checked state can be neither read nor set. The window's System menu item, in its title bar, does offer `ExpandCollapse`, but it is Windows' own, not Avalonia's.

**Cause:** `MenuItemAutomationPeer` implements neither `IInvokeProvider` nor `IExpandCollapseProvider`. Since 12.0.5 and 12.1.0 it implements `IToggleProvider` ([AvaloniaUI/Avalonia#21541](https://github.com/AvaloniaUI/Avalonia/pull/21541)), offered only for a checkable item, but its `GetProviderCore` reads the item's `ToggleType`, a styled property, to decide whether to offer it. The Windows bridge asks for a pattern's provider (`AutomationNode.GetPatternProvider`), and looks it up again before each of the pattern's property reads and calls, on UI Automation's thread, without the marshalling to the UI thread that it gives each element property it reads. Off the UI thread the read throws, and the client finds no `Toggle`. `ScrollItem` comes from the bridge itself, for every element it builds from a peer. Read in the source at 12.1.3. Measured headless: the peer's `GetProvider<IToggleProvider>()` answered on the UI thread and threw `InvalidOperationException` on another, where a `CheckBox`'s answered on both.

**Fix:** Open menus and run their items by clicking, not through patterns. For `Toggle`, give the item a peer that reads `ToggleType` on the UI thread and answers from what it read:

```csharp
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;

public sealed class CheckableMenuItem : MenuItem
{
    protected override Type StyleKeyOverride => typeof(MenuItem);

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    private sealed class Peer : MenuItemAutomationPeer
    {
        private volatile bool _toggles;

        public Peer(MenuItem owner)
            : base(owner)
        {
            _toggles = owner.ToggleType != MenuItemToggleType.None;
            owner.PropertyChanged += (_, e) =>
            {
                if (e.Property == ToggleTypeProperty)
                {
                    _toggles = owner.ToggleType != MenuItemToggleType.None;
                }
            };
        }

        protected override object? GetProviderCore(Type providerType) =>
            providerType == typeof(IToggleProvider)
                ? (_toggles ? this : null)
                : base.GetProviderCore(providerType);
    }
}
```

Measured on Avalonia 12.1.3 with the Fluent theme, in Windows Sandbox: beside a stock checkable item that offered `ScrollItem` alone, this one offered `Toggle` and `ScrollItem`, read `Off`, and read `On` after `Toggle()`, with `IsChecked` true. ⚠ `Toggle()` changes only `IsChecked`, by the source and as measured: it raises no `Click`, so a `Command` on the item does not run, and the menu stays open.

### A `ListBox` is NOT focusable, so `Focus()` on one is a silent no-op

**Symptom:** A `KeyBinding` on a list never fires. The chord reads as unbound — no exception, no log line, nothing in the binding diagnostics.

**Cause:** `ListBox` is not focusable, and neither is `ItemsControl` or `TreeView`. `ListBox.Focus()` returns `false` and focuses nothing, so the key is raised on the window with no row anywhere in its route. No route, no handler, so a binding that is present reads as absent.

**Fix:** Focus the `ListBoxItem`, not the `ListBox` — which is also what a click does, so the keyboard path and the mouse path finally agree.

Measured with the same binding in place both ways: **0 command executions focusing the list, 1 focusing the item.**

⛔ **This is not a theme's doing, and it is worth saying because the opposite is the natural guess.** A stock `ListBox` is unfocusable with no `ControlTheme` of yours anywhere near it, and `Focusable` need not appear in your AXAML at all. Reaching for the theme is a dead end.

⚠ `Focus()` returning `false` is the only signal, and almost nobody checks the return of `Focus()`.

⚠ **A theme on the ITEM CONTAINER kills the same chord, and the symptom is identical.** An `ItemContainerTheme` with one `Focusable="False"` setter on `ListBoxItem` leaves focus unable to land anywhere inside the list, so a binding on the *list* never routes. Measured, one `ListBox` with `Ctrl+C` bound on the host, the container theme the only variable: item `Focusable` `True`→`False`, `item.Focus()` `True`→`False`, chord **1 run → 0 runs**. ⛔ And `SelectedIndex = 0` still works either way, so rows still highlight and nothing throws — a list that looks entirely normal with a dead shortcut.

⭐ **The statically-decidable half of this is [`BNXQ1005`](xamlquality.md#rules)**: a key binding on an items control where nothing in its focus path can take focus, meaning the control, its item containers, and what its item template puts in them. The condition is the **inverse** of the obvious one. A search for `Focusable="False"` would never fire on the list itself, because nobody writes it on a control that is unfocusable already. Measuring it for the rule, on Avalonia 12.1.3 under the Fluent, Simple and Semi themes, found five things:

- **An unfocusable list alone is not a dead binding.** With stock rows, a click focuses the `ListBoxItem` and the chord runs. What kills it is the rows as well: an `ItemsControl`, whose containers are `ContentPresenter`s, or a list whose container theme sets `Focusable="False"`.
- **An input in the item template revives it.** Around unfocusable rows, a click focuses a `TextBox` in the template, and the key bubbles through its row to the list.
- **A `TreeView` survives unfocusable rows.** A `TreeViewItem`'s template carries a header that takes focus in all three themes, so a click still lands inside the tree.
- **A row's focus arrives four ways, and a `Style` outranks the other three.** The four are the container theme (set on the list, or by the list's own theme), an implicit theme for the container type in the list's scope, a `Style`, and the type's default. A style setting `Focusable="True"` over a theme's `False` revived the chord.
- ⛔ **An implicit theme is keyed `{x:Type ListBoxItem}`.** A `ControlTheme` with no `x:Key` does not compile (`AVLN3000`), and the runtime loader rejects it too, so "keyless" is not a form an implicit theme can take. It reaches the rows from the list's own resources, from an ancestor's, from a merged dictionary, or from the application's. It does not reach them from a sibling's resources.

The rule names some arrangements in `Skipped` instead of deciding them, and those are why this prose stays:

- a style, since styles are not evaluated;
- a missing item template, since the rows then show data templates the rule does not resolve;
- hierarchical rows like the tree's;
- anything else with a template of its own, such as an `Expander`, whose header takes focus although the `Expander` itself cannot.

A binding on a control that is not an items control is not checked at all. A `Border` or `UserControl` holding only text is just as dead (0 runs), but deciding that needs every template beneath it.

### A `ListBox` changes its selection INSIDE the press, so read what a click selected in the bubble

**Symptom:** A handler reacting to a click on a row reads the selection from before the click. Or code that clears its own state on the press, and waits for `SelectionChanged` to fill it again, is left empty when the row clicked was already the only one selected.

**Cause:** The selection changes between the two halves of `PointerPressed`. With handlers on the `ListBox` in both phases and `handledEventsToo`, one plain click on a row logs, in order: the tunnel `PointerPressed`, not handled, with the old selection; `SelectionChanged`; then the bubble `PointerPressed`, already handled, with the new selection. And a plain click on the only selected row changes nothing, so it raises no `SelectionChanged` at all.

**Fix:** Read what a click selected in a bubble handler added with `handledEventsToo: true`, where the selection has settled. Never arm state on the press and wait for `SelectionChanged` to complete it: a click that changes nothing sends none.

Measured on Avalonia 12.1.3, headless with Skia and the Fluent theme: a `ListBox` of eight strings in `SelectionMode="Multiple"`, with pointer input raised through `HeadlessWindowExtensions`.

### Shift-click ranges from the ANCHOR INDEX, and a selection made in code moves the anchor

**Symptom:** A Shift-click selects the wrong range, from a row other than the one the person last clicked, or from the right row number while it shows a different item.

**Cause:** Shift-click ranges from `Selection.AnchorIndex`, an index, and replaces the selection rather than adding to it. From rows 2 and 4 selected, with the anchor at 4 from a Ctrl-click, Shift-clicking 6 selects 4, 5 and 6 and drops 2. Shift-clicking 1 then selects 1 to 4, and the anchor stays at 4. Adding to `SelectedItems` in code moves the anchor to the added index: with the anchor at 1, adding item 6 moved it to 6, and the next Shift-click on 3 selected 3 to 6.

**Fix:** Where the item under a container can change, as in a virtualised list whose slots are re-pointed at new content as it scrolls, the anchor index names a different item after a scroll: keep your own anchor, by item identity. ⚠ In a test, a selection made in code before a Shift-click moves the anchor, so it can make the range come out right with the feature missing. It made one test pass that way.

Measured the same way as the entry above.

### An item added to a `ListBox`'s `SelectedItems` while its `DataContext` changes is listed twice

**Symptom:** While a list's `DataContext` is changing, a handler adds a row to `SelectedItems`. When the change completes, `SelectedItems` holds that row twice. A later deselection removes one copy and leaves the other, so the list reports a row selected that its selection model does not hold.

**Cause:** Read in Avalonia's source at 12.1.3, with the stack traces. A data context change is batched (`StyledElement.DataContextNotifying`, `src/Avalonia.Base/StyledElement.cs`, lines 691 to 727), and `SelectingItemsControl.OnDataContextBeginUpdate` defers the selection model's new source to `EndUpdating` (`src/Avalonia.Controls/Primitives/SelectingItemsControl.cs`, lines 585 to 596). An item added in between is not in the model's old source, so it stays in `WritableSelectedItems` unselected. At the end, `InternalSelectionModel.Update`, through `SyncFromSelectedItems`, selects it in the new source (`src/Avalonia.Controls/Selection/InternalSelectionModel.cs`, lines 65 to 99 and 161 to 198), and the commit's `OnSelectionChanged` adds it to `WritableSelectedItems` a second time.

**Fix:** Make a selection change that depends on the new items after the batch, for instance by posting it to the dispatcher.

Measured on Avalonia 12.1.3 and .NET 10, headless on Linux with Skia, not reproduced here, red in a headless fixture before the fix and green after it.

### A `ListBox` has no drag selection, and the pressed row keeps the pointer

**Symptom:** Dragging across rows selects only the row the drag began on, and every `PointerMoved` handler reports that first row, never the row under the pointer.

**Cause:** Pressing a row captures the pointer to it. Every `PointerMoved` of the gesture reports the pressed row's `ContentPresenter` as both `e.Source` and `e.Pointer.Captured`. Pressing row 1, moving over 3 and 5 and releasing on 5 selects row 1 alone. Under the Fluent theme `e.Source` is never the `ListBoxItem` itself, so a handler testing `e.Source is ListBoxItem` matches nothing.

**Fix:** Hit-test for the row under the pointer: `listBox.InputHitTest(e.GetPosition(listBox))`, then `FindAncestorOfType<ListBoxItem>(includeSelf: true)`. That found rows 3 and 5 in the same gesture.

Measured the same way as the two entries above.

### A row whose `Background` is null takes no click where it draws nothing

**Symptom:** A click on a row away from its text selects nothing, and the row shows no hover there, while a click on the text works. A fixture that clicks near a row's left edge, over its text, never sees it.

**Cause:** A control is hit-tested where it draws, and a null `Background` draws nothing. The Fluent `ListBoxItem` theme sets a `Transparent` background, which draws, so the whole row takes the pointer. A row theme or style that sets `Background` to null, as a converter answering null for "no highlight" does, leaves only the content hit-testable, and a click beside it goes to what lies behind. With `Background` null, the centre of a 300 × 40 row hit-tested to `ScrollContentPresenter < Grid < ScrollViewer < Border < ListBox`: a move there left `IsPointerOver` false, a click there selected nothing, and a click over the text selected the row. With the theme's default or `Transparent`, the centre hit the row's `ContentPresenter`, and a click there selected it. It is not particular to rows: a press below the one line of a stretched `SelectableTextBlock`, which has no background either, did not reach it.

**Fix:** Answer `Transparent` where null would mean "no highlight", for instance with `TargetNullValue={x:Static Brushes.Transparent}` on the binding. It paints the same over the list.

Measured on Avalonia 12.1.3, headless with Skia and the Fluent theme, with pointer input raised through `HeadlessWindowExtensions` and the target read with `InputHitTest`.

⭐ **Checked by [`BNXQ1010`](xamlquality.md#rules)**, for list, combo and tab rows generated from `ItemsSource`: a row style or theme that sets `Background` to `{x:Null}`, or binds it with no non-null `TargetNullValue`, a row theme `BasedOn` nothing that sets none, and a row template that draws no background. Measured on 12.1.3 under Fluent, Simple and Semi 12.1.0.1 for the rule: a `ComboBoxItem` and a `TabItem` miss the click as a `ListBoxItem` does, `FallbackValue` alone does not help, and a theme that sets `Transparent` over a template that draws nothing misses it too. A `TreeViewItem` is left out: Fluent's and Simple's templates give its header presenter a `Transparent` background of its own, so a null row still takes the click there, while under Semi it does not.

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

⭐ **Checked by [`BNCQ3009`](codequality.md#bncq3009)**, in Bennewitz.Ninja.CodeQuality: an override, or a handler the panel adds to itself, that sets something of the panel's own and leaves the turn unhandled, where the panel takes no turn as it tunnels through anything else. A panel that handles the turn itself is not reported.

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

### `AvaloniaProperty` metadata reads its BASE default until the type's static constructor has run

**Symptom:** A reflection sweep reports `Focusable` defaults to `false` for every control — `Button`, `TextBox`, `ComboBox`, `MenuItem`, all of them — which would mean nothing in Avalonia is focusable.

**Cause:** The per-type default is registered by `OverrideDefaultValue<T>` inside each type's **static constructor**. Loading an assembly and reflecting over its types does not run those, so `GetMetadata(type)` hands back the base default registered on `InputElement`, which is `false`. The answer is well-formed, plausible, and wrong.

**Fix:** Force the static constructor before asking.

```csharp
RuntimeHelpers.RunClassConstructor(type.TypeHandle);
object? meta = InputElement.FocusableProperty.GetMetadata(type);
```

Measured on Avalonia 12.1.0, same process, same types, the only difference being whether the constructor had run:

| Type | cold | after cctor |
|---|---|---|
| `Button` | `False` | **`True`** |
| `TextBox` | `False` | **`True`** |
| `ListBoxItem` | `False` | **`True`** |
| `ListBox` | `False` | `False` |
| `TreeView` | `False` | `False` |

⭐ **A uniform cold column is the tell** — a property whose default never varies by type is not worth overriding, so a sweep returning one value for everything has almost certainly measured the registration rather than the type. ⚠ It fails toward a *confident* wrong answer rather than an error, which is what makes it expensive: the conclusion "the property system cannot tell you this, so go read the theme assembly" follows perfectly from it and sends you somewhere much harder for no reason.

⛔ **But the tell only works on a sweep that is genuinely cold throughout, and an interleaved one is not.** Forcing a constructor registers the override on the type that declares it, and every descendant then **inherits** it — so a later type in the same hierarchy reads the correct value without its own constructor having run. Measured, forcing only the ancestor:

| Read | `CheckBox` |
|---|---|
| nothing forced anywhere | `False` |
| after **`Button`**'s cctor only | **`True`** |
| after `ToggleButton`'s cctor | `True` |
| after `CheckBox`'s own cctor | `True` |

⭐ **So a partially correct column is the more dangerous shape, and it is the one an ordinary loop produces.** Read-then-force per type and everything before the first `Button` is wrong while everything after it is right, which looks like real per-type data and defeats the uniformity check. Read **every** value before forcing anything, or force everything before reading any.

### A constructor that calls `AvaloniaXamlLoader.Load(this)` leaves every `x:Name` field null

**Symptom:** A `NullReferenceException` at the first use of a named control. The build is clean, and the control is on the screen.

**Cause:** The fields are set by the `InitializeComponent()` that Avalonia's generator writes for the view, which loads the markup and then finds each name. `AvaloniaXamlLoader.Load(this)` loads the markup alone, so a constructor that calls it alone sets none.

**Fix:** Call `InitializeComponent()`. `this.GetControl<T>("Name")` finds the control after either.

Measured on Avalonia 12.2.2 and .NET 10, headless on Windows, with one view of each kind: after `Load(this)` the field was null and `GetControl` found the control, and after `InitializeComponent()` the field held it. The same on 12.1.6, headless on Linux, not reproduced here.

⚠ **An `InitializeComponent()` written by hand is called in place of the generated one**, whose parameter is optional, so a constructor that looks right may still load the markup alone. Older templates wrote that method. Delete it.

⭐ **Checked by [`BNCQ3012`](codequality.md#bncq3012)**, in Bennewitz.Ninja.CodeQuality: a view that calls `Load(this)`, never the generated method, and uses a field nothing it wrote sets.

### There is no `CommandManager`, so a button stays disabled until its command raises `CanExecuteChanged`

**Symptom:** A button ported from WPF never becomes enabled, although its command would run now.

**Cause:** WPF asks every command again after input and focus changes, through `CommandManager.RequerySuggested`, and many a WPF command only forwards its `CanExecuteChanged` to that event. Avalonia has no such manager: a control asks when its command raises `CanExecuteChanged`, and at no other time measured here.

**Fix:** Raise `CanExecuteChanged` wherever the answer changes. With a view model, let what it depends on raise it, as `[NotifyCanExecuteChangedFor]` and `ReactiveCommand` do.

Measured on Avalonia 12.2.2 and .NET 10, headless on Windows with the Simple theme: a command whose `CanExecute` had begun to answer true left its button disabled after a focus change, the window's `Activate()` and a pointer move. The button was enabled once the command raised the event.

### A direct property is never private: one shared with `AddOwner` answers to the original owner's public field

**Symptom:** A control keeps a value to itself, such as a live document it shows read-only, behind another control's direct property that it registers with `AddOwner` on an `internal` or `private` field. Code holding the other control's public field can still read the value, subscribe to it and change the object it returns, and, when the registration has a setter, set it.

**Cause:** `AddOwner` gives the new registration the original's id, and properties compare equal by id. `GetValue`, `GetObservable` and `SetValue` resolve a direct property on an object by finding the registration on its type that equals the one passed in, so the public field reaches the hidden registration. A field's visibility hides nothing in any case: `AvaloniaPropertyRegistry.Instance.GetRegisteredDirect(type)` is public and lists every direct property a type has, and `PropertyChanged` carries each new value as `NewValue`, even from a type that registered nothing and raised the change through another type's property with `SetAndRaise`, where `GetValue` and `GetObservable` throw `ArgumentException`. Measured on 12.1.3, headless: through the owner's public field, `GetValue` returned the object behind a sibling's `internal` or `private` registration, a change made through that object reached the sibling, `GetObservable` streamed each new value, and `SetValue` changed the sibling's field through an `internal` registration with a setter. A fresh `private` registration was listed by the registry and read through it. With no registration, `SetAndRaise` raised `OnPropertyChanged`, `INotifyPropertyChanged`, and `PropertyChanged` with the object as `NewValue`.

**Fix:** Treat every registered property, and every value raised through one, as public. Keep a value that must not leave the control out of the property system, and publish a read-only view of it if others need to see it.

### A static class cannot own an attached property by type argument, and can by `typeof`

**Symptom:** `AvaloniaProperty.RegisterAttached<Own, Control, bool>("Flag")`, with `Own` a static class, fails to build with `CS0718: 'Own': static types cannot be used as type arguments`. The class is made non-static for it.

**Fix:** Keep it static and use the overload that takes the owner as a value: `AvaloniaProperty.RegisterAttached<Control, bool>("Flag", typeof(Own))`. Markup and selectors find the property by its owner's name as they would otherwise.

Measured on Avalonia 12.1.6 and 12.2.2, in a build, and headless with styles that select by two such properties.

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

### With no theme loaded, every `ContentControl` still has a template, so a window shows its content and a button answers Enter and Escape

**Symptom:** A headless test that loads no theme, to stay small, is taken to have nothing in the visual tree and no keyboard behaviour worth testing. In fact a shown `Window` puts its content in the visual tree, and a `Button` whose `IsDefault` or `IsCancel` is set clicks on Enter or Escape. A `TextBox`, which has no template there, still takes focus and typed text.

**Cause:** `ContentControl` has a default template of its own, which holds a `PART_ContentPresenter` (`ContentControl.cs`, lines 47 to 63, at 12.1.3). So every `ContentControl`, a `Window` and a `Button` among them, has a template when no theme gives it one.

**Fix:** A test of a window's content, of focus and typed text, or of a button's default and cancel keys needs no theme. One that measures a size, a colour or a part that a theme supplies needs that theme loaded, as the application loads it.

Measured on Avalonia 12.1.3 and .NET 10, headless on Windows 11 with no theme loaded, not reproduced here.

### A dialog shown with `ShowDialog` takes Enter for its own default button, never its owner's, and is listed in its owner's `OwnedWindows` while open

**Symptom:** A test of a modal dialog has to find the dialog, know when it has closed, and know where a key pressed on it goes. The owner's default button, which had focus before the dialog opened, looks as though it might take the dialog's Enter.

**Cause:** Not read in the source. Measured: a dialog shown with `ShowDialog` over a shown window is listed in that window's `OwnedWindows` and reports `IsDialog` while it is open, and the task `ShowDialog` returns completes as the dialog closes. Enter on the dialog presses the dialog's own default button, never the owner's, though the owner's had focus.

**Fix:** Find the dialog through its owner's `OwnedWindows`, check `IsDialog`, press keys on the dialog itself, and await the task `ShowDialog` returned to know that it closed. The owner's default button needs no guard against the dialog's Enter.

Measured on Avalonia 12.1.3 and .NET 10, headless on Windows 11, not reproduced here.

### Tab reaches a control set inline in a `SelectableTextBlock`, with nothing set to make it

**Symptom:** A button placed among a `SelectableTextBlock`'s inlines, such as a copy button after a path, is in the tab order. Tab goes from the block, which is a tab stop of its own, to each control inline in its line, and then on.

**Cause:** A text block's tab navigation is `Continue` by default, and its inline controls are its visual children, so Tab walks into them as it would into a panel's children.

**Fix:** Expect the block and each inline control to take a Tab of their own. Where an inline control should not, take it out of the tab order on the control itself, with `IsTabStop="False"`; that was not measured.

Measured on Avalonia 12.1.3 and .NET 10, headless on Windows 11, under Semi.Avalonia 12.1.0 and with no theme, not reproduced here.

### A control inline in a text loses the focus, and a press under way, each time the text is arranged

**Symptom:** A link or a button set among a `TextBlock`'s inlines loses the keyboard focus as the window is resized or the text's words change, and a click that such a change falls into does nothing. Where the text is a `ScrollViewer`'s own content, a button half in view loses its first click, and one below the view loses the focus it is given.

**Cause:** Read in the source at 12.2.2: `TextBlock.ArrangeOverride` clears the text's visual children and adds each inline control again, at every arrange. A control taken out of the tree gives up the focus and the pointer. A scroll arranges the `ScrollViewer`'s content, and a press or the focus scrolls a button into view.

**Fix for a scroll:** Put the text in a panel, `Content = new Panel { Children = { text } }`. The scroll then arranges the panel and not the text, and both the click and the focus stay. A resize still arranges the text.

**Fix for the rest:** Where the focus must stay, use a text of your own that gives it back, and keep the scroller out of it:

```csharp
public sealed class KeepingText : TextBlock
{
    private bool _giving;

    // What is above hears each GotFocus, and a ScrollViewer there scrolls the control into view.
    public KeepingText() => AddHandler(GotFocusEvent, (_, e) => e.Handled |= _giving);

    protected override Type StyleKeyOverride => typeof(TextBlock);

    protected override Size ArrangeOverride(Size finalSize)
    {
        var focus = TopLevel.GetTopLevel(this)?.FocusManager;
        var had = focus?.GetFocusedElement() as Control;
        if (had is not null && !this.IsVisualAncestorOf(had)) had = null;
        Size size = base.ArrangeOverride(finalSize);

        // A LostFocus handler may have given the focus to another control: leave it there.
        if (had is not null && focus?.GetFocusedElement() is null)
        {
            _giving = true;
            had.Focus();
            _giving = false;
        }

        return size;
    }
}
```

It gives the focus back with no method, so pass the one it came by if a ring drawn for the keyboard must stay. It does not save the press: for that, act on the press and not on the click.

Measured on Avalonia 12.1.6 and 12.2.2, headless with Skia, on Windows and Linux, alike, in a `TextBlock` and a `SelectableTextBlock`:

| What happened | The focus | Clicks from a press across it | Where the page was scrolled to 400 |
|---|---|---|---|
| nothing | stays | 1 | 400 |
| the window resized, the words changed, or `InvalidateArrange()` | **lost** | **0** | 400 |
| the same, in a text that gives it back | stays | **0** | **0** |
| the same, with `GotFocus` handled as above | stays | **0** | 400 |

The elements above heard `GettingFocus` and `GotFocus` each time and never `LostFocus`, which only the control itself heard.

⚠ **Two things make the text arrange itself over and over,** with Avalonia's warning of a layout cycle. No way round the first was found:

| The text | Times it is arranged for one resize |
|---|---|
| A text that gives the focus back | 2 |
| The same, under a style for it at `:focus-within` that sets `Foreground` or `Padding` | **20** |
| The same, under a style for the button at its own `:focus` that sets `MinWidth` | 2 |
| A plain `TextBlock`, nothing focused, with a button whose own words wrap, where the resize changes the button's size | **11** |
| The same, with the button's `Width` set | 2 |

The scroll, the handler and these counts were measured on Avalonia 12.1.6 and 12.2.2, headless without Skia, under Fluent, on Windows and Linux, alike.

### An inline control whose press reaches its `SelectableTextBlock` can be selected as the U+FFFC that holds its place

**Symptom:** Two clicks on a control set inline in a `SelectableTextBlock` select a character: the U+FFFC object replacement character that holds the control's place in the block's text. One click never selects text.

**Cause:** An inline control stands in the block's text as one U+FFFC. Where the control lets its press through to the block, the block's own selection sees the two clicks, and selects the placeholder.

**Fix:** Where a click on an inline control should select nothing, keep its press from the block; inferred, not measured, is that a press the control handles does not reach it. Where the press is let through on purpose, expect a double click on the control to select its U+FFFC, and leave that character out of whatever the selection is used for.

Measured on Avalonia 12.1.3 and .NET 10, headless on Windows 11, with the control letting its press through to the block on purpose, not reproduced here.

### Dragging a `ToggleSwitch`'s knob changes it without a click, so its `Command` never runs

**Symptom:** A `ToggleSwitch` whose `Command` applies the change it shows turns on or off when its knob is dragged, and the command never runs, so the switch shows a state nothing applied. A UI Automation test that toggles the switch passes either way.

**Cause:** A drag of the knob sets `IsChecked` through `SetCurrentValue`, with no click (`ToggleSwitch.cs`, lines 227 to 252, at 12.1.3), and a `Command` runs only on a click. UI Automation's `Toggle` clicks the switch, so the command runs there, and the drag is never tested.

**Fix:** Act on the switch's state, through `IsCheckedChanged`, not on its click, and test the drag headless, each way, beside a tap.

Measured on Avalonia 12.1.3 with Semi.Avalonia 12.1.0, headless, not reproduced here: wired through `IsCheckedChanged`, a test that drags the knob each way and taps the switch held, and with the `Command` put back it failed at the drag. The drag that found it was made with real pointer input.

⭐ **Checked by [`BNXQ1013`](xamlquality.md#rules)**: every `ToggleSwitch` with a `Command`, in its own markup or from a style or theme in the scan. Measured here for the rule on 12.1.3, headless under Simple and Semi: a drag checked the switch and ran no command, and a click ran it.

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

## AvaloniaEdit

The entries from here to the next section, but for the first, were measured on Avalonia.AvaloniaEdit 12.0.0 with Avalonia 12.1.6 and 12.2.2, headless with Skia, on Windows and Linux, alike but where an entry says otherwise. Their source was read at AvaloniaEdit's commit `86fdebe`, "Set 12.0.0 version".

### AvaloniaEdit asks its built-in generators first, so a zero-length element at a line start is lost where one of them claims the first character

**Symptom:** A zero-length element that an element generator places at the start of each line, such as padding drawn as virtual rows, is missing from some lines. Under the default options it is missing where a line begins with a control character other than a tab, such as a form feed, or with a web address (`http://`, `https://`, `ftp://` or `www.`) or an e-mail address. Once `ShowSpaces` is on it is also missing where a line begins with a space, and once `ShowTabs` is on, where it begins with a tab. Lines that begin with other text, and empty lines, keep it, so it looks intermittent.

**Cause:** `TextView`'s constructor sets `Options`, which appends the built-in generators to `ElementGenerators`: `SingleCharacterElementGenerator`, because `ShowBoxForControlCharacters` defaults to true, and the two hyperlink generators, because `EnableHyperlinks` and `EnableEmailHyperlinks` do too. A generator the host adds with `Add` sits behind them. `VisualLine.PerformVisualElementConstruction` asks the generators in list order at each offset, and the first element with a `DocumentLength` above 0 ends the round. `SingleCharacterElementGenerator` claims a space while `ShowSpaces` is on, a tab while `ShowTabs` is on, and any other character that `char.IsControl` accepts while `ShowBoxForControlCharacters` is on, each with an element one character long, and the hyperlink generators claim a link's text. So where a line begins with one of those, the round ends before the host's generator is asked to construct its element, and the next round starts past what was claimed, where a generator that answers only at the line start has nothing to add. A zero-length element from a generator earlier in the list survives, because it does not end the round.

**Fix:** Insert the generator at the front: `textView.ElementGenerators.Insert(0, generator)`. An element of no length displaces nothing there, and a built-in generator that a change of options removes and adds again is appended behind it. `FoldingManager.Install` inserts its own generator at 0 as well, by its source, so a generator inserted before folding is installed no longer comes first.

Measured on Avalonia.AvaloniaEdit 12.0.0 with Avalonia 12.1.3, headless with Skia, by reading each line's `VisualLine.Elements`. With the host's generator added, the element was lost on lines beginning with a form feed, a vertical tab, a web address or an e-mail address under the default options, and on lines beginning with a space or a tab as well once `ShowSpaces` and `ShowTabs` were on. Inserted at 0, it was kept on every line, and still was after the built-in generator had been removed and added again. The constructor, the loop and `FoldingManager.Install` were read in AvaloniaEdit's source at the `12.0.0` tag.

### A drag in an `AvaloniaEdit` editor not much taller than its line ends the process with a stack overflow

**Symptom:** Selecting text with the mouse in a one-line editor, or in one that holds a line taller than itself, prints `Stack overflow.` and the application is gone. Nothing can catch it.

**Cause:** Each move of the drag ends in `Caret.BringCaretToView(5.0)`, which asks `TextView.MakeVisible` for the caret's whole line, with whatever stands inline in it, and 5 px on every side. For a rectangle taller than the viewport, `MakeVisible` aligns whichever edge is out of view, which puts the other one out: a rectangle of 1000 from 100, asked for six times in a viewport of 300, gave the offsets 800, 100, 800, 100, 800, 100. Each scroll raises `ScrollOffsetChanged` at once, `SelectionMouseHandler` answers by extending the selection, and that brings the caret into view again.

**Measured**, a drag in editors from 12 to 34 px tall:

| | Line height | Ran away on the first line | Ran away on a line further down |
|---|---|---|---|
| Windows | 18.51 | 15 to 23 px | 15 to 28 px |
| Linux | 16.2 | 14 to 21 px | 14 to 26 px |

So the limit is the line's height and 10 px; on the first line 5, since there is nothing above it to scroll to. A line's height is its font's, so a height that is safe on one machine may not be on another.

**Fix:** Keep the editor taller than its tallest line and 10 px. Where a line may be of any height, derive from `TextView` and override `MakeVisible`, which is virtual, to do nothing where the rectangle already covers the viewport from top to bottom. A drag at 22 px then returned. The next entry is what such a subclass costs.

**In a test**, a regression would end the host. Add a listener that throws after 64 scrolls through `TextViewWeakEventManager.ScrollOffsetChanged.AddHandler`. One added to the event itself is no use: the weak manager subscribed first, in `TextArea`'s constructor, so its listeners run ahead of the call that never returns. In one drag it was called 201 times, and the other once.

### A `TextArea` over a `TextView` of your own hands its stacked input handlers no keys, so a completion list ignores the arrows

**Symptom:** An editor built on a `TextView` subclass opens its completion window, and an arrow key moves the caret and closes the window.

**Cause:** `TextArea()` adds two tunnel handlers, for `KeyDown` and `KeyUp`, that hand each key to the stacked input handlers. The protected `TextArea(TextView)`, the only way to a view of your own, adds neither.

**Measured:** a `TextAreaStackedInputHandler` heard one key down and one up with `new TextArea()`, and none with a subclass that passes its own view. Two presses of the down arrow, with a completion window open, chose its second item in the first; in the second they moved the caret to line 3 and the window closed.

**Fix:** Add both in the subclass's constructor, with `RoutingStrategies.Tunnel`, each handing the key to `StackedInputHandlers` in turn until one sets `Handled`. The completion window then answered as it does with `new TextArea()`.

### `TextEditor` installs its search panel again with every template, and has none before the first

**Symptom:** `SearchPanel` is null in a subclass's constructor, so there is nothing to uninstall. Uninstalled later, the panel comes back.

**Cause:** `OnApplyTemplate` ends in `SearchPanel.Install(this)`, and never takes out the one before.

**Measured**, by the nested input handlers of the text area: 3 once constructed, 4 once shown, 3 after `Uninstall()`, 4 after another template and 5 after a third.

**Fix:** Override `OnApplyTemplate`, call the base, then `SearchPanel?.Uninstall()`.

### An `AvaloniaEdit` line keeps the height it was last built with, so the scroll range stays wrong after it shrinks out of view

**Symptom:** An element that made a line tall is taken away while the line is scrolled out of view. The document stays as tall as it was, and the scroll bar with it.

**Cause:** Only `BuildVisualLine` writes a line's height into the height tree, but for a change of font, which moves the lines that had the old default. `Redraw()` drops the lines that are built and resets no height.

**Measured:** a 500 px element on line 150 of 200 made the document 494 px taller once that line was built. With the element gone, `Redraw()` and a layout left it 494 taller. Building the line again took it back to 0.

**Fix:** `Redraw()`, then `GetOrConstructVisualLine` for each such line.

### Reading the `AvaloniaEdit` caret's `Position` or `VisualColumn` can move the caret, and raise `PositionChanged` again

**Symptom:** A handler of `PositionChanged` that reads the caret hears the event a second time, or a read inside `Render` throws.

**Cause:** The getter checks the visual column against the line as it is built. Where the caret can't stand there, it takes the nearest place where it can, through the setter. The start of a line is such a place unless its first element says `HandlesLineBorders`.

**Measured**, on a line whose first element allows no caret: visual column 0 was set, and the event was raised once. `VisualColumn` then read 1, and the event had been raised twice. Another visual column at the same text column raised it a third time, so the event counts a change of visual column alone.

By the source, and not measured: a handler that puts the column back runs until the stack overflows, and a read inside `Render` can ask for a repaint there, which [throws](#invalidatevisual-inside-render-throws-visual-was-invalidated-during-the-render-pass).

**Fix:** Read `Location`, `Line`, `Column` or `Offset`, which make no such check.

### A `TextEditor` subclass that overrides the default of `IsReadOnly` reads as read-only and takes typing

**Symptom:** `IsReadOnly` is true, and typing changes the text.

**Cause:** `OnIsReadOnlyChanged` is what gives the text area its `ReadOnlySectionProvider`, and a new default is not a change.

**Measured**, with `IsReadOnlyProperty.OverrideDefaultValue<T>(true)`: the editor's `IsReadOnly` was true and its text area's false, and typing x made "text" into "xtext". With `IsReadOnly = true` set on the editor, the text stayed.

**Fix:** Set the value in the constructor.

### `TextView.CollapseLines` hides nothing by itself, and the layout throws once the lines come into view

**Symptom:** `InvalidOperationException`, "Trying to build visual line from collapsed line", as someone scrolls, long after the lines were collapsed.

**Cause:** The method writes the height tree alone, and `CreateAndMeasureVisualLines` goes on to the next line of the document whether or not it is collapsed. Its own remarks ask for an element generator that spans the lines.

**Measured:** lines 100 to 110 of 200, collapsed out of view, laid out. Scrolled to line 96, the layout threw. The scroll range follows late: `DocumentHeight` had moved at once, and `ExtentHeight` had not after a layout alone, but had after `Redraw()` or `InvalidateMeasure()`.

**Fix:** Add an element generator that builds one element over the collapsed lines, as folding does, then `Redraw()`. Keep the `CollapsedLineSection` and not line numbers, since the section follows its lines through an edit. By the source, deleting its first or last line shrinks it, and it ends when every line of it is gone.

### Up to AvaloniaEdit 12.0.0, ten of `TextEditor`'s scroll methods do nothing, and `ScrollTo` never scrolls right

**Symptom:** `editor.ScrollToVerticalOffset(y)` returns, and the text has not moved. `ScrollTo(line, column)` finds the line, and a column far along it stays out of view.

**Cause:** The bodies of `ScrollToVerticalOffset`, `ScrollToHorizontalOffset`, `LineUp`, `LineDown`, `LineLeft`, `LineRight`, `PageUp`, `PageDown`, `PageLeft` and `PageRight` are commented out in every release to 12.0.0, the newest on 2026-12-30. AvaloniaEdit's `master` has them written since 2026-10-25 ([#594](https://github.com/AvaloniaUI/AvaloniaEdit/pull/594)). `ScrollTo`, there as well, works out where the column is, and then sets the horizontal offset to 0 or leaves it.

**Measured**, from an offset of (200, 200) in a view that could scroll both ways:

| Call | Offset after it |
|---|---|
| each of the ten | (200, 200) |
| `ScrollToLine(100)` | line 100 in view, x **0** |
| `ScrollTo(100, 380)` | line 100 in view, x **0**, column 380 out of view |
| `ScrollTo(12, 380)`, on a line in view | (200, 200) |
| the caret set to (100, 380), then `TextArea.Caret.BringCaretToView()` | both in view |
| `((IScrollable)editor.TextArea.TextView).Offset = new Vector(50, 500)` | (50, 500) |

`ScrollToHome` and `ScrollToEnd` work.

**Fix:** Set the text view's `IScrollable.Offset`, or move the caret and bring it into view. Two editors kept in step by `ScrollToVerticalOffset` are the usual case.

### After a theme switch at run time, an `AvaloniaEdit` editor shown again throws "already has a visual parent"

**Symptom:** The theme is changed from Simple to Fluent while an editor is out of the window, on another tab or page. Shown again, it throws "The control AvaloniaEdit.Editing.TextArea already has a visual parent" out of the layout. An editor on screen during the switch does not.

**Cause:** `OnApplyTemplate` gives the text area to the new template's `ScrollViewer` and does not take it from the old one's. The one on screen kept its old template.

**Measured**, each theme with AvaloniaEdit's own styles for it: clearing the old `ScrollViewer`'s `Content` first only moves the exception down to the `TextView`. A new `TextEditor` given the old one's `Document` laid out.

**Fix:** Make a new editor over the same `Document`.

### An `AvaloniaEdit` margin repaints whenever the text view measures, so a frame can't show that its own invalidation ran

**Symptom:** A test selects text, captures a frame and finds the margin right. It still passes with the margin's own `InvalidateVisual()` taken out.

**Cause:** `AbstractMargin` invalidates itself on `VisualLinesChanged`, which every measure of the text view raises, and a change of selection redraws its lines.

**Measured:** an `AbstractMargin`'s `Render` ran again after a selection was made and after it was cleared, with nothing of its own asking. A plain `Control` beside it did not. It is not the capture that draws everything: a control whose brush changed with no invalidation kept its old colour in the next frame, and its `Render` was not called.

**Fix:** Assert the notice, or count the calls, and not the pixels.

### A line TextMate has not tokenised yet is drawn plain, and now and then stays plain

**Symptom:** A captured frame shows some lines without colours. On a busy machine a line can stay so until something redraws it.

**Cause:** A line takes its colours from the tokens there are as it is built. `ModelTokensChanged`, on the tokeniser's thread, asks for no redraw of a line outside the range it knows to be visible, and that range moves only in `VisualLinesChanged`, after the measure that built the line. Tokens that come between the two are not drawn.

**Measured**, with AvaloniaEdit.TextMate 12.0.0 and editors scrolled just before the frame:

- The first frame had plain lines in every run, 4 to 90 of about 300.
- More than a second later, with the process held to one busy core, 3 lines were still plain in one of 8 runs on Linux, and only `Redraw()` coloured them. Neither of two on Windows had one.

**Fix**, in a test: wait until every line has its tokens, call `Redraw()`, then capture. The colours of one line say nothing about the next.

## Virtualization / perf

### Virtualization needs a BOUNDED viewport — and it does not reach into a nested items host

**Symptom:** A settings page takes seconds to appear even though its top-level list is virtualized and its view-models are cached. Realized-control counts are far higher than a screenful.

**Cause:** Two separate things:

1. A `VirtualizingStackPanel` only virtualizes when something gives it a **bounded height**. Put an items host inside a `ScrollViewer` that measures it with infinite height and every row is realized.
2. Virtualization is **per items-host**. A virtualized outer row whose template contains a *plain* `ItemsControl` will realize that inner list **in full** — the outer panel's virtualization does nothing for it.

In this codebase the `env` setting declares ~305 known variables. The outer property list virtualized fine, but the object editor rendered its children in a plain nested `ItemsControl`, so opening the Environment page eagerly built **306 `PropertyEditorWrapper`s (~4.4 s)**. `Advanced`, with 94 *top-level* editors, realized only 7 and rendered instantly — the difference is nesting, not count.

**Fix:** Don't render a large nested collection eagerly. Either give the inner host its own bounded, virtualized viewport, or (better for very large sets) gate it behind a collapsed section whose `ItemsSource` is **empty while collapsed** — `IsVisible="False"` is not enough, because a hidden subtree is still realized.

```csharp
// Lazy gate: a collapsed section realizes ZERO child editors.
public IReadOnlyList<PropertyEditorViewModel> VisibleChildren =>
    IsExpanded ? Children : [];
```

References: `ObjectPropertyEditorViewModel` (prefix categories + lazy `VisibleChildren`), `PropertyCategoryViewModel`, and the `[PropView.Realized] group=… wrappers=N` trace in `GroupPropertiesView.axaml.cs` — that counter is the fastest way to catch a regression of this class (a healthy page realizes a screenful; hundreds means something is eagerly building a subtree again).

### A `ScrollContentPresenter` loses a wheel notch when an `ILogicalScrollable`'s position moved before it raised `ScrollInvalidated`

**Symptom:** One notch of the mouse wheel over a logically scrolled list does nothing.

**Cause:** Read in the source at 12.1.3, `Presenters/ScrollContentPresenter.cs`. `OnPointerWheelChanged` computes the new offset from the presenter's own cached `Offset`, `y += -delta.Y * ScrollSize.Height`, clamped to `Extent.Height - Viewport.Height`. The cache is refreshed only in `UpdateFromScrollable`, on `ScrollInvalidated`, and the presenter pushes an offset to the scrollable only when its own `OffsetProperty` changes (`GetObservable(OffsetProperty).Skip(1)`). So a scrollable whose position moved before it raised `ScrollInvalidated`, through a bound `StartIndex` in the case measured, gets a notch computed from the old offset; at a stale maximum the notch clamps to the same value, nothing changes, and the notch is lost. Not part of that reading: in a running application rendering runs at a higher priority than input, so the exposure is a headless test that turns the wheel straight after `RunJobs()`, or a scrollable whose own position lags.

**Fix:** Raise `ScrollInvalidated` when the scrollable's position changes.

Measured on Avalonia 12.1.3 with Avalonia.Headless 12.1.3 and Semi.Avalonia 12.1.0.1, headless on Linux, not reproduced here: a 300-line log was scrolled to its end, sent to its start with Home, and turned one notch down in the first `RunJobs()` that showed line 1, with no `ForceRenderTimerTick()` between. The notch was lost in 7 runs of 30, the presenter at 5454, which is 6000 − 546, each time. Waiting until the view model's first index agreed with the rows, pumping `RunJobs()` and `ForceRenderTimerTick()`, and then turning the wheel lost it in none of 15. A render tick alone was not measured.

### A `VirtualizingPanel` that prepares a container again deselects it, and leaves it drawing its old item

**Symptom:** A panel of your own that calls `PrepareItemContainer` and `ItemContainerPrepared` again on a container it has already prepared, to point it at another item or simply again after the items changed, fails silently in two ways. A selected container is deselected, with a `SelectionChanged` naming its item in `RemovedItems`. And a container pointed at another item goes on drawing the old one while its `DataContext` moves on, so a binding on the container itself, a `ToolTip.Tip` or an automation name, names the new item while the template draws the old.

**Cause:** Read in Avalonia's source at 12.1.3. `SelectingItemsControl.ContainerForItemPreparedOverride` (`src/Avalonia.Controls/Primitives/SelectingItemsControl.cs`, lines 524 to 559), when `container.IsSet(IsSelectedProperty)` is true, takes `IsSelected` to be bound by a style or an item container theme, and calls `UpdateSelection(index, GetIsSelected(container), toggleModifier: true)`. After a container's first preparation `IsSelected` is set, since `MarkContainerSelected` wrote it with `SetCurrentValue` (line 1289), so every later preparation takes that branch. `UpdateSelection` (lines 776 to 838) then deselects an item that is already selected when the selection mode is multiple, and deselects the index outright when `select` is false. `ItemsControl.PrepareContainerForItemOverride` (`src/Avalonia.Controls/ItemsControl.cs`, lines 356 to 409) sets `Content` and `ContentTemplate` through `SetIfUnset`, so a container prepared before keeps its old content; only `ItemsControl.PrepareItemContainer` (lines 681 to 711) assigns `DataContext` every time. `ClearItemContainer`, through `ClearContainerForItemOverride` in `ItemsControl.cs` (from line 441) and in `SelectingItemsControl.cs` (lines 569 to 582), clears `Content`, `ContentTemplate` and `IsSelected`, which is what Avalonia's own panels do before they reuse a container for another item.

**Fix:** Leave a container that already holds its item alone, and call `ClearItemContainer` before preparing one for a different item.

⚠ **An item removed from the source is deselected by design, and that is easy to misread.** Read in the same source: when an item the selection holds is removed from the source, `SelectionModel` commits a deselection (`OnItemsRemoved` and `OnSelectionRemoved`, `src/Avalonia.Controls/Selection/SelectionModel.cs`, lines 360 to 376 and 397 to 439), so the control's `SelectionChanged` names that item in `RemovedItems`. Code that keeps a selection by the user's intent across virtualised rows must not read that as the user deselecting it: the item has left the collection, and `ItemsSource` no longer holds it when the event is raised.

Measured on Avalonia 12.1.3 and .NET 10, headless on Linux with Skia, not reproduced here, each case red in a headless fixture before the fix and green after it. In a log list, a `ListBox` in `SelectionMode="Multiple"`, whose page gained a row, the panel prepared every existing container again, each with the item it already held, and the selected row was deselected: `SelectionChanged` with it in `RemovedItems`, raised from `ContainerForItemPreparedOverride` through `UpdateSelection(index, true, toggleModifier: true)` and `SelectionModel.Deselect(index)`, by its stack trace. A wrapping panel, in a `ListBox` in single selection, scrolled by one line and prepared each container again for the item now at its position, and every cell kept drawing the item it was first given, `Content` the old item and `DataContext` the new, and `SelectedItem` became null. After the same panel's items were filtered, the cells drew the unfiltered items: in an application's icon picker, a search for "Bullhorn" left one cell drawing the Account icon under Bullhorn's tooltip and name.

### There is no frame-rate cap: nothing ports WPF's `Timeline.DesiredFrameRate`

**Symptom:** A WPF application that lowers `Timeline.DesiredFrameRate` to spare a slow machine has nothing to port it to. No animation type in Avalonia carries a frame rate, and no public setting caps the render loop.

**Cause:** The render timer's rate belongs to the platform, which takes it from the display. On Windows, with the default `Win32PlatformOptions.CompositionMode`, a successful WinUI or DirectComposition connection replaces the render loop with one driven by its own vsync timer, which has no rate to set (`DirectCompositionConnection.cs:76`, `WinUiCompositorConnection.cs:82`). On the fallback path the timer is a `SleepLoopRenderTimer` at 60 fps, and `Win32Platform.UpdateTimerFps` resets its `DesiredFps` to the fastest monitor's refresh rate, never below 60, at startup and on every display change. `DesiredFps` is public, but the live timer is reachable only through `DefaultRenderLoop.Timer`, which is internal, and the next display change would undo a value set by reflection. `ShouldRenderOnUIThread` swaps in a `UiThreadRenderTimer` fixed at 60. On X11 the timer follows the fastest monitor's refresh rate in the same way. Read in Avalonia's source at tag 12.1.3, not measured at runtime.

**Fix:** Cut the work instead of the rate: poll or redraw less often, run fewer animations, and turn `IsIndeterminate` off on a progress bar nobody is watching.

### There is no render tier: nothing ports WPF's `RenderCapability.Tier`

**Symptom:** A WPF application that reads `RenderCapability.Tier` to tell software rendering from hardware, and does less work when rendering falls back to software, has nothing to port it to. No public member in Avalonia reports whether rendering is accelerated.

**Cause:** What could answer it is the platform graphics, `IPlatformGraphics` and `IPlatformGraphicsWithFeatures` in `IPlatformGpu.cs`, and both are marked `[Unstable]`. The only way to reach the running instance is `AvaloniaLocator`, which is marked `[PrivateApi]`. On Windows, `Win32PlatformOptions.RenderingMode` is the list an application asks for, `AngleEgl` then `Software` by default, and which of them was chosen stays inside the internal `Win32GlManager`. And `AngleEgl` is no sign that a GPU draws: in an x64 process, unless the application sets `Win32PlatformOptions.GraphicsAdapterSelectionCallback`, Avalonia creates its Direct3D 11 device on DXGI adapter 0 without checking it (`AngleWin32EglDisplay.cs`), and the callback is told each adapter's name and LUID, not whether it is software. Read in Avalonia's source at tag 12.1.3.

Measured on x64 in Windows Sandbox, whose guest is a remote session either way, with an Avalonia 12.1.3 window and the default `Win32PlatformOptions`: given the host's GPU, the guest listed it first, as adapter 0, and the window drew without loading `d3d10warp.dll`; given none, adapter 0 was Microsoft's Basic Render Driver, vendor `0x1414` and device `0x8C`, flagged `DXGI_ADAPTER_FLAG_SOFTWARE`, and the window drew through ANGLE on WARP, with ANGLE's `av_libGLESv2.dll` and WARP's `d3d10warp.dll` loaded and no vendor driver.

**Fix:** Decide from the adapter, not the session. On Windows, before Avalonia starts, read the DXGI adapters (`CreateDXGIFactory1`, `EnumAdapters1`, `GetDesc1`), take the one ANGLE will create its device on, which in an x64 process is adapter 0 unless your `GraphicsAdapterSelectionCallback` picks another, and treat rendering as software when that adapter is the Basic Render Driver, by its name or by vendor `0x1414` and device `0x8C`, or carries `DXGI_ADAPTER_FLAG_SOFTWARE`. ⚠ Not by the flag alone: in the same guest, the Basic Render Driver was listed twice more without it, and Microsoft documents that with no working display driver, the adapter used by default can be called the Basic Render Driver and carry no software flag. ⚠ The test answers one way only: when ANGLE does not start, Avalonia logs an error in its `OpenGL` log area and moves to the next mode, `Software` by default, whatever the adapter, so a hardware adapter does not prove acceleration, and none of this applies to a `RenderingMode` that does not begin with `AngleEgl`. `GetSystemMetrics(SM_REMOTESESSION)` still says whether the session is remote, as measured on a WPF-to-Avalonia port, but not how Avalonia draws: the guest above was remote in both runs. In an ARM64 process the default adapter is chosen by another rule, not covered here.

---

## Bindings / view-model

### Binding `ItemsSource` to a computed filtered projection silently unsubscribes the view from collection changes

**Symptom:** A list stops updating on refresh. Items added to the backing `ObservableCollection` never appear; nothing throws and nothing is logged. The filter still works, which makes it look like a data problem rather than a notification one.

**Cause:** `ItemsSource="{Binding Items}"` on an `ObservableCollection` subscribes the view to `INotifyCollectionChanged`, so `Clear()` / `Add()` reach the UI on their own. Change it to a computed projection — `ItemsSource="{Binding FilteredItems}"` where `FilteredItems => ApplyFilter(Items, FilterText)` — and that subscription is gone: the view is now bound to a plain list that the getter rebuilds, and it only re-reads when `PropertyChanged` fires for `FilteredItems`. Mutating `Items` no longer notifies anything the view is listening to.

**Fix:** Raise the projection explicitly after every rebuild of the source collection — including error paths, and including any asynchronous fill that populates a field the filter matches on.

```csharp
private void NotifyFilteredListsChanged()
{
    OnPropertyChanged(nameof(FilteredAgentItems));
    OnPropertyChanged(nameof(FilteredSkillItems));
    OnPropertyChanged(nameof(FilteredCommandItems));
}
```

Call it at the end of the refresh (both the success and the `catch` branch that clears the lists), and again when a lazy per-row fill completes — a filter typed before descriptions have loaded can't match them yet, so the fill has to re-announce.

**Where:** `AgentsSkillsEditorViewModel.NotifyFilteredListsChanged` (with `FillDescriptionsThenNotifyAsync` for the async half); `SettingsGroupEditorViewModel` raises `FilteredEditors` by hand for the same reason. Regression test: `AgentsSkillsFilterTests.RefreshAsync_RaisesFilteredListNotifications`.

**Related:** a two-argument format string cannot be applied with a single-binding `StringFormat` — `{Binding Count, StringFormat={x:Static loc:Strings.SomeFmt}}` fills `{0}` and leaves a literal `{1}` on screen. Format it in the view-model instead (`AgentsSkillsEditorViewModel.FilterSummary`).

### Compiled bindings don't reliably re-evaluate manual `OnPropertyChanged` for getter-only properties

**Symptom:** A computed `bool IsXyz => predicate(this);` property with a manual `OnPropertyChanged(nameof(IsXyz))` notification doesn't update bindings on Linux (and sometimes Windows). Works after a workspace reload but not on first edit.

**Cause:** Possibly an Avalonia compiled-binding subscription quirk; reproduced on CachyOS Linux with the `IsDanger` flag on `EssentialsCardViewModel`. The binding sees `INotifyPropertyChanged.PropertyChanged` events but doesn't re-evaluate the getter consistently.

**Fix:** Convert the computed getter to an `[ObservableProperty]`-backed field set imperatively from the value-changed partial methods:

```csharp
// BAD: computed getter + manual notify
public bool IsDanger => _predicate?.Invoke(this) ?? false;

partial void OnBoolValueChanged(bool? value)
{
    OnPropertyChanged(nameof(IsDanger));   // unreliable on Linux
}

// GOOD: ObservableProperty field + Recompute helper
[ObservableProperty] private bool _isDanger;

private void RecomputeIsDanger()
{
    IsDanger = _predicate?.Invoke(this) ?? false;
}

partial void OnBoolValueChanged(bool? value)
{
    RecomputeIsDanger();   // CTK-generated change pipeline; reliable
}
```

Notes: `[ObservableProperty]`'s setter only raises `PropertyChanged` when the value actually changed (equality-checked), so multiple `Recompute` calls with no change are cheap. Don't forget an initial `RecomputeIsDanger()` at the end of the constructor — without it the flag starts stale (always false) until the first user edit.

### `ShowDialogAgain` (and other `bool`-typed `init`/`get;set;` props) need `INotifyPropertyChanged` for two-way bindings

**Symptom:** A `<CheckBox IsChecked="{Binding ShowDialogAgain}" />` binds to a plain `bool ShowDialogAgain { get; set; }` property and the user's toggle isn't reflected back in the source.

**Cause:** TwoWay bindings need `INotifyPropertyChanged` for the source to be notified-aware. Without it, the binding writes back successfully but doesn't re-fetch on subsequent reads.

**Fix:** Either inherit `ObservableObject` and use `[ObservableProperty]`, or implement the interface manually. For one-shot dialogs where the property is read once after the dialog closes, plain `{ get; set; }` is fine — but be aware that compiled binding behaviour differs.

### Avalonia never asks `IDataErrorInfo`, so a WPF `ValidatesOnDataErrors` binding ports to nothing

**Symptom:** A view model that implements `IDataErrorInfo` and reports an error for a bound property shows nothing on the control, and nothing says why: no binding error, no log entry. Under WPF the same binding with `ValidatesOnDataErrors=True` drew the error template.

**Cause:** Avalonia never asks `IDataErrorInfo`. Read in the `Avalonia` 12.1.3 package: no assembly in it, under `lib/net10.0` or `lib/net8.0`, contains the string `IDataErrorInfo`, and `Avalonia.Base` contains `INotifyDataErrorInfo`.

**Fix:** Port the error to `INotifyDataErrorInfo` where it should show on the control. Where the view shows the message some other way, delete `IDataErrorInfo`, and with it whatever existed only to make WPF ask again, such as a `PropertyChanged` raised again when validity changes.

Measured on Avalonia 12.1.3 and Avalonia.Headless 12.1.3 with Skia, Semi.Avalonia 12.1.0.1 and .NET 10, headless on Linux, not reproduced here: a probe bound a `TextBox`'s `Text`, two-way, to a source that always reports an error for `Text`, and read `DataValidationErrors` after the binding's first read, after the source raised `PropertyChanged` for `Text`, which is what WPF asked again on, and after the box wrote a value back. A source implementing `IDataErrorInfo` gave `HasErrors` false and no errors at all three. One implementing `INotifyDataErrorInfo`, the control, gave true and its message at all three, so data validation is on for `TextBox.Text` in that set-up, and the first source's false means `IDataErrorInfo` is never asked.

⚠ **A leftover can cost more than nothing.** In the case measured, a search box's view model kept the `IDataErrorInfo` of the WPF code it was ported from, and a subscription that raised `PropertyChanged` for the box's text again whenever validity changed, so that WPF would ask for the error again. Under Avalonia the re-raise drew nothing. It also ran inside Rx's `Throttle` delivery, which holds the throttle's lock on its timer's thread, and fed back into the `CombineLatest` above the throttle. A key typed at that moment took the `CombineLatest`'s lock and waited for the throttle's, while the delivery held the throttle's and waited for the `CombineLatest`'s. In the application that freezes the window; in its test suite it was a test host hanging with no message, which a stack dump from `dotnet-stack`, run through `dnx`, named. A fixture that forces the interleaving failed 3 runs of 3 before the re-raise and the interface were removed and passed 3 of 3 after, and the whole suite then ran 8 times without a stall, where it had stalled in 2 of 3 runs that morning. The deadlock is Rx's and the application's, not Avalonia's; it hid in a WPF idiom that silently does nothing. Measured on the same versions, not reproduced here. Its Rx half has been measured here since, alone and with no Avalonia: see [the entry on gates](exception-resilience.md#an-operator-with-a-gate-delivers-inside-the-lock-its-producer-needs-so-a-slow-subscriber-stops-the-producer).

⭐ **Checked by [`BNXQ1017`](xamlquality.md#rules)**: a type markup names as an `x:DataType`, or as a data template's `DataType`, that implements `IDataErrorInfo` and not `INotifyDataErrorInfo`. Measured here for the rule on 12.1.3, headless: a control bound to the first had no error, and one bound to the second had it. One declared as the first and given a derived type that implements both had its error too, so a type a scanned one like that derives from is named in `Skipped`. A model shared with a front end that does ask, as WPF does, is reported too.

### A `{Binding}` on a plain CLR property of type `object` puts the binding in it, not the value

**Symptom:** A control's property holds a `CompiledBinding`, and what is drawn is its type's name or nothing. The build is clean.

**Cause:** Only an `AvaloniaProperty` can be bound. For any other property the compiler looks for a setter that takes the binding object itself. A setter that takes `object` does.

**Fix:** Register the property as a `StyledProperty` or a direct one.

Measured on Avalonia 12.2.2 and .NET 10, headless on Windows: a plain property of type `object` held an `Avalonia.Data.CompiledBinding`, where a `StyledProperty` beside it held the value. For a plain property of type `string` the build failed with `AVLN3000`, "Unable to find suitable setter or adder". The same on 12.1.6, headless on Linux, where a property whose type was an interface failed the build too, not reproduced here.

### A `RowDefinition` bound in code throws "Cannot find a DataContext to bind to", and bound in markup it works

**Symptom:** `row.Bind(RowDefinition.HeightProperty, new Binding("Size"))` throws an `InvalidOperationException`, "Cannot find a DataContext to bind to", even with the row in a `Grid` that has a data context.

**Cause:** A `RowDefinition` is not a control and has no `DataContext`. In markup the binding takes the data context around it, by what was measured; the source was not read. In code it has nothing to take one from.

**Fix:** Write the binding in markup, or give the one in code a `Source`.

Measured on Avalonia 12.1.6 and 12.2.2 and .NET 10, headless on Windows, alike on both: `Bind` in code threw with the row in a `Grid` and before it was in one. In markup a `RowDefinition.Height`, by a compiled binding and by a reflection one, and a `ColumnDefinition.Width` each took the value. In code with a `Source`, the height did too, on 12.2.2. `Bind` on a `ColumnDefinition` in code was not run.

### Inside `OnDataContextBeginUpdate`, `DataContext` already reads the new value

**Symptom:** An override of `OnDataContextBeginUpdate` that saves state for the data context being left, keyed by `DataContext`, files it under the one arriving. Bindings on the element have not moved yet: a property bound to `{Binding}` still holds the old value there.

**Cause:** Where in the value store the new value is written before the notifying callback runs was not read. Measured: a timeline from a view over a tab switch read the new view model as `DataContext` and the old one's row heights at the begin callback, then the `DataContext` change notification, then the rows moving, then the end callback.

**Fix:** Keep the data context the state belongs to in a field set at `OnDataContextEndUpdate`, or read a binding's target rather than `DataContext` itself.

Measured on Avalonia 12.1.3 and .NET 10, headless on Linux with Skia, not reproduced here, red in a headless fixture before the fix and green after it.

### A two-way binding whose `ConvertBack` throws loses every edit, and a reflection binding writes the source type's default over it

**Symptom:** A value typed into a control bound through a converter never reaches the view model. Nothing throws: Avalonia logs a `Binding` Warning for each failed conversion and nothing else. Through a `{ReflectionBinding}`, or a `Binding` made in code, the edit also turns the view model's value into `0`, or its type's default. On Avalonia 12.1.3 the value became the default as soon as the binding attached, and again every time the view model changed it.

**Cause:** A converter whose `ConvertBack` throws `NotSupportedException` is the usual way of saying "one way only", and a target that binds two-way by default, such as `TextBox.Text`, does not know. Measured: an edit is written back, `ConvertBack` throws, and the source keeps its value under a compiled binding, or takes its type's default under a reflection one. On 12.1.3 the binding also wrote back whenever the target took the converted value, as it attached and whenever the source changed, so a reflection binding's source held nothing but its default; on 12.2.2 only an edit is written back. Which step writes the default was not read in the source.

**Fix:** Say `Mode=OneWay` on the binding wherever the converter cannot convert back, or have `ConvertBack` return `BindingOperations.DoNothing`, which leaves the source alone. Both measured: the view model kept its value through an edit and took the next one it was given.

Measured on Avalonia 12.1.3 and .NET 10.0.14, headless, on Linux and here on Windows 11, each case twice in its own process with the same result: a `TextBox` bound two-way to an `int` holding 3, through a converter whose `Convert` returns `ToString()` and whose `ConvertBack` throws. At binding time the view model's 3 became 0 and the box showed 0, with a Warning for `'3'` and another for `'0'`. Typing 5 left the view model at 0, with no validation error on the box. Setting the view model to 7 put it back to 0. With `Mode=OneWay`, and separately with a `ConvertBack` that returns `DoNothing`, both measured here only, the view model kept 3 through the edit and the box showed 7 when the view model was set to 7.

Measured again here on Avalonia 12.2.2, headless on Windows 11, with a view model that says when it changes: binding it and setting it to 7 converted nothing back, logged nothing and left it at 3, then 7, under a compiled `{Binding}` and a `{ReflectionBinding}` alike. Typing 5 logged one Warning each time, left the compiled binding's view model at 7 and put the reflection one's to 0, which the box then showed. Setting it to 9 afterwards held under both.

⚠ **The Warning for a failed conversion carries the value twice, so a log that takes Avalonia's Warnings gets text a person typed.** The message holds the value in Avalonia's words and again in the converter's: `Could not convert 'typed-text-2' (System.String) to 'System.Double' using 'ParseConverter': The input string 'typed-text-2' was not in a correct format.` It is written in `UntypedBindingExpressionBase.cs`, lines 351 to 358 for `ConvertBack` and 309 to 316 for `Convert`. The same text typed with no converter, or bound through a `StringFormat`, logs nothing, and the `Property` area logs every value set, typed text included, at Verbose. Measured on Avalonia 12.1.3 and .NET 10, headless on Windows 11, not reproduced here. Where typed text must stay out of a log, an `ILogSink` of your own, as the second entry under *Logging* describes, can drop or mask the values of a `Binding` Warning, which it receives apart from the template, and keep the `Property` area below Verbose: advice, not measured.

⚠ **Whether the source is overwritten depends on the binding.** Measured here on 12.1.3, headless, with the same converter on a `TextBox.Text` written in markup: a `{ReflectionBinding}` put the view model's 3 to 0, as above, and a compiled `{Binding}` left it at 3. Under both the edit never reached the view model, and Avalonia logged a Warning when the binding attached and at each edit. So a compiled binding keeps the old value where a reflection one, which is what a `Binding` made in code is, loses it, and neither takes what the user types. On 12.2.2 a reflection binding writes its default only at an edit, and neither logs anything as the binding attaches.

⭐ **Checked by [`BNXQ1019`](xamlquality.md#rules)**: a binding that writes back, by its `Mode` or by its target property's default, through a converter whose `ConvertBack` does nothing but throw, read from its IL. A `TemplateBinding` with `Mode=TwoWay` through one, measured here on 12.1.3 and again on 12.2.2, headless, left the control's own property null as soon as the template was shown; without the mode it writes nothing back, whatever its target binds by default. A converter that can convert back some values and throws on others it does not report.

### An exception inside a binding never reaches the application: a converter's is a Warning, a setter's a validation error or nothing

**Symptom:** A converter that throws on one value blanks the target and recovers on the next value. A view model setter that throws under a two-way `TextBox.Text` binding shows the exception as a validation error on the box, and the view model keeps its old value. Under a two-way binding to a property that has no data validation, as most custom properties have none, the throw vanishes: the control shows the new value and the view model keeps the old one. In none of the three does `Dispatcher.UnhandledException` hear of it, and the code that set the value sees the call return normally.

**Cause:** The binding catches the exception. Measured: a converter's goes to Avalonia's log as a `Binding` Warning; a setter's becomes a data validation error where the target property has data validation, and is dropped where it has none, with nothing in Avalonia's log above Verbose either way.

**Fix:** Route Avalonia's log to the application's, as the first entry under *Logging* says, or a converter's failure is seen nowhere. Type-test and `TryParse` in converters, and answer `BindingOperations.DoNothing` for a value that cannot be shown. Never throw from a setter a binding writes to: validate first, with `INotifyDataErrorInfo` where the user should see why.

Measured on Avalonia 12.1.3 and .NET 10.0.14, headless, on Linux and here on Windows 11, each case twice in its own process with the same result. A `TextBlock` bound to an `int` through a converter that throws `FormatException` on 1: the text read `v0`, went blank on 1 with the Warning `An error occurred binding Text to Value: Could not convert '1' (System.Int32) to 'System.String' using '…': thrown by the converter on 1`, and read `v2` on 2. A `TextBox` bound two-way to a string whose setter throws `ArgumentException` on `bad`: `HasErrors` true with the exception as its error, the view model kept `good`, and the next good value cleared the error and reached it. The same setter under a two-way binding to a `StyledProperty` registered with `BindingMode.TwoWay` on a plain `Control`: the control held `bad`, the view model `good`, and the only log line naming the value was the Verbose `Set Value to bad with priority LocalValue`.

---

## Dispatcher / exceptions

### With no `Dispatcher.UnhandledException` handler the first throw from a posted action ends the application, and with one that marks it handled every UI-thread failure is a log line

**Symptom:** Without a handler, one exception from an action on the UI thread closes the application: a `Post`, a layout pass, and, measured on Linux only, an `ObserveOn` the dispatcher or an async void method. With a handler that logs and sets `Handled`, the application lives on, and the feature that threw is dead with nothing on screen to say so.

**Cause:** Measured: under `Dispatcher.UIThread.RunJobs()`, which headless tests pump, the exception escapes `RunJobs` to its caller and the next post still runs, so a headless suite does not show the application ending. Under `Dispatcher.UIThread.MainLoop`, which a running application is inside, it reaches `AppDomain.UnhandledException` with `IsTerminating` true and the process ends.

**Fix:** Keep the handler: it is the difference between losing a feature and losing the application. Treat it as a reporter, not as error handling. Tell the user something failed, with a status line or a notice, and fix each site it reports.

Measured on Avalonia 12.1.3 and .NET 10.0.14, headless, on Linux and here on Windows 11, each case twice in its own process with the same result: with no handler, a post that throws `InvalidOperationException` escaped `RunJobs`, a second post ran, and the same throw posted inside `MainLoop` ended the process, exit 134 on Linux and `0xE0434352` on Windows. With a handler marking it handled, a throwing post was logged and the next post ran, measured on Linux and not reproduced here; here, a throw from `ArrangeOverride` under such a handler was logged once and the process lived on, as the entry on layout overrides under *XAML / layout* says.

### One throw from a `DispatcherTimer`'s `Tick` stops the timer for good, while `IsEnabled` reads true and `Dispatcher.UnhandledException` never hears of it

**Symptom:** A periodic refresh, a poll or an autosave driven by a `DispatcherTimer` stops after its handler throws once. The timer still reads `IsEnabled` true. No `Dispatcher.UnhandledException` is raised, so an application that logs through that handler logs nothing. The exception surfaces only as `TaskScheduler.UnobservedTaskException`, at some later garbage collection.

**Cause:** Not read in the source. That the exception arrives as an unobserved task's suggests the tick runs inside a task whose fault nothing observes; inferred, not read.

**Fix:** Wrap every `Tick` handler's body in one `try`/`catch` that logs. The timer will not tell you.

Measured on Avalonia 12.1.3 and .NET 10.0.14, headless, on Linux and here on Windows 11, each case twice in its own process: a 30 ms `DispatcherTimer` whose handler throws on its first tick ticked once in 600 ms of `MainLoop`, `IsEnabled` true afterwards; the same timer with a handler that never throws ticked 20 times on Linux and 14 to 19 times here, across four runs. The throwing timer's exception was reported only after a forced collection, as `TaskScheduler.UnobservedTaskException`; the control's run reported none. Not checked in a running application on a real platform.

⭐ **Checked by [`BNCQ3001`](codequality.md#bncq3001)**, in Bennewitz.Ninja.CodeQuality: a `Tick` handler, given by `+=` or to the constructor, whose body is not wholly inside one `try`/`catch` that takes everything.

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

---

## Logging

### `LogToTrace()`, the project template's default, writes Avalonia's warnings nowhere on Linux

**Symptom:** Binding errors, and every other warning Avalonia logs, appear nowhere: not on stdout, not on stderr, not in any file. A UI run or a harness can come back green over a broken binding or a failed lookup. In the case found, the application's `Program.BuildAvaloniaApp` ended in `.LogToTrace()`, so a UI smoke run meant to catch XAML lookup failures after its namespaces were renamed could not have seen them.

**Cause:** Read in the source at 12.1.3, `src/Avalonia.Controls/LoggingExtensions.cs`: `LogToTrace(level = Warning, areas)` is `LogToDelegate(s => Trace.WriteLine(s), level, areas)`. Measured: with no debugger attached, `Trace.Listeners` holds only a `DefaultTraceListener` whose `LogFileName` is empty, so `Trace.WriteLine` goes nowhere. Not measured: on Windows the same listener writes through `OutputDebugString`, which only an attached debugger or DebugView sees.

**Fix:** Route Avalonia's log to wherever the application logs. `LogToTextWriter` or `LogToDelegate` will do if a string is enough; if the level matters, use an `ILogSink` of your own, as the next entry says. Set the sink before Avalonia loads `App.axaml`, or have it hold what comes first. `Logger.Sink` is set while the `AppBuilder` is configured, which is before `App.Initialize`. If the application's own log is configured only in `OnFrameworkInitializationCompleted`, events raised before then land nowhere unless the sink holds them. That timing point is inferred from the start-up order, not measured.

Measured on Avalonia 12.1.3 and .NET 10, headless on Linux, not reproduced here: a probe bound a `TextBlock` with `new ReflectionBinding("NoSuchProperty")` to a `DataContext` of `new object()`, showed a `Window` around it and called `Dispatcher.UIThread.RunJobs()`, under each route in a process of its own. A sink of the probe's own on `Logger.Sink` received a `Warning` in the `Binding` area from the `TextBlock`, with the template `An error occurred binding {Property} to {Expression} at {ExpressionErrorPoint}: {Message}` and its values, so the error is raised. Under `LogToTrace()` the process printed nothing but the probe's own two lines. Under `LogToTextWriter(Console.Out)` it printed the error, in the line the next entry shows.

In a running application, on Linux under GNOME on Wayland with the application under Xwayland, the sink the next entry describes logged 352 warnings on its first run that had always been raised and never seen: 351 binding warnings that a value is null, from 13 bindings in a list's row template, once for each of 27 rows, as the last entry of this section explains, and one about a font installed on that machine. A `Tag="{ReflectionBinding $self.NoSuchPropertyForTheSmokeRun}"` planted on the main window built green, and the UI run, which reads the application's log and fails on a lookup Avalonia could not complete, failed on the warning it raised; with the binding removed and the application rebuilt, the run passed. Measured on Avalonia 12.1.3, not reproduced here.

⭐ **Checked by [`BNXQ1012`](xamlquality.md#rules)**: a `{ReflectionBinding …}`, and a `{Binding}` that `x:CompileBindings="False"` makes one. Measured here for the rule on 12.1.3: a path the `x:DataType` does not hold is refused in a compiled binding and loads in either of these. Whether a plain `{Binding}` compiles depends on the project's MSBuild default, which no markup scan reads. The `LogToTrace()` call itself is C# start-up code, which no markup scan reads either.

### `LogToTrace`, `LogToTextWriter` and `LogToDelegate` all drop the level

**Symptom:** Every event Avalonia logs reaches the callback as one plain string. An Error cannot be told from a Warning, and nothing can be filtered or raised by severity downstream.

**Cause:** Read in the source at 12.1.3: all three set `Logger.Sink = new StringLogSink(callback, level, areas)`, and `src/Avalonia.Base/Logging/StringLogSink.cs` formats `[area]`, the template with each value inlined in quotes, and the source in parentheses. It never writes the level. Measured: the line `LogToTextWriter` printed in the probe of the entry above carries none.

```text
[Binding]An error occurred binding 'Text' to 'NoSuchProperty' at 'NoSuchProperty': 'Could not find a matching property accessor for 'NoSuchProperty' on 'System.Object'.' (TextBlock #56680499)
```

A cosmetic difference, read and measured: the overload with property values writes `[Binding]An error…` with no space after the bracket, and the overload without values writes `[area] ` with one.

**Fix:** Implement `ILogSink`, `bool IsEnabled(LogEventLevel, string area)` with `Log(level, area, source, template)` and `Log(level, area, source, template, params object?[] values)`, and assign it to `Logger.Sink`. Each `LogTo*` extension assigns `Logger.Sink` too, so the last assignment wins. Read in the source at 12.1.3, `src/Avalonia.Base/Logging/Logger.cs`: `Logger.TryGet` returns null unless `Sink.IsEnabled(level, area)` says yes, so a sink that answers false below Warning formats nothing for those events. The templates are Serilog-shaped, `{Property}`, so a Serilog-backed sink can pass the template and its values straight through and keep them structured.

In the case measured, the sink is built to write from Warning up into the application's Serilog log: the level kept, the area as the entry's `SourceContext`, `Avalonia.Binding`, the template and its values passed through, and the control that raised the event appended by type and, where it has one, by name. It holds the events that come before the application's log exists, at most 1,000 and a count of the rest, and releases them in order once the log is configured. It asks for the logger at each write rather than capturing it, since a Serilog logger bound when the sink is built, before the log is configured, writes nowhere. Thirteen headless tests held it, each seen to fail against one of four deliberate breaks of it; with `IsEnabled` answering no to every level, nine failed, among them one in which a binding error Avalonia itself raised reaches the sink through Avalonia's own `Logger`. The tests check the values and the control in the message as rendered, not in the log's file. In a running application it logged the warnings the entry above counts.

Measured on Avalonia 12.1.3 and .NET 10 on Linux, headless but for the running application, with the causes read in the source at 12.1.3, not reproduced here.

### A compiled binding through a null intermediate logs "Value is null" for every binding on every container where it is null

**Symptom:** A row template whose bindings all run through one property of the row's item, `Line`, which is null by design while a page is shorter than the page size, logs a warning for every binding on every empty or not-yet-filled container:

```text
WRN Avalonia.Binding An error occurred binding X to Line.Y.Value at Line: Value is null.
```

These stay unseen until Avalonia's log reaches a file at all, as the first entry of this section says.

**Cause:** Read in the source at 12.1.3, `src/Avalonia.Base/Data/Core/BindingExpression.cs`: a node's error is logged before the value is cleared and the fallback published, so a `FallbackValue` cannot silence it; only the source node's `ShouldLogErrors` decides. Read too, `src/Avalonia.Base/Data/CompiledBindingPath.cs`: a compiled path carries `acceptsNull` on its property elements, which a null-conditional path compiles to.

**Fix:** Make a nullable step `?.`, as `Line?.Y.Value`. Then give any value-type target without a converter a `TargetNullValue`, or the warning moves rather than goes. A `Nullable<T>` target, such as a `bool?`, takes the null as it is: read here in `TypeUtilities.AcceptsNull` at 12.1.3, not measured.

```xml
Text="{Binding Line?.LineNumber.Value}"
IsVisible="{Binding Line?.ShowIndicator.Value, TargetNullValue=False}"
```

Measured on Avalonia 12.1.3 and .NET 10 on Linux, not reproduced here. In the running application, under GNOME on Wayland with the application under Xwayland, 13 bindings in a row template logged 351 such warnings in one run, once for each of 27 rows, and about 800 of each across 15 harnesses that draw rows. A headless fixture that draws an empty slot beside a filled one, with Avalonia's log captured, failed with exactly the application's 13 warnings. With every path made `Line?.Y.Value`, one was left: an `IsVisible`, a `bool` with no converter, reported that it could not convert the null the path now yields. The other twelve logged nothing: six run through converters that answer null, with no colour, `Normal` or a fallback icon; four bind text, formatted text or an automation name; and two sit inside a `MultiBinding`, a negated path `!Line?.X.Value` among them. `TargetNullValue=False` on the `IsVisible` binding turned the fixture green. In the running application the log went from 373 entries, 352 of them warnings, to 22 entries with one, about a font installed on that machine. A UI run that fails on any entry from Avalonia, but those about a font installed on the machine, failed on 27 entries with one binding put back to `Line.LineNumber.Value`, and passed with it restored.

⭐ **Checked by [`BNXQ1020`](xamlquality.md#rules)**: a compiled path that steps through a property its type declares nullable, written without `?.`, and a path that may yield a null onto a property that takes none, with no converter and no `TargetNullValue`. Measured here for the rule on 12.1.3, headless: a `TargetNullValue`, a converter or a `StringFormat` quiets a step through a null no more than a `FallbackValue` does, a `bool?` takes the null as it is, and a `bool` or a `double` logs it. A property compiled without nullable annotations is named in `Skipped`.

---

## Lifetime / native interop

### A `Border` still held after its window closed holds the controls that were inside it

**Symptom:** A control taken out of a closed window is never collected while anything holds that window, or a `Border` that was above the control. A test that a control can be collected fails, though nothing of yours refers to it.

**Cause:** Read in the source at 12.2.2: `Border` keeps its composition visual in a private field of its own, `_borderVisual`, which nothing clears. As a window closes, `Visual.DetachFromCompositor` clears the control's own reference, its drawing and its opacity mask, and leaves the visual's children. Each of those visuals refers to its control. A window's template has borders of its own, so holding the window is enough.

**Measured**, with a box in a panel in a `Border` in a window, and another window left open:

| Held | The box was taken out | The box |
|---|---|---|
| the window, or the `Border` | after the window closed | **still there** |
| the window | just before it closed, with no frame between | **still there** |
| the window | before it closed, and a frame drawn | collected |
| the window | with the window left open | collected |
| the panel, taken out of the `Border` | after the window closed | collected |
| the window, with `_borderVisual` set to null on its borders by reflection | after it closed | collected |

What the `Border` itself drew is let go as the window closes.

**Fix:** Let go of a closed window and of what held your content in it. Where a window is kept, take the content out and let a frame be drawn before it closes. In a test, hold the control under test by a `WeakReference` and nothing above it.

Measured on Avalonia 12.1.6 and 12.2.2, headless with Skia, on Windows and Linux, alike.

### `SKSvg` owns the `SKPicture` — disposing one disposes the other

**Symptom:** `0xC0000005` access violation in `SkiaApi.sk_picture_get_cull_rect` on app startup (or any subsequent SKPicture access).

**Cause:** Returning `svg.Picture` out of a method whose `using var svg = SKSvg.CreateFromStream(...)` block has ended. The `SKSvg` is disposed at the end of the using-block, which tears down the native `SKPicture` handle. The next access to the returned `SKPicture` (e.g. `picture.CullRect`) reads through a dangling handle.

**Fix:** Do all renders INSIDE the `using` scope. Return PNG byte arrays (independent of native lifetime) instead of `SKPicture` references.

```csharp
// BAD: SKSvg disposed before caller renders
private static SKPicture? TryLoadPicture()
{
    using var svg = SKSvg.CreateFromStream(stream);
    return svg.Picture;   // ← dangling on return
}

// GOOD: render inside the using scope
private static byte[]? RenderToPng(int targetSize)
{
    using var svg = SKSvg.CreateFromStream(stream);
    if (svg.Picture is not { } picture) return null;
    return RenderPictureToPng(picture, targetSize);   // copies pixel data into byte[]
}
```

Same caveat applies to any wrapper type that owns native resources via `IDisposable`.

### `Shutdown()` never raises `ShutdownRequested`, so clean-up belongs on `Exit`

**Symptom:** What an application does as it ends happens when the user closes the window or logs out, and not when they press its own Exit button. Or it happens too early, while the windows still use what it lets go of.

**Cause:** `ShutdownRequested` asks whether the application may end. `Shutdown()` on the classic desktop lifetime does not ask. Where the event is raised, it comes before the windows close.

**Fix:** Let go of things on `Exit`, which comes once, after the windows have closed. Keep `ShutdownRequested` for refusing. An Exit button that should be refusable calls `TryShutdown()`.

Measured on Avalonia 12.2.2 and .NET 10, headless on Windows, with one window open: `Shutdown()` raised `ShutdownRequested` 0 times and `Exit` once, with the window closed. `TryShutdown()` raised `ShutdownRequested` once, with the window still open, then `Exit`, with it closed. In one application measured on 12.1.6, headless on Linux, clean-up on `ShutdownRequested` made a session save without part of its state. No real log-out was tried.

### `WindowIcon` size sweet-spot is 64×64 for dialog titlebars

**Symptom:** Titlebar icon looks blurry or aliased when source SVG is rendered at 256×256 and the OS scales down to titlebar size.

**Cause:** OS titlebar icon size is typically 16–32 px. Scaling 256→16 produces aliasing artefacts; scaling 64→16 stays crisp.

**Fix:** Render dialog titlebar icons at 64×64 PNG. For the main window icon (taskbar / dock surfaces), 256×256 is appropriate because those surfaces render larger.

---

## Trim safety

The first two entries and the last come from an application's trimmed Release publish. The rest are from the other side. A LIBRARY has no publish of its own, so its trim hazards surface in a consumer's build unless it goes looking for them itself. The `trim` job in [`Bennewitz.Ninja.AppKit`](https://github.com/JanusMael/Bennewitz.Ninja.AppKit/tree/main/trimcheck) is the worked example.

### `JsonArray.Add<T>(T)` is `RequiresUnreferencedCode` — cast to `JsonNode?`

**Symptom:** `IL2026` error in trimmed Release publish: `Using member 'JsonArray.Add<T>(T)' which has 'RequiresUnreferencedCodeAttribute'`.

**Cause:** Overload resolution picks the generic `Add<T>(T)` (which uses reflection at runtime) over the non-generic `Add(JsonNode?)` (safe) when the argument is a concrete `JsonValue` / `JsonObject` (exact match wins over upcast).

**Fix:** Explicit `(JsonNode?)` cast forces the safe overload:

```csharp
// BAD: compiles in Debug, fails trim in Release
arr.Add(JsonValue.Create(s));

// GOOD: forces non-generic Add(JsonNode?)
arr.Add((JsonNode?)JsonValue.Create(s));
```

### `<TrimmerRootAssembly>` for packages that do string-typename reflection on their own internal types

**Symptom:** Suppression silences the build warning but the rooted-by-string types aren't actually preserved by the trimmer; runtime access fails (empty viewer pane, plugin not found).

**Cause:** `[UnconditionalSuppressMessage]` only silences the warning. It doesn't tell the trimmer to keep types alive.

**Fix:** Add `<TrimmerRootAssembly Include="The.Package" />` in the .csproj for any package whose code path includes `Assembly.GetType(string)` + `Activator.CreateInstance` over its own types (Markdown.Avalonia is the example in this codebase).

### The trim analyser never sees compiled XAML — only ILLink does

**Symptom:** A reflection binding in an `.axaml` file builds clean under `-warnaserror` with the trim analyser on, and ships. The first report is an `IL2026` in whichever trimmed publish next reaches it — for a library, a consumer's.

**Cause:** The trim analyser is a Roslyn analyser, so it reads C#. Avalonia's XAML compiler weaves the markup into IL **after** Roslyn has finished, so nothing the analyser runs over contains it. ILLink reads the finished assembly, woven IL included, and maps the warning back to the markup line:

```text
Themes/TrimCanary.axaml(5,29): Trim analysis warning IL2026:
  CompiledAvaloniaXaml.!AvaloniaResources.Populate:/Themes/TrimCanary.axaml(IServiceProvider, Styles):
  Using member 'Avalonia.Markup.Xaml.MarkupExtensions.ReflectionBindingExtension.ReflectionBindingExtension(String)'
  which has 'RequiresUnreferencedCodeAttribute' can break functionality when trimming application code.
  BindingExpression and ReflectionBinding heavily use reflection. Consider using CompiledBindings instead.
```

The canary was a `Styles` file with `x:CompileBindings="False"` and one `{Binding}` in a setter. The build that compiled it printed nothing at all.

**Fix:** An application's trimmed Release publish already reads the woven IL. A library needs a trimmed publish made for it — see the next entry. `AvaloniaUseCompiledBindingsByDefault=true` makes reflection bindings opt-in, which narrows the problem without closing it: `x:CompileBindings="False"` and an explicit `{ReflectionBinding}` still compile.

⭐ **The markup half is checked by [`BNXQ1012`](xamlquality.md#rules)**: `x:CompileBindings="False"` and `{ReflectionBinding …}`. Whether a plain `{Binding}` compiles depends on the project's MSBuild default, which no markup scan reads, so ILLink stays the backstop either way.

### A library's trim check must ROOT the library, or it passes by deleting what it should check

**Symptom:** A trimmed publish of a test app that references the library reports no warnings, and the library still ships a trim hazard.

**Cause:** ILLink analyses only what it keeps. An app that never calls into the library lets ILLink remove it, and removed code cannot warn. Measured on a library: with its `TrimmerRootAssembly` line deleted, the publish still exited 0, and the three warnings reachable only through that assembly vanished with it.

**Fix:** Microsoft's recommended trimming test app — an executable that references every shipped project and roots each one by **assembly** name — then compare its warnings with a committed baseline:

```xml
<PublishTrimmed>true</PublishTrimmed>
<TrimMode>full</TrimMode>
<TrimmerSingleWarn>false</TrimmerSingleWarn>
<!-- one per shipped project -->
<TrimmerRootAssembly Include="My.Library.AvaloniaUI" />
```

Fail in **both** directions. A new warning is a hazard just added; a missing one means the baseline is stale or ILLink stopped analysing something. Keep at least one expected warning that is reachable only through the rooted code — here, DataGrid's, in the next entry — so a publish that analysed nothing cannot pass. That check is proven the same way: an empty log, an unrooted assembly, a reflection binding in AXAML and a suppressed `Type.GetType` each fail it, and the restored tree passes.

⚠ **`TrimmerSingleWarn=false` is what keeps a dependency's warnings comparable.** At its default, ILLink collapses every warning from a PACKAGE assembly into one `IL2104: Assembly 'Avalonia.Controls.DataGrid' produced trim warnings`, so an update that added a hazard would leave the log unchanged. Warnings from the app's own project references still print one by one.

### `Avalonia.Controls.DataGrid` carries trim warnings of its own

Any trimmed publish that reaches DataGrid reports them, however clean your own code is. On 12.1.0 they are three distinct `IL2070`s in one method, `Avalonia.Controls.Utils.TypeHelper.GetPropertyOrIndexer`, which walks property paths by reflection. At the default `TrimmerSingleWarn` they arrive as a single `IL2104` naming the assembly.

They are the price of referencing DataGrid, not a defect to hunt for in your code. Baseline them rather than suppress them, and re-read the baseline whenever DataGrid's version moves: Microsoft's guidance is explicit that a dependency update can add trim warnings without any API change.

### `#pragma warning disable IL2xxx` silences the analyser, NOT ILLink

**Symptom:** A trim warning is "fixed" with a pragma, the build goes green, and the hazard ships.

**Cause:** A pragma is source-level: it tells the compiler what not to report. ILLink reads IL and never sees it. Measured: `Type.GetType(name)` raises `IL2057` from the analyser — an error, under `TreatWarningsAsErrors` — and builds clean under `#pragma warning disable IL2057`, where ILLink still reports `IL2057` for the same call.

**Fix:** Fix the code. Where the call is genuinely safe, `[UnconditionalSuppressMessage]` is the suppression that is persisted in IL and respected by ILLink too — and, as the `TrimmerRootAssembly` entry above says, it only silences the warning. It keeps nothing alive.

### Without `IsTrimmable`, a `TrimMode=partial` publish leaves a library untrimmed, and nothing says so

**Symptom:** Nothing fails. A consumer publishing with `TrimMode=partial` keeps your assemblies whole.

**Cause:** `<IsTrimmable>true</IsTrimmable>` compiles to `[assembly: AssemblyMetadata("IsTrimmable", "True")]`, and `partial` trims **only** assemblies that carry it. The same property is what switches on trim warnings for the library's own build, so a library without it has not checked itself either. `Bennewitz.Ninja`'s first package releases shipped that way: the package template set neither property, and no build or test noticed.

**Fix:** Set `IsTrimmable` for every shipped project, and assert the mark on the **compiled** assembly rather than in the project file. A property inherited from a `Directory.Build.props` appears in no csproj, and the mark inside the DLL is the only thing a consumer's publish obeys.

### Before 12.2.0, a `TrimMode=partial` publish warns of `Avalonia.DesignerSupport`

**Symptom:** An application published with `TrimMode=partial` and warnings as errors fails, naming `Avalonia.DesignerSupport`, which it never uses.

**Cause:** Up to 12.1.6 that assembly is not marked trimmable, so `partial` keeps it whole, and its code for the designer is analysed.

**Fix:** Avalonia 12.2.0 or later, whose copy carries the mark. Before that, this, which trims that one assembly:

```xml
<TrimmableAssembly Include="Avalonia.DesignerSupport" />
```

**Measured**, one small application published for `win-x64` with .NET 10 and `-warnaserror`:

| `TrimMode` | 12.1.6 | 12.2.2 |
|---|---|---|
| `partial` | **fails**, `IL2104` naming `Avalonia.DesignerSupport` | passes |
| `partial`, with the entry above | passes | passes |
| `link`, or none given | passes | passes |

Elsewhere the same failure ended in `NETSDK1144`, with that assembly's `IL2026`, `IL2072` and `IL2075` listed and nothing said of the entry that was missing.

⭐ **`TrimMode=link` is not the hazard it was.** [AvaloniaUI/Avalonia#16697](https://github.com/AvaloniaUI/Avalonia/issues/16697) reported, on 11.1.0, access violations in a trimmed application as soon as a screen reader or Magnifier asked it for its automation tree. The cause was COM interop, which .NET does not support when trimmed. The issue was closed in October 2024, together with the change that moved Avalonia's Windows automation to generated COM code. Measured here, the application published with `link` on 12.1.6 and on 12.2.2 was read by a UI Automation client on Windows: every button was found, and it ran on until it closed itself. So it did on 12.2.2 with `BuiltInComInteropSupport` set to `true`, which adds .NET's own `IL2026` about COM. A screen reader itself was not tried.

---

## Linux platform integration

### `Window.Icon` is a no-op on Avalonia's Wayland backend, which a Wayland session does not choose by default

**Symptom:** Setting `Window.Icon = AppIcon.Instance` doesn't change the dock / titlebar / Alt-Tab icon of an application on Avalonia's Wayland backend (CachyOS / COSMIC, modern GNOME, KDE 6, Sway).

**Cause:** The Wayland backend ignores it: in Avalonia.Wayland 12.1.3's package, `WindowImpl.SetIcon` is an empty method, a bare `ret`, and so is `ShowTaskbarIcon`, read here. Wayland compositors read icons via `app_id` → `.desktop` file lookup in `$XDG_DATA_DIRS/applications/`.

⚠ **A Wayland session is not the Wayland backend.** Only `UseWayland()` or `UseWaylandWithFallback()` chooses that backend. In a Wayland session, with `WAYLAND_DISPLAY` and `DISPLAY` both set, `UsePlatformDetect()` runs the application on X11 under Xwayland, and there `Window.Icon` is written: `_NET_WM_ICON` held 1026 values, the 32 × 32 icon set, and was absent from a control run that set none. Measured on Avalonia 12.1.3 and .NET 10 under WSL 2, Ubuntu 26.04.1, in a headless GNOME Shell 50.1 session with its Xwayland, the property read through `libX11`, in two runs and the control. Whether the shell then shows that icon was not measured.

**Fix:** Ship a `.desktop` file template, installed per user or by the packager, which serves either backend. `Window.Icon` works on X11, the backend a Wayland session gets by default.


### Emoji glyphs require system emoji-font fallback on Linux

**Symptom:** `⭐` (U+2B50) renders as a missing-glyph box on CachyOS even though `⚙` (U+2699) and `🖥` (U+1F5A5) work.

**Cause:** Different emoji codepoints have different system-font coverage. U+2B50 is in the Symbols block but commonly rendered via emoji presentation; some Linux systems lack the matching emoji font.

**Fix:** For nav icons, prefer `★` (U+2605, BLACK STAR) over `⭐` — basic Unicode Dingbats block, supported by Inter and most system fonts directly without emoji fallback.

### `XDG_SESSION_TYPE` names the session, not the backend the application runs on

**Useful for diagnostics:** `Environment.GetEnvironmentVariable("XDG_SESSION_TYPE")` returns `"wayland"` / `"x11"` / `"tty"` etc. on systemd-logind systems. Logging it on Linux startup makes bug reports self-identify the session type.

⚠ **It does not say which backend Avalonia chose.** In a Wayland session `UsePlatformDetect()` runs the application on X11 under Xwayland: with `XDG_SESSION_TYPE=wayland`, `WAYLAND_DISPLAY` and `DISPLAY` all set, `TryGetPlatformHandle()?.HandleDescriptor` was `"XID"`. Measured on Avalonia 12.1.3 and .NET 10 under WSL 2, Ubuntu 26.04.1, in a headless GNOME Shell 50.1 session, in three runs, the session type set by the harness as a display manager sets it. Log the descriptor beside the session type: `"XID"` is the X11 backend, and the Wayland backend gives none, as the measurement behind the entry on the AT-SPI bus under the Wayland backend printed on 12.1.3.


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

- **What covers a window** cannot be asked over X11 there. Run the application on [a display of its own](ai-drivable-ui.md#5-writing-a-harness), where every window is an X11 one.
- **The work area of each monitor** is in `_GTK_WORKAREAS_D0`, with the workspace's number for the 0, four numbers a monitor, which mutter writes beside the other. Avalonia reads that one first, so `Screen.WorkingArea` in the application is right where `_NET_WORKAREA` is not. Read in its source at 12.2.2.

Both failings were met on GNOME on Wayland in October 2026, and not reproduced here; `_GTK_WORKAREAS_D0` is read in the two sources and not measured.

### A nested X server takes `xdotool`'s input without touching the desktop, and the AT-SPI tree still answers from it

**Symptom:** A harness that drives an application with `xdotool` on the desktop's own display moves the person's pointer and types into whatever has their keyboard.

**Cause:** A nested X server takes the X server's test input that `xdotool` sends without touching the desktop's pointer or keyboard, and drives the application through X11's input path. Xephyr shows a window; Xvfb, which shows none, should do the same, though only Xephyr was driven. The accessibility tree answered for the application on the nested display, found by its process id, and the rows found there gave coordinates that the nested display's test input landed on. That the AT-SPI bus is the session's, not the display's, is the likely reason, inferred and not traced. The nested display has no window manager, so a window lookup through `_NET_CLIENT_LIST`, which only a window manager keeps, has nothing to find, and nothing gives the window keyboard focus.

**Fix:** Start the application on a nested display and send its test input there. Find the window through AT-SPI by the application's process id, or walk the X tree for `_NET_WM_PID`, as `xdotool search --pid` does. Focus it with `xdotool windowfocus` before sending keys.

Measured once on Avalonia 12.1.3 on Linux, on a nested Xephyr display, not reproduced here: 120 drag-selections, each checked in the list and in what Ctrl+C copied, the rows' coordinates from the tree landing where they should on every one. A break leg stopped each drag one row short of its target: both drags, up and down, were reported wrong, each missing exactly that row in the list and in the copy, and the run exited 1.

### On an X display whose GLX renderer is llvmpipe, Avalonia logs an `Error` and carries on

**Symptom:** A harness that fails a run on any logged error fails on an X display whose GLX renderer is llvmpipe, a nested Xephyr display among them, though the application keeps running. `Avalonia.OpenGL` logs at `Error`: `Unable to initialize GLX-based rendering: Avalonia.OpenGL.OpenGlException: Renderer 'llvmpipe (LLVM 19.1.7, 256 bits)' is blacklisted by 'llvmpipe'`.

**Cause:** Avalonia refuses llvmpipe as a GLX renderer and logs the refusal as an error. The application then kept running: it laid out its rows, whose rectangles read through AT-SPI, and took drags and Ctrl+C. That it falls back to software rendering is Avalonia's documented behaviour, inferred here; its pixels on that display were not captured.

**Fix:** Start the application in software rendering for a run on such a display. Its log then held no error.

Measured once on Avalonia 12.1.3 on Linux, on a nested Xephyr display, not reproduced here: with software rendering, no error among the 757 log entries of a 120-drag run.

### On the Wayland backend, an application is not on the AT-SPI bus

**Symptom:** An application started with `UseWayland()` raises `Opened` on its window, and no AT-SPI client finds it: it is not among the desktop's applications, so nothing reaches its peers over AT-SPI. The same application on the X11 backend, which `UsePlatformDetect()` chooses on Linux, is on the bus with its window. Measured on Avalonia 12.1.3 under GNOME Shell 50.1, run headless with a virtual monitor: a window holding a button and a check box, started with `UsePlatformDetect()`, under Xwayland, and with `UsePlatformDetect().UseWayland()`, on Wayland itself, three runs of each. A client polling libatspi for 20 seconds found the first every time and the second never, and `Avalonia.FreeDesktop.AtSpi` was loaded when the first window opened and not when the second did.

**Cause:** Only the X11 backend starts the bridge. In the source at 12.1.3, `Avalonia.X11` is the one project that references `Avalonia.FreeDesktop.AtSpi`, and nothing under `src/Avalonia.Wayland` mentions it. `UsePlatformDetect()` chooses X11 on Linux, under a Wayland session too, and only `UseWayland()`, or `UseWaylandWithFallback()` where the Wayland backend can start, chooses Wayland.

**Fix:** Run the application on the X11 backend wherever it is driven or audited over AT-SPI: under a Wayland session that offers Xwayland, as the measured GNOME session did, it runs through Xwayland, as `UsePlatformDetect()` alone gives it. An application that ships on the Wayland backend, through `UsePlatformDetect().UseWayland()` or `UsePlatformDetect().UseWaylandWithFallback()`, can leave that last call out when its harness starts it, as the measurement left out `UseWayland()`. Measured at 12.1.3 only.

### On the Wayland backend, `Position`, `Topmost` and `Activate()` do nothing, and `Screen.Scaling` is always 1.0

**Symptom:** As the package documents it, not observed at run time: on the Wayland backend, a window does not move when its `Position` is set, does not stay on top with `Topmost`, and is not activated by `Activate()`, and every screen's `Scaling` reads 1.0.

**Cause:** Read in Avalonia.Wayland 12.1.3's package, not observed at run time and not reproduced here. Its documentation lists `WindowBaseImpl`'s `Move`, `SetTopmost`, `Activate`, `PointToClient` and `PointToScreen` as doing nothing, because "Wayland doesn't support" them. `SnapshotScreensImpl` reports a scaling of 1.0, since scaling is per window. `WaylandPlatformOptions` has no `OverlayPopups` and no `RenderingMode`, though `Popup.ShouldUseOverlayLayer` may still keep a popup inside the window, popup by popup, which was not measured. And the assembly holds no `xdg_activation`, so a window cannot ask for attention.

**Fix:** Under the Wayland backend, rely on none of these; scaling is per window.

### Over AT-SPI, a node keeps the children it was first asked for

**Symptom:** A client asks a `ListBox` for its children and gets the same nodes for good, one for each row realised when it first asked. A scroll that recycles those rows' containers renames each node after the row its container holds now, in the order the list first answered them, and a node whose container holds no row answers `ListBoxItem`: scrolled from line 1 to line 145, its eleven children read `Line 155` down to `Line 145`, and scrolled back to line 1, `Line 2` to `Line 11` and `ListBoxItem`. A row realised in a container the list did not have when first asked never appears among its children, so a list first asked before its items were set answers one panel, its template's `Border`, for good, though the rows can still be reached by walking down from that panel. A `ComboBox` lists its items as its children only if it was first asked while open; first asked while closed, it keeps answering its template's root after it opens. Measured on Avalonia 12.1.3 under GNOME Shell 50.1, run headless with a virtual monitor, the application under Xwayland, read through libatspi 2.60: a list filled three seconds after its window opened, and asked before that, still answered one panel 13 to 15 seconds after it was first asked, three runs of three, and clearing libatspi's cache and finding the list again from the desktop changed nothing; the scroll to line 145, seven runs of seven, and back to line 1, three of three.

**Cause:** Read in the bridge's source at 12.1.3. `AtSpiNode` caches a node's children at the first request, inside the application, so the first client to ask fixes the answer for every client. It refreshes them only when the peer raises `ChildrenChanged`, which a list's or a combo's peer raises only when its own visual children change, and a list's rows are its panel's children, never the list's. A selection container answers with its realised selection items, or, with none, with its template's root. The bridge keeps one node per peer, and a recycled container keeps its peer, so a cached node names whichever row its container holds now, and, when it holds none, the container's class name. UI Automation on Windows asks the peer afresh at every step, so the same peer is right there, which hides the problem from anybody testing on Windows first.

**Fix:** Give the list a peer that tells the bridge when its rows change: a `ListBoxAutomationPeer` subclass that calls `InvalidateChildren()` from the list's `ContainerPrepared` and `ContainerClearing`, posted to the dispatcher once per pass, since a page realises dozens of rows at once. Measured: a client that asked before the rows saw them once they were prepared. For a combo, search the application's tree for its items after opening. Each has a `select` action, which measured selected the item in the combo; since the bridge keeps one node per peer, an item is the same node wherever a search finds it.

### Over AT-SPI, a list that had rows when first asked has no scroll bars in the tree

**Symptom:** A list whose rows existed when it was first asked lists those rows as its children and nothing else: no `scroll bar` is anywhere in the application's tree, and no node offers `Value`. So nothing reads or sets that list's scroll position over AT-SPI. A list first asked before it had rows answers its template's `Border` instead, as the entry above says, and a scroll bar is among that panel's descendants. Measured as the entry above.

**Cause:** A node whose peer offers `ISelectionProvider` lists only its selection-item descendants, when it has any, and drops everything between: the scroll bars, and the `ScrollViewer` whose own scroll provider works. The list's own `ScrollPattern` answers nothing, as the entry on it above says. Read in the bridge's source at 12.1.3.

**Fix:** Surface the bars from a parent. Give the control that hosts the list a peer whose `GetChildrenCore` appends the `ScrollBar` peers found under the list's `ScrollViewer`, and that calls `InvalidateChildren()` once the list's template is applied. The bridge gives each bar `Value`, and writing half the vertical bar's maximum scrolled a 300-line list to its 145th line. Do it off Windows only: UI Automation's control view already shows the bars under the list, since the template parts between them are not control elements, so surfacing them would list them twice, which was not measured. Measured on Windows, in Windows Sandbox: a list's children in the control view were its realised rows and its `PART_VerticalScrollBar`.

⚠ **A write leaves the bar behind,** for the reason [the entry on setting a `ScrollBar`](#setting-a-scrollbar-through-automation-leaves-it-behind-its-scrollviewer-for-good) gives. Measured: after the application scrolled the list back to line 21, the bar still answered 5500, over AT-SPI and in the application. After writing a bar, read the position from the rows, never from the bar.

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

### Under X11 on GNOME, a window moved and resized together is clamped against its old size

**Symptom:** Setting a window's `Position` and its size together, to place it in the bottom third of the work area, leaves it higher than asked. Measured under GNOME Shell 50.1, run headless with a virtual monitor, on Avalonia 12.1.3: in a work area 768 tall from y 32, a window 639 tall, asked to move to y 544 at a height of 256, landed at y 161, the work area's bottom less its old height.

**Cause:** Avalonia sends a move at once and a resize at the next layout pass, so the move arrives first, in whichever order the two are set; read in its source at 12.1.3. Mutter keeps a window inside the work area against the size it has when the move arrives. No headless test sees it: the headless platform has no window manager to clamp anything.

**Fix:** Set the size, call `UpdateLayout()`, then set the `Position`; or set the `Position` again in `Resized`. Measured: either way, the same window landed at y 544.

### `WindowState` changes after a window's bounds on Win32 and can change before them on X11, so "the last bounds seen while `Normal`" saves the maximised ones

**Symptom:** An application that remembers where its window was, by recording its position and size whenever `WindowState` is `Normal`, reopens at the size of the screen after it was closed maximised. Or it was corrected for that on one platform, by going back to the bounds before the last ones, and then reopens somewhere the window never was on the other.

**Cause:** Avalonia keeps no bounds to restore to, and the two platforms report in opposite orders. On Win32 the bounds come first: `WM_MOVE` raises `PositionChanged`, then `WM_SIZE` gives the new client size, which lays the window out, and only then changes the state, so the maximised bounds are seen while `WindowState` still reads `Normal`. Read in the source at 12.1.3, `src/Windows/Avalonia.Win32/WindowImpl.AppWndProc.cs`, where `WM_SIZE` calls `Resized` before `WindowStateChanged`, and `Position` is whatever `GetWindowRect` answers; so a window being minimised raises `PositionChanged` at -32000,-32000 while it still reads `Normal`. On X11 the state is a window property of its own, and it can change before the position and the size do. Measured under openbox on Avalonia 12.1.3, not reproduced here; the order under mutter was not traced.

⚠ **A time limit alone does not mend it.** On X11, a window restored maximised opens `Normal` and is maximised later: 80 ms later on an idle machine, nearly a second on a busy one. Measured in the same environment.

**Fix:** Judge the bounds themselves, whatever `WindowState` says: bounds that fill the working area are never the normal ones, and neither is a position of -32000. Record nothing between asking for `Maximized` at a restore and the window getting there. When a maximise arrives, also drop the records made a moment before it that share its place or its size, because the two can arrive as separate events, and the record between them holds the one at the other's old value and fills nothing. A limit on how old those records may be, 500 ms in the application measured, keeps the size of a window that had been standing in the working area's corner. A window its user sized by hand to fill the working area is not recorded either, so it goes back to the size before that.

Measured on Avalonia 12.1.3, not reproduced here: the fix on X11, under openbox, and in one run on a GNOME desktop, under mutter with the application on Xwayland, where a window closed maximised saved its normal 820 × 560. On Win32 the wrong save was measured, 5136 × 1408 kept for a window of 820 × 560 after a maximise through UI Automation, and the fix was only tested against events fed in Win32's order; no minimise was tried there.

Measured here since on Win32, on Avalonia 12.1.3 in Windows Sandbox, nine windows of 820 × 560 at (140, 100), three each maximised and minimised by setting `WindowState`, by the title bar's own message and by `ShowWindow`. A handler that stored the bounds while the state read `Normal` stored (-8, -8) and 4080 × 1040 on a maximise, and (-32000, -32000) on a minimise, 6 of 6 each by the message or `ShowWindow`, and kept them after the window was restored, when the state again changes last.

⚠ **A test that sets `WindowState` hides the mistake.** Asked that way, the state changes first, and the same handler was right 3 of 3 on each. Drive the title bar, or send `WM_SYSCOMMAND`.

⚠ **Reading later is safer, not safe.** Read in a job posted from the handler, or from a 300 ms timer, with the same test, the bounds were right 18 of 18 each way on Win32; on X11 the state can be later than either, as above, so compare the bounds with the working area there too. In the handler that comparison is not enough alone: the move came before the size 12 of 12, at (-8, -8) with the old 820 × 560, which fill nothing.

⭐ **Checked by [`BNCQ3007`](codequality.md#bncq3007)**, in Bennewitz.Ninja.CodeQuality: a window's position and size kept on a path from a move or a resize, with no read of a screen's area on it, nor of `WindowState` on a part that runs later. A test of the state in the handler does not count.

### A window's bounds read as it closes are the maximised ones, and in `Closed` its position is gone

**Symptom:** An application that saves its window's position and size on the way out reopens as large as the screen after it was closed maximised, in a window that is not maximised. Closed minimised, it reopens where nobody sees it. Saved in `Closed` instead, the window goes back to the screen's top left corner every time.

**Cause:** `Position`, `Width`, `Height` and `ClientSize` are the present ones, and Avalonia keeps no normal bounds beside them. By `Closed` the platform's window is gone, and `Position` answers (0, 0).

**Fix:** Save in `Closing`, or an override of `OnClosing`, and only where `WindowState` is `Normal`. Otherwise save the state and leave the bounds saved before. No change is under way there, so the test is enough, unlike in a move or a resize, as the entry above says.

Measured on Win32 with a window of 400 × 300 at (200, 150), three times each, closed by `Close()` and by `WM_CLOSE`, on Avalonia 12.2.2 and .NET 10:

| The window was | In `Closing` | In `Closed` |
|---|---|---|
| Normal | (200, 150), 400 × 300 | **(0, 0)**, 400 × 300 |
| Maximised, by `WindowState`, by `ShowWindow` or by the title bar's message | (-13, -13), 1440 × 809.5, `WindowState` `Maximized` | **(0, 0)**, 1440 × 809.5 |
| Minimised | (-32000, -32000), 400 × 300, `WindowState` `Minimized` | **(0, 0)**, 400 × 300 |

On 12.1.3 the maximised bounds were read in `Closing` too, 9 of 9.

⭐ **Checked by [`BNCQ3010`](codequality.md#bncq3010)**, in Bennewitz.Ninja.CodeQuality: a window's position and size kept on a path from its `Closing`, with no read of a `WindowState` or a screen's area on it. It does not read `Closed`.

### Avalonia on X11 logs a warning at every start where no session manager runs, and the setting for it does not stop that

**Symptom:** With `SESSION_MANAGER` unset, as on a display of its own with a bare window manager, the log gains a Warning at every start, `SMLib/ICELib reported a new error: …`. A harness that fails a run on any warning fails there. `AVALONIA_X11_USE_SESSION_MANAGEMENT=0` changes nothing.

**Cause:** The connection is opened before the setting is looked at. Read in the source at 12.1.3: `X11PlatformLifetimeEvents`' constructor calls `SmcOpenConnection` and logs its failure, and `EnableSessionManagement`, which that variable sets, is read only when the session manager asks the application to save itself.

**Fix:** Where the launcher builds a clean environment, pass `SESSION_MANAGER` through from the desktop's session: the connection then succeeds, and nothing is logged. The application then registers with the desktop's own session manager, so a logout would ask it too; that is inferred, not measured. On a machine with no session manager, such as a CI runner, expect that one warning by its text; that has not been tried. It is harmless there, with no logout to hear of.

The warning, that the variable does not stop it, and that passing `SESSION_MANAGER` does, were measured on Avalonia 12.1.3 on X11, not reproduced here.

### Under X11, a window's `FrameSize` can be null at `Opened`

**Symptom:** Code that subtracts the frame at `Opened`, to restore a window's outer size, sometimes finds no frame to subtract, and restores the window one title bar taller than it was.

**Cause:** Avalonia raises `Opened` once it has asked for the window to be mapped, without waiting for the window manager's `_NET_FRAME_EXTENTS`, and `FrameSize` is null until they arrive; read in its source at 12.1.3. Measured under GNOME Shell 50.1, run headless with a virtual monitor: null at `Opened` in 8 launches of 10, and known within 200 ms, with a 39-pixel title bar.

**Fix:** Settle an outer size once the frame is known: when `FrameSize` is null at `Opened`, wait for `TopLevel.FrameSizeProperty` to change; Avalonia raises `Resized` then too, by the source. Measured: the change came 123 to 134 ms after `Opened`.

### A window that opens maximised is one frame too large when it is un-maximised, and grows at each session

**Symptom:** An application saves its window's outer size, restores it, and takes the frame off in `Opened`. Closed maximised, opened again and un-maximised, the window is larger than it was by its title bar and borders. It is saved so, and grows each time.

**Cause:** `Width` and `Height` are the client's, and no frame is known before the window is shown. In `Opened` a maximised window has no normal size to correct, and code that gives up there never corrects it. Un-maximised, it takes the uncorrected size as its client's.

**Fix:** Keep the size that was asked for, and correct it once `WindowState` is `Normal` **and** `ClientSize` is that size. Drop the pending correction when anything else sizes the window.

⚠ **Neither the state nor the frame alone is enough.** Un-maximising reports the state first, then `FrameSize`, then `ClientSize`. Between the last two, the one less the other is nonsense: -607 × -214 on Windows.

Measured with 820 × 560 asked for:

| | In `Opened` | Un-maximised, outer | The order |
|---|---|---|---|
| Windows, 12.2.2, 3 of 3 | `Maximized` | 833 × 595.5 | state, position, `FrameSize`, `ClientSize` |
| X11 under GNOME Shell 50.1, 12.1.6 and 12.2.2, 3 of 3 each | `Normal`, with no frame yet | 820 × 599 | state, `FrameSize`, `ClientSize` |
| X11 under openbox, 12.1.6, not reproduced here | | 822 × 585 | state, `FrameSize`, `ClientSize`, position |

The fix was measured under openbox alone, 5 of 5, not reproduced here. There a maximised window's frame was not the normal one, 0 × 19 against 2 × 25, so a frame read while the window is maximised does not serve either; on Windows and GNOME the two were the same.

---

## .NET 10 / build

### Two-token CLI flags need explicit index advance in args parser

**Symptom:** `--culture en-US --showInstallBanner` parses `en-US` but not `--showInstallBanner` (because the loop re-scans `en-US` and trips on something).

**Cause:** Naive `foreach (var arg in args)` can't consume an extra arg for two-token flags.

**Fix:** Index-based loop with manual advance:

```csharp
for (var i = 0; i < args.Length; i++)
{
    switch (args[i].ToLowerInvariant())
    {
        case "--culture":
            if (i + 1 >= args.Length) { ... break; }
            var value = args[++i];   // advance past consumed value
            // ... process value
            break;
    }
}
```

### `CultureInfo.GetCultureInfo(name, predefinedOnly: true)` is the strict gate

**Symptom:** Naive culture validation accepts arbitrary BCP-47 codes (`xx-XX`, `not-a-real-code`) because .NET's "any culture is valid" fallback is permissive.

**Fix:** Pass `predefinedOnly: true` (added in .NET 6). Throws `CultureNotFoundException` for cultures not in the OS's predefined list.

```csharp
try
{
    var ci = CultureInfo.GetCultureInfo(name, predefinedOnly: true);
    if (ci.IsNeutralCulture) return false;   // also reject "en" alone
    return true;
}
catch (CultureNotFoundException) { return false; }
```

### Initialise debug-flag parsing BEFORE Serilog if any flag affects culture or logging itself

**Symptom:** A `--culture` flag is parsed but doesn't take effect, or a `--debug-help` log line is silently dropped.

**Cause:** `LocalizationService.ApplyCulture` runs early in `Program.Main` (before any UI). If `DebugFlags.Initialize` runs AFTER it, the flag value isn't available. Also, Serilog logs emitted from `Initialize` are dropped because the pipeline isn't configured yet.

**Fix:** Two-phase split:

```csharp
DebugFlags.Initialize(args);                          // parse only, no logs
LocalizationService.ApplyCulture(DebugFlags.CultureOverride);
// AppDomain handler + Serilog ConfigureLogging here
DebugFlags.LogActiveFlags();                          // flush deferred warnings
```

### Avalonia's build starts a telemetry process that can outlive the build and hold its folder

**Symptom:** A git worktree, or a build folder, cannot be removed after a build that has long ended.

**Cause:** The `Avalonia.BuildServices` package, which every project that takes Avalonia has, runs a task before each compile, and the task starts a collector process. Elsewhere that process kept a worktree for three quarters of an hour after its build.

**Fix:** Set `AVALONIA_TELEMETRY_OPTOUT=1` for the builds that a script or CI starts.

⚠ **The variable is not always heeded.** By the package's own README at 12.0.0, it is ignored where every Avalonia licence found on the machine is one that requires telemetry, as a Community or a trial licence does. With no licence at all it is heeded.

The process that stayed was measured elsewhere, not reproduced here; the task and when it runs were read in the package's targets at 12.0.0.

## Testing

### A headless fixture can press a REAL key — key bindings are testable

**Symptom:** Key-binding coverage gets written off as untestable, on the assumption that pressing a key needs a desktop session or synthetic input nobody wants in CI.

**Cause:** The assumption is simply wrong. `Avalonia.Headless`'s `HeadlessWindowExtensions.KeyPressQwerty(topLevel, PhysicalKey, RawInputModifiers)` raises the key through **the same input stack the desktop uses**. No sandbox, no synthetic input, no desktop taken.

**Fix:** Press the key.

```csharp
window.KeyPressQwerty(PhysicalKey.KeyC, RawInputModifiers.Control);
```

⭐ **What decides whether a chord is reachable is the DATA CONTEXT, not the key.** A binding on a control whose view binds a single interface is testable, because a fake can implement it. A binding on a view needing a 23-parameter view model still cannot be pressed — so the testability of a shortcut is a fact about the view model's surface, which is worth knowing before writing the view.

Two that go with it:

- ⛔ **The command under a `KeyBinding` is asked `CanExecute` BEFORE it is invoked.** A fake command answering `false` records nothing, however perfectly the chord is bound — so the test passes its own setup and proves nothing.
- ⚠ **Assert the MODIFIER, not just the key.** A gesture written `"C"` instead of `"Ctrl+C"` parses, builds and binds. The negative case is the one worth writing.

### A headless `KeyPressQwerty` presses a key and never releases it, and a button acts on Space as it is released

**Symptom:** A fixture focuses a `ToggleButton` with `Focus(NavigationMethod.Tab)` and calls `window.KeyPressQwerty(PhysicalKey.Space, RawInputModifiers.None)`. The toggle never checks, and nothing throws.

**Cause:** `KeyPressQwerty` raises the key's press alone. Inferred, not read in the source: a `Button`, and a `ToggleButton` with it, acts on Space at the key's release. A `KeyBinding` runs on the press, so the entry above holds, and its `Ctrl+C` needs no release.

**Fix:** Follow the press with its release.

```csharp
window.KeyPressQwerty(PhysicalKey.Space, RawInputModifiers.None);
window.KeyReleaseQwerty(PhysicalKey.Space, RawInputModifiers.None);
```

Measured on Avalonia 12.1.3 with Avalonia.Headless 12.1.3 and Semi.Avalonia 12.1.0.1, headless on Linux with Skia, not reproduced here: Space toggled nothing until the release was added; with it, Space checked and then unchecked each of four toggles a keyboard reaches.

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

⛔ **`await Task.Yield()` is what leaves the session's thread, and the fixture needs it twice over.** Without it, the rest of the method, and xUnit's start of the next test, run on the session's thread, for the reason the entry below gives. The check then reads the UI thread on that thread, where it passes whatever the isolation, and the first `[AvaloniaFact]` waits for the thread it is on, so the run never ends. `ConfigureAwait(ConfigureAwaitOptions.ForceYielding)` does not do it, though its name says so: it makes an await yield when the task has *already finished*, and a running task still finishes on the session's thread, with the rest of the method attached to it.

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

⭐ **Checked by [`BNCQ3004`](codequality.md#bncq3004)**, in Bennewitz.Ninja.CodeQuality: a headless test assembly, one with `[AvaloniaTestApplication]`, an `[AvaloniaFact]` or `[AvaloniaTheory]` test, or a call to `Dispatch`, that does not state its isolation, and, under `PerAssembly`, one with no assembly fixture that dispatches, itself or through one helper. The two shapes the second ⚠ above names are checked too: [`BNCQ3005`](codequality.md#bncq3005) reports a null test of `Application.Current` that chooses between running work inline and posting it, and [`BNCQ3006`](codequality.md#bncq3006) a converter that reads the application's theme variant.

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

⭐ **Checked by [`BNCQ3011`](codequality.md#bncq3011)**, in Bennewitz.Ninja.CodeQuality: a call to Avalonia's own `Dispatch` whose body returns a task with no value, a `Func<Task>` handed on included.

### A headless test that blocks on `HeadlessUnitTestSession.Dispatch` can hang the run, depending on test order

**Symptom:** A test run never ends. CI's test step hangs until the job is cancelled, on some operating systems and not others, while every test passes locally. Microsoft.Testing.Platform's `--timeout` does not end it. A stack dump shows a test thread blocked in `GetResult` on a dispatch's task, and no thread in the session's loop.

**Cause:** Read in the source at 12.1.3, and unchanged at 12.1.6.

- **The dispatch's task finishes on the session's own thread.** `DispatchCore` (`src/Headless/Avalonia.Headless/HeadlessUnitTestSession.cs`) makes its `TaskCompletionSource` with no options, so not with `RunContinuationsAsynchronously`. It completes that source on the session's one consumer thread, which `StartNew` starts on the default scheduler to loop over `queue.Take`.
- **So code after an `await` can run on that thread.** That covers the rest of a test that awaits a dispatch or returns its task, and xUnit's start of the next test.
- **A wait there waits on itself.** If code on that thread waits for another dispatch, it waits on the only thread that could run it.
- **`[AvaloniaFact]` and `[AvaloniaTheory]` are such waits by construction.** `AvaloniaTestCase.Run`, in `Avalonia.Headless.XUnit`, waits for its test with `GetAwaiter().GetResult()`, to keep xUnit's limit on concurrency, as its comment says. So after any fixture or test that awaits a dispatch and does not leave the session's thread, the next such test hangs the run, and none of your own code blocks.
- **Test order decides whether it happens.** A blocking test hangs only when it follows an async one, in the order xUnit v3 picks. On xUnit v3 4.0 that order comes from IDs derived from the assembly's path, so a checkout at another path runs another order, and a worktree at the CI runner's path reproduces CI's. On 3.2.2, which `Avalonia.Headless.XUnit` 12.1.3 needs, that holds only within a class: the classes go by `UniqueID.GetHashCode()`, which .NET draws afresh for every process, so each run has an order of its own, and `--seed` does not fix it.

**Fix:** Await the dispatch, and never block on it. Make the test `async Task`, and its helpers with it. Where the assembly has an `[AvaloniaFact]` or `[AvaloniaTheory]`, follow every awaited dispatch, in a fixture or in a test, with `await Task.Yield()`, as the fixture in the entry above does. Returning the dispatch's task is no way out there: it hangs the next such test as awaiting it does.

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

⭐ **Checked by [`BNCQ3002`](codequality.md#bncq3002)**, in Bennewitz.Ninja.CodeQuality: `Wait`, `Result`, `GetAwaiter().GetResult()`, `Task.WaitAll` or `Task.WaitAny` on the task a `Dispatch` call returns, or on a local that holds it. **And by [`BNCQ3008`](codequality.md#bncq3008)**: a test or a fixture that ends on the session's thread, in an assembly that has an `[AvaloniaFact]` or `[AvaloniaTheory]`.

### A headless drag is a hover unless each move carries the button

**Symptom:** A fixture drags across a `SelectableTextBlock` with `MouseDown`, `MouseMove` and `MouseUp`, and nothing is selected.

**Cause:** `HeadlessWindowExtensions.MouseMove` takes the buttons held from its `modifiers`, which default to none. A move without `RawInputModifiers.LeftMouseButton` is a hover, even between a `MouseDown` and a `MouseUp`, and `SelectableTextBlock` extends its selection only while the left button reads pressed. A press at the start of "Hello headless world" and a move to its end selected nothing without the modifier, and the whole string with it.

**Fix:** Pass the held button in every move of a drag.

```csharp
window.MouseDown(start, MouseButton.Left);
window.MouseMove(end, RawInputModifiers.LeftMouseButton);
window.MouseUp(end, MouseButton.Left);
```

⚠ Press where the control draws. A press below the one line of a stretched `SelectableTextBlock` does not reach it, for the reason in the entry on a row whose `Background` is null.

Measured on Avalonia 12.1.3, headless with Skia and the Fluent theme.

### Raising `MenuItem.ClickEvent` does not toggle a checkable menu item

**Symptom:** A headless test raises `Click` on a check or radio `MenuItem` with `RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent))`, and reads `IsChecked` as it was. The item's command runs.

**Cause:** The toggle lives in `DefaultMenuInteractionHandler.Click(IMenuItem)`, which flips `IsChecked`, or for a radio item sets it, and only then calls `item.RaiseClick()`. `MenuItem`'s own class handler for `ClickEvent`, `OnClick`, only runs `Command`. Read with a decompiler in Avalonia 12.1.2's `Avalonia.Base` and `Avalonia.Controls`, not reproduced here.

**Fix:** Choose the item as a person would. Open each menu above it with `IsSubMenuOpen = true`, focus the item and assert that `Focus()` returned true, then press Enter on the window: the handler's `KeyDown` for `Return` calls `Click(item)`. Assert afterwards that the menu closed, so that the Enter is known to have reached the item.

### A headless click can land where the control used to be

**Symptom:** A fixture's `MouseDown` and then `MouseUp` at a `Button`'s centre does nothing, and nothing throws. The button is the same instance, attached and enabled, and its command can execute. Sometimes it shows `IsPressed` after the press and no click follows; sometimes the press never reaches it.

**Cause:** `HeadlessWindowExtensions` delivers every input, `MouseDown`, `MouseUp`, `MouseMove`, `MouseWheel` and `KeyPress`, through `RunJobsOnImpl`, which runs the dispatcher's queued jobs and renders before and after the input. A layout still pending when the fixture measured its target runs before the press, or between the press and the release, and a `Button` clicks on release only if the release point still hits it. In the case measured, a tab header was laid out again as its file finished loading, and the close button moved under the pointer.

**Fix:** Let the view settle before measuring where to click. Wait on whatever changes the layout, not a fixed number of pumps, or measure again right before each press. The same goes for a scroll in a virtualised list whose page is fetched off the UI thread, where the rows can hold still across a pump while the fetch is in flight: wait until the view model and the list agree.

Measured on Avalonia 12.1.3 with Avalonia.Headless 12.1.3 and Semi.Avalonia 12.1.0.1, with the cause read in the source at 12.1.3, `HeadlessWindowExtensions` lines 171 to 195, not reproduced here: 9 runs of 10 failed alone, the button showing pressed and then no click; with the fixture waiting for the file to finish loading before measuring the target, none of 20 did.

### Under Semi, a `SplitView`'s pane slides open, so a measurement right after it opens reads it part way

**Symptom:** A headless fixture opens a `SplitView`'s pane, pumps the dispatcher and measures inside it, and reads the pane narrower than `OpenPaneLength`. A layout check then finds children escaping a column a few pixels too narrow, in some runs and not others.

**Cause:** The pane slides open rather than appearing at its full width. Whether the slide comes from Semi's theme or from Avalonia's template was not established.

**Fix:** Wait for the pane's `Bounds.Width` to reach `OpenPaneLength` before measuring inside it.

Measured on Avalonia 12.1.3 with Avalonia.Headless 12.1.3 and Semi.Avalonia 12.1.0.1, headless on Linux, not reproduced here: with Semi's `SplitView` in `DisplayMode="Overlay"` and `OpenPaneLength="440"`, twelve openings measured after two pumps of `RunJobs()` and `ForceRenderTimerTick()` and a wait of 10 to 36 ms read the pane, its `PART_PaneRoot` and a `Border` in it, at 374 to 439 wide; after about half a second of pumping, at 440 every time. A layout-overflow check then read children escaping a column 3 to 6 px too narrow, in 2 suites of 5.

### A class handler on `Window.WindowOpenedEvent` sees every window shown, and nothing a test can read sees a window built and never shown

**Symptom:** A test needs to know which windows the code under test opened, or that it built none.

**Cause:** `Window.WindowOpenedEvent` is raised for every window shown, and a class handler on it hears each one. A window constructed and never shown raises nothing that a test can read, short of replacing the windowing platform.

**Fix:** Record the windows shown with a class handler on `Window.WindowOpenedEvent`, registered before the code under test runs and disposed after it. Where a test must know that a window was built and not shown, the code has to build it through something the test can replace; Avalonia offers no way to see it.

Measured on Avalonia 12.1.3 and .NET 10, headless on Windows 11, not reproduced here.

### A headless application's lifetime cannot be set once it is set up, so code that reads the main window is tested only where no application was set up

**Symptom:** Code that finds the running application's main window through its `ApplicationLifetime` cannot be handed a main window in a headless test. The only path a test can take is the one with no application.

**Cause:** The headless application's lifetime cannot be set once the application is set up, and `AvaloniaLocator`, which would swap in another application, is private API, as the entry on render tiers under *Virtualization / perf* says.

**Fix:** Have the code take the main window, or something that answers it, from its caller, so the line that reads the lifetime is the only one no test reaches. Test the path with no application where no headless session has set one up; under `PerAssembly` isolation that is outside the headless assembly, for the reason the entry on `PerTest` isolation gives. This fix is advice, not measured.

Measured on Avalonia 12.1.3 and .NET 10, headless on Windows 11, not reproduced here.

### Headless, a window's storage provider answers every picker at once with nothing, and a test cannot replace it

**Symptom:** A test that opens a file or folder picker from a headless window gets nothing back, at once, whatever options it passed, and cannot pick a folder at all.

**Cause:** The window's storage provider is `NoopStorageProvider`. It cannot pick a folder, and it answers every picker at once with nothing, whatever its options. A test cannot put another in its place: `TopLevel` takes its provider from `AvaloniaLocator`, which is private API, or from the platform, and `IStorageProvider` is `[NotClientImplementable]`.

**Fix:** Build a picker's options in a step of their own, which a test reads, and keep the call that opens the picker with them as small as it can be, since only its code guards that it passes them.

Measured on Avalonia 12.1.3 and .NET 10, headless on Windows 11, not reproduced here.

### Headless, a popup opens in its window's overlay layer, which only a theme gives a window, so with no theme a tooltip throws

**Symptom:** A headless test that loads no theme opens a tooltip, and it throws `Unable to create IPopupImpl and no overlay layer is found for the target control`.

**Cause:** The headless platform opens a popup in its window's overlay layer unless `OverlayPopups` is false, and a window has an overlay layer only under a theme. With `OverlayPopups` false, each popup opens in a `PopupRoot`, a top level of its own, as on the desktop platforms.

**Fix:** Load a theme in a test that opens a popup, or turn `OverlayPopups` off. Either way, a tooltip and a flyout take the application's theme variant and follow each change of it while open, and one opened from inside a `ThemeVariantScope` that requests `Dark` stays dark through the application's changes, in the overlay and in a top level alike.

Measured on Avalonia 12.1.3 with Semi.Avalonia 12.1.0, headless, not reproduced here.

### In a headless test a tooltip opens on the real clock, and takes the next click

**Symptom:** A test clicks one control and then another beside it, and on a slow machine the second click does nothing. On a fast one it passes.

**Cause:** Read in the source at 12.2.2. A control repainted under the pointer arms its tooltip, so a click arms the tip of what it clicked. 400 ms later by the real clock, `ToolTip.ShowDelay`, the next job the dispatcher runs opens it, whether or not the test ever yielded. It opens in the window's overlay, 20 pixels below the pointer, and a press there finds the tip and not the control under it.

**Fix:** Turn the service off in the test application's `Initialize`. It is inherited, so one setter reaches every control:

```csharp
Styles.Add(new Style(x => x.Is<Window>()) { Setters = { new Setter(ToolTip.ServiceEnabledProperty, false) } });
```

`ToolTip.GetTip` and a tip opened in code still work. To guard it without a wait, move the pointer onto a button with a tip and a `ShowDelay` of 0, and assert that `IsPointerOver` is true and `ToolTip.GetIsOpen` false.

Measured on Avalonia 12.1.6 and 12.2.2 under Fluent, Simple and Semi, headless with Skia, on Windows and Linux, alike, with a click on a toggle that has a tip and one on a button 30 pixels below:

| Between the two clicks | The service on | The service off |
|---|---|---|
| nothing | the second click arrives | it arrives |
| 600 ms, with no `MouseMove` before the first press | **the tip is open, and the click is lost** | it arrives |
| 600 ms, with a `MouseMove` before each press | it arrives: the press stops the timer that the move started, and the repaint starts no other | it arrives |

⚠ The last row does not save a test whose pointer rests somewhere before it presses.

### Headless without Skia, every character is one width, so text wraps where the application's does not

**Symptom:** A headless test of wrapping or trimming fails on a layout the application never shows, or passes on one it never has.

**Cause:** With `UseHeadlessDrawing` left true and no `UseSkia()`, the headless platform hands out a font of its own for every family (`HeadlessFontManagerStub`, read in the source at 12.2.2), and as measured, each character of it is as wide as the font's size.

**Fix:** For any test that depends on how wide a text is, set up `UseSkia()` with `UseHeadlessDrawing = false`. Give it a font of its own too, such as Avalonia.Fonts.Inter, named in the test's styles: the default font is the machine's, and the widths go with it.

Measured on Avalonia 12.1.6 and 12.2.2, with the default font at a size of 12:

| | Without Skia | Skia, Windows | Skia, Linux |
|---|---|---|---|
| Ten `i` | 120 | 30 | 34 |
| Ten `W` | 120 | 113 | 119 |
| "will it fit in here", wrapped at 130 | 3 lines | 1 line | 1 line |

### A `StreamGeometry` can't be read back, so a test asks it for a point

**Symptom:** A test means to check which way an arrow points. `ToString()` gives `Avalonia.Media.StreamGeometry`, and no public property holds the figures.

**Cause:** `Geometry.Parse` gives a `StreamGeometry`, which keeps only what the renderer needs.

**Fix:** Ask `FillContains` for a point that only one direction holds. Of `M 0,0 L 10,0 L 10,10 Z`, it said true for (8, 2) and false for (2, 8). Where you make the geometry yourself, `PathGeometry.Parse` keeps its `Figures`, and its `ToString()` gives the path.

Measured on Avalonia 12.1.6 and 12.2.2, headless with Skia, on Windows and Linux, alike.

### A headless frame is `Rgba8888`, so read as `Bgra8888` its red and blue change places

**Symptom:** A pixel test finds blue where the application draws red, while its checks of green, white and grey pass.

**Cause:** The frame `CaptureRenderedFrame()` gives is `Rgba8888`. A `RenderTargetBitmap`, and a `WriteableBitmap` made with no format, are `Bgra8888` on the same machine, so code written for one of those reads the frame wrong.

**Fix:** Read the order from the bitmap, `ILockedFramebuffer.Format` after `Lock()`, and never assume it. Prove the reader on a window that is pure red.

Measured on Avalonia 12.1.6 and 12.2.2, headless with Skia, on Windows x64 and Linux x64, alike: a red window's first pixel was the bytes 255, 0, 0, 255.

### A `PrintWindow` capture of an Avalonia window is solid black, and reports success, without `PW_RENDERFULLCONTENT`

**Symptom:** `PrintWindow(hwnd, hdc, 0)` returns true, `GetLastError` answers 0, and every pixel of the capture is black. Nothing says the capture failed, so a check that compares colours compares black.

**Cause:** Not traced. By default on Windows, Avalonia draws a window through ANGLE on Direct3D 11, and `PrintWindow` without `PW_RENDERFULLCONTENT` copies none of what it draws. The black is written: a bitmap filled with another colour beforehand comes back black in every pixel. A window drawn by Avalonia's own software renderer, or composed as a redirection surface, was not measured.

**Fix:** Pass `PW_RENDERFULLCONTENT` (2), and check the pixels anyway, against a colour the window is known to draw, since the failed capture reports success and leaves no pixel untouched. `PW_CLIENTONLY | PW_RENDERFULLCONTENT` (3) captures exactly the client area, drawn at the bitmap's origin: 360 × 260 of a 376 × 299 window.

Measured on Avalonia 12.1.3 with the Fluent theme and the default `Win32PlatformOptions`, in Windows Sandbox: every capture without the flag was black, three in each of two runs, once with the host's GPU shared and once with only Windows' software adapter, the Basic Render Driver, on which ANGLE drew through WARP; every capture with it held the window's own client colour exactly where the client is. In the first run, one capture of each kind was taken with another window covering it, with the same results.

---

## When in doubt

- The codebase uses **compiled bindings** + **[ObservableProperty]** + **CTK source generators** wherever possible. Hand-rolled `INotifyPropertyChanged` should be a last resort.
- `dotnet build -warnaserror` and `dotnet test` both pass on a clean tree. If your change breaks either, fix it before shipping.
- `dotnet publish -c Release -r win-x64` is the trim canary. New code paths should pass that without warnings — see TRIMMING.md. A library has no publish of its own: root it in a trimming test app, as in *Trim safety* above.
- Boot the published binary at least once before declaring work done. The SkiaSharp use-after-free in this codebase's history would have been caught by a 5-second smoke run.
