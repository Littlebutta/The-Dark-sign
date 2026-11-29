EGProbe (2026-11-29, enemy glitch round 2; one-off diagnostic, not shipped)
Build: dotnet build -c Release (references Work\src\Porter ... bin\Release\net8.0\SoulsFormats.dll from main f00a4ea; copy oo2core_6_win64.dll next to the exe)

  EGProbe msb <ds3|er> <msb> <model/name regex>        every field of matching Enemy parts
  EGProbe models|events <ds3|er> <msb> <name regex>    every field of matching Models / Events (e.g. PatrolInfo walk routes)
  EGProbe ev <ds3|er> <msb> <emevd> <common_func> <model regex> [extra entity ids]
        every instruction that names one of the matching enemies' entity IDs or entity group IDs, directly or as an
        argument of Initialize Event / Initialize Common Event; the called event's body is printed with the caller's
        arguments substituted (* = substituted, ! = names a target), up to 3 levels deep.
  EGProbe tae <chr dir> <cXXXX> <anim id...>           TAE entry (Standard/ImportOtherAnim, ImportsHKX), a000_<id>.hkx file
                                                        (which anibnd, size), and whether the behbnd mentions the clip name

Credits: SoulsFormats (JKAnderson, soulsmods SoulsFormatsNEXT) reads MSB/EMEVD/BND/TAE; instruction names and argument
layouts come from DarkScript3's EMEDF json (AinTunez / thefifthmatt, soulsmods) in Work\cache\darkscript3.
