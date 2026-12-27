using VFRNav.Core.Models;

namespace VFRNav.Core.Services;

/// <summary>Suite de tronçons volés sous les mêmes règles : du point <see cref="From"/> au point <see cref="To"/>.</summary>
public sealed record RulesSegment(int From, int To, bool Ifr);

/// <summary>
/// Vol mixte : des points de la route portent le passage en IFR ou en VFR (<see cref="Waypoint.Rules"/>), le départ compris.
/// Un tronçon suit la dernière bascule rencontrée ; avant la première, c'est la règle opposée qui s'applique.
/// </summary>
public static class FlightRules
{
    public const string Ifr = "IFR";
    public const string Vfr = "VFR";

    /// <summary>Règle du tronçon qui va du point <paramref name="leg"/> au suivant ; null quand la route ne porte aucune bascule.</summary>
    public static string? RulesOfLeg(IReadOnlyList<Waypoint> route, int leg)
    {
        for (int i = Math.Min(leg, route.Count - 2); i >= 0; i--)
            if (route[i].Rules is Ifr or Vfr) return route[i].Rules;
        for (int i = leg + 1; i < route.Count - 1; i++)
            if (route[i].Rules is Ifr or Vfr) return route[i].Rules == Ifr ? Vfr : Ifr;
        return null;
    }

    public static bool IsIfrLeg(IReadOnlyList<Waypoint> route, int leg) => RulesOfLeg(route, leg) == Ifr;

    /// <summary>La route découpée par règle de vol ; vide quand elle ne porte aucune bascule.</summary>
    public static IReadOnlyList<RulesSegment> Segments(IReadOnlyList<Waypoint> route)
    {
        var segments = new List<RulesSegment>();
        for (int leg = 0; leg + 1 < route.Count; leg++)
        {
            if (RulesOfLeg(route, leg) is not { } rules) return [];
            bool ifr = rules == Ifr;
            if (segments.Count > 0 && segments[^1].Ifr == ifr) segments[^1] = segments[^1] with { To = leg + 1 };
            else segments.Add(new RulesSegment(leg, leg + 1, ifr));
        }
        return segments;
    }

    /// <summary>Vrai quand le vol comporte à la fois de l'IFR et du VFR.</summary>
    public static bool IsMixed(IReadOnlyList<Waypoint> route) => Segments(route).Count > 1;

    public static void Clear(IEnumerable<Waypoint> route)
    {
        foreach (var w in route) w.Rules = null;
    }

    /// <summary>Pose une bascule sur ce point. Faux sur le point d'arrivée, après lequel il n'y a plus rien.</summary>
    public static bool Set(IReadOnlyList<Waypoint> route, int index, string rules)
    {
        if (index < 0 || index >= route.Count - 1) return false;
        route[index].Rules = rules;
        return true;
    }

    /// <summary>La même route dans l'autre sens : chaque tronçon garde sa règle, les bascules changent de point.</summary>
    public static List<Waypoint> Reverse(IReadOnlyList<Waypoint> route)
    {
        var legs = Enumerable.Range(0, Math.Max(0, route.Count - 1)).Select(i => RulesOfLeg(route, i)).Reverse().ToList();
        var reversed = route.Reverse().ToList();
        Clear(reversed);
        for (int i = 0; i < legs.Count; i++)
            if (i == 0 || legs[i] != legs[i - 1]) reversed[i].Rules = legs[i];
        return reversed;
    }
}
