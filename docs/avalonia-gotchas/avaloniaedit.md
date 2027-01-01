# AvaloniaEdit

Adding a lesson? Start at the root, [Avalonia gotchas](../avalonia-gotchas.md).

The entries from here to the next section, but for the first, were measured on Avalonia.AvaloniaEdit 12.0.0 with Avalonia 12.1.6 and 12.2.2, headless with Skia, on Windows and Linux, alike but where an entry says otherwise. Their source was read at AvaloniaEdit's commit `86fdebe`, "Set 12.0.0 version".

### AvaloniaEdit asks its built-in generators first, so a zero-length element at a line start is lost where one of them claims the first character

**Symptom:** A zero-length element that an element generator places at the start of each line, such as padding drawn as virtual rows, is missing from some lines. Under the default options it is missing where a line begins with a control character other than a tab, such as a form feed, or with a web address (`http://`, `https://`, `ftp://` or `www.`) or an e-mail address. Once `ShowSpaces` is on it is also missing where a line begins with a space, and once `ShowTabs` is on, where it begins with a tab. Lines that begin with other text, and empty lines, keep it, so it looks intermittent.

**Cause:** `TextView`'s constructor sets `Options`, which appends the built-in generators to `ElementGenerators`: `SingleCharacterElementGenerator`, because `ShowBoxForControlCharacters` defaults to true, and the two hyperlink generators, because `EnableHyperlinks` and `EnableEmailHyperlinks` do too. A generator the host adds with `Add` sits behind them. `VisualLine.PerformVisualElementConstruction` asks the generators in list order at each offset, and the first element with a `DocumentLength` above 0 ends the round. `SingleCharacterElementGenerator` claims a space while `ShowSpaces` is on, a tab while `ShowTabs` is on, and any other character that `char.IsControl` accepts while `ShowBoxForControlCharacters` is on, each with an element one character long, and the hyperlink generators claim a link's text. So where a line begins with one of those, the round ends before the host's generator is asked to construct its element, and the next round starts past what was claimed, where a generator that answers only at the line start has nothing to add. A zero-length element from a generator earlier in the list survives, because it does not end the round.

**Fix:** Insert the generator at the front: `textView.ElementGenerators.Insert(0, generator)`. An element of no length displaces nothing there, and a built-in generator that a change of options removes and adds again is appended behind it. `FoldingManager.Install` inserts its own generator at 0 as well, by its source, so a generator inserted before folding is installed no longer comes first.

Measured on Avalonia.AvaloniaEdit 12.0.0 with Avalonia 12.1.3, headless with Skia, by reading each line's `VisualLine.Elements`. With the host's generator added, the element was lost on lines beginning with a form feed, a vertical tab, a web address or an e-mail address under the default options, and on lines beginning with a space or a tab as well once `ShowSpaces` and `ShowTabs` were on. Inserted at 0, it was kept on every line, and still was after the built-in generator had been removed and added again. The constructor, the loop and `FoldingManager.Install` were read in AvaloniaEdit's source at the `12.0.0` tag.

### A drag in an `AvaloniaEdit` editor not much taller than its line ends the process with a stack overflow

**Symptom:** Selecting text with the mouse in a one-line editor, or in one that holds a line taller than itself, prints `Stack overflow.` and the application is gone. Nothing can catch it.

**Cause:** Each move of the drag ends in `Caret.BringCaretToView(5.0)`, which asks `TextView.MakeVisible` for the caret's whole line, with whatever stands inline in it, and 5 px on every side. For a rectangle taller than the viewport, `MakeVisible` aligns whichever edge is out of view, which puts the other one out: a rectangle of 1000 from 100, asked for six times in a viewport of 300, gave the offsets 800, 100, 800, 100, 800, 100. Each scroll raises `ScrollOffsetChanged` at once, `SelectionMouseHandler` answers by extending the selection, and that brings the caret into view again.

**Measured**, a drag in editors from 12 to 34 px tall:

| | Line height | Ran away on the first line | Ran away on a line further down |
|---|---|---|---|
| Windows | 18.51 | 15 to 23 px | 15 to 28 px |
| Linux | 16.2 | 14 to 21 px | 14 to 26 px |

So the limit is the line's height and 10 px; on the first line 5, since there is nothing above it to scroll to. A line's height is its font's, so a height that is safe on one machine may not be on another.

**Fix:** Keep the editor taller than its tallest line and 10 px. Where a line may be of any height, derive from `TextView` and override `MakeVisible`, which is virtual, to do nothing where the rectangle already covers the viewport from top to bottom. A drag at 22 px then returned. The next entry is what such a subclass costs.

**In a test**, a regression would end the host. Add a listener that throws after 64 scrolls through `TextViewWeakEventManager.ScrollOffsetChanged.AddHandler`. One added to the event itself is no use: the weak manager subscribed first, in `TextArea`'s constructor, so its listeners run ahead of the call that never returns. In one drag it was called 201 times, and the other once.

### A `TextArea` over a `TextView` of your own hands its stacked input handlers no keys, so a completion list ignores the arrows

**Symptom:** An editor built on a `TextView` subclass opens its completion window, and an arrow key moves the caret and closes the window.

**Cause:** `TextArea()` adds two tunnel handlers, for `KeyDown` and `KeyUp`, that hand each key to the stacked input handlers. The protected `TextArea(TextView)`, the only way to a view of your own, adds neither.

**Measured:** a `TextAreaStackedInputHandler` heard one key down and one up with `new TextArea()`, and none with a subclass that passes its own view. Two presses of the down arrow, with a completion window open, chose its second item in the first; in the second they moved the caret to line 3 and the window closed.

**Fix:** Add both in the subclass's constructor, with `RoutingStrategies.Tunnel`, each handing the key to `StackedInputHandlers` in turn until one sets `Handled`. The completion window then answered as it does with `new TextArea()`.

### `TextEditor` installs its search panel again with every template, and has none before the first

**Symptom:** `SearchPanel` is null in a subclass's constructor, so there is nothing to uninstall. Uninstalled later, the panel comes back.

**Cause:** `OnApplyTemplate` ends in `SearchPanel.Install(this)`, and never takes out the one before.

**Measured**, by the nested input handlers of the text area: 3 once constructed, 4 once shown, 3 after `Uninstall()`, 4 after another template and 5 after a third.

**Fix:** Override `OnApplyTemplate`, call the base, then `SearchPanel?.Uninstall()`.

### An `AvaloniaEdit` line keeps the height it was last built with, so the scroll range stays wrong after it shrinks out of view

**Symptom:** An element that made a line tall is taken away while the line is scrolled out of view. The document stays as tall as it was, and the scroll bar with it.

**Cause:** Only `BuildVisualLine` writes a line's height into the height tree, but for a change of font, which moves the lines that had the old default. `Redraw()` drops the lines that are built and resets no height.

**Measured:** a 500 px element on line 150 of 200 made the document 494 px taller once that line was built. With the element gone, `Redraw()` and a layout left it 494 taller. Building the line again took it back to 0.

**Fix:** `Redraw()`, then `GetOrConstructVisualLine` for each such line.

### Reading the `AvaloniaEdit` caret's `Position` or `VisualColumn` can move the caret, and raise `PositionChanged` again

**Symptom:** A handler of `PositionChanged` that reads the caret hears the event a second time, or a read inside `Render` throws.

**Cause:** The getter checks the visual column against the line as it is built. Where the caret can't stand there, it takes the nearest place where it can, through the setter. The start of a line is such a place unless its first element says `HandlesLineBorders`.

**Measured**, on a line whose first element allows no caret: visual column 0 was set, and the event was raised once. `VisualColumn` then read 1, and the event had been raised twice. Another visual column at the same text column raised it a third time, so the event counts a change of visual column alone.

By the source, and not measured: a handler that puts the column back runs until the stack overflows, and a read inside `Render` can ask for a repaint there, which [throws](measure-and-arrange.md#invalidatevisual-inside-render-throws-visual-was-invalidated-during-the-render-pass).

**Fix:** Read `Location`, `Line`, `Column` or `Offset`, which make no such check.

### A `TextEditor` subclass that overrides the default of `IsReadOnly` reads as read-only and takes typing

**Symptom:** `IsReadOnly` is true, and typing changes the text.

**Cause:** `OnIsReadOnlyChanged` is what gives the text area its `ReadOnlySectionProvider`, and a new default is not a change.

**Measured**, with `IsReadOnlyProperty.OverrideDefaultValue<T>(true)`: the editor's `IsReadOnly` was true and its text area's false, and typing x made "text" into "xtext". With `IsReadOnly = true` set on the editor, the text stayed.

**Fix:** Set the value in the constructor.

### `TextView.CollapseLines` hides nothing by itself, and the layout throws once the lines come into view

**Symptom:** `InvalidOperationException`, "Trying to build visual line from collapsed line", as someone scrolls, long after the lines were collapsed.

**Cause:** The method writes the height tree alone, and `CreateAndMeasureVisualLines` goes on to the next line of the document whether or not it is collapsed. Its own remarks ask for an element generator that spans the lines.

**Measured:** lines 100 to 110 of 200, collapsed out of view, laid out. Scrolled to line 96, the layout threw. The scroll range follows late: `DocumentHeight` had moved at once, and `ExtentHeight` had not after a layout alone, but had after `Redraw()` or `InvalidateMeasure()`.

**Fix:** Add an element generator that builds one element over the collapsed lines, as folding does, then `Redraw()`. Keep the `CollapsedLineSection` and not line numbers, since the section follows its lines through an edit. By the source, deleting its first or last line shrinks it, and it ends when every line of it is gone.

### Up to AvaloniaEdit 12.0.0, ten of `TextEditor`'s scroll methods do nothing, and `ScrollTo` never scrolls right

**Symptom:** `editor.ScrollToVerticalOffset(y)` returns, and the text has not moved. `ScrollTo(line, column)` finds the line, and a column far along it stays out of view.

**Cause:** The bodies of `ScrollToVerticalOffset`, `ScrollToHorizontalOffset`, `LineUp`, `LineDown`, `LineLeft`, `LineRight`, `PageUp`, `PageDown`, `PageLeft` and `PageRight` are commented out in every release to 12.0.0, the newest on 2026-12-30. AvaloniaEdit's `master` has them written since 2026-10-25 ([#594](https://github.com/AvaloniaUI/AvaloniaEdit/pull/594)). `ScrollTo`, there as well, works out where the column is, and then sets the horizontal offset to 0 or leaves it.

**Measured**, from an offset of (200, 200) in a view that could scroll both ways:

| Call | Offset after it |
|---|---|
| each of the ten | (200, 200) |
| `ScrollToLine(100)` | line 100 in view, x **0** |
| `ScrollTo(100, 380)` | line 100 in view, x **0**, column 380 out of view |
| `ScrollTo(12, 380)`, on a line in view | (200, 200) |
| the caret set to (100, 380), then `TextArea.Caret.BringCaretToView()` | both in view |
| `((IScrollable)editor.TextArea.TextView).Offset = new Vector(50, 500)` | (50, 500) |

`ScrollToHome` and `ScrollToEnd` work.

**Fix:** Set the text view's `IScrollable.Offset`, or move the caret and bring it into view. Two editors kept in step by `ScrollToVerticalOffset` are the usual case.

### After a theme switch at run time, an `AvaloniaEdit` editor shown again throws "already has a visual parent"

**Symptom:** The theme is changed from Simple to Fluent while an editor is out of the window, on another tab or page. Shown again, it throws "The control AvaloniaEdit.Editing.TextArea already has a visual parent" out of the layout. An editor on screen during the switch does not.

**Cause:** `OnApplyTemplate` gives the text area to the new template's `ScrollViewer` and does not take it from the old one's. The one on screen kept its old template.

**Measured**, each theme with AvaloniaEdit's own styles for it: clearing the old `ScrollViewer`'s `Content` first only moves the exception down to the `TextView`. A new `TextEditor` given the old one's `Document` laid out.

**Fix:** Make a new editor over the same `Document`.

### An `AvaloniaEdit` margin repaints whenever the text view measures, so a frame can't show that its own invalidation ran

**Symptom:** A test selects text, captures a frame and finds the margin right. It still passes with the margin's own `InvalidateVisual()` taken out.

**Cause:** `AbstractMargin` invalidates itself on `VisualLinesChanged`, which every measure of the text view raises, and a change of selection redraws its lines.

**Measured:** an `AbstractMargin`'s `Render` ran again after a selection was made and after it was cleared, with nothing of its own asking. A plain `Control` beside it did not. It is not the capture that draws everything: a control whose brush changed with no invalidation kept its old colour in the next frame, and its `Render` was not called.

**Fix:** Assert the notice, or count the calls, and not the pixels.

### A line TextMate has not tokenised yet is drawn plain, and now and then stays plain

**Symptom:** A captured frame shows some lines without colours. On a busy machine a line can stay so until something redraws it.

**Cause:** A line takes its colours from the tokens there are as it is built. `ModelTokensChanged`, on the tokeniser's thread, asks for no redraw of a line outside the range it knows to be visible, and that range moves only in `VisualLinesChanged`, after the measure that built the line. Tokens that come between the two are not drawn.

**Measured**, with AvaloniaEdit.TextMate 12.0.0 and editors scrolled just before the frame:

- The first frame had plain lines in every run, 4 to 90 of about 300.
- More than a second later, with the process held to one busy core, 3 lines were still plain in one of 8 runs on Linux, and only `Redraw()` coloured them. Neither of two on Windows had one.

**Fix**, in a test: wait until every line has its tokens, call `Redraw()`, then capture. The colours of one line say nothing about the next.
