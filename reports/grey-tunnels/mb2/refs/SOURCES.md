# DS3 reference images for the Mb2 comparison sheets

Priority in Mb2Run.ps1:
1. Devin's own DS3 screenshot or video frame: `irina.jpg` / `yoel.jpg` (png/webp also work), plus `irina.shot` / `yoel.shot`
   naming the in-game shot (1-6) it matches. Add a row below with its source.
2. Otherwise the offline renders `irina-render-<k>.jpg` / `yoel-render-<k>.jpg`, one per in-game shot k (same camera).
   `irina-render.jpg` / `yoel-render.jpg` are the six views on one sheet.

| spot | file | source | notes |
|---|---|---|---|
| Irina (269,-59.5,631) | irina-render-1..6.jpg | **Render of DS3 data, not a game capture.** DsRender (mb2/render) | DS3's m40 map pieces within 45 m (436 parts, 9.2 M triangles) from the DS3 extract; textures from DS3's archives. Albedo x baked lightmap (dol_00 + luminance of dol_01) x 2.2. No dynamic light, fog, objects, characters or post-processing. |
| Yoel (280,-59.5,580) | yoel-render-1..6.jpg | as above | as above |

Cameras: third person, 3.4 m behind a point 1.5 m above the spot, pulled in front of walls as the game's camera is. FOV 48°.
Shots 1-4 are yaw 0 / 270 / 180 / 90 at pitch -10 (each in-game turn of 1800 mouse counts = -90°). Shot 5 is yaw 0 pitch +20
and shot 6 is yaw 0 pitch -45.
The match was checked against the earlier tint-run shots: shot 2 is the long tunnel and shot 4 has the carved block at the
lower right in both.

Searched 2026-11-30 for a real DS3 capture, with no usable image found:
- Fextralife Irina, Yuria, Yoel and Firelink Shrine pages: only the hall, bonfire room, Andre's area and the exterior.
- Fandom Firelink Shrine (DS3) and Irina pages, viewed in the built-in browser: the exterior, the main hall and portraits.
- Four web searches: text guides only.
Video frames weren't taken, because no downloader is installed.
