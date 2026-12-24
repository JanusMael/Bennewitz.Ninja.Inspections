; Unshipped analyzer release
; https://github.com/dotnet/roslyn-analyzers/blob/main/src/Microsoft.CodeAnalysis.Analyzers/ReleaseTrackingAnalyzers.Help.md

### New Rules

Rule ID | Category | Severity | Notes
--------|----------|----------|-------
BNCQ1016 | Bennewitz.Ninja.CodeQuality | Warning | A number parsed from text is range-checked with nothing refusing NaN
BNCQ1017 | Bennewitz.Ninja.CodeQuality | Warning | A stream is moved to its end after the StreamWriter over it is made
BNCQ1018 | Bennewitz.Ninja.CodeQuality | Disabled | A nullable field filled by ??= is read again with no lock
BNCQ1019 | Bennewitz.Ninja.CodeQuality | Warning | The function given to RetryWhen limits the retries with Take
