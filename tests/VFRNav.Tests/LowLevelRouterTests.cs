using VFRNav.Core.Models;
using VFRNav.Core.Services;
using Xunit;

namespace VFRNav.Tests;

public class LowLevelRouterTests
{
    private static Airspace Box(string name, double lon1, double lat1, double lon2, double lat2, int type = 1) =>
        new(name, "", "800ft GND", "2500ft AMSL", [[(lon1, lat1), (lon2, lat1), (lon2, lat2), (lon1, lat2), (lon1, lat1)]],
            AirspaceKind.Restricted, 800, 2500, type);

    // Couloir en L : vers l'est le long de 46°N, puis vers le nord le long de 4°E.
    private static readonly Airspace[] Corridor =
    [
        Box("LF-R45A EST", 0, 45.85, 4.15, 46.15),
        Box("LF-R45B NORD", 3.85, 45.85, 4.15, 48),
    ];

    [Theory]
    [InlineData("LF-R45A BOURGOGNE", 1, true)]
    [InlineData("LF-R593 LES PUYS", 1, true)]
    [InlineData("LF-R570 BILLARD", 1, false)]
    [InlineData("LF-R49N1", 1, false)]
    [InlineData("LF-R45A", 2, false)]
    public void Rtba_Est_Reconnu_Au_Numero_De_Zone(string name, int type, bool expected) =>
        Assert.Equal(expected, Box(name, 0, 0, 1, 1, type).IsRtba);

    [Fact]
    public void Le_Filtre_Militaire_Montre_Le_Rtba_Meme_Zones_Reglementees_Decochees()
    {
        var filter = new AirspaceFilter(Restricted: false, Military: true);
        Assert.True(filter.Matches(Corridor[0]));
        Assert.False(filter.Matches(Box("LF-R570", 0, 0, 1, 1)));
    }

    [Fact]
    public void L_Itineraire_Suit_Le_Couloir_Au_Lieu_De_La_Ligne_Droite()
    {
        var path = LowLevelRouter.Find((46, 0.2), (47.8, 4), Corridor);

        Assert.NotNull(path);
        Assert.NotEmpty(path.Points);
        Assert.All(path.Points, p => Assert.Contains(Corridor, z => z.Contains(p.Lon, p.Lat)));
        Assert.Contains(path.Points, p => p.Lon > 3.8 && p.Lat < 46.2);   // le coude
        Assert.True(path.NetworkNm > 200);
    }

    [Fact]
    public void Sans_Zone_Utile_Il_N_Y_A_Pas_D_Itineraire()
    {
        Assert.Null(LowLevelRouter.Find((46, 0), (47, 1), []));
        Assert.Null(LowLevelRouter.Find((43, -1), (43, 0), Corridor));
    }

    [Fact]
    public void La_Hauteur_Passe_Au_Dessus_Du_Plancher_De_La_Zone()
    {
        Assert.Equal(1000, LowLevelRouter.HeightAglFt(Corridor, 46, 1));
        Assert.Equal(500, LowLevelRouter.HeightAglFt(Corridor, 40, 1));
    }

    [Fact]
    public void Les_Points_Generes_Sont_Reconnus_Et_Le_Rafale_Est_Militaire()
    {
        Assert.True(LowLevelRouter.IsGenerated(new Waypoint { Name = LowLevelRouter.PointName(3) }));
        Assert.False(LowLevelRouter.IsGenerated(new Waypoint { Name = "WP3" }));
        Assert.Contains(AircraftCatalog.Defaults(), a => a.Id == AircraftCatalog.RafaleId && a.Military);
    }
}
