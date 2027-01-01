# Logging

Adding a lesson? Start at the root, [Avalonia gotchas](../avalonia-gotchas.md).

### `LogToTrace()`, the project template's default, writes Avalonia's warnings nowhere on Linux

**Symptom:** Binding errors, and every other warning Avalonia logs, appear nowhere: not on stdout, not on stderr, not in any file. A UI run or a harness can come back green over a broken binding or a failed lookup. In the case found, the application's `Program.BuildAvaloniaApp` ended in `.LogToTrace()`, so a UI smoke run meant to catch XAML lookup failures after its namespaces were renamed could not have seen them.

**Cause:** Read in the source at 12.1.3, `src/Avalonia.Controls/LoggingExtensions.cs`: `LogToTrace(level = Warning, areas)` is `LogToDelegate(s => Trace.WriteLine(s), level, areas)`. Measured: with no debugger attached, `Trace.Listeners` holds only a `DefaultTraceListener` whose `LogFileName` is empty, so `Trace.WriteLine` goes nowhere. Not measured: on Windows the same listener writes through `OutputDebugString`, which only an attached debugger or DebugView sees.

**Fix:** Route Avalonia's log to wherever the application logs. `LogToTextWriter` or `LogToDelegate` will do if a string is enough; if the level matters, use an `ILogSink` of your own, as the next entry says. Set the sink before Avalonia loads `App.axaml`, or have it hold what comes first. `Logger.Sink` is set while the `AppBuilder` is configured, which is before `App.Initialize`. If the application's own log is configured only in `OnFrameworkInitializationCompleted`, events raised before then land nowhere unless the sink holds them. That timing point is inferred from the start-up order, not measured.

Measured on Avalonia 12.1.3 and .NET 10, headless on Linux, not reproduced here: a probe bound a `TextBlock` with `new ReflectionBinding("NoSuchProperty")` to a `DataContext` of `new object()`, showed a `Window` around it and called `Dispatcher.UIThread.RunJobs()`, under each route in a process of its own. A sink of the probe's own on `Logger.Sink` received a `Warning` in the `Binding` area from the `TextBlock`, with the template `An error occurred binding {Property} to {Expression} at {ExpressionErrorPoint}: {Message}` and its values, so the error is raised. Under `LogToTrace()` the process printed nothing but the probe's own two lines. Under `LogToTextWriter(Console.Out)` it printed the error, in the line the next entry shows.

In a running application, on Linux under GNOME on Wayland with the application under Xwayland, the sink the next entry describes logged 352 warnings on its first run that had always been raised and never seen: 351 binding warnings that a value is null, from 13 bindings in a list's row template, once for each of 27 rows, as the last entry of this section explains, and one about a font installed on that machine. A `Tag="{ReflectionBinding $self.NoSuchPropertyForTheSmokeRun}"` planted on the main window built green, and the UI run, which reads the application's log and fails on a lookup Avalonia could not complete, failed on the warning it raised; with the binding removed and the application rebuilt, the run passed. Measured on Avalonia 12.1.3, not reproduced here.

⭐ **Checked by [`BNXQ1012`](../xamlquality.md#rules)**: a `{ReflectionBinding …}`, and a `{Binding}` that `x:CompileBindings="False"` makes one. Measured here for the rule on 12.1.3: a path the `x:DataType` does not hold is refused in a compiled binding and loads in either of these. Whether a plain `{Binding}` compiles depends on the project's MSBuild default, which no markup scan reads. The `LogToTrace()` call itself is C# start-up code, which no markup scan reads either.

### `LogToTrace`, `LogToTextWriter` and `LogToDelegate` all drop the level

**Symptom:** Every event Avalonia logs reaches the callback as one plain string. An Error cannot be told from a Warning, and nothing can be filtered or raised by severity downstream.

**Cause:** Read in the source at 12.1.3: all three set `Logger.Sink = new StringLogSink(callback, level, areas)`, and `src/Avalonia.Base/Logging/StringLogSink.cs` formats `[area]`, the template with each value inlined in quotes, and the source in parentheses. It never writes the level. Measured: the line `LogToTextWriter` printed in the probe of the entry above carries none.

```text
[Binding]An error occurred binding 'Text' to 'NoSuchProperty' at 'NoSuchProperty': 'Could not find a matching property accessor for 'NoSuchProperty' on 'System.Object'.' (TextBlock #56680499)
```

A cosmetic difference, read and measured: the overload with property values writes `[Binding]An error…` with no space after the bracket, and the overload without values writes `[area] ` with one.

**Fix:** Implement `ILogSink`, `bool IsEnabled(LogEventLevel, string area)` with `Log(level, area, source, template)` and `Log(level, area, source, template, params object?[] values)`, and assign it to `Logger.Sink`. Each `LogTo*` extension assigns `Logger.Sink` too, so the last assignment wins. Read in the source at 12.1.3, `src/Avalonia.Base/Logging/Logger.cs`: `Logger.TryGet` returns null unless `Sink.IsEnabled(level, area)` says yes, so a sink that answers false below Warning formats nothing for those events. The templates are Serilog-shaped, `{Property}`, so a Serilog-backed sink can pass the template and its values straight through and keep them structured.

In the case measured, the sink is built to write from Warning up into the application's Serilog log: the level kept, the area as the entry's `SourceContext`, `Avalonia.Binding`, the template and its values passed through, and the control that raised the event appended by type and, where it has one, by name. It holds the events that come before the application's log exists, at most 1,000 and a count of the rest, and releases them in order once the log is configured. It asks for the logger at each write rather than capturing it, since a Serilog logger bound when the sink is built, before the log is configured, writes nowhere. Thirteen headless tests held it, each seen to fail against one of four deliberate breaks of it; with `IsEnabled` answering no to every level, nine failed, among them one in which a binding error Avalonia itself raised reaches the sink through Avalonia's own `Logger`. The tests check the values and the control in the message as rendered, not in the log's file. In a running application it logged the warnings the entry above counts.

Measured on Avalonia 12.1.3 and .NET 10 on Linux, headless but for the running application, with the causes read in the source at 12.1.3, not reproduced here.

### A compiled binding through a null intermediate logs "Value is null" for every binding on every container where it is null

**Symptom:** A row template whose bindings all run through one property of the row's item, `Line`, which is null by design while a page is shorter than the page size, logs a warning for every binding on every empty or not-yet-filled container:

```text
WRN Avalonia.Binding An error occurred binding X to Line.Y.Value at Line: Value is null.
```

These stay unseen until Avalonia's log reaches a file at all, as the first entry of this section says.

**Cause:** Read in the source at 12.1.3, `src/Avalonia.Base/Data/Core/BindingExpression.cs`: a node's error is logged before the value is cleared and the fallback published, so a `FallbackValue` cannot silence it; only the source node's `ShouldLogErrors` decides. Read too, `src/Avalonia.Base/Data/CompiledBindingPath.cs`: a compiled path carries `acceptsNull` on its property elements, which a null-conditional path compiles to.

**Fix:** Make a nullable step `?.`, as `Line?.Y.Value`. Then give any value-type target without a converter a `TargetNullValue`, or the warning moves rather than goes. A `Nullable<T>` target, such as a `bool?`, takes the null as it is: read here in `TypeUtilities.AcceptsNull` at 12.1.3, not measured.

```xml
Text="{Binding Line?.LineNumber.Value}"
IsVisible="{Binding Line?.ShowIndicator.Value, TargetNullValue=False}"
```

Measured on Avalonia 12.1.3 and .NET 10 on Linux, not reproduced here. In the running application, under GNOME on Wayland with the application under Xwayland, 13 bindings in a row template logged 351 such warnings in one run, once for each of 27 rows, and about 800 of each across 15 harnesses that draw rows. A headless fixture that draws an empty slot beside a filled one, with Avalonia's log captured, failed with exactly the application's 13 warnings. With every path made `Line?.Y.Value`, one was left: an `IsVisible`, a `bool` with no converter, reported that it could not convert the null the path now yields. The other twelve logged nothing: six run through converters that answer null, with no colour, `Normal` or a fallback icon; four bind text, formatted text or an automation name; and two sit inside a `MultiBinding`, a negated path `!Line?.X.Value` among them. `TargetNullValue=False` on the `IsVisible` binding turned the fixture green. In the running application the log went from 373 entries, 352 of them warnings, to 22 entries with one, about a font installed on that machine. A UI run that fails on any entry from Avalonia, but those about a font installed on the machine, failed on 27 entries with one binding put back to `Line.LineNumber.Value`, and passed with it restored.

⭐ **Checked by [`BNXQ1020`](../xamlquality.md#rules)**: a compiled path that steps through a property its type declares nullable, written without `?.`, and a path that may yield a null onto a property that takes none, with no converter and no `TargetNullValue`. Measured here for the rule on 12.1.3, headless: a `TargetNullValue`, a converter or a `StringFormat` quiets a step through a null no more than a `FallbackValue` does, a `bool?` takes the null as it is, and a `bool` or a `double` logs it. A property compiled without nullable annotations is named in `Skipped`.
