<p align="center">
  <img src="icon.png" width="128" height="128" alt="A silver raven above a mountain ridge">
</p>

<h1 align="center">Oathforge Performance 3.7</h1>

<p align="center">
  <strong>Keep the shadows, storms and sparks.</strong><br><br>
  Valheim · Windows client · BepInEx 5 · Experimental<br><br>
  <a href="BENCHMARKS.md">Benchmarks</a> ·
  <a href="BUILD.md">Build from source</a> ·
  <a href="REVIEW.md">Code review</a> ·
  <a href="CHANGELOG.md">Changelog</a> ·
  <a href="THUNDERSTORE.md">Package guide</a>
</p>

Oathforge Performance reduces repeated work as you explore a modded world. Your textures, draw distance, shadows and effects stay at the quality you selected.

## What’s new in 3.7

**Faster seasonal cleanup**

When Seasonality removes an object, Oathforge can find the matching entry with fewer loop steps. It still removes the first matching object and preserves the order of the others.

**Less work on ships**

During supported ValheimRAFT rail scans, Oathforge spends less time checking the same names. The original rail updates still run in order.

Both changes use the existing compatibility checks. If the installed code no longer matches, the affected optimization can stay off.

## In the field

Our 1080p solo walking test averaged **119.30 FPS**, up from 119.18 FPS. That small difference is inconclusive. We counted five frames over 50 ms instead of ten, but the longest frame increased from 77.50 to 81.59 ms. **120–130 FPS while walking remains a development goal.** Your results will vary.

The test used both Oathforge candidates together before final versioning. All 58 plugins loaded. Both the previous and updated builds logged two existing ValheimRAFT material errors. Multiplayer remains unverified. [See test conditions and frame times](BENCHMARKS.md).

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
