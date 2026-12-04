[CmdletBinding()]
param([switch]$DeleteLogs)
$ErrorActionPreference = 'Stop'
$sid = [Security.Principal.WindowsIdentity]::GetCurrent().User.Value
$name = "MT5-AutoTrading-Monitor-$sid"
$task = Get-ScheduledTask -TaskName $name -ErrorAction SilentlyContinue
if ($task) {
    Stop-ScheduledTask -InputObject $task
    Unregister-ScheduledTask -TaskName $name -Confirm:$false
}
$base = Join-Path $env:LOCALAPPDATA 'MT5-AutoTrading-Monitor'
foreach ($file in 'MT5-AutoTrading-Monitor.exe','config.json') {
    $path = Join-Path $base $file
    if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Force }
}
if ($DeleteLogs -and (Test-Path -LiteralPath $base)) {
    Get-ChildItem -LiteralPath $base -File | Where-Object { $_.Name -match '^([0-9A-F]{16}\.jsonl(\.1)?|last-error\.txt)$' } | Remove-Item -Force
}
if ((Test-Path -LiteralPath $base) -and !(Get-ChildItem -LiteralPath $base -Force)) { Remove-Item -LiteralPath $base }
Write-Output "Removed $name."
