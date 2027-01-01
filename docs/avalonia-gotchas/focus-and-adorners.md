# Focus and adorners

Adding a lesson? Start at the root, [Avalonia gotchas](../avalonia-gotchas.md).

### A focus ring is built once, when keyboard focus arrives, so a `FocusAdorner` a style varies by state goes stale

**Symptom:** A control whose theme gives it one `FocusAdorner` and another under a state, as a `ListBoxItem` theme with a second ring under `^:selected`, keeps the ring it had when focus arrived: Space selects the row and the ring stays the first one, and so it does when Space deselects it. Semi's own `ToggleButton` goes stale both ways. Its theme sets a solid ring under `^:checked`, yet after Space checks the toggle the ring is still the unchecked one; focus moved away and back while it is checked builds the solid ring, and that ring stays after Space unchecks it.

**Cause:** Read in Avalonia's source at 12.1.3, `Control.cs` lines 392 to 436: `OnGotFocus` builds the ring only when focus arrives by Tab or by a direction key, from the control's `FocusAdorner` where that is set and otherwise from the adorner layer's default; it sets `AdornerLayer.AdornedElement` on the ring and adds it to the window's adorner layer, and `OnLostFocus` removes it. Nothing builds it again when `FocusAdorner` changes, `OnPropertyChanged` handling only `Bounds`. So a setter that changes `FocusAdorner` while the control has focus changes the template the next ring is built from, not the ring on screen. And setting a pseudo-class by hand builds no ring at all, so a test that reads a ring that way measures nothing.

**Fix:** Build one ring, and vary a property it reads from the control it adorns. In the fix measured, a `FocusAdornerTemplate` holds a `Border` whose `BorderBrush` is `{Binding $self.(AdornerLayer.AdornedElement).(local:Ring.Brush)}`, a compiled binding, which built with no warning; `Ring.Brush` is an attached `IBrush`, registered on a static class through the overload of `RegisterAttached<Visual, IBrush?>` that takes the owner's type, and set by the control's styles or bound to its data. To replace a ring a theme varies by state, as Semi's `ToggleButton`'s, give the application's styles a pair, `ToggleButton` and `ToggleButton:checked`, each setting `FocusAdorner` to that one ring, from one keyed `FocusAdornerTemplate` resource. Inferred, not measured: the `:checked` half is needed, since a plain style sets at `Style` priority, below the theme's conditional setter at `StyleTrigger`.

Measured on Avalonia 12.1.3 and Semi.Avalonia 12.1.0.1, dark variant, headless on Linux with Skia drawing, not reproduced here, each case in a process of its own after a full rebuild. Focus was given by `Focus(NavigationMethod.Tab)`, the state changed by real key presses or by the item's data, and after each change the ring adorning the control was read from the adorner layer, its identity, type, classes, brush and the brush's opacity, with the frame's pixels. In a `ListBox` in `Multiple` and `Toggle` mode, the row's ring was the same object, still the unconditional lime, after Space selected the row, 2,176 lime pixels and no magenta, and so after Space deselected it and after its data changed. Semi's `ToggleButton`, focused while unchecked, drew Semi's default ring, `AdornerLayerBorderBrush` `#54A9FF` at an opacity of 0.4; after Space checked it, the ring was the same object, with no `Solid` class and none of 420 pixels near-white, each channel 240 or more, in the toggle's outer 2 px. Focus moved to another button and back while it was checked built a new ring, of class `Solid`, `#F9F9F9` from `AdornerLayerSolidBorderBrush` through `SemiColorText0`, 393 of 420 near-white, which stayed when Space unchecked it, 392 of 420. The bound ring followed every change, selected, deselected, a colour the data asked for and selected again, the same adorner object throughout and all 2,176 of its pixels the new colour each time, and a `Border` subclass that binds its own `BorderBrush` in code, when `AdornerLayer.AdornedElement` changes on it, did the same. The application's pair beat Semi's ring: focus returned to a checked toggle drew the application's, with no `Solid` class, 808 px of its colour, and it followed Space both ways. Read in Semi's source at `v12.1.0.1`: `Controls/ToggleButton.axaml` lines 73 to 79 set `FocusAdorner` under `^:checked`, and the only other ring Semi varies by state is `SplitButton`'s, in `Controls/SplitButton.axaml` lines 149 to 155, under `^:checked` on its inner `Button`, which a `ToggleSplitButton` would meet, not measured. Not measured either: a ring in a theme that declares `x:DataType`, a ring `Border` that takes Semi's `AdornerLayerBorder` theme, and a virtualising list.

⭐ **Checked by [`BNXQ1015`](../xamlquality.md#rules)**: a `FocusAdorner` setter under a state that can change while the control has focus, in its selector or in a style it is nested in. The fix above is silent, one keyed ring set both plainly and under the state. Measured here for the rule on 12.1.3, headless under Simple: a ring given under `:checked`, or under a class, was not put on a focused toggle that took the state, and one given under `:focus`, `:focus-visible` or `:focus-within` was the ring built. The plain half of the fix has to be for the type alone: the same keyed ring given to a class, or under `:disabled`, left a toggle checked under focus without it. A ring an application inherits from a theme outside the scanned markup, as Semi's `ToggleButton`'s, it does not see.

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

⭐ **Checked by [`BNXQ1016`](../xamlquality.md#rules)**: an adorner's root whose left or top margin is negative. Measured here for the rule on 12.1.3, headless under Simple, a ring around a 40 px control in an ancestor that clips 4 px outside it: with `Margin="-4"` on the root only the left and top edges were drawn; with the margin on a child of a `Panel`, with `AdornerLayer.IsClipEnabled="False"`, with `Margin="0,0,-4,-4"` and with `Margin="4"`, all four were. A 10 px badge aligned to a corner with a margin of -4 over it was drawn whole, so a root aligned or sized that way is named in `Skipped`. A margin the root's theme gives it, as Fluent's default ring takes one from a resource, is not decided.

### An adorner added to the layer by hand outlives its control, and any adorner is still drawn over a control that is hidden

**Symptom:** An overlay put on a control, a badge or a highlight, stays on the screen when the control, or a panel around it, is hidden. And one added with `AdornerLayer.GetAdornerLayer(control).Children.Add(adorner)` stays in the layer once the control is gone from the window, where `IsEffectivelyVisible` answers true for it.

**Cause:** Read in the source at 12.2.2: the layer lays an adorner out by the adorned control's bounds and position and never asks whether that control is visible. A hidden control keeps [the bounds it was last arranged at](layout.md#a-hidden-control-keeps-the-bounds-it-was-last-arranged-at-and-so-does-every-child-of-a-hidden-parent). For a control that has left the window there is no position, so the adorner is drawn at a scale of nothing, but it is still a child of the layer, and it holds the control.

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
