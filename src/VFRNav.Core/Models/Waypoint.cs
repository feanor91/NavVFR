using System.Text.Json.Serialization;

namespace VFRNav.Core.Models;

/// <summary>Point de la route : terrain (avec Icao) ou point tournant.</summary>
public sealed class Waypoint
{
    public string Name { get; set; } = "";
    public string? Icao { get; set; }
    public string? FullName { get; set; }
    public double ElevationFt { get; set; }
    public double Lat { get; set; }
    public double Lon { get; set; }

    /// <summary>Notes du pilote pour ce point (consignes, repères visuels, fréquences...).</summary>
    public string? Notes { get; set; }

    /// <summary>Altitude prévue à ce point, en pieds (AMSL) ; null = altitude de croisière du vol.</summary>
    public double? AltitudeFt { get; set; }

    /// <summary>Changement de règles de vol à partir de ce point : « IFR » ou « VFR » (voir <see cref="Services.FlightRules"/>) ; null = aucun.</summary>
    public string? Rules { get; set; }

    /// <summary>Point posé par le calcul de la partie IFR d'un vol mixte.</summary>
    public bool IfrComputed { get; set; }

    public bool IsAirport => !string.IsNullOrEmpty(Icao);

    [JsonIgnore]
    public bool HasNotes => !string.IsNullOrWhiteSpace(Notes);

    /// <summary>Repère affiché dans la liste de route : bascule VFR/IFR, sinon note.</summary>
    [JsonIgnore]
    public string NoteMark => Rules ?? (HasNotes ? "📝" : "");
}
