# Virtualization

Adding a lesson? Start at the root, [Avalonia gotchas](../avalonia-gotchas.md).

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
