// ColGp <msb.dcx> [...]: every collision of a built Elden Ring map with its scene gparam sub IDs (which m<slot>_0N00 draw param
// file it names), light/fog IDs and position. Night 2026-11-29 game test round 5 diagnostic.
// SoulsFormats (JKAnderson / soulsmods SoulsFormatsNEXT) reads the maps.
using SoulsFormats;
foreach (var path in args)
{
    var m = MSBE.Read(path); Console.WriteLine($"== {Path.GetFileName(path)}: {m.Parts.Collisions.Count} collisions");
    Console.WriteLine("name\tmodel\tbase\tov1\tov2\tov3\ttransition\tlightset\tfog\tscatter\tenvmap\tpos\tentity");
    foreach (var c in m.Parts.Collisions)
        Console.WriteLine($"{c.Name}\t{c.ModelName}\t{c.SceneGparam.GparamSubID_Base}\t{c.SceneGparam.GparamSubID_Override1}\t{c.SceneGparam.GparamSubID_Override2}\t{c.SceneGparam.GparamSubID_Override3}\t{c.SceneGparam.TransitionTime}\t{c.Gparam.LightSetID}\t{c.Gparam.FogParamID}\t{c.Gparam.LightScatteringID}\t{c.Gparam.EnvMapID}\t{c.Position.X:0.#} {c.Position.Y:0.#} {c.Position.Z:0.#}\t{c.EntityID}");
}
