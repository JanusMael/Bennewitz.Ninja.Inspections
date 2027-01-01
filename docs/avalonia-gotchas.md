# Avalonia + .NET 10 gotchas

<!-- lessons-list name="Avalonia gotchas" entries="^### " files="avalonia-gotchas" -->

Measured foot-guns of Avalonia 12 on .NET 10, each with its symptom, its cause and its fix.

**This page holds no entry.** Find the row that fits, list that file's entries by searching it for `^### `, and read by
its line numbers the one that fits best. Read another only where that one does not explain what you see. Where no row
fits, search the folder, `avalonia-gotchas/`, for a word of the symptom.

**A new foot-gun or a correction** goes to the session of
[Bennewitz.Ninja.Templates](https://github.com/JanusMael/Bennewitz.Ninja.Templates), by message or as an issue there, with
the versions and the measurement. In this repository the `lessons` skill files it. Keep no copy elsewhere.

| File | Open it when |
|---|---|
| <a id="maxheight-on-what-a-template-shows-cuts-it-off-and-the-pages-scroller-cannot-reach-the-rest"></a>[layout.md](avalonia-gotchas/layout.md) | a control has the wrong size or place, text does not wrap, something is cut off or cannot be scrolled to, a hidden control still takes room or keeps its bounds, or a hit-test finds what used to be there |
| [measure-and-arrange.md](avalonia-gotchas/measure-and-arrange.md) | you write `MeasureOverride`, `ArrangeOverride` or `Render`, or a layout pass throws, stops, never runs again or comes too early |
| [text-and-borders.md](avalonia-gotchas/text-and-borders.md) | lines of text sit too high or low, two fonts do not line up, text is drawn in the wrong font or not at all, a font is reported that is not there, or a border's stroke or a gradient looks wrong |
| [style-precedence.md](avalonia-gotchas/style-precedence.md) | a style or class matches and changes nothing, or changes more than it should |
| [selectors-and-classes.md](avalonia-gotchas/selectors-and-classes.md) | a selector does not compile, or a style added at run time undoes another |
| [focus-and-adorners.md](avalonia-gotchas/focus-and-adorners.md) | a focus ring or another adorner is stale, cut off, missing, left behind, or drawn over what should cover it |
| <a id="a-brush-a-converter-looked-up-does-not-follow-the-theme"></a>[resource-lookup.md](avalonia-gotchas/resource-lookup.md) | a colour, a brush or a border is missing or wrong, or keeps the old theme's, or a resource, a key or an `avares://` address is not found, silently or not, or comes from the wrong copy |
| [resource-dictionaries.md](avalonia-gotchas/resource-dictionaries.md) | you include, merge or read resource dictionaries |
| [semi-and-fluent.md](avalonia-gotchas/semi-and-fluent.md) | a control looks or measures otherwise under the Semi or Fluent theme, Semi's own words are in Chinese, or redefining a theme's key changes nothing |
| [automation-names.md](avalonia-gotchas/automation-names.md) | a screen reader or a UI test finds a control with no name or id, the wrong one, or the wrong type, or does not hear a validation error |
| [automation-patterns.md](avalonia-gotchas/automation-patterns.md) | a UI Automation client cannot select, read a selection, scroll, open or invoke something |
| [lists-and-selection.md](avalonia-gotchas/lists-and-selection.md) | a list selects, focuses, extends or drags wrongly, its key binding never fires, or a row takes no click |
| <a id="a-wheel-turn-bubbles-through-an-ilogicalscrollable-panel-only-over-its-own-content-and-never-over-the-scroll-bars"></a>[input-routing.md](avalonia-gotchas/input-routing.md) | keys, the wheel, a pointer press or a request to scroll arrive twice, late, in the wrong order or not at all, or a handler is gone |
| [templates-and-tabs.md](avalonia-gotchas/templates-and-tabs.md) | a data template is not picked or freezes the application, or a tab, a page or a drop-down shows the wrong content |
| [properties.md](avalonia-gotchas/properties.md) | you register, share or read an `AvaloniaProperty` |
| [menus-dialogs-drops.md](avalonia-gotchas/menus-dialogs-drops.md) | a tooltip, menu, dialog, pane, toggle or drop does something unexpected |
| [text-controls.md](avalonia-gotchas/text-controls.md) | text holds inline controls |
| [avaloniaedit.md](avalonia-gotchas/avaloniaedit.md) | the application uses AvaloniaEdit, and its editor scrolls, colours, selects or takes keys wrongly, or throws. Its resources under Semi are in `semi-and-fluent.md` |
| [virtualization.md](avalonia-gotchas/virtualization.md) | a long list is slow, loses its scroll place or draws an old item, or a WPF performance setting has no port |
| [bindings.md](avalonia-gotchas/bindings.md) | a bound value does not update or shows a type's name, an edit is lost, a binding throws or fails quietly, a command's button stays disabled, or you save state as a `DataContext` changes |
| <a id="one-throw-from-a-dispatchertimers-tick-stops-the-timer-for-good-while-isenabled-reads-true-and-dispatcherunhandledexception-never-hears-of-it"></a>[dispatcher.md](avalonia-gotchas/dispatcher.md) | an exception on the UI thread is lost, reported late or twice, or ends the application, a timer stops, or posted work never runs |
| [logging.md](avalonia-gotchas/logging.md) | Avalonia's warnings do not show in a log, or flood it |
| <a id="a-constructor-that-calls-avaloniaxamlloaderloadthis-leaves-every-xname-field-null"></a>[build-and-startup.md](avalonia-gotchas/build-and-startup.md) | markup or a project does not build, a build leaves a process behind, a named control's field is null, or arguments, cultures or start-up order misbehave |
| [lifetime.md](avalonia-gotchas/lifetime.md) | a closed window is still held in memory, a native object is used after it was disposed, or clean-up at exit does not run |
| [trimming.md](avalonia-gotchas/trimming.md) | a trimmed or native build warns, or breaks only once published |
| <a id="windowstate-changes-after-a-windows-bounds-on-win32-and-can-change-before-them-on-x11-so-the-last-bounds-seen-while-normal-saves-the-maximised-ones"></a><a id="a-windows-bounds-read-as-it-closes-are-the-maximised-ones-and-in-closed-its-position-is-gone"></a>[window-state.md](avalonia-gotchas/window-state.md) | a window's size, place, icon or state is wrong, above all after a restart or on Linux |
| [linux-desktop.md](avalonia-gotchas/linux-desktop.md) | something differs under X11 or Wayland: emoji, the session's type, errors or warnings at start |
| [driving-on-linux.md](avalonia-gotchas/driving-on-linux.md) | you drive the application on Linux with xdotool, a nested X server or AT-SPI |
| [headless-input.md](avalonia-gotchas/headless-input.md) | a headless test presses keys, clicks or drags |
| <a id="a-headless-test-that-blocks-on-headlessunittestsessiondispatch-can-hang-the-run-depending-on-test-order"></a><a id="under-headless-pertest-isolation-a-thread-that-reads-dispatcheruithread-as-a-dispatch-starts-takes-the-ui-thread-and-the-dispatch-fails-in-verifyaccess"></a><a id="headlessunittestsessiondispatchasync----passes-whatever-its-body-does"></a>[headless-threads.md](avalonia-gotchas/headless-threads.md) | a headless test hangs, passes whatever it does, fails over which thread it runs on, or waits for a timer that never ticks |
| [headless-windows.md](avalonia-gotchas/headless-windows.md) | a headless test opens, shows or measures something: a window, a popup, a pane, a file picker, a lifetime, no theme, a picture, the width of a text; or a captured window is black |
