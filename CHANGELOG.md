# Oathforge Performance

## 1.0 · Experimental release

This first public source snapshot covers the Windows client plugin and the settings shipped with it.

- Reuses verified terrain data, scene lists and temporary storage for dungeon room queries.
- Reduces allocations in supported collision, equipment and keyboard shortcut paths.
- Adds checks for supported versions of optional mods and for existing runtime patches.
- Includes opt-out controls for solo worker scheduling and foreground thread priority.

The [walk comparison](REVIEW.md#walk-comparison) covers one modded solo setup. Long frames remain possible. Multiplayer and new terrain generation need separate testing.

The [build guide](BUILD.md) explains how to verify the packaged DLL.
