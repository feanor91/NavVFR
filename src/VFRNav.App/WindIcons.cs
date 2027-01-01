using SkiaSharp;
using VFRNav.Core.Weather;

namespace VFRNav.App;

/// <summary>Symboles de station de la carte : cercle rempli selon la couverture nuageuse, et flèche de vent.</summary>
public static class WindIcons
{
    private static readonly Dictionary<(SkyCover, SKColor), string> Stations = [];

    /// <summary>Flèche vers le haut, dans la moitié supérieure de l'image : tournée autour du centre, elle part de la station et montre où va le vent.</summary>
    public static string Arrow { get; } = Render(128, canvas =>
    {
        using var path = new SKPath();
        path.MoveTo(64, 48); path.LineTo(64, 14);
        path.MoveTo(56, 25); path.LineTo(64, 10); path.LineTo(72, 25);
        using var halo = Stroke(SKColors.White, 8);
        using var line = Stroke(new SKColor(0, 90, 130), 4);
        canvas.DrawPath(path, halo);
        canvas.DrawPath(path, line);
    });

    /// <summary>Flèche violette du vent en altitude, centrée sur son point.</summary>
    public static string AloftArrow { get; } = Render(128, canvas =>
    {
        using var path = new SKPath();
        path.MoveTo(64, 88); path.LineTo(64, 40);
        path.MoveTo(56, 52); path.LineTo(64, 39); path.LineTo(72, 52);
        using var halo = Stroke(SKColors.White, 8);
        using var line = Stroke(new SKColor(110, 50, 190), 4);
        canvas.DrawPath(path, halo);
        canvas.DrawPath(path, line);
    });

    /// <summary>Cercle de la station : 1/4 (peu), 1/2 (épars), 3/4 (fragmenté), plein (couvert), croix (ciel invisible), barre (inconnu).</summary>
    public static string Station(SkyCover sky, SKColor color)
    {
        if (Stations.TryGetValue((sky, color), out var source)) return source;
        return Stations[(sky, color)] = Render(44, canvas =>
        {
            var box = new SKRect(6, 6, 38, 38);
            using var back = new SKPaint { IsAntialias = true, Color = SKColors.White };
            using var fill = new SKPaint { IsAntialias = true, Color = color };
            using var ring = Stroke(color, 5);
            using var halo = Stroke(SKColors.White, 9);
            canvas.DrawOval(box, halo);
            canvas.DrawOval(box, back);
            float sweep = sky switch { SkyCover.Few => 90, SkyCover.Scattered => 180, SkyCover.Broken => 270, _ => 0 };
            if (sky == SkyCover.Overcast) canvas.DrawOval(box, fill);
            else if (sweep > 0) canvas.DrawArc(box, -90, sweep, true, fill);
            else if (sky == SkyCover.Obscured) { canvas.DrawLine(11, 11, 33, 33, ring); canvas.DrawLine(33, 11, 11, 33, ring); }
            else if (sky == SkyCover.Unknown) canvas.DrawLine(12, 22, 32, 22, ring);
            canvas.DrawOval(box, ring);
        });
    }

    private static SKPaint Stroke(SKColor color, float width) =>
        new() { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = width, StrokeCap = SKStrokeCap.Round, StrokeJoin = SKStrokeJoin.Round, Color = color };

    private static string Render(int size, Action<SKCanvas> draw)
    {
        using var bitmap = new SKBitmap(size, size);
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(SKColors.Transparent);
            draw(canvas);
        }
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        return "base64-content://" + Convert.ToBase64String(data.ToArray());
    }
}
