# Build and startup

Adding a lesson? Start at the root, [Avalonia gotchas](../avalonia-gotchas.md).

### XML-comment double-dash (`--`) breaks AXAML

**Symptom:** Build fails with `Avalonia error AVLN1001: An XML comment cannot contain '--'`.

**Cause:** XML 1.0 disallows `--` inside `<!-- ... -->`. Easy to hit when writing comment text that mentions a CLI flag (`--showAllNew`).

**Fix:** Reword to avoid the literal `--`. e.g. "the showAllNew flag" instead of "the `--showAllNew` flag".

### A height or a width of `Auto` does not build, and `NaN` is what says it

**Symptom:** `Height="Auto"` on a control, or a style's setter with `Value="Auto"`, fails to build with `AVLN1000: The input string 'Auto' was not in a correct format.`

**Cause:** `Width` and `Height` are plain numbers whose default, `NaN`, means "as the content asks". `Auto` belongs to a `Grid`'s row and column definitions, not to a control's size.

**Fix:** Leave the property out. Where a style must undo a size another style gives, set it to `NaN`: a `Border` styled 40 high went back to its content's 17.

Measured on Avalonia 12.1.6 and 12.2.2, in a build on Windows, and headless through the runtime loader on Windows and Linux, alike.

### A constructor that calls `AvaloniaXamlLoader.Load(this)` leaves every `x:Name` field null

**Symptom:** A `NullReferenceException` at the first use of a named control. The build is clean, and the control is on the screen.

**Cause:** The fields are set by the `InitializeComponent()` that Avalonia's generator writes for the view, which loads the markup and then finds each name. `AvaloniaXamlLoader.Load(this)` loads the markup alone, so a constructor that calls it alone sets none.

**Fix:** Call `InitializeComponent()`. `this.GetControl<T>("Name")` finds the control after either.

Measured on Avalonia 12.2.2 and .NET 10, headless on Windows, with one view of each kind: after `Load(this)` the field was null and `GetControl` found the control, and after `InitializeComponent()` the field held it. The same on 12.1.6, headless on Linux, not reproduced here.

⚠ **An `InitializeComponent()` written by hand is called in place of the generated one**, whose parameter is optional, so a constructor that looks right may still load the markup alone. Older templates wrote that method. Delete it.

⭐ **Checked by [`BNCQ3012`](../codequality.md#bncq3012)**, in Bennewitz.Ninja.CodeQuality: a view that calls `Load(this)`, never the generated method, and uses a field nothing it wrote sets.

### Two-token CLI flags need explicit index advance in args parser

**Symptom:** `--culture en-US --showInstallBanner` parses `en-US` but not `--showInstallBanner` (because the loop re-scans `en-US` and trips on something).

**Cause:** Naive `foreach (var arg in args)` can't consume an extra arg for two-token flags.

**Fix:** Index-based loop with manual advance:

```csharp
for (var i = 0; i < args.Length; i++)
{
    switch (args[i].ToLowerInvariant())
    {
        case "--culture":
            if (i + 1 >= args.Length) { ... break; }
            var value = args[++i];   // advance past consumed value
            // ... process value
            break;
    }
}
```

### `CultureInfo.GetCultureInfo(name, predefinedOnly: true)` is the strict gate

**Symptom:** Naive culture validation accepts arbitrary BCP-47 codes (`xx-XX`, `not-a-real-code`) because .NET's "any culture is valid" fallback is permissive.

**Fix:** Pass `predefinedOnly: true` (added in .NET 6). Throws `CultureNotFoundException` for cultures not in the OS's predefined list.

```csharp
try
{
    var ci = CultureInfo.GetCultureInfo(name, predefinedOnly: true);
    if (ci.IsNeutralCulture) return false;   // also reject "en" alone
    return true;
}
catch (CultureNotFoundException) { return false; }
```

### Initialise debug-flag parsing BEFORE Serilog if any flag affects culture or logging itself

**Symptom:** A `--culture` flag is parsed but doesn't take effect, or a `--debug-help` log line is silently dropped.

**Cause:** `LocalizationService.ApplyCulture` runs early in `Program.Main` (before any UI). If `DebugFlags.Initialize` runs AFTER it, the flag value isn't available. Also, Serilog logs emitted from `Initialize` are dropped because the pipeline isn't configured yet.

**Fix:** Two-phase split:

```csharp
DebugFlags.Initialize(args);                          // parse only, no logs
LocalizationService.ApplyCulture(DebugFlags.CultureOverride);
// AppDomain handler + Serilog ConfigureLogging here
DebugFlags.LogActiveFlags();                          // flush deferred warnings
```

### Avalonia's build starts a telemetry process that can outlive the build and hold its folder

**Symptom:** A git worktree, or a build folder, cannot be removed after a build that has long ended.

**Cause:** The `Avalonia.BuildServices` package, which every project that takes Avalonia has, runs a task before each compile, and the task starts a collector process. Elsewhere that process kept a worktree for three quarters of an hour after its build.

**Fix:** Set `AVALONIA_TELEMETRY_OPTOUT=1` for the builds that a script or CI starts.

⚠ **The variable is not always heeded.** By the package's own README at 12.0.0, it is ignored where every Avalonia licence found on the machine is one that requires telemetry, as a Community or a trial licence does. With no licence at all it is heeded.

The process that stayed was measured elsewhere, not reproduced here; the task and when it runs were read in the package's targets at 12.0.0.
