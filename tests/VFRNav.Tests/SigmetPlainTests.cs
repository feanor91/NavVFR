using VFRNav.Core.Localization;
using VFRNav.Core.Weather;

namespace VFRNav.Tests;

public class SigmetPlainTests
{
    private static Sigmet Make(string hazard, string raw) => new("LFRR", "BREST", "U05", hazard, "SEV",
        DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddHours(3), null, null, [[(48, -1), (49, -1), (49, 0)]], raw);

    [Fact]
    public void Explains_observation_area_movement_and_trend()
    {
        var lines = SigmetPlain.Explain(Make("TURB", "LFRR SIGMET U05 VALID 010755/011100 LFPW- LFRR BREST FIR/UIR SEV TURB OBS AT 0750Z WI N4815 W00015 - N4945 W00400 FL230/400 MOV E 40KT INTSF="));
        Assert.Equal(5, lines.Count);
        Assert.Contains("07:50", lines[0]);
        Assert.Equal(Loc.Get("SigmetPlain_Zone_dessinee"), lines[1]);
        Assert.Contains("40", lines[2]);
        Assert.Equal(Loc.Get("SigmetPlain_Se_renforce"), lines[3]);
    }

    [Fact]
    public void Explains_entire_region_and_stationary()
    {
        var lines = SigmetPlain.Explain(Make("TURB", "LFRR BREST FIR/UIR SEV TURB OBS ENTIRE FIR/UIR SFC/FL060 STNR NC="));
        Assert.Contains(Loc.Get("SigmetPlain_Toute_la_region"), lines);
        Assert.Contains(Loc.Get("SigmetPlain_Immobile"), lines);
        Assert.Contains(Loc.Get("SigmetPlain_Stable"), lines);
    }

    [Theory]
    [InlineData("OBS ENTIRE FIR SFC/FL060 STNR", 0d, 6000d)]
    [InlineData("WI N48 FL230/400 STNR", 23000d, 40000d)]
    [InlineData("EMBD TS TOP FL350 MOV N 10KT", null, 35000d)]
    [InlineData("OBS WI N48 E002", null, null)]
    public void Reads_levels(string raw, double? bottom, double? top) => Assert.Equal((bottom, top), SigmetPlain.Levels(raw));
}
