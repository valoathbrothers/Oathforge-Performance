# Oathforge Performance 4.0 roadmap

**Our target is a repeatable 100+ FPS in the heavy test pack with fewer long frames.** Version 3.7.1 is a compatibility update. The work below is still in progress.

[Issue #1](https://github.com/valoathbrothers/Oathforge-Performance/issues/1) raised three concerns about custom biomes, the CPU cost of FarLands and WeatherOverhaul, and optimizations that switch off around other mods. Our tests include the three named mods. We do not have the exact creature list, biome settings or compatibility log from the report.

## Travel between zones

All 29 walking frames that exceeded 50 ms in the two candidate runs occurred near zone crossings. We’re tracing the work Valheim does when it activates objects and rooms. We’ll check both sides of a crossing for delayed objects, missing rooms and new frame spikes.

## Creature crowds

Our first experiment moved a small targeting calculation to another thread. Preparing and dispatching the work cost more than the calculation saved. Creature decisions, movement and attacks still run on their original paths.

Next we’re measuring movement, collision handling and physics separately in mixed groups of 18 and 54, alongside forced attacks and a boss fight. Any future parallel work must preserve target selection, timing and combat outcomes.

## FarLands and WeatherOverhaul

Version 3.7.1 gives eligible clients a different worker count for existing Unity jobs. We’re investigating the cost of scenery updates, lighting queries and weather effects under the same graphics settings. A faster frame only counts if it keeps the same detail.

## Compatibility after updates

In our tests, eight of nine skipped optimizations overlapped with Valheim Community Patch. One of those also overlapped with Expand World Data. The remaining check found changed code in OdinHorse. These results describe our test pack. Another installation may produce a different list.

We’ll review the affected methods individually. If we cannot show that an optimization preserves the other mod’s behavior, it will stay disabled with a reason in the log. We won’t force a patch over a competing one.

## How we’ll judge progress

Repeat the same scenes in both test orders with the same mods and settings. Compare average FPS, 1% lows, frames over 50 ms and the worst frame. Check plugin logs, worker restoration and visual settings after each run. Verify multiplayer separately before making multiplayer claims.

[3.7.1 test results](BENCHMARKS.md) · [How the checks work](REVIEW.md) · [Back to the project](README.md)
