using System.Windows;
using VFRNav.Core.Models;
using VFRNav.Core.Services;

namespace VFRNav.App;

// ---------- Profil vertical IFR : altitude atteignable, TOC, TOD et vitesses de décollage ----------
public partial class MainWindow
{
    /// <summary>Altitude de croisière demandée en IFR : le niveau saisi (FL), sinon celle de l'appareil.</summary>
    private double RequestedIfrCruiseFt(Aircraft aircraft) =>
        int.TryParse(IfrFlBox.Text.Trim(), out int fl) && fl > 0 ? fl * 100.0 : aircraft.CruiseAltFt;

    /// <summary>Route magnétique du départ vers l'arrivée, pour la règle semi-circulaire des niveaux.</summary>
    private double MagneticTrack(Waypoint from, Waypoint to) => NavMath.Norm360(NavMath.TrueCourse(from, to) - ReadParams().VariationEast);

    /// <summary>Profil vertical de la route actuelle avec l'appareil IFR, ou null (moins de deux points, pas d'appareil).</summary>
    private (VerticalPlan Plan, Aircraft Aircraft)? CurrentVerticalPlan()
    {
        if (_route.Count < 2 || AircraftFor(FlightMode.Ifr) is not { } aircraft) return null;
        var route = _route.ToList();
        // Vol mixte : une seule partie IFR (celle de l'arrivée de préférence) ; à la bascule on est à l'altitude de la partie à vue.
        if (VerticalSegment() is { } part)
        {
            var slice = route.GetRange(part.From, part.To - part.From + 1);
            Waypoint Join(Waypoint w) => new() { Name = w.Name, Lat = w.Lat, Lon = w.Lon, ElevationFt = w.AltitudeFt ?? Parse(VfrAltBox, 2500) };
            if (part.From > 0) slice[0] = Join(slice[0]);
            if (part.To < route.Count - 1) slice[^1] = Join(slice[^1]);
            route = slice;
        }
        double distance = NavMath.ComputeLog(route, ReadParams()).TotalDistanceNm;
        var plan = VerticalPlanner.Compute(distance, route[0].ElevationFt, route[^1].ElevationFt, RequestedIfrCruiseFt(aircraft), aircraft, MagneticTrack(route[0], route[^1]))
            .WithTopOfDescentBefore(ConstrainedPoints(route));
        return (plan, aircraft);
    }

    /// <summary>Partie IFR d'un vol mixte dont on détaille le profil, ou null (vol d'un seul type).</summary>
    private RulesSegment? VerticalSegment() => Mixed ? FlightRules.Segments(_route).LastOrDefault(s => s.Ifr) : null;

    /// <summary>Lignes du profil vertical et des vitesses de décollage (panneau IFR, feuille de route).</summary>
    private IReadOnlyList<string> VerticalLines()
    {
        if (CurrentVerticalPlan() is not { } v) return [];
        int from = VerticalSegment()?.From ?? 0, to = VerticalSegment()?.To ?? _route.Count - 1;
        var route = _route.Skip(from).Take(to - from + 1).ToList();
        var lines = VerticalPlanner.Lines(v.Plan, route[0].Icao ?? route[0].Name, route[^1].Icao ?? route[^1].Name, v.Aircraft.Name).ToList();
        if (VerticalPlanner.TakeoffSpeedsLine(v.Aircraft) is { } speeds) lines.Insert(0, speeds);
        if (RulesSummary() is { } rules) lines.Insert(0, rules);
        return lines;
    }

    private void RefreshVerticalInfo()
    {
        if (!IsLoaded) return;
        IfrPerfInfo.Text = string.Join("\n", VerticalLines());
    }

    /// <summary>
    /// Place « TOC » (fin de la montée) et « TOD » (début de la descente) sur la route, à l'altitude de croisière : la route les montre sur la carte
    /// et dans le profil. Sur une route trop courte pour une croisière, un seul point « TOC/TOD » marque le sommet.
    /// </summary>
    /// <summary>Distance depuis le départ et altitude imposée de chaque point de la route (celles des procédures, ou saisies).</summary>
    private static IEnumerable<(double AlongNm, double? AltitudeFt)> ConstrainedPoints(IReadOnlyList<Waypoint> route)
    {
        double along = 0;
        for (int i = 0; i < route.Count; i++)
        {
            if (i > 0) along += NavMath.DistanceNm(route[i - 1], route[i]);
            yield return (along, route[i].IsAirport ? null : route[i].AltitudeFt);
        }
    }

    private static void InsertVerticalPoints(List<Waypoint> route, VerticalPlan plan)
    {
        plan = plan.WithTopOfDescentBefore(ConstrainedPoints(route));
        double total = Total(route);
        if (plan.TopOfClimbNm >= plan.TopOfDescentNm - 1)
        {
            Insert(route, (plan.TopOfClimbNm + plan.TopOfDescentNm) / 2, "TOC/TOD", plan.CruiseFt);
            return;
        }
        if (plan.TopOfDescentNm < total - 1) Insert(route, plan.TopOfDescentNm, "TOD", plan.CruiseFt);   // d'abord le plus loin : les distances du début ne bougent pas
        if (plan.TopOfClimbNm > 1) Insert(route, plan.TopOfClimbNm, "TOC", plan.CruiseFt);
    }

    private static double Total(IReadOnlyList<Waypoint> route)
    {
        double total = 0;
        for (int i = 1; i < route.Count; i++) total += NavMath.DistanceNm(route[i - 1], route[i]);
        return total;
    }

    private static void Insert(List<Waypoint> route, double nm, string name, double altitudeFt)
    {
        double along = 0;
        for (int i = 1; i < route.Count; i++)
        {
            double leg = NavMath.DistanceNm(route[i - 1], route[i]);
            if (along + leg >= nm && leg > 0)
            {
                var (lat, lon) = RouteGeometry.Interpolate(route[i - 1].Lat, route[i - 1].Lon, route[i].Lat, route[i].Lon, (nm - along) / leg);
                route.Insert(i, new Waypoint { Name = name, Lat = Math.Round(lat, 5), Lon = Math.Round(lon, 5), AltitudeFt = altitudeFt });
                return;
            }
            along += leg;
        }
    }
}
