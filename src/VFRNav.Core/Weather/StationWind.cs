using System.Text.RegularExpressions;
using VFRNav.Core.Ifr;

namespace VFRNav.Core.Weather;

/// <summary>Couverture du ciel d'une station, pour le symbole dessiné sur la carte.</summary>
public enum SkyCover { Unknown, Clear, Few, Scattered, Broken, Overcast, Obscured }

/// <param name="Wind">Vent observé ; null si le message n'en donne pas.</param>
public sealed record StationWeather(string Station, WindInfo? Wind, SkyCover Sky);

/// <summary>Lit dans un METAR brut ce que la carte dessine : le vent et la couche de nuages la plus couverte (tendances et remarques ignorées).</summary>
public static partial class StationWind
{
    public static StationWeather Parse(string raw)
    {
        var tokens = raw.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        if (tokens.Count > 0 && tokens[0] is "METAR" or "SPECI") tokens.RemoveAt(0);
        string station = tokens.Count > 0 ? tokens[0] : "";
        int end = tokens.FindIndex(t => t is "BECMG" or "TEMPO" or "NOSIG" or "RMK");
        if (end >= 0) tokens = tokens.Take(end).ToList();

        var sky = SkyCover.Unknown;
        foreach (string t in tokens)
        {
            SkyCover found;
            if (t is "CAVOK" or "SKC" or "CLR" or "NSC" or "NCD") found = SkyCover.Clear;
            else if (VerticalRx().IsMatch(t)) found = SkyCover.Obscured;
            else if (CloudRx().Match(t) is { Success: true } m)
                found = m.Groups[1].Value switch { "FEW" => SkyCover.Few, "SCT" => SkyCover.Scattered, "BKN" => SkyCover.Broken, _ => SkyCover.Overcast };
            else continue;
            if (found > sky) sky = found;
        }
        return new StationWeather(station, RunwayAdvice.ParseMetar(string.Join(' ', tokens), station), sky);
    }

    /// <summary>Texte à côté de la flèche : « 18 », « 29 G42 », « VRB 3 » ; vide par vent calme ou inconnu.</summary>
    public static string Label(WindInfo? wind)
    {
        if (wind is null || Math.Round(wind.SpeedKt) == 0) return "";
        string text = Math.Round(wind.SpeedKt).ToString("0", System.Globalization.CultureInfo.InvariantCulture);
        if (wind.GustKt is { } gust) text += " G" + Math.Round(gust).ToString("0", System.Globalization.CultureInfo.InvariantCulture);
        return wind.DirectionTrueDeg is null ? "VRB " + text : text;
    }

    [GeneratedRegex(@"^(FEW|SCT|BKN|OVC)(\d{3}|///)")]
    private static partial Regex CloudRx();

    [GeneratedRegex(@"^VV(\d{3}|///)$")]
    private static partial Regex VerticalRx();
}
