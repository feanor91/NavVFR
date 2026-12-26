using VFRNav.Core.Localization;
namespace VFRNav.Core.Models;

/// <summary>Type de navigation : à vue ou aux instruments.</summary>
public enum FlightMode { Vfr, Ifr }

public enum AircraftCategory { Piston, Turboprop, Jet }

/// <summary>
/// Un appareil et ses performances de planification. Sert au log de navigation (vitesse, consommation)
/// et à la vérification du carburant. Un appareil peut servir en VFR, en IFR ou aux deux.
/// </summary>
public sealed class Aircraft
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public AircraftCategory Category { get; set; } = AircraftCategory.Piston;

    /// <summary>Capacités : l'appareil est proposé dans les panneaux VFR et/ou IFR.</summary>
    public bool Vfr { get; set; } = true;
    public bool Ifr { get; set; }

    /// <summary>Appareil militaire : sa sélection affiche le RTBA et active l'itinéraire très basse altitude.</summary>
    public bool Military { get; set; }

    /// <summary>Vitesse propre de croisière, en nœuds.</summary>
    public double CruiseKt { get; set; } = 100;

    /// <summary>Vitesse maximale, en nœuds.</summary>
    public double MaxKt { get; set; } = 120;

    /// <summary>Consommation en croisière, en litres par heure.</summary>
    public double BurnLph { get; set; } = 30;

    /// <summary>Carburant utilisable, en litres.</summary>
    public double FuelCapacityL { get; set; } = 100;

    /// <summary>Volumes de bidons externes emportables, en litres (vide = pas de bidons), et leur nombre maximal.</summary>
    public List<double> TankSizesL { get; set; } = [];
    public int MaxTanks { get; set; }

    /// <summary>Plafond pratique en pieds ; null = non renseigné.</summary>
    public double? ServiceCeilingFt { get; set; }

    /// <summary>Altitude de croisière proposée par défaut, en pieds (35000 = FL350).</summary>
    public double CruiseAltFt { get; set; } = 3000;

    /// <summary>Taux de montée et de descente moyens, en pieds par minute ; null = valeur usuelle de la catégorie.</summary>
    public double? ClimbFpm { get; set; }
    public double? DescentFpm { get; set; }

    /// <summary>Vitesses de décollage indicatives en nœuds (V1 décision, VR rotation, V2 montée initiale) ; elles dépendent de la masse, des volets et de la piste. Null = non renseignée.</summary>
    public double? V1Kt { get; set; }
    public double? VrKt { get; set; }
    public double? V2Kt { get; set; }

    /// <summary>Réserve de carburant en minutes de vol, retranchée de la portée utile ; null = valeur usuelle du type de navigation (30 min en VFR, 45 min en IFR).</summary>
    public double? ReserveMinutes { get; set; }

    public string? Notes { get; set; }

    /// <summary>Taux de montée effectif (saisi, sinon usuel de la catégorie), en pieds par minute.</summary>
    public double ClimbRateFpm => ClimbFpm ?? Category switch { AircraftCategory.Jet => 1800, AircraftCategory.Turboprop => 1500, _ => 700 };

    public double DescentRateFpm => DescentFpm ?? Category switch { AircraftCategory.Jet => 2000, AircraftCategory.Turboprop => 1000, _ => 500 };

    /// <summary>Pente moyenne de montée, en pieds par mille nautique (vitesse sol supposée à 80 % de la croisière en montée).</summary>
    public double ClimbFtPerNm => ClimbRateFpm / (CruiseKt * 0.8 / 60);

    /// <summary>Pente moyenne de descente, en pieds par mille nautique (vitesse supposée à 85 % de la croisière).</summary>
    public double DescentFtPerNm => DescentRateFpm / (CruiseKt * 0.85 / 60);

    public bool Supports(FlightMode mode) => mode == FlightMode.Vfr ? Vfr : Ifr;

    /// <summary>Autonomie à la consommation de croisière, en minutes (0 si la consommation est nulle).</summary>
    public double EnduranceMinutes => BurnLph > 0 ? FuelCapacityL / BurnLph * 60 : 0;

    /// <summary>Rayon d'action théorique avec tout le carburant, en vent nul, sans réserve, en milles nautiques.</summary>
    public double RangeNm => EnduranceMinutes / 60 * CruiseKt;

    /// <summary>Réserve retenue pour un type de navigation, en minutes.</summary>
    public double ReserveFor(FlightMode mode) => ReserveMinutes ?? (mode == FlightMode.Ifr ? 45 : 30);

    /// <summary>Autonomie une fois la réserve gardée de côté, en minutes (0 si la réserve consomme tout).</summary>
    public double UsableEnduranceMinutes(FlightMode mode) => Math.Max(0, EnduranceMinutes - ReserveFor(mode));

    /// <summary>Portée utile : distance parcourue en gardant la réserve, en vent nul, en milles nautiques.</summary>
    public double UsableRangeNm(FlightMode mode) => UsableEnduranceMinutes(mode) / 60 * CruiseKt;

    public Aircraft Clone() => (Aircraft)MemberwiseClone();

    /// <summary>Chargements de bidons possibles : (nombre, volume unitaire en litres), du plus petit total au plus grand.</summary>
    public IReadOnlyList<(int Count, double Liters)> TankLoads() =>
        [.. TankSizesL.Where(l => l > 0).Distinct()
            .SelectMany(l => Enumerable.Range(1, Math.Max(0, MaxTanks)).Select(n => (Count: n, Liters: l)))
            .OrderBy(x => x.Count * x.Liters).ThenBy(x => x.Count)];

    /// <summary>Le même appareil avec ses bidons pleins : un chargement qu'il ne propose pas est ignoré.
    /// La traînée et la masse des bidons ne changent ni la vitesse ni la consommation.</summary>
    public Aircraft WithTanks(int count, double liters)
    {
        if (!TankLoads().Contains((count, liters))) return this;
        var loaded = Clone();
        loaded.FuelCapacityL += count * liters;
        return loaded;
    }

    /// <summary>Problèmes qui empêchent d'utiliser cette fiche ; vide = valide.</summary>
    public IReadOnlyList<string> Validate()
    {
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(Name)) errors.Add(Loc.Get("Aircraft_Le_nom_est_obligatoire"));
        if (!Vfr && !Ifr) errors.Add(Loc.Get("Aircraft_Coche_au_moins_une_capacite"));
        if (!(CruiseKt > 0)) errors.Add(Loc.Get("Aircraft_La_vitesse_de_croisiere_doit"));
        if (!(MaxKt >= CruiseKt)) errors.Add(Loc.Get("Aircraft_La_vitesse_maximale_ne_peut"));
        if (!(BurnLph > 0)) errors.Add(Loc.Get("Aircraft_La_consommation_doit_etre_positive"));
        if (!(FuelCapacityL > 0)) errors.Add(Loc.Get("Aircraft_Le_carburant_utilisable_doit_etre"));
        if (MaxTanks is < 0 or > 8 || TankSizesL.Any(l => !(l > 0))) errors.Add(Loc.Get("Aircraft_Bidons_invalides"));
        if (!(CruiseAltFt >= 0)) errors.Add(Loc.Get("Aircraft_L_altitude_de_croisiere_ne"));
        if (ClimbFpm is { } c && !(c > 0)) errors.Add(Loc.Get("Aircraft_Le_taux_de_montee_doit"));
        if (DescentFpm is { } d && !(d > 0)) errors.Add(Loc.Get("Aircraft_Le_taux_de_descente_doit"));
        foreach (var (label, speed) in new[] { ("V1", V1Kt), ("VR", VrKt), ("V2", V2Kt) })
            if (speed is { } kt && !(kt > 0)) errors.Add(Loc.F("Aircraft_Vitesse_decollage_positive", label));
        if (ReserveMinutes is { } r && !(r >= 0)) errors.Add(Loc.Get("Aircraft_La_reserve_ne_peut_pas"));
        if (ServiceCeilingFt is { } ceiling && !(ceiling >= CruiseAltFt))
            errors.Add(Loc.Get("Aircraft_Le_plafond_ne_peut_pas"));
        return errors;
    }
}
