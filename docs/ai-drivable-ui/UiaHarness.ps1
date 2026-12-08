<#
.SYNOPSIS
    The shape of a fast UI Automation harness: one process per run, cached walks, waits on effects.

.DESCRIPTION
    Dot-source this file once, at the top of one long-lived harness script, and write each step of the
    run as a function that calls these. Starting `pwsh -File` for every action loads pwsh and the UI
    Automation assemblies again each time; one process for the run loads them once.

        . "$PSScriptRoot/UiaHarness.ps1"
        $window = Get-HarnessWindow -ProcessId $app.Id
        Invoke-SomeAction $window
        $row = Wait-Row -Root $window -AutomationId 'SavedRow' -TimeoutSeconds 10
        Save-Dump -Rows (Get-Rows -Root $window) -Path "$out/page.tsv"

    Get-HarnessWindow  finds the application's window by its process id, never by a search of the desktop.
    Get-Rows           reads every element under a root in one FindAll under a CacheRequest: one
                       cross-process call for the lot, where reading `.Current` costs one per property per
                       element.
    Wait-Row           waits for the element an action is meant to produce, polling until a deadline, and
                       throws when it never comes. Wait on the effect, never on the whole tree going quiet.
    Save-Dump          writes rows as tab-separated text, LF, so two runs compare as text.

    docs/ai-drivable-ui.md, section 5, says why each is so. Nothing here sends input, and nothing runs when
    the file is dot-sourced.
#>

Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes

function Get-HarnessWindow {
    # The application's top-level window, found among the desktop's children by process id. Never name
    # the variable $pid: that is this harness's own process.
    param([int] $ProcessId, [string] $ClassName, [double] $TimeoutSeconds = 30)
    if ($ProcessId -le 0) { throw 'Get-HarnessWindow needs -ProcessId, the application''s process id.' }
    $ae = [System.Windows.Automation.AutomationElement]
    $condition = [System.Windows.Automation.PropertyCondition]::new($ae::ProcessIdProperty, $ProcessId)
    if ($ClassName) {
        $condition = [System.Windows.Automation.AndCondition]::new($condition,
            [System.Windows.Automation.PropertyCondition]::new($ae::ClassNameProperty, $ClassName))
    }
    $deadline = [DateTime]::UtcNow.AddSeconds($TimeoutSeconds)
    do {
        $found = $ae::RootElement.FindFirst([System.Windows.Automation.TreeScope]::Children, $condition)
        if ($found) { return $found }
        Start-Sleep -Milliseconds 200
    } while ([DateTime]::UtcNow -lt $deadline)
    throw "No window of process $ProcessId$(if ($ClassName) { " with class $ClassName" }) appeared within $TimeoutSeconds s."
}

function Get-Rows {
    # Every element under $Root, read in one batch. Value and Toggle are read only where the element has
    # the pattern: without it, a cached pattern property reads as the property's default, an empty
    # string, which looks like a real empty value.
    param([System.Windows.Automation.AutomationElement] $Root,
          [System.Windows.Automation.TreeScope] $Scope = [System.Windows.Automation.TreeScope]::Descendants)
    if (-not $Root) { throw 'Get-Rows needs -Root, an element found by Get-HarnessWindow or under it.' }
    $ae = [System.Windows.Automation.AutomationElement]
    $value = [System.Windows.Automation.ValuePattern]::ValueProperty
    $toggle = [System.Windows.Automation.TogglePattern]::ToggleStateProperty
    $request = [System.Windows.Automation.CacheRequest]::new()
    foreach ($property in @($ae::NameProperty, $ae::ControlTypeProperty, $ae::AutomationIdProperty,
            $ae::IsValuePatternAvailableProperty, $ae::IsTogglePatternAvailableProperty, $value, $toggle)) {
        $request.Add($property)
    }
    # Full keeps each element live, so a pattern can still be invoked on a row this returns.
    $request.AutomationElementMode = [System.Windows.Automation.AutomationElementMode]::Full
    $activation = $request.Activate()
    try { $all = $Root.FindAll($Scope, [System.Windows.Automation.Condition]::TrueCondition) }
    finally { $activation.Dispose() }
    foreach ($element in $all) {
        $hasValue = [bool] $element.GetCachedPropertyValue($ae::IsValuePatternAvailableProperty)
        $hasToggle = [bool] $element.GetCachedPropertyValue($ae::IsTogglePatternAvailableProperty)
        [pscustomobject] @{
            ControlType  = $element.Cached.ControlType.ProgrammaticName -replace '^ControlType\.', ''
            AutomationId = $element.Cached.AutomationId
            Name         = $element.Cached.Name
            Value        = if ($hasValue) { [string] $element.GetCachedPropertyValue($value) } else { $null }
            Toggle       = if ($hasToggle) { [string] $element.GetCachedPropertyValue($toggle) } else { $null }
            Element      = $element
        }
    }
}

function Wait-Row {
    # The element an action is meant to produce, by AutomationId or Name, polled about every 200 ms until
    # it appears or the deadline passes, when it throws. A stability check belongs only before a dump of
    # content that loads in the background, never before every action.
    param([System.Windows.Automation.AutomationElement] $Root, [string] $AutomationId, [string] $Name,
          [double] $TimeoutSeconds = 10, [int] $IntervalMilliseconds = 200)
    if (-not $Root) { throw 'Wait-Row needs -Root.' }
    if (-not $AutomationId -and -not $Name) { throw 'Wait-Row needs -AutomationId or -Name.' }
    $ae = [System.Windows.Automation.AutomationElement]
    $condition = if ($AutomationId) {
        [System.Windows.Automation.PropertyCondition]::new($ae::AutomationIdProperty, $AutomationId)
    } else {
        [System.Windows.Automation.PropertyCondition]::new($ae::NameProperty, $Name)
    }
    $deadline = [DateTime]::UtcNow.AddSeconds($TimeoutSeconds)
    do {
        $found = $Root.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $condition)
        if ($found) { return $found }
        Start-Sleep -Milliseconds $IntervalMilliseconds
    } while ([DateTime]::UtcNow -lt $deadline)
    throw "No element with $(if ($AutomationId) { "AutomationId '$AutomationId'" } else { "Name '$Name'" }) appeared within $TimeoutSeconds s."
}

function Save-Dump {
    # Rows from Get-Rows as tab-separated text with a header, LF line ends and UTF-8 without a BOM.
    param([object[]] $Rows, [string] $Path)
    if (-not $Path) { throw 'Save-Dump needs -Path.' }
    $clean = { param($text) if ($null -eq $text) { '' } else { ([string] $text) -replace '[\t\r\n]', ' ' } }
    $lines = [System.Collections.Generic.List[string]]::new()
    $lines.Add("ControlType`tAutomationId`tName`tValue`tToggle")
    foreach ($row in @($Rows)) {
        $lines.Add(((& $clean $row.ControlType), (& $clean $row.AutomationId), (& $clean $row.Name),
            (& $clean $row.Value), (& $clean $row.Toggle)) -join "`t")
    }
    $folder = Split-Path -Parent $Path
    if ($folder) { [System.IO.Directory]::CreateDirectory($folder) | Out-Null }
    [System.IO.File]::WriteAllText($Path, ($lines -join "`n") + "`n", [System.Text.UTF8Encoding]::new($false))
}
