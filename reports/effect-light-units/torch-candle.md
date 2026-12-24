# The ported torch light f900800022 (lights its wall) beside the ported candle f900839010 (doesn't), build b1224

`*` = differs.

| | field | torch 900800022 | candle 900839010 |
|---|---|---|---|
|  | adaptationExponent | 1 | 1 |
|  | asymmetryParam | 0.75 | 0.75 |
| * | diffuseColor | Linear 0: [1, 0.6275, 0.3529, 0] | 5: [1, 0.6275, 0.3529, 0.0392] | [0.47059, 0.31373, 0.19608, 0.03922] |
|  | diffuseMultiplier | 100 | 100 |
| * | fadeOutTime | 5 | 1 |
| * | flickerBrightness | 0.875 | 1 |
| * | flickerIntervalMax | 0.5 | 1.1 |
| * | flickerIntervalMin | 0.25 | 1 |
|  | jitterAcceleration | 1 | 1 |
| * | jitterAndFlicker | true | false |
|  | jitterX | 0 | 0 |
|  | jitterY | 0 | 0 |
|  | jitterZ | 0 | 0 |
| * | maxViewDistance | 0 | 80 |
|  | phaseFunction | true | true |
| * | radius | 5 | 2 |
|  | separateSpecular | true | true |
| * | shadowDarkness | 1 | 0.8 |
|  | shadows | false | false |
| * | specularColor | Linear 0: [1, 0.6275, 0.3529, 0] | 5: [1, 0.6275, 0.3529, 0.1176] | [0.47059, 0.31373, 0.19608, 0.23529] |
|  | specularMultiplier | 100 | 100 |
|  | type | 609 | 609 |
|  | unk_ds3_f1_0 | 1 | 1 |
|  | unk_ds3_f1_1 | 0 | 0 |
|  | unk_ds3_f2_0 | 0 | 0 |
|  | unk_ds3_f2_12 | 1 | 1 |
|  | unk_ds3_f2_15 | 0 | 0 |
|  | unk_ds3_f2_16 | 2 | 2 |
|  | unk_ds3_f2_17 | 1 | 1 |
|  | unk_ds3_f2_18 | 0 | 0 |
|  | unk_ds3_f2_19 | 0 | 0 |
|  | unk_ds3_f2_20 | 0 | 0 |
|  | unk_ds3_f2_21 | 0 | 0 |
|  | unk_ds3_f2_22 | 100 | 100 |
|  | unk_ds3_f2_23 | 0 | 0 |
| * | unk_ds3_f2_3 | 0.5 | 0.001 |
| * | unk_ds3_p1_3 | 0 | 1 |
|  | unk_ds3_p1_4 | 1 | 1 |
|  | unk_ds3_p1_5 | 1 | 1 |
|  | unk_ds3_p1_6 | 1 | 1 |
|  | unk_ds3_p1_7 | 10 | 10 |
|  | unk_ds3_p1_8 | 10 | 10 |
|  | unk_ds3_p1_9 | 10 | 10 |
| * | unk_ds3_p2_0 | 1 | 0.25 |
|  | unk_ds3_p2_1 | 1 | 1 |
|  | unk_er_f2_29 | 1 | 1 |
|  | unk_er_f2_30 | 1 | 1 |
|  | unk_er_f2_31 | 1 | 1 |
|  | unk_er_f2_32 | 0 | 0 |
|  | unk_nr_f2_33 | 0 | 0 |
|  | unk_sdt_f2_25 | 0 | 0 |
|  | unk_sdt_p2_2 | 1 | 1 |
|  | volumeDensity | 0.5 | 0.5 |

Where the light sits in its effect: the torch's under four nodes, the first of type 2002 (levels of detail by distance), at the effect's own point. The candle's beside the
flame's nodes under one plain node, **0.25 m above the effect's point**. Node settings (life time, delay, emitter, no force) are the same.

What could keep the candle dark, by the file alone: its light is steady where the torch's rises from 0 over 5 s and flickers; its colour squared is 0.22 of the torch's; its reach is
2 m, not 5; its source size is 0.25 m, not 1; `unk_ds3_p1_3` is 1, not 0; it has a view distance of 80 m, the torch none. None of these alone explains "nothing".
Question A (is the light in the game's own list?) decides which way to look.
