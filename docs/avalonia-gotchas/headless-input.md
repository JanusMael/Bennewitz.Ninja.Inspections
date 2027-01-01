# Headless input

Adding a lesson? Start at the root, [Avalonia gotchas](../avalonia-gotchas.md).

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

⭐ **Checked by [`BNCQ3013`](../codequality.md#bncq3013)**, off by default: a headless application in a project that never names the service.
