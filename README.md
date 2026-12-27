<p align="center">
  <img src="icon.png" width="128" height="128" alt="A silver raven above a mountain ridge">
</p>

<h1 align="center">Oathforge Performance 3.0</h1>

<p align="center">
  <strong>Valheim</strong> · Windows client · BepInEx 5 · Experimental<br>
  <a href="https://thunderstore.io/c/valheim/p/OathBrothers/Oathforge_Performance/">Thunderstore</a> ·
  <a href="BENCHMARKS.md">Benchmarks</a> ·
  <a href="REVIEW.md">Code review</a> ·
  <a href="BUILD.md">Reproduce the DLL</a> ·
  <a href="CHANGELOG.md">Changelog</a>
</p>

Oathforge Performance reduces repeated work during exploration, object loading and combat. It leaves your resolution, textures, effects, shadows, draw distance, VSync and FPS cap alone.

**Upgrading from 2.0?** New installations enable an extra queued frame on supported solo setups. An existing `AllowExtraQueuedFrame = false` stays off, even if 2.0 wrote that value by default. The extra frame can raise FPS and add input delay.

![Mean walking FPS on one solo route. 2.0 default 110.99, 2.0 with an extra queued frame 122.82, 3.0 default 128.37.](walking-3.0.svg)

[See the measurements and limitations](BENCHMARKS.md). Combat can still hitch. Multiplayer performance remains unverified.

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

## Feedback

[Report an issue](https://github.com/valoathbrothers/Oathforge-Performance/issues) with your game version, plugin versions, play mode and steps to reproduce it. If a log is useful, share a short excerpt after removing names, account IDs, local paths and server details. Keep save files private.

Free, unofficial Valheim mod by OathBrothers. Developed with AI assistance. Independent of Iron Gate and Coffee Stain.
