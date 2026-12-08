namespace PaddockMaster.Core;

public sealed record DriverSnapshot(
    string Name,
    int Pace,
    PotentialRange Potential);

public sealed record StaffSnapshot(
    string Name,
    string Role,
    int Rating);

public sealed record CarSnapshot(
    int Power,
    int Aero,
    int Reliability);

public sealed record FacilitySnapshot(
    string Name,
    int Level);

public sealed record TeamSnapshot(
    string Name,
    int Budget,
    IReadOnlyList<DriverSnapshot> Drivers,
    IReadOnlyList<StaffSnapshot> Staff,
    CarSnapshot Car,
    IReadOnlyList<FacilitySnapshot> Facilities);

public sealed record GameSnapshot(
    int Seed,
    GamePhase Phase,
    TeamSnapshot? Team);
