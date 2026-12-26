# Oathforge Performance 2.0 benchmarks

[Overview](README.md) · [Per-run data](benchmarks-2.0.json) · [Reproduce the DLL](BUILD.md)

**What changed on the same route?** The 2.0 defaults averaged 0.60 FPS above 1.0, a small change across two runs per setting. Turning on `AllowExtraQueuedFrame` averaged 12.43 FPS above 1.0. It also improved the walking 1% low by 4.85 FPS. The longest walking frame increased from 32.17 ms to 40.54 ms.

## Test conditions

- Valheim 1.0.32 on Windows, Unity 6000.0.85f2, BepInEx 5.4.23.6, Oathforge Startup Public 1.0 and 55 loaded plugins including test tools. All six comparison runs loaded every entry, with no loader or engine errors. The same 30 warnings remained. Individual optimizations could still skip incompatible methods.
- Core i7-9700K, GeForce RTX 4070 Ti, Direct3D 11, 1920 × 1080 at approximately 240 Hz, VSync 1 and no application cap. Deferred shading, HDR, high shadows at 150 metres, four cascades and LOD bias 5 were unchanged.
- Closed local solo play. Each session used a separate copy of the same profile, world and character. Each scored walk started in the Black Forest in deep forest mist with the same initial facing. Walking lasted 60 seconds in focus. Warm-up, standing, combat and monitoring experiments were excluded from the walking score.
- Release 1.0 used plugin 0.1.8. Both 2.0 settings used the same 0.1.9 DLL. The optional trials enabled one extra queued frame. The [data file](benchmarks-2.0.json) includes the exact build hashes.
- Each run's FPS is its frame count divided by real elapsed time. We averaged the individual rates within each setting. The 1% low is the reciprocal of the mean duration of the slowest 1% of frames, rounding the frame count up. A higher 1% low is better. P99 is the 99th percentile frame duration. Shorter times are better.

## Walking

| Setting | Mean FPS | Mean 1% low | Worst frame across both walks |
| --- | ---: | ---: | ---: |
| 1.0 | 110.39 | 58.62 | 32.17 ms |
| 2.0 default | 110.99 | 59.41 | 32.95 ms |
| 2.0 extra frame | 122.82 | 63.47 | 40.54 ms |

### Individual trials

| Setting | Trial | FPS | 1% low | P99 ms | Longest ms | Frames over 33.33 ms |
| --- | --- | ---: | ---: | ---: | ---: | ---: |
| 1.0 | P001 | 110.48 | 60.22 | 14.70 | 32.17 | 0 |
| 1.0 | P004 | 110.31 | 57.02 | 14.87 | 28.66 | 0 |
| 2.0 default | P037 | 111.57 | 60.97 | 14.57 | 32.95 | 0 |
| 2.0 default | P039 | 110.42 | 57.85 | 14.85 | 29.51 | 0 |
| 2.0 extra frame | P035 | 123.61 | 62.24 | 14.33 | 40.54 | 1 |
| 2.0 extra frame | P036 | 122.03 | 64.70 | 14.19 | 30.99 | 0 |

The optional setting changed how much work could be queued in advance. Neither the default nor optional comparison shows that ship or trader changes caused the walking gain. The extra frame is inactive at the menu. The mean time to the menu was 97.23 seconds on 1.0, 97.23 with the 2.0 defaults and 97.97 with the option enabled.

## Combat and frame times

Each group fight lasted 18 seconds against 18 mixed enemies. The Eikthyr encounter lasted 24 seconds. For each encounter we have one 1.0 run and two runs per 2.0 setting. Enemy position, attacks and effect timing can vary. Treat these comparisons as indicative. The boss could stay outside melee range, so this test does not establish damage or loot behavior.

| Encounter | Setting | Average FPS | 1% low | Longest frame, ms |
| --- | --- | ---: | ---: | ---: |
| Group | 1.0 | 91.70 | 39.98 | 51.24 |
| Group | 2.0 default | 91.01 | 39.80 | 51.09 |
| Group | 2.0 extra frame | 107.34 | 45.68 | 53.08 |
| Eikthyr | 1.0 | 111.78 | 43.73 | 75.57 |
| Eikthyr | 2.0 default | 119.01 | 58.40 | 34.33 |
| Eikthyr | 2.0 extra frame | 141.54 | 64.88 | 32.94 |

## Input response and exploration

In a separate timing experiment, the mean interval from a CPU marker to the first observed GPU completion rose from **19.91 ms to 25.53 ms**. This potential responsiveness cost is why the extra frame defaults to off. The 5.62 ms difference is a GPU completion observation. We did not measure end-to-end input latency.

An additional 2.0 walk using the extra frame covered 590 metres through 12 zones. It averaged 152.36 FPS over 155.775 seconds. Thirteen frames exceeded 33.33 ms, with a maximum of 61.83 ms. Near zone boundaries the 1% low fell to 29.83 FPS. This separate trail had no 1.0 control. It cannot establish a speedup or prove that terrain was newly generated.

## Compatibility and limits

The clean install generated settings. Both 2.0 configurations kept the 29 previous settings during upgrades and added three new options on this profile. The new ship and trader paths have [separate checks](BUILD.md#optional-integration-checks). Graphics settings stayed unchanged, though the tests cannot establish pixel equality across all scenes. These results cover one computer and one mod list. Multiplayer, other hardware and future plugin versions require separate testing.

The [original 1.0 chart](frame-times.svg) compared the mod with a run without Performance on a different test setup. Its values are excluded from the 1.0 versus 2.0 measurements here.
