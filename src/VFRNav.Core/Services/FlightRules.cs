using VFRNav.Core.Models;

namespace VFRNav.Core.Services;

/// <summary>
/// Vol mixte : un point de la route (ni le premier, ni le dernier) porte le passage en IFR ou en VFR (<see cref="Waypoint.Rules"/>).
/// Avant ce point, l'autre règle s'applique.
/// </summary>
public static class FlightRules
{
    public const string Ifr = "IFR";
    public const string Vfr = "VFR";

    /// <summary>Rang du point de bascule, ou -1.</summary>
    public static int SwitchIndex(IReadOnlyList<Waypoint> route)
    {
        for (int i = 1; i < route.Count - 1; i++)
            if (route[i].Rules is Ifr or Vfr) return i;
        return -1;
    }

    /// <summary>Premier et dernier points de la partie IFR d'un vol mixte (point de bascule compris), ou null.</summary>
    public static (int From, int To)? IfrPart(IReadOnlyList<Waypoint> route)
    {
        int k = SwitchIndex(route);
        if (k < 0) return null;
        return route[k].Rules == Ifr ? (k, route.Count - 1) : (0, k);
    }

    /// <summary>Vrai si le tronçon qui va du point <paramref name="leg"/> au suivant se vole aux instruments dans un vol mixte.</summary>
    public static bool IsIfrLeg(IReadOnlyList<Waypoint> route, int leg) =>
        IfrPart(route) is { } part && leg >= part.From && leg < part.To;

    public static void Clear(IEnumerable<Waypoint> route)
    {
        foreach (var w in route) w.Rules = null;
    }

    /// <summary>Pose la bascule sur ce point (il n'y en a qu'une). Faux si le point est une extrémité de la route.</summary>
    public static bool Set(IReadOnlyList<Waypoint> route, int index, string rules)
    {
        if (index <= 0 || index >= route.Count - 1) return false;
        Clear(route);
        route[index].Rules = rules;
        return true;
    }

    /// <summary>Route parcourue dans l'autre sens : « IFR à partir d'ici » devient « VFR à partir d'ici », et inversement.</summary>
    public static void Invert(IEnumerable<Waypoint> route)
    {
        foreach (var w in route)
            w.Rules = w.Rules switch { Ifr => Vfr, Vfr => Ifr, _ => null };
    }
}
