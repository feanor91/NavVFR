using VFRNav.Core.Weather;

namespace VFRNav.Tests;

public class StationWindTests
{
    [Fact]
    public void Reads_wind_gusts_and_most_covered_layer()
    {
        var s = StationWind.Parse("METAR LFRT 010700Z AUTO 25029G42KT 9999 BKN010 BKN017 OVC024 12/10 Q0998");
        Assert.Equal("LFRT", s.Station);
        Assert.Equal(250, s.Wind!.DirectionTrueDeg);
        Assert.Equal(SkyCover.Overcast, s.Sky);
        Assert.Equal("29 G42", StationWind.Label(s.Wind));
    }

    [Theory]
    [InlineData("LFPG 010700Z 24018KT CAVOK 10/05 Q1010", SkyCover.Clear)]
    [InlineData("LFPG 010700Z 24018KT 9999 FEW030 SCT040 10/05 Q1010", SkyCover.Scattered)]
    [InlineData("LFPG 010700Z 24018KT 0200 VV001 10/10 Q1010", SkyCover.Obscured)]
    [InlineData("LFPG 010700Z 24018KT 9999 FEW030 TEMPO OVC005", SkyCover.Few)]
    [InlineData("LFPG 010700Z 24018KT 10/05 Q1010", SkyCover.Unknown)]
    public void Reads_sky_cover(string raw, SkyCover expected) => Assert.Equal(expected, StationWind.Parse(raw).Sky);

    [Theory]
    [InlineData("LFPG 010700Z 00000KT CAVOK", "")]
    [InlineData("LFPG 010700Z VRB03KT CAVOK", "VRB 3")]
    [InlineData("LFPG 010700Z /////KT CAVOK", "")]
    public void Labels_calm_variable_and_missing_wind(string raw, string expected) => Assert.Equal(expected, StationWind.Label(StationWind.Parse(raw).Wind));
}
