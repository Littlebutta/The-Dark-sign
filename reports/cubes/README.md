# Both games' reflection cubes (map-diag cubes, 2026-12-24)

`cubes.txt` and `cube-places.tsv` are the reports of `map-diag cubes` at 94ef6e8 (branch claude/project-thread-7hdv48). The tool only reads both
games' archives.

**DS3's cubes were not where the tool looked.** `gi_env_mXX.tpfbhd` holds only lightmaps. The cubes are in `/map/mXX/mXX_envmap.tpf.dcx`, named
`mXX_YY_GILMnnnn`, with nnnn the environment point's number:

| area | cubes | | area | cubes |
|---|---|---|---|---|
| m30 | 89 | | m38 | 18 |
| m31 | 36 | | m39 | 25 |
| m32 | 43 | | m40 | 14 |
| m33 | 34 | | m41 | 6 |
| m34 | 24 | | m45 | 57 |
| m35 | 22 | | m50 | 32 |
| m37 | 39 | | m51 | 54 |

- All are BC6H (DXGI 95). 453 are 128 px and 40 are 256 px. 443 have 7 levels, and 50 of the 128 px ones have 8.
- DS3's shader reads level min(6.5 * (1 - gloss), 6), so 7 levels are what it uses.

**What the comparison says**
- Elden Ring's cubes and volumes agree with each other: in Stormveil the volume's light at a cube's place is 0.98 of the cube's mean (median of 124).
- DS3's cubes and its probes do not line up under the tool's reading: the direction agreement is near 0 on every map, and the best turn differs from
  map to map. So the axes, the probe layout or the pairing of points is not understood yet, and the "probes over cube mean" ratios
  (medians 142 to 8660) should not be used as a scale.
