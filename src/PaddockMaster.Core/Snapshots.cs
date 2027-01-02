namespace PaddockMaster.Core;

public sealed record DriverSnapshot(
    string Name,
    int Pace,
    PotentialRange Potential,
    Guid Id = default,
    int Age = 0);

/// <summary>
/// A driver's deal. <paramref name="SeasonsRemaining"/> counts the current
/// season; <paramref name="RacesLeft"/> is every race still to be paid.
/// <paramref name="ExtensionSalary"/> is what the driver asks to extend, or 0
/// when the deal is already as long as it can be.
/// </summary>
public sealed record DriverContractSnapshot(
    Guid DriverId,
    string DriverName,
    int SalaryPerRace,
    int SeasonsRemaining,
    int ReleaseFee,
    int RacesLeft = 0,
    int ExtensionSalary = 0)
{
    /// <summary>The deal ends with the current season.</summary>
    public bool EndsThisSeason => SeasonsRemaining <= 1;
}

/// <summary>
/// A free agent. <paramref name="SuggestedSalaryPerRace"/> is the market rate
/// for their pace, where talks open; <paramref name="AskingSalaryPerRace"/> is
/// what they ask now, after any counters. <paramref name="ClosedReason"/> is
/// set while they refuse to talk, for <paramref name="ClosedRaces"/> more races.
/// </summary>
public sealed record DriverMarketSnapshot(
    Guid Id,
    string Name,
    int Pace,
    PotentialRange Potential,
    int SuggestedSalaryPerRace,
    int AskingSalaryPerRace = 0,
    int OffersLeft = NegotiationRules.Patience,
    TalksClosedReason? ClosedReason = null,
    int ClosedRaces = 0,
    int Age = 0)
{
    public bool CanTalk => ClosedRaces <= 0;

    public string? ClosedMessage => NegotiationRules.ClosedMessage(Name, ClosedReason, ClosedRaces);
}

public sealed record StaffSnapshot(
    string Name,
    string Role,
    int Rating,
    int Engineering = 50,
    int Strategy = 50,
    int Development = 50,
    Guid Id = default,
    int Seat = 0,
    int SalaryPerRace = 0,
    int RacesRemaining = 0,
    int Age = 0,
    string Department = "",
    IReadOnlyList<string>? Effects = null,
    int Severance = 0,
    DealEnd DealEnd = DealEnd.Renews,
    StaffJob Job = StaffJob.None);

/// <summary>
/// Someone you could sign: a free agent, or a rival's staff (TeamName set,
/// with a release fee). ShownRating is what your scouts report; Estimated
/// means it may be off. AskingSalary is what they ask now, after any counters
/// to your offers. ClosedReason is set while they refuse to talk, for
/// ClosedRaces more races.
/// </summary>
public sealed record StaffCandidateSnapshot(
    Guid Id,
    string Name,
    string Role,
    int Age,
    string? TeamName,
    int ShownRating,
    bool Estimated,
    int AskingSalary,
    int ReleaseFee,
    IReadOnlyList<string> Effects,
    int OffersLeft = NegotiationRules.Patience,
    TalksClosedReason? ClosedReason = null,
    int ClosedRaces = 0,
    int Seat = 0)
{
    public bool CanTalk => ClosedRaces <= 0;

    public string? ClosedMessage => NegotiationRules.ClosedMessage(Name, ClosedReason, ClosedRaces);
}

/// <summary>
/// A rival's driver. <paramref name="Position"/> is their place in the
/// drivers' championship, or null before a season starts.
/// </summary>
public sealed record RivalDriverSnapshot(
    Guid Id,
    string Name,
    int Pace,
    PotentialRange Potential,
    int SalaryPerRace,
    int SeasonsRemaining,
    int? Position,
    int Points,
    int Wins,
    int Age = 0);

/// <summary>
/// The people at a rival team. Staff ratings are what your scouts report, as
/// on the staff market. <paramref name="Position"/> is the team's place in
/// the constructors' championship, or null before a season starts.
/// </summary>
public sealed record RivalTeamSnapshot(
    string Name,
    IReadOnlyList<RivalDriverSnapshot> Drivers,
    IReadOnlyList<StaffCandidateSnapshot> Staff,
    int? Position,
    int Points);

/// <summary>A rival's offer for one of your staff.</summary>
public sealed record StaffOfferSnapshot(
    Guid StaffId,
    string StaffName,
    string Role,
    string RivalTeam,
    int CurrentSalary,
    int OfferedSalary,
    int ReleaseFee);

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
    int NextUpgradeCost,
    string Rating,
    IReadOnlyList<FacilityLevelSnapshot> Levels,
    int CostToTop,
    int NextCostInRaces,
    IReadOnlyList<FacilityPartSnapshot> Parts);

/// <summary>
/// One level of a facility: the price to reach it and what it gives in total.
/// <see cref="ProjectSlots"/> is null for a facility that doesn't set them.
/// </summary>
public sealed record FacilityLevelSnapshot(
    int Level,
    int Cost,
    int RatingBonus,
    int DevSuccess,
    int? ProjectSlots,
    int RacesSaved);

/// <summary>A car part a facility helps: the version fitted, the one being built, and the next version's price.</summary>
public sealed record FacilityPartSnapshot(
    string Name,
    string Spec,
    string? BuildingSpec,
    int BuildRacesLeft,
    int? NextVersionCost);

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
/// first; <see cref="Categories"/> totals every transaction so far, and
/// <see cref="Season"/> holds the season in progress on its own.
/// </summary>
public sealed record FinanceSnapshot(
    int Balance,
    bool Bankrupt,
    IReadOnlyList<FinancialTransactionSnapshot> Transactions,
    IReadOnlyList<FinanceCategorySnapshot>? Categories = null,
    FinanceSeasonSnapshot? Season = null);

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
    CarDevelopmentSnapshot? Development = null,
    int RacingCost = 0);

/// <summary>A finished season of the career: the board's review and its calendar.</summary>
public sealed record PastSeasonSnapshot(
    int Number,
    SeasonReview? Review,
    CalendarSnapshot Calendar);

/// <summary>
/// Everything the screens show. <paramref name="MaximumContractSeasons"/> is
/// the longest deal a driver can sign now (0 when signing is closed);
/// <paramref name="History"/> holds the seasons already finished, oldest
/// first; <paramref name="CareerOver"/> is set once the team is sacked or
/// bankrupt. <paramref name="Rivals"/> is in championship order.
/// </summary>
public sealed record GameSnapshot(
    int Seed,
    GamePhase Phase,
    TeamSnapshot? Team,
    SeasonSnapshot? Season = null,
    IReadOnlyList<DriverMarketSnapshot>? DriverMarket = null,
    int MaximumContractSeasons = CareerRules.MaxContractSeasons,
    CalendarSnapshot? Calendar = null,
    IReadOnlyList<NewsItem>? News = null,
    IReadOnlyList<StaffCandidateSnapshot>? StaffMarket = null,
    StaffOfferSnapshot? StaffOffer = null,
    int SeasonNumber = 1,
    IReadOnlyList<PastSeasonSnapshot>? History = null,
    bool CareerOver = false,
    IReadOnlyList<RivalTeamSnapshot>? Rivals = null,
    RaceLength RaceLength = RaceLength.Half,
    IReadOnlyList<MailSnapshot>? Mail = null,
    IReadOnlyList<TodoSnapshot>? Todo = null)
{
    /// <summary>Emails in the inbox not read yet.</summary>
    public int UnreadMail => Mail?.Count(mail => !mail.Read) ?? 0;
}
