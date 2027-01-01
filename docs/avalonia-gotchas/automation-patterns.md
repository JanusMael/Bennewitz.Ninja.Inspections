# Automation patterns

Adding a lesson? Start at the root, [Avalonia gotchas](../avalonia-gotchas.md).

### Before 12.1.3, a list's selection reaches a Windows UIA client EMPTY — and no headless test can show it

**Symptom:** A UI Automation client asks a list what is selected and gets nothing. `SelectionPattern.GetCurrentSelection()` returns 0 items while a row is selected, painted, and its own `SelectionItemPattern.IsSelected` reads True. Every selecting control on Windows, in Avalonia 12.0.0 through 12.1.2.

**Cause:** The peers are right; the array is lost on its way to the client. `SafeArrayRef.CreateFromObjects` sized the SAFEARRAY to the buffer it rented from `ArrayPool` rather than to the selection, so a one-item selection became a 16-slot array, and it filled a slot only when `ComWrappers.TryGetComInstance` succeeded, which it never does for Avalonia's plain managed peers. The client received an array of nulls. A `ComboBox` hides this, because it also exposes `ValuePattern` with the selected text; a `ListBox` has no such fallback. The same path carried `ITableProvider`'s row and column headers, `ITableItemProvider`, and `ITextProvider`'s selection and visible ranges, so those came back empty too. Fixed upstream in [AvaloniaUI/Avalonia#22151](https://github.com/AvaloniaUI/Avalonia/pull/22151), released in 12.1.3.

⛔ **A headless fixture cannot catch it.** The headless platform never goes through the Win32 marshalling where the bug lived. Measured on a WPF-to-Avalonia port: `headless=1, live=0` with the same peer. A green headless test says nothing about what a screen reader or a UIA-driven test sees on Windows.

**Fix:** Avalonia 12.1.3 or later. From `2026.3.924`, `Bennewitz.Ninja.AppServices.Avalonia` and `Bennewitz.Ninja.ScopedEditors.Avalonia` require it, so a host that references Avalonia directly at an earlier version fails restore with `NU1605` until it raises that reference.

### A `ListBox` advertises `ScrollPattern`, but its scroll provider never resolves — unfixed as of 12.1.3

**Symptom:** A UIA client scrolls a list through the list, and nothing happens. The `ListBox` advertises `ScrollPattern`, yet answers `VerticallyScrollable=False`, `VerticalScrollPercent=-1` and `VerticalViewSize=0`, and `Scroll()` and `SetScrollPercent()` do nothing. Measured headless and live on Windows. The list's own `ScrollViewer` peer answers correctly: `True`, `0`, and the real view size.

**Cause:** In `ItemsControlAutomationPeer`, every `IScrollProvider` member reads a private `_scroller` field, and the only assignment to it is inside the `protected virtual Scroller` getter, which nothing in `ItemsControlAutomationPeer`, `SelectingItemsControlAutomationPeer` or `ListBoxAutomationPeer` calls. The field stays null, so every member falls back to its default. The same getter holds a second defect: it marks the search done even when `ListBox.Scroll` is still null, so a peer created before its template is applied would stay inert even if the getter were called. Read in Avalonia's source at tag 12.1.3. Reported upstream as [AvaloniaUI/Avalonia#22038](https://github.com/AvaloniaUI/Avalonia/issues/22038), which its author closed without a fix.

**Fix:** Drive scrolling through the `ScrollViewer`'s peer, never through the list's `ScrollPattern`. The scrollbar's `RangeValue` pattern scrolls too, but before 12.1.5 a write through it [leaves the bar behind for good](#setting-a-scrollbar-through-automation-leaves-it-behind-its-scrollviewer-for-good). A test that reads the list's scroll values is reading constants. Over AT-SPI, a list that had rows when it was first asked leaves its scroll bars out of the tree; see [the entry on them](driving-on-linux.md#over-at-spi-a-list-that-had-rows-when-first-asked-has-no-scroll-bars-in-the-tree).

### Setting a `ScrollBar` through automation leaves it behind its `ScrollViewer` for good

**Symptom:** Before Avalonia 12.1.5, and in 11.3 before 11.3.23, an assistive tool or a UI test sets a list's scroll bar once, through `RangeValue`. The view moves there. From then on the view scrolls and the bar stands still: its thumb is drawn where it was set, and its value reads what was set, wherever the view is. Setting the same value again does nothing, though the view has moved, so a test's second "scroll to the top" is ignored while the bar still reads 0 from the first. Paging from the bar starts at the bar's stale value, so the view jumps: with the list back at the top and the bar left at 3727, Page Down on the bar moved the view to 4027, a page past the stale value (4025 under Simple, whose page is shorter).

**Cause:** Read in the source at 12.1.3. `RangeBaseAutomationPeer.SetValue` is `Owner.Value = value`, a local value. A `ScrollBar` binds its own `Value` to its `ScrollViewer`'s offset, in `AttachToScrollViewer`, at `BindingPriority.Template`, which a local value outranks. Dragging the thumb, the line buttons and the paging keys all use `SetCurrentValue`, which keeps the binding, so only a write through the peer does this. Fixed upstream in [AvaloniaUI/Avalonia#22608](https://github.com/AvaloniaUI/Avalonia/pull/22608), released in 12.1.5, 12.2.0 and 11.3.23.

**Fix:** Avalonia 12.1.5 or later. Before it, on Windows, scroll through the `ScrollViewer`'s peer, by `IScrollProvider.SetScrollPercent`, which moves the offset and leaves the bar following. Where a client can reach only the bar, read the position from the rows after it, never from the bar. An application can undo it with `bar.ClearValue(RangeBase.ValueProperty)`, or keep it from happening with a `ScrollBar` subclass in its own `ScrollViewer` template, whose peer writes as the thumb does:

```csharp
public sealed class FollowingScrollBarPeer(ScrollBar owner) : ScrollBarAutomationPeer(owner), IRangeValueProvider
{
    void IRangeValueProvider.SetValue(double value) => Owner.SetCurrentValue(RangeBase.ValueProperty, value);
}
```

Measured here on Avalonia 12.1.3, headless, with a list of 400 rows under Fluent, Simple and Semi.Avalonia 12.1.0.1, all three alike. The peer above was run on the list's own bar, not through a `ScrollBar` subclass in a template:

| Step | View | Bar |
|---|---|---|
| The bar set to 3727 through its peer | 3727 | 3727 |
| The view then moved to 0, to 2000 and to its end | follows | 3727 each time |
| `ClearValue` with the view at 1000, then the view moved to 1500 | 1500 | 1000, then 1500 |
| The `ScrollViewer`'s peer set to 50 percent, then the view moved to 1000 | 1000 | 1000 |
| The peer above set to 3727, then the view moved to 1000 | 1000 | 1000 |

The same steps on Avalonia 12.1.5, under the same three themes: the bar follows the view after every one, and Page Down starts from where the view is.

⚠ **Over AT-SPI no client can scroll through the `ScrollViewer`'s peer, so before 12.1.5 a fix on Linux has to be in the application.** Read in the bridge's source at 12.1.3: nothing in it calls `SetScrollPercent`. It offers `IScrollProvider` only as the actions "scroll up", "scroll down" and their sideways pair, a line at a time, on a node whose view could scroll when the bridge built the node. A list offers none, since its own scroll provider [answers nothing](#a-listbox-advertises-scrollpattern-but-its-scroll-provider-never-resolves--unfixed-as-of-1213), and a list that has rows [leaves its `ScrollViewer` out of the tree](driving-on-linux.md#over-at-spi-a-list-that-had-rows-when-first-asked-has-no-scroll-bars-in-the-tree). A UI test suite run on both platforms found the same: on Linux only the bars' values moved a list.

⚠ **Any `RangeBase` whose `Value` is bound below local priority loses its binding the same way,** by a style or a template. At 12.1.3 a `Slider` whose `Value` a style binds kept 40 after its peer set it, when its model went to 70; at 12.1.5 it went to 70. A binding written on the `Slider` itself, one-way or two-way, is at local priority and went on working.

⚠ **Other peers set a local value too, until the same release.** Read in that pull request, not measured: those of `TextBox`, `AutoCompleteBox`, `NumericUpDown`, `ColorSpectrum`, the date and time pickers, `Expander`, `ComboBox`, `DrawerPage`, `RadioButton`, `TreeViewItem`, a calendar's days and `ScrollViewer`. So a template's or a style's binding on an `Expander`'s `IsExpanded`, or on a `TextBox`'s `Text`, is at the same risk from a client that opens the one or fills in the other.

Measured elsewhere, not reproduced here: the same on a real display, on Linux over AT-SPI, with the thumb drawn halfway down while the last row showed. A UI Automation client on Windows goes through the same peer, which was not measured.

### A `MenuItem` offers UI Automation no way to open or run it, and on Windows a checkable one no `Toggle` either

**Symptom:** Through UI Automation on Windows, an Avalonia `MenuItem` advertises `ScrollItem` and nothing else, alike in a menu declared in XAML, one built in code and a context menu. There is no `Invoke` to run an item and no `ExpandCollapse` to open a submenu, and a `ToggleType="CheckBox"` item has no `Toggle`, so its checked state can be neither read nor set. The window's System menu item, in its title bar, does offer `ExpandCollapse`, but it is Windows' own, not Avalonia's.

**Cause:** `MenuItemAutomationPeer` implements neither `IInvokeProvider` nor `IExpandCollapseProvider`. Since 12.0.5 and 12.1.0 it implements `IToggleProvider` ([AvaloniaUI/Avalonia#21541](https://github.com/AvaloniaUI/Avalonia/pull/21541)), offered only for a checkable item, but its `GetProviderCore` reads the item's `ToggleType`, a styled property, to decide whether to offer it. The Windows bridge asks for a pattern's provider (`AutomationNode.GetPatternProvider`), and looks it up again before each of the pattern's property reads and calls, on UI Automation's thread, without the marshalling to the UI thread that it gives each element property it reads. Off the UI thread the read throws, and the client finds no `Toggle`. `ScrollItem` comes from the bridge itself, for every element it builds from a peer. Read in the source at 12.1.3. Measured headless: the peer's `GetProvider<IToggleProvider>()` answered on the UI thread and threw `InvalidOperationException` on another, where a `CheckBox`'s answered on both.

**Fix:** Open menus and run their items by clicking, not through patterns. For `Toggle`, give the item a peer that reads `ToggleType` on the UI thread and answers from what it read:

```csharp
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;

public sealed class CheckableMenuItem : MenuItem
{
    protected override Type StyleKeyOverride => typeof(MenuItem);

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    private sealed class Peer : MenuItemAutomationPeer
    {
        private volatile bool _toggles;

        public Peer(MenuItem owner)
            : base(owner)
        {
            _toggles = owner.ToggleType != MenuItemToggleType.None;
            owner.PropertyChanged += (_, e) =>
            {
                if (e.Property == ToggleTypeProperty)
                {
                    _toggles = owner.ToggleType != MenuItemToggleType.None;
                }
            };
        }

        protected override object? GetProviderCore(Type providerType) =>
            providerType == typeof(IToggleProvider)
                ? (_toggles ? this : null)
                : base.GetProviderCore(providerType);
    }
}
```

Measured on Avalonia 12.1.3 with the Fluent theme, in Windows Sandbox: beside a stock checkable item that offered `ScrollItem` alone, this one offered `Toggle` and `ScrollItem`, read `Off`, and read `On` after `Toggle()`, with `IsChecked` true. ⚠ `Toggle()` changes only `IsChecked`, by the source and as measured: it raises no `Click`, so a `Command` on the item does not run, and the menu stays open.
