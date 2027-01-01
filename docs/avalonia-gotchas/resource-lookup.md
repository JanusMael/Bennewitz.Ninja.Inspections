# Resource lookup

Adding a lesson? Start at the root, [Avalonia gotchas](../avalonia-gotchas.md).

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

For a theme, the [theme audit](../xamlquality.md#the-theme-audit) reports each key an application redefines that the theme's own reads never see.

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

⭐ **Checked by [`BNXQ1022`](../xamlquality.md#rules)**: every such entry in the markup, however it is taken.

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

### A THEMED resource looked up with a null variant resolves to NOTHING

**Symptom:** A brush token you just added produces a plausible colour that is nonetheless the wrong one, and is identical in light and dark.

`BrushHelper.Resolve` calls `TryGetResource(key, null, out …)`. That is correct for the `LE.*` tokens, which are declared **flat** and documented theme-neutral. Every `App*Brush` is declared inside `ResourceDictionary.ThemeDictionaries` with `Light` / `Dark` children — and a themed key looked up with a **null** variant is not found. The caller then falls back to its hardcoded hex, which is one literal for both themes: precisely the problem the token was introduced to remove, now invisible.

**Fix:** `BrushHelper.ResolveThemed`, which passes `Application.Current.ActualThemeVariant`. Kept as a **separate method** rather than an optional parameter, because an optional parameter is a thing somebody forgets and the failure is silent. A brush looked up once does not follow a later change of theme: see [the entry on a converter's brush](#a-brush-a-converter-looked-up-does-not-follow-the-theme).

⚠ **Off the UI thread, the variant read throws.** `ActualThemeVariant` and `RequestedThemeVariant` check the thread, so `ResolveThemed` called from a converter that a test calls outside a dispatch throws `InvalidOperationException`; `Resources`, `TryGetResource` and `FindResource` do not. Measured on Avalonia 12.1.3, headless on Windows 11, each read twice from a pool thread. ⭐ **Checked by [`BNCQ3006`](../codequality.md#bncq3006)**, in Bennewitz.Ninja.CodeQuality: a converter whose `Convert` or `ConvertBack` reads either, itself, through a helper that reads `Application.Current`, or wherever the application is handed on.

⚠ **This is untestable without a headless app.** In ordinary unit tests `Application.Current` is null or resource-less, so the flat and themed lookups both land on the fallback and both look correct. `AppSeverityThemedLookupTests` installs a themed dictionary whose sentinel colours match no fallback, so the flat lookup fails instead of passing. Canary confirmed: swapping `ResolveThemed` → `Resolve` reddens it, and reddens nothing else in the suite.

⭐ **Checked by [`BNXQ1021`](../xamlquality.md#rules)**: a lookup in compiled code, by a literal key and with no variant or a null one, of a key the scanned markup defines only in a variant's theme dictionary. Measured here for the rule on 12.1.3, headless: such a lookup found nothing in a `Light` or `Dark` dictionary, and found `Default`'s value where there was one. A key only a theme outside the scan defines it cannot see.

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

⚠ **In a window's own markup the same line finds the brush, and keeps it.** On a control the extension asks for that control's variant, and one in a window has the window's as the markup loads, as one below a `ThemeVariantScope` with a `RequestedThemeVariant` has the scope's. A `UserControl` is made before it is in any window, so what works in a window fails once it is moved to a view.

**Fix:** Read a key that varies by theme with `{DynamicResource}`.

⭐ **Checked by [`BNXQ1024`](../xamlquality.md#rules)**: every static reference in the markup to a key it defines only for variants the reference does not search. A key only a theme outside the scan defines it cannot see.

Measured on Avalonia 12.1.6 and 12.2.2, compiled, headless, on Windows and Linux, alike, with the application in `Light` and in `Dark`:

| Where `{StaticResource}` stands | What happens |
|---|---|
| On a control in a view | nothing is set, and **nothing is said** |
| On a control in a window's own markup, as an attribute or a property element, 12.2.2 alone | the variant's brush, which **does not change with the theme** |
| In a window's own markup, in a flyout or a data template, 12.2.2 alone | nothing is set |
| In a setter, of a style or a control theme | `KeyNotFoundException` |
| In a binding's `TargetNullValue` | `KeyNotFoundException` |
| On an element of a control template | `InvalidCastException: Specified cast is not valid.` |
| `{DynamicResource}`, in a setter | the variant's brush |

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
