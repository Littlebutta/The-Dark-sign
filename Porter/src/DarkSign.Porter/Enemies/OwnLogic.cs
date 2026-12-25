namespace DarkSign.Porter.Enemies;

/// <summary>
/// What an enemy does before it decides anything, for the DS3 enemies with a logic of their own (the wolves of Ariandel,
/// the Corvians and their knights, Farron's followers, the Crystal Sage's hollows and others, some 60 think rows).
/// <para>
/// A DS3 logic does its own steps and hands over to the shared <c>COMMON_EasySetup3</c>, which is where an enemy on a ladder
/// was told to go on climbing. Elden Ring moved that out into its most common logic (common10000_Logic): before anything
/// else it calls <c>COMMON_Initialize</c>, which counts down and clears the notes the shared scripts leave
/// (RepCount_Disable_FailedPath: a way that turned out to exist after all is not asked about again for two rounds), and
/// <c>COMMON_EasySetup_Initial</c>, which sees to ladders, falls and Elden Ring's sleep. A ported logic did neither: after
/// the first such note the enemy never again took notice of a way that ends short of you and swung at the air below a
/// ledge, and two of the Catacombs' skeletons got on a ladder and stayed there.
/// </para>
/// <para>So a ported logic hands over to a function that does both first, as the common logic does.</para>
/// </summary>
public static class OwnLogic
{
    /// <summary>The shared function DS3's logics hand over to, and the port's own that starts with Elden Ring's two.</summary>
    public const string Shared = "COMMON_EasySetup3", Name = AiPort.Ds3Prefix + Shared;
    private const string Notes = "COMMON_Initialize", First = "COMMON_EasySetup_Initial";

    /// <summary>What <see cref="Build"/>'s function calls.</summary>
    public static readonly IReadOnlyList<string> Calls = [Notes, First, Shared];

    /// <summary>
    /// <code>
    /// function Ds3_COMMON_EasySetup3(ai)
    ///   COMMON_Initialize(ai)
    ///   if COMMON_EasySetup_Initial(ai) then return end
    ///   COMMON_EasySetup3(ai)
    /// end
    /// </code>
    /// </summary>
    public static HksChunk.Function Build(HksChunk.Function like)
    {
        var f = new HksChunk.Function { Name = like.Name, Fixed = (byte[])like.Fixed.Clone() };
        (f.Fixed[4], f.Fixed[5], f.Fixed[6], f.Fixed[7]) = (0, 1, 0, 0);   // no upvalues, one parameter, no "..."
        var lua = new LuaCode(f);
        const string done = "done", nothing = "nothing to see to first";

        void Hand(string function, uint results = 0)
        {
            lua.Global(1, function);
            lua.Copy(2, 0);
            lua.Call(1, 1, results);
        }

        Hand(Notes);
        Hand(First, 1);
        lua.IfIs(1, true, nothing);
        lua.Go(done);
        lua.Mark(nothing);
        Hand(Shared);
        lua.Mark(done);
        lua.Raw(HksChunk.Return);
        lua.Done(3);
        return f;
    }
}
