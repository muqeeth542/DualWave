# DualWave 0.3 for Windows x64

[![Windows build](https://github.com/muqeeth542/DualWave/actions/workflows/windows.yml/badge.svg?branch=main)](https://github.com/muqeeth542/DualWave/actions/workflows/windows.yml)
[![Latest release](https://img.shields.io/github/v/release/muqeeth542/DualWave)](https://github.com/muqeeth542/DualWave/releases/latest)
[![MIT License](https://img.shields.io/badge/License-MIT-238636)](LICENSE)
![Windows x64](https://img.shields.io/badge/Windows-x64-0078D4)
![.NET 10](https://img.shields.io/badge/.NET-10-512BD4)

DualWave mirrors Windows system audio to a second output so two people can listen together. It uses WASAPI loopback and needs no extra audio driver. Bluetooth timing varies by device.

[Download the setup wizard](https://github.com/muqeeth542/DualWave/releases/download/v0.3.0/DualWave-Setup.msi) · [Download the portable EXE](https://github.com/muqeeth542/DualWave/releases/download/v0.3.0/DualWave.exe) · [Release notes and checksums](https://github.com/muqeeth542/DualWave/releases/tag/v0.3.0)

## Install or run

Download **DualWave-Setup.msi** and double-click it. Choose whether to create a desktop shortcut, select **Install**, then **Launch DualWave** or **Close**. Running this same package again offers repair and removal. Open **DualWave 0.3** from Start. To remove it, close DualWave and use **Settings → Apps → Installed apps**. Preferences stay in your local app data folder. Setup leaves sign-in launch, audio devices and drivers alone.

Alternatively, run **DualWave.exe** as a portable application. Choose one installation method. The portable app's **Install for me** command does not register a Windows uninstaller. If you already used that command, remove the manual copy before installing the MSI.

Both packages are unsigned and bundle the .NET 10 desktop runtime, NAudio and third-party notices. Windows may display a publisher warning. On first launch .NET extracts native files to a per-user cache.

## Build from source

On Windows x64 with the .NET 10 SDK, run these commands from the repository root. The default checks do not play audio.

~~~powershell
dotnet build -c Release
dotnet run --project tests/DualWave.Core.Checks -c Release --no-build
dotnet run --project tests/DualWave.Windows.Checks -c Release --no-build
dotnet publish src/DualWave.App -c Release -p:PublishProfile=Standalone -p:DebugType=None -p:DebugSymbols=false -o artifacts/portable
~~~

To package the portable EXE with WiX 4, use a fresh tools directory. The roll-forward setting applies to the current shell.

~~~powershell
dotnet tool install wix --version 4.0.6 --tool-path artifacts/tools
$env:DOTNET_ROLL_FORWARD = 'Major'
./artifacts/tools/wix.exe build installer/DualWave.wxs -arch x64 -d "AppExe=artifacts/portable/DualWave.exe" -pdbtype none -o artifacts/DualWave-0.3.0-x64.msi
~~~

To build the branded setup wizard after publishing the EXE and installing WiX above, run this command from the same PowerShell session on Windows.

~~~powershell
./installer/Build-Wizard.ps1 -Wix ./artifacts/tools/wix.exe
~~~

The wizard is written to **artifacts/wizard/DualWave-Setup.msi**. It installs the same per-user application as the original MSI. The desktop shortcut is optional and off by default. For unattended installation, pass DESKTOPLINK=1 to msiexec to request the shortcut. Launch is interactive only.

## First listen

1. Close any older DualWave process. Connect both headphones in Windows and make A the default multimedia output.
2. Check the device cards. Choose two distinct physical outputs. Avoid a virtual output that routes B back into A. Battery percentages appear when Windows supplies them. They are device readings, separate from volume.
3. At a comfortable device volume, choose **Test both** for three seconds of quiet pulses directly on both devices. This bypasses B's software controls.
4. Select **Start sharing**. Windows still plays A directly. DualWave opens shared WASAPI loopback on A, then sends one copy to B. **Test mirror** plays pulses on A only so you can hear the actual copy on B.
5. Use **Stop** or Esc to end sharing. A continues normally. Closing the window exits DualWave. Minimizing can optionally hide it in the tray.

The slider and mute for A affect all apps using that Windows output. B's slider and mute affect only the mirror. Startup and preset recall never write Windows volume or select a new Windows default. DualWave does not open a microphone or save captured audio.

## Sync

Start with **Balanced**, **Adaptive buffering + drift control** on, **Added delay on B** at 0 ms. Stop sharing to change profiles. Try Low Latency if B is late. If you hear gaps, move back to Balanced or Stable. Stable with adaptive control off uses v0.1's fixed timing requests.

- **If B is early**, use Test mirror and add delay in 5 ms steps. Arrow keys adjust the focused slider by 1 ms. Changing delay flushes queued sound and briefly interrupts B.
- **If B is late**, leave delay at zero. A is already playing through Windows. No driver-free mirror setting can advance B or hold A. If one headset is consistently earlier, you can try swapping the roles manually in Windows and DualWave and calibrating again.
- **Save timing** recalls B delay and adaptive mode for that ordered pair of endpoint IDs and buffer profile. **Settings → Device presets** also saves B volume and mute. Loading a preset is explicit. Re-saving the same pair and profile updates it.
- **Live buffers** shows the current Windows capture and render padding plus the app queue. The rate readout is a small adjustment to B's sample consumption in parts per million. It does not measure Bluetooth receiver latency. Silence counters include startup, pauses and queue priming. Repeated increases during continuous sound warrant a more stable profile.

The adaptive controller estimates queue error once per second, filters jitter, and adjusts consumption by at most ±0.1% using the same fractional position for both stereo channels. It adds up to 10 ms of safety margin per short interruption and releases 5 ms per 30 seconds of stable playback. Very long pauses clear the temporary margin. The ring is bounded. Excess old frames are discarded with a new gain ramp. This controls software backlog and clock drift. It cannot guarantee that two different Bluetooth receivers will sound simultaneous.

## Windows controls

- **Ctrl+1–4** switches pages. **Ctrl+5** or the title-bar button toggles the always-on-top mini-player. **Alt+S** toggles sharing. **Esc** stops.
- Enable global shortcuts in Settings to use **Ctrl+Alt+Shift+S** for sharing, **Ctrl+Alt+Shift+M** for mute B and **Ctrl+Alt+Shift+D** for the mini-player while the app is running. If a key is taken, the group remains off.
- Double-click the tray icon to restore. The menu offers mini-player, start/stop, B volume, mute and exit. Windows can suppress tray notifications.
- Appearance can be Dark, Light or System. Windows battery information refreshes approximately once per minute while the window is visible. Missing battery data is left blank.
- **Resume the same pair** is off by default. When enabled, an interrupted session can wait up to two minutes for exactly the original devices. A must be the Windows default. An active A losing default status cancels recovery. Stop cancels pending reconnection. A quick second failure after an automatic restart requires manual review. This does not pair devices or reconnect Bluetooth at the OS level.
- **Install for me** is optional. It copies this EXE to `%LOCALAPPDATA%\Programs\DualWave\0.3` and adds a Start menu shortcut. It refuses to overwrite an existing installation. **Create desktop shortcut** and **Open at sign-in** are separate choices. If using the portable EXE, choose its permanent location before adding shortcuts. Sign-in launch opens idle.
- To remove a manually installed copy, turn off sign-in launch, exit DualWave and remove its versioned shortcuts and installed EXE. Local settings in `%LOCALAPPDATA%\DualWave\v3.json` are separate. v0.3 reads the older v2.json only on first use. To roll back, close v0.3 and launch v0.2.1 from its existing folder.

## Troubleshooting and testing

Disconnects, Bluetooth microphone use, exclusive audio, protected content and radio congestion can affect playback. The Troubleshooting page links to Windows Sound and Bluetooth settings. No settings are changed by opening these links.

See [v0.3 test results and build commands](docs/test-results-v0.3.md). Earlier files in docs describe past milestones and plans.

## Code signing policy

DualWave v0.3.0 is unsigned. The project is seeking free code signing for the portable EXE and wizard MSI. The following attribution applies only to future releases signed through the program.

> Free code signing provided by [SignPath.io](https://about.signpath.io), certificate by [SignPath Foundation](https://signpath.org/).

[muqeeth542](https://github.com/muqeeth542) is the project maintainer, committer, reviewer and signing approver. Contributions from others require maintainer review. Signing requires explicit maintainer approval for a build traced to reviewed source. Pull requests cannot sign or publish releases. Project members must use multi-factor authentication for GitHub and SignPath.

The [Windows workflow](.github/workflows/windows.yml) runs automated checks and builds unsigned packages. For signed releases, the project will sign the standalone EXE first, package that signed executable in the MSI, then sign the MSI and publish checksums for the final downloads.

## Privacy

DualWave processes system audio in memory. It does not record audio to disk, use the microphone, send telemetry or upload audio. Preferences and device presets are stored locally. The app does not transmit information to other networked systems unless explicitly requested by the user or installer operator.

## License

DualWave is available under the [MIT License](LICENSE). Third-party dependencies retain their [own licenses and notices](src/DualWave.App/Notices).
