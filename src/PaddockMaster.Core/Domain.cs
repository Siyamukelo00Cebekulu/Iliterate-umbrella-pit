namespace PaddockMaster.Core;

public sealed record PotentialRange(int Minimum, int Maximum);

public sealed record Driver(
    Guid Id,
    string Name,
    int Pace,
    PotentialRange Potential);

public sealed record Staff(
    Guid Id,
    string Name,
    string Role,
    int Rating);

public sealed record Car(
    int Power,
    int Aero,
    int Reliability);

public sealed record VehicleComponents(
    int Engine,
    int Aerodynamics,
    int Reliability);

public sealed record RdAllocation(
    int Power,
    int Aero,
    int Reliability);

public sealed record Facility(
    string Name,
    int Level);

public sealed record Team(
    Guid Id,
    string Name,
    int Budget,
    IReadOnlyList<Driver> Drivers,
    IReadOnlyList<Staff> Staff,
    Car Car,
    IReadOnlyList<Facility> Facilities,
    RdAllocation? RdAllocation = null);

public sealed record LeagueTeam(
    Guid Id,
    string Name,
    int Strength);

public sealed record League(
    IReadOnlyList<LeagueTeam> Teams);

public enum GamePhase
{
    TeamCreation,
    Management,
    RaceWeekend,
    BetweenRaces
}

public sealed record GameState(
    int Seed,
    ulong RandomState,
    GamePhase Phase,
    Team? PlayerTeam,
    League? League,
    Season? Season = null);
