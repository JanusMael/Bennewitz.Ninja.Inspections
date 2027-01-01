# Lists and selection

Adding a lesson? Start at the root, [Avalonia gotchas](../avalonia-gotchas.md).

### A `ListBox` is NOT focusable, so `Focus()` on one is a silent no-op

**Symptom:** A `KeyBinding` on a list never fires. The chord reads as unbound — no exception, no log line, nothing in the binding diagnostics.

**Cause:** `ListBox` is not focusable, and neither is `ItemsControl` or `TreeView`. `ListBox.Focus()` returns `false` and focuses nothing, so the key is raised on the window with no row anywhere in its route. No route, no handler, so a binding that is present reads as absent.

**Fix:** Focus the `ListBoxItem`, not the `ListBox` — which is also what a click does, so the keyboard path and the mouse path finally agree.

Measured with the same binding in place both ways: **0 command executions focusing the list, 1 focusing the item.**

⛔ **This is not a theme's doing, and it is worth saying because the opposite is the natural guess.** A stock `ListBox` is unfocusable with no `ControlTheme` of yours anywhere near it, and `Focusable` need not appear in your AXAML at all. Reaching for the theme is a dead end.

⚠ `Focus()` returning `false` is the only signal, and almost nobody checks the return of `Focus()`.

⚠ **A theme on the ITEM CONTAINER kills the same chord, and the symptom is identical.** An `ItemContainerTheme` with one `Focusable="False"` setter on `ListBoxItem` leaves focus unable to land anywhere inside the list, so a binding on the *list* never routes. Measured, one `ListBox` with `Ctrl+C` bound on the host, the container theme the only variable: item `Focusable` `True`→`False`, `item.Focus()` `True`→`False`, chord **1 run → 0 runs**. ⛔ And `SelectedIndex = 0` still works either way, so rows still highlight and nothing throws — a list that looks entirely normal with a dead shortcut.

⭐ **The statically-decidable half of this is [`BNXQ1005`](../xamlquality.md#rules)**: a key binding on an items control where nothing in its focus path can take focus, meaning the control, its item containers, and what its item template puts in them. The condition is the **inverse** of the obvious one. A search for `Focusable="False"` would never fire on the list itself, because nobody writes it on a control that is unfocusable already. Measuring it for the rule, on Avalonia 12.1.3 under the Fluent, Simple and Semi themes, found five things:

- **An unfocusable list alone is not a dead binding.** With stock rows, a click focuses the `ListBoxItem` and the chord runs. What kills it is the rows as well: an `ItemsControl`, whose containers are `ContentPresenter`s, or a list whose container theme sets `Focusable="False"`.
- **An input in the item template revives it.** Around unfocusable rows, a click focuses a `TextBox` in the template, and the key bubbles through its row to the list.
- **A `TreeView` survives unfocusable rows.** A `TreeViewItem`'s template carries a header that takes focus in all three themes, so a click still lands inside the tree.
- **A row's focus arrives four ways, and a `Style` outranks the other three.** The four are the container theme (set on the list, or by the list's own theme), an implicit theme for the container type in the list's scope, a `Style`, and the type's default. A style setting `Focusable="True"` over a theme's `False` revived the chord.
- ⛔ **An implicit theme is keyed `{x:Type ListBoxItem}`.** A `ControlTheme` with no `x:Key` does not compile (`AVLN3000`), and the runtime loader rejects it too, so "keyless" is not a form an implicit theme can take. It reaches the rows from the list's own resources, from an ancestor's, from a merged dictionary, or from the application's. It does not reach them from a sibling's resources.

The rule names some arrangements in `Skipped` instead of deciding them, and those are why this prose stays:

- a style, since styles are not evaluated;
- a missing item template, since the rows then show data templates the rule does not resolve;
- hierarchical rows like the tree's;
- anything else with a template of its own, such as an `Expander`, whose header takes focus although the `Expander` itself cannot.

A binding on a control that is not an items control is not checked at all. A `Border` or `UserControl` holding only text is just as dead (0 runs), but deciding that needs every template beneath it.

### A `ListBox` changes its selection INSIDE the press, so read what a click selected in the bubble

**Symptom:** A handler reacting to a click on a row reads the selection from before the click. Or code that clears its own state on the press, and waits for `SelectionChanged` to fill it again, is left empty when the row clicked was already the only one selected.

**Cause:** The selection changes between the two halves of `PointerPressed`. With handlers on the `ListBox` in both phases and `handledEventsToo`, one plain click on a row logs, in order: the tunnel `PointerPressed`, not handled, with the old selection; `SelectionChanged`; then the bubble `PointerPressed`, already handled, with the new selection. And a plain click on the only selected row changes nothing, so it raises no `SelectionChanged` at all.

**Fix:** Read what a click selected in a bubble handler added with `handledEventsToo: true`, where the selection has settled. Never arm state on the press and wait for `SelectionChanged` to complete it: a click that changes nothing sends none.

Measured on Avalonia 12.1.3, headless with Skia and the Fluent theme: a `ListBox` of eight strings in `SelectionMode="Multiple"`, with pointer input raised through `HeadlessWindowExtensions`.

### Shift-click ranges from the ANCHOR INDEX, and a selection made in code moves the anchor

**Symptom:** A Shift-click selects the wrong range, from a row other than the one the person last clicked, or from the right row number while it shows a different item.

**Cause:** Shift-click ranges from `Selection.AnchorIndex`, an index, and replaces the selection rather than adding to it. From rows 2 and 4 selected, with the anchor at 4 from a Ctrl-click, Shift-clicking 6 selects 4, 5 and 6 and drops 2. Shift-clicking 1 then selects 1 to 4, and the anchor stays at 4. Adding to `SelectedItems` in code moves the anchor to the added index: with the anchor at 1, adding item 6 moved it to 6, and the next Shift-click on 3 selected 3 to 6.

**Fix:** Where the item under a container can change, as in a virtualised list whose slots are re-pointed at new content as it scrolls, the anchor index names a different item after a scroll: keep your own anchor, by item identity. ⚠ In a test, a selection made in code before a Shift-click moves the anchor, so it can make the range come out right with the feature missing. It made one test pass that way.

Measured the same way as the entry above.

### An item added to a `ListBox`'s `SelectedItems` while its `DataContext` changes is listed twice

**Symptom:** While a list's `DataContext` is changing, a handler adds a row to `SelectedItems`. When the change completes, `SelectedItems` holds that row twice. A later deselection removes one copy and leaves the other, so the list reports a row selected that its selection model does not hold.

**Cause:** Read in Avalonia's source at 12.1.3, with the stack traces. A data context change is batched (`StyledElement.DataContextNotifying`, `src/Avalonia.Base/StyledElement.cs`, lines 691 to 727), and `SelectingItemsControl.OnDataContextBeginUpdate` defers the selection model's new source to `EndUpdating` (`src/Avalonia.Controls/Primitives/SelectingItemsControl.cs`, lines 585 to 596). An item added in between is not in the model's old source, so it stays in `WritableSelectedItems` unselected. At the end, `InternalSelectionModel.Update`, through `SyncFromSelectedItems`, selects it in the new source (`src/Avalonia.Controls/Selection/InternalSelectionModel.cs`, lines 65 to 99 and 161 to 198), and the commit's `OnSelectionChanged` adds it to `WritableSelectedItems` a second time.

**Fix:** Make a selection change that depends on the new items after the batch, for instance by posting it to the dispatcher.

Measured on Avalonia 12.1.3 and .NET 10, headless on Linux with Skia, not reproduced here, red in a headless fixture before the fix and green after it.

### A `ListBox` has no drag selection, and the pressed row keeps the pointer

**Symptom:** Dragging across rows selects only the row the drag began on, and every `PointerMoved` handler reports that first row, never the row under the pointer.

**Cause:** Pressing a row captures the pointer to it. Every `PointerMoved` of the gesture reports the pressed row's `ContentPresenter` as both `e.Source` and `e.Pointer.Captured`. Pressing row 1, moving over 3 and 5 and releasing on 5 selects row 1 alone. Under the Fluent theme `e.Source` is never the `ListBoxItem` itself, so a handler testing `e.Source is ListBoxItem` matches nothing.

**Fix:** Hit-test for the row under the pointer: `listBox.InputHitTest(e.GetPosition(listBox))`, then `FindAncestorOfType<ListBoxItem>(includeSelf: true)`. That found rows 3 and 5 in the same gesture.

Measured the same way as the two entries above.

### A row whose `Background` is null takes no click where it draws nothing

**Symptom:** A click on a row away from its text selects nothing, and the row shows no hover there, while a click on the text works. A fixture that clicks near a row's left edge, over its text, never sees it.

**Cause:** A control is hit-tested where it draws, and a null `Background` draws nothing. The Fluent `ListBoxItem` theme sets a `Transparent` background, which draws, so the whole row takes the pointer. A row theme or style that sets `Background` to null, as a converter answering null for "no highlight" does, leaves only the content hit-testable, and a click beside it goes to what lies behind. With `Background` null, the centre of a 300 × 40 row hit-tested to `ScrollContentPresenter < Grid < ScrollViewer < Border < ListBox`: a move there left `IsPointerOver` false, a click there selected nothing, and a click over the text selected the row. With the theme's default or `Transparent`, the centre hit the row's `ContentPresenter`, and a click there selected it. It is not particular to rows: a press below the one line of a stretched `SelectableTextBlock`, which has no background either, did not reach it.

**Fix:** Answer `Transparent` where null would mean "no highlight", for instance with `TargetNullValue={x:Static Brushes.Transparent}` on the binding. It paints the same over the list.

Measured on Avalonia 12.1.3, headless with Skia and the Fluent theme, with pointer input raised through `HeadlessWindowExtensions` and the target read with `InputHitTest`.

⭐ **Checked by [`BNXQ1010`](../xamlquality.md#rules)**, for list, combo and tab rows generated from `ItemsSource`: a row style or theme that sets `Background` to `{x:Null}`, or binds it with no non-null `TargetNullValue`, a row theme `BasedOn` nothing that sets none, and a row template that draws no background. Measured on 12.1.3 under Fluent, Simple and Semi 12.1.0.1 for the rule: a `ComboBoxItem` and a `TabItem` miss the click as a `ListBoxItem` does, `FallbackValue` alone does not help, and a theme that sets `Transparent` over a template that draws nothing misses it too. A `TreeViewItem` is left out: Fluent's and Simple's templates give its header presenter a `Transparent` background of its own, so a null row still takes the click there, while under Semi it does not.
