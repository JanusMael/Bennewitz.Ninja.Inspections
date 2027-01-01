# Selectors and classes

Adding a lesson? Start at the root, [Avalonia gotchas](../avalonia-gotchas.md).

### In a selector with a comma, an unqualified setter property is looked up on the alternatives' common base

**Symptom:** A style for two controls that both have a `ShowMinimap`, `<Style Selector="local|A, local|B">` with `<Setter Property="ShowMinimap" …/>`, fails to build with `AVLN2000: Unable to resolve suitable regular or attached property ShowMinimap on type …TemplatedControl`, and the runtime loader throws the same. Qualified with one control's name it builds, and can leave the other control unstyled without a word.

**Cause:** The XAML compiler takes a selector with a comma to target the nearest base class its alternatives share, and resolves an unqualified setter property on that type. A qualified property, `local:A.ShowMinimap` or `(local:A.ShowMinimap)`, resolves on the named type. The setter reaches `B` only when `B` shares that property through `AddOwner`, which for a styled property registers the same property object; a `ShowMinimap` that `B` registers on its own is never set. Measured on 12.1.3, headless, with two `TemplatedControl`s: unqualified, the build failed with `AVLN2000` and the runtime loader threw the same message. Loaded at runtime, `local:A.ShowMinimap`, `local:B.ShowMinimap` and `(local:A.ShowMinimap)` each set both controls when they shared the property, as did the first when compiled, and `local:A.ShowMinimap` set only `A` when `B` registered its own.

**Fix:** Qualify the setter's property with its owner, and share the property with `AddOwner` so that one setter styles every control in the selector. Where each control registers its own, give each its own style.

⚠ **A direct property can be styled the same way**, when it has a setter and the style has no activator such as `:pointerover`: one setter set it on both controls. With an activator the style builds, and applying it throws `InvalidOperationException`: "Cannot set direct property … because the style has an activator." Measured the same way.

### A style that selects by a class alone does not compile once it has a setter

**Symptom:** `<Style Selector=".accent">` with `<Setter Property="Foreground" …/>` fails to build with `AVLN2200: Can not find parent Style Selector or ControlTemplate TargetType. If setter is not part of the style, you can set x:SetterTargetType directive on its parent.` The setter is part of the style, so the message's own advice reads as if it does not apply.

**Cause:** The XAML compiler types a setter by its style's selector, and a selector that names no type gives it none: the selector's first part has no target type, and a class, like any part that names no type, passes on the target type of the part before it (`AvaloniaXamlIlSelectorTransformer`, `XamlIlSelectorInitialNode.TargetType` and `XamlIlStringSelector.TargetType`). `AvaloniaXamlIlSetterTransformer` then finds the style with no target type and throws. Read in the source at 12.1.3.

**Fix:** Put `x:SetterTargetType="StyledElement"`, or a narrower type every element the class marks derives from, on the `Style`: the directive gives the style the target type the selector does not, and leaves the selector as it is. An unqualified setter property is then looked up on that type; one that names its owner, `TextElement.Foreground`, is found through the owner whatever the target type. Where every element the class marks is one type, `TextBlock.accent` gives the selector a type instead.

Measured on Avalonia 12.1.3 with Semi.Avalonia 12.1.0 and Avalonia.Themes.Fluent 12.1.3, not reproduced here: 22 such styles failed the build, and each built with the directive.

### A class in a selector takes letters, digits, `-` and `_`, and an unclosed `[` crashes the parser

**Symptom:** A class name holding punctuation, written into a selector such as `Border.scope/a`, fails to parse with "Expected an identifier", or a character such as `.` or `:` silently splits it into two selector parts. An unclosed `[`, as in `Border.scope[b`, fails with `IndexOutOfRangeException`, "Index was outside the bounds of the array.", where the parser's own message would say "Expected '='". At build time the compiler reports any such failure as "Unable to parse selector: " followed by the exception's message.

**Cause:** A class is an identifier: letters, digits, `-`, `_`, and the connectors, joiners and combining marks of other scripts. `#`, `,`, `.`, `:`, `>`, `^`, a space and a tab end it and start another part of the selector; most other punctuation is refused, `/` with "Expected 'template'". A `[` after a class opens a property selector, and at the end of the text `SelectorGrammar.ParseProperty` calls `CharacterReader.TakeIf('(')`, whose `Peek` reads the first character of an empty span. The compiler parses with the same grammar and wraps any exception from it (`AvaloniaXamlIlSelectorTransformer`). Read in the source at 12.1.3.

**Fix:** Name classes with letters, digits, `-` and `_` only, including classes added in code that a selector must match. Read "Index was outside the bounds of the array" from a selector as an unclosed `[`.

Measured on Avalonia 12.1.3, not reproduced here: of 108 characters tried in `Border.Scope-a<c>b` through `SelectorGrammar.Parse` at run time, 71 left the class whole, 8 split it, and 29 were refused, 27 with "Expected an identifier", `/` with "Expected 'template'" and `[` with the exception. The compiler's message for `[` is read from the source, not seen in a build.

⭐ **Checked by [`BNXQ1014`](../xamlquality.md#rules)**, for a class markup sets: one no selector can name. A control takes it without a word, since `Classes` refuses only a name that starts with `:`. Measured here for the rule on 12.1.3: `scope/a`, `a.b`, `a:b`, `2col`, `-wide`, `a#b` and `a+b` were each set, and none was picked by a selector that spells it. A class added in code, and the selector itself, are outside its reach.

### After an attached property, a selector takes no further `[`, unless a class or `:is()` stands between

**Symptom:** A style for a control with two attached properties set, `Border[(a|Own.Flag)=True][(a|Own.Other)=True]`, fails to build with `AVLN2201: Unable to parse selector: Expected an identifier, got '['`. Two plain properties in a row, `Border[IsEnabled=True][IsVisible=True]`, build.

**Cause:** Read in the source at 12.2.2: after a type, a class, a name, `:is()` or a plain property, the parser looks for a `[`; after an attached property, or a `:not()`, it does not, and reads the `[` as the start of a type's name (`SelectorGrammar`, `ParseAttachedProperty` returning `State.Middle` where `ParseProperty` returns `State.CanHaveType`). So it is not two attached properties that are refused but anything in `[` after one.

**Fix:** Any of these:

- Put the attached property last: `Border[IsEnabled=True][(a|Own.Flag)=True]`.
- Put an `:is()` of the type, which changes nothing else, or a class the control has, between two: `Border[(a|Own.Flag)=True]:is(Border)[(a|Own.Other)=True]`.
- Nest one style in the other: `^[(a|Own.Other)=True]` inside `Border[(a|Own.Flag)=True]`.

⚠ **The parentheses go round the owner and the property**, `[(a|Own.Flag)=True]`. `[(a|Own).Flag=True]` is refused with "Expected '.', got ')'", and `[a|Own.Flag=True]` with "Expected '=', got '|'".

Measured on Avalonia 12.1.6 and 12.2.2, in a build on Windows, and headless through the runtime loader on Windows and Linux, alike: each selector of the fix picked exactly the controls with the properties it names.

### A style added to the application while a text is shown takes its `Run`s' styles away for good

**Symptom:** A `Run` coloured by a style, through its class, falls back to its text's colour once a style is added to `Application.Styles` while the text is shown. It stays that way, through a change of theme too, until the text is built again.

**Cause:** Adding a style invalidates every element's styles, and `StyledElement.InvalidateStyles` removes the values its styles gave it. Only a layoutable element applies them again: `Layoutable` overrides `InvalidateStyles` to invalidate its measure, and its measure calls `ApplyStyling()`. A `Run` is a `TextElement`, a styled element and not a layoutable one, so nothing applies its styles again. Read in the source at 12.1.3.

**Fix:** Add styles before the text is shown. Where that cannot be arranged, a `TextBlock` subclass that calls `ApplyStyling()` on each of its inlines in `MeasureOverride`, before measuring, keeps their styles.

Measured on Avalonia 12.1.3, in an application, under Semi.Avalonia 12.1.0 and under Avalonia.Themes.Fluent 12.1.3, not reproduced here.
