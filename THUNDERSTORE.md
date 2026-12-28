# Oathforge Performance 3.7

**Keep the shadows, storms and sparks.**

Oathforge Performance reduces repeated work as you explore a modded world. Your textures, draw distance, shadows and effects stay at the quality you selected.

## What’s new in 3.7

**Faster seasonal cleanup**

When Seasonality removes an object, Oathforge can find the matching entry with fewer loop steps. It still removes the first matching object and preserves the order of the others.

**Less work on ships**

During supported ValheimRAFT rail scans, Oathforge spends less time checking the same names. The original rail updates still run in order.

Both changes use the existing compatibility checks. If the installed code no longer matches, the affected optimization can stay off.

## In the field

Our 1080p solo walking test averaged **119.30 FPS**, up from 119.18 FPS. That small difference is inconclusive. We counted five frames over 50 ms instead of ten, but the longest frame increased from 77.50 to 81.59 ms. **120–130 FPS while walking remains a development goal.** Your results will vary.

The test used both Oathforge candidates together before final versioning. All 58 plugins loaded. Both the previous and updated builds logged two existing ValheimRAFT material errors. Multiplayer remains unverified.

## Installation

Install **Oathforge Performance** in your Valheim profile through Thunderstore. For manual installation, place one copy of `OathforgePerformance.dll` in `BepInEx/plugins` with BepInExPack for Valheim installed. Remove any older manual copy first.

This mod runs independently. A dedicated server does not need it. Avoid running it alongside ValPerfPatcher.

## Settings

An extra queued frame is enabled by default on eligible solo setups. It can add input delay. To turn it off, close the game and set `AllowExtraQueuedFrame = false` in `BepInEx/config/oathforge.performance.cfg`. Existing choices are respected. VSync and your frame limit stay unchanged.

If a notice recommends a restart after another mod changes, close Valheim and launch it again. Oathforge never downloads code to repair an unsupported update. To remove it, disable the package and restart.

## More information

[Source code](https://github.com/valoathbrothers/Oathforge-Performance) · [Test details](https://github.com/valoathbrothers/Oathforge-Performance/blob/main/BENCHMARKS.md) · [Report an issue](https://github.com/valoathbrothers/Oathforge-Performance/issues)

Free, unofficial Valheim mod for Windows. Developed with AI assistance.
