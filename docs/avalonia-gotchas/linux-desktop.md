# Linux desktop

Adding a lesson? Start at the root, [Avalonia gotchas](../avalonia-gotchas.md).

### Emoji glyphs require system emoji-font fallback on Linux

**Symptom:** `⭐` (U+2B50) renders as a missing-glyph box on CachyOS even though `⚙` (U+2699) and `🖥` (U+1F5A5) work.

**Cause:** Different emoji codepoints have different system-font coverage. U+2B50 is in the Symbols block but commonly rendered via emoji presentation; some Linux systems lack the matching emoji font.

**Fix:** For nav icons, prefer `★` (U+2605, BLACK STAR) over `⭐` — basic Unicode Dingbats block, supported by Inter and most system fonts directly without emoji fallback.

### `XDG_SESSION_TYPE` names the session, not the backend the application runs on

**Useful for diagnostics:** `Environment.GetEnvironmentVariable("XDG_SESSION_TYPE")` returns `"wayland"` / `"x11"` / `"tty"` etc. on systemd-logind systems. Logging it on Linux startup makes bug reports self-identify the session type.

⚠ **It does not say which backend Avalonia chose.** In a Wayland session `UsePlatformDetect()` runs the application on X11 under Xwayland: with `XDG_SESSION_TYPE=wayland`, `WAYLAND_DISPLAY` and `DISPLAY` all set, `TryGetPlatformHandle()?.HandleDescriptor` was `"XID"`. Measured on Avalonia 12.1.3 and .NET 10 under WSL 2, Ubuntu 26.04.1, in a headless GNOME Shell 50.1 session, in three runs, the session type set by the harness as a display manager sets it. Log the descriptor beside the session type: `"XID"` is the X11 backend, and the Wayland backend gives none, as the measurement behind the entry on the AT-SPI bus under the Wayland backend printed on 12.1.3.

### On an X display whose GLX renderer is llvmpipe, Avalonia logs an `Error` and carries on

**Symptom:** A harness that fails a run on any logged error fails on an X display whose GLX renderer is llvmpipe, a nested Xephyr display among them, though the application keeps running. `Avalonia.OpenGL` logs at `Error`: `Unable to initialize GLX-based rendering: Avalonia.OpenGL.OpenGlException: Renderer 'llvmpipe (LLVM 19.1.7, 256 bits)' is blacklisted by 'llvmpipe'`.

**Cause:** Avalonia refuses llvmpipe as a GLX renderer and logs the refusal as an error. The application then kept running: it laid out its rows, whose rectangles read through AT-SPI, and took drags and Ctrl+C. That it falls back to software rendering is Avalonia's documented behaviour, inferred here; its pixels on that display were not captured.

**Fix:** Start the application in software rendering for a run on such a display. Its log then held no error.

Measured once on Avalonia 12.1.3 on Linux, on a nested Xephyr display, not reproduced here: with software rendering, no error among the 757 log entries of a 120-drag run.

### Avalonia on X11 logs a warning at every start where no session manager runs, and the setting for it does not stop that

**Symptom:** With `SESSION_MANAGER` unset, as on a display of its own with a bare window manager, the log gains a Warning at every start, `SMLib/ICELib reported a new error: …`. A harness that fails a run on any warning fails there. `AVALONIA_X11_USE_SESSION_MANAGEMENT=0` changes nothing.

**Cause:** The connection is opened before the setting is looked at. Read in the source at 12.1.3: `X11PlatformLifetimeEvents`' constructor calls `SmcOpenConnection` and logs its failure, and `EnableSessionManagement`, which that variable sets, is read only when the session manager asks the application to save itself.

**Fix:** Where the launcher builds a clean environment, pass `SESSION_MANAGER` through from the desktop's session: the connection then succeeds, and nothing is logged. The application then registers with the desktop's own session manager, so a logout would ask it too; that is inferred, not measured. On a machine with no session manager, such as a CI runner, expect that one warning by its text; that has not been tried. It is harmless there, with no logout to hear of.

The warning, that the variable does not stop it, and that passing `SESSION_MANAGER` does, were measured on Avalonia 12.1.3 on X11, not reproduced here.
