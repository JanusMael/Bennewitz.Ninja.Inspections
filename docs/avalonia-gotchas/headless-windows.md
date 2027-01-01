# Headless windows

Adding a lesson? Start at the root, [Avalonia gotchas](../avalonia-gotchas.md).

### With no theme loaded, every `ContentControl` still has a template, so a window shows its content and a button answers Enter and Escape

**Symptom:** A headless test that loads no theme, to stay small, is taken to have nothing in the visual tree and no keyboard behaviour worth testing. In fact a shown `Window` puts its content in the visual tree, and a `Button` whose `IsDefault` or `IsCancel` is set clicks on Enter or Escape. A `TextBox`, which has no template there, still takes focus and typed text.

**Cause:** `ContentControl` has a default template of its own, which holds a `PART_ContentPresenter` (`ContentControl.cs`, lines 47 to 63, at 12.1.3). So every `ContentControl`, a `Window` and a `Button` among them, has a template when no theme gives it one.

**Fix:** A test of a window's content, of focus and typed text, or of a button's default and cancel keys needs no theme. One that measures a size, a colour or a part that a theme supplies needs that theme loaded, as the application loads it.

Measured on Avalonia 12.1.3 and .NET 10, headless on Windows 11 with no theme loaded, not reproduced here.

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

**Cause:** The headless application's lifetime cannot be set once the application is set up, and `AvaloniaLocator`, which would swap in another application, is private API, as [the entry on render tiers](virtualization.md#there-is-no-render-tier-nothing-ports-wpfs-rendercapabilitytier) says.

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
