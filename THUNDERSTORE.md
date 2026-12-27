# Oathforge Performance 3.5

**Keep the shadows, storms and sparks.**

Oathforge Performance helps modded Valheim spend less time repeating the same checks. Explore, build and fight with your usual textures, shadows, effects and draw distance.

## What’s new in 3.5

**Less repeated work around vehicles**

With supported versions of ValheimRAFT and ZdoWatcher, Oathforge can combine two scans of the same nearby objects in a closed solo world. It checks the live objects again on every pass and leaves vehicle recovery to the original mod.

**Safer after mod updates**

Oathforge checks the code and other patches before using an optimization. When a check fails, the affected feature can fall back to the original behavior while independent features continue working.

## In the field

Two solo runs averaged **128.29 FPS walking**, **97.56 FPS against 18 enemies** and **112.43 FPS against Eikthyr** at 1080p. The earlier development build averaged 127.03 FPS walking under matching diagnostic settings.

Area crossings still caused brief hitches. Automatic performance recording had a large cost in this setup. Results vary by hardware, world and mod list.

The test pack still logged two material errors during RAFT water mask registration on both builds. Multiplayer performance has not been verified.

## Installation

Install **Oathforge Performance** in your Valheim profile through Thunderstore. For manual installation, place one copy of `OathforgePerformance.dll` in `BepInEx/plugins` with BepInExPack for Valheim installed. Remove any older manual copy first.

This mod runs independently. A dedicated server does not need it. Avoid running it alongside ValPerfPatcher.

## Settings

An extra queued frame is enabled by default on eligible solo setups. It can add input delay. To turn it off, close the game and set `AllowExtraQueuedFrame = false` in `BepInEx/config/oathforge.performance.cfg`. Existing choices are respected. VSync and your frame limit stay unchanged.

If a notice recommends a restart after another mod changes, close Valheim and launch it again. Oathforge never downloads code to repair an unsupported update. To remove it, disable the package and restart.

## More information

[Source code](https://github.com/valoathbrothers/Oathforge-Performance) · [Test details](https://github.com/valoathbrothers/Oathforge-Performance/blob/main/BENCHMARKS.md) · [Report an issue](https://github.com/valoathbrothers/Oathforge-Performance/issues)

Free, unofficial Valheim mod for Windows. Developed with AI assistance.
