using VFRNav.Core.Ifr;
using VFRNav.Core.Models;
using VFRNav.Core.Services;
using Xunit;

namespace VFRNav.Tests;

public class FlightRulesTests
{
    private static List<Waypoint> Route(int count) => Enumerable.Range(0, count).Select(i => new Waypoint { Name = $"P{i}", Lat = 45 + i }).ToList();

    private static (int, int, bool)[] Parts(List<Waypoint> route) => FlightRules.Segments(route).Select(s => (s.From, s.To, s.Ifr)).ToArray();

    [Fact]
    public void A_switch_splits_the_route()
    {
        var route = Route(5);
        Assert.Empty(FlightRules.Segments(route));
        Assert.True(FlightRules.Set(route, 3, FlightRules.Ifr));
        Assert.Equal([(0, 3, false), (3, 4, true)], Parts(route));
    }

    [Fact]
    public void Ifr_departure_then_vfr_then_ifr_again()
    {
        var route = Route(6);
        FlightRules.Set(route, 0, FlightRules.Ifr);
        FlightRules.Set(route, 2, FlightRules.Vfr);
        FlightRules.Set(route, 4, FlightRules.Ifr);
        Assert.Equal([(0, 2, true), (2, 4, false), (4, 5, true)], Parts(route));
        Assert.True(FlightRules.IsMixed(route));
    }

    [Fact]
    public void The_departure_alone_gives_one_rule_and_the_arrival_takes_none()
    {
        var route = Route(3);
        Assert.False(FlightRules.Set(route, 2, FlightRules.Ifr));
        Assert.True(FlightRules.Set(route, 0, FlightRules.Ifr));
        Assert.Equal([(0, 2, true)], Parts(route));
        Assert.False(FlightRules.IsMixed(route));
    }

    [Fact]
    public void Reversed_route_keeps_the_rules_of_each_leg()
    {
        var route = Route(6);
        FlightRules.Set(route, 2, FlightRules.Vfr);
        FlightRules.Set(route, 4, FlightRules.Ifr);
        var reversed = FlightRules.Reverse(route);
        Assert.Equal([(0, 1, true), (1, 3, false), (3, 5, true)], Parts(reversed));
    }

    [Fact]
    public void Switches_survive_saving_the_route()
    {
        var route = Route(3);
        FlightRules.Set(route, 1, FlightRules.Vfr);
        Assert.Equal([(0, 1, true), (1, 2, false)], Parts(RouteFile.Deserialize(RouteFile.Serialize(route))));
    }

    [Fact]
    public void Ifr_from_a_point_near_the_star_goes_direct_to_it()
    {
        var result = IfrRouter.PlanFrom(IfrSampleData.Create(), 44.5, 6.5, "LFMN", new IfrPlanOptions { Star = "TST3N" });
        Assert.Equal(["TSTAL", "TSTM1", "LFMN"], result.Route!.Points.Select(p => p.Ident));
        Assert.Equal("TST3N", result.Route.Star);
    }

    [Fact]
    public void Switch_on_the_star_entry_does_not_double_it()
    {
        var result = IfrRouter.PlanFrom(IfrSampleData.Create(), 43.90, 6.80, "LFMN", new IfrPlanOptions { Star = "TST3N" });
        Assert.Equal(["TSTM1", "LFMN"], result.Route!.Points.Select(p => p.Ident));
    }

    [Fact]
    public void Ifr_from_a_far_point_follows_the_airways()
    {
        var result = IfrRouter.PlanFrom(IfrSampleData.Create(), 48.7, 2.4, "LFMN", new IfrPlanOptions { Star = "TST3N" });
        var idents = result.Route!.Points.Select(p => p.Ident).ToList();
        Assert.Contains("TSTDI", idents);
        Assert.Equal("LFMN", idents[^1]);
        Assert.DoesNotContain(result.Route.Description.Split(' '), t => t.StartsWith('#'));
    }

    [Fact]
    public void Procedures_chosen_for_the_airports_do_not_apply_to_the_switch_point()
    {
        var data = IfrSampleData.Create();
        Assert.True(IfrRouter.PlanFrom(data, 44.5, 6.5, "LFMN", new IfrPlanOptions { Sid = "TST1A" }).Success);
        Assert.True(IfrRouter.PlanTo(data, "LFPG", 48.3, 2.5, new IfrPlanOptions { Star = "TST3N", DepartureRunway = "26L" }).Success);
    }

    [Fact]
    public void Ifr_up_to_a_point_leaves_from_the_sid()
    {
        var result = IfrRouter.PlanTo(IfrSampleData.Create(), "LFPG", 48.3, 2.5, new IfrPlanOptions { DepartureRunway = "26L" });
        var idents = result.Route!.Points.Select(p => p.Ident).ToList();
        Assert.Equal("LFPG", idents[0]);
        Assert.Equal("TSTPA", idents[^1]);
        Assert.NotNull(result.Route.Sid);
    }
}

public class ExternalTankTests
{
    private static Aircraft Rafale => AircraftCatalog.Defaults().Single(a => a.Id == AircraftCatalog.RafaleId);

    [Fact]
    public void Tanks_add_fuel_and_range_without_touching_the_aircraft()
    {
        var clean = Rafale;
        var loaded = clean.WithTanks(3, 2000);
        Assert.Equal(11875, loaded.FuelCapacityL);
        Assert.True(loaded.RangeNm > clean.RangeNm);
        Assert.Equal(clean.Id, loaded.Id);
        Assert.Equal(5875, clean.FuelCapacityL);
    }

    [Fact]
    public void A_load_the_aircraft_cannot_carry_is_ignored()
    {
        Assert.Equal(5875, Rafale.WithTanks(4, 2000).FuelCapacityL);
        Assert.Equal(200, AircraftCatalog.Defaults()[0].WithTanks(1, 2000).FuelCapacityL);
    }

    [Fact]
    public void Loads_cover_every_size_and_count() => Assert.Equal(6, Rafale.TankLoads().Count);
}
