# Performance 3.0 benchmarks

**Walking improved by 17.38 FPS over the 2.0 default and by 5.55 FPS over 2.0 with its extra frame enabled.** New 3.0 installations enable the extra queued frame on eligible systems. That change accounts for part of the difference and can increase input delay.

![Mean walking FPS for two runs per setting](walking-3.0.svg)

## Matched comparisons

The same Windows client ran Valheim 1.0.32 with 55 BepInEx registrations in a closed solo world. Oathforge Startup stayed at 1.0 throughout this comparison. Graphics settings stayed the same. Each row covers two runs of a one-minute walk, a group fight with 18 enemies and an Eikthyr fight.

| Performance | Walk FPS | Walk 1% low | Group FPS | Eikthyr FPS | Worst frame | Slow frames |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| 2.0 default | 110.99 | 59.41 | 91.01 | 119.01 | 51.09 ms | 5 |
| 2.0 with extra frame | 122.82 | 63.47 | 107.34 | 141.54 | 53.08 ms | 6 |
| 3.0 default | 128.37 | 65.27 | 109.51 | 151.05 | 37.22 ms | 2 |

FPS columns show the mean of the two runs. The 1% low describes the slowest 1% of walking frames. The last two columns show the longest frame and the total count above 33.333 ms across all six measured segments for that row.

**Combat limitation.** The test controller stopped steering after the walk in all three rows. Player attacks, enemy AI and knockback continued. Read the combat columns as results for that specific test. The follow-up used active steering.

## Follow-up with Startup 2.0

- Two walks averaged **133.10 FPS** with a 66.34 FPS 1% low. A fight at another clearing had a **108.95 ms** hitch. Changing the clearing and Startup version limits comparisons with the table above.
- With steering verified throughout both encounters, two further runs averaged **134.65 FPS** walking, **116.30 FPS** against the group and **153.51 FPS** against Eikthyr. Three frames exceeded 33.333 ms. The longest took 40.53 ms. Both runs returned to the menu.
- A fresh settings file enabled the extra frame and the walk measured 133.19 FPS. A saved 2.0 file with `AllowExtraQueuedFrame = false` kept it off and measured 116.09 FPS. These were individual upgrade checks. See [settings](README.md#installation-and-settings) to make your own choice.

## What remains unverified

The tested pack loaded without loader or game errors. Existing warnings included a shader warning and a station conflict. Results depend on frame queue eligibility, the scene and the installed mods. Multiplayer, larger packs, unexplored terrain and physical input latency need separate measurements. Stutters can still occur.

[Build and verification](BUILD.md) · [Code review](REVIEW.md) · [Earlier 2.0 data](benchmarks-2.0.json)
