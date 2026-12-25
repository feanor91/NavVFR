using VFRNav.Core.Models;
using VFRNav.Core.Services;
using Xunit;

namespace VFRNav.Tests;

public class RouteEndsTests
{
    private static Waypoint Apt(string icao) => new() { Name = icao, Icao = icao };
    private static Waypoint Turn() => new() { Name = "WP1" };
    private static string Names(IEnumerable<Waypoint> route) => string.Join(" ", route.Select(w => w.Name));

    [Fact]
    public void Depart_Puis_Arrivee_Puis_Changement_Du_Depart()
    {
        var route = new List<Waypoint>();
        RouteEnds.SetDeparture(route, Apt("LFAA"), null);
        RouteEnds.SetArrival(route, Apt("LFBB"), "LFAA");
        route.Insert(1, Turn());
        RouteEnds.SetDeparture(route, Apt("LFCC"), "LFBB");
        RouteEnds.SetArrival(route, Apt("LFDD"), "LFCC");
        Assert.Equal("LFCC WP1 LFDD", Names(route));
    }

    [Fact]
    public void Arrivee_Saisie_En_Premier_Reste_L_Arrivee()
    {
        var route = new List<Waypoint>();
        RouteEnds.SetArrival(route, Apt("LFBB"), null);
        RouteEnds.SetDeparture(route, Apt("LFAA"), "LFBB");
        Assert.Equal("LFAA LFBB", Names(route));
    }

    [Fact]
    public void Un_Point_Tournant_Aux_Extremites_Est_Conserve()
    {
        var route = new List<Waypoint> { Turn() };
        RouteEnds.SetDeparture(route, Apt("LFAA"), null);
        route.Add(Turn());
        RouteEnds.SetArrival(route, Apt("LFBB"), "LFAA");
        Assert.Equal("LFAA WP1 WP1 LFBB", Names(route));
    }
}
