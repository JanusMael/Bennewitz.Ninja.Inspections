# Lifetime

Adding a lesson? Start at the root, [Avalonia gotchas](../avalonia-gotchas.md).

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
