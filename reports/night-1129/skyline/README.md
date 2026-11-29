# Skyline: what m30_00's "low" pieces stand for (read-only, DS3 files)

Tool: ../tool (night1129 sky <out dir>), same inputs as MapStandIns.Find / MapStandInsDiag (no floor: it does not affect low pieces).

- m30_00-low-pieces.tsv: part 1, all 47 mostly-low pieces of m30_00 (11 left out, 36 kept).
- m30_00-low-pieces-by-vertex.tsv: part 2. The first five % columns use every box and are useless (100% everywhere:
  a few map-sized pieces' boxes hold the whole map). Read the SMALL BOXES ONLY columns (boxes whose longest side <= 60 m).
- m30_00-drawn-from.txt: part 3, plus all bonfire parts and every collision's display groups.
- portlog-neighbour-lines.txt: part 4, from port-maps-20261128-064157.txt.

Left-out pieces, share of own vertices within 3 m of a small detailed box (a own never drawn with it / b own drawn with it / c m30_01 / d m34_01 / e none):
  m900060_6000  100 / 31 / 25 / 0 / 0     true stand-in
  m900240        87 / 74 / 36 / 0 / 0     true stand-in
  m900203_1000   49 /  7 /  3 / 2 / 41    half stand-in, half only geometry there
  m900070_1000   42 /  9 /  3 / 0 / 49    same
  m980006_9500   36 /  0 / 23 / 0 / 43    part own, part Lothric Castle, 43% nothing
  m900080_1000   30 /  0 /  0 / 0 / 70    mostly nothing detailed near it
  m980016_9500   27 /  0 /  0 / 14 / 59   mostly nothing near it; 14% Grand Archives
  m900220_5000   20 /  5 /  0 / 5 / 73    mostly nothing near it
  m900065_4000   16 / 85 / 66 / 0 / 4     sits on detail DS3 DOES draw with it, and on Lothric Castle
  m900200_1000    3 /  5 /  0 / 1 / 93    far scenery: nothing stands for it
  m904000_9500    0 /  1 /  0 / 0 / 99    far scenery: nothing stands for it

High Wall of Lothric bonfire (object o000100_0001, entity 3001950) is on collision h000200; its talker c1000_0002 on h000201.
Both collisions draw all four of m980016_9500, m980006_9500, m900065_4000, m900200_1000.
