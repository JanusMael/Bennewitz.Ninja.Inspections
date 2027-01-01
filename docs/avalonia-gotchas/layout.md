# Layout

Adding a lesson? Start at the root, [Avalonia gotchas](../avalonia-gotchas.md).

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

### `IsVisible="False"` collapses to zero space inside `StackPanel`

This one is GOOD — it's how the nav-tree icon column hides on sub-items without leaving an indent. Documented here so contributors don't reach for `Visibility=Collapsed` (WPF idiom) which doesn't exist in Avalonia.

```xml
<!-- Hides the icon column AND collapses width to zero -->
<TextBlock Text="{Binding Icon}"
           IsVisible="{Binding IsTopLevel}"
           Width="18" />
```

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

⭐ **The statically-decidable half of this is [`BNXQ1004`](../xamlquality.md#rules)** — a control declaring a `MinHeight`/`Height` larger than the FIXED `Grid` row or column it sits in. The rule stops there on purpose: a `*` row resolves against its siblings and `Auto` against content, so neither is knowable from markup, and whether anything clips depends on a container type a scan cannot identify once a consumer's own control is involved. Everything in this entry beyond that one check is why the prose stays.

⭐ **The fix above has a check of its own, [`BNXQ1008`](../xamlquality.md#rules)** — a control that asks for no size, in a fixed row or column of no size, with nothing hiding it. Measured on 12.1.3, such a `Button` is arranged 0 tall and stays in the automation tree, and a `TextBox` there is arranged at its theme's minimum over its neighbours. A row whose size is bound, as a collapsing pane's usually is, is named in the rule's `Skipped` rather than decided.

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
