# Oathforge Performance 1.0 review guide

Start with the [manifest](manifest.json) and the [DLL verification steps](BUILD.md). The distribution contains one plugin DLL and one [configuration file](config/oathforge.performance.cfg). The production code lives in [src](src). The [test programs](tests) compile separately.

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

BepInEx loads `BepInEx/plugins/OathforgePerformance.dll` and reads or generates `BepInEx/config/oathforge.performance.cfg`. The packaged configuration is included here for comparison. Diagnostics use the BepInEx log. The plugin keeps reusable buffers in memory and does not build a persistent asset cache. It does not replace game or mod DLLs on disk, download executable code or implement a save-file writer. Ordinary gameplay still saves through Valheim.

## Walk comparison

The test used two disposable copies of one local world and character. Performance ran first, then the same route without Performance. Both runs kept the same public Oathforge Startup test build, gameplay mods, ValPerfMonitor and other instrumentation. The same settings were recorded at 1920 × 1080, high shadow resolution, shadow distance 150, four cascades, LOD 5, HDR, deferred rendering, FOV 65 and VSync 1. No additional FPS cap was set.

Each walk covered about 128 metres across ten out-and-back legs in a single Black Forest zone with mist. Both started roughly 46 seconds after spawn. The stationary warm-up was excluded because the monitor was installing probes. No walking frames were removed.

| Measure | Off | On |
| --- | ---: | ---: |
| Frames | 5,109 | 5,691 |
| Average FPS | 85.13 | 94.84 |
| 1% low FPS | 28.10 | 35.12 |
| 99th percentile frame | 24.26 ms | 19.51 ms |
| Longest frame | 110.02 ms | 64.02 ms |
| Frames over 33.33 ms | 16 | 13 |
| Frames over 50 ms | 8 | 4 |

Average FPS is the frame count divided by elapsed seconds. The 1% low is 1,000 divided by the mean duration in milliseconds of the slowest 1% of frames, rounding the frame count up. The [chart](frame-times.svg) groups frames by their starting time in three-second intervals. The last interval includes the frame crossing 60 seconds.

## Limits and known issues

- All 56 entries without Performance and all 57 with it loaded. Both sessions returned to the menu and exited. Each recorded 30 BepInEx warnings and 13 missing-script messages in Unity. Neither recorded a loader error or an uncaught Unity exception.
- Both runs included warnings about a turret shader and a possible multiplayer conflict involving AutomaticFuel. The walk did not reproduce or resolve those issues. The comparison cannot isolate the cause of shared warnings.
- Performance initially activated 13 optimizations and skipped 11. The MagicPlugin summon check later reported a conflict and reverted. The solo worker settings were restored on exit.
- The lists of 3,383 items, 9,983 prefabs and 1,745 recipes matched before and after the walks. Registration checks cannot establish the behavior of every mod.
- This pair did not cover multiplayer, boats, boss fights or generating new zones. Unchanged graphics settings do not establish identical rendering in every scene. Long frames still occurred.
