[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$TerminalPath,
    [string]$DataFolder,
    [ValidateRange(250,500)][int]$PollMilliseconds = 350
)
$ErrorActionPreference = 'Stop'
$terminal = Get-Item -LiteralPath $TerminalPath
if ($terminal.PSIsContainer -or $terminal.Name -ine 'terminal64.exe') { throw 'Select the terminal64.exe of the MT5 installation to monitor.' }
$folder = $null
if ($DataFolder) {
    $folder = Get-Item -LiteralPath $DataFolder
    if (!$folder.PSIsContainer) { throw 'DataFolder must be a directory.' }
    $folder = $folder.FullName
}
if (!$DataFolder) {
    $candidates = @()
    if (Test-Path -LiteralPath (Join-Path $terminal.DirectoryName 'logs') -PathType Container) {
        $candidates += $terminal.DirectoryName
    }
    $roots = Join-Path $env:APPDATA 'MetaQuotes\Terminal'
    foreach ($dir in @(Get-ChildItem -LiteralPath $roots -Directory -ErrorAction SilentlyContinue)) {
        $origin = Join-Path $dir.FullName 'origin.txt'
        if ((Test-Path -LiteralPath $origin -PathType Leaf) -and (Test-Path -LiteralPath (Join-Path $dir.FullName 'logs') -PathType Container)) {
            if ((Get-Content -LiteralPath $origin -Raw -Encoding Unicode).Trim().TrimEnd([char]0, [char]92) -ieq $terminal.DirectoryName) {
                $candidates += $dir.FullName
            }
        }
    }
    if ($candidates.Count -eq 1) { $folder = $candidates[0] }
    else { Write-Warning 'Journal location is ambiguous or unavailable. Supply -DataFolder to monitor terminal events.' }
}
$base = Join-Path $env:LOCALAPPDATA 'MT5-AutoTrading-Monitor'
$sid = [Security.Principal.WindowsIdentity]::GetCurrent().User.Value
$name = "MT5-AutoTrading-Monitor-$sid"
$source = Join-Path $PSScriptRoot '..\dist\MT5-AutoTrading-Monitor.exe'
if (!(Test-Path -LiteralPath $source -PathType Leaf)) { throw "Missing release executable at $source" }
$exe = Join-Path $base 'MT5-AutoTrading-Monitor.exe'
$task = Get-ScheduledTask -TaskName $name -ErrorAction SilentlyContinue
if ($task) { Stop-ScheduledTask -InputObject $task }
New-Item -ItemType Directory -Path $base -Force | Out-Null
Copy-Item -LiteralPath $source -Destination $exe -Force
@{ TerminalPath = $terminal.FullName; DataFolder = $folder; PollMilliseconds = $PollMilliseconds } |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $base 'config.json') -Encoding UTF8
$action = New-ScheduledTaskAction -Execute $exe -WorkingDirectory $base
$trigger = New-ScheduledTaskTrigger -AtLogOn -User $sid
$principal = New-ScheduledTaskPrincipal -UserId $sid -LogonType Interactive -RunLevel Limited
$settings = New-ScheduledTaskSettingsSet -MultipleInstances IgnoreNew -ExecutionTimeLimit ([TimeSpan]::Zero) -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -StartWhenAvailable -RestartCount 3 -RestartInterval (New-TimeSpan -Minutes 1)
Register-ScheduledTask -TaskName $name -Action $action -Trigger $trigger -Principal $principal -Settings $settings -Force | Out-Null
Start-ScheduledTask -TaskName $name
Write-Output "Started $name. Transition logs are in $base."
