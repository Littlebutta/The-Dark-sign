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
