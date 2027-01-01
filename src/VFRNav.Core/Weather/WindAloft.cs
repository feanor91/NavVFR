using System.Globalization;
using System.Text.Json;
using VFRNav.Core.Services;

namespace VFRNav.Core.Weather;

/// <summary>Niveau de pression proposé, avec le niveau de vol approché (atmosphère standard).</summary>
public sealed record AloftLevel(int Hpa, int FlightLevel)
{
    public override string ToString() => $"{Hpa} hPa · ≈ FL{FlightLevel:000}";
}

/// <param name="DirectionFromDeg">Direction d'où vient le vent, nord vrai.</param>
public sealed record AloftWind(double Lat, double Lon, double DirectionFromDeg, double SpeedKt);

/// <summary>Vent en altitude du modèle GFS (Open-Meteo, sans clé) sur une grille régulière de points.</summary>
public static class WindAloft
{
    public static readonly AloftLevel[] Levels =
        [new(925, 25), new(850, 50), new(700, 100), new(500, 180), new(300, 300), new(250, 340), new(200, 390)];

    public const int MaxPoints = 90;
    private static readonly double[] Steps = [0.25, 0.5, 1, 2, 4, 8, 16];

    /// <summary>
    /// Points de grille de la zone, espacés d'au moins <paramref name="minStepDeg"/> degrés et au plus <see cref="MaxPoints"/>.
    /// Les points sont des multiples du pas : déplacer un peu la carte redemande les mêmes.
    /// </summary>
    public static IReadOnlyList<(double Lat, double Lon)> Grid(GeoBounds view, double minStepDeg)
    {
        foreach (double step in Steps.Where(s => s >= minStepDeg).DefaultIfEmpty(Steps[^1]))
        {
            var points = new List<(double, double)>();
            double south = Math.Max(view.MinLat, -80), north = Math.Min(view.MaxLat, 80);
            for (double lat = Math.Ceiling(south / step) * step; lat <= north && points.Count <= MaxPoints; lat += step)
                for (double lon = Math.Ceiling(view.MinLon / step) * step; lon <= view.MaxLon && points.Count <= MaxPoints; lon += step)
                    points.Add((lat, ((lon + 180) % 360 + 360) % 360 - 180));
            if (points.Count <= MaxPoints) return points;
        }
        return [];
    }

    /// <summary>L'heure pleine la plus proche : le modèle donne une valeur par heure.</summary>
    public static DateTimeOffset NearestHour(DateTimeOffset time)
    {
        var utc = time.ToUniversalTime().AddMinutes(30);
        return new DateTimeOffset(utc.Year, utc.Month, utc.Day, utc.Hour, 0, 0, TimeSpan.Zero);
    }

    public static string Url(IReadOnlyList<(double Lat, double Lon)> points, int hpa, DateTimeOffset hour)
    {
        var inv = CultureInfo.InvariantCulture;
        string when = hour.UtcDateTime.ToString("yyyy-MM-dd'T'HH:00", inv);
        return OpenMeteoForecast.Endpoint
            + "?latitude=" + string.Join(",", points.Select(p => p.Lat.ToString("0.##", inv)))
            + "&longitude=" + string.Join(",", points.Select(p => p.Lon.ToString("0.##", inv)))
            + $"&hourly=wind_speed_{hpa}hPa,wind_direction_{hpa}hPa&wind_speed_unit=kn&timezone=GMT&models=gfs_seamless&start_hour={when}&end_hour={when}";
    }

    /// <summary>La réponse est un tableau dans l'ordre des points demandés (un seul objet pour un point). Les points sans valeur sont omis.</summary>
    /// <exception cref="InvalidDataException">Réponse illisible.</exception>
    public static IReadOnlyList<AloftWind> Parse(string json, IReadOnlyList<(double Lat, double Lon)> points, int hpa)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var items = doc.RootElement.ValueKind == JsonValueKind.Array ? doc.RootElement.EnumerateArray().ToList() : [doc.RootElement];
            var result = new List<AloftWind>();
            for (int i = 0; i < Math.Min(items.Count, points.Count); i++)
            {
                if (!items[i].TryGetProperty("hourly", out var hourly)) continue;
                if (First(hourly, $"wind_speed_{hpa}hPa") is { } speed && First(hourly, $"wind_direction_{hpa}hPa") is { } dir)
                    result.Add(new AloftWind(points[i].Lat, points[i].Lon, dir, speed));
            }
            return result;
        }
        catch (JsonException ex) { throw new InvalidDataException(ex.Message, ex); }

        static double? First(JsonElement hourly, string name) =>
            hourly.TryGetProperty(name, out var a) && a.ValueKind == JsonValueKind.Array && a.GetArrayLength() > 0 && a[0].ValueKind == JsonValueKind.Number
                ? a[0].GetDouble() : null;
    }
}
