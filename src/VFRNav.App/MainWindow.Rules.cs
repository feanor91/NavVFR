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

// ---------- Vol mixte : passages entre VFR et IFR à des points de la route ----------
public partial class MainWindow
{
    /// <summary>Vrai quand le vol comporte à la fois de l'IFR et du VFR.</summary>
    private bool Mixed => FlightRules.IsMixed(_route);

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
                Add(Loc.F("Rules_A_partir_du_point", r), index >= 0 && index < _route.Count - 1, () => SetSwitch(index, r));
        }

        if (click is null && StarEntry() is { } entry)
            Add(Loc.F("Rules_Entree_de_STAR", entry.Star, FixKey.Display(entry.Fix.Ident)), _route.Count >= 2, () => SwitchAtStarEntry(entry.Fix));

        menu.Items.Add(new Separator());
        if (click is null)
            Add(Loc.Get("Rules_Supprimer_point"), index >= 0 && index < _route.Count && _route[index].Rules is not null, () => { _route[index].Rules = null; AfterRulesChange(); });
        Add(Loc.Get("Rules_Supprimer"), _route.Any(w => w.Rules is not null), RemoveSwitches);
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
        _route.Insert(index, new Waypoint
        {
            Name = rules == FlightRules.Ifr ? "VFR-IFR" : "IFR-VFR", Lat = Math.Round(lat, 5), Lon = Math.Round(lon, 5), Rules = rules,
        });
        AfterRulesChange(compute: true);
    }

    private void SetSwitch(int index, string rules)
    {
        if (!FlightRules.Set(_route, index, rules)) return;
        AfterRulesChange(compute: true);
    }

    private void RemoveSwitches()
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
        // La bascule précède l'arrivée ; tout ce qui la suivrait sera recalculé avec la STAR.
        _route.Insert(_route.Count - 1, new Waypoint { Name = FixKey.Display(fix.Ident), Lat = fix.Lat, Lon = fix.Lon, Rules = FlightRules.Ifr });
        AfterRulesChange(compute: true);
    }

    /// <summary>Bascules posées ou retirées : panneaux, carte et log suivent ; la partie IFR qui manque se calcule aussitôt.</summary>
    private async void AfterRulesChange(bool compute = false)
    {
        ApplyRules();
        if (!compute || !NeedsMixedIfrRoute()) return;
        if (!await ComputeIfrRouteAsync(onlyNeeded: true) && IfrStatus.Text.Length > 0)
            MessageBox.Show(this, IfrStatus.Text, Loc.Get("Ifr_Route_IFR"), MessageBoxButton.OK, MessageBoxImage.Information);
        PlanStatus.Text = IfrStatus.Text;
    }

    private void ApplyRules()
    {
        // Vol mixte : la croisière par défaut est celle de la partie à vue (les points IFR portent leur altitude).
        if (Mixed) _mode = FlightMode.Vfr;
        else if (FlightRules.Segments(_route) is [var only]) _mode = only.Ifr ? FlightMode.Ifr : FlightMode.Vfr;
        RefreshRouteGrids();
        AfterAircraftChange();
        RefreshRoute();
    }

    // ---------- calcul des parties IFR ----------

    /// <summary>Altitude au point de bascule d'un vol militaire tant que le relief n'a pas donné celle du RTBA.</summary>
    private const double MilitaryJoinFt = 2000;

    /// <summary>Parties IFR calculables d'un vol mixte : celle du départ (SID) et celle de l'arrivée (STAR).</summary>
    private IEnumerable<RulesSegment> EndIfrSegments() =>
        !Mixed ? [] : FlightRules.Segments(_route).Where(s => s.Ifr && (s.From == 0 || s.To == _route.Count - 1));

    /// <summary>Vrai quand cette partie IFR reste à calculer : ligne directe, points posés à la main ou du RTBA, ou autre terrain.</summary>
    private bool NeedsCompute(RulesSegment segment)
    {
        bool toArrival = segment.To == _route.Count - 1;
        string code = ResolveIfrCode(toArrival ? IfrArrBox.Text : IfrDepBox.Text);
        if (AirportByCode(code) is null && _ifrData.Find(code) is null) return false;
        var end = _route[toArrival ? segment.To : segment.From];
        if (end.Icao is not { } icao || !string.Equals(ResolveIfrCode(icao), code, StringComparison.OrdinalIgnoreCase)) return true;
        return !_route.Skip(segment.From + 1).Take(segment.To - segment.From - 1).Any(w => w.IfrComputed);
    }

    private bool NeedsMixedIfrRoute() => EndIfrSegments().Any(NeedsCompute);

    /// <summary>
    /// Calcule les parties IFR du départ et de l'arrivée d'un vol mixte ; le reste de la route ne change pas.
    /// <paramref name="onlyNeeded"/> laisse en place une partie déjà calculée.
    /// </summary>
    private async Task<bool> ComputeMixedIfrRouteAsync(IfrPlanOptions options, int? fl, bool onlyNeeded)
    {
        var lines = new List<string>();
        // L'arrivée d'abord : la remplacer ne décale pas les points du départ.
        foreach (bool arrival in new[] { true, false })
        {
            var segment = EndIfrSegments().FirstOrDefault(s => (s.To == _route.Count - 1) == arrival);
            if (segment is null || (onlyNeeded && !NeedsCompute(segment))) continue;
            if (await ComputeSegmentAsync(segment, arrival, options, fl, onlyNeeded) is not { } line) return false;
            lines.Add(line);
        }
        IfrStatus.Foreground = System.Windows.Media.Brushes.LightGreen;
        IfrStatus.Text = lines.Count > 0 ? string.Join("\n", lines) : Loc.Get("Rules_Rien_a_calculer");
        RefreshVerticalInfo();
        return true;
    }

    private async Task<string?> ComputeSegmentAsync(RulesSegment segment, bool arrival, IfrPlanOptions options, int? fl, bool onlyNeeded)
    {
        var join = _route[arrival ? segment.From : segment.To];
        string dep = ResolveIfrCode(IfrDepBox.Text), arr = ResolveIfrCode(IfrArrBox.Text);
        // En militaire, on bascule depuis la basse altitude, pas depuis la croisière : le calcul du RTBA affinera cette valeur.
        if (_military) join.AltitudeFt ??= MilitaryJoinFt;
        double vfrFt = join.AltitudeFt ?? Parse(VfrAltBox, 2500);
        options.FlightLevel = fl;

        async Task<IfrPlanResult> PlanAsync()
        {
            using var busy = BeginBusy(Loc.Get("Busy_Calcul_de_la_route_IFR"));
            await FlushUiAsync();
            EnsureProcedures(dep, arr);
            var data = _ifrData;
            double lat = join.Lat, lon = join.Lon;
            return await Task.Run(() => arrival ? IfrRouter.PlanFrom(data, lat, lon, arr, options) : IfrRouter.PlanTo(data, dep, lat, lon, options));
        }

        var result = await PlanAsync();
        if (result.Route is not { } ifr)
        {
            IfrStatus.Foreground = System.Windows.Media.Brushes.Gold;
            IfrStatus.Text = result.Error + MissingDataHint(dep, arr);
            return null;
        }

        double depFt = arrival ? vfrFt : AirportByCode(dep)?.ElevationFt ?? 0;
        double arrFt = arrival ? AirportByCode(arr)?.ElevationFt ?? 0 : vfrFt;
        List<Waypoint> Outline(IEnumerable<IfrRoutePoint> points)
        {
            var list = points.Select(p => new Waypoint { Lat = p.Lat, Lon = p.Lon }).ToList();
            if (arrival) list.Insert(0, join); else list.Add(join);
            return list;
        }

        VerticalPlan? vertical = null;
        var aircraft = AircraftFor(FlightMode.Ifr);
        if (aircraft is not null)
        {
            var outline = Outline(ifr.Points);
            double track = MagneticTrack(outline[0], outline[^1]);
            double requested = fl is { } asked ? asked * 100.0 : RequestedIfrCruiseFt(aircraft);
            vertical = VerticalPlanner.Compute(Total(outline), depFt, arrFt, requested, aircraft, track);
            if (vertical.Limited)
            {
                options.FlightLevel = vertical.CruiseFl;
                if ((await PlanAsync()).Route is { } lower) ifr = lower;
                vertical = VerticalPlanner.Compute(Total(Outline(ifr.Points)), depFt, arrFt, vertical.CruiseFt, aircraft, track);
            }
        }

        IlsFinal? ilsFinal = null;
        string? ilsNote = null;
        if (arrival && IfrIlsCheck.IsChecked == true)
            (ifr, ilsFinal, ilsNote) = IlsPlanner.Apply(ifr, _ils, Chosen(IfrArrRunwayBox), arrFt);

        // Les points RTBA d'une partie passée en IFR se remplacent sans question ; ceux posés à la main, non.
        var replaced = _route.Skip(segment.From + 1).Take(segment.To - segment.From - 1).ToList();
        bool worthAsking = replaced.Any(w => !LowLevelRouter.IsGenerated(w) && (!onlyNeeded || !w.IfrComputed));
        if (worthAsking && MessageBox.Show(this, Loc.Get("Rules_Remplacer_la_partie_IFR"), Loc.Get("Ifr_Route_IFR"),
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
        {
            IfrStatus.Text = "";
            return null;
        }

        var slice = ToRouteWaypoints(ifr, ilsFinal);
        foreach (var w in slice) w.IfrComputed = true;
        if (arrival) slice.Insert(0, join); else slice.Add(join);
        if (vertical is not null && aircraft is not null)
        {
            DropUnreachableAltitudes(slice.Where(w => w != join), vertical.CruiseFt);
            InsertVerticalPoints(slice, vertical);
            // Chaque point de la partie IFR porte son altitude : le reste du vol garde l'altitude de croisière à vue.
            double total = Total(slice), along = 0;
            for (int i = 0; i < slice.Count; i++)
            {
                if (i > 0) along += NavMath.DistanceNm(slice[i - 1], slice[i]);
                var w = slice[i];
                if (w == join) continue;
                w.IfrComputed = true;
                if (w.IsAirport || w.AltitudeFt is not null) continue;
                double ft = Math.Min(vertical.CruiseFt, Math.Min(depFt + aircraft.ClimbFtPerNm * along, arrFt + aircraft.DescentFtPerNm * (total - along)));
                w.AltitudeFt = Math.Round(ft / 100) * 100;
            }
        }

        var route = arrival
            ? _route.Take(segment.From).Concat(slice).ToList()
            : slice.Concat(_route.Skip(segment.To + 1)).ToList();
        // Le départ recalculé est un point neuf : il reste marqué IFR tant que le reste de la route ne le dit pas.
        if (!arrival) route[0].Rules = FlightRules.Ifr;
        _route.Clear();
        foreach (var w in route) _route.Add(w);
        ApplyRules();
        FitRoute();

        return Loc.F("Ifr_Route_summary", ifr.Description, ifr.DistanceNm, ifr.Points.Count)
            + (ilsFinal is not null && ilsNote is null ? "\n" + ilsFinal.Summary : "") + (ilsNote is not null ? "\n" + ilsNote : "");
    }

    /// <summary>« Vol mixte : IFR de A à B, puis VFR de B à C… », ou null si le vol n'est pas mixte.</summary>
    private string? RulesSummary()
    {
        var route = _route.ToList();
        var segments = FlightRules.Segments(route);
        if (segments.Count < 2) return null;
        static string Name(Waypoint w) => w.Icao ?? w.Name;
        var parts = segments.Select(s => Loc.F(Loc.FormatCulture, "Rules_Partie", s.Ifr ? "IFR" : "VFR",
            Name(route[s.From]), Name(route[s.To]), Total(route.GetRange(s.From, s.To - s.From + 1))));
        return Loc.F("Rules_Resume", string.Join(Loc.Get("Rules_Puis"), parts));
    }
}
