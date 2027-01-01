# DualWave 0.2.1 validation

Dell Latitude 5480, Windows 11 Pro 10.0.26300, .NET 10 SDK 10.0.405, NAudio 3.4.0. A was the default realme TechLife Studio H1. B was the realme Buds Air7 Pro. Shared WASAPI, 48 kHz stereo float, 0 ms manual delay.

## Timing

Means in milliseconds from quiet pulse runs. The original v0.1 executable was sampled in place with a temporary PowerShell harness before changing any buffer. The revised project has its own repeatable Windows checks. Samples exclude the first 600 ms. Capture and render columns show current NAudio padding. A near-zero capture reading reflects packets already read. It does not imply instant capture.

| Build or profile | Requested capture / render | Prefill / ceiling | Capture | Queue | Render | Queue + render |
|---|---:|---:|---:|---:|---:|---:|
| v0.1 | 50 / 100 | 100 / 200 | 0.13 | 109.60 | 99.80 | 209.40 |
| Low Latency | 20 / 30 | 30 / 70 | 0.00 | 14.37 | 30.00 | 44.37 |
| Balanced | 30 / 50 | 40 / 100 | 0.00 | 20.67 | 50.00 | 70.67 |
| Stable | 50 / 100 | 100 / 200 | 0.00 | 91.81 | 99.91 | 191.72 |

No drops or additional inserted silence after warmup in these short runs. An earlier Low Latency configuration lost 2400 frames in one run and inserted 960 silent frames in another. The final engine waits for three B reads before starting capture and uses 30 ms Low Latency prefill. No hardware acoustic timing measurement was made.

## Checks

- Release build passed with 0 warnings and 0 errors. Original 9 checks passed before edits, 16 after profiles and dashboard, 17 after peak retention. Rebuilt and reran core and Windows checks after UI revisions.
- Passed simulated loss of either endpoint, changed default, duplicate IDs, failed start, repeated disposal and cancelled start.
- Passed 20 real start/stop cycles. One minute each with the source mixer kept active by zero-valued frames. After one second of warmup, Low Latency mean/peak queue 26.5/30 ms and Balanced 31.2/40 ms. Both recorded zero drops and zero new inserted silence. This checks real stream scheduling during silence. It is not an extended listening test.
- Packaged v0.2 direct Test both completed. Verified v0.2.1 dashboard, keyboard navigation, settings, sharing, Test mirror with both meters active, Stop, and close during sharing.
- Not verified by ear, physical disconnection, Windows default switching, 30-minute or two-hour continuous music playback, or every tray/preset interaction. No Windows device settings were changed.

## Process samples

The published 0.2.1 WPF process uses software rendering locally. With its dashboard visible, eight-second CPU delta samples divided by four logical CPUs showed 4.8% idle with 125 MiB working set and 6.0% sharing with 134 MiB working set after pulses ended. In a prior hardware-accelerated configuration the corresponding sharing sample showed 11% and 156 MiB. Short samples vary with load and are not sustained playback benchmarks. Meter peaks accumulate until the next UI refresh, and flow animation pauses during silence.

## Reproduction

Run from DualWave-Source/DualWave in PowerShell. Use the workspace SDK or a .NET 10 Windows SDK. The last two test commands open audio streams. The first of those plays quiet pulses. Review endpoint names and listening levels first.

```powershell
$env:DOTNET_ROOT = (Resolve-Path ../../.build/sdk).Path
$env:PATH = "$env:DOTNET_ROOT;$env:PATH"
$env:DOTNET_GENERATE_ASPNET_CERTIFICATE = 'false'
dotnet build -c Release
dotnet run --project tests/DualWave.Core.Checks -c Release --no-build
dotnet run --project tests/DualWave.Windows.Checks -c Release --no-build
dotnet run --project tests/DualWave.Windows.Checks -c Release --no-build -- "Headphones (realme TechLife Studio H1)" "Headphones (realme Buds Air7 Pro)"
dotnet run --project tests/DualWave.Windows.Checks -c Release --no-build -- "Headphones (realme TechLife Studio H1)" "Headphones (realme Buds Air7 Pro)" --soak
dotnet publish src/DualWave.App -c Release -r win-x64 --self-contained true -p:DebugType=None -o ../../DualWave-v0.2.1-Windows-x64
```

## Changes and rollback

Updated the solution and README, App project, App.xaml and code behind, MainWindow.xaml and code behind, AudioServices.cs, AudioQueue.cs and Core.Checks. Added Shell.cs, DualWave.ico, BufferProfile.cs and Windows.Checks. Use the untouched original folder or v0.2 folder for rollback. Close the current instance before launching another. Original source is in DualWave-v0.1-source-backup. The v0.2 source snapshot is .build/v02.tar. The two 0.2 versions share local appearance and preset storage.
