using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using Mapsui;
using Mapsui.Layers;
using Mapsui.Projections;
using Mapsui.Styles;
using VFRNav.Core.Localization;
using VFRNav.Core.Services;
using VFRNav.Core.Weather;

namespace VFRNav.App;

// ---------- Vent en altitude (modèle GFS) et animation des flèches ----------
public partial class MainWindow
{
    private const double AloftSpacingPx = 150;

    private readonly MemoryLayer _aloftLayer = new("wind aloft");
    private readonly Dictionary<string, (DateTimeOffset At, IReadOnlyList<AloftWind> Winds)> _aloftCache = [];
    private IReadOnlyList<AloftWind> _aloft = [];
    private bool _aloftDirty = true;
    private bool _aloftBusy;

    private void InitWindAloft()
    {
        AloftLevelBox.ItemsSource = WindAloft.Levels;
        AloftLevelBox.SelectedItem = WindAloft.Levels.FirstOrDefault(l => l.Hpa == _settings.WindAloftHpa) ?? WindAloft.Levels[1];
        AloftCheck.IsChecked = _settings.ShowWindAloft;
        WindAnimCheck.IsChecked = _settings.AnimateWind;
        WindStreaks.Project = (lat, lon) => ToScreen(lon, lat);
    }

    private void Aloft_Click(object sender, RoutedEventArgs e) => AloftChanged();

    private void AloftLevel_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (IsLoaded) AloftChanged();
    }

    private void WindAnim_Click(object sender, RoutedEventArgs e) => UpdateWindStreaks();

    private void AloftChanged()
    {
        _aloft = [];
        DrawAloft();
        _aloftDirty = true;
    }

    private async Task RefreshWindAloftAsync()
    {
        if (AloftCheck.IsChecked != true)
        {
            AloftInfo.Text = "";
            return;
        }
        if (AloftLevelBox.SelectedItem is not AloftLevel level) return;
        var view = VisibleBounds();
        var viewport = MapControl.Map.Navigator.Viewport;
        if (viewport.Width <= 0) { _aloftDirty = true; return; }

        double degreesPerPixel = (view.MaxLon - view.MinLon) / viewport.Width;
        var points = WindAloft.Grid(view, AloftSpacingPx * degreesPerPixel);
        if (points.Count == 0) return;
        var hour = WindAloft.NearestHour(DepartureUtc());
        string url = WindAloft.Url(points, level.Hpa, hour);

        _aloftBusy = true;
        try
        {
            if (!_aloftCache.TryGetValue(url, out var hit) || DateTimeOffset.UtcNow - hit.At > TimeSpan.FromMinutes(30))
            {
                using var response = await _http.GetAsync(url);
                if (!response.IsSuccessStatusCode)
                {
                    AloftInfo.Text = (int)response.StatusCode == 429 ? Loc.Get("Forecast_Trop_de_requetes") : Loc.F("Aloft_indisponible", $"HTTP {(int)response.StatusCode}");
                    return;
                }
                var winds = WindAloft.Parse(await response.Content.ReadAsStringAsync(), points, level.Hpa);
                _aloftCache[url] = hit = (DateTimeOffset.UtcNow, winds);
            }
            // La case a pu être décochée ou le niveau changé pendant la requête.
            if (AloftCheck.IsChecked != true || !Equals(AloftLevelBox.SelectedItem, level)) { _aloftDirty = true; return; }
            _aloft = hit.Winds;
            AloftInfo.Text = _aloft.Count == 0
                ? Loc.F("Aloft_indisponible", Loc.Get("Aloft_pas_de_valeur"))
                : Loc.F("Aloft_Modele_GFS", hour.ToString("dd/MM HH:mm", CultureInfo.InvariantCulture));
            DrawAloft();
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidDataException)
        {
            AloftInfo.Text = Loc.F("Aloft_indisponible", ex.Message);
        }
        finally { _aloftBusy = false; }
    }

    private void DrawAloft()
    {
        _aloftLayer.Features = _aloft.Select(AloftFeature).ToList();
        _aloftLayer.DataHasChanged();
        UpdateWindStreaks();
        MapControl.Refresh();
    }

    private static IFeature AloftFeature(AloftWind w)
    {
        var (x, y) = SphericalMercator.FromLonLat(w.Lon, w.Lat);
        var f = new PointFeature(new MPoint(x, y));
        double to = (w.DirectionFromDeg + 180) % 360, angle = to * Math.PI / 180;
        f.Styles.Add(new ImageStyle { Image = new Mapsui.Styles.Image { Source = WindIcons.AloftArrow }, SymbolScale = 0.8, SymbolRotation = to });
        f.Styles.Add(new LabelStyle
        {
            Text = Math.Round(w.SpeedKt).ToString("0", CultureInfo.InvariantCulture),
            Offset = new Offset(Math.Sin(angle) * 32, -Math.Cos(angle) * 30),
            ForeColor = Color.FromArgb(255, 226, 200, 255),
            BackColor = new Brush(Color.FromArgb(215, 40, 22, 64)),
            Halo = null,
            Font = new Font { Size = 11 }
        });
        return f;
    }

    /// <summary>Recense les flèches visibles (au sol et en altitude) pour le calque animé.</summary>
    private void UpdateWindStreaks()
    {
        var streaks = new List<WindStreak>();
        foreach (var a in _windStations)
            if (_stationWeather.TryGetValue(a.Ident, out var s) && s.Wind is { DirectionTrueDeg: { } from } wind && Math.Round(wind.SpeedKt) > 0)
                streaks.Add(new WindStreak(a.Lat, a.Lon, (from + 180) % 360, wind.SpeedKt, 10, 33));
        foreach (var w in _aloft)
            streaks.Add(new WindStreak(w.Lat, w.Lon, (w.DirectionFromDeg + 180) % 360, w.SpeedKt, -19, 19));
        WindStreaks.Show(streaks, WindAnimCheck.IsChecked == true);
    }
}
