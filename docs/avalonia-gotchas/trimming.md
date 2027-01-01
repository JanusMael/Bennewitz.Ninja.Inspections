# Trimming

Adding a lesson? Start at the root, [Avalonia gotchas](../avalonia-gotchas.md).

The first two entries and the last come from an application's trimmed Release publish. The rest are from the other side. A LIBRARY has no publish of its own, so its trim hazards surface in a consumer's build unless it goes looking for them itself. The `trim` job in [`Bennewitz.Ninja.AppKit`](https://github.com/JanusMael/Bennewitz.Ninja.AppKit/tree/main/trimcheck) is the worked example.

A green build and test run never start the trimmed program. Publish it and start it once before calling a change done:
a native crash at start-up, such as the one in [the entry on `SKSvg`](lifetime.md#sksvg-owns-the-skpicture--disposing-one-disposes-the-other), shows only once the program
runs.

### `JsonArray.Add<T>(T)` is `RequiresUnreferencedCode` — cast to `JsonNode?`

**Symptom:** `IL2026` error in trimmed Release publish: `Using member 'JsonArray.Add<T>(T)' which has 'RequiresUnreferencedCodeAttribute'`.

**Cause:** Overload resolution picks the generic `Add<T>(T)` (which uses reflection at runtime) over the non-generic `Add(JsonNode?)` (safe) when the argument is a concrete `JsonValue` / `JsonObject` (exact match wins over upcast).

**Fix:** Explicit `(JsonNode?)` cast forces the safe overload:

```csharp
// BAD: compiles in Debug, fails trim in Release
arr.Add(JsonValue.Create(s));

// GOOD: forces non-generic Add(JsonNode?)
arr.Add((JsonNode?)JsonValue.Create(s));
```

### `<TrimmerRootAssembly>` for packages that do string-typename reflection on their own internal types

**Symptom:** Suppression silences the build warning but the rooted-by-string types aren't actually preserved by the trimmer; runtime access fails (empty viewer pane, plugin not found).

**Cause:** `[UnconditionalSuppressMessage]` only silences the warning. It doesn't tell the trimmer to keep types alive.

**Fix:** Add `<TrimmerRootAssembly Include="The.Package" />` in the .csproj for any package whose code path includes `Assembly.GetType(string)` + `Activator.CreateInstance` over its own types (Markdown.Avalonia is the example in this codebase).

### The trim analyser never sees compiled XAML — only ILLink does

**Symptom:** A reflection binding in an `.axaml` file builds clean under `-warnaserror` with the trim analyser on, and ships. The first report is an `IL2026` in whichever trimmed publish next reaches it — for a library, a consumer's.

**Cause:** The trim analyser is a Roslyn analyser, so it reads C#. Avalonia's XAML compiler weaves the markup into IL **after** Roslyn has finished, so nothing the analyser runs over contains it. ILLink reads the finished assembly, woven IL included, and maps the warning back to the markup line:

```text
Themes/TrimCanary.axaml(5,29): Trim analysis warning IL2026:
  CompiledAvaloniaXaml.!AvaloniaResources.Populate:/Themes/TrimCanary.axaml(IServiceProvider, Styles):
  Using member 'Avalonia.Markup.Xaml.MarkupExtensions.ReflectionBindingExtension.ReflectionBindingExtension(String)'
  which has 'RequiresUnreferencedCodeAttribute' can break functionality when trimming application code.
  BindingExpression and ReflectionBinding heavily use reflection. Consider using CompiledBindings instead.
```

The canary was a `Styles` file with `x:CompileBindings="False"` and one `{Binding}` in a setter. The build that compiled it printed nothing at all.

**Fix:** An application's trimmed Release publish already reads the woven IL. A library needs a trimmed publish made for it — see the next entry. `AvaloniaUseCompiledBindingsByDefault=true` makes reflection bindings opt-in, which narrows the problem without closing it: `x:CompileBindings="False"` and an explicit `{ReflectionBinding}` still compile.

⭐ **The markup half is checked by [`BNXQ1012`](../xamlquality.md#rules)**: `x:CompileBindings="False"` and `{ReflectionBinding …}`. Whether a plain `{Binding}` compiles depends on the project's MSBuild default, which no markup scan reads, so ILLink stays the backstop either way.

### A library's trim check must ROOT the library, or it passes by deleting what it should check

**Symptom:** A trimmed publish of a test app that references the library reports no warnings, and the library still ships a trim hazard.

**Cause:** ILLink analyses only what it keeps. An app that never calls into the library lets ILLink remove it, and removed code cannot warn. Measured on a library: with its `TrimmerRootAssembly` line deleted, the publish still exited 0, and the three warnings reachable only through that assembly vanished with it.

**Fix:** Microsoft's recommended trimming test app — an executable that references every shipped project and roots each one by **assembly** name — then compare its warnings with a committed baseline:

```xml
<PublishTrimmed>true</PublishTrimmed>
<TrimMode>full</TrimMode>
<TrimmerSingleWarn>false</TrimmerSingleWarn>
<!-- one per shipped project -->
<TrimmerRootAssembly Include="My.Library.AvaloniaUI" />
```

Fail in **both** directions. A new warning is a hazard just added; a missing one means the baseline is stale or ILLink stopped analysing something. Keep at least one expected warning that is reachable only through the rooted code — here, DataGrid's, in the next entry — so a publish that analysed nothing cannot pass. That check is proven the same way: an empty log, an unrooted assembly, a reflection binding in AXAML and a suppressed `Type.GetType` each fail it, and the restored tree passes.

⚠ **`TrimmerSingleWarn=false` is what keeps a dependency's warnings comparable.** At its default, ILLink collapses every warning from a PACKAGE assembly into one `IL2104: Assembly 'Avalonia.Controls.DataGrid' produced trim warnings`, so an update that added a hazard would leave the log unchanged. Warnings from the app's own project references still print one by one.

### `Avalonia.Controls.DataGrid` carries trim warnings of its own

Any trimmed publish that reaches DataGrid reports them, however clean your own code is. On 12.1.0 they are three distinct `IL2070`s in one method, `Avalonia.Controls.Utils.TypeHelper.GetPropertyOrIndexer`, which walks property paths by reflection. At the default `TrimmerSingleWarn` they arrive as a single `IL2104` naming the assembly.

They are the price of referencing DataGrid, not a defect to hunt for in your code. Baseline them rather than suppress them, and re-read the baseline whenever DataGrid's version moves: Microsoft's guidance is explicit that a dependency update can add trim warnings without any API change.

### `#pragma warning disable IL2xxx` silences the analyser, NOT ILLink

**Symptom:** A trim warning is "fixed" with a pragma, the build goes green, and the hazard ships.

**Cause:** A pragma is source-level: it tells the compiler what not to report. ILLink reads IL and never sees it. Measured: `Type.GetType(name)` raises `IL2057` from the analyser — an error, under `TreatWarningsAsErrors` — and builds clean under `#pragma warning disable IL2057`, where ILLink still reports `IL2057` for the same call.

**Fix:** Fix the code. Where the call is genuinely safe, `[UnconditionalSuppressMessage]` is the suppression that is persisted in IL and respected by ILLink too — and, as the `TrimmerRootAssembly` entry above says, it only silences the warning. It keeps nothing alive.

### Without `IsTrimmable`, a `TrimMode=partial` publish leaves a library untrimmed, and nothing says so

**Symptom:** Nothing fails. A consumer publishing with `TrimMode=partial` keeps your assemblies whole.

**Cause:** `<IsTrimmable>true</IsTrimmable>` compiles to `[assembly: AssemblyMetadata("IsTrimmable", "True")]`, and `partial` trims **only** assemblies that carry it. The same property is what switches on trim warnings for the library's own build, so a library without it has not checked itself either. `Bennewitz.Ninja`'s first package releases shipped that way: the package template set neither property, and no build or test noticed.

**Fix:** Set `IsTrimmable` for every shipped project, and assert the mark on the **compiled** assembly rather than in the project file. A property inherited from a `Directory.Build.props` appears in no csproj, and the mark inside the DLL is the only thing a consumer's publish obeys.

### Before 12.2.0, a `TrimMode=partial` publish warns of `Avalonia.DesignerSupport`

**Symptom:** An application published with `TrimMode=partial` and warnings as errors fails, naming `Avalonia.DesignerSupport`, which it never uses.

**Cause:** Up to 12.1.6 that assembly is not marked trimmable, so `partial` keeps it whole, and its code for the designer is analysed.

**Fix:** Avalonia 12.2.0 or later, whose copy carries the mark. Before that, this, which trims that one assembly:

```xml
<TrimmableAssembly Include="Avalonia.DesignerSupport" />
```

**Measured**, one small application published for `win-x64` with .NET 10 and `-warnaserror`:

| `TrimMode` | 12.1.6 | 12.2.2 |
|---|---|---|
| `partial` | **fails**, `IL2104` naming `Avalonia.DesignerSupport` | passes |
| `partial`, with the entry above | passes | passes |
| `link`, or none given | passes | passes |

Elsewhere the same failure ended in `NETSDK1144`, with that assembly's `IL2026`, `IL2072` and `IL2075` listed and nothing said of the entry that was missing.

⭐ **`TrimMode=link` is not the hazard it was.** [AvaloniaUI/Avalonia#16697](https://github.com/AvaloniaUI/Avalonia/issues/16697) reported, on 11.1.0, access violations in a trimmed application as soon as a screen reader or Magnifier asked it for its automation tree. The cause was COM interop, which .NET does not support when trimmed. The issue was closed in October 2024, together with the change that moved Avalonia's Windows automation to generated COM code. Measured here, the application published with `link` on 12.1.6 and on 12.2.2 was read by a UI Automation client on Windows: every button was found, and it ran on until it closed itself. So it did on 12.2.2 with `BuiltInComInteropSupport` set to `true`, which adds .NET's own `IL2026` about COM. A screen reader itself was not tried.
