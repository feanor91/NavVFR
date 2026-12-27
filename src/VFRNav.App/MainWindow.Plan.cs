using System.IO;
using System.Net.Http;
using System.Windows;
using VFRNav.Core.Models;
using VFRNav.Core.Services;
using VFRNav.Core.Aerodromes;
using VFRNav.Core.Weather;
using VFRNav.Core.Localization;

namespace VFRNav.App;

// ---------- Calcul du plan de vol : relief, zones, balises, météo, puis feuille de route ----------
public partial class MainWindow
{
    private TerrainService? _terrainService;
    private SigmetService? _sigmetService;
    private ObstacleService? _obstacleService;

    private async void CalculatePlan_Click(object sender, RoutedEventArgs e)
    {
        PlanButton.IsEnabled = false;
        // En IFR, le plan part de la route calculée : on la calcule d'abord si ce n'est pas fait.
        if (NeedsIfrRoute() && !await ComputeIfrRouteAsync(onlyNeeded: true))
        {
            PlanStatus.Text = IfrStatus.Text;
            PlanButton.IsEnabled = true;
            return;
        }
        if (_route.Count < 2)
        {
            PlanStatus.Text = Loc.Get("Plan_Il_faut_au_moins_deux");
            PlanButton.IsEnabled = true;
            return;
        }
        using var cts = new CancellationTokenSource();
        using var busy = BeginBusy(Loc.Get("Busy_Calcul_du_plan"), () => cts.Cancel());
        PlanStatus.Text = Loc.Get("Plan_Calcul_du_plan_de_vol");
        SetBusyDetail(PlanStatus.Text);
        try
        {
            string lowLevelNote = _military ? await ApplyLowLevelRouteAsync(cts.Token) : "";
            var route = _route.ToList();
            var p = ReadParams();
            var log = ComputeRouteLog(route, p);
            var samples = RouteGeometry.Sample(route, 1);

            // Relief (service en ligne) : un échec n'empêche pas la feuille, il y est signalé.
            TerrainProfile? terrain = null;
            string? terrainNote = null;
            PlanStatus.Text = Loc.Get("Plan_Calcul_du_relief_sous_la");
            SetBusyDetail(PlanStatus.Text);
            try { terrain = await (_terrainService ??= new TerrainService(_http)).ProfileAsync(route, 1, cts.Token); }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException or InvalidOperationException)
            {
                terrainNote = Loc.Get("Live_Relief_indisponible") + ex.Message;
            }
            cts.Token.ThrowIfCancellationRequested();

            // Obstacles (OpenStreetMap) : service public parfois saturé, un échec n'empêche pas la feuille.
            IReadOnlyList<RouteObstacle> obstacles = [];
            string? obstacleNote = null;
            PlanStatus.Text = Loc.Get("Plan_Recherche_des_obstacles_pres_de");
            SetBusyDetail(PlanStatus.Text);
            try
            {
                _terrainService ??= new TerrainService(_http);
                obstacles = await (_obstacleService ??= new ObstacleService(_http)).FindAsync(route, _terrainService, 2, cts.Token);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException or InvalidOperationException)
            {
                obstacleNote = Loc.Get("Plan_Obstacles_indisponibles") + ex.Message;
            }
            cts.Token.ThrowIfCancellationRequested();

            _planObstacles = obstacles;
            _planSignature = Signature(route, p.CruiseAltFt);

            var relevant = _airspaces.Where(z => z.Kind is not (AirspaceKind.Sector or AirspaceKind.Other));
            var altitudes = NewAltitudeProfile(route, p.CruiseAltFt);
            var crossings = RouteAnalysis.AirspacesAlong(samples, relevant, altitudes);
            var briefings = PointBriefings.ForRoute(route, p.CruiseAltFt, _airspaces.Where(z => z.Kind != AirspaceKind.Other).ToList(), AerodromeFrequencies);
            var navaids = RouteAnalysis.NavaidsAlong(route, _navaids, 15);

            PlanStatus.Text = Loc.Get("Plan_Recuperation_de_la_meteo");

            SetBusyDetail(PlanStatus.Text);
            var (airports, weatherNote) = await BuildAirportBriefsAsync(route);

            // SIGMET en vigueur sur la route : un échec réseau n'empêche pas la feuille, il y est signalé.
            PlanStatus.Text = Loc.Get("Plan_Recherche_des_SIGMET");
            SetBusyDetail(PlanStatus.Text);
            SigmetReport? sigmets = null;
            string? sigmetNote = null;
            try
            {
                var all = await (_sigmetService ??= new SigmetService(_http)).GetAsync();
                var now = DateTimeOffset.UtcNow;
                sigmets = new SigmetReport(SigmetAnalysis.AlongRoute(route, altitudes, all, now, TimeSpan.FromMinutes(log.TotalMinutes)), SigmetAnalysis.CountActive(all, now), now);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidDataException)
            {
                sigmetNote = Loc.Get("Sigmet_Unavailable") + ex.Message;
            }

            // Graphique de l'onglet « Profil » et image pour la feuille.
            string? message = terrainNote ?? (_airspaces.Count == 0 ? Loc.Get("Plan_Zones_non_chargees_cle_OpenAIP") : null);
            ProfileView.SetData(terrain, p.CruiseAltFt, route, crossings, terrainNote, obstacles, altitudes);
            ProfileStatus.Text = message ?? Loc.F("Plan_passage_s_de_zone_point", crossings.Count, (terrain?.MaxFt ?? 0), obstacles.Count) + CruiseSummary();
            var snapshot = new ProfileChart();
            snapshot.SetData(terrain, p.CruiseAltFt, route, crossings, terrainNote, obstacles, altitudes);
            var image = terrain is null ? null : ProfileChart.Snapshot(snapshot, 700, 270);

            PlanStatus.Text = Loc.Get("Forecast_Chargement");

            SetBusyDetail(PlanStatus.Text);
            await ShowForecastAsync(route, p, cts.Token);
            log = ComputeRouteLog(route, p);   // le vent prévu vient d'arriver, s'il est demandé
            var input = new FlightSheetInput(route, p, log, terrain, terrainNote, crossings, navaids, obstacles, obstacleNote, airports, image, weatherNote, DateTimeOffset.Now, briefings, altitudes, AlternateLines(_mode), sigmets, sigmetNote, _forecastRows.Count > 0 ? _forecastRows : null, DepartureUtc(), _mode == FlightMode.Ifr || Mixed ? VerticalLines() : null,
                FuelOnBoardLine(), ActiveAircraft is { } plane ? FuelCheck.Message(plane, _mode, log) : null);
            var document = FlightSheetBuilder.Build(input);
            string title = Loc.F("Plan_Feuille_de_route", route[0].Icao ?? route[0].Name, route[^1].Icao ?? route[^1].Name);
            new FlightSheetWindow(document, title) { Owner = this }.Show();
            PlanStatus.Text = Loc.F("Plan_Plan_calcule_NM_L", log.TotalDistanceNm, NavMath.FormatTime(log.TotalMinutes), log.TotalFuelL)
                + (lowLevelNote.Length > 0 ? "\n" + lowLevelNote : "");
            SetBusyDetail(PlanStatus.Text);
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
            PlanStatus.Text = Loc.Get("Plan_Calcul_arrete");
        }
        catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException or TaskCanceledException)
        {
            PlanStatus.Text = Loc.Get("Plan_Calcul_interrompu") + ex.Message;
            SetBusyDetail(PlanStatus.Text);
        }
        finally { PlanButton.IsEnabled = true; }
    }

    /// <summary>
    /// Remplace les points RTBA de la route par un nouvel itinéraire entre les points saisis, avec des altitudes calées sur le relief.
    /// Rend la phrase à afficher sous le résultat.
    /// </summary>
    private async Task<string> ApplyLowLevelRouteAsync(CancellationToken ct)
    {
        var zones = _airspaces.Where(z => z.IsRtba).ToList();
        if (zones.Count == 0) return Loc.Get("LowLevel_Aucune_zone");

        var anchors = _route.Where(w => !LowLevelRouter.IsGenerated(w) || w.Rules is not null).ToList();
        var built = new List<Waypoint> { anchors.Count > 0 ? anchors[0] : _route[0] };
        double networkNm = 0, outsideNm = 0;
        int number = 1;
        for (int i = 1; i < anchors.Count; i++)
        {
            var (a, b) = (anchors[i - 1], anchors[i]);
            if (!FlightRules.IsIfrLeg(anchors, i - 1) && await Task.Run(() => LowLevelRouter.Find((a.Lat, a.Lon), (b.Lat, b.Lon), zones), ct) is { } path)
            {
                networkNm += path.NetworkNm;
                outsideNm += path.OutsideNm;
                // Un point de bascule garde son nom (« RTBA4 ») : la numérotation le saute pour ne pas le doubler.
                built.AddRange(path.Points.Select(p =>
                {
                    while (anchors.Any(w => w.Name == LowLevelRouter.PointName(number))) number++;
                    return new Waypoint { Name = LowLevelRouter.PointName(number++), Lat = p.Lat, Lon = p.Lon };
                }));
            }
            built.Add(b);
        }
        if (number == 1) return Loc.Get("LowLevel_Pas_d_itineraire");

        string note = Loc.F(VFRNav.Core.Localization.Loc.FormatCulture, "LowLevel_Resume", networkNm, outsideNm);
        try
        {
            var terrain = await (_terrainService ??= new TerrainService(_http)).ProfileAsync(built, 1, ct);
            for (int i = 0; i < built.Count; i++)
            {
                if (!LowLevelRouter.IsGenerated(built[i])) continue;
                // Le relief des tronçons du réseau qui touchent le point ; le transit depuis le terrain n'en fait pas partie.
                var legs = new[] { i - 1, i }.Where(l => l >= 0 && l + 1 < built.Count && LowLevelRouter.IsGenerated(built[l]) && LowLevelRouter.IsGenerated(built[l + 1])).ToList();
                if (legs.Count == 0) legs = [i];
                double ground = legs.Max(l => terrain.LegMaxFt(l) ?? 0);
                built[i].AltitudeFt = Math.Ceiling((ground + LowLevelRouter.HeightAglFt(zones, built[i].Lat, built[i].Lon)) / 100) * 100;
            }
            // Chaque point de bascule prend l'altitude du point très basse altitude qui le touche.
            for (int k = 0; k < built.Count; k++)
            {
                if (built[k].Rules is not { } rules) continue;
                int side = rules == FlightRules.Ifr ? k - 1 : k + 1;
                if (side >= 0 && side < built.Count && LowLevelRouter.IsGenerated(built[side]) && built[side].AltitudeFt is { } ft) built[k].AltitudeFt = ft;
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or System.Text.Json.JsonException or InvalidOperationException)
        {
            note += " " + Loc.Get("LowLevel_Sans_relief") + " (" + ex.Message + ")";
        }
        ct.ThrowIfCancellationRequested();

        _route.Clear();
        foreach (var w in built) _route.Add(w);
        return note;
    }

    /// <summary>Fiche et météo décodée de chaque terrain de la route ; la météo manquante n'est pas bloquante.</summary>
    private async Task<(IReadOnlyList<AirportBrief> Briefs, string? Note)> BuildAirportBriefsAsync(IReadOnlyList<Waypoint> route)
    {
        var airports = route.Where(w => w.IsAirport).DistinctBy(w => w.Icao).ToList();
        IReadOnlyList<DecodedReport> metars = [], tafs = [];
        string? note = null;
        if (airports.Count > 0)
        {
            try
            {
                var (metarRaw, tafRaw) = await (_weatherService ??= new WeatherService(_http)).GetAsync(airports.Select(a => a.Icao!));
                metars = WeatherDecoder.DecodeMetars(metarRaw);
                tafs = WeatherDecoder.DecodeTafs(tafRaw);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
            {
                note = Loc.Get("Plan_Meteo_indisponible_au_moment_du") + ex.Message;
            }
        }
        var briefs = airports.Select(a => new AirportBrief(a, _aerodromes?.Find(a.Icao!),
            metars.FirstOrDefault(m => m.Station == a.Icao), tafs.FirstOrDefault(t => t.Station == a.Icao))).ToList();
        return (briefs, note);
    }
}
