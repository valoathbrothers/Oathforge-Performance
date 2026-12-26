# Oathforge Performance 2.0 review guide

Package `2.0.0` contains one client plugin, `OathforgePerformance.dll`. Its BepInEx identity is `oathforge.performance` and internal version is `0.1.9`. See the [manifest](manifest.json) and [reproduction steps](BUILD.md).

## Changes since 1.0

| Feature | Scope | What remains live |
| --- | --- | --- |
| [Ship query buffers](src/ShipScratch.cs) | ValheimRAFT 5.1.4, reviewed vehicle module and physics methods | Every layer lookup, cast, hit and component query. Each active cast has a separate result array. A cleared array can be reused on the same thread after a normal return. |
| [Daily trader checks](src/TraderScan.cs) | Traders Extended 2.0.6 on a supported closed solo session | Every network record, alias resolution and prefab lookup. Only a non-trader identity can be reused, within one synchronous pass. A different object, alias change or possible interaction invalidates reuse. Original logic sets balances and dates. |
| [Epic Loot](src/Plugin.cs) | Reviewed 0.16.4 helper in addition to the existing path | Version, module and hook checks precede the animation event shortcut. |
| [Optional frame queue](src/FrameQueue.cs) | Closed solo, tested Windows game and Unity modules, D3D11, at least 144 Hz, VSync 1, no application cap | Resolution and all quality controls remain unchanged. [FrameLease](src/FrameLease.cs) only manages the transition from two queued frames to three. It relinquishes ownership on a conflicting change and restores the prior value when eligible. |

**Input latency**

`AllowExtraQueuedFrame` defaults to false. On the tester's 240 Hz display the optional mode improved throughput. GPU fence observations took roughly 5.6 ms longer. That is a reason to expect potentially slower input response. There was no physical display or mouse-to-screen measurement. This feature adjusts how much work can be in progress. It does not invent, duplicate or skip frames.

The code checks method and assembly identity and declines unknown inputs. The checks cannot predict every runtime modification or future build. Switching off a feature takes effect at next game launch.

## Where to look

| Area | Source | Behavior to review |
| --- | --- | --- |
| Entry point and cleanup | [Plugin](src/Plugin.cs) | Registers `oathforge.performance`, checks the loader and applies Harmony patches in memory. Logs individual activations and skips. Removes its own patches on destruction. |
| Scene loading | [SceneWork](src/SceneWork.cs), [Wave](src/Wave.cs), [ObjectReads](src/ObjectReads.cs) | Reuses temporary lists and live object lookups. A burst of distant creations can span frames in closed solo play. Object appearance timing can change. |
| Dungeon rooms | [RoomReturn](src/RoomReturn.cs) | May hold inactive room structures for up to 12 seconds in solo play. Checks eligibility, variants and limits. Fresh gameplay objects are created separately. |
| Terrain | [TerrainWait](src/TerrainWait.cs), [PendingTerrain](src/PendingTerrain.cs), [Streaming](src/Streaming.cs), [ZonePaths](src/ZonePaths.cs) | Can advance a job the main thread is already waiting for, leaving the first job alone. Checks regular grids and pending rebuilds before skipping work. |
| Surface and collision data | [SurfaceBasis](src/SurfaceBasis.cs), [TileData](src/TileData.cs), [CollisionUpload](src/CollisionUpload.cs) | Checks inputs for reuse of terrain attributes. The plugin leaves graphics quality controls alone. |
| Navigation and physics | [EdgeLinks](src/EdgeLinks.cs), [ContactBuffer](src/ContactBuffer.cs) | Checks matching navigation points and reuses thread-local arrays for eligible contact counts from 1 to 16. The contact loop still processes the results. |
| Equipment and vehicles | [EquipmentLists](src/EquipmentLists.cs), [ViewScan](src/ViewScan.cs) | Reuses equipment lists and checks traversal order. The `ClientEquipment` option also allows local equipment buffers when hosting or joining. |
| Optional mod hooks | [PackWork](src/PackWork.cs), [OrderedRemoval](src/OrderedRemoval.cs), [SummonInput](src/SummonInput.cs) | Targets specific builds of equipment, Warfare, OdinHorse, Epic Loot, Seasonality and MagicPlugin routines. The summon shortcut can revert to the original checks. |
| Shortcut handling | [InputNames](src/InputNames.cs), [ShortcutChecks](src/ShortcutChecks.cs) | Reuses key names and checks the exact boat and cart input code before deferring unused reads. |

A matching plugin name alone does not establish compatibility. Depending on the target, checks include module IDs, versions, existing patches and the instruction sequence. Incompatible methods can remain unmodified while other optimizations run. The plugin is inactive in batch mode or with `valheimmods.ValPerfPatcher` present.

## Solo scheduling

[SoloWorkers.cs](src/SoloWorkers.cs) checks for a focused Windows client running Unity 6000.0 on eight logical processors, a local player and a closed local server. An explicit `-job-worker-count` option prevents this feature from activating.

- `SoloWorkers` defaults on. It can request four Unity workers when the current count is the supported default.
- `SoloForeground` defaults on. The Windows calls `GetCurrentThread` and `GetThreadPriority` inspect the calling thread. The plugin can temporarily raise that thread from normal to above normal priority.
- `SoloReserve` defaults off. It selects an experimental three-worker option on the supported seven-worker setup.

The plugin attempts to release these settings on focus loss, leaving the eligible session, disabling the component or quitting. It checks for conflicting changes before resetting them. Set `SoloWorkers` and `SoloForeground` to `false` with the game closed to opt out. Restart the game after changing settings.

## Files and data

BepInEx loads `BepInEx/plugins/OathforgePerformance.dll` and reads or generates `BepInEx/config/oathforge.performance.cfg`. On a fresh profile BepInEx creates defaults. Existing configurations are left to the loader, so package installation does not ship a replacement settings file. Diagnostics use the BepInEx log. The plugin keeps reusable buffers in memory and does not build a persistent asset cache. It does not replace game or mod DLLs on disk, download executable code or implement a save-file writer. Ordinary gameplay still saves through Valheim.


## Verification and limits

See the [benchmark report](https://github.com/valoathbrothers/Oathforge-Performance/blob/main/BENCHMARKS.md) for separate default and optional results.

The local review used copies of the Oathforge Tester profile. The loader, content inventory, walk, group fight, boss effects, transient trader records, queue restoration and baseline warnings are separate checks. An unchanged item list does not check every recipe, animation or mod interaction. A fight with a boss that stays at range does not verify melee damage or loot. The test character, temporary fixtures, controller and measurement tools belong to the lab. None are part of the package.

The DLL contains no private Startup code, dependency binaries, asset cache or test harness. These test results apply to one Windows machine in closed solo play. Multiplayer behavior, other GPUs, input latency and unchanged behavior of future game and mod releases are not guaranteed.
