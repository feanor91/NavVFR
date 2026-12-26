using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Mapsui;
using Mapsui.Extensions;
using Mapsui.Projections;
using VFRNav.Core.Ifr;
using VFRNav.Core.Localization;
using VFRNav.Core.Models;
using VFRNav.Core.Services;

namespace VFRNav.App;

// ---------- Vol mixte : passage de VFR en IFR (ou l'inverse) à un point de la route ----------
public partial class MainWindow
{
    /// <summary>Vrai quand un point de la route porte un changement de règles de vol.</summary>
    private bool Mixed => FlightRules.SwitchIndex(_route) >= 0;

    /// <summary>État du vol mixte actuellement montré par les cases et les panneaux.</summary>
    private bool _mixedShown;

    private void RulesButton_Click(object sender, RoutedEventArgs e) => OpenRulesMenu(RouteGrid.SelectedIndex, (UIElement)sender, null);

    /// <summary>Clic droit dans la liste : le point visé devient la sélection, puis son menu s'ouvre.</summary>
    private void RouteGrid_RightClick(object sender, MouseButtonEventArgs e)
    {
        for (var d = e.OriginalSource as DependencyObject; d is not null; d = System.Windows.Media.VisualTreeHelper.GetParent(d))
            if (d is DataGridRow row)
            {
                RouteGrid.SelectedIndex = row.GetIndex();
                OpenRulesMenu(RouteGrid.SelectedIndex, RouteGrid, null);
                e.Handled = true;
                return;
            }
    }

    /// <summary>Clic droit sur la carte : sur un point de la route, son menu ; ailleurs, la bascule s'insère sur la branche la plus proche.</summary>
    private void Map_RightClick(object sender, MouseButtonEventArgs e)
    {
        if (_route.Count < 2) return;
        var pos = e.GetPosition(MapControl);
        for (int i = 0; i < _route.Count; i++)
            if (Distance(pos, ToScreen(_route[i].Lon, _route[i].Lat)) <= GrabRadiusPx)
            {
                RouteGrid.SelectedIndex = i;
                OpenRulesMenu(i, MapControl, null);
                e.Handled = true;
                return;
            }
        var world = MapControl.Map.Navigator.Viewport.ScreenToWorld(pos.X, pos.Y);
        var (lon, lat) = SphericalMercator.ToLonLat(world.X, world.Y);
        OpenRulesMenu(-1, MapControl, (lat, lon, pos));
        e.Handled = true;
    }

    private void OpenRulesMenu(int index, UIElement owner, (double Lat, double Lon, Point Screen)? click)
    {
        var menu = new ContextMenu { PlacementTarget = owner };

        void Add(string text, bool enabled, Action action)
        {
            var item = new MenuItem { Header = text, IsEnabled = enabled };
            item.Click += (_, _) => action();
            menu.Items.Add(item);
        }

        foreach (var rules in new[] { FlightRules.Ifr, FlightRules.Vfr })
        {
            string r = rules;
            if (click is { } c)
                Add(Loc.F("Rules_Passer_ici", r), _route.Count >= 2, () => InsertSwitch(NearestLeg(c.Screen) + 1, c.Lat, c.Lon, r));
            else
                Add(Loc.F("Rules_A_partir_du_point", r), index > 0 && index < _route.Count - 1, () => SetSwitch(index, r));
        }

        if (click is null && StarEntry() is { } entry)
            Add(Loc.F("Rules_Entree_de_STAR", entry.Star, FixKey.Display(entry.Fix.Ident)), _route.Count >= 2, () => SwitchAtStarEntry(entry.Fix));

        menu.Items.Add(new Separator());
        Add(Loc.Get("Rules_Supprimer"), Mixed, RemoveSwitch);
        menu.IsOpen = true;
    }

    /// <summary>Branche de la route la plus proche d'un point de l'écran.</summary>
    private int NearestLeg(Point p)
    {
        int best = 0;
        double bestDistance = double.MaxValue;
        for (int i = 0; i + 1 < _route.Count; i++)
        {
            var a = ToScreen(_route[i].Lon, _route[i].Lat);
            var b = ToScreen(_route[i + 1].Lon, _route[i + 1].Lat);
            var ab = b - a;
            double t = ab.LengthSquared < 1e-9 ? 0 : Math.Clamp(Vector.Multiply(p - a, ab) / ab.LengthSquared, 0, 1);
            double d = (p - (a + ab * t)).Length;
            if (d < bestDistance) { bestDistance = d; best = i; }
        }
        return best;
    }

    private void InsertSwitch(int index, double lat, double lon, string rules)
    {
        var point = new Waypoint { Name = rules == FlightRules.Ifr ? "VFR-IFR" : "IFR-VFR", Lat = Math.Round(lat, 5), Lon = Math.Round(lon, 5) };
        FlightRules.Clear(_route);
        point.Rules = rules;
        _route.Insert(index, point);
        AfterRulesChange();
    }

    private void SetSwitch(int index, string rules)
    {
        if (!FlightRules.Set(_route, index, rules)) return;
        AfterRulesChange();
    }

    private void RemoveSwitch()
    {
        FlightRules.Clear(_route);
        AfterRulesChange();
    }

    /// <summary>Premier point de la STAR choisie à l'arrivée, ou null (pas de STAR choisie).</summary>
    private (string Star, IfrFix Fix)? StarEntry()
    {
        if (Chosen(IfrStarBox) is not { } star) return null;
        string icao = ResolveIfrCode(IfrArrBox.Text), runway = Chosen(IfrArrRunwayBox) ?? "";
        foreach (var procedure in _ifrData.ProceduresFor(icao, ProcedureKind.Star))
        {
            if (!procedure.Ident.Equals(star, StringComparison.OrdinalIgnoreCase)) continue;
            foreach (var variant in procedure.Variants)
                if (variant.AppliesTo(runway.Length == 0 ? null : runway) && variant.Legs.Count > 0 && _ifrData.Find(variant.Legs[0].Fix) is { } fix)
                    return (procedure.Ident, fix);
        }
        return null;
    }

    private void SwitchAtStarEntry(IfrFix fix)
    {
        FlightRules.Clear(_route);
        // La bascule précède l'arrivée ; tout ce qui la suivrait sera recalculé avec la STAR.
        _route.Insert(_route.Count - 1, new Waypoint { Name = FixKey.Display(fix.Ident), Lat = fix.Lat, Lon = fix.Lon, Rules = FlightRules.Ifr });
        AfterRulesChange();
    }

    /// <summary>La bascule posée, déplacée ou retirée : panneaux, carte, log et vérification suivent.</summary>
    private void AfterRulesChange()
    {
        if (Mixed) _mode = FlightMode.Vfr;   // la croisière par défaut est celle de la partie à vue ; les points IFR portent leur altitude
        RefreshRouteGrids();
        AfterAircraftChange();
        RefreshRoute();
    }

    // ---------- calcul de la partie IFR ----------

    /// <summary>Altitude au point de bascule d'un vol militaire tant que le relief n'a pas donné celle du RTBA.</summary>
    private const double MilitaryJoinFt = 2000;

    /// <summary>Vrai quand la partie IFR d'un vol mixte reste à calculer : ligne directe, points posés à la main, ou autre terrain.</summary>
    private bool NeedsMixedIfrRoute()
    {
        if (FlightRules.IfrPart(_route) is not { } part) return false;
        bool toArrival = part.To == _route.Count - 1;
        string typed = toArrival ? IfrArrBox.Text : IfrDepBox.Text;
        string code = ResolveIfrCode(typed);
        if (AirportByCode(code) is null && _ifrData.Find(code) is null) return false;
        if (part.To - part.From < 2) return true;
        var end = _route[toArrival ? part.To : part.From];
        if (end.Icao is not { } icao || !string.Equals(ResolveIfrCode(icao), code, StringComparison.OrdinalIgnoreCase)) return true;
        // Les points calculés portent tous une altitude ; des points posés à la main n'en ont pas.
        return !_route.Skip(part.From + 1).Take(part.To - part.From - 1).Any(w => w.AltitudeFt is not null);
    }

    /// <summary>Calcule la partie IFR depuis (ou jusqu'au) point de bascule ; le reste de la route ne change pas.</summary>
    private async Task<bool> ComputeMixedIfrRouteAsync(IfrPlanOptions options, int? fl)
    {
        int k = FlightRules.SwitchIndex(_route);
        var join = _route[k];
        bool ifrAfter = join.Rules == FlightRules.Ifr;
        string dep = ResolveIfrCode(IfrDepBox.Text), arr = ResolveIfrCode(IfrArrBox.Text);
        // En militaire, on bascule depuis la basse altitude, pas depuis la croisière : le calcul du RTBA affinera cette valeur.
        if (_military) join.AltitudeFt ??= MilitaryJoinFt;
        double vfrFt = join.AltitudeFt ?? Parse(VfrAltBox, 2500);

        async Task<IfrPlanResult> PlanAsync()
        {
            using var busy = BeginBusy(Loc.Get("Busy_Calcul_de_la_route_IFR"));
            await FlushUiAsync();
            EnsureProcedures(dep, arr);
            var data = _ifrData;
            double lat = join.Lat, lon = join.Lon;
            return await Task.Run(() => ifrAfter ? IfrRouter.PlanFrom(data, lat, lon, arr, options) : IfrRouter.PlanTo(data, dep, lat, lon, options));
        }

        var result = await PlanAsync();
        if (result.Route is not { } ifr)
        {
            IfrStatus.Foreground = System.Windows.Media.Brushes.Gold;
            IfrStatus.Text = result.Error + MissingDataHint(dep, arr);
            return false;
        }

        double depFt = ifrAfter ? vfrFt : AirportByCode(dep)?.ElevationFt ?? 0;
        double arrFt = ifrAfter ? AirportByCode(arr)?.ElevationFt ?? 0 : vfrFt;
        List<Waypoint> Part(IEnumerable<IfrRoutePoint> points)
        {
            var list = points.Select(p => new Waypoint { Lat = p.Lat, Lon = p.Lon }).ToList();
            if (ifrAfter) list.Insert(0, join); else list.Add(join);
            return list;
        }

        VerticalPlan? vertical = null;
        var aircraft = AircraftFor(FlightMode.Ifr);
        if (aircraft is not null)
        {
            var outline = Part(ifr.Points);
            double track = MagneticTrack(outline[0], outline[^1]);
            double requested = fl is { } asked ? asked * 100.0 : aircraft.CruiseAltFt;
            vertical = VerticalPlanner.Compute(Total(outline), depFt, arrFt, requested, aircraft, track);
            if (vertical.Limited)
            {
                options.FlightLevel = vertical.CruiseFl;
                if ((await PlanAsync()).Route is { } lower) ifr = lower;
                vertical = VerticalPlanner.Compute(Total(Part(ifr.Points)), depFt, arrFt, vertical.CruiseFt, aircraft, track);
                IfrFlBox.Text = vertical.CruiseFl.ToString();
            }
        }

        IlsFinal? ilsFinal = null;
        string? ilsNote = null;
        if (ifrAfter && IfrIlsCheck.IsChecked == true)
            (ifr, ilsFinal, ilsNote) = IlsPlanner.Apply(ifr, _ils, Chosen(IfrArrRunwayBox), arrFt);

        var part = FlightRules.IfrPart(_route)!.Value;
        if (part.To - part.From > 1 && MessageBox.Show(this, Loc.Get("Rules_Remplacer_la_partie_IFR"), Loc.Get("Ifr_Route_IFR"),
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return false;

        var slice = ToRouteWaypoints(ifr, ilsFinal);
        if (ifrAfter) slice.Insert(0, join); else slice.Add(join);
        if (vertical is not null && aircraft is not null)
        {
            var computed = slice.Where(w => w != join).ToList();
            DropUnreachableAltitudes(computed, vertical.CruiseFt);
            InsertVerticalPoints(slice, vertical);
            // Chaque point de la partie IFR porte son altitude : le reste du vol garde l'altitude de croisière à vue.
            double total = Total(slice), along = 0;
            for (int i = 0; i < slice.Count; i++)
            {
                if (i > 0) along += NavMath.DistanceNm(slice[i - 1], slice[i]);
                var w = slice[i];
                if (w == join || w.IsAirport || w.AltitudeFt is not null) continue;
                double ft = Math.Min(vertical.CruiseFt, Math.Min(depFt + aircraft.ClimbFtPerNm * along, arrFt + aircraft.DescentFtPerNm * (total - along)));
                w.AltitudeFt = Math.Round(ft / 100) * 100;
            }
        }

        var route = ifrAfter ? _route.Take(k).Concat(slice).ToList() : slice.Concat(_route.Skip(k + 1)).ToList();
        _route.Clear();
        foreach (var w in route) _route.Add(w);
        AfterRulesChange();
        FitRoute();

        IfrStatus.Foreground = System.Windows.Media.Brushes.LightGreen;
        IfrStatus.Text = Loc.F("Ifr_Route_summary", ifr.Description, ifr.DistanceNm, ifr.Points.Count)
            + (ilsFinal is not null && ilsNote is null ? "\n" + ilsFinal.Summary : "") + (ilsNote is not null ? "\n" + ilsNote : "");
        return true;
    }

    /// <summary>« Vol mixte : VFR de A à B, puis IFR jusqu'à C », ou null si le vol n'est pas mixte.</summary>
    private string? RulesSummary()
    {
        int k = FlightRules.SwitchIndex(_route);
        if (k < 0) return null;
        var route = _route.ToList();
        static string Name(Waypoint w) => w.Icao ?? w.Name;
        double before = Total(route.Take(k + 1).ToList()), after = Total(route.Skip(k).ToList());
        return Loc.F(Loc.FormatCulture, route[k].Rules == FlightRules.Ifr ? "Rules_Resume_VFR_IFR" : "Rules_Resume_IFR_VFR",
            Name(route[0]), Name(route[k]), before, Name(route[^1]), after);
    }
}
