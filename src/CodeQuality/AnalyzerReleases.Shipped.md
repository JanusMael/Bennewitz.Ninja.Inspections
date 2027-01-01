; Shipped analyzer releases
; https://github.com/dotnet/roslyn-analyzers/blob/main/src/Microsoft.CodeAnalysis.Analyzers/ReleaseTrackingAnalyzers.Help.md
;
; Every release moves the rules it ships from AnalyzerReleases.Unshipped.md into a "## Release <version>"
; section here, in the same change as the tag.

## Release 2026.3.925

### New Rules

Rule ID | Category | Severity | Notes
--------|----------|----------|-------
BNCQ1001 | Bennewitz.Ninja.CodeQuality | Disabled | A visible method lets the caller leave the cancellation token out
BNCQ1002 | Bennewitz.Ninja.CodeQuality | Warning | A type from a leak-prone namespace appears in the visible surface
BNCQ1004 | Bennewitz.Ninja.CodeQuality | Warning | A namespace segment shadows the root namespace of a referenced assembly

## Release 2026.4.1104

### New Rules

Rule ID | Category | Severity | Notes
--------|----------|----------|-------
BNCQ1005 | Bennewitz.Ninja.CodeQuality | Warning | A System.Reactive time operator is given no scheduler
BNCQ1006 | Bennewitz.Ninja.CodeQuality | Warning | An async delegate is given to a System.Reactive operator that does not await it
BNCQ1007 | Bennewitz.Ninja.CodeQuality | Warning | A producer built by Observable.Create catches what OnNext throws
BNCQ1008 | Bennewitz.Ninja.CodeQuality | Warning | A gate taken in a body is released outside a finally clause
BNCQ1009 | Bennewitz.Ninja.CodeQuality | Warning | A callback no caller catches is not wholly inside a try/catch
BNCQ3001 | Bennewitz.Ninja.CodeQuality | Warning | An Avalonia DispatcherTimer's Tick handler is not wholly inside a try/catch

## Release 2026.4.1126

### New Rules

Rule ID | Category | Severity | Notes
--------|----------|----------|-------
BNCQ1012 | Bennewitz.Ninja.CodeQuality | Warning | A log template is not in the family's one form
BNCQ3002 | Bennewitz.Ninja.CodeQuality | Warning | A wait blocks on the task a headless dispatch returns

## Release 2026.4.1202

### New Rules

Rule ID | Category | Severity | Notes
--------|----------|----------|-------
BNCQ3004 | Bennewitz.Ninja.CodeQuality | Warning | A headless test assembly does not state its isolation, or states PerAssembly with no warm-up
BNCQ3005 | Bennewitz.Ninja.CodeQuality | Warning | Whether an application exists decides whether work runs on the UI thread
BNCQ3006 | Bennewitz.Ninja.CodeQuality | Warning | A converter reads the application's theme

## Release 2026.4.1203

### New Rules

Rule ID | Category | Severity | Notes
--------|----------|----------|-------
BNCQ1011 | Bennewitz.Ninja.CodeQuality | Warning | A key given to a marked parameter is not one of its key class's constants
BNCQ3003 | Bennewitz.Ninja.CodeQuality | Warning | An Avalonia resource lookup's key does not come from a marked parameter

## Release 2026.4.1208

### New Rules

Rule ID | Category | Severity | Notes
--------|----------|----------|-------
BNCQ1013 | Bennewitz.Ninja.CodeQuality | Warning | A console app's run leaves state in the process

## Release 2026.4.1211

### New Rules

Rule ID | Category | Severity | Notes
--------|----------|----------|-------
BNCQ1014 | Bennewitz.Ninja.CodeQuality | Warning | A view-model names a colour
BNCQ1015 | Bennewitz.Ninja.CodeQuality | Warning | A string resource is read nowhere, or read by name

## Release 2026.4.1221

### New Rules

Rule ID | Category | Severity | Notes
--------|----------|----------|-------
BNCQ3007 | Bennewitz.Ninja.CodeQuality | Warning | A window's bounds are saved as it moves, with nothing checking them against the screen
BNCQ3008 | Bennewitz.Ninja.CodeQuality | Warning | A test or a fixture ends on the headless session's thread

## Release 2026.4.1224

### New Rules

Rule ID | Category | Severity | Notes
--------|----------|----------|-------
BNCQ1016 | Bennewitz.Ninja.CodeQuality | Warning | A number parsed from text is range-checked with nothing refusing NaN
BNCQ1017 | Bennewitz.Ninja.CodeQuality | Warning | A stream is moved to its end after the StreamWriter over it is made
BNCQ1018 | Bennewitz.Ninja.CodeQuality | Disabled | A nullable field filled by ??= is read again with no lock
BNCQ1019 | Bennewitz.Ninja.CodeQuality | Warning | The function given to RetryWhen limits the retries with Take

## Release 2026.4.1230

### New Rules

Rule ID | Category | Severity | Notes
--------|----------|----------|-------
BNCQ1020 | Bennewitz.Ninja.CodeQuality | Warning | A null-conditional operator before Should() skips the assertion where the value is null
BNCQ3009 | Bennewitz.Ninja.CodeQuality | Warning | A logically scrolled panel notes the mouse wheel on itself, so never over its scroll bars
BNCQ3010 | Bennewitz.Ninja.CodeQuality | Warning | A window's bounds are saved as it closes, whether or not it is maximised
BNCQ3011 | Bennewitz.Ninja.CodeQuality | Warning | A headless dispatch is given a body whose task nobody awaits
BNCQ3012 | Bennewitz.Ninja.CodeQuality | Warning | A view loads its markup without setting the fields of its named controls

## Release 2027.1.101

### New Rules

Rule ID | Category | Severity | Notes
--------|----------|----------|-------
BNCQ1021 | Bennewitz.Ninja.CodeQuality | Warning | A pattern names a constant where a type has the same name
BNCQ3013 | Bennewitz.Ninja.CodeQuality | Disabled | A headless test application leaves the tooltip service on
