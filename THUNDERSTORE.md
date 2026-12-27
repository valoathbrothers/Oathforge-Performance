# Oathforge Performance 3.0

**Experimental Windows client mod for Valheim** · Version 3.0.0

Oathforge Performance reduces repeated work during exploration, object loading and combat. It leaves your resolution, textures, effects, shadows, draw distance, VSync and FPS cap alone.

**Upgrading from 2.0?** New installations enable an extra queued frame on supported solo setups. An existing `AllowExtraQueuedFrame = false` stays off, even if 2.0 wrote that value by default. The extra frame can raise FPS and add input delay.

## What changed in 3.0

- The extra frame option now defaults on. The plugin checks the session and display before changing the queue. It tries to restore the previous value when you switch windows or leave the world.
- Checked shortcuts for Epic Loot, Warfare, OdinHorse and equipment now recheck the code they depend on. When a check fails, the affected shortcut can give way to the original method.
- TeleportBoats and TeleportCarts have additional checks for changed key bindings and competing patches. You can use Performance without these mods or Oathforge Startup.

## Installation and settings

1. Close Valheim. Install **BepInExPack Valheim** and **Oathforge Performance** through your mod manager. For a manual install, place just `OathforgePerformance.dll` in `BepInEx/plugins`. Keep one copy in the profile.
2. Launch once to generate `BepInEx/config/oathforge.performance.cfg`. Close the game before editing it.
3. Under `[Optimizations]`, set `AllowExtraQueuedFrame = true` for the higher-throughput option or `false` if controls feel less responsive. Restart Valheim.

The extra frame requires a supported Windows Direct3D 11 build, a focused game on a 144 Hz or faster display, VSync count one, a game-defined frame target, an original queue of two and a closed solo world. The plugin does not force those conditions. It does not generate artificial frames.

On supported eight-thread systems, `SoloWorkers` and `SoloForeground` can temporarily change Unity's worker count and the game thread's priority. Set either to `false` to opt out. Performance stays inactive in batch mode and when ValPerfPatcher is detected.

## Removal

Close the game and uninstall through the manager, or remove the DLL if installed manually. You can keep the settings file. There is no persistent asset cache to clear.

## Measured results

In a 55-plugin solo test, walking averaged **128.37 FPS** with 3.0, up from **110.99 FPS** with 2.0 defaults and **122.82 FPS** with its optional queue enabled. The 1% low rose from 59.41 to 65.27 FPS compared with 2.0 defaults. Each setting used two runs of the same one-minute route and the same Startup version.

Results vary by PC, mod list and scene. Combat can still hitch. Multiplayer and large modpacks beyond this test remain unverified.

[Full benchmarks](https://github.com/valoathbrothers/Oathforge-Performance/blob/main/BENCHMARKS.md) · [Source and build instructions](https://github.com/valoathbrothers/Oathforge-Performance/blob/main/BUILD.md)

## Feedback

[Report an issue](https://github.com/valoathbrothers/Oathforge-Performance/issues) with your game version, plugin versions, play mode and steps to reproduce it. If a log is useful, share a short excerpt after removing names, account IDs, local paths and server details. Keep save files private.

Free, unofficial Valheim mod by OathBrothers. Developed with AI assistance. Independent of Iron Gate and Coffee Stain.
