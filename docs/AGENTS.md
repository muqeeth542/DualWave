# Coding assistant instructions for the future DualWave project

Goal: build a lightweight native Windows application that allows the same system audio to be listened to through two Bluetooth devices simultaneously. Read README.md and the planning documents (root or docs/) before coding.

## Build order
1. Implement only the Windows hardware feasibility console probe first. Enumerate active render endpoints by ID. Test A, B and both with quiet short original nonmusical tones. No claim of compatibility until the user confirms both are audible at once. If Windows hardware/driver prevents this, document evidence rather than building fake features.
2. After probe success, implement shared-mode source A loopback to distinct destination B. Primary A is the normal Windows playback path. Never feed its captured audio back into A. Keep the console version as a diagnostic.
3. Implement native WPF dashboard and settings only when the mirror works. Keep audio callbacks nonblocking and independent of WPF.
4. Add synchronization, virtual-source managed mode, packaging only after the prior stages pass. No third-party audio driver installation without the user knowingly approving it.

## Rules
- C#, .NET 10 LTS on a supported Windows installation, WPF, pinned stable NAudio 3.x packages. Check exact APIs against the installed version; compile and test after each milestone.
- Do not add Electron, web server, database, account system, audio recording, cloud upload, telemetry, custom kernel driver or undocumented default-device shortcuts.
- Use separate bounded buffers for separately managed outputs, validate endpoint identity, graceful cancellation and disposal, safe volume ramps and UI-safe events. No fake metrics. Use JSON local settings.
- Do not capture a microphone, bypass protected content, guarantee perfect synchronization, or claim simultaneous stereo works without real hardware testing. Test quiet signals only. App shouldn't store or transmit captured content.
- Preserve user defaults; no random registry edits, forced app routing, or system-wide gain changes without clearly labelled UI controls.
- Write unit tests for DSP/lifecycle using simulated endpoints; mark real-hardware checks Not run until tested on Windows. No unsupported package upgrades.
- Keep UI clean and accessible, with ordinary Windows light/dark theme, clear status, reliable Stop and visible capture indicator. Mirror mode delays B only; managed mode controls each branch.
- Report changed files, exact build/test commands, test output and unverified hardware limitations. Don't publish a repository or release without explicit user approval.

## First task
Create the minimal solution and Windows-only Probe, verify SDK and package restore, list/select endpoints, emit a low-level timed test tone on A and B individually then simultaneously. Exit cleanly and save a pass/fail log (no private audio data). Provide instructions for the tester to run on the laptop and report what they hear. Stop at this milestone and assess results before proceeding.

