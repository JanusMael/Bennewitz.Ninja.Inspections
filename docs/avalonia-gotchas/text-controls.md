# Text controls

Adding a lesson? Start at the root, [Avalonia gotchas](../avalonia-gotchas.md).

### Tab reaches a control set inline in a `SelectableTextBlock`, with nothing set to make it

**Symptom:** A button placed among a `SelectableTextBlock`'s inlines, such as a copy button after a path, is in the tab order. Tab goes from the block, which is a tab stop of its own, to each control inline in its line, and then on.

**Cause:** A text block's tab navigation is `Continue` by default, and its inline controls are its visual children, so Tab walks into them as it would into a panel's children.

**Fix:** Expect the block and each inline control to take a Tab of their own. Where an inline control should not, take it out of the tab order on the control itself, with `IsTabStop="False"`; that was not measured.

Measured on Avalonia 12.1.3 and .NET 10, headless on Windows 11, under Semi.Avalonia 12.1.0 and with no theme, not reproduced here.

### A control inline in a text loses the focus, and a press under way, each time the text is arranged

**Symptom:** A link or a button set among a `TextBlock`'s inlines loses the keyboard focus as the window is resized or the text's words change, and a click that such a change falls into does nothing. Where the text is a `ScrollViewer`'s own content, a button half in view loses its first click, and one below the view loses the focus it is given.

**Cause:** Read in the source at 12.2.2: `TextBlock.ArrangeOverride` clears the text's visual children and adds each inline control again, at every arrange. A control taken out of the tree gives up the focus and the pointer. A scroll arranges the `ScrollViewer`'s content, and a press or the focus scrolls a button into view.

**Fix for a scroll:** Put the text in a panel, `Content = new Panel { Children = { text } }`. The scroll then arranges the panel and not the text, and both the click and the focus stay. A resize still arranges the text.

**Fix for the rest:** Where the focus must stay, use a text of your own that gives it back, and keep the scroller out of it:

```csharp
public sealed class KeepingText : TextBlock
{
    private bool _giving;

    // What is above hears each GotFocus, and a ScrollViewer there scrolls the control into view.
    public KeepingText() => AddHandler(GotFocusEvent, (_, e) => e.Handled |= _giving);

    protected override Type StyleKeyOverride => typeof(TextBlock);

    protected override Size ArrangeOverride(Size finalSize)
    {
        var focus = TopLevel.GetTopLevel(this)?.FocusManager;
        var had = focus?.GetFocusedElement() as Control;
        if (had is not null && !this.IsVisualAncestorOf(had)) had = null;
        Size size = base.ArrangeOverride(finalSize);

        // A LostFocus handler may have given the focus to another control: leave it there.
        if (had is not null && focus?.GetFocusedElement() is null)
        {
            _giving = true;
            had.Focus();
            _giving = false;
        }

        return size;
    }
}
```

It gives the focus back with no method, so pass the one it came by if a ring drawn for the keyboard must stay. It does not save the press: for that, act on the press and not on the click.

Measured on Avalonia 12.1.6 and 12.2.2, headless with Skia, on Windows and Linux, alike, in a `TextBlock` and a `SelectableTextBlock`:

| What happened | The focus | Clicks from a press across it | Where the page was scrolled to 400 |
|---|---|---|---|
| nothing | stays | 1 | 400 |
| the window resized, the words changed, or `InvalidateArrange()` | **lost** | **0** | 400 |
| the same, in a text that gives it back | stays | **0** | **0** |
| the same, with `GotFocus` handled as above | stays | **0** | 400 |

The elements above heard `GettingFocus` and `GotFocus` each time and never `LostFocus`, which only the control itself heard.

⚠ **Two things make the text arrange itself over and over,** with Avalonia's warning of a layout cycle. No way round the first was found:

| The text | Times it is arranged for one resize |
|---|---|
| A text that gives the focus back | 2 |
| The same, under a style for it at `:focus-within` that sets `Foreground` or `Padding` | **20** |
| The same, under a style for the button at its own `:focus` that sets `MinWidth` | 2 |
| A plain `TextBlock`, nothing focused, with a button whose own words wrap, where the resize changes the button's size | **11** |
| The same, with the button's `Width` set | 2 |

The scroll, the handler and these counts were measured on Avalonia 12.1.6 and 12.2.2, headless without Skia, under Fluent, on Windows and Linux, alike.

### An inline control whose press reaches its `SelectableTextBlock` can be selected as the U+FFFC that holds its place

**Symptom:** Two clicks on a control set inline in a `SelectableTextBlock` select a character: the U+FFFC object replacement character that holds the control's place in the block's text. One click never selects text.

**Cause:** An inline control stands in the block's text as one U+FFFC. Where the control lets its press through to the block, the block's own selection sees the two clicks, and selects the placeholder.

**Fix:** Where a click on an inline control should select nothing, keep its press from the block; inferred, not measured, is that a press the control handles does not reach it. Where the press is let through on purpose, expect a double click on the control to select its U+FFFC, and leave that character out of whatever the selection is used for.

Measured on Avalonia 12.1.3 and .NET 10, headless on Windows 11, with the control letting its press through to the block on purpose, not reproduced here.
