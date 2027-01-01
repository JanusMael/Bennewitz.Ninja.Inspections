# Style precedence

Adding a lesson? Start at the root, [Avalonia gotchas](../avalonia-gotchas.md).

> The first two entries below are the *value-precedence* traps that make a correct-looking style silently do nothing.

### A local value OUTRANKS every Style setter — a styled property must not also be set as an attribute

**Symptom:** A conditional class (`Classes.foo="{Binding Bool}"`) is applied correctly and the selector matches, but the visual never changes. Selector specificity, `!important`-style tricks, and reordering all fail to help.

**Cause:** Avalonia's value precedence, as `BindingPriority` orders it at 12.1.3, is **Animation > LocalValue > StyleTrigger > Template > Style > Inherited**, then the property's default: a style whose selector has an activator, such as a class or a pseudo-class, sets at `StyleTrigger`, and one without at `Style`, as the next entry shows. A control theme's setter is at `Style` as well, so it beats an inherited value: in a window with a `FontSize` of 30, a control whose theme sets 12 has 12, and one whose theme sets none has 30. Writing `BorderBrush="Transparent"` as an *attribute* sets a **LocalValue**, which beats **every** Style setter regardless of selector. The style isn't losing on specificity — it's outranked by category, so it can never win.

This is the same priority rule that forces `MarkdownBodyView` to re-colour Markdown.Avalonia's output with a tree-walk: the package writes `Foreground` inline at LocalValue priority, so no Style setter can override it.

**Fix:** Put **both** states in styles. The element declares no attribute for that property; the default comes from a base-class style and the active state from a more specific one.

```xml
<!-- BAD: BorderBrush="Transparent" below is a LocalValue, so it outranks the
     setter above no matter what. The orange can never appear. -->
<StackPanel.Styles>
    <Style Selector="Border.nav-filter">
        <Setter Property="BorderBrush" Value="#FFF57C00" />
    </Style>
</StackPanel.Styles>
<Border Classes.nav-filter="{Binding FilterFromNavigation}"
        BorderBrush="Transparent"
        BorderThickness="2" />

<!-- GOOD: default AND active both come from styles -->
<StackPanel.Styles>
    <Style Selector="Border.filter-frame">
        <Setter Property="BorderBrush" Value="Transparent" />
    </Style>
    <Style Selector="Border.filter-frame.nav-filter">
        <Setter Property="BorderBrush" Value="#FFF57C00" />
    </Style>
</StackPanel.Styles>
<Border Classes="filter-frame"
        Classes.nav-filter="{Binding FilterFromNavigation}"
        BorderThickness="2" />          <!-- BorderThickness is fine: no style sets it -->
```

Note `BorderThickness` may stay an attribute — nothing styles it, so there's no conflict. The rule is only about properties a style also sets. Keeping a constant thickness with a transparent default is what stops the layout shifting when the frame appears.

Working reference: `Button.hint-segment` / `.active` in `GuidedRuleBuilderView.axaml` — its default `Background="Transparent"` is a *Style setter*, which is exactly why its conditional `.active` override works.

### A `TemplateBinding` is held at `Template` priority: a conditional style aimed at the part beats it, an unconditional one does not

**Symptom:** A style aimed into a control's template at a named part, such as `MyControl /template/ Border#Part` setting the part's `Background`, changes nothing where the template gives the part that property by `TemplateBinding`. The same style with a class or a pseudo-class in its selector, `MyControl.marked /template/ Border#Part` or `MyControl:focus /template/ Border#Part`, applies.

**Cause:** Read in Avalonia's source: `BindingPriority` orders Animation, LocalValue, StyleTrigger, Template, Style and Inherited, `StyleTrigger`'s own remark being a `:pointerover` that overrides a template's background, and `StyleInstance` gives a style `StyleTrigger` priority when it has an activator and `Style` otherwise. The template's binding holds the part's value at `Template`, so an unconditional style, at `Style`, sits below it, and a conditional one, at `StyleTrigger`, above it.

**Fix:** Make a style that must beat the template's binding conditional, with a class or a pseudo-class; that is how WPF's trigger that paints a part by name ports. Semi's own `TextBox` does so: its `^:focus /template/ Border#PART_ContentPresenterBorder` setter beats the template's `BorderBrush="{TemplateBinding BorderBrush}"`.

Measured on Avalonia 12.1.3 with Avalonia.Headless and Skia, and Semi.Avalonia 12.1.0.1, dark variant, headless on Linux, not reproduced here: in a templated control whose compiled `ControlTheme` gives it a template of one `Border#Part` with `Background="{TemplateBinding Background}"`, its own `Background` set by its theme, `MyControl /template/ Border#Part` setting magenta left the part the template's green, all 4,800 px, and the part's `GetDiagnostic(Border.BackgroundProperty)` reported `Template` priority, the style's frame attached and active at `Style`, below the template's. With the class set, or `IsFocused` asserted, the part was magenta, all 4,800 px, at `StyleTrigger`. 12 processes in three passes read the same. Semi's own `TextBox`, focused, with its `BorderBrush` `Transparent`, drew its part `#54A9FF`, 448 px. Not measured: the unconditional form nested in a `ControlTheme`, `^ /template/ …`, and a template built in code.

⚠ **A value the template writes itself is held at `Template` as well, not only one it binds.** Measured on Avalonia 12.1.3 with Avalonia.Headless and Semi.Avalonia 12.1.0, headless, not reproduced here: Semi's scroll bar template names its buttons in English, `AutomationProperties.Name="Column left"` among them. `ScrollBar /template/ RepeatButton#PART_LineUpButton` setting `AutomationProperties.Name` left Semi's name. `ScrollBar:not(.never) /template/ RepeatButton#PART_LineUpButton` and `ScrollBar /template/ RepeatButton#PART_LineUpButton:not(.never)` set the style's: a `:not()` is an activator too, wherever it stands in the selector, so it serves as one that always holds. `ScrollBar:horizontal /template/ RepeatButton#PART_LineUpButton` set the style's name on the horizontal bar and left Semi's on the vertical one. So a style that names, or otherwise sets, a theme's template parts needs an activator wherever the template sets that value, and with a plain selector it fails without a word.

⭐ **Checked by [`BNXQ1018`](../xamlquality.md#rules)**: a style with no condition, in its selector or in one it is nested in, that sets a property every template the scan holds for the control gives the part itself. Measured here for the rule on 12.1.3, headless: the template's value stood whether it was a `TemplateBinding`, a literal, a `StaticResource`, a `DynamicResource`, a `Binding` or an attached property, and whether the style stood in the application's styles or nested in the control's own `ControlTheme`, `^ /template/ …`; a class, a pseudo-class, a `:not()` or a `ContainerQuery` around the style made the style's win. Where the template is not in the scanned markup, as a framework theme's is not, the style is named in `Skipped`.

### A binding in a style counts as having a value before it has one, so what lies beneath does not show

**Symptom:** A control falls back to a property's default, and not to what its theme or a lower style gives, for as long as a style's binding waits for its value.

**Cause:** Read in the source at 12.2.2: for a binding in a style, `HasValue()` is true from the start (`UntypedBindingExpressionBase`), so it takes the property, with the default for want of a value. A binding set on the control itself does not.

**Measured**, with a `MaxWidth` of 50 in a lower style, or in a control theme, alike:

| The binding, which has no value yet | `MaxWidth` before its value |
|---|---|
| in a style, on a null `DataContext` or an observable that has given nothing | **infinity, the default** |
| in a style, with `FallbackValue=7` | 7 |
| set on the control itself | 50 |

**Fix:** Give a style's binding a `FallbackValue`, the value that should show until then. A package cannot offer a fallback at a low priority under a host's style whose value comes late.

Measured on Avalonia 12.1.6 and 12.2.2, headless with Skia, on Windows and Linux, alike.

### A control's `Styles` apply to the control itself, as well as to its descendants

**Symptom:** A style meant for the controls inside another, such as `<Style Selector="Border">` in a
`Border`'s own `<Border.Styles>`, restyles that `Border` too.

**Cause:** A control applies the styles in each ancestor's `Styles` collection, the outermost first,
and then the styles in its own (`StyledElement.ApplyStyles`, read at 12.1.3), so its own collection is
matched against it like any other. Measured on 12.1.3, headless, under Fluent, Simple and Semi
12.1.0.1: a `Border` whose own `Border.Styles` held `Border.foo`, with `Classes.foo` bound to a
property that is `true`, took that style's `Background`, and so did a `Border` in a control template
styled from its own `Border.Styles`.

**Fix:** Give a style meant only for what a control holds a selector the control itself does not
match, such as a class only those controls carry. A style for the control itself reaches it from its
own `Styles` as well as from an ancestor's. If a class-driven style does nothing, look for a local
value first: an attribute that sets the same property outranks every style, as the first entry of
this section explains.

```xml
<!-- Restyles the outer Border as well as the inner one -->
<Border>
    <Border.Styles>
        <Style Selector="Border">
            <Setter Property="Background" Value="Transparent" />
        </Style>
    </Border.Styles>
    <Border />
</Border>

<!-- Restyles only the inner Border -->
<Border>
    <Border.Styles>
        <Style Selector="Border.inner">
            <Setter Property="Background" Value="Transparent" />
        </Style>
    </Border.Styles>
    <Border Classes="inner" />
</Border>
```

### A subclass that borrows its base's theme through `StyleKeyOverride` is not selected by a type selector naming its own type

**Symptom:** A style that reaches into a custom control through the control's own type, such as `controls|MessageTextBox TextBlock.message`, never applies, and nothing is logged. The control derives from a framework control and returns the base's type from `StyleKeyOverride`, to borrow its theme. Written with the base's type, `TextBox TextBlock.message`, the same style applies. A style through `:is()` of the control's own type misses it the same way.

**Cause:** A type selector and `:is()` both read the control's style key, which `StyleKeyOverride` makes the base's. `TypeNameAndClassSelector.Evaluate` takes `control.StyleKey ?? control.GetType()`; a type selector then requires exactly that type, and `:is(T)` requires that `T` be that type or one of its bases. A subclass is never a base of its own base, so `:is()` of its type selects nothing either. Read in the source at 12.1.3.

**Fix:** Name the type the style key gives, the base, in the selector, or give the control a style class and select by that.

Measured on Avalonia 12.1.3 with Semi.Avalonia 12.1.0.1, headless on Linux, not reproduced here: for a `MessageTextBox : TextBox` returning `typeof(TextBox)`, the styles `controls|MessageTextBox TextBlock.message`, setting `Opacity` to 0.56, and `controls|MessageTextBox TextBlock.message.error`, setting a `Foreground` from the palette, never applied, and written with `TextBox` they did. Two fixtures held it, one reading the effective `Opacity` and `Foreground` and one the captured pixels, each checked by mutation. Measured again on Avalonia 12.1.3 with Semi.Avalonia 12.1.0, headless, not reproduced here: for a `Button` subclass returning `typeof(Button)`, a style whose selector is `OfType` of the subclass and one whose selector is `Is` of it each selected nothing, while a style for `Button`, and one for the control's style class, reached it.
