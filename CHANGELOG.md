# Oathforge Performance

## 3.7.1

Added a startup summary that explains which optimizations are active and why some are skipped.

Reduced repeated work in supported collision, trader and seasonal checks. Added a reversible worker setting for eligible solo clients using FarLands and WeatherOverhaul.

Walking averages changed little in the 61 plugin test. Crowded fights and zone crossings remain priorities for 4.0. Creature AI and graphics settings are unchanged.

## 3.7.0

Reduced the work needed to find seasonal objects during removal and reuse rail name hashes during supported ValheimRAFT scans.

Kept the original removal order, queue settings and graphics controls. Walking FPS and long frames remain under investigation.

## 3.5.0

Combined repeated checks of nearby objects in supported solo vehicle sessions. Oathforge checks for new patch owners and returns to normal behavior when a supported path changes.

Added local compatibility tracking and restart notices for reviewed updates. Existing graphics settings, frame limits and queue preferences stay in place.

## 3.0.0

Enabled the third queued frame by default for eligible new installations. Existing off settings stay off. The option can increase input delay.

Added more checks before changing or restoring the queue. A competing change makes the plugin release control of the setting.

Rechecked Epic Loot, Warfare, OdinHorse and equipment integrations when supported methods or patch owners change. Added compatibility checks for TeleportBoats and TeleportCarts.

Kept graphics settings, VSync and the frame rate cap unchanged. The package and DLL now both report 3.0.0.

[Benchmarks and upgrade notes](https://github.com/valoathbrothers/Oathforge-Performance/blob/main/BENCHMARKS.md)

## 2.0.0

Reuse temporary buffers during supported ValheimRAFT ship checks. Collision queries and hit processing still run.

Reduce repeated non-trader lookups in Traders Extended during a local daily update. The original merchant logic sets balances and dates.

Support the reviewed Epic Loot 0.16.4 animation event handler.

Add `AllowExtraQueuedFrame` for supported high-refresh Direct3D 11 solo play. It defaults to `false` because it can add input delay.

Let BepInEx generate settings on first launch. The package no longer ships a configuration file.

Keep the original graphics settings, VSync and frame rate cap.

The [archived measurements](https://github.com/valoathbrothers/Oathforge-Performance/blob/main/benchmarks-2.0.json) include the 1.0 comparison. The internal plugin version for 2.0.0 was 0.1.9.

## 1.0.1

Link the package to its public source and include the changelog.

## 1.0.0

Reduce repeated work during terrain updates, scene streaming, dungeon room searches, equipment refreshes and contact checks.

Add version checks, individual settings and temporary solo scheduling adjustments.

The internal plugin version for 1.0.x is 0.1.8.
