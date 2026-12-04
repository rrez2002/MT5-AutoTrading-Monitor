[CmdletBinding()]
param(
    [string]$Executable = (Join-Path $PSScriptRoot '..\dist\MT5-AutoTrading-Monitor.exe'),
    [string]$Config = (Join-Path $env:LOCALAPPDATA 'MT5-AutoTrading-Monitor\config.json'),
    [ValidateSet('RUNNING','CLOSED','AMBIGUOUS','UNAVAILABLE')][string]$ExpectAvailability = 'RUNNING',
    [ValidateSet('CHECKED','UNCHECKED','UNKNOWN')][string]$ExpectToolbar,
    [ValidateSet('ON','OFF')][string]$ExpectJournal
)
$ErrorActionPreference = 'Stop'
$raw = & $Executable --config $Config --once | Out-String
if ($LASTEXITCODE -ne 0 -or !$raw.Trim()) { throw 'Snapshot failed. Inspect last-error.txt in the installation directory.' }
$result = $raw | ConvertFrom-Json
$r = $result.Report
if ($r.Mode -ne 'MONITOR_ONLY' -or $r.GlobalState -ne 'UNKNOWN') { throw "Unexpected permission claim: $raw" }
if ($r.Target.Availability -ne $ExpectAvailability) { throw "Unexpected terminal availability: $raw" }
if ($ExpectToolbar -and $r.Target.Toolbar -ne $ExpectToolbar) { throw "Unexpected toolbar indication: $raw" }
if ($ExpectJournal -and $r.LastJournalEvent.State -ne $ExpectJournal) { throw "Unexpected last published event: $raw" }
if ($ExpectAvailability -eq 'RUNNING') {
    $target = Get-Process -Id $r.Target.Pid
    if ($target.Path -ine $result.TerminalPath) { throw 'The observed process does not match the configured executable.' }
}
Write-Output $raw.Trim()
