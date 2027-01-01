# DualWave 0.3 verification

January 1, 2027 · Dell Latitude 5480 · Windows 11 Pro 10.0.26300 · .NET SDK 10.0.405 · self-contained Windows Desktop 10.0.16 · NAudio 3.4.0

The default multimedia endpoint was the realme TechLife Studio H1. B was the realme Buds Air7 Pro. The stream ran at 48 kHz, stereo float, 0 ms manual delay. Hardware measurements describe Windows and DualWave buffering only. No microphone or acoustic arrival measurement was used.

## Why Low Latency changed

The initial Low Latency configuration requested 20 ms of capture, 30 ms of render and 30 ms of queue prefill. Short pulses looked clean but a longer run showed occasional interruptions. The release requests **30 ms of capture**, retaining 30 ms of render and 30 ms initial prefill. Balanced remains the default with 30 ms of capture, 50 ms of render and 40 ms of prefill. Stable requests 50/100/100 ms.

The hardware test kept A active with a continuous stream of zero-valued frames. During comparison periods a second shared-mode test consumed A and rendered to B at zero gain, so it could measure queue behavior without duplicating audible output. The laptop was also building the app for part of the run. Timing varies by scheduling and run. The comparisons are indicative, not controlled acoustic measurements.

| Trial | Duration | Dropped frames | Additional silence frames | Observation |
|---|---:|---:|---:|---|
| Initial Low Latency, 20 ms capture | 30 minutes | 1,150 | 49,292 | Queue mean 29.9 ms, peak 60.0 ms. 1.03 s of silence total |
| Low Latency, 30 ms capture comparison | 12 minutes | 0 | 2,229 | 4 recoveries, about 46 ms total inserted silence |
| Balanced comparison | 3 minutes | 0 | 0 | Queue recovered from about 2 ms to around 30 ms |

The 12-minute comparison overlapped the middle of the 30-minute run. Over an approximately corresponding interval (seconds 744–1488) the 20 ms stream logged 7 more recoveries, 358 dropped frames and 9,357 inserted silence frames. The larger requested capture buffer preserved more headroom in this test. The monitors used the development engine before a later fix to apply the raised prefill threshold immediately on a returning burst. The updated path has a dedicated regression test. These are development trials, not 30 minutes of audible playback on the final EXE.

## Final pulse checks

Final source against the same endpoints. Five quiet pulses per three-second trial. The test checks for nonzero mirrored samples, a valid default and two distinct endpoints. It verifies that the queue empties after disposal. Means exclude the first 600 ms. Current WASAPI capture padding can read zero between callbacks.

| Profile | Capture padding | Render padding | Queue | Queue + render |
|---|---:|---:|---:|---:|
| Low Latency | 0.15 ms | 29.85 ms | 20.38 ms | 50.23 ms |
| Balanced | 0.07 ms | 49.79 ms | 28.28 ms | 78.07 ms |
| Stable | 0.07 ms | 99.86 ms | 80.57 ms | 180.43 ms |

All three final pulse runs had zero drops and zero new silence frames after warmup. See [v0.2.1 results](test-results.md) for the original v0.1 reference of 209.4 ms. Short samples vary and cannot establish a guaranteed improvement over v0.2.1.

The pair changed before final GUI verification. Windows reported the HUAWEI FreeBuds SE 2 as default, with Speakers (2- realme TechLife Studio H1) also available. The published EXE disabled Start for the nondefault A and again for duplicate selections. With the FreeBuds selected as A and Studio H1 as B inside the app, Balanced Start and Test mirror produced both meter readings and a 30 ms queue snapshot. Stop returned the app to Idle. Windows volume and default were left alone.

## Build, tests and controls

- Release build passed with zero warnings and zero errors. All 23 core checks passed, including simulated 30-minute clock offsets in both directions at 250 ppm, stereo interpolation at 44.1 kHz, short-gap recovery, prolonged idle, bounded reserve, mute and input validation.
- Passed 20 real start/stop cycles. Simulated endpoint checks cover wrong defaults, loss of either device, duplicate IDs, failed and cancelled startup, expiry and the same-pair recovery rule. No physical headphones were disconnected and the Windows default was not changed.
- The installation copy, overwrite protection and Windows shortcut creation/removal passed in a temporary directory. The actual Start menu, Desktop and sign-in entries were not modified. The installer is part of the portable EXE. Global shortcuts were briefly enabled to verify mini-player and mute, then turned off.
- The standalone window displayed both Realme endpoints and Windows battery readings. Checked the System appearance choice, switching pages, the floating view, delay steps, Reset and Save timing. Saved Balanced with 0 ms delay and adaptive mode enabled. Reconnection, global shortcuts and sign-in launch are off.
- Verified one AMD64 executable, version 0.3.0, 174,588,955 bytes, SHA-256 `1A63583F841E8819AF0E55CB07CB25782AC10FD2D6CBFA1983C5C52E9E163AD5`. The final standalone file launched with DOTNET_ROOT and DOTNET_ROOT_X64 pointing to the EXE-only folder. An uncompressed bundle was chosen to reduce working memory. The Sync page sampled about 132 MiB of working set versus about 260 MiB compressed. Short CPU observations varied from about 4% to 20% of total CPU including startup. No sustained CPU claim.
- No claim of perfect synchronization or uninterrupted playback on other devices. A real listening test is required to compare acoustic delay. A restart or Bluetooth codec change can change the result.

## Reproduce from DualWave-Source/DualWave

Use the local SDK below or an installed .NET 10 SDK. Close DualWave before running hardware tests. Confirm the exact device names and default first. The hardware command without a flag plays quiet pulses. The long command mirrors A, including other audio played through A during the test. The optional monitor commands require an already active A stream and use a muted B.

```powershell
$env:DOTNET_ROOT = (Resolve-Path ../../.build/sdk).Path
$env:PATH = "$env:DOTNET_ROOT;$env:PATH"
$env:DOTNET_GENERATE_ASPNET_CERTIFICATE = 'false'
dotnet build -c Release
dotnet run --project tests/DualWave.Core.Checks -c Release --no-build
dotnet run --project tests/DualWave.Windows.Checks -c Release --no-build
dotnet run --project tests/DualWave.Windows.Checks -c Release --no-build -- --battery
dotnet run --project tests/DualWave.Windows.Checks -c Release --no-build -- "Headphones (realme TechLife Studio H1)" "Headphones (realme Buds Air7 Pro)"
dotnet run --project tests/DualWave.Windows.Checks -c Release --no-build -- "Headphones (realme TechLife Studio H1)" "Headphones (realme Buds Air7 Pro)" --long
dotnet run --project tests/DualWave.Windows.Checks -c Release --no-build -- "Headphones (realme TechLife Studio H1)" "Headphones (realme Buds Air7 Pro)" --monitor
dotnet run --project tests/DualWave.Windows.Checks -c Release --no-build -- "Headphones (realme TechLife Studio H1)" "Headphones (realme Buds Air7 Pro)" --monitor-low
dotnet publish src/DualWave.App -c Release -p:PublishProfile=Standalone -p:DebugType=None -p:DebugSymbols=false -o ../../DualWave-v0.3-Standalone-x64
```

The final --long command uses the revised Low Latency request. Historical trial summaries accompany this report. Changes are in DualWave.Core (AudioQueue, ClockControl, BufferProfile), DualWave.App (audio services, window, shell, session, Windows integration, battery, recovery, optional installation, notices and publish profile), both check projects and README. The original v0.2.1 output remains in its original folder. Its source snapshot is in .build/v021.tar.
