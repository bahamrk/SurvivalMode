<div align="center">
  <img src="src/Desktop/Survival.svg" width="84" alt="">
  <h1>Survival Mode</h1>
  <p dir="rtl"><strong>صُنع بحب لأصحاب اللابتوبات ومحبي التنقّل. سيقاوم لابتوبك ليبقى على قيد الحياة.</strong></p>
  <p>Windows x64 · Arabic and English · C# and .NET 10 · Preview 0.2.0</p>
  <p><a href="START-AR.md">دليل الاستخدام بالعربية</a> · <a href="https://github.com/bahamrk/SurvivalMode/releases">Releases</a> · <a href="docs/TESTING.md">Testing</a></p>
</div>

Unplug your laptop and keep working. Survival Mode trades processor performance and display time for a smaller battery budget. It starts in **monitor mode**. You choose when it may switch power plans and can stop it at any time.

## Try it

Choose the x64 setup or extract the portable ZIP from a preview release. Both packages include the runtime. The app does not require an SDK or a network connection. Preview binaries are unsigned. Check the source and SHA-256 hashes before running them. Follow any security warnings or organizational restrictions on your PC.

1. Open Survival Mode while plugged in. Click **English** if you prefer. Check that the charger and battery readings match Windows.
2. Save your work. Choose a profile and click **Arm for unplugging**. If already on battery, click **Activate on battery**.
3. Unplug. Minimize to keep monitoring in the notification area. Reconnect to restore the previous scheme. Unplug again to reapply while armed.
4. Choose **Stop and restore plan** or close the window to stop. Double-click the tray icon to return. Each launch starts in preview. This app does not install a service or run at sign-in.

| Profile | Requested CPU ceiling | Turn display off when idle | Optional brightness ceiling |
| --- | ---: | ---: | ---: |
| Survival | 30% | 60 s | 35% |
| Extreme (preselected) | 15% | 30 s | 20% |
| Adaptive | Starts with Survival, changes to Extreme at 25% or below and back at 30% | Follows the active profile | Follows the active profile |

The engine preserves stricter existing caps, requests a processor minimum of at most 5%, and requests disabled boost and a higher efficiency preference where supported. CPU percentages are power policy values. They do not describe utilization or promise a reduction in watts. A task may take longer and consume more total energy. Devices with Modern Standby, enterprise policies or OEM controls may deny plan cloning or ignore individual requests. Unsupported optional settings appear under **Details**.

**Last Breath** warns at 10% while armed. Hibernation is off by default. If explicitly enabled on a compatible machine, a 60-second countdown lets you cancel or plug in. A fresh battery reading and a plan check precede the request. Windows can decline or hibernate sooner under its own policy. Save your work normally. The app does not save documents, disable system protections or change critical battery thresholds.

## Data and recovery

- While running, the app records local CSV samples roughly every minute and when modes change. **Compare runs** shows up to 20 continuous battery segments of at least ten minutes from the most recent 40 logs. Missing wattage stays blank. Compare equivalent tasks, screen conditions and durations. See the [measurement protocol](docs/TESTING.md).
- The desktop app and CLI share an exclusive lock and recovery journal in `%LOCALAPPDATA%\SurvivalMode`. No application telemetry is uploaded. Logs include timestamps and charge readings. Keep them out of public issues unless you review them first.
- Before changing anything, the engine records the original and temporary power plan IDs. It copies the current scheme, changes only DC settings on that copy and verifies activation. It leaves running apps, GPU drivers, network connections, security software and sleep thresholds alone.
- A manual switch to another scheme pauses automation. Unknown power or battery removal triggers restoration. If interrupted, reopen the program and choose **Recover previous plan** using the same account. Recovery checks the temporary scheme name before deletion, including the 0.1 marker.
- If recovery cannot identify the copy, open **Power Options** in Windows and select a known plan. Compare `powercfg /list` with the IDs in `recovery.json`. Do not delete an unidentified or active scheme. A renamed or incomplete copy may need manual review. Uninstall only after recovery. Uninstall removes the app and its shortcuts, leaving personal logs intact.

## Build and verify

Install the .NET 10 SDK to develop. The self-tests run against simulated power devices on Windows or Linux. They do not change your computer’s power plan.

```sh
dotnet build SurvivalMode.slnx -c Release
dotnet run --project src/SurvivalMode -c Release -- --self-test
dotnet run --project src/Desktop -c Release
```

The third command opens the Windows desktop app. For distribution, install Python 3.10+ and NSIS 3.11+ with the x64 Unicode target, then run `python scripts/package.py`. This creates a self-contained portable ZIP, per-user installer and SHA-256 checksums in `artifacts/`. The .NET license and runtime notices shipped in those packages apply to the bundled components.

The optional command line client lives in `src/SurvivalMode`. Run `dotnet run --project src/SurvivalMode -- --help` for the full list. It retains monitor mode, `--apply`, `--apply --extreme` and `--recover` from v0.1. It also supports `--apply --adaptive`, `--no-dim` with apply, and a read-only Windows `--probe`. Ctrl+C restores the scheme. The CLI never hibernates.

**Project status** · Source is available for inspection. No open-source license has been granted for the project code. The published preview has no measured battery-life guarantee.

[Microsoft power plans](https://learn.microsoft.com/windows-hardware/design/device-experiences/powercfg-command-line-options) · [Power status](https://learn.microsoft.com/windows/win32/api/winbase/ns-winbase-system_power_status) · [Discharge readings](https://learn.microsoft.com/windows/win32/api/winnt/ns-winnt-system_battery_state)
