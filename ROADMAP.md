# Oathforge Performance 4.0 roadmap

**Improve Valheim itself first.** We want players to see a substantial FPS gain and fewer stutters whether they run only BepInEx and Oathforge Performance or a large modpack. Our heavy pack target is a repeatable **100+ FPS**. These are development goals. The [3.7.1 results](BENCHMARKS.md) show where we are today.

## First priority · Performance without optional mods

We’ll start where Valheim spends time loading objects and rooms, processing terrain, moving characters and handling collisions. We’ll look for calculations we can safely do once and temporary memory we can reuse. An improvement to a shared game function should remain useful when a player removes the mod that helped us discover it.

We’ll compare Valheim with BepInEx alone against the same setup with Performance enabled, then repeat the comparison in light, medium and heavy packs. That will tell us how much of the gain comes from the game itself and how much depends on particular mods.

## Second priority · Learn from new and updated mods

Version 3.7.1 already notices changes to installed mods and checks whether individual optimizations can run. For 4.0 we want it to learn which **tested techniques** help in a particular setup and recognize those opportunities in unfamiliar mods.

**Recognize the work.** For example, two unrelated mods might repeatedly request the same collision data. If both use a game function we already optimize, they could benefit without a custom integration. If one changes the results or keeps the temporary data, the same shortcut could be unsafe.

**Reuse what works.** We plan to keep a small, resettable record in each profile of which optimizations ran, helped or caused trouble. After a mod is added, updated or removed, Oathforge would recheck the affected behavior and conflicts before reusing a technique. It would keep independent improvements running. If a technique consistently makes similar scenes slower, Oathforge should stop using it and remember why.

**Know when to stop.** A familiar name, asset or code pattern alone cannot establish safety. If the checks fail, Oathforge should keep the original behavior and explain the skip. We’ll use a focused test environment for genuinely new behavior. The goal is to avoid rebuilding a test pack for every familiar case. Oathforge would choose from reviewed optimizations shipped with the mod. It would leave other mods’ files untouched.

## Where we’re investigating now

[Issue #1](https://github.com/valoathbrothers/Oathforge-Performance/issues/1) raised three concerns about custom biomes, the CPU cost of FarLands and WeatherOverhaul, and optimizations that switch off around other mods. Our tests include the three named mods. We do not have the exact creature list, biome settings or compatibility log from the report.

### Travel between zones

All 29 walking frames that exceeded 50 ms in the two candidate runs occurred near zone crossings. We’re tracing the work Valheim does when it activates objects and rooms. We’ll check both sides of a crossing for delayed objects, missing rooms and new frame spikes.

### Creature crowds

Our first experiment moved a small targeting calculation to another thread. Preparing and dispatching the work cost more than the calculation saved. Creature decisions, movement and attacks still run on their original paths.

Next we’re measuring movement, collision handling and physics separately in mixed groups of 18 and 54, alongside forced attacks and a boss fight. Any future parallel work must preserve target selection, timing and combat outcomes.

### FarLands and WeatherOverhaul

Version 3.7.1 gives eligible clients a different worker count for existing Unity jobs. We’re investigating the cost of scenery updates, lighting queries and weather effects under the same graphics settings. A faster frame only counts if it keeps the same detail.

### Compatibility after updates

In our tests, eight of nine skipped optimizations overlapped with Valheim Community Patch. One of those also overlapped with Expand World Data. The remaining check found changed code in OdinHorse. These results describe our test pack. Another installation may produce a different list.

We’ll review the affected methods individually. If we cannot show that an optimization preserves the other mod’s behavior, it will stay disabled with a reason in the log. We won’t force a patch over a competing one.

## How we’ll judge progress

Compare each setup with Performance off, with 3.7.1 and with the 4.0 candidate. Repeat the same scenes in both test orders. Report average FPS, 1% lows, frames over 50 ms and the worst frame. Include the CPU and memory cost of learning, and check whether a previously unseen mod benefits before we add any custom support for it.

A gain only counts if it preserves draw distance, lighting, foliage, weather, effects, combat behavior and responsiveness. Check for missing or late objects, new errors and input delay. Verify that disabling a setting restores the original behavior. Test multiplayer separately before making multiplayer claims.

[3.7.1 test results](BENCHMARKS.md) · [How the checks work](REVIEW.md) · [Back to the project](README.md)
