# Night 11-29: read-only dumps (vanilla fog, cutscene map rows, HitParts, built mod collisions)

Files only: no game, launcher or rebuild was run; nothing under Mods, Saves or the game folders was changed.
Tool: `tool/Program.cs` (scratch project `Work\scratch\night1129`, built on the porter's GameArchives / ParamStore and SoulsFormats; param field names from Paramdex).

## Summary

1. **Dump A, coverage** (`er-volfog.tsv`, `er-volfog-summary.txt`): 446 vanilla gparam files read, none failed. 342 have VolumetricFog values (846 file x ID rows); 104 have an empty VolumetricFog group (m10_00_0100/0400/0500/0600, m30_00_0100/0900 and others, listed in the summary). m30_10_0000, m31_00_0000, m31_05_0000 and m32_00_0000 do not exist in vanilla: the only m30-m32 files are m30_00_NN00.
2. **Dump A, how the colours work**: SkyColor, DirectColor and OppositeColor are 4 numbers: red, green, blue (0..1) and a 4th number that is the strength. A row can hold several time-of-day values; the TSV shows all of them joined by `|`, the min/median/max use the first.
3. **Dump A, all files**: FixedDensity is 0 in 592 of 846 rows (median 0, max 0.3). Sky strength median 0.3 (max 16), DirLight Direct strength median 1 (max 5), Opposite median 0.5. HeightFogDensity Scale median 0.004. AbsorptionScale is (0,0,0) in 839 of 840 rows. LocalLightScale is 1 in 780 of 840. EnableAnalyticalFog is off in 561 of 840. FarDepth is mostly 2000 or 200; FogEndDepth mostly 0 or 2000-4000.
4. **Dump A, indoor / cave / underground**: vanilla keeps the sky light weak and leaves fixed density at zero. Sky strength: m10_00_0000 0.05, m12_01 0.02, m12_03 0.01, m35_00 0.08, m14_00 0.18, m18_00 0.2, m34_10 0.05-0.1; brighter ones are m13_00 0.4, m16_00 0.6, m30_00_0000 0.4. DirLight Direct strength ranges 0 (m12_01, m35_00) through 0.05-0.3 (m12_03, m14_00, m10_00_0000, m18_00) to 0.8-1.6 (m13_00, m16_00, m12_02, m30_00_0000). FixedDensity is 0 in all of these except m12_03 (0.0001).
5. **Dump A, the catacomb/cave rows** (m30_00_0300/0400/0500): the only ones that use fixed density, 0.0015, with sky strength 0.06-0.1, DirLight a flat grey (0.502) at strength 0.5 both ways, FarDepth 160, FogEndDepth 0. m30_00_0200 has sky (0,0,0,0), grey DirLight at 1 and analytical fog on.
6. **Dump B** (`cutscene-mapid.tsv`): 102 CutsceneMapIdParam rows, all fields. Row ID = the cutscene (s10_00_0010 -> 10000010); PlayMapId = the map (10000000 = m10_00_00_00). 38 rows set HitParts_0, none set HitParts_1, 28 set RefCamPosHitPartsID.
7. **Dump C, what HitParts is** (`hitparts-check.txt`): **the digits of the collision's name.** HitParts 20000 = collision part `h020000` in the cutscene's map. Checked on all 50 distinct (cutscene, HitParts) pairs across the 49 vanilla cutscenes that have one: 50 of 50 match by name, 0 by InstanceID (it is -1 on those collisions), 0 by EntityID (0 on most). RefCamPosHitPartsID in the param is the same kind of number (1200 -> h001200).
8. **Dump C, where it sits**: HitParts is a parameter of a timeline in each cut (327 places), next to areaNo/blockNo/mapNo/altNo. Those four are -1 in every cutscene but s61_44_0000 (which names m20_01), meaning "the cutscene's own map" = the row's PlayMapId. The kind-237 resource `HitPartsSpecified_N` has no parameters of its own. The six detailed cutscenes (s10_00_0010, s10_00_0030, s14_00_0000, s11_00_0040, s12_01_0000, s13_00_0010) list each collision's name, InstanceID, EntityID and display groups; they all sit at position (0,0,0).
9. **Dump D, built mod** (`mod-m34_01-collisions.tsv`, `mod-hitparts-collisions.txt`): the Grand Archives slot m38_13_00_00 has 89 collisions and **h995000 is there**, at (-17.5, -3.56, -6.35), display groups word 3 = 0x20, Condition 69. Also there: h995020 in High Wall (m45_01_00_00, at origin), h010500 in Farron (m45_04_00_00, at -241.06 -236.62 -311.37, turned -79) and h008100 in the Painted World (m19_70_00_00, at origin).
10. **Dump D, port log** (`portlog-extract.txt`, from port-maps-20261128-064157.txt): boss arena lines, "72 DS3 cutscenes converted", every "cut offsets moved" line, and all lines for s34_01_0010 and s33_00_0010. Worth noting: the log says the cast left out h34_01_00_00_995000 and h33_00_00_00_010500 as "not placed on the map", yet both collisions are in the built slots' MSBs. So a HitParts value naming them (995000, 10500) would have a real part to point at.

## Files

| File | What |
|---|---|
| er-volfog.tsv | every vanilla gparam file and VolumetricFog value ID, all params as name=value |
| er-volfog-summary.txt | param lists, min/median/max for the 11 asked params, full lines for the indoor files |
| cutscene-mapid.tsv | CutsceneMapIdParam, all rows and fields |
| hitparts-check.txt | six cutscenes in detail, then the survey of all 49 with a HitParts value |
| mod-m34_01-collisions.tsv | every collision of the mod's Grand Archives slot |
| mod-hitparts-collisions.txt | the four single-line checks (h995000, h995020, h010500, h008100) |
| portlog-extract.txt | the asked lines of the newest port-maps log, with line numbers |
| tool/ | the source of the scratch tool that made these |
