# Dreg Heap load hang, bisect (2026-11-30, content 1.0.839 / main 63246a2)

## Result

**The hang comes from the map script, and specifically from #374.** The death-rule commit adds five broken
"Initialize Event" lines to event 0 of `m11_70_00_00.emevd.dcx`:

```
229: 2000[00] (15005960, 0) hex 08F9E40000000000
230: 2000[00] (15005961, 0) hex 09F9E40000000000
231: 2000[00] (15005962, 0) hex 0AF9E40000000000
232: 2000[00] (15005963, 0) hex 0BF9E40000000000
233: 2000[00] (15005964, 0) hex 0CF9E40000000000
```

Each line is 8 bytes instead of 12. The slot argument is missing, so the game reads the DS3 event ID as the slot and
**0 as the event to start**: event 0 starts event 0. The game then loops at map load. This matches the thread spinning in
eldenring.exe+588F03 and the window that never responds. The five death-rule events themselves
(1030299024 to 1030299028) are never started, because their init lines point at event 0. Their IDs were also never remapped (the
15005960 to 15005964 values are still DS3 IDs), since the converter remaps arg 1 and here the ID sits in arg 0.

## Tries (F1 > DS3 run > The Dreg Heap > Warp here, fresh game each time, god mode on)

| Try | m11_70 emevd | m11_70 msb | Result |
|---|---|---|---|
| before (slot 5f) | as built | as built | **hangs** (3 of 3: Fight x2, Warp here x1) |
| A | as built minus the 5 death-rule events (1030299024 to 1030299028) and the 5 init lines above (EvTool drop) | as built | **loads** in about 35 s, both boss bars (Demon in Pain, Demon from Below) up, see `A-no-death-rules-loads.jpg` |
| A2 | as built, with **only the 5 init lines** removed (all 79 events kept) | as built | **loads** in about 35 s, see `A2-only-bad-init-lines-removed-loads.jpg` |
| B, C | not needed | | |

A2 shows that the broken init lines alone cause the hang. The death-rule events can stay in the file.

DLL log for try A (try A2 is the same):
```
08:32:56 menu: mouse down on Warp here (The Dreg Heap)
08:32:57 menu: mouse up on Warp here (The Dreg Heap)
08:32:57 maps: warp to The Dreg Heap (m50_00_00_00 as m11_70_00_00), request flag 1039292213
08:32:57 ds3 run: set request flag 1039292213
08:33:00 ds3 run: request flag 1039292213 cleared by the event after 3844 ms
```

## Where it comes from (porter)

`Porter/src/DarkSign.Porter/Maps/Ds3DeathRules.cs`, `AddTo`, at 63246a2:

```csharp
constructor.Instructions.Add(new EMEVD.Instruction(2000, 0, 0, (uint)e.ID, 0u));
```

The written bytes (`eventId, 0`, 8 bytes) suggest the leading `0` binds to an overload's layer parameter rather than to the
args. The constant `0` converts implicitly to `uint`, so `Instruction(int bank, int id, uint layer, params object[] args)`
wins over the plain `params object[]` overload. The slot is lost, and the event ID becomes arg 0. The other lines the porter
builds are not affected; line 230's `(sbyte)0`, for example, has no implicit conversion to `uint`. A systemic fix:

- Pass the args as an explicit `object[]` (`new EMEVD.Instruction(2000, 0, new object[] { 0, (uint)e.ID, 0u })`), or build
  them with a typed helper, everywhere the porter builds a `2000[00]` line.
- Add a port check (MapPortChecks) that fails any map script where event 0 has a 2000[00]/2000[06] line whose event-ID
  argument is 0 or not an event in the file. That would have caught this as a FAIL in `darksign_maps_check.txt`.

Note: in event `1030299025` the 11700801 (Demon in Pain) rule falls through to animation 20003 (Demon from Below's
revival) when 700015045 is gone. That copies DS3's own if-chain, so it is expected, but it is worth looking at during the
fight test.

## Death-rule events as built (from m11_70-events.txt)

```
event 1030299024 rest Restart  (8 instr)
    0: 4[14] (0, 11700801, 5, 1, 0, 1065353216)      HP <= 1
    1: 4[05] (0, 11700801, 700015205, 0, ...)         no UNABLE_DEAD
    2: 4[05] (0, 11700801, 700015202, 0, ...)         no HU_DONE
    3: 4[05] (0, 11700801, 700015200, 1, ...)         CRIMSONBAT
    4: 4[05] (0, 11700801, 700015204, 1, ...)         DEAD
    5: 4[05] (0, 11700801, 700015201, 1, ...)         HU
    6: 4[05] (0, 11700801, 700015045, 1, ...)         BEAM
    7: 2003[18] (11700801, 20002, 0, ...)             revival anim 20002
event 1030299025 rest Restart  (11 instr)            11700801, HU without BEAM -> 2003[18] 20003
event 1030299026 rest Restart  (14 instr)            11700801, not HU -> 2004[12] immortality off, 2004[04] force death
event 1030299027 rest Restart  (7 instr)             11700802, HU -> 2003[18] 20003
event 1030299028 rest Restart  (10 instr)            11700802, not HU -> 2004[12], 2004[04]
```
The full dump of every event is in `m11_70-events.txt`, one line per instruction.

## Method, files, housekeeping

- Tool: `tools/EvTool.cs` (in the PC's `Work\scratch\demon-1130\EvTool`). It reads and writes EMEVD with SoulsFormats (soulsmods
  SoulsFormatsNEXT: JKAnderson, TKGP, Meowmaritus et al.), Oodle read in place from the ER game folder. `dump` writes one line per
  instruction. `drop` removes events, their init lines, and any event-0 line that starts event 0, keeping DCX_KRAK.
  `tools/Bis.ps1` is the warp-test runner (it reuses the triggers-1130 / demon-1130 helpers).
- Backups with SHA-256 are in `Work\scratch\demon-1130\bisect\hashes.txt`: the save + .bak, GraphicsConfig.xml, the m11_70 emevd and the m11_70 msb.
  All five were restored and **all five hashes match**. The msb was never swapped.
- I did not press PLAY or Rebuild, and wrote nothing in the Steam folder. No game, me3, launcher, porter or input-script process is left running.
