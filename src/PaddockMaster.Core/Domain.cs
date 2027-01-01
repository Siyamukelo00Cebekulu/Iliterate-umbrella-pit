namespace PaddockMaster.Core;

public sealed record PotentialRange(int Minimum, int Maximum);

public sealed record Driver(
    Guid Id,
    string Name,
    int Pace,
    PotentialRange Potential);

/// <summary>
/// A driver's deal. <paramref name="SeasonsRemaining"/> counts the current
/// season: 1 means the deal ends when this season does. It goes down by one
/// when the next season starts.
/// </summary>
public sealed record DriverContract(
    Guid DriverId,
    int SalaryPerRace,
    int SeasonsRemaining);

/// <summary>
/// A member of staff. <paramref name="Seat"/> is 1 or 2 for a race engineer
/// (which car), 0 otherwise. Free agents have no races left on a contract.
/// </summary>
public sealed record Staff(
    Guid Id,
    string Name,
    string Role,
    int Rating,
    int Engineering = 50,
    int Strategy = 50,
    int Development = 50,
    int Seat = 0,
    int SalaryPerRace = 0,
    int RacesRemaining = 0,
    int Age = 0);

public sealed record VehicleComponents(
    int Engine,
    int Aerodynamics,
    int Reliability);

public sealed record RdAllocation(
    int Power,
    int Aero,
    int Reliability);

public enum VehicleComponent
{
    Engine,
    Aerodynamics,
    Reliability
}

public sealed record DevelopmentProject(
    VehicleComponent Component,
    int Progress);

public sealed record ComponentUpgrade(
    VehicleComponent Component,
    int RatingBonus);

public sealed record Facility(
    string Name,
    int Level);

public enum TransactionKind
{
    Income,
    Expense
}

public sealed record FinancialTransaction(
    Guid Id,
    TransactionKind Kind,
    int Amount,
    string Category,
    string Description);

public sealed record FinancialState(
    int Balance,
    IReadOnlyList<FinancialTransaction> Transactions);

public sealed record SponsorAgreement(
    Guid Id,
    string Name,
    int PaymentAmount,
    string ObjectiveDescription,
    int MinimumPosition,
    bool Paid,
    bool ObjectiveMet);

public enum ObjectiveType
{
    ConstructorsPosition,
    DriverPosition
}

public sealed record MeasurableObjective(
    Guid Id,
    string Name,
    ObjectiveType Type,
    int TargetPosition,
    int CurrentPosition,
    bool Completed,
    bool Evaluated);

public sealed record Team(
    Guid Id,
    string Name,
    int Budget,
    IReadOnlyList<Driver> Drivers,
    IReadOnlyList<Staff> Staff,
    Car Car,
    IReadOnlyList<Facility> Facilities,
    RdAllocation? RdAllocation = null,
    FinancialState? Finances = null,
    IReadOnlyList<SponsorAgreement>? Sponsors = null,
    IReadOnlyList<MeasurableObjective>? Objectives = null,
    DevelopmentProject? DevelopmentProject = null,
    IReadOnlyList<ComponentUpgrade>? ComponentUpgrades = null,
    IReadOnlyList<DriverContract>? DriverContracts = null,
    IReadOnlyList<FittedPart>? Parts = null,
    IReadOnlyList<PartProject>? PartProjects = null);

public sealed record LeagueTeam(
    Guid Id,
    string Name,
    int Strength);

public sealed record League(
    IReadOnlyList<LeagueTeam> Teams);

public sealed record AiCommandRecord(
    int EventIndex,
    Guid TeamId,
    string TeamName,
    string CommandType,
    string Arguments,
    bool Succeeded,
    string? Error);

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
    Season? Season = null,
    IReadOnlyList<Driver>? AvailableDrivers = null,
    IReadOnlyList<Team>? AiTeams = null,
    IReadOnlyList<AiCommandRecord>? AiCommandHistory = null,
    int SaveVersion = 0,
    IReadOnlyList<NewsItem>? News = null,
    IReadOnlyList<Staff>? StaffMarket = null,
    StaffOffer? StaffOffer = null,
    int SeasonNumber = 1,
    IReadOnlyList<Season>? CareerHistory = null,
    IReadOnlyList<ContractTalks>? ContractTalks = null,
    IReadOnlyList<SavedSetup>? SavedSetups = null,
    RaceLength RaceLength = RaceLength.Half,
    IReadOnlyList<Mail>? Mail = null);
