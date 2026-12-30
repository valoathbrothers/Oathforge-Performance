# Oathforge Performance 3.7.1 code review

The [package](manifest.json) contains one client plugin, `OathforgePerformance.dll`. BepInEx registers `oathforge.performance` version 3.7.1. The [build instructions](BUILD.md) include the expected DLL hash and offline checks.

## Updates in 3.7.1

[CompatibilityReport](src/CompatibilityReport.cs) summarizes successful and skipped registrations. A recognized owner can explain a skip. Recognizing a name alone never grants permission to change a method.

[ContactRoute40](src/ContactRoute40.cs) checks the specific ValheimRAFT and Valheim Community Patch collision hooks before reusing exact sized contact arrays. The route preserves the contact count and order. Disable `ContactBuffer` to opt out.

[SetterProof](src/SetterProof.cs) reviews the prefab index callbacks used alongside [TraderScan](src/TraderScan.cs). Only a repeated negative result in the same eligible scan can avoid another trader check. The game's prefab read, migration and index updates still run.

[SeasonalRoute](src/SeasonalRoute.cs) and [SeasonalNames](src/SeasonalNames.cs) reuse the split names for an unchanged setting. They retain no list owned by Seasonality. Color and rendering operations still run. Disable `SeasonalNames` to opt out.

[Scenery40](src/Scenery40.cs) selects a different count for existing Unity jobs under the conditions below. AI still runs on its original thread.

## Earlier updates in 3.7.0

[OrderedRemoval](src/OrderedRemoval.cs) compares four neighboring slots per iteration, then handles the remaining entries individually. It tests reference identity and returns the first match. The original ordered removal still runs. Disable `SeasonalRemoval` to compare behavior.

[RailHashes](src/RailHashes.cs) separates uncommon string conversion from the repeated checks for three rail names. Existing scan boundaries, thread ownership, fallback logic and order remain in place. Disable `RailScanHashes` to compare behavior.

Version 3.7.0 kept the previous queue depth, worker eligibility and graphics controls.

## Retained from 3.5

[ViewScan](src/ViewScan.cs) recognizes a reviewed pair of vehicle and watcher callbacks. It combines repeated view traversal in closed solo play, checks live objects and falls back on stale views, pending recovery or competing ownership. Set `VehicleScan = false` to opt out. [RaftReview](src/RaftReview.cs) checks the loaded assembly pair.

[Recovery](adaptive/Recovery.cs), [RecoveryBook](adaptive/RecoveryBook.cs) and [Notice](adaptive/Notice.cs) implement local checks, state tracking and restart guidance. They do not install new code.

## Updates and local data

The adaptive checks store a small compatibility record in `BepInEx/cache/Oathforge-Performance.state`. Set `Enabled = false` in the `[Adaptive]` section of `oathforge.performance.cfg` to bypass adaptive recovery. The game and other plugins remain responsible for their own files. Oathforge applies changes in memory and does not replace other plugin DLLs.

A compatible update may use the normal path until the next launch. Unrecognized code may require a future release.

## What changes at runtime

- [FrameQueue](src/FrameQueue.cs) and [FrameLease](src/FrameLease.cs) manage the optional change from two queued frames to three. A fresh installation enables `AllowExtraQueuedFrame`. A saved `false` remains off. Eligibility includes the tested game and Unity builds, a focused closed solo session on Windows, Direct3D 11, at least 144 Hz, VSync count one and an application target of -1. A competing queue change can end ownership.
- More queued work can improve throughput and add input latency. The plugin does not generate frames. The [benchmarks](BENCHMARKS.md) measure rendering throughput. Mouse-to-display latency was not measured.
- [PackGuard](src/PackGuard.cs), [LegacyGuard](src/LegacyGuard.cs) and [ShortcutChecks](src/ShortcutChecks.cs) check supported code and other patches. [EpicProof](src/EpicProof.cs) checks the Epic Loot path, including the expected caller. Review [PackWork](src/PackWork.cs) for fallback behavior.
- [ShipScratch](src/ShipScratch.cs) reuses cleared physics query buffers on the same thread for supported ValheimRAFT calls. [TraderScan](src/TraderScan.cs) limits lookup reuse to a synchronous pass. Original trading logic still sets balances and dates.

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
- `SceneryWorkers` defaults on. With seven default workers and Direct3D 11, active FarLands 1.8.3 and WeatherOverhaul 1.5.4 can select six workers on an eligible solo client. The automatic fallback uses the existing worker plan.
- `SoloReserve` takes priority and defaults off. It selects an experimental three-worker option on the supported seven-worker setup.

The plugin attempts to release these settings on focus loss, leaving the eligible session, disabling the component or quitting. It checks for conflicting changes before resetting them. Set `SoloWorkers` and `SoloForeground` to `false` with the game closed to opt out. Restart the game after changing settings.

## Files and data

BepInEx loads `BepInEx/plugins/OathforgePerformance.dll` and reads or generates `BepInEx/config/oathforge.performance.cfg`. On a fresh profile BepInEx creates defaults. Existing configurations are left to the loader, so package installation does not ship a replacement settings file. Diagnostics use the BepInEx log. The plugin keeps reusable buffers in memory and does not build a persistent asset cache. It does not replace game or mod DLLs on disk, download executable code or implement a save-file writer. Ordinary gameplay still saves through Valheim.

## Scope of verification

The offline checks cover matching and changed code, ownership conflicts, queue restoration and selected mod integrations. They cannot establish compatibility with every future update. See [gameplay results and limitations](BENCHMARKS.md) before drawing conclusions about other hardware or multiplayer.
