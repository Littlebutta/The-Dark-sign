using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// No lens blur on what is far away, as in DS3.
/// <para>
/// <b>Elden Ring</b> blurs its worlds from 3000 m on, in full from 4000 m (draw param group "[GS]Lens Simulation", factor
/// 0.08). No world map file sets it: they all leave the group empty and get it from mapbase.gparam. Its own skies are soft
/// clouds, where it doesn't show. DS3's skies are painted domes 4 km and more away, with stars, moon and mountains, so every
/// ported map showed them through a half size picture blurred by another 1.3 pixels at 1080p. Two captured frames of the port
/// (High Wall and Firelink, 2026-12-24) draw the seven passes of it, with those numbers.
/// </para>
/// <para>
/// <b>DS3</b> has the group too, switched on with other numbers on 11 of its 16 maps, but its PC version doesn't draw it: the
/// captured frames of the High Wall and the Painted World's snowfield (on) and of Irithyll (no numbers) have the same passes,
/// none of them a blur.
/// </para>
/// </summary>
public static class MapLensBlur
{
    /// <summary>Switches the blur off in a slot's draw params. Returns a line for the log, or null when they have no such group.</summary>
    public static string? Apply(GPARAM gparam)
    {
        const string P = "[GS]Lens Simulation Param ";
        MapDrawGroup.Setting Set(string name, GPARAM.ParamType type, object value, string prefix = P) => new(prefix + name, name.Trim(), type, value);
        // Everything but the switch and the far factor (0.08) is as in mapbase.gparam: a group that isn't empty may take nothing from there.
        return MapDrawGroup.Fill(gparam, "Lens Simulation",
            [
                Set(" Enable", GPARAM.ParamType.IntB, 0),
                Set("NearEnd", GPARAM.ParamType.Float, 0f),
                Set("NearStart", GPARAM.ParamType.Float, 0f),
                Set("FarStart", GPARAM.ParamType.Float, 3000f),
                Set("FarEnd", GPARAM.ParamType.Float, 4000f),
                Set("FocusDist", GPARAM.ParamType.Float, 100f),
                Set("UseCameraFocus", GPARAM.ParamType.IntB, 1),
                Set("SkyMaskRate", GPARAM.ParamType.Float, 0f),
                Set("Lens F", GPARAM.ParamType.Float, 5.6f),
                Set("Av (絞り値)", GPARAM.ParamType.Float, 1f),
                Set("FilmSize(mm)", GPARAM.ParamType.Float, 0.024f),
                Set("LinearCoCFactorNear", GPARAM.ParamType.Float, 0f),
                Set("LinearCoCFactorFar", GPARAM.ParamType.Float, 0f),
                Set("ApertureShape", GPARAM.ParamType.IntA, 0),
                Set("DiaphragmRotate", GPARAM.ParamType.Float, 0f),
                Set("CoCBlurCountPreMask", GPARAM.ParamType.IntB, 0),
                Set("CoCBlurCount(1)", GPARAM.ParamType.IntB, 1),
                Set("CoCBlurCount(2)", GPARAM.ParamType.IntB, 2),
                Set("MaxBlurLevel", GPARAM.ParamType.IntB, 2, "Lens Simulation Param "),
                Set("CoCMode", GPARAM.ParamType.IntA, 0),
                Set("NearCoCMode Linear", GPARAM.ParamType.BoolB, true),
                Set("FarCoCMode Linear", GPARAM.ParamType.BoolB, true),
                Set("HiResolutionBlur", GPARAM.ParamType.BoolB, false),
                Set("NearFarSeparatedBlur", GPARAM.ParamType.BoolB, false),
                Set("PreTempAA", GPARAM.ParamType.BoolB, false),
                Set("TemporalFeedbackWeight", GPARAM.ParamType.Float, 0.9f),
                Set("AffectedByTransparentDepth", GPARAM.ParamType.BoolB, false, "Lens Simulation Param "),
            ])
            ? "lens blur beyond 3000 m: off, as in DS3" : null;
    }
}
