# Templates and tabs

Adding a lesson? Start at the root, [Avalonia gotchas](../avalonia-gotchas.md).

### `DataTemplate`s match in DECLARATION ORDER — a subclass template must be declared BEFORE the base type's

**Symptom:** A new view-model that derives from an existing one renders with the *base* type's template; the new template appears to be ignored.

**Cause:** Avalonia walks the `DataTemplates` collection in order and takes the first template whose type matches. A `DataTemplate` for the base type matches derived instances too, so whichever is declared first wins.

**Fix:** Declare the most-derived template first.

```xml
<!-- ModelPropertyEditorViewModel : EnumPropertyEditorViewModel -->
<DataTemplate x:DataType="vm:ModelPropertyEditorViewModel"> ... </DataTemplate>   <!-- FIRST -->
<DataTemplate x:DataType="libvm:EnumPropertyEditorViewModel"> ... </DataTemplate> <!-- base, after -->
```

Reference: `PropertyEditorWrapper.axaml` — the `model` picker template sits immediately above the generic enum template for exactly this reason.

### A data template that hands out one control twice can freeze the application, or end it

**Symptom:** "The control … already has a visual parent". The application handles the exception, and then stops answering. Or it is gone, with "Stack overflow" and no exception at all.

**Cause:** Read in the source at 12.2.2: `ContentPresenter` makes itself the child's inheritance parent before it adds the child, which is what throws. After the throw the child still inherits from the second presenter. Where that presenter lies inside the child, the child inherits from itself.

**Measured**, with a template that returns the same `ContentControl` each time:

| The second presenter | What came |
|---|---|
| beside the first | the exception; the control then inherits from the second, whose child it is not |
| inside the control, with an inherited value set on the way, `FontSize` on its owner | the exception; then reading an inherited value that nobody set **never returned** |
| inside the control, with none | **the process ended by a stack overflow**, which nothing can catch |

**Fix:** Build a new control each time a template is asked. Where one instance must be shown, set it as the `Content` of one presenter, and take it out there before it goes elsewhere. To see a cycle, follow `((IStyleHost)control).StylingParent` with a limit.

Measured on Avalonia 12.1.6 and 12.2.2, headless with Skia, on Windows and Linux, alike.

### Opening an `AutoCompleteBox` filters by its current text, so after a selection it lists one item

**Symptom:** After the user picks an item, opening the drop-down again, from a chevron or in code, lists only that item, or only the items whose text matches it.

**Cause:** Opening the drop-down repopulates it with the current `Text` as the search, through `FilterMode`, or through the `ItemFilter` delegate when `FilterMode` is `Custom`, which setting an `ItemFilter` makes it. The delegate applies only in `Custom` mode, so `FilterMode = None` switches it off too. A mode changed while the drop-down is open waits for the next time it is populated. Measured on 12.1.3, headless, with four items after selecting `banana`: `StartsWith` shows 1; `FilterMode = None` set before opening shows 4, with an `ItemFilter` set or without one; set while the drop-down is already open, it still shows 1 until the drop-down is closed and reopened.

**Fix:** Set `FilterMode = None` before opening, and restore the original mode, which is `Custom` when an `ItemFilter` is set, when the drop-down closes:

```csharp
AutoCompleteFilterMode original = box.FilterMode;
box.FilterMode = AutoCompleteFilterMode.None;       // an ItemFilter applies only in Custom mode
EventHandler? restore = null;
restore = (_, _) => { box.FilterMode = original; box.DropDownClosed -= restore; };
box.DropDownClosed += restore;
box.IsDropDownOpen = true;
```

Measured the same way with an `ItemFilter` set: 4 shown while open, `Custom` again after it closes, and 1 on the next open.

### A `TabControl` gives every tab one content view, and only its `DataContext` changes

**Symptom:** Whatever the content view holds belongs to the tab control, not to a tab. In a log viewer with a tab per open file, one log view served every tab: its scroll position, sideways offset, splitter heights and focus went with the tab control, so switching tabs showed the next file at the last one's place. And anything a tab handed the view through an attached property stayed attached after the tab was left, so keys pressed in one file moved another.

**Cause:** Read in Avalonia's source at 12.1.3. With no `PageTransition`, the selected content goes to the one `PART_SelectedContentHost` (`src/Avalonia.Controls/TabControl.cs`, lines 285 to 287 and 312 to 321). A `DataTemplate` is an `IRecyclingDataTemplate`, and `ContentPresenter.CreateChild` hands it the old child (`src/Avalonia.Controls/Presenters/ContentPresenter.cs`, lines 641 to 644), which `DataTemplate.Build` returns as it is (`src/Markup/Avalonia.Markup.Xaml/Templates/DataTemplate.cs`, line 33, `existing ?? ...`). So one view is built, and each tab only moves its `DataContext`.

**Fix:** Keep per-tab state out of the view, or keep it per data context and save and restore it when the data context changes; [the entry on `OnDataContextBeginUpdate`](bindings.md#inside-ondatacontextbeginupdate-datacontext-already-reads-the-new-value) says where the data context being left can be read. An attached property that hands a control to something must release `args.OldValue` before handing it to `args.NewValue`, or every earlier tab's handler stays on the control.

Measured on Avalonia 12.1.3 and .NET 10, headless on Linux with Skia, not reproduced here, red in a headless fixture before the fix and green after it: with two files open the window held one instance of the log view, its `DataContext` moving between the two files' view models.

### A tab shown again joins no logical tree and inherits nothing anew, so only its visual parent tells

**Symptom:** Code that starts work in `AttachedToLogicalTree`, or when an inherited property changes, runs once for a tab's content, and never again as the tab is left and shown.

**Cause:** A tab's content stays the logical child of its `TabItem` while another tab is shown. It leaves and joins the visual tree alone.

**Measured**, with a control in each of two tabs. As the control was first shown: a logical and a visual join. As its tab was left and shown again: `DetachedFromVisualTree` and `AttachedToVisualTree`, with `VisualParent` going to null and back, and nothing else.

The same holds, more so, of a container written as an item itself, a `ListBoxItem` in `Items`, in a virtualizing panel. Scrolled away, it stays in the panel with `IsVisible` false; back, it is made visible. `ContainerPrepared` came once and `ContainerClearing` never, where a row made for an item had both each time.

**Fix:** Use the visual tree's events, and for a container that is its own item, `IsVisible`.

Measured on Avalonia 12.1.6 and 12.2.2, headless with Skia, on Windows and Linux, alike. That `MultiPage` and `NavigationPage` do as a `TabControl` does was reported with it, measured on 12.1.3, and not reproduced here.

### `ItemsControl.ItemsControlFromItemContainer` finds no list for a `CarouselPage`'s pages

**Symptom:** It gives null for a page that is plainly shown by an items control.

**Cause:** Read in the source at 12.2.2: it walks logical parents. A page's logical parent is the `CarouselPage`, and the list, `PART_Carousel`, is in that page's template.

**Fix:** Ask the panel: the page's `GetVisualParent()` is a `VirtualizingCarouselPanel`, whose `TemplatedParent` is the list. The list's own `IndexFromContainer` knows the page. For a `ListBoxItem` the method works.

Measured on Avalonia 12.1.6 and 12.2.2, headless with Skia, on Windows and Linux, alike.
