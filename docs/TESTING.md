# Test protocol

## What each check can establish

- `dotnet run --project src/SurvivalMode -c Release -- --self-test` uses deterministic fake power plans, fake battery data and temporary journals. Tests include 100 unplug/plug cycles, failures before and after activation, renamed schemes, manual choice, sensor sentinels, a final-second AC change, cancellation, clock gaps and measurement history.
- The Windows workflow builds the desktop client, calls the read-only CLI probe, opens and paints both interface languages, installs the preview in a disposable runner, checks the installed binary, runs the UI smoke check and uninstalls it. These are configured checks. Look at the particular run before relying on a result.
- A hosted VM cannot establish battery savings. Do the following checks on a Windows x64 laptop with a working battery before calling the app hardware-validated. Do not drain a device to trigger hibernation. The simulated test covers that path.

## Acceptance on a laptop

1. Save open documents. Read `powercfg /getactivescheme` and `powercfg /list`. Keep a local note of the active GUID. Leave Last Breath hibernation off.
2. In preview, unplug and reconnect once. Verify source changes and no new plan. Confirm the local log is created.
3. Arm Survival. Unplug, then inspect the active scheme and the DC value of each supported setting. AC values must remain the same. On devices that deny duplicate schemes expect a visible failure and no activation.
4. Reconnect and verify the original GUID and no extra plans. Repeat in Extreme. Stop on battery, then repeat with a normal window close. Confirm no journal remains after each successful recovery.
5. Switch manually to a different existing scheme while active. Confirm the app stands down without overriding your selection. Minimize to the tray, reopen, switch languages and test at 100% and 150% display scaling.
6. Test denial, forced termination, missing schemes and corruption in the simulation or a disposable lab VM. Do not remove the primary plan on a personal machine.

## Measure rather than predict

Run Preview, Windows Energy Saver, Survival and Extreme in a rotated order. Keep a separate note for the Windows Energy Saver run, since the logger records it as Preview. Repeat each at least three times for 30 minutes with the same starting charge range, test video, wireless state, audio, ambient temperature, display brightness and refresh rate. Turn off app dimming to isolate CPU policy. A second series with dimming enabled measures the whole profile. Compare the median discharge rate across matched runs, and record completed work for CPU-intensive tasks.

The CSV timestamps are UTC. The UI displays local times. Segment means integrate adjacent valid discharge rates, require 30 seconds and 80% coverage, and reset after a source or profile change or a gap above 90 seconds. Missing rates are never inferred from percentages. A percentage-point change is an approximate measure. No field result has been assumed.
