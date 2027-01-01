# DualWave — Windows dual Bluetooth audio
**Project planning pack | v0.1 | 1 January 2027**

Working title: DualWave (a placeholder name; check availability before publishing).

## Purpose
Let two people listen to the same audio from one Windows laptop using two independently paired Bluetooth headphones or speakers. For example, two friends can watch a video together without sharing a single pair of earbuds. The app duplicates audio locally; no cloud service, online account, or microphone is required.

## Recommended stack
| Area | Choice | Rationale |
|---|---|---|
| Language | C# | Natural fit for Windows audio APIs, async code, device events and a native desktop UI. |
| Runtime | .NET 10 LTS, x64 | Current long-term supported runtime; confirm the actual Windows edition/build first. |
| Interface | WPF + XAML + MVVM | Lightweight native desktop controls, data binding, dark/light themes. |
| Audio | NAudio.Wasapi + NAudio.Core (start with verified stable 3.4.0; pin packages) | Wraps WASAPI for endpoint enumeration, capture and playback; DSP can be written in C#. |
| Windows APIs | MMDevice, WASAPI shared mode | Render two separate sound endpoints; use the Windows Bluetooth driver stack. |
| Settings | Local JSON via System.Text.Json | No database or backend needed. |
| Diagnostics | Local structured logs; no audio contents | Help distinguish hardware/driver failures from software bugs. |
| Testing | xUnit + Windows hardware tests | Unit-test buffering, delay and routing, then test real Bluetooth devices. |
| Tooling | Visual Studio 2026 with .NET desktop workload, or VS Code + .NET CLI; Git | Reproducible builds; no paid tooling required for prototyping. |

Why not Python, Electron or C++? Python is useful for quick DSP experiments, but Windows endpoint lifecycle and distribution are easier with C#. Electron still needs a native audio component and adds overhead. C++ gives deeper control but is unnecessary for the first driver-free prototype.

Target a Dell Latitude 5480 (i5, 8 GB RAM, Intel HD 620). Verify current OS using `winver`, update status, and adapter with Device Manager. A Windows kernel version beginning 10.0 does not by itself distinguish Windows 10 and 11. .NET 10's supported operating systems are listed in Microsoft documentation; supported Windows 11 is preferred, and regular Windows 10 22H2 cannot be assumed supported. If this machine is outside the current support table, resolve that before committing to an installer.

## Read in this order
1. [FEATURES.md](FEATURES.md): scope, requirements and acceptance criteria.
2. [UI-DESIGN.md](UI-DESIGN.md): screen designs, interactions and visual direction.
3. [ARCHITECTURE.md](ARCHITECTURE.md): routing, formats, synchronization, limitations and failure handling.
4. [ROADMAP.md](ROADMAP.md): repository structure, step-by-step milestones and tests.
5. [AGENTS.md](AGENTS.md): implementation brief for a coding assistant in your future repository.

## Main decision
**Start with hardware feasibility, not the polished interface.** Pair both headphones manually in Windows settings. Test each endpoint and then play an original test tone through both simultaneously. A dual Bluetooth connection does not guarantee two simultaneous stereo streams. If that fails, diagnose the OS/adapter/device limitation before implementing the rest. No custom Bluetooth protocol, kernel driver, or virtual cable is required to try the MVP.

The first system-audio mode mirrors the primary Windows playback endpoint to a second distinct endpoint. A later optional virtual-source mode lets the program manage both output streams and compensate delay on either side. Exact acoustic sync is not guaranteed because Bluetooth codecs, earbuds and radios introduce varying latency.

## Documentation sources
- Microsoft: [WASAPI loopback capture](https://learn.microsoft.com/en-us/windows/win32/coreaudio/loopback-recording), [stream routing](https://learn.microsoft.com/en-us/windows/win32/coreaudio/stream-routing), [Bluetooth Classic Audio](https://learn.microsoft.com/windows-hardware/drivers/bluetooth/bluetooth-classic-audio).
- [.NET support policy](https://dotnet.microsoft.com/en-us/platform/support/policy), [Windows installation/support table](https://learn.microsoft.com/en-us/dotnet/core/install/windows), [WPF overview](https://learn.microsoft.com/en-us/dotnet/desktop/wpf/overview/).
- [NAudio 3.4.0 package](https://www.nuget.org/packages/NAudio/3.4.0), [project documentation](https://github.com/naudio/NAudio).

This is a design and implementation plan, not a compiled app. No Bluetooth hardware test has yet been performed.

