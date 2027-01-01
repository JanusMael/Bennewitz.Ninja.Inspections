# Window state

Adding a lesson? Start at the root, [Avalonia gotchas](../avalonia-gotchas.md).

### `WindowIcon` size sweet-spot is 64×64 for dialog titlebars

**Symptom:** Titlebar icon looks blurry or aliased when source SVG is rendered at 256×256 and the OS scales down to titlebar size.

**Cause:** OS titlebar icon size is typically 16–32 px. Scaling 256→16 produces aliasing artefacts; scaling 64→16 stays crisp.

**Fix:** Render dialog titlebar icons at 64×64 PNG. For the main window icon (taskbar / dock surfaces), 256×256 is appropriate because those surfaces render larger.

### `Window.Icon` is a no-op on Avalonia's Wayland backend, which a Wayland session does not choose by default

**Symptom:** Setting `Window.Icon = AppIcon.Instance` doesn't change the dock / titlebar / Alt-Tab icon of an application on Avalonia's Wayland backend (CachyOS / COSMIC, modern GNOME, KDE 6, Sway).

**Cause:** The Wayland backend ignores it: in Avalonia.Wayland 12.1.3's package, `WindowImpl.SetIcon` is an empty method, a bare `ret`, and so is `ShowTaskbarIcon`, read here. Wayland compositors read icons via `app_id` → `.desktop` file lookup in `$XDG_DATA_DIRS/applications/`.

⚠ **A Wayland session is not the Wayland backend.** Only `UseWayland()` or `UseWaylandWithFallback()` chooses that backend. In a Wayland session, with `WAYLAND_DISPLAY` and `DISPLAY` both set, `UsePlatformDetect()` runs the application on X11 under Xwayland, and there `Window.Icon` is written: `_NET_WM_ICON` held 1026 values, the 32 × 32 icon set, and was absent from a control run that set none. Measured on Avalonia 12.1.3 and .NET 10 under WSL 2, Ubuntu 26.04.1, in a headless GNOME Shell 50.1 session with its Xwayland, the property read through `libX11`, in two runs and the control. Whether the shell then shows that icon was not measured.

**Fix:** Ship a `.desktop` file template, installed per user or by the packager, which serves either backend. `Window.Icon` works on X11, the backend a Wayland session gets by default.

### On the Wayland backend, `Position`, `Topmost` and `Activate()` do nothing, and `Screen.Scaling` is always 1.0

**Symptom:** As the package documents it, not observed at run time: on the Wayland backend, a window does not move when its `Position` is set, does not stay on top with `Topmost`, and is not activated by `Activate()`, and every screen's `Scaling` reads 1.0.

**Cause:** Read in Avalonia.Wayland 12.1.3's package, not observed at run time and not reproduced here. Its documentation lists `WindowBaseImpl`'s `Move`, `SetTopmost`, `Activate`, `PointToClient` and `PointToScreen` as doing nothing, because "Wayland doesn't support" them. `SnapshotScreensImpl` reports a scaling of 1.0, since scaling is per window. `WaylandPlatformOptions` has no `OverlayPopups` and no `RenderingMode`, though `Popup.ShouldUseOverlayLayer` may still keep a popup inside the window, popup by popup, which was not measured. And the assembly holds no `xdg_activation`, so a window cannot ask for attention.

**Fix:** Under the Wayland backend, rely on none of these; scaling is per window.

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

⭐ **Checked by [`BNCQ3007`](../codequality.md#bncq3007)**, in Bennewitz.Ninja.CodeQuality: a window's position and size kept on a path from a move or a resize, with no read of a screen's area on it, nor of `WindowState` on a part that runs later. A test of the state in the handler does not count.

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

⭐ **Checked by [`BNCQ3010`](../codequality.md#bncq3010)**, in Bennewitz.Ninja.CodeQuality: a window's position and size kept on a path from its `Closing`, with no read of a `WindowState` or a screen's area on it. It does not read `Closed`.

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
