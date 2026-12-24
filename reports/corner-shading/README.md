# How strongly each game darkens corners (screen occlusion), 2026-12-24

Both games use the same shader family (ScreenSpaceAO2_WithNormalReProj, then a bilateral upscale from half size) and almost the same formula. They differ in the numbers, and in
what they do with the result.

## The formula, both games

For 8 pairs of opposite sample points around a pixel (n = the surface's normal, d1 d2 = directions to the two samples, z = depth):

    radius on screen   = pattern (Sample Offset, half-size pixels) x clamp(Base Dist / z, Min, Max)
    open               = ( clamp(1 - n.d1, 0, 1) + clamp(1 - n.d2, 0, 1) ) / 2          1 on a flat wall, less in a corner
    pair               = open^2, moved to 1 where a sample is nearer to the camera by 10 to 20 percent (another object in front)
    raw                = mean of the 8 pairs, moved to 1 beyond DepthFadeStart
    shading            = clamp(raw x AO Scale + AO Offset, 0, 1), mixed with the frame before (PrevFrame Strengh)

(Elden Ring adds Geom Bent Offset inside "open"; it is 0. How near samples are let off differs in detail.)

## a. The settings

Full lists: `er-mapbase-ao.txt`, `ds3-mapbase-ao.txt`, `ds3-default-ao.txt`. DS3's frames hold mapbase's numbers (scale 1.2, range 10 0.2 2), so that is the file its maps fall back to.

| | DS3 (mapbase) | Elden Ring (mapbase) |
|---|---|---|
| Sample Offset | 1.5 | 5 |
| AO Scale / Offset | 1.2 / 0 | 1.5 / -0.25 |
| Base Dist, Min, Max | 10, 0.2, 2 | 100, 2, 5 |
| PrevFrame Strengh | 0.7 | 0.65 |
| DepthFadeStart / Range | 100 / 200 | 3800 / 100 |

**Reach:** at 5 m DS3's radius factor is 2 and Elden Ring's 5; with the sample offset the pattern is about 8 times wider in Elden Ring near by, and 33 times wider from 50 m on (0.2 against 2).
So Elden Ring shades wide areas round corners and every far wall, DS3 a thin line near by.

**Strength** for the same raw value:

| raw | 0.9 | 0.8 | 0.7 | 0.6 | 0.5 | 0.4 | 0.3 |
|---|---|---|---|---|---|---|---|
| DS3 | 1.00 | 0.96 | 0.84 | 0.72 | 0.60 | 0.48 | 0.36 |
| Elden Ring | 1.00 | 0.95 | 0.80 | 0.65 | 0.50 | 0.35 | 0.20 |

DS3's AOFields (a second kind of shading by ball-shaped blockers round characters, strength 1, 100 m) has no group in Elden Ring's mapbase.

## c. How the shading meets the light

- **Baked light and reflections:** DS3 `light x screen shading x material occlusion`. Elden Ring `light x min(screen shading, material occlusion)`. Both fully, without a weight.
  Where a material has no occlusion of its own (1) the two are the same.
- **The four directional lights:** both by the light set's weights: `1 + W (shading - 1)`.
- **Lamps:** both fully. DS3 takes the screen shading alone, Elden Ring the smaller of screen shading and material occlusion.
- **giOcclusionRate: I found nothing that uses it.** The passes that join the masks have the same constants in Firelink and the Chapel (rate 0.3) as in Lothric Castle's hall (rate 0), the
  baked light pass has no constants at all, and no DS3 shader I have unpacked names it. 0.3 stands nowhere in these passes' numbers. So it is either unused or used by the program before
  the shaders. I would not write anything for it.

## b. The finished shading in DS3's frames

`ds3-firelink-ssao.png` (4001950), `ds3-hall-ssao.png` (Lothric Castle), `ds3-chapel-ssao.png` (3501950), all heading 0, straight from the mask the light passes read (0 to 1):

| | darkest 5% | darkest 10% | darkest 25% | median | mean |
|---|---|---|---|---|---|
| Firelink | 0.66 | 0.75 | 0.88 | 0.97 | 0.919 |
| Lothric hall | 0.63 | 0.71 | 0.89 | 1.00 | 0.920 |
| Chapel | 0.71 | 0.80 | 0.93 | 0.99 | 0.942 |

The port's own pictures (Firelink E, 3301950) follow once the full build has freed the memory. At three floor points of the port's Firelink frame it was 0.96, 0.85 and 0.97.

## The shadow groups of both mapbase files

`er-mapbase-shadow.txt`, `ds3-mapbase-shadow.txt`, `ds3-default-shadow.txt`: every value. `Directional Shadow Color` is 0 0 0 255 in DS3 (black, both files). Elden Ring's group has no
value of that name. What the shaders get as FC_ShadowColor is in the README of reports/er-sunlight for Elden Ring (1 1 1: shade takes the sun away completely).
DS3's sun shadow map covers near distances only (cascades end at 2, 8 and 15 m, fade from 10 m on over 50 m in mapbase), Elden Ring's 32, 160, 900 and 3000 m; a map's own file may say otherwise.
