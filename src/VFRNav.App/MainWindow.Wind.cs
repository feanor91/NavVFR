using System.Windows;
using Mapsui;
using Mapsui.Layers;
using Mapsui.Projections;
using Mapsui.Styles;
using VFRNav.Core.Models;
using VFRNav.Core.Services;
using VFRNav.Core.Weather;

namespace VFRNav.App;

// ---------- Vent observé (METAR) dessiné sur la carte ----------
public partial class MainWindow
{
    /// <summary>Au plus une station par case de cette taille à l'écran, pour que les flèches restent lisibles.</summary>
    private const double WindCellPixels = 58;

    private readonly MemoryLayer _windLayer = new("wind");
    private readonly Dictionary<string, StationWeather> _stationWeather = new(StringComparer.OrdinalIgnoreCase);
    private IReadOnlyList<Airport> _windStations = [];
    private Dictionary<string, Airport> _airportsByIdent = new(StringComparer.OrdinalIgnoreCase);
    private IReadOnlyList<Airport> _airportsByIdentSource = [];

    private void Wind_Click(object sender, RoutedEventArgs e)
    {
        _wxDirty = true;
        if (_airports.Count > 0) ApplyAirportFilter();
    }

    private void ApplyWindLayer()
    {
        if (!ReferenceEquals(_airportsByIdentSource, _airports))
        {
            _airportsByIdentSource = _airports;
            _airportsByIdent = _airports.DistinctBy(a => a.Ident, StringComparer.OrdinalIgnoreCase).ToDictionary(a => a.Ident, StringComparer.OrdinalIgnoreCase);
        }

        if (WindCheck.IsChecked != true) _windStations = [];
        else
        {
            var candidates = _stationWeather.Keys.Select(k => _airportsByIdent.GetValueOrDefault(k)).OfType<Airport>();
            double cell = WindCellPixels * MapControl.Map.Navigator.Viewport.Resolution;
            _windStations = AirportDisplay.Select(candidates, VisibleBounds(), cell).Shown;
        }
        _windLayer.Features = _windStations.SelectMany(WindFeatures).ToList();
        _windLayer.DataHasChanged();
        UpdateWindStreaks();
    }

    private IEnumerable<IFeature> WindFeatures(Airport a)
    {
        var station = _stationWeather[a.Ident];
        _wx.TryGetValue(a.Ident, out var wx);
        var color = CategoryColor(wx.Category);
        var (x, y) = SphericalMercator.FromLonLat(a.Lon, a.Lat);
        var f = new PointFeature(new MPoint(x, y));
        f["ident"] = a.Ident;

        // La flèche pointe vers où va le vent ; le METAR donne d'où il vient.
        double? to = station.Wind is { DirectionTrueDeg: { } from } wind && Math.Round(wind.SpeedKt) > 0 ? (from + 180) % 360 : null;
        if (to is { } heading)
            f.Styles.Add(new ImageStyle { Image = new Mapsui.Styles.Image { Source = WindIcons.Arrow }, SymbolScale = 0.62, SymbolRotation = heading });
        f.Styles.Add(new ImageStyle
        {
            Image = new Mapsui.Styles.Image { Source = WindIcons.Station(station.Sky, new SkiaSharp.SKColor((byte)color.R, (byte)color.G, (byte)color.B)) },
            SymbolScale = 0.5
        });
        f.Styles.Add(new LabelStyle
        {
            Text = a.Ident,
            Offset = new Offset(0, 19),
            ForeColor = Color.FromArgb(255, 11, 42, 85),
            BackColor = new Brush(Color.FromArgb(160, 255, 255, 255)),
            Font = new Font { Size = 10 },
            MaxVisible = 400
        });

        string label = StationWind.Label(station.Wind);
        if (label.Length > 0)
        {
            double angle = (to ?? 90) * Math.PI / 180;
            f.Styles.Add(new LabelStyle
            {
                Text = label,
                Offset = new Offset(Math.Sin(angle) * 40, -Math.Cos(angle) * 36),
                ForeColor = Color.FromArgb(255, 180, 245, 255),
                BackColor = new Brush(Color.FromArgb(215, 14, 40, 58)),
                Halo = null,
                Font = new Font { Size = 11 }
            });
        }
        yield return f;
    }
}
