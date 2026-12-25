using VFRNav.Core.Models;

namespace VFRNav.Core.Services;

/// <summary>Place le terrain saisi comme départ ou arrivée d'une route, sans toucher aux points intermédiaires.</summary>
public static class RouteEnds
{
    /// <param name="arrivalIcao">Arrivée déjà saisie : un point seul qui est ce terrain reste l'arrivée.</param>
    public static void SetDeparture(IList<Waypoint> route, Waypoint airport, string? arrivalIcao)
    {
        if (route.Count == 0) { route.Add(airport); return; }
        if (Same(route[0], airport.Icao)) return;
        bool onlyArrival = route.Count == 1 && Same(route[0], arrivalIcao);
        if (route[0].IsAirport && !onlyArrival) route[0] = airport;
        else route.Insert(0, airport);
    }

    /// <param name="departureIcao">Départ déjà saisi : un point seul qui est ce terrain reste le départ.</param>
    public static void SetArrival(IList<Waypoint> route, Waypoint airport, string? departureIcao)
    {
        if (route.Count == 0) { route.Add(airport); return; }
        if (route.Count == 1)
        {
            if (Same(route[0], departureIcao) || !route[0].IsAirport) route.Add(airport);
            else if (!Same(route[0], airport.Icao)) route[0] = airport;
            return;
        }
        if (Same(route[^1], airport.Icao)) return;
        if (route[^1].IsAirport) route[^1] = airport;
        else route.Add(airport);
    }

    private static bool Same(Waypoint w, string? icao) => w.IsAirport && string.Equals(w.Icao, icao, StringComparison.OrdinalIgnoreCase);
}
