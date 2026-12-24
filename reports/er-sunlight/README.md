# What multiplies the sun in Elden Ring, and what a material can do about it (2026-12-24)

Read from the port's own frames (light version E at Firelink 4001950 heading 0 and Halfway Fortress 3301950 heading 0) with RenderDoc. Formulas only.

- **Sun** = colour x N.L / pi x sun shadow x (1 + W0 x (occlusion - 1)). No light volume value is in it.
- **Sun shadow** = the shadow boxes' result alone (FC_ShadowColor 1 1 1 uses it fully).
- **Occlusion** = min(screen occlusion, material occlusion). W0..W3 = the light set's four occlusion weights (FC_SsaoWeight; 1 0 0.65 1 at Firelink).
- **Material occlusion** = alpha of the second G-buffer target (SV_Target1.w). In M[AMSN_V] it is the red of vertex colour 1, passed through; an instance value
  replaces it when FC_AlphaRef.z is not 0. Characters multiply it with their own value.
- The second directional light has no shadow (weight W1), the third is a soft one-sided light, (0.5 N.L + 0.5)^2 (weight W2).
- Lamps and baked light are multiplied by the occlusion fully, without a weight.
- Which light set lights a pixel: alpha of the third G-buffer target x 255.

Firelink floor pixel (600, 950), light before albedo: second light 0.0030 0.0046 0.0077, lamps 0.0110 0.0174 0.0284, baked light under 0.00003, sun 0.

Sun shadow boxes in the High Wall frame (3001950 heading 0): 61, 305, 1716 and 5467 m across, 4.1 to 9.5 km deep; map pieces cull their back faces there.

Scripts (RenderDoc Python API, MIT, Baldur Karlsson): `Work\loop\tools\rdhaze` erpix.py, dis.py, gbufao.py, vsao.py, shadow.py; `tools\Cascade.py`.
