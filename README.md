<p align="center">
  <img src="icon.png" width="128" height="128" alt="A silver raven above a mountain ridge">
</p>

<h1 align="center">Oathforge Performance 3.7.1</h1>

<p align="center">
  <strong>Keep the shadows, storms and sparks.</strong><br><br>
  Valheim · Windows client · BepInEx 5 · Experimental<br><br>
  <a href="ROADMAP.md">4.0 roadmap</a> ·
  <a href="BENCHMARKS.md">Benchmarks</a> ·
  <a href="BUILD.md">Build from source</a> ·
  <a href="REVIEW.md">Code review</a> ·
  <a href="CHANGELOG.md">Changelog</a> ·
  <a href="THUNDERSTORE.md">Package guide</a>
</p>

Oathforge Performance looks for work Valheim and its mods repeat while you travel, build and fight. It leaves your draw distance, textures, shadows, weather and effects at the settings you chose.

## What changed in 3.7.1

**See which optimizations are working.** Look for `Performance setup` in your BepInEx log. It counts the optimizations that started. The `Skipped` lines explain when another mod already handles the same work or a method has changed. Each check applies to one optimization, so the others can still run.

**Less repeated work in busy worlds.** On supported versions of ValheimRAFT and Valheim Community Patch, Oathforge can reuse temporary storage for collision contacts while processing every contact in order. It can also reuse an unchanged tree setting in Seasonality and avoid repeating checks on objects already ruled out during a daily trader scan.

**A different CPU setting for two scenery mods.** On eligible Windows solo clients with eight logical processors, Direct3D 11, FarLands 1.8.3 and WeatherOverhaul 1.5.4, Oathforge can use six of the seven available Unity job workers. This setting affects existing engine jobs. Creature AI, combat timing and rendering stay under their usual control.

## What we measured

Across two pairs of solo runs with 61 plugins, walking averaged **100.32 FPS on 3.7.0 and 100.98 FPS with the 3.7.1 changes**. That difference is too small to promise a speedup. Results improved in the boss fight and mixed groups, while a group of 18 attacking enemies ran slightly slower.

We still saw stutters at zone boundaries and two existing ValheimRAFT material errors on both builds. Multiplayer remains unverified. [See the full comparison](BENCHMARKS.md).

## What we’re working on for 4.0

**Smoother travel.** We’re measuring the pauses when Valheim loads objects and dungeon rooms as you cross into a new zone. The goal is to shorten those frames while keeping every object and effect visible.

**Larger battles.** We’re investigating movement, physics and creature updates in crowded biomes created with Expand World Data. In the first experiment, sending part of the targeting calculation to a worker took longer than doing it on the main thread. We left the existing AI in place.

**Lower CPU use with FarLands and WeatherOverhaul.** We’re looking for repeated work we can remove without reducing foliage, lighting or weather detail. We also want more optimizations to work safely alongside other mods after they update.

Our 4.0 target is **a consistent 100+ FPS in the heavy test pack** with fewer long frames. A 54-creature fight still averaged 57.35 FPS in testing. [Follow the 4.0 roadmap](ROADMAP.md).

## Installation

Install **Oathforge Performance** in your Valheim profile through Thunderstore. For manual installation, place one copy of `OathforgePerformance.dll` in `BepInEx/plugins` with BepInExPack for Valheim installed. Remove any older manual copy first.

This mod runs independently. A dedicated server does not need it. Avoid running it alongside ValPerfPatcher.

## Settings

After the first launch, close Valheim and open `BepInEx/config/oathforge.performance.cfg`. Restart after making changes.

**Worker count.** Set `SceneryWorkers = false` to return to the earlier automatic plan. An explicit worker count or `SoloReserve = true` takes priority. Settings for optional mods appear only when applicable.

**Input response.** On eligible high refresh solo clients, an extra queued frame can increase input delay. Set `AllowExtraQueuedFrame = false` to opt out. VSync and your frame limit stay unchanged.

**After an update.** If the mod recommends a restart, close Valheim and launch it again. Unrecognized updates can leave one optimization disabled until we review the new code. To uninstall, disable the package and restart.

## Updates and local data

The adaptive checks store a small compatibility record in `BepInEx/cache/Oathforge-Performance.state`. Set `Enabled = false` in the `[Adaptive]` section of `oathforge.performance.cfg` to bypass adaptive recovery. The game and other plugins remain responsible for their own files. Oathforge applies changes in memory and does not replace other plugin DLLs.

A compatible update may use the normal path until the next launch. Unrecognized code may require a future release. See the [implementation notes](REVIEW.md) for checks and fallbacks.

## Reporting a problem

[Open an issue](https://github.com/valoathbrothers/Oathforge-Performance/issues) with the game version, versions of affected mods, steps to reproduce and the relevant Oathforge lines from the BepInEx log. Remove names, private paths and server details before posting. Please do not attach a save.

Free, unofficial Valheim mod for Windows. Developed with AI assistance.
