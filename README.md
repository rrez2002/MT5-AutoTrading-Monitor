# MT5-AutoTrading-Monitor

[راهنمای فارسی](README.fa.md)

A self-contained C#/.NET 10 background application for x64 Windows 10/11. When MT5 shows evidence that Algo Trading may be off, the monitor waits until the selected terminal is restored and active. It checks the global checkbox in Options, enables it if unchecked, and reopens Options to verify the result.

The Options dialog is briefly visible and modal during recovery. The monitor waits while MT5 is minimized, behind another application, or showing another modal dialog.

## How recovery works

1. The monitor polls the selected MT5 installation, with a default delay of 350 ms between passes. An unchecked toolbar indication or a newly seen OFF event in the terminal Journal queues a settings check. Toolbar and Journal readings can lag.
2. Recovery waits for the selected terminal to be restored and active. If MT5 is minimized, restore it and bring it to the foreground. An existing dialog can also delay recovery.
3. The monitor opens **Tools → Options → Expert Advisors** and reads the global **Allow algorithmic trading** checkbox. It closes the dialog if the option is already on. If the option is off, it enables it, applies the change, then reopens Options and reads it again.
4. The log records the result. If the change was submitted and verification is unavailable, the result stays unconfirmed. Recovery uses the global terminal setting. Individual Expert Advisor permissions are managed separately in MT5.

The toolbar button and Ctrl+E each toggle the current setting. In the live test, the toolbar could still show unchecked after the terminal enabled trading. The Options check lets the monitor read the checkbox before acting and verify the saved setting afterward. Unsupported interface labels or missed disable evidence can prevent recovery.

## Requirements

- Windows 10 or 11 x64, MetaTrader 5, and PowerShell for the installer.
- The release includes the .NET runtime. **Installing and running the release requires no separate .NET runtime or SDK installation.** Building from source requires the .NET 10 SDK.
- Run the monitor and MT5 in the same Windows user session. Recovery depends on recognizable English MT5 controls.

## Install once and run automatically

Run the installer once. It starts the monitor immediately and schedules it to start again when you sign in after a Windows restart. You can close PowerShell after installation.

Download and extract the complete Windows x64 ZIP. [Release v1.1.0](https://github.com/rrez2002/MT5-AutoTrading-Monitor/releases/tag/v1.1.0) From the extracted directory, run the following in 64-bit PowerShell as the Windows user who runs MT5. Substitute the full executable path for the installation you want to watch.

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
| GlobalState | Always UNKNOWN in this release. The toolbar and Journal can lag. Check the background log’s Recovery field to see whether the saved setting was verified. |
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

These reads require neither focus nor a visible screen region. Queries use a 100 ms timeout per toolbar message. Minimized or background windows can retain stale UI state indefinitely. UI Automation depends on the terminal's accessibility provider. A button name or an Invoke action supplies no current state, and TogglePattern exposes a cycling action with no atomic “enable if off” operation. Matching a label twice or polling faster cannot eliminate the race. Recovery sends targeted window messages to open Options, navigate the tab control and actuate the checkbox and OK button. It validates ownership, labels and state before making a change. It never uses the global toolbar toggle, sends shortcut keys to the desktop, or restores or focuses the MT5 frame. Recovery is limited to two attempts per observed event with at least 15 seconds between attempts. Supported English resources and controls are required. The investigation established the Win32 behavior under Wine. Native Windows UIA provider behavior remains unverified. [Microsoft Toggle pattern](https://learn.microsoft.com/en-us/windows/win32/winauto/uiauto-implementingtoggle)

The process selector compares the full executable path in the current session, checks the main frame's class, owner and PID, and requires a unique matching toolbar command. A process restart discards cached control identity and Journal evidence. Access denial or ambiguity fails closed. Distinct installation paths distinguish simultaneous terminals. Multiple processes from the same executable path cannot be selected individually.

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
4. With the background monitor stopped, turn Algo Trading off and minimize MT5. Start the task and check the background log for “Waiting for restored, active MT5 window.” Restore and select MT5. Confirm that the checkbox is enabled and the log says “Enabled and verified in terminal Options.”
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
