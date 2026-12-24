# RenderDoc capture of the Painted World grey block (slot 6g, 2026-11-30, content 1.0.851)

**Result: no capture.** With RenderDoc loaded, Elden Ring never got past renderer start-up. I stopped after two tries, per the two-attempt rule. No draw-call facts were collected.

## RenderDoc install
- Source: https://renderdoc.org/builds -> `https://renderdoc.org/stable/1.47/RenderDoc_1.47_64.zip` (latest stable, Windows 64-bit portable). The `.sig` file was downloaded too.
- Zip: 101,729,763 bytes, SHA-256 `b51712e58d40066b34ca30c7869d15f72e4b5c001b2d92232f6783a636d5a3c1`.
- `renderdoc.dll`, `renderdoccmd.exe` and `qrenderdoc.exe` have valid Authenticode signatures from "Baldur Scott Karlsson" (RenderDoc's author).
- Unzipped to `Tools\renderdoc\RenderDoc_1.47_64\`. Nothing was installed system-wide. Credit: RenderDoc, Baldur Karlsson, MIT licence.

## What I tried
Both tries loaded `renderdoc.dll` as the first `[[natives]]` entry, in a copy of the me3 profile (`Work\scratch\pw-tower\darksign-er-rd.me3`). The launcher's own profile was not changed. GraphicsConfig RaytracingQuality was set to DISABLE for the run, then restored. Runner: `Work\scratch\pw-tower\rd.ps1`, logs `rd.log` and `rd2.log`.

| Try | Boot handling | Outcome |
|---|---|---|
| 1 | Usual Start-Night timing (45 s, then Enter x5), up to 3 boots | renderdoc.dll was in the process every time and the game process ran (the test-menu DLL logged its flag checks), but the game window never took the foreground. ER-Input refused every key: "not in the foreground". |
| 2 | One boot, waited 11 min. While the process stayed responsive, it re-tried focus + Enter every ~10 s | Same: 79 refused key sends over 11 minutes. The game never reached the title screen. |

RenderDoc's own log (`%TEMP%\RenderDoc\RenderDoc_app_2026.11.30_12.00.45.log`, 40 lines) shows:
- Both D3D12 devices were created and hooked (RTX 4070 Ti SUPER, driver 32.0.16.1742). "Clamping raytracing tier support".
- One frame capturer (window/swapchain) was added and then removed ("Removed active window") 1 s after start. That is the short-lived early swapchain, probably the test-menu DLL's overlay probe.
- After `CheckFeatureSupport(FORMAT_SUPPORT)` at +10 s, the log stops. No swapchain was created for the real game window, and nothing was presented. The process kept running and stayed responsive, so it was a stall, not a crash.
- Two "Stream created with invalid file handle" errors at device creation (GPU readback window).

## Likely causes (not tested)
1. The test-menu DLL's D3D12/DXGI present hook and RenderDoc's wrapping conflict at start-up (the early swapchain that was added and removed).
2. ER's renderer start-up does something RenderDoc stalls on: NvAPI calls (RenderDoc disables NvAPI and logged "NvAPI disabled" warnings), or a feature query result it does not expect.

## Suggested next steps (one per slot)
- Load RenderDoc through me3 **without** `dksign_testmenu.dll` (saveredirect only), and boot to the title screen. If the title appears, cause 1 is confirmed. Warping then needs another way, such as a save already standing in the Painted World.
- Or use `renderdoccmd capture --opt-hook-children` on me3.exe instead of the native-DLL route.
- Or use a different D3D12 capture tool (Microsoft PIX, or NVIDIA Nsight Graphics) that handles NvAPI games.

The analysis script for a successful capture is ready: `Work\scratch\pw-tower\rdtool\survey.py`. Run it with `qrenderdoc --python`, env `RDC`, `PX`, `PY` and `OUT`. It lists render targets and runs pixel history on every full-screen target at the block pixel.

## Restore
Backup in `backup-6g\` (ER0000.dksign + .bak, GraphicsConfig.xml) with SHA-256 in `hashes.txt`. After each try all 3 were restored and checked: **3 files, 0 mismatches**. Elden Ring and me3 are closed. PLAY was not pressed, nothing was rebuilt, the porter did not run, the Steam/game folders were not written, and the save never loaded into any map (it stayed off the Dreg Heap).

---

# Slot 6g2 (2026-11-30, content 1.0.857): capture works

**Result: RenderDoc captures Elden Ring, with and without the test-menu DLL. The block frame is captured. The survey (pixel history) did not run yet.**

## What happened
| Step | Setup | Outcome |
|---|---|---|
| 1 | Normal profile (Pw.ps1 boot), warp 7 then 4, no-clip up 24 m, turn 42 deg right | Block drawn as before (`renderdoc\g2-ctl.png`). |
| 1b | Park the save on ground with a view of the block | Failed twice: dropping from 24 m killed the character and respawned at the start (inside the chapel); `Fly-To` toward P3 wandered (3.6 m/s, heading ignores camera). So the save stayed at the PW start, inside the chapel. |
| 2 | Profile copy without dksign_testmenu.dll | Boots and loads the save in the PW chapel (`g2-nd2.png`). **The block cannot be seen from there, so step 2 is unanswered.** Without the DLL there is no fly to reach a view. |
| 3a | Profile copy without the DLL + renderdoc.dll (RT disabled) | **Reaches the title** with the RenderDoc overlay ("Capturing D3D12", `g2-rd3.png`). F12 capture in the chapel worked: `renderdoc\chapel-nodll.rdc` (1.13 GB). |
| 3b | The 6g profile (renderdoc.dll + saveredirect + testmenu DLL) | **Also reaches the game** (in game after 4 Enter rounds). Warp/fly to the usual view, F12: `renderdoc\pw-block-dll.rdc` (1.23 GB), frame shown in `g2-rdview.png` (block present). |

## Correction to the 6g conclusion
The 6g "stall" was **not** a renderer stall. The RenderDoc app log stops after `CheckFeatureSupport(FORMAT_SUPPORT)` this time too, yet the title screen was up and capture worked. The real problem was focus: ER-Input often says "not in the foreground" while RenderDoc is loaded (the first Enter round passes, then several are refused, then it works again). Retrying focus + Enter in a loop gets through. A Discord overlay window ("Discord Overlay Input Trap") appeared during the RenderDoc boots and may be what takes the foreground. Cause 1 (DLL conflict) is ruled out.

## Survey
`Work\scratch\pw-tower\rdtool\survey2.py` (new): pixel history at the block pixel (675,375 in 1920x1080) and a control sky pixel (1500,225) on every target >= 1000 px wide. Draws that write only the block pixel are the candidates. For each it dumps index/vertex counts, POSITION bounds, VB/IB, VS/PS shaders and cbuffer contents (world matrix), SRV textures as PNG with their other users, blend/depth/cull state and the pass path.
`qrenderdoc.exe --python survey2.py` did not run: qrenderdoc sat for 9 min with no output file (probably a first-run dialog in the UI). The portable zip has no `renderdoc.pyd`, so plain Python cannot load the module. Next: open qrenderdoc once by hand to clear first-run dialogs, or run it from the qrenderdoc Python shell (Window > Python Shell, `exec(open(...).read())`). Env: `RDC=...\renderdoc\pw-block-dll.rdc OUT=...\renderdoc PX=675 PY=375 CX=1500 CY=225`. This needs no game, so it can run in any slot.

## Restore
Backup `backup-6g2\` (ER0000.dksign + .bak, GraphicsConfig.xml), SHA-256 in `hashes.txt`. Restored after the captures: **3 files, 0 mismatches**. Elden Ring, me3, renderdoccmd and qrenderdoc closed. Profile copies deleted. No PLAY, no rebuild, no porter, no writes to Steam/game folders; the save never went to the Dreg Heap.

---

# Analysis (slot 6h, 2026-11-30, offline: no game, no rebuild, no porter)

**Result: the grey block is not a mesh. It is ER's volumetric fog-volume system drawing 5 huge fog boxes, each up to 500 m tall, about 650 m in front of the camera.** The 5 boxes together give the block's stepped outline exactly (`renderdoc\tex\halfres_t420407_at_eid51330.png`).

## How qrenderdoc --python was unblocked (first approach worked)
The hang was a hidden **Analytics** first-run dialog: qrenderdoc had a visible "Analytics" window behind the game, with its main window hidden. I set `"Analytics_TotalOptOut": true` and `"Tips_HasSeenFirst": true` in `%APPDATA%\qrenderdoc\UI.config` (written without a BOM; backup at `Work\scratch\pw-tower\rdtool\UI.config.bak`). After that, `qrenderdoc.exe --python <script>` runs and exits in under a minute. The scripts take their settings from `rdtool\survey3.cfg` (JSON), not from environment variables.
Scripts: `rdtool\survey3.py` (survey2 plus final-frame check, chapel comparison), `survey4.py` (block pixel vs sky pixel after every action), `survey5.py` (pass detail), `survey6.py` (every box draw). Logs: `survey3.txt` to `survey6.txt` beside them.

## Pixel check
- The real backbuffer is 1920x1080 (`renderdoc\final-frame.png`). `g2-rdview.png` is a 1280x707 scaled screenshot, so (675,375) has to be read in 1920x1080 terms.
- (675,375) is **on the block**: final 0.376/0.471/0.561. Control (1500,225) is sky: 0.384/0.659/0.729. A second control, (400,375), is sky at the same height just left of the block.

## Pixel history (survey3)
- 1619 actions, 1288 draws. There are **no PIX/debug markers** in the capture, so pass names come from the cbuffer names.
- Block pixel: 39 events. Sky pixel: 40. **No event writes only the block pixel.** The G-buffer targets (420271..420275) are only cleared there, and the depth (44606, reverse-Z) stays 0 (far plane). So no opaque geometry covers the block pixel, and every draw that reaches it is a full-screen or sky draw.

## Where the block colour comes from (survey4/5)
Following HDR scene colour t420263 (R11G11B10_FLOAT) at the block pixel vs (400,375):
| eid | what | block | sky (400,375) |
|---|---|---|---|
| 50903 | sky dome (17664 idx, mWorld translation 240,-56,224, BC1 4096x1024 texture 446180) | 0.015 0.051 0.065 | 0.016 0.058 0.070 |
| 51149 | full-screen volumetric/height fog apply (`CB_SHADER_COMMON_PARAM`, 3D texture 423854 96x56x34 RGBA16F) | 0.014 0.042 0.054 | 0.015 0.047 0.059 |
| **51330** | **full-screen bilateral upsample of half-res fog-volume buffer t420407** (`cbBilateralDepthBlur`) | **0.016 0.024 0.036** | 0.015 0.047 0.059 (unchanged) |

eid 51330: DrawInstanced(3), full-screen triangle, TriangleStrip. Blend colour One + Dest*SrcAlpha, alpha Zero/One. Depth test off, stencil on, cull Front. RT 420263, DSV 44606. VS `{3f8f639c}` DXBC 189413a8d54d9ad22e032e3ef041b38b (cbPostProcessCommon). PS `{23c13587}` DXBC e3b11bcd7bc6922503c3759eafef9530. SRVs: 420260 full depth, 420251 half depth (960x540 D32S8), **420407 half-res fog buffer (960x540 RGBA16F)**.

## The draws that write the block: fog-volume boxes (survey6)
t420407 is filled by eid 51247 (full-screen init) and **five 36-index draws, eids 51267, 51274, 51281, 51288, 51295**. The same 5 boxes are also drawn at quarter resolution (51172-51200 into 420408, 480x270) and at full resolution (51350-51378 into 420263, stencil-masked edge pixels).
- **Geometry:** DrawIndexedInstanced, 36 indices, 1 instance, TriangleList, **8 verts**, POSITION R32G32B32A32_FLOAT, object bounds **-1..1 on every axis** (unit cube). VB **6334** (256 bytes), used by exactly these 15 draws.
- **Shaders:** VS `{10284f62}` DXBC **add0bd3e7d0257b54256f4655c2e89b0** (8134 bytes); PS `{bb16b146}` DXBC **09e2e1d28a1daa657e9cec7be972d134** (18227 bytes). Cbuffers `cbCommon` and `cbRendering`, with members `g_rendetingLocation` (mWorld/mInvWorld/vExtents), `g_renderingDensity` (`FVDensityParam`: densityIntensity 1, perlinFrequency 0.1, perlinThreshold -0.5, edgeFade 0.25) and `g_renderingLight` (`FVLightParam`). "FV" = fog volume.
- **States:** blend One + Dest*SrcAlpha (premultiplied), alpha DstAlpha/Zero; depth test GreaterEqual, **no depth write**; cull Front (back faces drawn, so it still works from inside); stencil on for the half-res and full-res passes.
- **SRVs (PNG in `renderdoc\tex\`):** slot0 depth (480x270 / 960x540 / 1920x1080 per pass); slot1 6127 4x4 A8_UNORM (dither); slot2 420501 4096x2048 R16 shadow map; **slot3 6312 8x8x8 R8_SNORM 3D density noise**; **slot4 6319 8x8 R8_UNORM**; **slot5 6326 1x1 R8_UNORM**. Slots 3-5 are used by these 15 draws only. No debug names (only RenderDoc's "2D Texture N").

World matrices (cbRendering.mWorld, row-vector, translation in row 4; rotation about Y, about 37.5 deg) and the resulting world AABBs, in the same space as the camera (-2.73, 25.47, -3.63) and the sky dome:
| box (low/half/full eid) | centre | half extents (vExtents) | world AABB X | Y | Z |
|---|---|---|---|---|---|
| A 51172/51267/51350 | 498.7, -41.3, -481.9 | 130 x 250 x 46.9 | 367..630 | -291..209 | -598..-366 |
| B 51179/51274/51357 | 476.4, -41.3, -452.8 | 152.1 x 240.5 x 35.2 | 334..619 | -282..199 | -573..-332 |
| C 51186/51281/51364 | 492.1, -41.3, -285.0 | 37.5 x 250 x 114 | 393..591 | -291..209 | -398..-172 |
| D 51193/51288/51371 | 315.5, -41.3, -420.6 | 37.5 x 250 x 117 | 214..416 | -291..209 | -536..-305 |
| E 51200/51295/51378 | 336.9, 22.9, -269.8 | 35 x 18 x 30 | 291..383 | 5..41 | -315..-225 |
(The mapping of the half and full-res eids to boxes A-E is by draw order. The quarter-res matrices are the ones printed in the log.) The camera looks along (0.773, 0, -0.634), straight at these boxes. A-D share the same 500 m tall Y range, and their union is the stepped block.

## Shared resources
- VB 6334 and texture slots 3-5 are used **only** by the 15 fog-box draws. No other draw in the frame uses them.
- The fog-box result reaches the frame only through eid 51330 (half-res composite) and 51350-51378 (full-res edge pixels).

## chapel-nodll.rdc comparison
- **No 36-index draws at all** in the chapel frame. The fog-box VS/PS hashes do not appear, and the box VB bytes are not in any chapel draw.
- Textures 6312 (8x8x8 R8_SNORM), 6319 (8x8 R8) and 6326 (1x1 R8): **no texture of that size and format exists** in the chapel capture. 6127 (4x4 A8 dither) has identical copies (5849, 5949). The sky dome texture 446180 also appears there (214378), as expected.
- So the fog volumes are not active (or are culled) inside the chapel, and the chapel capture cannot show where they come from.

## What this means / next steps
- The block is a set of **ER fog volumes** with a dense noise setting (densityIntensity 1, no height falloff, 500 m tall). It is not map geometry, which fits the earlier finding that it does not come from the m19_70 MSB parts.
- Next (not done here): find which porter output creates fog volumes for the Painted World. Search the built mod's map/param data for these numbers: centres 498.7/-41.3/-481.9 etc., extents 130/250/46.875, perlinThreshold -0.5, perlinFrequency 0.1. Check whether the DS3 source map has fog-box regions or fog params that the porter maps to ER fog volumes. One fix in that conversion step would remove the block, and any others like it, everywhere.
