# Elden Ring's height fog and fog boxes: answers to ER-height-questions.md (2026-12-24)

Read from the shaders GXVolumetricFog_WriteInScattering(Shadowed), GXVolumetricFog_SceneComposite and GXFogVolume, and from captured frames of the port
(High Wall, snowfield) and of the Painted World's boxes. "e^" is written; the shaders use exp2 with 1.4427. **Read, not tested in game**, unless a line says so.

## THE POINT THAT MATTERS FOR FOG5: with HeightFogReferenceModeRate 1 the layer hangs on the CAMERA, not on the world

In three frames of the port (High Wall twice, snowfield), with different camera heights and tilts, the game's height term is

    h = (height of the point above the camera) - HeightFogOffset

High Wall: offset 20.279, rate 1, camera at height 2.683: the constant in the shader is exactly -20.279, without the camera's 2.683.
**Every slot of the port has rate 1 and a world height as offset** (High Wall 20.279, Firelink -59.869, Farron -261.42, Cathedral -193.28, Undead Settlement -179.574, ...),
and the five Elden Ring maps I looked at (m10_00, m12_01, m30_00, m45_01, m60_00) have rate 1 too, with offset 0 or -40. So a layer "below -215" written with rate 1 would
sit 215 m below the camera and never be seen. **For a layer at a world height, set HeightFogReferenceModeRate to 0.** I expect that to give
h = world height - HeightFogOffset, but no frame with rate 0 exists yet: check one (`g_HeightFactor`, fourth value = camera height - offset).
In all captures HeightFogOffset = HeightFogReferenceOffset, so I can't tell which of the two is used at which rate; write both the same.

## 1. Density at a point

    k = HeightFogDistribution,  D = HeightFogDensity Scale / 2,  F = FixedDensity
    H(h) = e^(-k h)          for h >= 0
           2 - e^(-k |h|)    for h < 0       (grows below the reference, to 2 at most)
    density = F + D H(h) + local fog + fog boxes injected into the grid

One point per cell, its centre (cells are spaced by the logarithm of depth); nothing is averaged over the cell's depth.

## 2. The two "HeightAtten"

    I(h) = e^(-k h) / k                              for h > 0
           1/k - 2h - (1 - e^(k h)) / k              for h <= 0     (the fog above the point, summed up; grows without a limit below)
    sky light  x e^( -SkyLight HeightAtten x D x I(h) )
    sun light  x e^( -DirLight HeightAtten x g x D x I(h) )  per colour,  g = 1 / sine of that light's height (1.18; AngleClip probably limits it)

Not clamped. The same h as the density, so the same offset. Both weights are 0 in the port's High Wall: no effect. The sun's part is skipped when k = 0.

## 3. The sun's part of the fog's light

    [ DirectColor x (0.5 + 0.5 c) + OppositeColor x (0.5 - 0.5 c) ] / (2 pi) x density x shadow,   c = cosine between the view ray and the sun

- **The draw param's colours alone.** On the High Wall the shader's direct colour is DirectColor's own ratio (1 : 0.857 : 0.635), not the light set's sun
  (1 : 0.710 : 0.540). Each colour = (rounded to 8 bits)^2.2 x its fourth value.
- **The fog has its own sun direction, and it is the same on every map I have:** (-0.467, 0.848, -0.252) towards the light, on the High Wall (twice), in the snowfield
  and in the Painted World's boxes. The High Wall's shadows come from (-0.589, 0.695, 0.413). The port's files hold `DirLight LightBankId 160000000`, `LightId 0`, which
  I take to be where that direction comes from. It only matters where DirectColor and OppositeColor differ.
- Shadow: the mean of ShadowSampleCount points along the cell. Without shadow cascades it is 1. With cascades and count 0 the shadowed shader would divide 0 by 0;
  the game has a version of the shader without shadow, which I expect it to use then (not seen). Don't rely on count 0: keep 1 or more.

## 4. Start distances

A hard start, but by the share of the cell: factor = clamp((cell's far end - StartDist) / cell's depth, 0, 1), for the sky's StartDist and the sun's.
So no fade beyond the one cell it falls in. NearDepth is where the grid itself begins: nothing nearer has fog. FarDepth is where it ends.

## 5. Beyond FarDepth (EnableAnalyticalFog)

    t = optical depth from FarDepth to the surface (at most AnalyticalFogEndDepth), F AND the height part, summed exactly along the ray by the same H(h)
    picture = picture x T_grid x e^(-t) + grid's light + T_grid x (1 - e^(-t)) x L_last

L_last is the light of the grid's last cell on that ray, so the far fog has the colour and shadow of the place at FarDepth. The switch is on in the shader although the
draw param says False (seen in the port's frames).

## 6. The .fvb files

`FVB.md` (30 Nov, copied here as it is) has the full layout of the vanilla m19_70 file: header, names, and 0x60 bytes per box with position, turn, half
extents and the fog param id, so I left the raw bytes out. `RENDERDOC.md` is here too.

## 7. What a fog box draws

Order in the frame: **after** the normal fog (event 51149 fog, 51330 boxes in the Painted World frame). Drawn at half size, then laid over the picture:
picture = picture x T + C. Back faces are drawn, so it works from inside; the depth of the scene stops the ray.

    p = a point on the ray, u = (p - box centre) / 2 + 1/2,  s = time x Scroll Speed,  A = amplitude (1 in the capture), f = Frequency, l = Lacunarity, G = Gain
    N1 = noise((u + s) f) A
    N2 = noise((u + s DetailScale) f l) A G
    N3 = noise((u + s DetailScale^2) f l^2) A G^2           (noise = a repeating 8x8x8 texture of -1 to 1)
    E  = edge fade: 1 further than EdgeFadeDistance (metres) from every face; nearer, the product over the three axes of clamp(distance / EdgeFadeDistance),
         roughened by an 8x8 texture (x 0.5 to 1.5), to the power EdgeFadeExponent
    if E N1 < PerlinNoise threshold: density 0
    density = Density Intensity x max(0, E (E (N2 + E N1) + N3 + PerlinNoise Offset)) x height map x height

- **height** = clamp( |p.y - base| / range )^HeightFallOff, only if a range is set. It is 0 at the base height and grows AWAY from it, up and down. The box file or the
  game sets base and range; with HeightFallOff 0 the capture has range -1, which means off.
- **height map**: a picture seen from above; no fog above its height, with a fade over FadeDistanceForHeightMap below. In the capture it is one white pixel: no effect.
- **even fog**: Offset 1 with Frequency or amplitude giving no noise. The box noise is roughly even round 0, so Offset is the mean density over Intensity.
- **near fade** = clamp((distance - NearFadeMinDistance) / (Max - Min)), on what each step adds.

Light of a step:

    L = fixed colour + [ sun colour (0.5 + 0.5 c) + opposite colour (0.5 - 0.5 c) ] / (2 pi) x self shade x (1 + ShadowingIntensity (sun shadow - 1))
    self shade = e^( -(a + o) ((a + 0.75 o) d1 + 0.25 o d2) ),  a = AttenuationIntensity, o = AttenuationOffset (metres), d1 d2 = density at two points towards the light
    per step of length ds:  C += T x near fade x (1 - e^(-density ds)) x L;   T x= 1 - near fade x (1 - e^(-density ds))

- With **Light Overwrite False** the port's Painted World boxes had fixed colour = opposite colour = 0.012 0.017 0.026 and sun colour 0.148 0.212 0.300: the scene's
  own, not the file's 0 and 1. So I read Overwrite True as "AmbientColor and the three Directional values of the FogVolume group are used instead", with AmbientColor
  as the fixed colour. That is the way to give the mist DS3's own colour. Not seen in a frame with True.
- A box up to MaxInjectingDepth is written into the normal fog's grid instead (lit by the normal fog's colours), and drawn as a box only beyond.

## 8. How the game finds the file

By name for each map, `map:/mAA/mAA_BB_CC_DD/mAA_BB_CC_DD_NNNN.fvb`, and a missing file is normal: 81 of 132 vanilla maps with a layout have none (FVB.md, section 4).
A new file for a slot that has none is untested.
