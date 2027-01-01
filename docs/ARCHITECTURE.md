# Technical architecture — DualWave

## 1. Core audio routing
Originally requested: same Windows laptop audio, two paired Bluetooth devices concurrently. Windows is responsible for Bluetooth connections, profiles and codec transmission; the app operates on Windows audio endpoints.

### M1: Mirror source A to B (driver-free)
```mermaid
flowchart LR
    Apps[Windows applications] --> Mixer[Windows shared-mode mixer]
    Mixer --> A[Endpoint A: primary Bluetooth audio]
    A --> Capture[WASAPI loopback on A]
    Capture --> Normalize[PCM conversion / frame distributor]
    Normalize --> QueueB[Bounded buffer + secondary gain/delay]
    QueueB --> RenderB[WASAPI render on B]
    RenderB --> B[Endpoint B: secondary Bluetooth audio]
```
- Select a distinct active source and destination by endpoint ID. A should be the endpoint playing desired audio (normally default Multimedia/Console; check it explicitly). B is not the capture source.
- Never render the captured mix back to A. If users play other apps directly to B, those sounds are outside the mirrored source. Warn about choosing a different default or changing per-app routing.
- Use WASAPI shared mode because loopback only works in shared mode, and ordinary Windows programs need to share the source. Standard loopback captures the endpoint mix, not arbitrary streams on other endpoints. Hardware offload, exclusive or protected playback may not be capturable.
- A's latency is not controlled by DualWave in this mode. B may lag because of additional capture, queue, render and wireless latency. The B-only manual delay cannot make a late B earlier. If B is already behind A, offer managed mode, not fake automatic synchronization.
- A volume controls the Windows output device and may affect other applications; it is not an independent software branch. B volume is applied to its own samples (or app session, explicitly differentiated). Don't promise primary volume changes never influence the captured stream; Windows/driver behavior must be tested.

### M2: Managed outputs (optional, after M1)
```mermaid
flowchart LR
    Apps[Windows apps] --> Virtual[Separate virtual render endpoint]
    Virtual --> Input[WASAPI loopback on virtual endpoint OR paired virtual capture endpoint]
    Input --> PCM[Normalized timestamped stereo PCM]
    PCM --> QA[Queue A + gain + delay]
    PCM --> QB[Queue B + gain + delay]
    QA --> RA[WASAPI render A]
    QB --> RB[WASAPI render B]
    RA --> A[Bluetooth A]
    RB --> B[Bluetooth B]
```
Use a separately installed, supported virtual cable (for example [VB-CABLE](https://vb-audio.com/Cable/), review license and supported OS). User explicitly installs the driver and chooses it as system/per-app output; the program selects one capture route, not both. For VB-CABLE, CABLE Input is the virtual playback endpoint and CABLE Output is the corresponding recording endpoint. Validate the physical endpoints are distinct from virtual input/render endpoints. The app can now delay whichever listener is earlier. Do not build a kernel-mode driver for v1, install third-party drivers silently, bundle drivers without permission, or force default-endpoint changes with undocumented APIs. Provide rollback instructions.

### Hardware feasibility gate
Two paired devices or two device names do not prove that two Classic Bluetooth stereo streams work on a given radio. Test both independently and concurrently at a low volume. Prefer A2DP stereo media output; HFP hands-free can switch to reduced-quality mono when a microphone/communications session is active. Don't open a microphone in this app. On Windows 11 Classic Bluetooth endpoints may be unified, so labels alone are not a reliable profile test. Older laptop radios/drivers can be restrictive. If each output works separately but concurrency fails, try current manufacturer-supported drivers and a different known-compatible pair, not random registry changes. A second adapter or a newer LE Audio capable system is a separate hardware experiment, not a promised fix.

## 2. Stack and responsibilities
- Target `net10.0-windows`, WPF x64, confirm OS support. Pin `NAudio.Core` and `NAudio.Wasapi` to stable compatible versions (baseline 3.4.0). Prefer 3.x `WasapiRecorderBuilder` and `WasapiPlayerBuilder`; verify precise signatures against pinned package docs and compile a console spike. Do not mix 2.x and 3.x sample APIs.
- DeviceCatalog: enumerate using MMDeviceEnumerator; record stable ID, name, state and default role. Observe endpoint changes via documented notifications. Keep Windows objects/COM resources on their appropriate threads and dispose after callbacks finish.
- CaptureAdapter: selected endpoint loopback only, copies samples out of callback-owned memory, exposes sequence/time metadata. No unlimited allocations, logging, disk writes or UI operations on the callback.
- AudioDistributor: one producer, each active managed output receives its own copy/reference with correct lifetime, not one shared consuming queue. In mirror mode there is just B. Normalize channels and sample types; set frame format once per stream and rebuild on format change.
- OutputPipeline: individual ring buffer, resampling/channel conversion to negotiated endpoint format, delay, software gain/mute with ramps, clipping prevention, shared-mode render. One slow sink must not stall the other.
- SyncController: initial buffer fill, sample/frame counts, queue occupancy statistics and software delay targets. Later adaptive drift correction.
- AudioEngine: state machine and lifecycle; serializes start/stop/device changes, cancellation, recovery. Test doubles for capture/render.
- SettingsStore: versioned JSON in local app data; atomic file replace, sensible defaults on corrupt JSON; no audio content.
- UI/Diagnostics: observe immutable snapshots. Display state and actionable failure reason rather than exposing callback implementation.

## 3. Format, timing and buffers
- Start with canonical 48 kHz stereo float32 PCM for processing, or preserve capture format in initial proof-of-concept; read actual mix format, validate channel count and bit depth, negotiate render formats. Resample once per branch as needed, not repeatedly; ensure frame alignment.
- Candidate balanced software queue target 100–200 ms, initial max 1 s including user-added delay. Tune per device. At 48 kHz stereo float32, 1 second = 384,000 bytes per queue, so two maximum queues ≈ 0.77 MB plus overhead. Use preallocated/pool buffers.
- If capture temporarily stops during silence, render silence without blocking. On underflow insert silence and increment counter; upon reconnection discard queued stale audio and re-prime. On overflow drop oldest whole frames with a short fade/re-prime; count the event. Bound delay + queued audio; avoid ever-increasing latency. Use 64-bit counters.
- Estimate inter-output timing from render-clock progress, buffer levels and timestamps. Device clocks drift; for managed mode adjust resampling slightly over time against queue-fill target, with bounded correction and instrumentation. Do not confuse NAudio's read pointer or queue time with actual acoustic arrival at the earbud. One can compare reported device positions using `IAudioClock` but Bluetooth receivers may buffer beyond what the host can observe.
- For manual calibration: use an original short click signal, compare the physical sound of A and B (e.g., place next to an external recorder or listen with one earbud each at safe volume). Add delay to earlier output. Repeat after profile/codec changes. Use gain ramps, keep starting test level low, never output full-scale impulses. Video lip-sync may worsen when audio is delayed.

## 4. State and error handling
`Idle → Starting → Running → Stopping → Idle`; Running → Degraded or Faulted on errors. Degraded may attempt controlled recovery of B; source invalidation stops capture and requests a new confirmed configuration. Do not auto-select random replacements.
- Validate endpoints distinct & active, capture source correct, buffer sizes valid. Open B muted; establish queue, fade to requested gain after valid frames.
- Stop: cancel, stop capture, stop render, unregister callbacks, release buffers/COM resources; idempotent, bounded and race-safe. In managed mode document any changed Windows routing and restore only if still appropriate. No app crash should silently keep capturing.
- Source default changed, audio service stopped, adapter turned off, headphones disconnected, microphone activates HFP, sleep/hibernate/resume: refresh and update state, show corrective instructions, do not replay stale samples. Rebuild streams on device format/invalidated changes.
- User starts two instances: single-instance UI or explicit restriction to avoid duplicate mirroring.
- Privacy: no microphone by default, no audio files, sockets, cloud accounts, DRM bypass. Audio capture only after user explicitly starts. Log metadata/errors and bounded metrics only.

## 5. Implementation pseudocode (not compilable)
```
start(config):
    validate selected IDs and source mode
    create one bounded output pipeline for every managed destination
    open endpoint-specific shared-mode players at low gain
    subscribe to device notifications
    start selected capture stream
    on captured packet:
        copy/convert frames to owned memory
        for each active destination:
            enqueue frames in that destination's independent bounded queue
    each render callback:
        read at most requested frames
        fill remaining with zeros
        apply delay, resample and ramp gain as configured
    prime buffers, mark running, fade in

stop():
    prevent further capture enqueues
    cancel and drain callback activity, stop/release players and capture
    clear queues and subscriptions
    mark idle
```

## References (primary technical documentation)
- [WASAPI loopback](https://learn.microsoft.com/en-us/windows/win32/coreaudio/loopback-recording)
- [WASAPI API overview](https://learn.microsoft.com/en-us/windows/win32/coreaudio/wasapi)
- [MMDevice API](https://learn.microsoft.com/en-us/windows/win32/coreaudio/mmdevice-api)
- [Endpoint notifications](https://learn.microsoft.com/en-us/windows/win32/api/mmdeviceapi/nn-mmdeviceapi-immnotificationclient)
- [IAudioClock position](https://learn.microsoft.com/en-us/windows/win32/api/audioclient/nf-audioclient-iaudioclock-getposition)
- [Bluetooth Classic profiles](https://learn.microsoft.com/windows-hardware/drivers/bluetooth/bluetooth-classic-audio)
- [NAudio 3.4.0](https://www.nuget.org/packages/NAudio/3.4.0) / [NAudio docs](https://github.com/naudio/NAudio/tree/main/Docs) (main branch may differ from pinned version)
- [VB-CABLE vendor](https://vb-audio.com/Cable/) (optional)
