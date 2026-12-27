# Oathforge Performance 3.5 test results

## Field comparison

One earlier development run and two final runs used the same gameplay plugins, save snapshot and settings. Both Oathforge mods ran together. The earlier builds were development candidates for these same versions. The differences measure the pair on this setup, not an isolated upgrade from the last published version.

| Measurement | Earlier pair | Run 1 | Run 2 | Final mean |
| --- | ---: | ---: | ---: | ---: |
| Launch to confirmed menu | 104.37 s | 96.35 s | 96.39 s | 96.37 s |
| Menu to player control | 31.67 s | 32.33 s | 31.85 s | 32.09 s |
| Walking FPS | 127.03 | 128.04 | 128.54 | 128.29 |
| Walking 1% low | 28.18 | 28.98 | 29.26 | 29.12 |
| Fighting 18 enemies | 93.12 | 95.74 | 99.39 | 97.56 |
| Fighting Eikthyr | 112.32 | 112.60 | 112.27 | 112.43 |
| Walking and fighting FPS | 117.58 | 118.71 | 119.57 | 119.14 |

## Frame timing

The 60 second walk crossed eight area boundaries. The earlier candidate had 42 frames over 33.3 ms. The final runs had 34 and 32. Of the 66 slow frames, 64 fell within 1.5 seconds of a crossing. All three walks had six frames over 50 ms each. The worst frame on the final runs was 68.11 ms.

Each final run performed more than 2,400 vehicle scans and 73 order checks. No ownership changes or recovery errors were reported on those two runs. The recorder placed additional hooks during automatic capture and Performance returned to original behavior on affected operations. The recorder comparison measures the cost of that setup, not a gain from Performance alone.

## Method

These were isolated Windows solo sessions on Valheim 1.0.32 at 1920 × 1080 with the same camera, LOD, shadows, HDR, VSync, frame limit and queued frame setting. The field comparison kept LoadTimeProfiler installed and ValPerfMonitor absent. The 58 registrations include local test helpers. An external timer measured process start to a confirmed menu, including the test's intro handling. World entry starts at that menu. Walking includes every measured frame. The 1% low is 1,000 divided by the average duration in milliseconds of the slowest 1% of frames. Combined FPS divides frames by elapsed time across movement and both fights. Averages use unrounded values.

## Limits

With the final pair, a separate walk reached 83.58 FPS during automatic ValPerfMonitor recording and 126.62 FPS with that recorder idle. A small sample cannot isolate all background load or guarantee the same result elsewhere. More queued work may add input latency. Input latency was not measured.

All expected plugins loaded and the game returned to the menu. The test pack still logged two material errors during RAFT water mask registration on both builds. Multiplayer performance has not been verified. The strict error check therefore did not pass. No new warnings appeared in the matched comparison. An unchanged settings check does not prove identical pixels or exercise every gameplay interaction.

[Earlier published results](https://github.com/valoathbrothers/Oathforge-Performance/blob/b87d190b886e22f970c3314c9c1401a163477c38/BENCHMARKS.md)
