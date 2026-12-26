<p align="center">
  <img src="icon.png" width="122" height="122" alt="Silver raven over a mountain ridge">
</p>

<h1 align="center">Oathforge Performance 2.0</h1>

<p align="center">
  An experimental Windows client plugin for modded Valheim<br>
  <a href="BENCHMARKS.md">Benchmarks</a> ·
  <a href="CHANGELOG.md">Changelog</a> ·
  <a href="BUILD.md">Build from source</a> ·
  <a href="REVIEW.md">Code review guide</a>
</p>

Oathforge Performance reduces repeated work as you explore, load terrain and fight. It reuses temporary storage for physics, dungeon and equipment checks. It leaves your resolution, shadows, grass, draw distance, visual effects, VSync and FPS cap unchanged.

## How 2.0 compared with 1.0

We walked the same Black Forest route twice per setting on a single PC with 55 plugins. **The default settings gained 0.60 FPS.** With one extra frame in the queue, the gain was **12.43 FPS (11.3%)**. The extra frame is **off by default**. It can add input delay and only runs in supported closed solo sessions.

![Average walking FPS and 1% lows. Version 1.0 scored 110.39 and 58.62. Version 2.0 at defaults scored 110.99 and 59.41. Version 2.0 with the extra frame scored 122.82 and 63.47.](walking-2.0.svg)

| Average FPS | 1.0 | 2.0 default | 2.0 with extra frame |
| --- | ---: | ---: | ---: |
| Standing still | 125.17 | 124.83 | 152.23 |
| Walking | 110.39 | 110.99 | 122.82 |
| Fighting 18 enemies | 91.70 | 91.01 | 107.34 |
| Fighting Eikthyr | 111.78 | 119.01 | 141.54 |

The walks used the same copied world at 1080p on an i7-9700K, RTX 4070 Ti and 240 Hz display. Each combat comparison has just one 1.0 run and two per 2.0 setting. The optional mode had a 40.54 ms walking frame, and some zone transitions still hitched. Results will vary by system and modpack. [See all runs, frame times and test limits](BENCHMARKS.md).

## What's new

- **ValheimRAFT 5.1.4** reuses cleared buffers for ship checks. All physics queries and hit processing still run.
- **Traders Extended 2.0.6** skips repeated checks for non-traders during a local daily update. The mod still sets balances, dates and limits.
- **Epic Loot 0.16.4** supports the existing animation event optimization on the tested build.
- **Optional third queued frame** gives the graphics processor more work in advance on supported high-refresh systems. It does not generate frames.

Individual optimizations check their target methods and versions. Unsupported methods can stay on their original paths. See [what each feature changes](REVIEW.md) and the BepInEx log for `Active` and `Skipped` entries.

## Install or update

1. Close Valheim. Back up your saves and try a separate mod manager profile first.
2. Install **BepInExPack Valheim 5.4.2360** and the Oathforge Performance package, or [compile the plugin](BUILD.md) and put a single `OathforgePerformance.dll` in `BepInEx/plugins`. Check for copies supplied by an older modpack.
3. Launch modded once and close the game. BepInEx creates or updates `BepInEx/config/oathforge.performance.cfg`. The [settings example](config/oathforge.performance.cfg) includes options that depend on your installed mods. The install ZIP leaves configuration to BepInEx.

The public package is **2.0.0**. The BepInEx log shows the tested internal build **0.1.9**. [Oathforge Startup](https://github.com/valoathbrothers/Oathforge-Startup) is optional. Performance stays inactive in batch mode and when it detects ValPerfPatcher.

## Try the optional frame queue

**Playing with friends?** The extra frame stays inactive when hosting an open game or joining a server. Other compatible optimizations have their own checks. The reported FPS gains were measured in solo play.

For this setting, use a supported Windows build running Direct3D 11, a display running at 144 Hz or higher, VSync at one refresh, no in-game FPS cap and the usual two-frame queue. It only activates in a focused, closed local solo world.

With the game closed, edit the existing setting under `[Optimizations]` in your profile's config and restart.

```ini
AllowExtraQueuedFrame = true
```

If controls feel sluggish, set it back to `false` and restart. The plugin attempts to restore the original queue on focus loss or session exit. A separate test saw GPU completion about 5.6 ms later on average. We did not measure button-to-screen latency.

## Settings, removal and feedback

On supported eight-thread Windows PCs, `SoloWorkers` and `SoloForeground` can temporarily change Unity worker scheduling and the focused game thread's priority. Set either to `false` to opt out. [Review solo scheduling](REVIEW.md#solo-scheduling).

Close Valheim before uninstalling through your mod manager or removing the DLL manually. You can keep the config. There is no persistent asset cache to clear.

[Report an issue](https://github.com/valoathbrothers/Oathforge-Performance/issues) with game and mod versions, hardware, play mode and reproduction steps. Remove personal paths, player names and server details from log excerpts. Please keep saves private.

Free, unofficial project independent of Iron Gate and Coffee Stain.
