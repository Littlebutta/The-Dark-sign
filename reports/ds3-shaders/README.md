# What DS3's and Elden Ring's own shaders do with lamps, effects and fog (2026-12-24)

These are formulas read from the compiled shaders in Devin's DS3 install: `/shader/gxrenderershader`, `/shader/gxffxshader`. They were unpacked with SoulsFormats and disassembled with Windows' `D3DDisassemble` by `Work\loop\tools\dxdis`. The disassembly itself stays on the PC; only the formulas are here. Nothing from the shaders is shipped.

They say what the GPU does with the values it gets. What the game's CPU code does to a value first (exposure scales, colour conversion before upload) is not visible here.

## Lamps (GXRend_TileBasedLighting, GXLightAcc_LegacyDPointLight)

Point light, diffuse part:

    light = DiffColor * saturate(N.L) * (1 - d/R)^2

- d is the distance to the lamp, R its radius.
- **The falloff has no other parameter.** The struct holds position and 1/R^2, diffuse colour, specular colour and translucency values. The fourth value of the diffuse colour is used only for the specular highlight: `power' = power * s / (0.01 * power + s)`.
- So the light file's `Sharpness` (0.5, 1, 20 in the .btl files) must be that specular limit. It does not shape DS3's falloff.

Spot light, two shading modes. z is the distance along the axis and r the distance from the axis as a share of the cone:

    mode 0:  (1 - z/R)^2 * (1 - r^2)^2
    mode 1:  max(1/d^2 - 1/R^2, 0) * (1 - r^2)

A second point light shader (GXLightAcc_DPointLight) uses `max(1/d^2 - 1/R^2, 0)`. The tiled shader does not.

**What this means for the port:** see Elden Ring's lamps below. The porter's old reading of Elden Ring's Sharpness, `(1 - d/R)^(1/sharpness)`, is wrong.

## Directional lights (GXLightAcc_DDirLight1, the deferred pass for lit surfaces)

Four lights: 0 the sun, 1 the second light, 2 and 3 the two local lights.

    sun, second light:   diffuse = colour * (1 - specular colour^2) * saturate(N.L)
    local lights:        diffuse = colour * (1 - specular colour^2) * min((0.5 * N.L + 0.5)^2, 1)

- **Sharpness shapes only the highlight, for all four.** It is the fourth value of the light's direction and appears in one place: `power' = max(power * s / (0.01 * power + s), 1)`, the exponent of the highlight. The highlight's strength follows it too, by `0.125 * power' + 0.25`. Diffuse light never reads it.
- With the smoothest surface (power 8192) a sharpness of 0.3 caps the exponent at about 30, 1.9 at about 186, 10 at about 890 and 50 at about 3100. So DS3's 10 to 50 give small bright highlights on smooth surfaces, and 0.1 to 0.3 give wide weak ones. On rough surfaces there is little difference.
- **The local lights wrap round.** A surface facing away from one still gets light, and one at right angles gets a quarter of it. The sun and the second light stop at right angles.
- A local light runs only when its switch is on. The sun and the second light have no switch here.
- Each light is dimmed by the ambient occlusion picture by its own SsaoWeight: `1 + weight * (occlusion - 1)`.
- Only the sun is multiplied by the shadow picture.

## Effect sprites (GXFfxsoftTexture)

    rgb = (particle colour * texture rgb)^2 * colour scale
    alpha = particle alpha * texture alpha * depth fade * distance fade

- **Both games do this the same way.** Elden Ring's sprite shader has the same square, the same colour scale and the same blend types, then multiplies by its pre-exposure. So the port's thick haze is not a colour conversion problem (an earlier version of this page suggested it might be).
- In both, the square is taken of the colour divided by its length, times the length: `(c / |c| * texture)^2 * |c|`.
- Alpha is not squared.

## Fog (GXLightComposite, and the same code in the sprite shader)

    amount = saturate(max * (1 - 2^(-(dxz - start) * k)))
    target = FogCol * (1 + FogCol.w * (luma(scene) - 1))
    out    = lerp(scene, target, amount)

- dxz is the horizontal distance from the camera. `max`, `start` and `k` come from the fog parameters.
- A height fog follows, with an amount that is linear in height: `saturate(saturate((offset - y) * scale) * max)`, and its own colour.
- **This runs on the lit scene, before tone mapping.** It also applies to every effect sprite.
- The fog's target can follow the scene's own brightness, through FogCol.w. With w = 0 it is a plain colour.
- FogCol may already have been converted by the CPU, so a DS3 Fog-Color number is not necessarily the value in this formula.

# Elden Ring's side

From `/shader/gxrenderershader` and `/shader/gxffxshader`, disassembled with `dxcompiler`.

## Lamps (GXRend_TileBasedLighting)

    u     = d * w                      (w: the fourth value of the lamp's diffuse colour)
    k     = (1.4 / (u + 1.4))^2
    light = DiffColor * max((1 - k) * N.L + k, 0) * saturate(1 - d^2 / R^2) / (1 + 0.7 * u^2)

- A spot multiplies this by `1 - r^2` across its cone (DS3's: `(1 - r^2)^2`).
- **This is a light source with a size.** w is almost certainly 1 / Sharpness, which makes Sharpness the size of the source in metres. That step happens on the CPU and was not read. It fits every in-game test so far: 0.01 puts a light out, 0.25 to 1 are small pools, 20 stays even out to the radius.
- **Sharpness is an absolute size, so no single number can copy DS3's falloff.** DS3's curve depends only on d/R. The closest match is Sharpness = 0.28 * R:

| d/R | 0.1 | 0.25 | 0.5 | 0.75 | 0.9 |
|---|---|---|---|---|---|
| DS3, (1 - d/R)^2 | 0.81 | 0.56 | 0.25 | 0.06 | 0.01 |
| Elden Ring at 0.27 R | 0.90 | 0.59 | 0.22 | 0.07 | 0.02 |
| Elden Ring at 0.30 R | 0.92 | 0.63 | 0.26 | 0.08 | 0.03 |

- **DS3's own numbers are too small as well as too large.** A Firelink lamp with reach 12 m and Sharpness 0.5 gets 1% of its light at half its reach, against DS3's 25%. So the lamps that seemed right were far too weak.

## Baked light volumes (GXEnvMapRegion[Box][Diff])

Each volume is four textures, X, Y, Z and W. With a and rgb read as 0 to 1:

    coefficient = 2^(20 * (a - 0.5)) * 2 * (rgb - 0.5)          for each of X, Y, Z and W
    light       = max(n.x * X + n.y * Y + n.z * Z + W, 0)       (n: the surface normal in world space)
    out         = EnvColorConvert * (light * DiffuseColorScale) * PreExposure

- **Alpha is a logarithm.** It spans 20 stops: one byte step is 0.078 stop, a factor of 1.056. It is neither linear nor a 2.2 curve.

| alpha byte | 0 | 34 | 43 | 47 | 65 | 87 | 121 | 128 | 200 |
|---|---|---|---|---|---|---|---|---|---|
| size of the light | 0.0010 | 0.0062 | 0.0101 | 0.0126 | 0.0335 | 0.111 | 0.70 | 1.03 | 51 |

- So to write a coefficient c (r, g, b): size = the largest of |r|, |g|, |b|, alpha = (log2(size) + 10) / 20, rgb = 0.5 + 0.5 * c / size.
- **There is no division by pi and no spherical harmonics constant.** The four coefficients are used as they are, so they must already be the light a surface receives. The directional lights in the pass above are divided by pi; this is not.
- EnvColorConvert is a 3 x 3 colour matrix from the scene constants, DiffuseColorScale a number per region. Neither value is in the shader.
- **The texture is sampled one voxel off the surface**, along the normal, with ordinary filtering. The filter mixes alpha as stored, so in stops.
- **Blending between volumes:** each box is drawn as its own shape and outputs its light with a weight. The weight is a smooth step over the box's fade distance, from 0 at its faces to 1 inside, times a fade rate. Within one draw there is no mixing with other boxes. Further in than the fade distance the weight is 1, so with ordinary alpha blending the box drawn last wins there outright. The draw order and the blend state come from the CPU.
- A second variant of the shader, `[Lerp]`, mixes two sets of textures, which looks like the change between times of day.

**DS3's own volumes are linear.** GXEnvMapRegion_IvDiff reads plain numbers and does `max(dot((n, 1), coefficients), 0) * DiffuseColorScale * (1 - specular colour^2)`.

**What the port writes today** is alpha = sky alpha * (brightness / open sky)^(1/2.2). Read back with the real curve:

| map | open sky's alpha | its light in Elden Ring | DS3's open sky |
|---|---|---|---|
| Firelink m40 | 121 | 0.70 | 877 |
| Kiln m41 | 89 | 0.12 | 741 |
| Farron m33 | 87 | 0.11 | 628 |
| High Wall m30 | 43 | 0.010 | 625 |
| Cathedral m35 | 42 | 0.0096 | 348 |

DS3's skies are within a factor of 3 of each other, the port's within a factor of 70. Inside one map the dim places are too dark against its sky: 0.078 of open sky at Firelink's bonfire comes out as about 0.011.

## Directional lights (GXLightAcc_DDirLight1)

    sun, second light:   diffuse = colour * saturate(N.L) / pi
    local lights:        diffuse = colour * min((0.5 * N.L + 0.5)^2, 1) / pi

- **The local lights wrap round exactly as in DS3.** So do their switches and the ambient occlusion weights, one per light.
- **Elden Ring divides all four by pi, DS3 does not.** Elden Ring's lamps (above) are not divided by pi. So for the same numbers, a directional light is about 3 times weaker against a lamp in Elden Ring than in DS3, unless the CPU multiplies one of them first. That was not read; a frame capture would show it.
- DS3 also takes off the part of the light that goes into reflections, `1 - specular colour^2`. Elden Ring's pass doesn't.
- Sharpness is used only in the highlight here too, as `1 - 0.075 / sharpness`: a source size, as with the lamps.

## Fog (GXVolumetricFog_WriteInScattering, _SolveVolumetricFog, _SceneComposite)

    density = FixedDensity + height fog + fog volumes
    height fog = HeightFogDensity * exp(-k * h)              (h above the offset; 2 - exp(-k * |h|) below it)
    T      = exp(-sum of density along the view depth)
    light  = sum of density * T * (sky light + sun light) * start fade * PreExposure
    out    = scene * T + light

- **Sky light is one constant colour** (AmbientColor, from SkyColor), dimmed only by its own height setting. The shader does not multiply it by baked light, the sky or anything about the place. A difference between places has to come from the CPU's AmbientColor, from PreExposure, or from density.
- Fog so thick that nothing shows through is AmbientColor * PreExposure.
- Sun light is `(Direct * (0.5 + 0.5 cos) + Opposite * (0.5 - 0.5 cos)) / 2 pi`, with cos the angle between the view and the sun, times the shadow picture.
- Past FarDepth the fog goes on to FogEndDepth when the shader's EnableAnalyticalFog constant is on, and stops when it is off. **That constant is not the draw param of the same name:** on the High Wall, with the draw param off and FarDepth at 140, raising FogEndDepth from 140 to 2000 took the far sea from 0% to 100% fogged (reports/night-1129, game 3). So the game turns it on by itself there. The frame captures should show when.
- The whole thing is added to the lit scene before tone mapping, as in DS3.

**Both games' fog is an exponential in distance**, which makes DS3's portable by formula. DS3 has `amount = max * (1 - 2^(-k * (d - start)))`. With `max` at 1, Elden Ring's FixedDensity = k * ln 2 with the start distances at `start` gives the same curve. Below 1, Elden Ring can match its start and its ceiling by ending the fog early: density = max * k * ln 2, and the end at `start - ln(1 - max) / density`. One difference stays: DS3 measures horizontal distance, Elden Ring view depth.

## Reflection cubes (GXEnvMapRegion, specular; 2026-12-24)

g is the surface's gloss (0 to 1), N its normal, V the way to the camera, R the reflected direction.

| | DS3 (`GXEnvMapRegion`, `_Pcc`) | Elden Ring (`[Box][Spc...]`, then `GXLightDeferredAOWithSsr`) |
|---|---|---|
| cube level | min(6.5 * (1 - g), **6**) | M * (1 - g), with M = `g_envMapMipmapLevelNum0`, set by the CPU |
| scale | `g_envMapColorScale` (CPU) | `g_envMapColorScale` (CPU) * light ratio * colour matrix (CPU) * PreExposure (CPU) |
| surface | F0 + (1 - F0) * (1 - N.V)^5 * g^2, with F0 = the G-buffer's specular colour squared | F0 * A + B, with A and B from a table by N.V and g, and F0 = 0.04 mixed to the surface colour by metalness |
| edge | times saturate(1 + R.N)^2 | nothing of the kind |
| screen reflections | not in this pass | mixed in over the cube, by their own weight |
| ambient occlusion | not in this pass | multiplies the result |

- **The light ratio (Elden Ring only).** The cube is made brighter or darker to follow the baked light at the spot: the luminance of the light
  volume there in direction R / 2, divided by a reference luminance in the same direction, `g_ivShLuminance0` (CPU). It is off when that constant's
  fourth number is 0. **So wrong light volumes also make wrong reflections**, by the same factor, unless the switch is off for the port's boxes. The
  frame captures show its value.
- **The room's box.** Both games have variants with and without the correction (`Pcc`), and do it the same way: the ray is followed to the wall of an
  oriented box (its own matrices, separate from the box that decides where the region applies), and the cube is read from
  that point minus the capture origin (`g_envMapRegionPccOrigin`). If the hit point falls outside that box, the reflection is black but still
  covers what is under it. The CPU picks the variant.
- **Overlapping boxes.** The same as for the volumes, and the same in both games: each box writes its reflection with a weight, smoothstep(distance to the
  nearest face / fade distance) * `g_envMapFadeRate`. Inside the fade distance's reach the weight is 1. Boxes drawn later cover earlier ones. Order and
  blend state come from the CPU.
- Elden Ring's `[Lerp]` variants mix two cubes (two times of day).

**For porting DS3's cubes:** the level formulas agree when M is 6.5 and the cube has 7 levels, except that DS3 stops at level 6. The filtering of each
level is baked into the file, so whether DS3's level 3 is as blurred as Elden Ring's level 3 has to be checked on the files. DS3's own cubes hold no
light ratio, so they need the switch off or a matching reference.
