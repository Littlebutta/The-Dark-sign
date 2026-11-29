using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// The collision a cut is drawn from. Both games decide what part of a map is drawn from the display groups of the
/// collision the player stands on; a cutscene's camera is not the player, so each cut names its collision.
/// <para>
/// DS3 casts that collision as a part of the cut: every cut of every DS3 cutscene with a timeline casts exactly one
/// (read 2026-11-29 on 15 cutscenes, 48 cuts: h34_01_00_00_995000 in all five cuts of the Twin Princes' intro
/// s34_01_0010, h30_00_00_00_995020 in Vordt's, h33_00_00_00_010500 in the Abyss Watchers', h45_00_00_00_008100 in
/// Friede's; the h995xxx ones are collisions made for cutscenes alone). Elden Ring has no such part, so the cast port
/// leaves it out (<see cref="CutsceneCast"/>).
/// </para>
/// <para>
/// Elden Ring names the collision with an event of its own in every cut: resource kind 237 "HitPartsSpecified", on a
/// timeline whose parameters are areaNo, blockNo, mapNo, altNo (all -1: the cutscene's map) and HitParts, the
/// collision's number (20000 for h020000; all 22 cuts of s10_00_0010, s10_00_0030 and s14_00_0000, cutscene survey
/// 2026-11-12). The port wrote none. Since the ported maps' pieces are shown through their collisions' display
/// groups (<see cref="MapConnectDisplay"/>: every piece carries its map's own bit and every collision shows it), a
/// cut drawn from no collision can lose the whole map: the Twin Princes' intro showed Lorian and the player in the
/// right place over bare sky and far mountains in its second cut (1.0.739; the hall is complete in play).
/// </para>
/// Every cut now gets Elden Ring's event, naming the collision DS3 cast in that cut, where the ported map has it.
/// Unproven in game: that this event alone decides what is drawn (the vanilla files are the only evidence).
/// </summary>
public static class CutsceneHitParts
{
    public const int Kind = 237;
    public const string ParamName = "HitParts";

    /// <summary>The collision each cut casts ("h34_01_00_00_995000"), by cut: the first part resource named like a
    /// collision that an event of the cut uses. Read before the cast leaves the collisions out.</summary>
    public static Dictionary<MQB.Cut, string> CastCollisions(MQB mqb, MapId ds3Map)
    {
        var result = new Dictionary<MQB.Cut, string>(ReferenceEqualityComparer.Instance);
        foreach (var cut in mqb.Cuts)
        {
            var name = cut.Timelines.SelectMany(t => t.Events).Select(e => e.ResourceIndex)
                .Where(i => i >= 0 && i < mqb.Resources.Count).Select(i => mqb.Resources[i].Name)
                .FirstOrDefault(n => CutsceneAnchor.CollisionPart(n, ds3Map) is not null);
            if (name is not null)
                result[cut] = name;
        }
        return result;
    }

    /// <summary>The number Elden Ring names a collision part by: 995000 for "h995000"; null for any other name.</summary>
    public static uint? Number(string? part) =>
        part is { Length: 7 } && part[0] is 'h' or 'H' && uint.TryParse(part.AsSpan(1), out var n) ? n : null;

    /// <summary>
    /// Adds a "HitPartsSpecified" event to each cut whose cast collision the ported map has
    /// (<paramref name="inLayout"/>: the map's collision part names). One resource serves every cut, as in Elden
    /// Ring's s10_00_0010. The timeline's other parameters and the event's fields are filled by
    /// <see cref="CutsceneShape.Conform"/> and <see cref="CutsceneTimelineLinks.Relink"/> afterwards. Returns the cuts
    /// that got one.
    /// </summary>
    public static int Add(MQB mqb, IReadOnlyDictionary<MQB.Cut, string> cast, MapId ds3Map, Func<string, bool> inLayout, ISet<string>? named = null)
    {
        int resource = -1, added = 0;
        int nextId = mqb.Cuts.SelectMany(c => c.Timelines).SelectMany(t => t.Events).Select(e => e.ID).DefaultIfEmpty(-1).Max() + 1;
        foreach (var cut in mqb.Cuts)
        {
            if (!cast.TryGetValue(cut, out var castName) || CutsceneAnchor.CollisionPart(castName, ds3Map) is not { } part
                || Number(part) is not { } number || !inLayout(part))
                continue;
            // A cut that already names one (a rerun over a converted timeline) keeps it.
            if (cut.Timelines.SelectMany(t => t.Events).Any(e => e.ResourceIndex >= 0 && e.ResourceIndex < mqb.Resources.Count
                                                                 && mqb.Resources[e.ResourceIndex].Unk48 == Kind))
                continue;
            if (resource < 0)
            {
                resource = mqb.Resources.Count;
                mqb.Resources.Add(new MQB.Resource { Name = "HitPartsSpecified_1", ParentIndex = -1, Unk48 = Kind, Path = "", Parameters = [] });
            }
            var tl = new MQB.Timeline { Unk10 = -1 };
            tl.Parameters.Add(new MQB.Parameter { Name = "areaNo", Type = MQB.Parameter.DataType.SByte, Value = (sbyte)-1, MemberCount = 1 });
            tl.Parameters.Add(new MQB.Parameter { Name = "blockNo", Type = MQB.Parameter.DataType.SByte, Value = (sbyte)-1, MemberCount = 1 });
            tl.Parameters.Add(new MQB.Parameter { Name = "mapNo", Type = MQB.Parameter.DataType.SByte, Value = (sbyte)-1, MemberCount = 1 });
            tl.Parameters.Add(new MQB.Parameter { Name = "altNo", Type = MQB.Parameter.DataType.SByte, Value = (sbyte)-1, MemberCount = 1 });
            tl.Parameters.Add(new MQB.Parameter { Name = ParamName, Type = MQB.Parameter.DataType.UInt, Value = number, MemberCount = 1 });
            tl.Events.Add(new MQB.Event
            {
                // Elden Ring's own: from the cut's start for its whole length, hanging on nothing (Unk28 -1), 101 / 101.
                ID = nextId++, ResourceIndex = resource, StartFrame = 0, Duration = Math.Max(1, cut.Duration),
                Unk08 = cut.Timelines.Count, Unk14 = 0, Unk18 = 101, Unk1C = 101, Unk20 = 0, Unk28 = -1,
                Transforms = [new MQB.Transform { Frame = 0 }],
            });
            cut.Timelines.Add(tl);
            named?.Add(part);
            added++;
        }
        return added;
    }
}
