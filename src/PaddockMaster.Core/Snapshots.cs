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
    int Reliability,
    IReadOnlyList<RatingModifierSnapshot>? PowerBreakdown = null,
    IReadOnlyList<RatingModifierSnapshot>? AeroBreakdown = null,
    IReadOnlyList<RatingModifierSnapshot>? ReliabilityBreakdown = null);

public sealed record RatingModifierSnapshot(
    string Source,
    int Value);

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
    TeamSnapshot? Team,
    SeasonSnapshot? Season = null);
