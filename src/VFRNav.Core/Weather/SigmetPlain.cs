using System.Globalization;
using System.Text.RegularExpressions;
using VFRNav.Core.Localization;

namespace VFRNav.Core.Weather;

/// <summary>Dit en clair ce que contient le message brut d'un SIGMET. Ce qui n'est pas reconnu est laissé de côté, jamais deviné.</summary>
public static partial class SigmetPlain
{
    public static IReadOnlyList<string> Explain(Sigmet s)
    {
        var lines = new List<string>();
        string text = " " + string.Join(' ', (s.RawText ?? "").Split([' ', '\n', '\r', '\t'], StringSplitOptions.RemoveEmptyEntries)).TrimEnd('=') + " ";

        if (text.Contains(" CNL SIGMET ")) return [Loc.Get("SigmetPlain_Annule")];

        if (Observation().Match(text) is { Success: true } o)
        {
            string key = o.Groups[1].Value == "OBS" ? "SigmetPlain_Observe" : "SigmetPlain_Prevu";
            string at = o.Groups[2].Success ? Loc.F("SigmetPlain_a", $"{o.Groups[2].Value[..2]}:{o.Groups[2].Value[2..]}") : "";
            lines.Add(Loc.F(key, at));
        }

        if (EntireArea().IsMatch(text)) lines.Add(Loc.Get("SigmetPlain_Toute_la_region"));
        else if (s.Areas.Count > 0) lines.Add(Loc.Get("SigmetPlain_Zone_dessinee"));

        if (text.Contains(" STNR ")) lines.Add(Loc.Get("SigmetPlain_Immobile"));
        else if (Movement().Match(text) is { Success: true } m)
        {
            string toward = Compass(m.Groups[1].Value);
            string unit = m.Groups[3].Value == "KMH" ? "km/h" : "kt";
            lines.Add(Loc.F("SigmetPlain_Se_deplace", toward, int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture), unit));
        }

        if (text.Contains(" INTSF ")) lines.Add(Loc.Get("SigmetPlain_Se_renforce"));
        else if (text.Contains(" WKN ")) lines.Add(Loc.Get("SigmetPlain_Faiblit"));
        else if (text.Contains(" NC ")) lines.Add(Loc.Get("SigmetPlain_Stable"));

        if (Advice(s.Hazard) is { } advice) lines.Add(advice);
        return lines;
    }

    /// <summary>Niveaux écrits dans le message (« SFC/FL060 », « FL230/400 », « TOP FL350 »), en pieds ; null pour une limite absente.</summary>
    public static (double? BaseFt, double? TopFt) Levels(string? raw)
    {
        if (raw is null) return (null, null);
        static double Feet(Group g) => int.Parse(g.Value, CultureInfo.InvariantCulture) * 100;
        if (SurfaceTo().Match(raw) is { Success: true } s) return (0, Feet(s.Groups[1]));
        if (Band().Match(raw) is { Success: true } b) return (Feet(b.Groups[1]), Feet(b.Groups[2]));
        if (Top().Match(raw) is { Success: true } t) return (null, Feet(t.Groups[1]));
        return (null, null);
    }

    private static string Compass(string code) => code switch
    {
        "N" => Loc.Get("WeatherDecoder_nord"), "NNE" => Loc.Get("WeatherDecoder_nord_nord_est"),
        "NE" => Loc.Get("WeatherDecoder_nord_est"), "ENE" => Loc.Get("WeatherDecoder_est_nord_est"),
        "E" => Loc.Get("WeatherDecoder_est"), "ESE" => Loc.Get("WeatherDecoder_est_sud_est"),
        "SE" => Loc.Get("WeatherDecoder_sud_est"), "SSE" => Loc.Get("WeatherDecoder_sud_sud_est"),
        "S" => Loc.Get("WeatherDecoder_sud"), "SSW" => Loc.Get("WeatherDecoder_sud_sud_ouest"),
        "SW" => Loc.Get("WeatherDecoder_sud_ouest"), "WSW" => Loc.Get("WeatherDecoder_ouest_sud_ouest"),
        "W" => Loc.Get("WeatherDecoder_ouest"), "WNW" => Loc.Get("WeatherDecoder_ouest_nord_ouest"),
        "NW" => Loc.Get("WeatherDecoder_nord_ouest"), "NNW" => Loc.Get("WeatherDecoder_nord_nord_ouest"),
        _ => code,
    };

    private static string? Advice(string hazard) => hazard.ToUpperInvariant() switch
    {
        "TS" => Loc.Get("SigmetPlain_Conseil_orages"),
        "TURB" => Loc.Get("SigmetPlain_Conseil_turbulence"),
        "ICE" => Loc.Get("SigmetPlain_Conseil_givrage"),
        "MTW" => Loc.Get("SigmetPlain_Conseil_ondes"),
        "VA" => Loc.Get("SigmetPlain_Conseil_cendres"),
        _ => null,
    };

    [GeneratedRegex(@" (OBS|FCST)(?: AT (\d{4})Z)? ")]
    private static partial Regex Observation();

    [GeneratedRegex(@" ENTIRE (FIR|UIR|CTA|FIR/UIR|FIR/CTA) ")]
    private static partial Regex EntireArea();

    [GeneratedRegex(@" MOV ([NSEW]{1,3}) (\d{1,3}) ?(KT|KMH) ")]
    private static partial Regex Movement();

    [GeneratedRegex(@"\bSFC/FL(\d{3})\b")]
    private static partial Regex SurfaceTo();

    [GeneratedRegex(@"\bFL(\d{3})/(?:FL)?(\d{3})\b")]
    private static partial Regex Band();

    [GeneratedRegex(@"\bTOP (?:ABV )?FL(\d{3})\b")]
    private static partial Regex Top();
}
