<p align="center">
  <img src="icon.png" width="128" height="128" alt="A silver raven with teal lightning above a mountain ridge">
</p>

<h1 align="center">Oathforge Performance 1.0</h1>

<p align="center">
  Smoother exploration in modded Valheim, with your graphics settings intact.<br>
  <strong>Experimental release</strong> · Windows client · BepInEx 5
</p>

<p align="center">
  <a href="REVIEW.md">Review the code</a> ·
  <a href="BUILD.md">Reproduce the build</a> ·
  <a href="CHANGELOG.md">Changelog</a> ·
  <a href="config/oathforge.performance.cfg">Settings</a>
</p>

I built Oathforge Performance to tackle the pauses I noticed while walking through busy parts of a modded world. It reduces repeated work during terrain updates, object loading, collision checks and equipment refreshes. It leaves resolution, shadows, draw distance, VSync and the frame rate limit alone.

**For reviewers** — This repository contains the [plugin source](src), [offline checks](tests), [package manifest](manifest.json) and default settings for Oathforge Performance 1.0. The [build guide](BUILD.md) explains the version numbers and how to compare the compiled DLL with the packaged file.

## One walk with and without Performance

![One pair of 60-second Black Forest walks. Average FPS increased from 85.13 to 94.84. The 1% low rose from 28.10 to 35.12 FPS. Frames over 50 ms fell from eight to four.](frame-times.svg)

On this PC, the two walks differed by **11.4% in average FPS**. The longest frame with Performance enabled still took 64 ms. Both runs used the same graphics settings, monitoring tools and version of [Oathforge Startup](https://github.com/valoathbrothers/Oathforge-Startup). One pair of walks cannot predict the result on another machine, in a boss fight or on a server. [See the measurements and limitations](REVIEW.md#walk-comparison).

## What changes during play

- **Terrain and objects.** Reuse matching terrain data and temporary lists. In solo play, some distant objects may finish loading on the next frame when many arrive together.
- **Physics and equipment.** Reuse small collision buffers and equipment lists while keeping the game's contact processing and renderer refreshes.
- **Mod compatibility.** Check specific game and mod methods before applying an optimization. If a check fails, the corresponding shortcut can stay off. Look for `Active` and `Skipped` messages in the BepInEx log.
- **Solo scheduling.** On eligible eight-thread Windows PCs, two experimental settings can temporarily change the Unity worker count and the focused game thread's priority. Set `SoloWorkers` and `SoloForeground` to `false` to opt out. See [how the settings work](REVIEW.md#solo-scheduling).

## Try it on a separate profile

1. Back up your saves and create a test profile with **BepInExPack Valheim 5.4.2360**. Close Valheim and check for older copies of the plugin.
2. [Build the DLL](BUILD.md) and place one copy of `OathforgePerformance.dll` in `BepInEx/plugins`. The GitHub source ZIP is for building the plugin.
3. For the packaged settings, copy [oathforge.performance.cfg](config/oathforge.performance.cfg) into `BepInEx/config` on a fresh profile. If you have settings already, merge them with the game closed.
4. Launch modded and check `BepInEx/LogOutput.log` for `Oathforge Performance`. The plugin stays inactive in batch mode and when it detects ValPerfPatcher.

Oathforge Startup is optional. To uninstall Performance, close the game, remove its DLL or uninstall its package in your mod manager, then optionally remove its configuration file. Leave the other plugins and their settings in place.

## Feedback

If a stutter or visual issue is repeatable, [open an issue](https://github.com/valoathbrothers/Oathforge-Performance/issues) with the game version, mod versions, solo or multiplayer status, and steps to reproduce it. A short log excerpt with personal paths and server details removed is helpful. Keep character and world files private.

This unofficial project is independent of Iron Gate and Coffee Stain.
