// TaeList <anibnd.dcx> <anim id,...>: every event of those TAE animations (type, start, end, raw parameter bytes). 2026-11-30 Demon Prince pull.
// Uses SoulsFormats (JKAnderson, Meowmaritus, TKGP et al., soulsmods/SoulsFormatsNEXT).
using SoulsFormats;
Oodle.SearchPaths.Add(@"D:\The Dark sign\ELDEN RING\Game");
var ids = args[1].Split(',').Select(long.Parse).ToHashSet();
var bnd = BND4.Read(args[0]);
foreach (var f in bnd.Files.Where(f => f.Name.EndsWith(".tae")))
{
    TAE tae; try { tae = TAE.Read(f.Bytes); } catch (Exception e) { Console.WriteLine($"{f.Name}: unreadable ({e.Message})"); continue; }
    foreach (var a in tae.Animations.Where(a => ids.Contains(a.ID)))
    {
        Console.WriteLine($"== {Path.GetFileName(f.Name)} anim {a.ID}: {a.Events.Count} events, header {a.MiniHeader?.GetType().Name}" +
            (a.MiniHeader is TAE.Animation.AnimMiniHeader.ImportOtherAnim imp ? $" imports {imp.ImportFromAnimID}" : ""));
        foreach (var e in a.Events.OrderBy(e => e.StartTime))
            Console.WriteLine($"  type {e.Type,4}  {e.StartTime,8:0.000} .. {e.EndTime,8:0.000}  params {Convert.ToHexString(e.GetParameterBytes(false))}");
    }
}
var found = bnd.Files.Where(f => f.Name.EndsWith(".tae")).Count(); Console.WriteLine($"# {found} TAE files searched for {string.Join(", ", ids)}");
