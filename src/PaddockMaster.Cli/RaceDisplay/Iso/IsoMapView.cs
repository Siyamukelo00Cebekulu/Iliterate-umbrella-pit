namespace PaddockMaster.Cli.RaceDisplay.Iso;

/// <summary>A car on the track picture.</summary>
/// <param name="CarNumber">1 or 2 for the player's cars, null for the others.</param>
/// <param name="Laps">Laps run at this moment; only the part after the point places the car.</param>
/// <param name="TeamColour">Its place in <see cref="Theme.TeamColours"/>.</param>
/// <param name="Tag">Its name tag.</param>
/// <param name="Named">Tagged from above too, where only a few names fit.</param>
/// <param name="Slow">Not on a timed lap: its tag and its dot are dimmer.</param>
/// <param name="Rival">Next to one of your cars, so tagged when the camera is beside you.</param>
public sealed record IsoMapCar(
    string DriverName,
    int Position,
    int? CarNumber,
    double Laps,
    int TeamColour,
    string? Tyre,
    string Tag,
    bool Named = false,
    bool Slow = false,
    bool Rival = false)
{
    public bool IsPlayerCar => CarNumber is not null;
}

/// <summary>What the track picture shows: the same for a race, practice and qualifying.</summary>
/// <param name="Followed">The car the camera is beside; null shows the whole circuit.</param>
/// <param name="SafetyCarLeads">The car right behind the safety car, when it is out.</param>
public sealed record IsoMapView(
    string? CircuitCode,
    IReadOnlyList<IsoMapCar> Cars,
    IsoMapCar? Followed = null,
    IsoMapCar? SafetyCarLeads = null);
