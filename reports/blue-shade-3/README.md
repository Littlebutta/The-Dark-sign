# BS3-1: where DS3's blue could come from (read-only data, 2026-12-23)

For the thread "Match DS3's blue shade, third start". No game run, no fix attempt. DS3 files read from Devin's DS3
install with SoulsFormats (SoulsFormatsNEXT); tools in `Work\loop\tools\lvtest` (`ds3gpdump`, `btlspot`) and
`Work\loop\tools\gidump` (`lmspot`).

## Short answer

- **Dominant Light tilt:** 13 of 111 DS3 draw param files tilt the dominant sharpness colour. Firelink (m40_00 0000
  and 0010) is the bluest: R/G/B 0.6/0.8/1.0 at RGB scale 1.2. Farron (m33_00 0000/0010) is cyan, 0.8/1.1/1.1.
  High Wall's base files are 1/1/1 (its 0100/0110 places are warm, 0.9/0.8/0.5); the Undead Settlement's base is
  1/1/1 (places 0020/0030 are 0.9/0.98/1). No file tilts the SH colour (SH R/G/B is 1/1/1 everywhere). 70 files have
  no Dominant Light group at all.
- **Lamps near the spots (corrected 18:20Z; the first version forgot DS3's map offset):** every spot has DS3 lamps
  within 25 m once the lamps are moved by the map offset, and they are blue fill lights: strength-weighted B/G
  1.11-1.37 and R/G 0.72-0.91 (Firelink 12 lamps, Farron 6, Kiln 2, High Wall 1, Cleansing Chapel 6, Rosaria 4, all
  in the main _0000 file the porter reads). These are the lamps the port writes as Elden Ring bake-only lamps, which
  never draw (see reports/btl-lights). So the lamps are a strong candidate for the missing blue.
- **Lightmaps near the spots:** DS3's first lightmap (dol_00) is grey (R = G = B within 1-2 %) at every spot, so it
  carries brightness, not the blue. The second (dol_01) is coloured but green-weighted (R/G 0.47-0.98, B/G 0.55-0.99,
  Flameless Shrine purple 1.66/1.74); the porter's notes already read it as an encoded term, not a colour image.
- **Port logs:** every main build (fo1, rv3, 15 maps) has "baked light: 0 meshes (0 vertices) carry DS3's
  lightmap". The lightmap-branch builds of 22 Dec (light1, light2: main + gi-env reading (now 51f623e on
  claude/lightmap-atlases) + atlases + grading) load them on all 15 maps, e.g. Firelink 1,484 meshes (373 per
  placement from atlases), High Wall 4,310. The 12-22 in-game A/B of those builds showed no visible change.
- So the blue most likely comes from the lamps (blue fill lights near every spot, not drawn in the port) and the
  draw params (Dominant Light tilt, hemisphere colours, colour grading), not from the lightmaps. The porter reads only
  "SH Color Scale" from Dominant Light.

## 1. DS3 draw params (`ds3-dominant-light.txt`, table `ds3-dominant-light-table.md`)

Every /param/drawparam/mAA_BB_SSSS.gparam.dcx of 27 map ids (all DS3 maps and DLC), sub ids 0000-3030 plus
0001-0003: 111 files. Each file's whole "Dominant Light" group with every value ID, plus LightSet "Directional Light
Hemi Color Up/Down" and "giOcclusionRate". The table shows value ID 0.

Files with a coloured dominant sharpness (R/G/B scale, RGB scale):

| file | R / G / B | RGB scale |
|---|---|---|
| m30_00_0100, m30_00_0110 (High Wall places) | 0.9 / 0.8 / 0.5 | 0.9 |
| m31_00_0020, m31_00_0030 (US places) | 0.9 / 0.98 / 1 | 1 |
| m31_02_0000 | 0.9 / 0.98 / 1 | 0.4 |
| m32_00_0000, 0010, 0110 (Archdragon) | 1 / 1 / 1.03 | 0.9 |
| m33_00_0000, 0010 (Farron) | 0.8 / 1.1 / 1.1 | 1 |
| m40_00_0000, 0010 (Firelink) | 0.6 / 0.8 / 1 | 1.2 |
| m53_00_0000 | 1 / 1 / 1.03 | 0.9 |

## 2. DS3 lamps within 25 m (`ds3-lamps-25m.txt`)

Centre = the spot's bonfire part in the DS3 MSB (world space). DS3 lamps are in the map's own space, so each is
moved by the MSB's MapOffset event first: world = RotY(degree) x p + position (as the porter does, MapNavmesh.MapOffset,
PR #187). Every .btl of the map is listed; the porter reads only the main _0000 file (the _0001 files hold the same
lamps here). For each lamp in range: name, file, distance, colour, strength, specular, radius, sharpness (falloff),
near clip, shadow, enabled, flicker. Also the three nearest lamps of each file and each file's directional light.

| spot | map offset | lamps within 25 m (main file) | strength-weighted R/G, B/G | nearest lamps |
|---|---|---|---|---|
| 4001950 Firelink | 28 deg, -203.6 7.3 33.5 | 12 | 0.91, 1.11 | 150,195,255 x1.4 r12 at 5.7 m; 255,231,209 x0.6 at 9.1 m; 164,198,255 x1.5 r8 (3) |
| 3301953 Farron Keep | -79 deg, -241.1 -236.6 -311.4 | 6 | 0.72, 1.37 | 127,195,255 x2 r8 at 5.0 m; 150,202,255 x1.5 at 8.8 m |
| 4101950 Flameless Shrine | 0 deg, 0 1500 0 | 2 | 0.90, 1.13 | 192,220,255 x2 r6 at 3.5 m |
| 3001950 High Wall | none | 1 | 0.80, 1.29 | Omni204 158,197,255 x1 r5 at 20.6 m |
| 3501950 Cleansing Chapel | 59 deg, -321.3 -198.6 -581.6 | 6 | 0.83, 1.31 | 255,198,157 x1 at 4.3 m; katota_inroomM 142,182,255 x1.5 (3) |
| 3501952 Rosaria | 59 deg, as above | 4 | 0.79, 1.33 | ??_NPC??_003 115,167,255 x3 r10 at 3.3 m; _005 131,189,255 x6 r16 at 18.2 m |

The files' directional lights differ: Farron "KeyLight" 177,186,203 (blue), Cathedral "KeyLight" 240,220,210 x2,
Firelink and Flameless "Direct001" white, High Wall "Direct002" 255,240,221.

## 3. DS3 lightmaps within 10 m (`ds3-lightmaps-10m.txt`)

Map pieces with g_DOLTexture1/2 whose vertices lie within 10 m of the bonfire part. Each such vertex is sampled at
its lightmap UV (uv index 1); pieces lit from DS3's atlases use the .btab corner (name + "_atlas{id:000}",
uv x scale + offset), as the porter's atlas code does. Whole-texture means of the same textures are given too.

| spot | pieces | dol_00 at vertices (R, G, B; R/G, B/G) | dol_01 at vertices | dol_00 whole texture | dol_01 whole texture |
|---|---|---|---|---|---|
| Firelink | 8 | 0.137 0.137 0.137; 1.00, 1.00 | 0.043 0.056 0.041; 0.76, 0.73 | 0.059 grey | 0.87, 0.78 |
| Farron Keep | 7 | 0.187 0.187 0.190; 1.00, 1.01 | 0.506 0.519 0.514; 0.98, 0.99 | 0.181 grey | 0.93, 0.86 |
| Flameless Shrine | 9 | 0.152 0.150 0.148; 1.01, 0.99 | 0.556 0.335 0.583; 1.66, 1.74 | 0.070 grey | 1.06, 1.12 |
| High Wall | 8 | 0.138 0.138 0.140; 1.00, 1.01 | 0.051 0.063 0.037; 0.81, 0.60 | 0.083 grey | 0.79, 0.56 |
| Cleansing Chapel | 13 | 0.043 0.043 0.042; 1.01, 0.98 | 0.091 0.102 0.068; 0.89, 0.67 | 0.040 grey | 0.77, 0.68 |
| Rosaria | 17 | 0.005 0.005 0.004 (see note) | 0.140 0.296 0.163; 0.47, 0.55 | 0.040 grey | 0.72, 0.67 |

Note: at Rosaria the big atlas-lit pieces (m000057) sample black, against a 0.040 whole-texture mean. Either the room
is that dark in DS3's bake or the atlas corner is read wrongly there; not checked further (read-only job).

## 4. Port log lines (`port-log-lightmap-lines.txt`)

Every "baked light" and "lightmap" line, per map, from the main builds fo1 (23 Dec 10:15 local) and rv3 (23 Dec
02:17), the lightmap-branch builds light1/light2 (22 Dec 06:03/06:28) and the atlas-cache build atc2 (22 Dec 07:45).
There is no "1.0.1107" log on this PC; the installed build is 1.0.1027 (9 Dec), and fo1/rv3 are the current main.

| build | meshes carrying DS3's lightmap |
|---|---|
| main (fo1, rv3), and atc1/atc2 | 0 on all 15 maps |
| light1 / light2 (gi-env + atlases + grading) | all 15 maps: Firelink 1,484, High Wall 4,310, US 2,902, PW 1,754, Lothric 4,943, Farron 4,047, Cathedral 3,063, Irithyll 2,984 (all 15 in the table at the top of the file) |
