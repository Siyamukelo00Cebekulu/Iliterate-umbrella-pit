namespace PaddockMaster.Core;

public sealed record DriverSnapshot(
    string Name,
    int Pace,
    PotentialRange Potential,
    Guid Id = default);

public sealed record DriverContractSnapshot(
    Guid DriverId,
    string DriverName,
    int SalaryPerRace,
    int RacesRemaining,
    int ReleaseFee);

public sealed record DriverMarketSnapshot(
    Guid Id,
    string Name,
    int Pace,
    PotentialRange Potential,
    int SuggestedSalaryPerRace);

public sealed record StaffSnapshot(
    string Name,
    string Role,
    int Rating,
    int Engineering = 50,
    int Strategy = 50,
    int Development = 50);

public sealed record CarSnapshot(
    int Power,
    int Aero,
    int Reliability,
    IReadOnlyList<RatingModifierSnapshot>? PowerBreakdown = null,
    IReadOnlyList<RatingModifierSnapshot>? AeroBreakdown = null,
    IReadOnlyList<RatingModifierSnapshot>? ReliabilityBreakdown = null,
    CarAttributes? Attributes = null,
    int? Chassis = null);

public sealed record RatingModifierSnapshot(
    string Source,
    int Value);

public sealed record FacilitySnapshot(
    string Name,
    int Level,
    int NextUpgradeCost = 0);

public sealed record DevelopmentProjectSnapshot(
    string Component,
    int Progress);

public sealed record FinancialTransactionSnapshot(
    string Kind,
    int Amount,
    string Category,
    string Description);

/// <summary>Everything one category has earned and cost so far.</summary>
public sealed record FinanceCategorySnapshot(
    string Category,
    int Income,
    int Expense);

/// <summary>
/// The team's money. <see cref="Transactions"/> holds the latest ones, newest
/// first; <see cref="Categories"/> totals every transaction so far.
/// </summary>
public sealed record FinanceSnapshot(
    int Balance,
    bool Bankrupt,
    IReadOnlyList<FinancialTransactionSnapshot> Transactions,
    IReadOnlyList<FinanceCategorySnapshot>? Categories = null);

public sealed record SponsorSnapshot(
    string Name,
    int PaymentAmount,
    string ObjectiveDescription,
    int MinimumPosition,
    bool Paid,
    bool ObjectiveMet);

public sealed record ObjectiveSnapshot(
    string Name,
    string Type,
    int TargetPosition,
    int CurrentPosition,
    bool Completed,
    bool Evaluated);

public sealed record TeamSnapshot(
    string Name,
    int Budget,
    IReadOnlyList<DriverSnapshot> Drivers,
    IReadOnlyList<StaffSnapshot> Staff,
    CarSnapshot Car,
    IReadOnlyList<FacilitySnapshot> Facilities,
    FinanceSnapshot? Finances = null,
    IReadOnlyList<SponsorSnapshot>? Sponsors = null,
    IReadOnlyList<ObjectiveSnapshot>? Objectives = null,
    DevelopmentProjectSnapshot? DevelopmentProject = null,
    IReadOnlyList<DriverContractSnapshot>? DriverContracts = null,
    CarDevelopmentSnapshot? Development = null);

public sealed record GameSnapshot(
    int Seed,
    GamePhase Phase,
    TeamSnapshot? Team,
    SeasonSnapshot? Season = null,
    IReadOnlyList<DriverMarketSnapshot>? DriverMarket = null,
    int MaximumContractRaces = 10,
    CalendarSnapshot? Calendar = null,
    IReadOnlyList<NewsItem>? News = null);
