# Project structure, roadmap and validation

## Suggested repository tree
```text
DualWave/
  DualWave.sln
  README.md
  AGENTS.md
  .gitignore
  .editorconfig
  Directory.Packages.props
  docs/
    FEATURES.md
    UI-DESIGN.md
    ARCHITECTURE.md
    ROADMAP.md
    test-results.md
  src/
    DualWave.App/                   # WPF entry point
      App.xaml
      MainWindow.xaml
      Views/
        DashboardView.xaml
        SyncView.xaml
        SettingsView.xaml
      ViewModels/
      Resources/
        Themes/
        Icons/
    DualWave.Core/                  # Platform-independent logic
      Models/
      Contracts/
      Audio/
        FrameRingBuffer.cs
        SampleGain.cs
        DelayLine.cs
        SyncController.cs
      Services/
        AudioEngine.cs
        SettingsStore.cs
    DualWave.WindowsAudio/          # NAudio / WASAPI Windows adapter
      DeviceCatalog.cs
      WasapiCaptureSource.cs
      WasapiOutputSink.cs
      AudioDeviceWatcher.cs
    DualWave.Probe/                 # Console hardware validation
      Program.cs
  tests/
    DualWave.Core.Tests/
      BufferTests.cs
      DelayTests.cs
      GainTests.cs
      RoutingTests.cs
      EngineLifecycleTests.cs
    DualWave.WindowsAudio.Tests/    # Integration tests (Windows only)
  packaging/
    README.md
```
Only create what is needed for the current milestone; don't scaffold empty files to look complete. App and Probe depend on Core + WindowsAudio; WindowsAudio depends on Core; Core does not depend on WPF or Windows APIs. No server, database, website, login, Python backend or Bluetooth driver in MVP.

## Milestones (illustrative part-time student schedule)

| Stage | Task | Deliverable / gate |
|---|---|---|
| P0 · 1 session | Confirm Windows edition/build and Bluetooth adapter. Pair/confirm both devices. Set up supported .NET, Git. | System info and both endpoints visible. |
| P1 · 1–2 days | Console probe lists endpoints and plays independent, low-level test signals A, B and concurrently. | Real headphones audibly play concurrently; otherwise investigate pairing/profile/driver before continuing. |
| P2 · 2–4 days | Implement endpoint-specific loopback A → B; fix rate/channel conversion, bounded queue and stop/disconnect behavior. | Real system audio from local sources mirrored without duplicate A or feedback. |
| P3 · 2–3 days | Implement basic WPF dashboard, volume/mute, status, settings. | User can start/stop without console. |
| P4 · 2–4 days | Add manual delay, test clicks, diagnostics, recovery and presets. | Healthy 30-minute run on one verified device pair. App clearly reports mode limitations. |
| P5 · 3–7+ days, optional | Separate virtual capture source and two managed render streams. Add per-sink calibration/drift correction after measurement. | No feedback; both volume/delay controls actually independent. |
| P6 · 2–3 days | Accessibility, light/dark themes, tray, polish, installer and QA. | Stable release with support limits, no silent driver installation. |

All durations are estimates. Bluetooth compatibility and synchronization experiments can extend them. Only build advanced features after passing P1/P2. A working MVP is the goal before visual polish.

## Work checklist
- [ ] Record exact OS edition + build (`winver`), Bluetooth adapter/driver (Device Manager), headphone models; make no unsupported claims.
- [ ] Confirm both play manually; implement endpoint ID list and independent dual-tone probe.
- [ ] Add capture/source validation protected against feedback and accidental wrong output.
- [ ] Write queue, delay, gain and routing unit tests; implement per-sink buffers.
- [ ] Add console system-audio mirror; real Windows tests.
- [ ] WPF controls, status, settings, Stop; observe errors on device events.
- [ ] Add calibration and compatibility help; tune buffer profiles using measurements.
- [ ] Optional managed mode after user approval of virtual audio driver or other source.
- [ ] Verify packaging, licenses, accessibility and recovery, document tested hardware.
- [ ] Only publish repository/release when explicitly approved.

## Recommended Windows setup
Install the supported .NET 10 SDK from Microsoft on a supported Windows edition; confirm with `dotnet --info`. For Visual Studio use a version supporting .NET 10 and the **.NET desktop development** workload. VS Code with C# tooling and .NET CLI also works; WPF designer convenience is better in Visual Studio. On 8 GB RAM, keep background tools minimal. Use private Git locally initially.

Example initial commands (PowerShell, after prerequisites; these create a minimal probe only, not a finished app):
```powershell
mkdir DualWave
cd DualWave
dotnet new sln -n DualWave
dotnet new console -n DualWave.Probe -o src/DualWave.Probe -f net10.0
# Set TargetFramework to net10.0-windows in the probe csproj before using Windows APIs.
dotnet sln add src/DualWave.Probe/DualWave.Probe.csproj
dotnet add src/DualWave.Probe/DualWave.Probe.csproj package NAudio.Wasapi --version 3.4.0
dotnet add src/DualWave.Probe/DualWave.Probe.csproj package NAudio.Core --version 3.4.0
dotnet build
```
Verify NuGet resolved versions, package compatibility and current official docs before implementation. Later use `dotnet new wpf` for the UI and add unit tests. Keep one package version family; use a lockfile or central version pin.

## Testing matrix
| Test | Expected behavior |
|---|---|
| Built-in speaker + wired/USB output | Basic rendering and routing smoke test independent of Bluetooth. |
| Bluetooth A alone then B alone | Each emits test signal, no microphone opened. |
| Bluetooth A + B simultaneously | Both listeners audibly hear signal; record models/profile/adapter/version and any glitches. |
| Mirror A → B playing local test audio | Same signal, primary not duplicated; volume/mute and Stop work. |
| Source equals destination | Refused before capture; no feedback. |
| Different rates/channel formats | Correct pitch/time, no distortion and no exceptions. |
| Silence, burst load, lag | Bounded buffers, silence on underflow, meaningful counters, no UI freeze. |
| Disconnect B, reconnect B | A remains normal; B clears queue and resumes only per configured policy. |
| Default source change, source loss | Stop and ask for new selection; no unintended audio capture. |
| Bluetooth microphone / HFP state | Clear warning or graceful rebuild; no false stereo claims. |
| Sleep/resume, repeated Start/Stop (20 times), close from tray | No ghost players, crashes or lingering capture. |
| Two managed outputs and manual sync | Separate gain/mute/delay; verify real acoustic offset using a quiet test signal, recheck after 10/30 min. |
| 30 min and 2 hour soak | Measure total CPU, process memory, dropouts, occupancy and drift; no unbounded growth. |
| Optional virtual source crash/stop | User can restore original Windows output through settings; no unwanted persisted changes. |

Track tests as **Passed / Failed / Not run**, with adapter, endpoints and OS. Unit-test delay, gain, ring buffer, frame size handling, fan-out and lifecycle independently. A simulated audio engine or cloud computer test cannot verify Windows Bluetooth hardware. Run the actual audio acceptance tests on the test Windows laptop. Do not use protected tracks for test audio; short generated nonmusical tones or pulses are enough.

