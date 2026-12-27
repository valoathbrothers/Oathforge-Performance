<p align="center">
  <img src="icon.png" width="128" height="128" alt="A silver raven above a mountain ridge">
</p>

<h1 align="center">Oathforge Performance 3.5</h1>

<p align="center">
  <strong>Keep the shadows, storms and sparks.</strong><br><br>
  Valheim · Windows client · BepInEx 5 · Experimental<br><br>
  <a href="BENCHMARKS.md">Benchmarks</a> ·
  <a href="BUILD.md">Build from source</a> ·
  <a href="REVIEW.md">Code review</a> ·
  <a href="CHANGELOG.md">Changelog</a> ·
  <a href="THUNDERSTORE.md">Package guide</a>
</p>

Oathforge Performance helps modded Valheim spend less time repeating the same checks. Explore, build and fight with your usual textures, shadows, effects and draw distance.

## What’s new in 3.5

**Less repeated work around vehicles**

With supported versions of ValheimRAFT and ZdoWatcher, Oathforge can combine two scans of the same nearby objects in a closed solo world. It checks the live objects again on every pass and leaves vehicle recovery to the original mod.

**Safer after mod updates**

Oathforge checks the code and other patches before using an optimization. When a check fails, the affected feature can fall back to the original behavior while independent features continue working.

## Measured in a modded world

Two solo runs averaged **128.29 FPS walking**, **97.56 FPS against 18 enemies** and **112.43 FPS against Eikthyr** at 1080p. The earlier development build averaged 127.03 FPS walking under matching diagnostic settings.

Area crossings still caused brief hitches. Automatic performance recording had a large cost in this setup. Results vary by hardware, world and mod list.

The test pack still logged two material errors during RAFT water mask registration on both builds. Multiplayer performance has not been verified. [See the comparison, settings and limitations](BENCHMARKS.md).

## Installation

Install **Oathforge Performance** in your Valheim profile through Thunderstore. For manual installation, place one copy of `OathforgePerformance.dll` in `BepInEx/plugins` with BepInExPack for Valheim installed. Remove any older manual copy first.

This mod runs independently. A dedicated server does not need it. Avoid running it alongside ValPerfPatcher.

## Settings

An extra queued frame is enabled by default on eligible solo setups. It can add input delay. To turn it off, close the game and set `AllowExtraQueuedFrame = false` in `BepInEx/config/oathforge.performance.cfg`. Existing choices are respected. VSync and your frame limit stay unchanged.

If a notice recommends a restart after another mod changes, close Valheim and launch it again. Oathforge never downloads code to repair an unsupported update. To remove it, disable the package and restart.

## Updates and local data

The adaptive checks store a small compatibility record in `BepInEx/cache/Oathforge-Performance.state`. Set `Enabled = false` in the `[Adaptive]` section of `oathforge.performance.cfg` to bypass adaptive recovery. The game and other plugins remain responsible for their own files. Oathforge applies changes in memory and does not replace other plugin DLLs.

A compatible update may use the normal path until the next launch. Unrecognized code may require a future release. See the [implementation notes](REVIEW.md) for checks and fallbacks.

## Reporting a problem

[Open an issue](https://github.com/valoathbrothers/Oathforge-Performance/issues) with the game version, versions of affected mods, steps to reproduce and the relevant Oathforge lines from the BepInEx log. Remove names, private paths and server details before posting. Please do not attach a save.

Free, unofficial Valheim mod for Windows. Developed with AI assistance.
