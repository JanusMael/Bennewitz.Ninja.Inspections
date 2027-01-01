# Automation names

Adding a lesson? Start at the root, [Avalonia gotchas](../avalonia-gotchas.md).

### A `TabControl` bound to `ItemsSource` names its `TabItem`s from the ITEM, not the `ItemTemplate`

**Symptom:** A screen reader announces `Namespace.Type.FullName` for every tab, while the AXAML plainly contains an `AutomationProperties.Name`.

Avalonia takes a generated container's automation name from the bound **item**. Putting `AutomationProperties.Name` inside the `ItemTemplate` names the `TextBlock` *inside* the header and leaves the focusable `TabItem` falling back to `ToString()`. When the template renders more than one element there is no single header text to infer from either.

**Both of this repo's `ItemsSource`-bound TabControls had it — a 100% hit rate on the pattern.** Measured through UI Automation on the running apps:

| View | Announced |
|---|---|
| `OpenCodeArtifactsPageView` (5 tabs) | `…Artifacts.OpenCodeArtifactTabViewModel` |
| `SettingsGroupEditorView` (6 tabs) | `…Settings.GroupTab` |

⛔ **`AxamlAccessibilityCoverageTests` cannot catch this and scored both files clean.** It asserts on `AutomationProperties.Name` attributes present in the markup — and in both cases the attribute *was* present, on the wrong element. The name that reaches the user comes from a view-model, which no scan of the markup can evaluate.

**Fix:** override `ToString()` on the item type, returning an explicit automation name and falling back to the visible header. `ItemsSourceBoundTabsTests` resolves each such TabControl's `ItemTemplate` `x:DataType`, finds the file declaring it, and fails without the override.

> The "name comes from the item" rule applies to any `ItemsSource`-generated container — but ⛔ **the FALLBACK does not, and neither does the fix.** An application's nav `TreeViewItem`s were audited afterwards and were broken too; see the next entry. Do not assume `ToString()` is the answer for a container that is not a `TabItem`.

⭐ **Checked by [`BNXQ1009`](../xamlquality.md#rules)**, which reads what names each generated row: a container style or theme, the item template's root, and last the `ToString()` of the type the template's `x:DataType` names. Measured on 12.1.3 for the rule: a `TextBlock` root with text names a tab, and so does a panel root that declares `AutomationProperties.Name`. The second holds from 12.1.2 on; before it, the framework's source reads only a `TextBlock` root's text.

### A `TreeViewItem` generated from `ItemsSource` has NO automation name — not from the template, not from `ToString()`

**Symptom:** A screen reader announces *nothing at all* for every row of a navigation tree, while the AXAML plainly contains `AutomationProperties.Name` and the `TreeView` itself is correctly named.

Same underlying rule as the `TabControl` entry above — the container's name does not come from the `ItemTemplate` — but the fallback is different, and that changes the fix:

| Container | Fallback when the template root is not a lone text element | Fix |
|---|---|---|
| `TabItem` | the item's `ToString()` → announces the **type name** | override `ToString()` |
| `TreeViewItem` | **nothing — an empty name** | `AutomationProperties.Name` on the container, via a `Style` |
| `ListBoxItem` | the item's `ToString()` → announces the **type name** | either works — see the `ListBox` entry below |
| `ComboBoxItem` | the item's `ToString()` → announces the **type name**, and a `record`'s synthesized one announces **every property** | override `ToString()` |
| `ItemsControl` | **not in this class** — its `ContentPresenter` takes no focus, so the name comes from whatever focusable control the template contains | name that control |

⚠ **A `record` used as an `ItemsSource` item is the worst case of the `ToString()` fallback**, because the synthesized implementation is plausible-looking text rather than an obviously-wrong type name: `EssentialsEnumOption { Value = NotSet, Label = Not set, Description = Writes nothing… }` announced for every row. Measured on `OpenCodeEssentialsView`'s picker: with `public override string ToString() => Label;` the four rows announce `Not set` / `Never update` / `Notify only` / `Update automatically`. ⭐ Return the **label**, never the committed value — the value is an internal discriminator.

⛔⛔ **A `ToString()` override does NOT fix a `TreeViewItem`.** Measured: a probe override returning `"PROBE-" + Title` on `NavigationNodeViewModel` never reached UIA — all 26 rows stayed empty. The empty name is itself the tell, because `ToString()` can never *return* empty.

⛔⛔ **A lone bound `TextBlock` as the template root does NOT supply the name either.** Both `ItemsSource`-bound navigation trees in two applications were broken, measured via a UIA `ControlViewWalker` census on both running apps:

| View | Template root | Rows before | Rows after |
|---|---|---|---|
| the first app's `Views/MainWindow.axaml` | `Panel` (divider `Border` + icon/title `StackPanel`) | 26 × `[]` | 24 × `[Essentials]`, `[Claude Code]`, `[General]`, … |
| the second app's `Views/MainWindow.axaml` | a single `<TextBlock Text="{Binding Title}" />` | 3 × `[]` | `[OpenCode]`, `[OpenCode TUI]`, `[Artifacts]` |

Each tree's own `Tree` element was already named `Settings navigation` in both apps, which is part of why this survived so long — the container is named, so a spot check looks healthy.

⚠⚠ **Beware the harness recipe that hid this.** The UIA navigation recipe in the applications' notes locates a page by finding the `Text` **leaf** whose name is the page title and walking **up** to its `TreeItem` ancestor. That works, and it made the second app's tree look correctly labelled when only the inner `TextBlock` ever was. A first draft of the guard below trusted that and passed any lone-text template — an escape hatch that would have vouched for a tree announcing nothing. **Read the container's own `Name`, not a descendant's.**

**Fix** — a style setter on the generated container:

```xml
<Style Selector="TreeViewItem" x:DataType="libvm:NavigationNodeViewModel">
    <Setter Property="AutomationProperties.Name" Value="{Binding Title}" />
</Style>
```

⚠ **`x:DataType` on the `Style` is required**, not decorative: without it the setter's binding is a reflection binding, which is an `IL2026` trim error in this repo. It compiles clean with it.

⚠ **Do not name a decorative row.** The two divider nodes carry the vestigial `Title` `"─────────────"` — thirteen box-drawing characters the template has never rendered (it draws a 1px `Border`) — so binding `Name` to `Title` made them announce thirteen glyphs each. `AutomationProperties.AccessibilityView="Raw"` drops an element from the control view; applying it to every row took the census from 26 to 0, confirming the lever. `BoolToAccessibilityViewConverter` applies it to dividers only, so a screen reader walks 24 rows rather than 26.

⛔ **`AxamlAccessibilityCoverageTests` scored both files clean, and a baseline of zero was quoted as evidence.** Guarded instead by `ItemsSourceBoundTreeViewsTests`, which requires every `ItemsSource`-bound `TreeView` to declare a container-naming `Style` — no exceptions, for the reason above. Canaried in both directions and per-file: dropping either app's style reds only that app, dropping both names both, and a *scoped* `TreeView > TreeViewItem` selector is still accepted (the `>` inside the attribute value breaks a naive tag regex — the guard skips quoted strings).

⭐ **Checked by [`BNXQ1009`](../xamlquality.md#rules)**: a `TreeView` generated from `ItemsSource` is reported, whatever its template shows, unless its `ItemContainerTheme` or a `Style` for `TreeViewItem` that reaches it sets `AutomationProperties.Name`. Measured on 12.1.3 for the rule: either way names the nested levels too.

### A `ListBox` bound to `ItemsSource` announces the item's type name for every row

**Symptom:** A screen reader reads `Bennewitz.Ninja.<…>.SomeViewModel` for each row of a list, once per row, while the rows render perfectly on screen.

Third container type, same rule, and **all four `ItemsSource`-bound ListBoxes across the same two applications had it** — the pattern's hit rate is now 8 for 8 across `TabControl`, `TreeView` and `ListBox`. Found by running one of them and reading the search results after building an unrelated feature on that surface:

| View | Item type | Rows before | Rows after |
|---|---|---|---|
| `Views/MainWindow.axaml` (search results) | `SearchResultViewModel` | 5 × `[…Search.SearchResultViewModel]` | `[share, OpenCode › Sharing. Critical: On auto, every session is uploaded to a shareable link.]` |
| `Views/HooksEditorView.axaml` | `HookEventGroup` | type name | `[PreToolUse, 2 hooks]` |
| `Views/McpServersEditorView.axaml` | `McpServerEntry` | type name | `[my-server, stdio]` |
| `Keybinds/OpenCodeKeybindEditorView.axaml` | `OpenCodeKeybindActionViewModel` | type name | `[Share current session, <leader>s]` |

⚠ **Only the first row of that table was measured before and after.** The other three are the same container type generated the same way and were fixed by the same mechanism; the guard proves the override is present, but they have not individually been seen on screen.

**Fix** — either the `ToString()` override (as for a `TabItem`) or a container-naming `Style` (as for a `TreeViewItem`). Both genuinely work here, which is why `ItemsSourceBoundListBoxesTests` accepts either while its two sibling guards each require exactly one. The convention is an `AccessibleName` property with `public override string ToString() => AccessibleName;`, matching `OpenCodeArtifactTabViewModel`.

⭐ **Put in the announcement whatever the row conveys visually and only visually.** Each fix above carries a count, a transport, a key summary, or a severity, because those are rendered beside the label and a reader gets none of them otherwise. A row whose dot says "Critical" is the clearest case: the dot's own `HelpText` is on an inner `TextBlock`, and a reader announcing the **container** does not necessarily read a child's help text.

⚠ **An `ItemsControl` is not in this class and is deliberately not scanned.** It generates non-focusable `ContentPresenter`s, so the announced name comes from the focusable control inside the template. One app's search popup is an `ItemsControl` of `Button`s carrying an explicit `AutomationProperties.Name`, which is why the *same view-model* was broken in one app and correct in the other — a per-app difference no view-model test can see.

⭐ **Checked by [`BNXQ1009`](../xamlquality.md#rules)**, for a `ListBoxItem` and a `ComboBoxItem` as for a `TabItem`. ⚠ A `Style` whose selector is `ListBoxItem` alone does not reach a `ComboBoxItem`, although one derives from the other, because a type selector matches exactly: write `:is(ListBoxItem)` or `ComboBoxItem`. Measured on 12.1.3. ⚠ So a type selector naming `Control` matches no real control at all, every one being a subclass: in a `Grid`'s `Styles`, `Control.x` setting `VerticalAlignment` to `Top` left a `TextBlock` with the class at `Stretch`, where `:is(Control).x` and `TextBlock.x` set it. Measured on 12.1.3 headless on Linux, in a row template where such a style had matched nothing since a port, and here on Windows, each twice.

### `AutomationProperties.Name` is IGNORED on a `TextBlock` — its `Text` always wins

**Symptom:** A screen reader announces a glyph, an icon character, or the visible text, no matter what `AutomationProperties.Name` is bound to. No warning, no binding error.

Avalonia's `TextBlock` peer reports the control's own `Text` as its automation name. An explicit `AutomationProperties.Name` does not override it. Measured through UIA on the running app: a severity dot bound to a full sentence announced `▲`, and a banner bound to `"Critical: …"` announced its visible sentence instead.

⛔ **This makes a whole class of markup a silent no-op.** One application had **15** `AutomationProperties.Name="{Binding DisplayName}"` attributes on `TextBlock`s; every one is dead. Nobody noticed because in each case the `Text` *already* equals `DisplayName`, so the announced result was accidentally correct.

⚠ **Wrapping the `TextBlock` to carry the name makes it worse, two ways** — both measured:

| Wrapper | Result |
|---|---|
| `Border` | **no automation peer at all**, so the element vanishes from the control view |
| `ContentControl` | same — no peer, element absent |

Combined with `AutomationProperties.AccessibilityView="Raw"` on the inner glyph, the indicator became *invisible* to assistive tech — strictly worse than announcing the glyph.

**Fix:** use `AutomationProperties.HelpText` for the sentence and let `Text` be the name. UIA announces name then help text, so the user hears `"▲, Critical: Filesystem snapshots are your undo."` This is also already the convention in `PropertyEditorWrapper.axaml`, where each property's description rides `HelpText` on its label.

⭐ **A UIA dump reports `Name` by default, so `HelpText` looks absent unless you ask for it** — read `element.Current.HelpText` explicitly before concluding the annotation did not apply.

**Where the announcement must differ from the text**, `HelpText` is not enough, since what is announced still begins with the text. A `TextBlock` of the application's own does it, with a peer that prefers the name:

```csharp
public sealed class NamedTextBlock : TextBlock
{
    protected override Type StyleKeyOverride => typeof(TextBlock);   // so styles for TextBlock still reach it

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    private sealed class Peer(NamedTextBlock owner) : TextBlockAutomationPeer(owner)
    {
        protected override string? GetNameCore() =>
            AutomationProperties.GetName(Owner) is { Length: > 0 } name ? name : base.GetNameCore();
    }
}
```

Measured on Avalonia 12.1.6 and 12.2.2, in a window on Windows read through UI Automation, alike. With the text `Hello, Grace.` and the name `Greeting: Hello, Grace.`, a stock `TextBlock` gave the text and this one the name. With no name, or an empty one, it gave the text. A name set later was read as set, a style for `TextBlock` reached it, and it was in the control view and the content view. A screen reader itself was not tried.

### `AutomationProperties.HelpText` hides a validation error from a screen reader

**Symptom:** An input shows its error on the screen, and a screen reader never says it.

**Cause:** Read in the source at 12.2.2: `ControlAutomationPeer.GetHelpTextCore` gives the first of these that is not blank: the help text, the validation errors, a tooltip that is a string, the placeholder.

**Measured**, by the peer's `GetHelpText()` on a `TextBox` with a tooltip and a placeholder: with a help text, "help", error or not. With none, the error; with neither, the tooltip.

⚠ An error that is an `Exception` is read by its `ToString()`: "System.Exception: too long". One that is a string is read as it is.

**Fix:** Give the help text only while `DataValidationErrors.HasErrors` is false.

Measured on Avalonia 12.1.6 and 12.2.2, headless with Skia, on Windows and Linux, alike. A screen reader itself was not tried.

### Taking an `AutomationId` away changes nothing where the control has a `Name`

**Symptom:** A test finds a control by its automation id. To see the test fail, the `AutomationId` is taken out of the markup, and the test still passes.

**Cause:** A control's peer answers `AutomationProperties.AutomationId`, and where none is set, its `Name`. With `x:Name="Copy"` beside an id of `Copy`, the answer is `Copy` with or without the id.

**Fix:** To break it, give the control a different id, not none. An empty one breaks it too, since a peer answers the empty id and not the name. A test can tell the two apart first by reading the attached property: `AutomationProperties.GetAutomationId(control)` is null where only the name answers. For the control itself, [`BNXQ1007`](../xamlquality.md#rules) reports one with a name and no id.

Measured on Avalonia 12.1.6 and 12.2.2, headless, on Windows and Linux, alike.

### A `ContentControl` names itself with its content's raw text, the mnemonic underscore and any emoji included

**Symptom:** A `Button` whose content is `_Save` reports the automation name `_Save`, and one whose content starts with an emoji reports the emoji as part of its name. A UI test that looks the button up by its visible text, `Save`, does not find it.

**Cause:** With no `AutomationProperties.Name`, `ContentControlAutomationPeer` takes the name from the presented text, and a string is presented by an `AccessText` whose `Text` keeps the underscore that marks the access key. Measured on 12.1.3, headless: `Button` `_Save` gave `_Save`, `CheckBox` `_Remember me` gave `_Remember me`, `Button` `💾 Save` gave `💾 Save`, and `Label` `_Name` gave `Name`, since a `Label` strips it. With `AutomationProperties.Name="Save"`, the `Button` gave `Save`.

**Fix:** Set `AutomationProperties.Name` on every content control whose content carries an access key or a glyph. `BNXQ1002` requires it on interactive controls.

### An `AutoCompleteBox` reports `ControlType.Group`, and a `NumericUpDown`'s inner `TextBox` is a separate element that needs its own name

**Symptom:** A UIA sweep that queries the obvious control types — `Edit`, `ComboBox`, `CheckBox` — finds the free-form pickers **missing** and reports several unnamed `Edit` elements instead. It reads exactly like `AutomationProperties.Name` having been ignored.

**It has not been.** Measured on an application's Essentials page, where three `AutoCompleteBox`es and three `NumericUpDown`s each carry `AutomationProperties.Name="{Binding Title}"`:

| Control in markup | What UIA actually exposes |
|---|---|
| `AutoCompleteBox` | one `ControlType.Group`, **correctly named**, keyboard-focusable — plus one `ControlType.Edit` child (its templated `TextBox`), which was unnamed and is the element that actually takes focus |
| `NumericUpDown` | one `ControlType.Spinner`, **correctly named** — plus one `Edit` child that was unnamed and takes the focus, and two `Button`s that announced their own type name |

So the name arrives — but it arrives on the composite's own peer, and the inner `TextBox` is a distinct element that had no name of its own. Both apps behaved identically, and had since the first `NumericUpDown` shipped.

⛔ **That distinction is the whole defect, because the composite never HOLDS focus.** Measured with `HasKeyboardFocusProperty`: True on the inner `Edit`, False on the correctly-named `Spinner` above it. So the `AutomationProperties.Name` every view carefully binds sat on an element a screen-reader user never lands on — 6 number fields and 8 pickers. **Fixed 2026-09-08** by copying the host's name down to the part, in the same theme file as the spin buttons below. No new string: the name is the host's own, already localised by whatever the view bound.

```xml
<Style Selector="NumericUpDown /template/ TextBox#PART_TextBox">
    <Setter Property="AutomationProperties.Name"
            Value="{Binding $parent[NumericUpDown].(AutomationProperties.Name)}" />
</Style>
```

⚠ **Scope such a selector to the control whose `TemplatedParent` OWNS the part, which is not always the one it renders inside.** `PART_TextBox` draws within the `ButtonSpinner` but belongs to the `NumericUpDown`'s template, so a `ButtonSpinner /template/` selector — the natural guess from the UIA tree — matches nothing. UIA shows nesting; it never shows template ownership. Read `TemplatedParent` from a headless dump instead of reasoning about it; the guard asserts it so the selector and the test cannot drift apart.

A host the view left unnamed copies down an empty string and stays unnamed — deliberately, so this cannot paper over a genuinely missing name. One `AutoCompleteBox` on an application's Model & Effort page is in exactly that state, and the app-wide count of blank-named focusable `PART_TextBox` instances went 15 → 1 rather than to zero for that reason. The container and the focused field now carry the same name, so a screen reader may say it twice; that verbosity is the right side of the trade against a focused field with no name at all.

⛔ **The trap is the probe, not the app.** Enumerate by `TrueCondition` and read `Current.ControlType.ProgrammaticName`, or filter to `Current.IsKeyboardFocusable` — the focus targets are what a screen reader actually lands on. ⛔ They did **not** line up with the markup one-for-one, which an earlier revision of this entry claimed: the composite reports itself focusable yet never holds focus, so the focusable set included both it and its unnamed inner `Edit`. `IsKeyboardFocusable` tells you what *can* take focus; only `HasKeyboardFocusProperty` tells you what *does*. `AutomationElement.FocusedElement` is no substitute — it is global, and from an agent session the app usually cannot be brought foreground, so it returns the desktop's `Pane class=#32769`. Querying a hand-picked list of control types produced a confident false conclusion here, and the count of unnamed `Edit`s (six) happened to look like a plausible defect: 3 + 3.

⚠ **A `NumericUpDown`'s spin buttons announced `Avalonia.Controls.PathIcon`** — same `ToString()` fallback as the `ItemsSource` container cases above, because Avalonia's default template gives them no name and their content is a `PathIcon`. Twelve of them in one application (Essentials, General, Sandbox, Backup / Restore) and six on another's Essentials page. **Fixed 2026-09-08.**

⛔ **On Avalonia 12.2.2 they announce nothing at all**, so a guard that looks for a type's name passes on them. Measured headless on 2026-12-23, on 12.1.3 and 12.2.2 under Fluent, Simple and Semi: a button whose content is a control is named by the first text that control shows, and has an empty name when it shows none. Both spin buttons, whose content is a `PathIcon`, or a `Path` under Simple, went from the type's full name to an empty one, and so did a `Button` holding a `PathIcon`; a `Button` holding a panel with an icon and a `TextBlock` went from `Avalonia.Controls.StackPanel` to the text. Content that is data still falls to `ToString()`: Semi's clear button, whose content is a geometry, announces `Avalonia.Media.StreamGeometry` on both. Look for an empty name as well as a type's. The fix below names the button on either version.

This one cannot be fixed from a view, and no widening of the AXAML scan reaches it: the buttons exist only inside `ButtonSpinner`'s control template, so there is no element in any markup to annotate or to scan. They are named from the theme instead — `src/ScopedEditors.AvaloniaUI/Themes/AccessibilityNames.axaml` in [`Bennewitz.Ninja.AppKit`](https://github.com/JanusMael/Bennewitz.Ninja.AppKit), included by `SemiBundle.axaml`, which is the one line both apps' `App.axaml` already take from the shared library:

```xml
<Style Selector="ButtonSpinner /template/ RepeatButton#PART_IncreaseButton">
    <Setter Property="AutomationProperties.Name"
            Value="{x:Static loc:WrapperStrings.LabelSpinnerIncrease}" />
</Style>
```

The `/template/` combinator is not optional — a selector without it does not reach an element that lives inside a control template. The two strings come from `WrapperStrings` so a host localises them through the same `Resolver` hook as the wrapper chrome.

**Guard:** ScopedEditors' `tests/ScopedEditors.Tests/Themes/TemplatePartAutomationNameTests.cs` builds a real templated `NumericUpDown` on the headless UI thread — in an app that loads exactly the host's `SemiBundle.axaml` include — and reads its automation PEERS, because the `ToString()` fallback lives in the peer and only the peer can show it is gone. It asserts its own premise first (one `ButtonSpinner`, one button per part name), since a template whose parts get renamed would otherwise hand the test an empty set to pass over.

⭐ **Related:** `CopyFromScreen` captures the **physical screen**, so screenshotting a background window silently yields whatever is on top of it — for one run here, the editor that launched the harness. Force the window foreground first (`ShowWindow` + `SetWindowPos` topmost + `SetForegroundWindow`) or treat the UIA dump, not the image, as the evidence.

### Semi's templates hold interactive parts with no name, tooltip or id of their own

**Symptom:** A walk of the automation tree, or of the visual tree, that holds every `Button`, `ToggleButton`, `RepeatButton` and `TextBox` to a name, a tooltip and an id reports parts that appear in no view's markup, however carefully every view names its controls.

**Cause:** Semi.Avalonia 12.1.0's templates write interactive parts and give them none of the three:

| Control | Parts with no name, tooltip or id |
|---|---|
| `TextBox` | `PART_ClearButton`, a `Button`, and `PART_RevealButton`, a `ToggleButton`, or from 12.1.0.2 a `ToggleSwitch`, both hidden by default |
| `NumericUpDown` | `PART_TextBox`, and its `ButtonSpinner`'s `PART_IncreaseButton` and `PART_DecreaseButton` |
| `AutoCompleteBox` | `PART_TextBox` |
| `ComboBox` | `ClearButton` and `PART_EditableTextBox`, hidden while it is not editable |
| `Expander` | `ExpanderHeader`, a `ToggleButton` |

A `ScrollBar`'s four `RepeatButton`s and its `Thumb` are the exception: the template names them, in English, as "Line up", "Column left", "Position" and the rest.

**Fix:** Name a part from the theme, with a style that reaches into the template, as the `NumericUpDown` entry above does for its inner `TextBox` and its spin buttons, scoped to the control whose template owns the part. Where the template sets the value itself, as the scroll bar's does its names, the style needs an activator, by [the `TemplateBinding` entry](style-precedence.md#a-templatebinding-is-held-at-template-priority-a-conditional-style-aimed-at-the-part-beats-it-an-unconditional-one-does-not). A walker that treats these parts as findings needs either the names or a list of the parts it leaves to the theme.

Measured on Avalonia 12.1.3 with Avalonia.Headless and Semi.Avalonia 12.1.0, headless, `new SemiTheme()` on the application, not reproduced here. The theme's markup is not in a consumer's scanned markup, so no rule in this repository can see these parts.

⚠ **A selector by the exact type loses `PART_RevealButton` from Semi 12.1.0.2**, silently. Measured there and on 12.2.0: `ToggleButton#PART_RevealButton` picks nothing, since a type selector asks for the style key itself, and `:is(ToggleButton)#PART_RevealButton` picks it in every version. On 12.1.0 both do.
