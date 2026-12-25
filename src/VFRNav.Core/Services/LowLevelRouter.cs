using System.Text.RegularExpressions;
using VFRNav.Core.Models;

namespace VFRNav.Core.Services;

/// <summary>Itinéraire très basse altitude entre deux points : points intermédiaires et milles dans / hors du réseau.</summary>
public sealed record LowLevelPath(IReadOnlyList<(double Lat, double Lon)> Points, double NetworkNm, double OutsideNm);

/// <summary>
/// Cherche un chemin qui reste dans les zones du réseau très basse altitude (RTBA). Les données ne donnent que le
/// contour des zones, pas l'axe de vol : le chemin est calculé sur une grille, au plus près du milieu des couloirs,
/// et ne sort du réseau que pour le rejoindre, le quitter ou franchir un trou.
/// </summary>
public static partial class LowLevelRouter
{
    private const double CellNm = 1.5;
    private const double OutsideCost = 4;
    private const double MinNetworkNm = 15;
    private const double ToleranceNm = 3;
    private const string Prefix = "RTBA";

    [GeneratedRegex("^" + Prefix + "[0-9]+$")]
    private static partial Regex GeneratedName();

    /// <summary>Nom du n-ième point ajouté par le calcul (à partir de 1).</summary>
    public static string PointName(int number) => Prefix + number;

    /// <summary>Vrai pour un point ajouté par le calcul (il est recalculé à chaque fois).</summary>
    public static bool IsGenerated(Waypoint w) => !w.IsAirport && GeneratedName().IsMatch(w.Name);

    /// <summary>Hauteur au-dessus du sol à tenir en un point : 500 ft, ou 200 ft au-dessus du plancher de la zone la plus basse.</summary>
    public static double HeightAglFt(IEnumerable<Airspace> zones, double lat, double lon)
    {
        var floors = zones.Where(z => z.IsRtba && z.Contains(lon, lat)).Select(z => z.LowerFt).ToList();
        return floors.Count == 0 ? 500 : Math.Max(500, floors.Min() + 200);
    }

    /// <summary>Null si aucun passage par le réseau n'a d'intérêt entre ces deux points.</summary>
    public static LowLevelPath? Find((double Lat, double Lon) from, (double Lat, double Lon) to, IEnumerable<Airspace> zones)
    {
        var network = zones.Where(z => z.IsRtba).ToList();
        if (network.Count == 0) return null;

        var all = network.SelectMany(z => z.Rings).SelectMany(r => r).Select(p => (p.Lat, p.Lon)).Append(from).Append(to).ToList();
        double midLat = (all.Min(p => p.Lat) + all.Max(p => p.Lat)) / 2;
        double kx = 60 * Math.Cos(midLat * Math.PI / 180);
        double x0 = all.Min(p => p.Lon) * kx - 10, y0 = all.Min(p => p.Lat) * 60 - 10;
        int width = (int)((all.Max(p => p.Lon) * kx + 10 - x0) / CellNm) + 1;
        int height = (int)((all.Max(p => p.Lat) * 60 + 10 - y0) / CellNm) + 1;
        if ((long)width * height > 2_000_000) return null;

        var inside = new bool[width * height];
        foreach (var ring in network.SelectMany(z => z.Rings))
        {
            if (ring.Count < 3) continue;
            var pts = ring.Select(p => (X: (p.Lon * kx - x0) / CellNm, Y: (p.Lat * 60 - y0) / CellNm)).ToArray();
            int first = Math.Max(0, (int)pts.Min(p => p.Y)), last = Math.Min(height - 1, (int)pts.Max(p => p.Y) + 1);
            for (int row = first; row <= last; row++)
            {
                var cuts = new List<double>();
                for (int i = 0, j = pts.Length - 1; i < pts.Length; j = i++)
                    if ((pts[i].Y > row) != (pts[j].Y > row))
                        cuts.Add(pts[i].X + (pts[j].X - pts[i].X) * (row - pts[i].Y) / (pts[j].Y - pts[i].Y));
                cuts.Sort();
                for (int c = 0; c + 1 < cuts.Count; c += 2)
                    for (int col = Math.Max(0, (int)Math.Ceiling(cuts[c])); col <= Math.Min(width - 1, (int)cuts[c + 1]); col++)
                        inside[row * width + col] = true;
            }
        }

        // Distance (en cases, plafonnée) au bord du réseau : sert à préférer le milieu des couloirs.
        var clearance = new byte[inside.Length];
        for (byte depth = 1; depth <= 4; depth++)
            for (int i = 0; i < inside.Length; i++)
            {
                if (!inside[i] || clearance[i] != depth - 1) continue;
                int col = i % width, row = i / width;
                if (col > 0 && col < width - 1 && row > 0 && row < height - 1
                    && clearance[i - 1] >= depth - 1 && clearance[i + 1] >= depth - 1 && clearance[i - width] >= depth - 1 && clearance[i + width] >= depth - 1
                    && inside[i - 1] && inside[i + 1] && inside[i - width] && inside[i + width])
                    clearance[i] = depth;
            }

        int Cell((double Lat, double Lon) p) =>
            Math.Clamp((int)Math.Round((p.Lat * 60 - y0) / CellNm), 0, height - 1) * width + Math.Clamp((int)Math.Round((p.Lon * kx - x0) / CellNm), 0, width - 1);

        int start = Cell(from), goal = Cell(to);
        var cost = new double[inside.Length];
        Array.Fill(cost, double.MaxValue);
        var previous = new int[inside.Length];
        var done = new bool[inside.Length];
        var open = new PriorityQueue<int, double>();
        cost[start] = 0;
        open.Enqueue(start, 0);
        while (open.TryDequeue(out int current, out _))
        {
            if (current == goal) break;
            if (done[current]) continue;
            done[current] = true;
            int col = current % width, row = current / width;
            for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    int c = col + dx, r = row + dy;
                    if ((dx == 0 && dy == 0) || c < 0 || c >= width || r < 0 || r >= height) continue;
                    int next = r * width + c;
                    double factor = inside[next] ? 1 + 0.15 * (4 - clearance[next]) : OutsideCost;
                    double total = cost[current] + (dx != 0 && dy != 0 ? Math.Sqrt(2) : 1) * factor;
                    if (total >= cost[next]) continue;
                    cost[next] = total;
                    previous[next] = current;
                    open.Enqueue(next, total + Math.Sqrt(Math.Pow(c - goal % width, 2) + Math.Pow(r - goal / width, 2)));
                }
        }
        if (start == goal || cost[goal] == double.MaxValue) return null;

        var path = new List<int> { goal };
        while (path[^1] != start) path.Add(previous[path[^1]]);
        path.Reverse();

        double networkNm = 0, outsideNm = 0;
        for (int i = 1; i < path.Count; i++)
        {
            double step = CellNm * (Math.Abs(path[i] - path[i - 1]) is 1 || Math.Abs(path[i] - path[i - 1]) == width ? 1 : Math.Sqrt(2));
            if (inside[path[i]]) networkNm += step; else outsideNm += step;
        }
        if (networkNm < MinNetworkNm) return null;

        // Simplification : on garde les virages, sans laisser une corde sortir du réseau quand le chemin y reste.
        var keep = new SortedSet<int> { 0, path.Count - 1 };
        var pending = new Stack<(int A, int B)>();
        pending.Push((0, path.Count - 1));
        while (pending.TryPop(out var span))
        {
            var (a, b) = span;
            if (b - a < 2) continue;
            double ax = path[a] % width, ay = path[a] / width, bx = path[b] % width, by = path[b] / width;
            double length = Math.Sqrt((bx - ax) * (bx - ax) + (by - ay) * (by - ay));
            int far = a + (b - a) / 2;
            double deviation = 0;
            bool allInside = inside[path[a]] && inside[path[b]];
            for (int i = a + 1; i < b; i++)
            {
                double px = path[i] % width, py = path[i] / width;
                double d = length == 0 ? Math.Sqrt((px - ax) * (px - ax) + (py - ay) * (py - ay))
                    : Math.Abs((bx - ax) * (ay - py) - (ax - px) * (by - ay)) / length;
                if (d > deviation) { deviation = d; far = i; }
                allInside &= inside[path[i]];
            }
            bool leaves = false;
            if (allInside)
                for (int s = 1; s < (int)length * 2 && !leaves; s++)
                {
                    double t = s / (length * 2);
                    leaves = !inside[(int)Math.Round(ay + (by - ay) * t) * width + (int)Math.Round(ax + (bx - ax) * t)];
                }
            if (deviation * CellNm <= ToleranceNm && !leaves) continue;
            keep.Add(far);
            pending.Push((a, far));
            pending.Push((far, b));
        }

        var points = keep.Skip(1).SkipLast(1)
            .Select(i => (Lat: Math.Round((path[i] / width * CellNm + y0) / 60, 5), Lon: Math.Round((path[i] % width * CellNm + x0) / kx, 5)))
            .ToList();
        return new LowLevelPath(points, networkNm, outsideNm);
    }
}
