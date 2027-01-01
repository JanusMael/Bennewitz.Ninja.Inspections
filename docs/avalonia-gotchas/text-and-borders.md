# Text and borders

Adding a lesson? Start at the root, [Avalonia gotchas](../avalonia-gotchas.md).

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

⭐ **Checked by [`BNXQ1026`](../xamlquality.md#rules)**: every gradient in markup with its points in pixels, a transform that does more than move it and no `TransformOrigin`, whatever it fills.

⚠ One point in the middle of a soft gradient may not tell right from wrong. Compare a second one near its edge.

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

⭐ **Checked by [`BNXQ1025`](../xamlquality.md#rules)**: a font on a window, or in a style for one, where no markup in the scan defines the theme's key.

Measured on Avalonia 12.1.6 and 12.2.2, headless with Skia, on Windows and Linux, alike but for the fonts, with popups in the window's overlay and, under Fluent and Semi, in a root of their own. The face was read from the glyphs:

| Under | Flyout, context menu, tooltip | Drop-down | In a `ThemeVariantScope` |
|---|---|---|---|
| Fluent, Simple | the theme's font | the window's | the window's |
| Semi | the theme's font | the window's | the theme's font |
| any of them, with its key redefined | the window's | the window's | the window's |

⚠ **A test reads the face, not the property,** which still names a font that was not found: `TextLayout.TextLines`, each line's `ShapedTextRun`s, and `GlyphRun.GlyphTypeface.FamilyName`.
