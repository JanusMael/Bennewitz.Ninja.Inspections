# Properties

Adding a lesson? Start at the root, [Avalonia gotchas](../avalonia-gotchas.md).

### `AvaloniaProperty` metadata reads its BASE default until the type's static constructor has run

**Symptom:** A reflection sweep reports `Focusable` defaults to `false` for every control — `Button`, `TextBox`, `ComboBox`, `MenuItem`, all of them — which would mean nothing in Avalonia is focusable.

**Cause:** The per-type default is registered by `OverrideDefaultValue<T>` inside each type's **static constructor**. Loading an assembly and reflecting over its types does not run those, so `GetMetadata(type)` hands back the base default registered on `InputElement`, which is `false`. The answer is well-formed, plausible, and wrong.

**Fix:** Force the static constructor before asking.

```csharp
RuntimeHelpers.RunClassConstructor(type.TypeHandle);
object? meta = InputElement.FocusableProperty.GetMetadata(type);
```

Measured on Avalonia 12.1.0, same process, same types, the only difference being whether the constructor had run:

| Type | cold | after cctor |
|---|---|---|
| `Button` | `False` | **`True`** |
| `TextBox` | `False` | **`True`** |
| `ListBoxItem` | `False` | **`True`** |
| `ListBox` | `False` | `False` |
| `TreeView` | `False` | `False` |

⭐ **A uniform cold column is the tell** — a property whose default never varies by type is not worth overriding, so a sweep returning one value for everything has almost certainly measured the registration rather than the type. ⚠ It fails toward a *confident* wrong answer rather than an error, which is what makes it expensive: the conclusion "the property system cannot tell you this, so go read the theme assembly" follows perfectly from it and sends you somewhere much harder for no reason.

⛔ **But the tell only works on a sweep that is genuinely cold throughout, and an interleaved one is not.** Forcing a constructor registers the override on the type that declares it, and every descendant then **inherits** it — so a later type in the same hierarchy reads the correct value without its own constructor having run. Measured, forcing only the ancestor:

| Read | `CheckBox` |
|---|---|
| nothing forced anywhere | `False` |
| after **`Button`**'s cctor only | **`True`** |
| after `ToggleButton`'s cctor | `True` |
| after `CheckBox`'s own cctor | `True` |

⭐ **So a partially correct column is the more dangerous shape, and it is the one an ordinary loop produces.** Read-then-force per type and everything before the first `Button` is wrong while everything after it is right, which looks like real per-type data and defeats the uniformity check. Read **every** value before forcing anything, or force everything before reading any.

### A direct property is never private: one shared with `AddOwner` answers to the original owner's public field

**Symptom:** A control keeps a value to itself, such as a live document it shows read-only, behind another control's direct property that it registers with `AddOwner` on an `internal` or `private` field. Code holding the other control's public field can still read the value, subscribe to it and change the object it returns, and, when the registration has a setter, set it.

**Cause:** `AddOwner` gives the new registration the original's id, and properties compare equal by id. `GetValue`, `GetObservable` and `SetValue` resolve a direct property on an object by finding the registration on its type that equals the one passed in, so the public field reaches the hidden registration. A field's visibility hides nothing in any case: `AvaloniaPropertyRegistry.Instance.GetRegisteredDirect(type)` is public and lists every direct property a type has, and `PropertyChanged` carries each new value as `NewValue`, even from a type that registered nothing and raised the change through another type's property with `SetAndRaise`, where `GetValue` and `GetObservable` throw `ArgumentException`. Measured on 12.1.3, headless: through the owner's public field, `GetValue` returned the object behind a sibling's `internal` or `private` registration, a change made through that object reached the sibling, `GetObservable` streamed each new value, and `SetValue` changed the sibling's field through an `internal` registration with a setter. A fresh `private` registration was listed by the registry and read through it. With no registration, `SetAndRaise` raised `OnPropertyChanged`, `INotifyPropertyChanged`, and `PropertyChanged` with the object as `NewValue`.

**Fix:** Treat every registered property, and every value raised through one, as public. Keep a value that must not leave the control out of the property system, and publish a read-only view of it if others need to see it.

### A static class cannot own an attached property by type argument, and can by `typeof`

**Symptom:** `AvaloniaProperty.RegisterAttached<Own, Control, bool>("Flag")`, with `Own` a static class, fails to build with `CS0718: 'Own': static types cannot be used as type arguments`. The class is made non-static for it.

**Fix:** Keep it static and use the overload that takes the owner as a value: `AvaloniaProperty.RegisterAttached<Control, bool>("Flag", typeof(Own))`. Markup and selectors find the property by its owner's name as they would otherwise.

Measured on Avalonia 12.1.6 and 12.2.2, in a build, and headless with styles that select by two such properties.
