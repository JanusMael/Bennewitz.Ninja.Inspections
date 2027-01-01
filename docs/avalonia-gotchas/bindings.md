# Bindings

Adding a lesson? Start at the root, [Avalonia gotchas](../avalonia-gotchas.md).

### There is no `CommandManager`, so a button stays disabled until its command raises `CanExecuteChanged`

**Symptom:** A button ported from WPF never becomes enabled, although its command would run now.

**Cause:** WPF asks every command again after input and focus changes, through `CommandManager.RequerySuggested`, and many a WPF command only forwards its `CanExecuteChanged` to that event. Avalonia has no such manager: a control asks when its command raises `CanExecuteChanged`, and at no other time measured here.

**Fix:** Raise `CanExecuteChanged` wherever the answer changes. With a view model, let what it depends on raise it, as `[NotifyCanExecuteChangedFor]` and `ReactiveCommand` do.

Measured on Avalonia 12.2.2 and .NET 10, headless on Windows with the Simple theme: a command whose `CanExecute` had begun to answer true left its button disabled after a focus change, the window's `Activate()` and a pointer move. The button was enabled once the command raised the event.

### Binding `ItemsSource` to a computed filtered projection silently unsubscribes the view from collection changes

**Symptom:** A list stops updating on refresh. Items added to the backing `ObservableCollection` never appear; nothing throws and nothing is logged. The filter still works, which makes it look like a data problem rather than a notification one.

**Cause:** `ItemsSource="{Binding Items}"` on an `ObservableCollection` subscribes the view to `INotifyCollectionChanged`, so `Clear()` / `Add()` reach the UI on their own. Change it to a computed projection — `ItemsSource="{Binding FilteredItems}"` where `FilteredItems => ApplyFilter(Items, FilterText)` — and that subscription is gone: the view is now bound to a plain list that the getter rebuilds, and it only re-reads when `PropertyChanged` fires for `FilteredItems`. Mutating `Items` no longer notifies anything the view is listening to.

**Fix:** Raise the projection explicitly after every rebuild of the source collection — including error paths, and including any asynchronous fill that populates a field the filter matches on.

```csharp
private void NotifyFilteredListsChanged()
{
    OnPropertyChanged(nameof(FilteredAgentItems));
    OnPropertyChanged(nameof(FilteredSkillItems));
    OnPropertyChanged(nameof(FilteredCommandItems));
}
```

Call it at the end of the refresh (both the success and the `catch` branch that clears the lists), and again when a lazy per-row fill completes — a filter typed before descriptions have loaded can't match them yet, so the fill has to re-announce.

**Where:** `AgentsSkillsEditorViewModel.NotifyFilteredListsChanged` (with `FillDescriptionsThenNotifyAsync` for the async half); `SettingsGroupEditorViewModel` raises `FilteredEditors` by hand for the same reason. Regression test: `AgentsSkillsFilterTests.RefreshAsync_RaisesFilteredListNotifications`.

**Related:** a two-argument format string cannot be applied with a single-binding `StringFormat` — `{Binding Count, StringFormat={x:Static loc:Strings.SomeFmt}}` fills `{0}` and leaves a literal `{1}` on screen. Format it in the view-model instead (`AgentsSkillsEditorViewModel.FilterSummary`).

### Compiled bindings don't reliably re-evaluate manual `OnPropertyChanged` for getter-only properties

**Symptom:** A computed `bool IsXyz => predicate(this);` property with a manual `OnPropertyChanged(nameof(IsXyz))` notification doesn't update bindings on Linux (and sometimes Windows). Works after a workspace reload but not on first edit.

**Cause:** Possibly an Avalonia compiled-binding subscription quirk; reproduced on CachyOS Linux with the `IsDanger` flag on `EssentialsCardViewModel`. The binding sees `INotifyPropertyChanged.PropertyChanged` events but doesn't re-evaluate the getter consistently.

**Fix:** Convert the computed getter to an `[ObservableProperty]`-backed field set imperatively from the value-changed partial methods:

```csharp
// BAD: computed getter + manual notify
public bool IsDanger => _predicate?.Invoke(this) ?? false;

partial void OnBoolValueChanged(bool? value)
{
    OnPropertyChanged(nameof(IsDanger));   // unreliable on Linux
}

// GOOD: ObservableProperty field + Recompute helper
[ObservableProperty] private bool _isDanger;

private void RecomputeIsDanger()
{
    IsDanger = _predicate?.Invoke(this) ?? false;
}

partial void OnBoolValueChanged(bool? value)
{
    RecomputeIsDanger();   // CTK-generated change pipeline; reliable
}
```

Notes: `[ObservableProperty]`'s setter only raises `PropertyChanged` when the value actually changed (equality-checked), so multiple `Recompute` calls with no change are cheap. Don't forget an initial `RecomputeIsDanger()` at the end of the constructor — without it the flag starts stale (always false) until the first user edit.

### `ShowDialogAgain` (and other `bool`-typed `init`/`get;set;` props) need `INotifyPropertyChanged` for two-way bindings

**Symptom:** A `<CheckBox IsChecked="{Binding ShowDialogAgain}" />` binds to a plain `bool ShowDialogAgain { get; set; }` property and the user's toggle isn't reflected back in the source.

**Cause:** TwoWay bindings need `INotifyPropertyChanged` for the source to be notified-aware. Without it, the binding writes back successfully but doesn't re-fetch on subsequent reads.

**Fix:** Either inherit `ObservableObject` and use `[ObservableProperty]`, or implement the interface manually. For one-shot dialogs where the property is read once after the dialog closes, plain `{ get; set; }` is fine — but be aware that compiled binding behaviour differs.

### Avalonia never asks `IDataErrorInfo`, so a WPF `ValidatesOnDataErrors` binding ports to nothing

**Symptom:** A view model that implements `IDataErrorInfo` and reports an error for a bound property shows nothing on the control, and nothing says why: no binding error, no log entry. Under WPF the same binding with `ValidatesOnDataErrors=True` drew the error template.

**Cause:** Avalonia never asks `IDataErrorInfo`. Read in the `Avalonia` 12.1.3 package: no assembly in it, under `lib/net10.0` or `lib/net8.0`, contains the string `IDataErrorInfo`, and `Avalonia.Base` contains `INotifyDataErrorInfo`.

**Fix:** Port the error to `INotifyDataErrorInfo` where it should show on the control. Where the view shows the message some other way, delete `IDataErrorInfo`, and with it whatever existed only to make WPF ask again, such as a `PropertyChanged` raised again when validity changes.

Measured on Avalonia 12.1.3 and Avalonia.Headless 12.1.3 with Skia, Semi.Avalonia 12.1.0.1 and .NET 10, headless on Linux, not reproduced here: a probe bound a `TextBox`'s `Text`, two-way, to a source that always reports an error for `Text`, and read `DataValidationErrors` after the binding's first read, after the source raised `PropertyChanged` for `Text`, which is what WPF asked again on, and after the box wrote a value back. A source implementing `IDataErrorInfo` gave `HasErrors` false and no errors at all three. One implementing `INotifyDataErrorInfo`, the control, gave true and its message at all three, so data validation is on for `TextBox.Text` in that set-up, and the first source's false means `IDataErrorInfo` is never asked.

⚠ **A leftover can cost more than nothing.** In the case measured, a search box's view model kept the `IDataErrorInfo` of the WPF code it was ported from, and a subscription that raised `PropertyChanged` for the box's text again whenever validity changed, so that WPF would ask for the error again. Under Avalonia the re-raise drew nothing. It also ran inside Rx's `Throttle` delivery, which holds the throttle's lock on its timer's thread, and fed back into the `CombineLatest` above the throttle. A key typed at that moment took the `CombineLatest`'s lock and waited for the throttle's, while the delivery held the throttle's and waited for the `CombineLatest`'s. In the application that freezes the window; in its test suite it was a test host hanging with no message, which a stack dump from `dotnet-stack`, run through `dnx`, named. A fixture that forces the interleaving failed 3 runs of 3 before the re-raise and the interface were removed and passed 3 of 3 after, and the whole suite then ran 8 times without a stall, where it had stalled in 2 of 3 runs that morning. The deadlock is Rx's and the application's, not Avalonia's; it hid in a WPF idiom that silently does nothing. Measured on the same versions, not reproduced here. Its Rx half has been measured here since, alone and with no Avalonia: see [the entry on gates](../exception-resilience.md#an-operator-with-a-gate-delivers-inside-the-lock-its-producer-needs-so-a-slow-subscriber-stops-the-producer).

⭐ **Checked by [`BNXQ1017`](../xamlquality.md#rules)**: a type markup names as an `x:DataType`, or as a data template's `DataType`, that implements `IDataErrorInfo` and not `INotifyDataErrorInfo`. Measured here for the rule on 12.1.3, headless: a control bound to the first had no error, and one bound to the second had it. One declared as the first and given a derived type that implements both had its error too, so a type a scanned one like that derives from is named in `Skipped`. A model shared with a front end that does ask, as WPF does, is reported too.

### A `{Binding}` on a plain CLR property of type `object` puts the binding in it, not the value

**Symptom:** A control's property holds a `CompiledBinding`, and what is drawn is its type's name or nothing. The build is clean.

**Cause:** Only an `AvaloniaProperty` can be bound. For any other property the compiler looks for a setter that takes the binding object itself. A setter that takes `object` does.

**Fix:** Register the property as a `StyledProperty` or a direct one.

Measured on Avalonia 12.2.2 and .NET 10, headless on Windows: a plain property of type `object` held an `Avalonia.Data.CompiledBinding`, where a `StyledProperty` beside it held the value. For a plain property of type `string` the build failed with `AVLN3000`, "Unable to find suitable setter or adder". The same on 12.1.6, headless on Linux, where a property whose type was an interface failed the build too, not reproduced here.

### A `RowDefinition` bound in code throws "Cannot find a DataContext to bind to", and bound in markup it works

**Symptom:** `row.Bind(RowDefinition.HeightProperty, new Binding("Size"))` throws an `InvalidOperationException`, "Cannot find a DataContext to bind to", even with the row in a `Grid` that has a data context.

**Cause:** A `RowDefinition` is not a control and has no `DataContext`. In markup the binding takes the data context around it, by what was measured; the source was not read. In code it has nothing to take one from.

**Fix:** Write the binding in markup, or give the one in code a `Source`.

Measured on Avalonia 12.1.6 and 12.2.2 and .NET 10, headless on Windows, alike on both: `Bind` in code threw with the row in a `Grid` and before it was in one. In markup a `RowDefinition.Height`, by a compiled binding and by a reflection one, and a `ColumnDefinition.Width` each took the value. In code with a `Source`, the height did too, on 12.2.2. `Bind` on a `ColumnDefinition` in code was not run.

### Inside `OnDataContextBeginUpdate`, `DataContext` already reads the new value

**Symptom:** An override of `OnDataContextBeginUpdate` that saves state for the data context being left, keyed by `DataContext`, files it under the one arriving. Bindings on the element have not moved yet: a property bound to `{Binding}` still holds the old value there.

**Cause:** Where in the value store the new value is written before the notifying callback runs was not read. Measured: a timeline from a view over a tab switch read the new view model as `DataContext` and the old one's row heights at the begin callback, then the `DataContext` change notification, then the rows moving, then the end callback.

**Fix:** Keep the data context the state belongs to in a field set at `OnDataContextEndUpdate`, or read a binding's target rather than `DataContext` itself.

Measured on Avalonia 12.1.3 and .NET 10, headless on Linux with Skia, not reproduced here, red in a headless fixture before the fix and green after it.

### A two-way binding whose `ConvertBack` throws loses every edit, and a reflection binding writes the source type's default over it

**Symptom:** A value typed into a control bound through a converter never reaches the view model. Nothing throws: Avalonia logs a `Binding` Warning for each failed conversion and nothing else. Through a `{ReflectionBinding}`, or a `Binding` made in code, the edit also turns the view model's value into `0`, or its type's default. On Avalonia 12.1.3 the value became the default as soon as the binding attached, and again every time the view model changed it.

**Cause:** A converter whose `ConvertBack` throws `NotSupportedException` is the usual way of saying "one way only", and a target that binds two-way by default, such as `TextBox.Text`, does not know. Measured: an edit is written back, `ConvertBack` throws, and the source keeps its value under a compiled binding, or takes its type's default under a reflection one. On 12.1.3 the binding also wrote back whenever the target took the converted value, as it attached and whenever the source changed, so a reflection binding's source held nothing but its default; on 12.2.2 only an edit is written back. Which step writes the default was not read in the source.

**Fix:** Say `Mode=OneWay` on the binding wherever the converter cannot convert back, or have `ConvertBack` return `BindingOperations.DoNothing`, which leaves the source alone. Both measured: the view model kept its value through an edit and took the next one it was given.

Measured on Avalonia 12.1.3 and .NET 10.0.14, headless, on Linux and here on Windows 11, each case twice in its own process with the same result: a `TextBox` bound two-way to an `int` holding 3, through a converter whose `Convert` returns `ToString()` and whose `ConvertBack` throws. At binding time the view model's 3 became 0 and the box showed 0, with a Warning for `'3'` and another for `'0'`. Typing 5 left the view model at 0, with no validation error on the box. Setting the view model to 7 put it back to 0. With `Mode=OneWay`, and separately with a `ConvertBack` that returns `DoNothing`, both measured here only, the view model kept 3 through the edit and the box showed 7 when the view model was set to 7.

Measured again here on Avalonia 12.2.2, headless on Windows 11, with a view model that says when it changes: binding it and setting it to 7 converted nothing back, logged nothing and left it at 3, then 7, under a compiled `{Binding}` and a `{ReflectionBinding}` alike. Typing 5 logged one Warning each time, left the compiled binding's view model at 7 and put the reflection one's to 0, which the box then showed. Setting it to 9 afterwards held under both.

⚠ **The Warning for a failed conversion carries the value twice, so a log that takes Avalonia's Warnings gets text a person typed.** The message holds the value in Avalonia's words and again in the converter's: `Could not convert 'typed-text-2' (System.String) to 'System.Double' using 'ParseConverter': The input string 'typed-text-2' was not in a correct format.` It is written in `UntypedBindingExpressionBase.cs`, lines 351 to 358 for `ConvertBack` and 309 to 316 for `Convert`. The same text typed with no converter, or bound through a `StringFormat`, logs nothing, and the `Property` area logs every value set, typed text included, at Verbose. Measured on Avalonia 12.1.3 and .NET 10, headless on Windows 11, not reproduced here. Where typed text must stay out of a log, an `ILogSink` of your own, as [the entry on the dropped level](logging.md#logtotrace-logtotextwriter-and-logtodelegate-all-drop-the-level) describes, can drop or mask the values of a `Binding` Warning, which it receives apart from the template, and keep the `Property` area below Verbose: advice, not measured.

⚠ **Whether the source is overwritten depends on the binding.** Measured here on 12.1.3, headless, with the same converter on a `TextBox.Text` written in markup: a `{ReflectionBinding}` put the view model's 3 to 0, as above, and a compiled `{Binding}` left it at 3. Under both the edit never reached the view model, and Avalonia logged a Warning when the binding attached and at each edit. So a compiled binding keeps the old value where a reflection one, which is what a `Binding` made in code is, loses it, and neither takes what the user types. On 12.2.2 a reflection binding writes its default only at an edit, and neither logs anything as the binding attaches.

⭐ **Checked by [`BNXQ1019`](../xamlquality.md#rules)**: a binding that writes back, by its `Mode` or by its target property's default, through a converter whose `ConvertBack` does nothing but throw, read from its IL. A `TemplateBinding` with `Mode=TwoWay` through one, measured here on 12.1.3 and again on 12.2.2, headless, left the control's own property null as soon as the template was shown; without the mode it writes nothing back, whatever its target binds by default. A converter that can convert back some values and throws on others it does not report.

### An exception inside a binding never reaches the application: a converter's is a Warning, a setter's a validation error or nothing

**Symptom:** A converter that throws on one value blanks the target and recovers on the next value. A view model setter that throws under a two-way `TextBox.Text` binding shows the exception as a validation error on the box, and the view model keeps its old value. Under a two-way binding to a property that has no data validation, as most custom properties have none, the throw vanishes: the control shows the new value and the view model keeps the old one. In none of the three does `Dispatcher.UnhandledException` hear of it, and the code that set the value sees the call return normally.

**Cause:** The binding catches the exception. Measured: a converter's goes to Avalonia's log as a `Binding` Warning; a setter's becomes a data validation error where the target property has data validation, and is dropped where it has none, with nothing in Avalonia's log above Verbose either way.

**Fix:** Route Avalonia's log to the application's, as [the entry on `LogToTrace()`](logging.md#logtotrace-the-project-templates-default-writes-avalonias-warnings-nowhere-on-linux) says, or a converter's failure is seen nowhere. Type-test and `TryParse` in converters, and answer `BindingOperations.DoNothing` for a value that cannot be shown. Never throw from a setter a binding writes to: validate first, with `INotifyDataErrorInfo` where the user should see why.

Measured on Avalonia 12.1.3 and .NET 10.0.14, headless, on Linux and here on Windows 11, each case twice in its own process with the same result. A `TextBlock` bound to an `int` through a converter that throws `FormatException` on 1: the text read `v0`, went blank on 1 with the Warning `An error occurred binding Text to Value: Could not convert '1' (System.Int32) to 'System.String' using '…': thrown by the converter on 1`, and read `v2` on 2. A `TextBox` bound two-way to a string whose setter throws `ArgumentException` on `bad`: `HasErrors` true with the exception as its error, the view model kept `good`, and the next good value cleared the error and reached it. The same setter under a two-way binding to a `StyledProperty` registered with `BindingMode.TwoWay` on a plain `Control`: the control held `bad`, the view model `good`, and the only log line naming the value was the Verbose `Set Value to bad with priority LocalValue`.
