# MT5-AutoTrading-Monitor

[راهنمای فارسی](README.fa.md)

A self-contained .NET 10 guard for x64 Windows 10/11. It watches one MT5 installation without an EA. **Any detected disable, including a manual or automatic safety disable, can cause the guard to re-enable global Algo Trading.** Stop the task before intentionally switching trading off.

## How recovery works

1. Poll every 350 ms by default. Two consecutive unchecked toolbar samples or a new terminal Journal OFF event request an Options check. A valid frame can be used even if the toolbar is unavailable. A newer ON can cancel a pending check when the toolbar does not indicate OFF.
2. Open the selected terminal's modal Options dialog, including in the background or minimized when MT5 permits it. The dialog can appear and affect focus. Existing modal dialogs block access.
3. Validate the owner, controls and English labels. If **Allow algorithmic trading** is already checked, close without applying. If unchecked, set it explicitly, read it back, then submit OK. Neither Ctrl+E nor the toolbar toggle is used.
4. Reopen Options and require a checked box before reporting recovery success. A submitted change with an unreadable result gets only a read-only retry if budget remains. The worker makes at most two attempts per trigger, spaced at least 15 seconds apart, with a 45-second deadline for starting attempts. A constant indication cannot renew the budget. A distinct OFF event or a new stable OFF transition can trigger another check.

## Requirements

- Windows 10 or 11 x64, MetaTrader 5, and PowerShell for the installer.
- The release includes the .NET runtime. **Installing and running the release requires no separate .NET runtime or SDK installation.** Building from source requires the .NET 10 SDK.
- Run the monitor and MT5 in the same Windows user session. Recovery depends on recognizable English MT5 controls.

## Install once and run automatically

Run the installer once. It starts the monitor immediately and schedules it to start again when you sign in after a Windows restart. You can close PowerShell after installation.

Download and extract the complete Windows x64 ZIP. Use the 1.2.0 package or build from this source. From the extracted directory, run the following in 64-bit PowerShell as the Windows user who runs MT5. Substitute the full executable path for the installation you want to watch.

```powershell
.\scripts\Install.ps1 -TerminalPath 'C:\Program Files\MetaTrader 5\terminal64.exe'
```

For Journal events, the installer looks for a single matching data folder. If necessary, open **File → Open Data Folder** in the selected terminal and supply that directory explicitly.

```powershell
.\scripts\Install.ps1 -TerminalPath 'D:\Terminals\Demo\terminal64.exe' -DataFolder 'D:\Terminals\Demo' -PollMilliseconds 350
```

Installation starts the monitor immediately and creates a limited-privilege, interactive Task Scheduler task at user logon. It installs the executable and configuration in `%LOCALAPPDATA%\MT5-AutoTrading-Monitor`. Windows desktop access requires the same signed-in session as the terminal. Use the same normal privilege level for both programs. Enterprise task registration restrictions or process access restrictions may prevent startup or inspection. The executable is unsigned. No EA, service, Python installation, terminal plugin, MCP connection or risk engine is required.

Run the installer from a newly extracted release to upgrade an existing installation. Rerun it with the desired settings to change the selected terminal or polling interval (250–500 ms). It replaces the current user's monitor task. The task has no execution time limit and permits operation on battery.

## Read a live snapshot

```powershell
$monitor = "$env:LOCALAPPDATA\MT5-AutoTrading-Monitor"
& "$monitor\MT5-AutoTrading-Monitor.exe" --once | Out-String
```

The snapshot reads the terminal once. Recovery results are recorded by the background worker and appear in its JSONL log.

| Field | Meaning |
|---|---|
| GlobalState | ON or OFF with the evidence below. UNKNOWN for missing, unstable, conflicting or unverified evidence. |
| StateSource | Options is a direct reading at that instant. Toolbar estimate can lag, even after repeated samples. --once uses a single sample and never opens Options. A historical Journal event alone cannot establish current permission. |
| Target.Availability | RUNNING, CLOSED (no matching process in this session), UNAVAILABLE, or AMBIGUOUS. |
| Target.Toolbar | CHECKED or UNCHECKED is the displayed button state. UNKNOWN indicates missing identity, an unsupported resource, a modal window, a timeout or an indeterminate control. |
| LastJournalEvent | Last recognized terminal-wide ON/OFF event from the monitored process's lifetime, with its local terminal timestamp. Null means no qualifying event was found. |
| JournalStatus | Whether the monitor is watching the daily Journal, waiting for it, or unable to identify or read it. |
| Mode | The background worker uses AUTO_RECOVERY. A one-shot snapshot uses MONITOR_ONLY. |
| Recovery | Pending reason or the result of the most recent recovery attempt. |

Background polling logs changes as JSON lines in a path-specific `*.jsonl` file under the installation directory. Each log rotates at 1 MiB and keeps one previous file. Entries are historical snapshots. Use `--once` for a fresh reading. Fatal startup errors go to `last-error.txt`. To check the task itself:

```powershell
$sid = [Security.Principal.WindowsIdentity]::GetCurrent().User.Value
Get-ScheduledTask -TaskName "MT5-AutoTrading-Monitor-$sid" | Select-Object TaskName,State
```

## What the Windows interface exposes

MetaQuotes identifies the toolbar switch and **Tools → Options → Expert Advisors** as controls for the platform-wide permission. Individual EA permissions are separate. [MetaTrader 5 Help](https://www.metatrader5.com/en/terminal/help/algotrading/trade_robots_indicators)

On x64 terminal build 6316 the verified main frame had class `MetaQuotes::MetaTrader::5.00`. Its Standard toolbar was a native `ToolbarWindow32`. The command string for resource `0x8053` identified Algo Trading, and the executable's accelerator table mapped the same command to Ctrl+E. The monitor verifies the exact identified resource text on attachment, finds the command dynamically within the frame's toolbars using TB_COMMANDTOINDEX, and reads TB_GETSTATE. The check bit changed between raw values 4 and 5. The enabled bit describes the button's availability. Localized or changed resource strings can yield UNKNOWN. [TB_COMMANDTOINDEX](https://learn.microsoft.com/en-us/windows/win32/controls/tb-commandtoindex) · [TB_GETSTATE](https://learn.microsoft.com/en-us/windows/win32/controls/tb-getstate)

These reads require neither focus nor a visible screen region. Queries use a 100 ms timeout per toolbar message. Minimized or background windows can retain stale UI state indefinitely. UI Automation depends on the terminal's accessibility provider. A button name or an Invoke action supplies no current state, and TogglePattern exposes a cycling action with no atomic “enable if off” operation. Matching a label twice or polling faster cannot eliminate the race. Recovery sends targeted window messages to open Options, navigate the tab control and set the checkbox with BM_SETCHECK before clicking OK. It validates ownership, labels and state before making a change. It never uses the global toolbar toggle, sends shortcut keys to the desktop, or restores or focuses the MT5 frame. Recovery is limited to two attempts per observed event with at least 15 seconds between attempts. Supported English resources and controls are required. The investigation established the Win32 behavior under Wine. Native Windows UIA provider behavior remains unverified. [Microsoft Toggle pattern](https://learn.microsoft.com/en-us/windows/win32/winauto/uiauto-implementingtoggle)

The process selector compares the full executable path in the current session, checks the main frame's class, owner and PID, and requires a unique matching command for toolbar estimates. A process restart discards cached control identity and Journal evidence. Access denial or ambiguity fails closed. Distinct installation paths distinguish simultaneous terminals. Multiple processes from the same executable path cannot be selected individually.

[TCM_SETCURFOCUS](https://learn.microsoft.com/en-us/windows/win32/controls/tcm-setcurfocus) selects a tab without desktop keystrokes. [BM_SETCHECK](https://learn.microsoft.com/en-us/windows/win32/controls/bm-setcheck) sets a control, but does not guarantee MT5 saves the setting. Windows UIPI, hidden dialogs, changed IDs, a busy UI or failure to process OK can prevent recovery. Posted messages cannot be recalled after a timeout. A late dialog may need manual closure. Avoid editing Options concurrently because Windows provides no transaction or unique token proving who opened the dialog. The target toolbar sample precedes the Options visit in the same log record. Verification concerns the global setting only. It cannot establish individual EA, account or broker permissions or prevent a subsequent change.

Build 5975 on Windows 10/11 is a compatibility target. Its resources, labels and behavior have not been verified here. Run the checks below before live use. No fallback sends an unverified command.

Journal monitoring reads only today's UTF-16 terminal `logs\yyyyMMdd.log`. It recognizes complete English platform records from the Experts source for “automated trading is enabled” and “automated trading is disabled,” including records that give a reason for disabling. It checks the install folder or the data folder's `origin.txt`, filters by process start time, and reads at most the most recent 256 KiB per poll. Journal buffering, date rollover, localization, rotation and a large burst of records can delay or omit evidence. It never reads EA-specific MQL5 logs or alters the terminal configuration.

## Verify on your Windows installation

Use a demo or disconnected test installation when manually changing the trading switch. The supplied verification command only observes. Its optional expectations turn mismatches into PowerShell errors.

```powershell
.\tests\Verify-Live.ps1 -ExpectAvailability RUNNING
.\tests\Verify-Live.ps1 -ExpectToolbar CHECKED
.\tests\Verify-Live.ps1 -ExpectToolbar UNCHECKED -ExpectJournal OFF
```

1. In the target terminal manually set the global button on, then off. Run the corresponding check after each change. Examine the Journal timestamp when using `-ExpectJournal`. The terminal may take time to flush the record.
2. Repeat with MT5 minimized, resized and behind another application. Compare the displayed mark upon returning. Record any delayed or UNKNOWN reading.
3. With two installations open, change only the second. Verify the first snapshot still identifies the first executable and PID.
4. With the background monitor stopped, turn Algo Trading off and minimize MT5. Put another application in front and start the task. Check for GlobalState ON with StateSource Options and “Enabled and verified in terminal Options.” Confirm the saved setting manually. Repeat while restored in the background. Check that an already enabled setting stays enabled.
5. Close the selected terminal. Run `Verify-Live.ps1 -ExpectAvailability CLOSED`. Reopen it, run the RUNNING check, and confirm a new PID or start time. A prior process's Journal event must be absent.
6. Sign out and back in. Check the task state and the timestamp of the new startup log entry. Remove the task with the command below and confirm it disappears.

The recorded results and environment are in [verification.md](verification.md).

## Remove

```powershell
.\scripts\Remove.ps1
```

Removal stops and unregisters the user's scheduled task and deletes its installed executable and settings. Add `-DeleteLogs` to delete its logs. The extracted release folder can be deleted separately.

## Build from source

Use the .NET 10 SDK. From the repository root:

```powershell
dotnet run --project tests/JournalChecks.csproj
dotnet publish src/MT5-AutoTrading-Monitor.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=None -o dist
```

The release contains the .NET runtime. On first launch it can extract bundled native libraries into the user's .NET temporary cache. Redistribution notices are in `licenses`.
