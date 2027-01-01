# User interface — DualWave

## Visual direction
A minimal modern Windows audio utility, with soft rounded panels, clear typography, and no heavy graphics or animation. Default window around 760 × 540 logical pixels, resizable and usable at high DPI. Use system theme by default and support dark/light manual override. Use Segoe UI, system icons, and 12–16 px corner radius as a visual guide. Use a small level meter, not an expensive animated spectrum.

| Token | Dark | Light |
|---|---|---|
| Background | #111827 | #F4F6FB |
| Cards | #1F2937 | #FFFFFF |
| Primary text | #F9FAFB | #111827 |
| Secondary text | #B9C4D4 | #475569 |
| Accent | #60A5FA | #1D4ED8 |
| Success | #34D399 | #047857 |
| Warning | #FBBF24 | #92400E |

Use text + icons for status, not color alone. Check contrast against actual foreground/background pair. Respect high contrast, reduced animation, keyboard tab order and screen reader labels.

## Dashboard (MVP)
```text
┌──────────────────────────────────────────────────────────────────┐
│ DualWave   🎧               [Dashboard] [Sync] [Settings] [ ? ] │
│ Share your laptop audio                                          │
│ Mode: [ Mirror (no driver) ▼ ]     [ Open Bluetooth settings ]  │
│                                                                  │
│ ┌──────────────────────────┐  ┌──────────────────────────────┐   │
│ │ A · PRIMARY / SOURCE     │  │ B · SECONDARY / MIRROR       │   │
│ │ [ Select audio output ▼ ]│  │ [ Select audio output ▼ ]    │   │
│ │ Windows default ✓         │  │ Available ✓                  │   │
│ │ ▂ ▄ ▆ ▃ ▂ Level           │  │ ▂ ▄ ▆ ▃ ▂ Level               │   │
│ │ Device volume  ━━━●━━ 60%│  │ App volume  ━━●━━━ 50%       │   │
│ │ [ Test A ]                │  │ [ Test B ] [ Mute ]          │   │
│ └──────────────────────────┘  └──────────────────────────────┘   │
│ [ Test both ]      [ START MIRROR ]      Status: Ready            │
│                                                                  │
│   Source: Windows system audio  →  A (direct) + B (mirrored)      │
│   [ Expand diagnostics ]                                         │
└──────────────────────────────────────────────────────────────────┘
```
The diagram updates on Start; source device A is *already* playing via Windows. The app must not play its copied signal back into A. Make the default/source mismatch obvious and disable Start until the user fixes it. Distinguish “available” and “playing”; test tone results require human confirmation.

### First launch flow
1. Explain how to pair both devices using Windows, then press Refresh. Do not pretend “pair” buttons directly manage all Bluetooth hardware.
2. Select primary/source and secondary.
3. Test A, test B, test both with short low-volume signals. Ask “Did you hear sound from both?” Capture results in a compatibility summary.
4. Start mirroring. Display a persistent sharing indicator and clear Stop.
5. Offer Sync only when useful; show warning if output is offline or A and B select the same endpoint.

### Sync panel
```text
Audio synchronization
Mode: Mirror                     Why is there lag? [i]
Secondary added delay:       0 ms ━━●━━━━━━━━━━ 500 ms
[ Play test clicks ] [ Reset ] [ Save profile ]
Buffer health: Good     Software delay estimate: 120 ms
A is played directly by Windows. Only B can be delayed here.
For delaying either listener, use optional managed mode.
```
In managed mode show separate A and B added-delay sliders and a “Which headphone sounds earlier?” calibration instruction. Slowly adjust the earlier path only. Do not claim “Perfectly synced” from a buffer estimate. Test clicks should be quiet, distinguishable nonmusical pulses.

### Settings
- Appearance: System / Light / Dark
- Audio: selected mode, buffer preset (Low latency / Balanced / Stable), sample format display
- Pair presets: save, rename, delete; review disconnected devices
- Startup and tray: opt-in; visible sharing state; explicit Stop/Exit
- Privacy: no recording; diagnostics export on request
- Troubleshooting: open Sound Settings, refresh devices, acknowledge hands-free audio limitation.

### States and interactions
- No endpoints: pairing instructions and Refresh.
- One endpoint: prompt for another; Start disabled.
- Identical endpoint: validation message rather than a silent failure.
- Error: friendly reason, raw error code in expandable details, Stop always available.
- Secondary disconnected: primary continues; show “B disconnected” with Retry.
- Source changed: stop and prompt; never mirror whichever unrelated endpoint became default.
- Tray: show current state, Start/Stop, quick secondary volume, Open and Exit.

## Implementation notes
WPF MVVM: `MainViewModel` exposes observable device list, selected IDs, current mode, state, commands, and settings. Engine events are marshaled to the UI dispatcher; level meters update at about 10–15 Hz. Keep the audio processing off the UI thread. Start/Stop are async commands with cancellation and disabled duplicate execution. Avoid heavy visual effects on older graphics hardware.
