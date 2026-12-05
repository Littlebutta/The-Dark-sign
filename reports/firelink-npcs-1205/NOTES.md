# firelink-npcs-1205: Firelink Fire Keeper / Yoel / Yuria evidence (read only)

Pulled 2026-12-05 on Devin's PC. Porter `origin/main` 6c252c4, Release build. Built mod = `TheDarkSign\Mods\ER` as it
stood at the time (port-maps run of 2026-12-05 13:53 to 15:20). Nothing was launched, rebuilt or written under
`Mods\ER` or the Steam folders.

## Files

| file | what |
|---|---|
| `ds3-talk-m40-t400120-t400150-t400140.txt` | DS3 talk scripts (Fire Keeper t400120, Yoel t400150, Yuria t400140) from `Work\extract\DS3\script\talk\m40_00_00_00.talkesdbnd`, as pseudo-code, then per script a table of every flag read / set and every SpEffect asked with f60, with group + state + the condition text. `arg[n]` flags are followed back to the literal values the callers pass. |
| `mod-talk-m45-t920400120-t922400150-t912400140.txt` | The same three scripts from the built mod (`Mods\ER\script\talk\m45_00_00_00.talkesdbnd.dcx`: t920400120 = Fire Keeper, t922400150 = Yoel, t912400140 = Yuria), same layout. |
| `map-diag-people-m40.txt` | `DarkSignPorter map-diag people m40_00_00_00` report (the whole report file; the m40 section is at the top). |
| `map-diag-object-events-m30-m40-m51.txt` | `map-diag object-events m30_00_00_00 m40_00_00_00 m51_00_00_00` report. |
| `mod-m45_00_00_00-events.txt`, `mod-common_func-events.txt` | Built mod event dumps, same layout as `reports/pull-1130` `m11_70-851-events.txt`. |
| `port-maps-log-lines.txt` | Lines of `Work\logs\porter-port-maps-20261205-135346.log` (newest port-maps log) containing bonfire / fog wall / ladder / people: / talk / player poses / roundtable (275 lines). |
| `dksign_testmenu-20261205-1613.log` | Newest `Saves\Default\ER\dksign_testmenu.log` (session 15:20 to 16:13 on 12-05). |
| `TalkDump/` | The small tool that wrote the talk and event dumps (uses the porter's `TalkPort.Parse`; SoulsFormats by JKAnderson, Meowmaritus, TKGP et al., soulsmods/SoulsFormatsNEXT; ESD opcode meanings after ESDLang by thefifthmatt; instruction names from DarkScript3's EMEDF). |

Talk function names in the dumps are only given where the porter already names them (f15 flag, f101 flag bits, f56
button area, f59 menu open, f60 speaker has SpEffect); everything else is `fNN` / `cBANK_ID`. Dialogue text is not
in these files (FromSoftware text); line IDs are TalkParam rows.

## Answers

### 1. What switches the Fire Keeper from "bring the coiled sword" to her normal lines

DS3 t400120 group 0x7FFFFFF6 is her greeting:

```
state 1: if f15(1002)==1 -> 8 ; if f15(1001)==1 -> 7 ; else -> 2           (1000/1001/1002 = her state: 1001/1002 later story states)
state 2: if f15(74000121)==1 -> 5 (line 12003100) ; if f15(74000100)==0 -> 3 (first meeting, line 12000000, sets 74000100) ; else -> 4
state 4: if f15(131)==0 -> 23 : line 12003200   = "produce the coiled sword at the bonfire" speech (TalkParam 12003200 -> msg 2003000)
         else           -> 15 : line 12000100   = normal "welcome home" greeting (msg 2000100), then her menu
```

So the switch is **DS3 event flag 131**. No DS3 event script (m40, common, common_func) and no DS3 talk script sets
131; it is set by DS3's engine. Every DS3 reader treats it as "Firelink's coiled sword is in, travel is open": the
bonfire talk t400000 only offers bonfire travel (c1_41) when 131 is on (group 0x7FFFFFF3 state 25), and Firelink's
fog-wall events 14005102 / 14005103 wait for it. (DS3 14005101, the coiled-sword thrust itself, sets 14000101 and
takes item 2137, not 131.)

In the mod 131 moved to **1031290080** (`ds3-flags-seed.tsv`). The mod's t920400120 has the same shape
(`if f15(1031290080)==0 -> coiled sword line`), and 1031290080 is only ever read: none of the 18 built event files and
none of the three talk scripts set it (searched every `Mods\ER\event\*.emevd.dcx`). The playtest log shows 74000100's
new flag 1031290183 turned on by m45 event 45005600 at load, so every greeting after the first goes state 2 -> 4 ->
coiled sword line. She can never reach her normal greeting / menu path through state 15.

The same unset flag also gates m45 events 45005102 (Firelink fog walls), 45005103 and 45005445 and one condition of
45005600 (all read 1031290080), so those wait forever too.

Other Fire Keeper reads, for completeness: 1000/1001/1002 (her state; set by mod event 45005600 and friends, seen in
the log), 50006020 (-> 1031290095, toggles in the log), 74000135..138 level-up handshake (in the mod the
"engine" flags 137/138 became literal 1 and f60(150)/f60(152) became 1 in group 0x7FFFFFE6, so level up is not
gated), 2051, 9300, 74000110/115/130/131/132.

### 2. What Yoel's script needs before it offers talk and "Draw out true strength"

DS3 t400150:

* **Any talk at all** - group 1 -> 0x7FFFFFF2: runs his normal loop (0x7FFFFFED -> 0x7FFFFFE8) only while
  **flag 1061** is on (both transitions of 0x7FFFFFF2 test `f15(1061)==0`, raw bytes checked, so with 1061 off it
  flips between the loop and the empty group every frame). 0x7FFFFFE8 state 5 calls 0x7FFFFFFF(button **6150**,
  flags **1075**, 6000, 6000, 6000, 6000): the talk prompt is reached only when at least one of those flags is on
  (`state 3: if any flag==1 -> 2; state 2: if all ==0 -> 1; if f56(6150) -> talk`). 6000 is turned OFF by DS3
  common event 701, so in practice **1075 must be on**.
* **"Draw out true strength"** (menu entry 3, text 15005020, group 0x7FFFFFEF state 11): added with c5_19 only when
  `f45(34,0,5)&&f45(31,4,0) || f45(34,0,4)&&f45(31,4,2) || f45(34,0,3)&&f45(31,4,6) || f45(34,0,2)&&f45(31,4,12) || f35()==8`
  (f45 = a player-status compare; status 34 matches DS3's "remaining Yoel level count", see below). Picking it:
  if flag 2051 or f52() -> refusal line 13005000; else line 15001600/15001500, then wait until 74000432 and 74000433
  are off, set 74000430, group 0x7FFFFFEE: wait for **f60(150)** (speaker has SpEffect 150, his talk pose) -> set
  74000431 -> wait for **74000432 and 74000433** (DS3 common events 20006005/20006006 handshake, passed in by m40
  event 0 lines 203/204) -> c1_107 opens menu 17.
* In the mod (t922400150): flags are moved (1061 -> 1030290194, 1075 -> 1030290208, 2051 -> 1031290081, 6000 ->
  1031290805, action button 6150 -> 6000), f31() became 0, f60(150) and the 432/433 handshake became literal 1,
  c1_107 became Elden Ring's level up c1_31 (menu 10).

**Why he never talks in the mod: the event that sets 1061 and 1075 is not in the built m45_00.** DS3 m40 event 50
line 9 starts 14005740 (Yoel 4000730) - it sets 1075 at first load and moves 1060 -> 1061 (Yoel at Firelink) etc.
In the mod's m45_00 event 50, line 9 is `1001[00] (0)` (no-op) and there is no event 45005740. The only mod events
that set 1030290194 / 1030290208 are in **m45_02_00_00** (event 45025600, a different map's copy), so at Firelink
nothing turns them on. The playtest log never shows either flag.

### Yuria (t400140), same cause

DS3 m40 event 50 line 13 starts 14005520 (Yuria 4000750: sets 1055 / 1040, then 1041/1042/1044/1045 transitions).
In the mod that line is also `1001[00] (0)` and 45005520 is absent (45005521 is present). Her script reads 1041-1043,
1055-1058, 74000600-623 and more (table in the talk dump); her state flags never get set at Firelink.

### Root cause of the two dropped events (systemic)

Both DS3 14005520 and 14005740 use **4[26] "IF Player Remaining Yoel Level Count"** (DarkScript3 ds3-common EMEDF;
14005520 lines 15 and 31, 14005740 line 19). Elden Ring's EMEDF has no 4[26]. `EventPort.ConvertEvent`
(EventPort.cs ~line 897-903) drops a whole event when a condition (bank < 2000) has no Elden Ring form and is not on
the `AssumedMet` list, and `Convert` then no-ops the lines that start it. Every other instruction of both events
converts (checked against er-common EMEDF). The port-maps log does not name the dropped events. Fix direction (not
done here): treat 4[26] like the other DS3-only conditions (a fixed answer in its group, as `Constant()` /
`AssumedMet` do), or report dropped events by ID so this shows in the log. The Yoel-level count is also what
t400150's `f45(34, ...)` reads.

## Side notes

* `map-diag people`: the mod's NpcParam row names for the placed Firelink people are Elden Ring names
  ("[DS3 person] Tanith...", "Sir Gideon Ofnir...", "Millicent"...) although the rows are DS3's; cosmetic, only in
  the row name column.
* DS3 TalkParam rows of the Fire Keeper themselves carry SpEffect 151/150 and animation 20002/20009 per line
  (read from DS3 TalkParam locally, not committed).
