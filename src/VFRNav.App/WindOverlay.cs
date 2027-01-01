using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace VFRNav.App;

/// <summary>Une flèche à animer : position géographique, cap vers où va le vent, et portion de la flèche en unités d'écran depuis ce point.</summary>
public readonly record struct WindStreak(double Lat, double Lon, double HeadingDeg, double SpeedKt, double From, double To);

/// <summary>
/// Petits traits qui défilent le long des flèches de vent, d'autant plus vite que le vent est fort.
/// Posé par-dessus la carte : seul ce calque est redessiné, pas la carte.
/// </summary>
public sealed class WindOverlay : FrameworkElement
{
    private static readonly Pen Streak = Freeze(new Pen(new SolidColorBrush(Color.FromRgb(255, 255, 255)), 2.6) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round });
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(40) };
    private IReadOnlyList<WindStreak> _streaks = [];
    private bool _animate;

    /// <summary>Position à l'écran d'un point géographique.</summary>
    public Func<double, double, Point>? Project { get; set; }

    public WindOverlay()
    {
        IsHitTestVisible = false;
        ClipToBounds = true;
        _timer.Tick += (_, _) => InvalidateVisual();
    }

    public void Show(IReadOnlyList<WindStreak> streaks, bool animate)
    {
        _streaks = streaks;
        _animate = animate;
        _timer.IsEnabled = animate && streaks.Count > 0;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (!_animate || Project is null) return;
        double seconds = _clock.Elapsed.TotalSeconds;
        foreach (var s in _streaks)
        {
            var origin = Project(s.Lat, s.Lon);
            if (origin.X < -50 || origin.Y < -50 || origin.X > ActualWidth + 50 || origin.Y > ActualHeight + 50) continue;
            double angle = s.HeadingDeg * Math.PI / 180;
            double dx = Math.Sin(angle), dy = -Math.Cos(angle);
            // Environ un passage toutes les 2,5 s par vent faible, deux par seconde vers 100 kt. Le décalage évite que tout batte ensemble.
            double phase = (seconds * (0.35 + s.SpeedKt / 60) + Math.Abs(s.Lat * 7.3 + s.Lon * 3.1)) % 1;
            double length = s.To - s.From, dash = Math.Min(8, length / 3);
            double head = s.From + phase * (length + dash);
            double a = Math.Max(s.From, head - dash), b = Math.Min(s.To, head);
            if (b > a) dc.DrawLine(Streak, new Point(origin.X + dx * a, origin.Y + dy * a), new Point(origin.X + dx * b, origin.Y + dy * b));
        }
    }

    private static Pen Freeze(Pen pen) { pen.Freeze(); return pen; }
}
