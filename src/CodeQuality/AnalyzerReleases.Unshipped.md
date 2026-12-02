; Unshipped analyzer release
; https://github.com/dotnet/roslyn-analyzers/blob/main/src/Microsoft.CodeAnalysis.Analyzers/ReleaseTrackingAnalyzers.Help.md

### New Rules

Rule ID | Category | Severity | Notes
--------|----------|----------|-------
BNCQ3004 | Bennewitz.Ninja.CodeQuality | Warning | A headless test assembly does not state its isolation, or states PerAssembly with no warm-up
BNCQ3005 | Bennewitz.Ninja.CodeQuality | Warning | Whether an application exists decides whether work runs on the UI thread
BNCQ3006 | Bennewitz.Ninja.CodeQuality | Warning | A converter reads the application's theme
