# Avalonia + .NET 10 gotchas

<!-- lessons-list name="Avalonia gotchas" entries="^### " files="avalonia-gotchas" -->

Foot-guns measured while building Avalonia applications, recorded so the next contributor — or the
next AI session — does not rediscover them. Each entry gives the symptom, the cause, and the fix.

Scope is Avalonia 12 on .NET 10, plus Semi.Avalonia wherever a theme is involved.

Its companion is [ai-drivable-ui.md](ai-drivable-ui.md), the method for making a desktop UI that an
agent can drive and verify through its automation tree.

⭐ **This is the one living copy, and what other repositories learn comes back here.** It belongs to
[Bennewitz.Ninja.Inspections](https://github.com/JanusMael/Bennewitz.Ninja.Inspections). Send a new
foot-gun, or a correction to an entry, to the session working in that repository by message (it
answers as `XamlQuality`), with the versions and the measurement or source that show it. When no
such session is running, open an issue there instead. A claim is checked before it lands, or its
entry says it was not reproduced here, and the sender hears the outcome. Keep no copy elsewhere; cite
this file by path or URL.

⭐ **An entry that can be checked mechanically belongs as a RULE in this library, not as prose
here.** `BNXQ1004`, `BNXQ1005` and `BNXQ1010` began as entries below. `BNXQ1001` and `BNXQ1002` began as guards
hand-rolled in application test suites, and each turned out to be stricter than the guard it
replaced in ways nobody predicted. Prose is for what a markup scan cannot see — template
internals, runtime behaviour, platform differences. When an entry becomes checkable, promote it
and leave a line here pointing at the rule id.

⚠ **This document is Avalonia-specific; the library hosting it deliberately is not.** The rules read
markup as XML and work against WPF and MAUI just as well — see the [README](../README.md). Keeping
framework-specific notes beside framework-neutral code is a deliberate split, not an oversight.

| File | Open it when |
|---|---|
| [layout.md](avalonia-gotchas/layout.md) | a control has the wrong size or place, text does not wrap, something is cut off or cannot be scrolled to, a hidden control still takes room or keeps its bounds, or a hit-test finds what used to be there |
| [measure-and-arrange.md](avalonia-gotchas/measure-and-arrange.md) | you write `MeasureOverride`, `ArrangeOverride` or `Render`, or a layout pass throws, stops, never runs again or comes too early |
| [text-and-borders.md](avalonia-gotchas/text-and-borders.md) | lines of text sit too high or low, two fonts do not line up, text is drawn in the wrong font or not at all, a font is reported that is not there, or a border's stroke or a gradient looks wrong |
| [style-precedence.md](avalonia-gotchas/style-precedence.md) | a style or class matches and changes nothing, or changes more than it should |
| [selectors-and-classes.md](avalonia-gotchas/selectors-and-classes.md) | a selector does not compile, or a style added at run time undoes another |
| [focus-and-adorners.md](avalonia-gotchas/focus-and-adorners.md) | a focus ring or another adorner is stale, cut off, missing, left behind, or drawn over what should cover it |
| [resource-lookup.md](avalonia-gotchas/resource-lookup.md) | a colour, a brush or a border is missing or wrong, or keeps the old theme's, or a resource, a key or an `avares://` address is not found, silently or not, or comes from the wrong copy |
| [resource-dictionaries.md](avalonia-gotchas/resource-dictionaries.md) | you include, merge or read resource dictionaries |
| [semi-and-fluent.md](avalonia-gotchas/semi-and-fluent.md) | a control looks or measures otherwise under the Semi or Fluent theme, Semi's own words are in Chinese, or redefining a theme's key changes nothing |
| [automation-names.md](avalonia-gotchas/automation-names.md) | a screen reader or a UI test finds a control with no name or id, the wrong one, or the wrong type, or does not hear a validation error |
| [automation-patterns.md](avalonia-gotchas/automation-patterns.md) | a UI Automation client cannot select, read a selection, scroll, open or invoke something |
| [lists-and-selection.md](avalonia-gotchas/lists-and-selection.md) | a list selects, focuses, extends or drags wrongly, its key binding never fires, or a row takes no click |
| [input-routing.md](avalonia-gotchas/input-routing.md) | keys, the wheel, a pointer press or a request to scroll arrive twice, late, in the wrong order or not at all, or a handler is gone |
| [templates-and-tabs.md](avalonia-gotchas/templates-and-tabs.md) | a data template is not picked or freezes the application, or a tab, a page or a drop-down shows the wrong content |
| [properties.md](avalonia-gotchas/properties.md) | you register, share or read an `AvaloniaProperty` |
| [menus-dialogs-drops.md](avalonia-gotchas/menus-dialogs-drops.md) | a tooltip, menu, dialog, pane, toggle or drop does something unexpected |
| [text-controls.md](avalonia-gotchas/text-controls.md) | text holds inline controls |
| [avaloniaedit.md](avalonia-gotchas/avaloniaedit.md) | the application uses AvaloniaEdit, and its editor scrolls, colours, selects or takes keys wrongly, or throws. Its resources under Semi are in `semi-and-fluent.md` |
| [virtualization.md](avalonia-gotchas/virtualization.md) | a long list is slow, loses its scroll place or draws an old item, or a WPF performance setting has no port |
| [bindings.md](avalonia-gotchas/bindings.md) | a bound value does not update or shows a type's name, an edit is lost, a binding throws or fails quietly, a command's button stays disabled, or you save state as a `DataContext` changes |
| [dispatcher.md](avalonia-gotchas/dispatcher.md) | an exception on the UI thread is lost, reported late or twice, or ends the application, a timer stops, or posted work never runs |
| [logging.md](avalonia-gotchas/logging.md) | Avalonia's warnings do not show in a log, or flood it |
| [build-and-startup.md](avalonia-gotchas/build-and-startup.md) | markup or a project does not build, a build leaves a process behind, a named control's field is null, or arguments, cultures or start-up order misbehave |
| [lifetime.md](avalonia-gotchas/lifetime.md) | a closed window is still held in memory, a native object is used after it was disposed, or clean-up at exit does not run |
| [trimming.md](avalonia-gotchas/trimming.md) | a trimmed or native build warns, or breaks only once published |
| [window-state.md](avalonia-gotchas/window-state.md) | a window's size, place, icon or state is wrong, above all after a restart or on Linux |
| [linux-desktop.md](avalonia-gotchas/linux-desktop.md) | something differs under X11 or Wayland: emoji, the session's type, errors or warnings at start |
| [driving-on-linux.md](avalonia-gotchas/driving-on-linux.md) | you drive the application on Linux with xdotool, a nested X server or AT-SPI |
| [headless-input.md](avalonia-gotchas/headless-input.md) | a headless test presses keys, clicks or drags |
| [headless-threads.md](avalonia-gotchas/headless-threads.md) | a headless test hangs, passes whatever it does, fails over which thread it runs on, or waits for a timer that never ticks |
| [headless-windows.md](avalonia-gotchas/headless-windows.md) | a headless test opens, shows or measures something: a window, a popup, a pane, a file picker, a lifetime, no theme, a picture, the width of a text; or a captured window is black |

Moved, and still linked from elsewhere:

- <a id="one-throw-from-a-dispatchertimers-tick-stops-the-timer-for-good-while-isenabled-reads-true-and-dispatcherunhandledexception-never-hears-of-it"></a>[One throw from a `DispatcherTimer`'s `Tick` stops the timer for good, while `IsEnabled` reads true and `Dispatcher.UnhandledException` never hears of it](avalonia-gotchas/dispatcher.md#one-throw-from-a-dispatchertimers-tick-stops-the-timer-for-good-while-isenabled-reads-true-and-dispatcherunhandledexception-never-hears-of-it)
- <a id="a-headless-test-that-blocks-on-headlessunittestsessiondispatch-can-hang-the-run-depending-on-test-order"></a>[A headless test that blocks on `HeadlessUnitTestSession.Dispatch` can hang the run, depending on test order](avalonia-gotchas/headless-threads.md#a-headless-test-that-blocks-on-headlessunittestsessiondispatch-can-hang-the-run-depending-on-test-order)
- <a id="under-headless-pertest-isolation-a-thread-that-reads-dispatcheruithread-as-a-dispatch-starts-takes-the-ui-thread-and-the-dispatch-fails-in-verifyaccess"></a>[Under headless `PerTest` isolation, a thread that reads `Dispatcher.UIThread` as a dispatch starts takes the UI thread, and the dispatch fails in `VerifyAccess`](avalonia-gotchas/headless-threads.md#under-headless-pertest-isolation-a-thread-that-reads-dispatcheruithread-as-a-dispatch-starts-takes-the-ui-thread-and-the-dispatch-fails-in-verifyaccess)
- <a id="windowstate-changes-after-a-windows-bounds-on-win32-and-can-change-before-them-on-x11-so-the-last-bounds-seen-while-normal-saves-the-maximised-ones"></a>[`WindowState` changes after a window's bounds on Win32 and can change before them on X11, so "the last bounds seen while `Normal`" saves the maximised ones](avalonia-gotchas/window-state.md#windowstate-changes-after-a-windows-bounds-on-win32-and-can-change-before-them-on-x11-so-the-last-bounds-seen-while-normal-saves-the-maximised-ones)
- <a id="a-wheel-turn-bubbles-through-an-ilogicalscrollable-panel-only-over-its-own-content-and-never-over-the-scroll-bars"></a>[A wheel turn bubbles through an `ILogicalScrollable` panel only over its own content, and never over the scroll bars](avalonia-gotchas/input-routing.md#a-wheel-turn-bubbles-through-an-ilogicalscrollable-panel-only-over-its-own-content-and-never-over-the-scroll-bars)
- <a id="a-windows-bounds-read-as-it-closes-are-the-maximised-ones-and-in-closed-its-position-is-gone"></a>[A window's bounds read as it closes are the maximised ones, and in `Closed` its position is gone](avalonia-gotchas/window-state.md#a-windows-bounds-read-as-it-closes-are-the-maximised-ones-and-in-closed-its-position-is-gone)
- <a id="headlessunittestsessiondispatchasync----passes-whatever-its-body-does"></a>[`HeadlessUnitTestSession.Dispatch(async () => …)` passes whatever its body does](avalonia-gotchas/headless-threads.md#headlessunittestsessiondispatchasync----passes-whatever-its-body-does)
- <a id="a-constructor-that-calls-avaloniaxamlloaderloadthis-leaves-every-xname-field-null"></a>[A constructor that calls `AvaloniaXamlLoader.Load(this)` leaves every `x:Name` field null](avalonia-gotchas/build-and-startup.md#a-constructor-that-calls-avaloniaxamlloaderloadthis-leaves-every-xname-field-null)
- <a id="maxheight-on-what-a-template-shows-cuts-it-off-and-the-pages-scroller-cannot-reach-the-rest"></a>[`MaxHeight` on what a template shows cuts it off, and the page's scroller cannot reach the rest](avalonia-gotchas/layout.md#maxheight-on-what-a-template-shows-cuts-it-off-and-the-pages-scroller-cannot-reach-the-rest)
- <a id="a-brush-a-converter-looked-up-does-not-follow-the-theme"></a>[A brush a converter looked up does not follow the theme](avalonia-gotchas/resource-lookup.md#a-brush-a-converter-looked-up-does-not-follow-the-theme)

---

## XAML / layout

---

## Styling / theming

---

## Templates / controls

---

## AvaloniaEdit

## Virtualization / perf

---

## Bindings / view-model

---

## Dispatcher / exceptions

---

## Logging

---

## Lifetime / native interop

---

## Trim safety

---

## Linux platform integration

---

## .NET 10 / build

## Testing

---

## When in doubt

- The codebase uses **compiled bindings** + **[ObservableProperty]** + **CTK source generators** wherever possible. Hand-rolled `INotifyPropertyChanged` should be a last resort.
- `dotnet build -warnaserror` and `dotnet test` both pass on a clean tree. If your change breaks either, fix it before shipping.
- `dotnet publish -c Release -r win-x64` is the trim canary. New code paths should pass that without warnings — see TRIMMING.md. A library has no publish of its own: root it in a trimming test app, as in *Trim safety* above.
- Boot the published binary at least once before declaring work done. The SkiaSharp use-after-free in this codebase's history would have been caught by a 5-second smoke run.
