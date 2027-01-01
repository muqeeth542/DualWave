# Product requirements — DualWave

## Core user stories
- As a listener, I can choose two available audio outputs and hear the same system sound on both.
- As a second listener, I can set my listening level without changing the first user's volume in managed mode.
- As someone watching a video, I can reduce audible mismatch between the listeners where the selected routing mode allows.
- If a device disconnects, I can understand what happened and safely reconnect it without feedback or runaway buffering.

## MVP (v0.1)
| ID | Feature | Acceptance criterion |
|---|---|---|
| F01 | Output picker | Enumerate active Windows render endpoints by persistent endpoint ID; show current default, friendly name, availability. Allow opening Windows Bluetooth Settings to pair new devices. |
| F02 | Compatibility test | Offer short, low-volume nonmusical test tone A, B and both. Report stream-open errors; confirm audible output with the user, since a successful API call alone is not proof. |
| F03 | Mirror mode | User selects an already audible primary endpoint A and a different secondary B; an explicit Start opens local loopback on A and renders its PCM to B. No double playback to A. |
| F04 | Playback controls | Start, Stop, mute secondary, secondary software volume, primary Windows-device volume control clearly labelled. Stop disconnects mirror only; primary's normal audio continues. |
| F05 | Real-time status | Idle, starting, mirroring, degraded, reconnecting, stopped or error; show separate device status, signal meters and buffer health. A stream-open status is not equivalent to sound reaching the listener. |
| F06 | Basic sync | Secondary delay slider 0–500 ms (1 ms increment, usable 10 ms keyboard step); Reset. Explain that this can only delay B further, not advance B or delay the original A. |
| F07 | Device change handling | If B disappears, leave A alone; pause B, clear stale samples, re-enumerate and allow explicit recovery. On A removal/default switch stop mirroring and ask to confirm new source. |
| F08 | Presets | Remember selected endpoint IDs, volume, delay, appearance and mode; never silently reroute to an unrelated endpoint. No capture at app startup unless explicitly enabled later. |
| F09 | Privacy | All audio remains in RAM; no microphone capture, recording, upload, telemetry or accounts. Explicit status while system loopback runs. Keep logs free of audio contents and avoid sensitive device IDs in exported logs. |
| F10 | Basic diagnostics | Show source/render format, device names, buffer occupancy, estimated software delay, dropped frames, last error, and retry help. Do not label estimates as measured earbud latency. |

MVP is successful only on a tested device combination, not every Bluetooth product.

## v0.2 — Managed dual-output mode
- Use a distinct virtual audio source chosen by the user, separate from both physical outputs; see architecture. An installed vendor-supported virtual cable is optional, not silently installed.
- Independent software gain and mute per A and B; linked master gain; safe fade-in/out.
- Per-output delay enables aligning the earlier path to the later one, with a calibration wizard and saved per-device-pair presets.
- Recover from missed audio packets without allowing old audio to accumulate. Track drift and correct slowly. Start with manual offset; adaptive correction only after test evidence.
- Restore prior default output after explicit user changes, but do not overwrite a later user-selected default. A guide must explain how to restore sound manually after a crash.

## v1.0 — Polish after hardware validation
- System tray quick controls; make actual exit distinct from minimize.
- Dark/light/system appearance and keyboard-accessible controls.
- One-click saved device pair and sync profiles, optional launch at sign-in (off by default).
- Clear diagnostics export; installer/uninstaller and help link.
- Optional output test wizard, device-level volume safety reminders and persistent pair names.

## Future candidates (not commitments)
- Support more than two devices only after measuring hardware limits.
- App-specific routing (requires separate design and OS support).
- Accessibility shortcuts, crossfade and optional spectral visualization.
- LE Audio shared/broadcast modes only on confirmed compatible hardware/OS; this is separate from classic A2DP mirroring.
- Do not promise lossless codec control, zero latency, wireless surround, microphone/voice calls, native Auracast support, arbitrary Bluetooth pairing, or DRM capture. Exclusive streams and protected content may not be available to standard loopback capture.

## Nonfunctional goals (initial engineering targets, measure after build)
- Steady-state CPU below 10% total and working set below 150 MB on the target laptop; measure with UI and audio running.
- No unbounded queue growth; bounded PCM buffers and error counters.
- Start/stop responsive, no UI blocking; no device volume jumps or full-scale test tones.
- Aim for audible inter-device offset within 30 ms after manual calibration in managed mode on tested devices, not a universal guarantee. Log observed offset, drift and test method.
- 30-minute continuous playback without audible dropouts in at least one supported hardware pair, then 2-hour soak before release.
- No administrator privileges for core operation. No kernel driver or registry hacks.
