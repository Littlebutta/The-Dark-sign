# Enemy glitch round 6: Ariandel chapel Corvians, content 1.0.831 (2026-11-30)

I tested the installed content 1.0.831 (with #357), with no rebuild or update. The game ran 01:09-01:16 local, 7 minutes in all. The only mod file I changed was the m19_70 map, as a temporary test edit, and I restored it afterwards.

## Method
- MsbPlace moved the map-warp landing point `c0000_9990` in `m19_70_00_00.msb.dcx` from (-239.94, 27.38, -230.08) to the chapel (49.1, -63.72, -328.9, rotY -53).
- The save starts in m19_70, and Ctrl+Shift+4 alone does nothing there (round 5). I warped Ctrl+Shift+2 (High Wall) and then Ctrl+Shift+4. The map reloaded from disk and **I landed at the chapel**, so this works.
- Next I moved the point to (19.5, -63.6, -334.5) next to Corvian Knight 19700401 and did the same 2 then 4 warps. This was also a clean landing.
- God mode was on. Look-At sequence: a shot straight ahead, left and right; walk 1.5 s; lock-on; walk 1.2 s; 3 light and 3 heavy attack inputs. ChrProbe ran 3 to 4 times per spot.

## Chapel Corvian Villagers (19700414/417/420/421/432/433, NpcParam 71400005, SpEffect 700005404)
- **All six loaded and are alive at hp 259/259.** Every probe shows the resident SpEffect **700005404**.
- **They get up, move and attack.** Between probes, every one of them changed position by 2 to 5 m. For example, 19700420 went from (8.8, -3.0) to (5.2, 1.3) and 19700432 from (0.7, 4.7) to (0.7, -2.6). Their positions are the probe's local frame.
- In the lock-on, attack and end shots, several Corvians crowd the player with arms raised. Blood spray is on the player and on the snow, and the player's HP bar drops and refills (god mode). So they are attacking. In round 2 (1.0.753), one Corvian stood hunched next to the player without reacting (BEFORE column of the sheet).
- My attack inputs still don't swing (known), so the Corvians' HP stayed at 259.
- **Pose before approach: not seen.** The landing shot faces the rocks, with the chapel group behind or beside the camera. By the first shot that shows them (lock-on, about 4 s in), they were already up and fighting. I can't say whether they start in the DS3 kneel/pray or in a twisted rest pose.
- **Anim read:** `a 43000` for all six in every probe. As established in round 3, that is the always-on BasisAnim layer, so it says nothing either way. The probe's second field read `3145776` for 414, `0` for 432 and `-1` for the rest. I did not see 1000700 or 700.
- Some of the bodies on the ground in `r6-corvians-end.jpg` are crumpled shapes lying flat. I can't tell from the shot whether they are Corvians in a lying pose or dead branches.

## Corvian Knight 19700401 (NpcParam 71390002, 700005404)
- Loaded at hp 687/687, with anim **1030001** in every probe. That is the a001 section (offset 1 from 5404) of move 30001. **It did not move** at either spot. Its position stayed fixed (-35.4, -9.8 from the chapel spot; -3.4, -9.8 from the knight spot, about 7.7 m from the player).
- At the knight spot, the camera faced away and a wall blocked the view (`r6-knight-spot.jpg`), so **I didn't get it in a shot**. I don't know what 30001 shows as a pose, or whether a001_030001 exists for c7139. The next check is EGProbe `tae ... c7139 1030001 30001`, run offline.
- ChrProbe also lists a second 19700401 object with NaN position. It is a different object type (vt +2A607A8), not a character, so you can ignore it.

## Files (round6/)
- `before-after-chapel.jpg`: BEFORE 1.0.753 (round 2, pw shots) / AFTER 1.0.831, at the same landing point after the same inputs.
- `r6-chapel-land.jpg`, `r6-corvians-close-in.jpg`, `r6-corvian-attacks.jpg`, `r6-corvians-end.jpg`, `r6-knight-spot.jpg`.

## Safety
`backup6` holds the save pair, the Saves GraphicsConfig.xml and the as-built `m19_70_00_00.msb.dcx`, with SHA-256 in `hashes.tsv`. There is no %APPDATA% GraphicsConfig on this PC. End6 restored all of them: **4 files, 0 mismatches**. Elden Ring is closed, F7Block is stopped, and no input scripts are running. Scripts: `Work\scratch\enemy-glitch-1129\EG6.ps1` and `Run6.ps1`, log `run6.log`.

## Next
- Look at the knight: turn the camera toward it, or put the point east of it facing west, and check the c7139 TAE for 1030001/30001.
- For the pose before aggro, the landing needs to face the chapel. Use a rotY of about +127 instead of -53, or take one turn shot before anything else.
