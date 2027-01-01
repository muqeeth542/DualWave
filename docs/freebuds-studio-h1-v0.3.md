# DualWave 0.3.0 · FreeBuds SE 2 and Studio H1

Dell Latitude 5480 · 1 January 2027 · 16:48–17:18 local time

**Partial playback test.** The monitor ran for 30 minutes. Both endpoints carried matching markers for approximately 17 minutes 56 seconds. B stopped returning packets around second 1,077 and the app later showed Idle and “Test completed.” The cause of the stop is unknown. Sharing remained stopped by request. The remaining A-only time is excluded from the comparison.

Tested the published standalone x64 DualWave.exe (SHA-256 `1A63583F841E8819AF0E55CB07CB25782AC10FD2D6CBFA1983C5C52E9E163AD5`). Windows default A was Headphones (HUAWEI FreeBuds SE 2). B was Speakers (2- realme TechLife Studio H1). Initial settings were Balanced, adaptive buffering on, 0 ms added delay and 48 kHz stereo. Only the EXE mirrored audio. An independent test sent faint once-per-second chirps over a low continuous noise floor to A and checked both Windows render streams in memory. No microphone or audio files were used.

## Results during sharing

- 1,076 matched markers spanning 1,075 seconds from first to last. No observer buffer overruns. One 22 ms stretch of exact silence on B at 16:30.39 relative to the first A marker. A had no corresponding gap. Startup silence excluded. This could be audible as a brief stutter. The detector checks the left channel for digital silence of at least 5 ms and cannot detect every skip or Bluetooth dropout.
- Across 71 app samples from seconds 15 through 1,065, mean CPU was 2.53% of machine capacity, with working set 125–136 MiB. Startup excluded.
- Signed B minus A times in milliseconds follow. The callback measure includes host scheduling and endpoint buffering. The driver measure uses the WASAPI packet timestamps. Their different reference points make absolute acoustic alignment uncertain.

| Windows timing measure | 5th percentile | Median | 95th percentile |
| --- | ---: | ---: | ---: |
| Loopback callback arrival | 132.27 | 133.03 | 141.93 |
| Driver timestamp | −66.81 | −66.40 | −57.45 |

Median callback offsets were 132.8 ms in the first minute and 132.8 ms in the minute before the gap. The next 25 markers had a median of 144.7 ms. The final marker was at 136.7 ms. Both timestamps showed a similar shift and partial recovery. There was no evidence of continuous drift before the gap. These data cannot isolate the cause of the interruption or measure what reaches the listener.

## Recommendation

Retain Balanced with adaptive buffering and 0 ms added delay as the baseline. Avoid applying either measured offset as a correction. If the Realme sounds late, Low Latency reduces requested render buffering by 20 ms and initial queue prefill by 10 ms. That also reduces protection against stalls. No Low Latency comparison was run on this pair. If the Huawei sounds late, small increases in B delay can help. Mirror mode cannot advance B ahead of capture or delay Windows playback on A.

Only test tooling changed. The observer now ends early and reports partial data after five seconds without B packets. Release build, 23 core checks and Windows checks passed. The new early-exit behavior was not exercised with live playback after sharing stopped.
