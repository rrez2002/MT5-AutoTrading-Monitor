# Recorded verification

## Guard 1.2.0 on 30 December 2026

The former report constructor hard-coded UNKNOWN. The foreground checks rejected both background frames and dialogs still acquiring focus. A failed toolbar probe discarded a usable frame. Waiting for focus did not consume a retry or have a deadline. Fixed sleeps after direction keys did not verify tab selection. The reported 58 records were summarized by the user. The original JSONL was unavailable for independent recounting.

The Release build passed with warnings treated as errors. Nine Journal checks and the deterministic recovery tests passed under .NET SDK 10.0.404. Tests cover delayed and out-of-order events, disabled-with-reason, restart and PID reuse, read-only snapshots, missing toolbar, timeout, cancellation, stale evidence, bounded retries and read-only verification after submission.

The live lab used Wine 11.1 on macOS ARM64 with an isolated portable copy of MT5 x64 build 6331. No trading account or EA was configured. The final self-contained executable SHA-256 was `c5a782ecc1d5256a7511537296ea37689c1c27881ed2cd6cf0964234eccd1205`.

| Scenario | Observed result |
|---|---|
| Minimized with another application in front | The external probe recorded iconic true and active false. At 22:39:01 --once estimated OFF. At 22:39:02 the worker verified ON in reopened Options. The toolbar then became CHECKED. A separate read confirmed ON. The frame remained minimized but acquired activation. |
| Second disable during cooldown | The lab generated an OFF at 22:39:13.788. The worker saw the Journal event at 22:39:16, verified ON at 22:39:17 and did not replay that OFF. |
| Restart guard with stale Journal | At 22:40:10 the latest event was still OFF. The guard read ON in Options and left the checkbox enabled. An Options change did not consistently produce a matching Journal ON. |
| Restart MT5 | During development the guard observed CLOSED, then PID 848 replacing 304 with a new start time. The prior enable persisted. The final binary also reported CLOSED with no Journal or recovery state on exit. |
| Idle cost | Worker CPU time increased by 0.21 seconds over approximately 37 seconds in a short idle Wine sample. This excludes Wine server and terminal CPU. |

Native Windows 10/11, build 5975 and scheduled task installation remain untested. Use the demo checks in README.md. A successful Options read verifies the saved platform option at that instant. There is no continuous external proof of trade execution permission.

## Automatic recovery on 4 December 2026

The self-contained Windows x64 build ran against an isolated MT5 build 6331 on macOS under Wine. The terminal was switched off and minimized before the worker started. The log reported “Waiting for restored, active MT5 window.” The main window stayed minimized and enabled, with no Options dialog and toolbar state 4. After the terminal was restored and brought to the foreground, the worker opened Options, checked and applied the global option, then reopened Options and verified the checked state. The toolbar then reported state 5. The test used the toolbar as a trigger without a configured Journal. Native Windows execution remains unverified.

## Initial monitor-only release

Test date was 23 November 2026. The host was macOS on ARM64. The application ran as a Windows x64 executable using the Wine 11.1 distribution shipped with MetaTrader 5. Tests used isolated portable terminal copies, without copying accounts, credentials or EA configuration from the installed trading profile.

The investigated MetaQuotes x64 executable identified itself in its terminal Journal as build 6316. Its SHA-256 was `cd72af4d07378b9c042ea264721141f28eec8104d7234d2c43d63dbd1e55f473`. The targeted terminal and a second installation had distinct executable paths within the same test desktop.

| Check | Observed result |
|---|---|
| Global control identity | Main frame, toolbar Windows class, command label, accelerator mapping and command membership agreed. In the tested layout the button was at index 11. The monitor discovers its index at runtime. |
| Stale state reproduction | At 21:05:56 local time the lab changed the switch to enabled. The toolbar still returned 4 (unchecked) in the subsequent read and minimized-window probe. The terminal's own Journal later recorded the enable at 21:05:56.284. |
| Independent read investigation | The official MetaTrader5 Python binding 5.0.6231 timed out during initialization on the isolated terminal. It was excluded from the release. |
| Windows executable | Self-contained .NET 10.0.15 x64 Windows GUI-subsystem executable ran in one-shot and background modes. |
| On/off observations | Live snapshots observed both CHECKED and UNCHECKED, kept the effective state UNKNOWN and never dispatched recovery. The monitor recognized the published ON event at 21:06:50.187. |
| Journal lag | After the lab disabled the switch at 21:18:06, the monitor observed UNCHECKED while the last published event was still ON. The terminal later flushed the OFF record timestamped 21:18:06.007. |
| Window conditions | Snapshots completed on minimized and resized frames and while another terminal was open. A modal frame produced UNKNOWN. |
| Instance selection | Two running installations returned distinct PIDs. The target showed CHECKED while the second remained UNCHECKED. Closing the target produced CLOSED while the other remained RUNNING. |
| Restart | Background logs recorded closure, startup without a ready frame, and reattachment with a new PID and start time. The prior process's Journal evidence was cleared. |
| Reader regression checks | Seven checks passed for partial lines, ON and OFF events, filtering unrelated sources, process restart, closure and mismatched data folder. |
| Deployment scripts | Installer, removal and live-verification scripts passed PowerShell syntax parsing. |

The lab controlled the switch solely to generate test inputs. The shipped monitor contains only read queries to the terminal. Native Windows 10/11 execution, logon task registration, sign-in startup and removal still require acceptance testing on a Windows machine. The README contains the commands and expected outcomes.
