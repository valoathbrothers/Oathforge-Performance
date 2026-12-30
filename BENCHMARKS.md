# Oathforge Performance benchmarks

## 3.7.1 changes compared with 3.7.0

**Walking was nearly unchanged.** The two 3.7.0 runs averaged 97.36 and 103.28 FPS. The two candidate runs averaged 97.68 and 104.27 FPS. Both builds crossed 100 FPS in one of the two runs. The difference between runs was larger than the change within either pair.

| Scene | 3.7.0 FPS | 3.7.1 candidate FPS | 1% low FPS, old → new | Frames over 50 ms, old → new |
| --- | ---: | ---: | ---: | ---: |
| Standing | 108.47 | 108.21 | 62.35 → 64.18 | 0 → 0 |
| Walking | 100.32 | 100.98 | 22.01 → 22.40 | 30 → 29 |
| 18 attacking enemies | 83.10 | 82.69 | 44.04 → 42.37 | 0 → 0 |
| Eikthyr | 89.50 | 96.85 | 43.19 → 53.46 | 1 → 0 |
| 18 mixed creatures | 78.02 | 82.18 | 44.59 → 51.38 | 0 → 0 |
| 54 mixed creatures | 56.12 | 57.35 | 31.56 → 33.95 | 0 → 1 |

In the mixed groups, creatures sensed targets normally. The separate attacking group used forced aggression. The boss fight improved in both pairs, but attacks, positions and particle timing varied. Two runs per build cannot establish a general FPS gain.

Walking p99 frame time moved from 28.69 to 27.87 ms. The worst walking frame moved from 104.49 to 103.28 ms. All 29 long walking frames on the candidate happened near zone crossings. One 54-creature run had a 64.54 ms frame.

### How we tested

Four solo runs used 61 plugins at 1080p, including Expand World Data, FarLands, WeatherOverhaul and Oathforge Dungeons. We kept Oathforge Startup Public 2.7, the starting world, settings and route fixed. We reversed the order in the second pair. Each FPS value divides the combined frame count by total elapsed time for that scene and build. Frame time statistics use pooled samples.

The candidate ran under a development version. Rebuilding the tested code reproduced the same DLL byte for byte before changing only the assembly and plugin version metadata to 3.7.1. The numbered build passed offline checks. These results come from the earlier gameplay sessions.

### Compatibility and limits

The log reported 20 active optimizations and nine skips on the candidate, compared with 17 active and 11 skips on 3.7.0. Registration does not measure how often an optimization runs. See the [roadmap](ROADMAP.md) for remaining conflicts.

All four runs recorded 36 warnings and two existing ValheimRAFT material errors involving `TransparentDepthMask`. Both builds restored their worker and queue settings. We found no reduction in graphics settings. We have not verified pixel equivalence, input latency, multiplayer or the exact custom world in [issue #1](https://github.com/valoathbrothers/Oathforge-Performance/issues/1).

The earlier tests below used a different mod list and route. Compare rows within each group.

## Earlier 3.7.0 tests with 58 plugins

| Builds | Walking FPS | 1% low | 18 enemies | Eikthyr |
| --- | ---: | ---: | ---: | ---: |
| Performance 3.5 and Startup 2.5 | 119.18 | 26.28 | 92.55 | 104.14 |
| Performance 3.7.0 and Startup 2.7 candidates | 119.30 | 27.10 | 93.72 | 105.77 |
| Same candidates with LoadTimeProfiler 1.3.10 | 120.79 | 27.03 | 96.48 | 104.34 |

**120–130 walking FPS remains a goal.** The matched result changed by only 0.12 FPS. The run with an extra profiler had different conditions and cannot establish that the target was met.

## Walking frame times

| Builds | Frames over 33 ms | Frames over 50 ms | Longest frame |
| --- | ---: | ---: | ---: |
| Previous pair | 47 | 10 | 77.50 ms |
| Candidate pair | 43 | 5 | 81.59 ms |
| Candidates with profiler | 42 | 5 | 74.63 ms |

The candidate had fewer long frames but a worse single hitch. More matched runs are needed to tell whether either change is repeatable. Graphics settings and queued frame count were the same. Input latency was not measured.

## Where the code saved time

| Isolated Mono benchmark | 3.5 median | 3.7.0 candidate median |
| --- | ---: | ---: |
| 1,900 seasonal lookups in a list of 3,000 | 6.325 ms | 2.989 ms |
| Three rail name lookups per row over 98,945 rows | 2.510 ms | 1.977 ms |

Nine interleaved trials measured each helper. The comparison passed 790 equivalence checks. A typical frame contains far fewer operations. These timings cannot predict a whole game FPS increase.

## Test conditions and limits

Each row represents one solo run at 1080p with 58 plugins, the same copied world and character, and fresh Oathforge history. We measured a 60 second walk across eight zone boundaries, a fight against 18 enemies and a fight with Eikthyr. ValPerfMonitor was absent. Only the last row included LoadTimeProfiler.

Both Oathforge mods changed together, so these measurements cannot isolate the effect of either one. The candidates ran under the previous version labels. The final numbered packages were rebuilt and checked offline. The earlier published results used a different set of mod versions and diagnostic settings.

All 58 plugins loaded and each run returned to the menu. Two existing material errors remained when Jotunn inspected the ValheimRAFT `TransparentDepthMask` material for `_MainTex`. The test found no new warning categories, but the error check remains open. Multiplayer and complete visual equivalence have not been verified.

[Previous 3.5 results](https://github.com/valoathbrothers/Oathforge-Performance/blob/4974373bd5ba32aceda1562a35c80e61d6a749df/BENCHMARKS.md) · [Review the code](REVIEW.md) · [Build instructions](BUILD.md)
