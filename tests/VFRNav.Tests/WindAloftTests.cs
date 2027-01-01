using VFRNav.Core.Services;
using VFRNav.Core.Weather;

namespace VFRNav.Tests;

public class WindAloftTests
{
    [Fact]
    public void Grid_is_aligned_spaced_and_capped()
    {
        var points = WindAloft.Grid(new GeoBounds(42.1, -4.9, 51.2, 8.3), 1.5);
        Assert.InRange(points.Count, 1, WindAloft.MaxPoints);
        Assert.All(points, p => Assert.Equal(0, p.Lat % 2, 6));
        Assert.InRange(WindAloft.Grid(new GeoBounds(-80, -180, 80, 180), 0.25).Count, 0, WindAloft.MaxPoints);
    }

    [Fact]
    public void Url_asks_for_one_level_and_one_hour()
    {
        var hour = WindAloft.NearestHour(new DateTimeOffset(2027, 1, 1, 7, 40, 0, TimeSpan.Zero));
        string url = WindAloft.Url([(48, 2), (50, 4)], 850, hour);
        Assert.Contains("latitude=48,50", url);
        Assert.Contains("wind_speed_850hPa,wind_direction_850hPa", url);
        Assert.Contains("start_hour=2027-01-01T08:00&end_hour=2027-01-01T08:00", url);
    }

    [Fact]
    public void Parses_array_and_single_object_and_skips_missing_values()
    {
        const string one = """{"hourly":{"time":["x"],"wind_speed_850hPa":[54.3],"wind_direction_850hPa":[234]}}""";
        const string none = """{"hourly":{"time":["x"],"wind_speed_850hPa":[null],"wind_direction_850hPa":[null]}}""";
        var many = WindAloft.Parse($"[{one},{none}]", [(48, 2), (50, 4)], 850);
        Assert.Equal(new AloftWind(48, 2, 234, 54.3), Assert.Single(many));
        Assert.Single(WindAloft.Parse(one, [(48, 2)], 850));
        Assert.Throws<InvalidDataException>(() => WindAloft.Parse("<html>", [(48, 2)], 850));
    }
}
