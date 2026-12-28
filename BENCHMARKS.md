# Oathforge Performance 3.7 test results

## Walking and combat

| Builds | Walking FPS | 1% low | 18 enemies | Eikthyr |
| --- | ---: | ---: | ---: | ---: |
| Performance 3.5 and Startup 2.5 | 119.18 | 26.28 | 92.55 | 104.14 |
| Performance 3.7 and Startup 2.7 candidates | 119.30 | 27.10 | 93.72 | 105.77 |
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

| Isolated Mono benchmark | 3.5 median | 3.7 candidate median |
| --- | ---: | ---: |
| 1,900 seasonal lookups in a list of 3,000 | 6.325 ms | 2.989 ms |
| Three rail name lookups per row over 98,945 rows | 2.510 ms | 1.977 ms |

Nine interleaved trials measured each helper. The comparison passed 790 equivalence checks. A typical frame contains far fewer operations. These timings cannot predict a whole game FPS increase.

## Test conditions and limits

Each row represents one solo run at 1080p with 58 plugins, the same copied world and character, and fresh Oathforge history. We measured a 60 second walk across eight zone boundaries, a fight against 18 enemies and a fight with Eikthyr. ValPerfMonitor was absent. Only the last row included LoadTimeProfiler.

Both Oathforge mods changed together, so these measurements cannot isolate the effect of either one. The candidates ran under the previous version labels. The final numbered packages were rebuilt and checked offline. The earlier published results used a different set of mod versions and diagnostic settings.

All 58 plugins loaded and each run returned to the menu. Two existing material errors remained when Jotunn inspected the ValheimRAFT `TransparentDepthMask` material for `_MainTex`. The test found no new warning categories, but the error check remains open. Multiplayer and complete visual equivalence have not been verified.

[Previous 3.5 results](https://github.com/valoathbrothers/Oathforge-Performance/blob/4974373bd5ba32aceda1562a35c80e61d6a749df/BENCHMARKS.md) · [Review the code](REVIEW.md) · [Build instructions](BUILD.md)
