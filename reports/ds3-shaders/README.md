# What DS3's own shaders do with lamps, effects and fog (2026-12-24)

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

**What this means for the port:** it copies DS3's Sharpness into Elden Ring's field of the same name. The porter's notes read that field as `(1 - d/R)^(1/sharpness)`. If that is right, 0.5 gives exactly DS3's curve and 20 gives an almost even light out to the radius. That fits what we see: lamps look right at Firelink and Farron (0.5) and flood Lothric Castle's hall (20). Elden Ring's side is not confirmed yet.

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

- **DS3 squares the colour.** The numbers in an effect file are screen-like values, and the shader turns them into light with a power of 2.
- The Cathedral haze is 0.51 0.745 1 in the file, so DS3 draws 0.26 0.56 1. If Elden Ring uses the number as it is, it gets twice the red and a third more green: brighter and greyer.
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
