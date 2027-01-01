# Resource dictionaries

Adding a lesson? Start at the root, [Avalonia gotchas](../avalonia-gotchas.md).

### A `ResourceInclude` of a file whose root is `Styles` is a build error

**Symptom:** Merging a styles file as a dictionary, `<ResourceInclude Source="avares://…/Themes/Controls.axaml" />` in `Application.Resources`, fails the build with `AVLN2000: Resource "avares://…/Themes/Controls.axaml" is defined as "Avalonia.Styling.Styles" type in the "…" assembly, but expected "Avalonia.Controls.IResourceDictionary".`

**Cause:** The XAML compiler resolves the include and checks its root's type against what a `ResourceInclude` loads.

**Fix:** A file whose root is `Styles` goes in `Application.Styles`, by `StyleInclude`; a `ResourceDictionary` goes in `MergedDictionaries`, by `ResourceInclude`. The compiler enforces the split.

Measured on Avalonia 12.1.3, building a compiled application, not reproduced here.

### At run time an application holds no `ResourceInclude`: its merged dictionaries are plain `ResourceDictionary` objects

**Symptom:** A test or a tool looks for a merged file among `Application.Current.Resources.MergedDictionaries` by its URI, as a `ResourceInclude` with a `Source`, and finds nothing, though the application merges it.

**Cause:** Measured: for four `<ResourceInclude Source="avares://…" />` in a compiled application's `Application.Resources`, `MergedDictionaries` held four plain `Avalonia.Controls.ResourceDictionary` objects, with no `ResourceInclude` and no `Source`, each with its file's own keys. Semi's own merged dictionaries read the same way. Inferred, not measured: the XAML compiler puts the included dictionary in the include's place at build time, which fits the `XamlLoadException` a `StyleInclude` built in code throws, in the entry on an unresolvable `avares://` URI.

**Fix:** Read the file's keys from the file, and ask the application for each key.

Measured on Avalonia 12.1.3 with Avalonia.Headless 12.1.3 and Semi.Avalonia 12.1.0.1, headless on Linux, not reproduced here, with a probe printing each merged entry's type, `Source` and key count: 30, 178, 2 and 12 keys, matching the four files.

### A `ResourceInclude` in `ThemeDictionaries` can vanish when a `MergeResourceInclude` brings a dictionary for the same variant

**Symptom:** A dictionary includes its dark palette, `<ResourceInclude x:Key="Dark" Source="Dark.axaml" />` under `ThemeDictionaries`, and merges a file by `MergeResourceInclude` that has a `Dark` theme dictionary of its own. The build is clean, and none of `Dark.axaml`'s keys is found.

**Cause:** A `MergeResourceInclude` is no include at run time. The XAML compiler puts the merged file's content into the including dictionary, before most of what that dictionary holds itself, so the merged file's `Dark` comes first. Of two theme dictionaries for one variant it keeps the first: it adds a later inline `<ResourceDictionary x:Key="Dark">`'s entries to that one, and drops a later `ResourceInclude`. Read in `XamlMergeResourceGroupTransformer` at 12.1.3, and measured.

⚠ **Two dictionaries brought together that share a key throw `ArgumentException` when they load,** where two merged dictionaries would let the last one win.

**Fix:** Include the second file with `ResourceInclude` in `MergedDictionaries`, which keeps it a dictionary of its own, or write the variant's theme dictionaries inline on both sides. The theme audit reads merged files as the compiler does, so a key lost this way is undefined in its report, which lists each theme dictionary dropped from a theme, or from a consumer's `tokens`, with its file, line and variant.

Measured on Avalonia 12.1.3, headless on Windows, each group of files compiled together at run time by `AvaloniaRuntimeXamlLoader.LoadGroup`, and drawn by `DrawnColourTests`.
