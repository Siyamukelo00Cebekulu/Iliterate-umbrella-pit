namespace PaddockMaster.Core;

public abstract record GameEvent(DateTimeOffset OccurredAt);

public sealed record TeamCreatedEvent(
    DateTimeOffset OccurredAt,
    Guid TeamId,
    string TeamName) : GameEvent(OccurredAt);

public sealed record AiTeamCreatedEvent(
    DateTimeOffset OccurredAt,
    Guid TeamId,
    string TeamName) : GameEvent(OccurredAt);

public sealed record AiCommandExecutedEvent(
    DateTimeOffset OccurredAt,
    Guid TeamId,
    string TeamName,
    string CommandType,
    string Arguments,
    bool Succeeded,
    string? Error) : GameEvent(OccurredAt);

public sealed record PhaseChangedEvent(
    DateTimeOffset OccurredAt,
    GamePhase From,
    GamePhase To) : GameEvent(OccurredAt);

public sealed record RdAllocatedEvent(
    DateTimeOffset OccurredAt,
    Guid TeamId,
    int Power,
    int Aero,
    int Reliability,
    int Cost) : GameEvent(OccurredAt);

public sealed record SeasonStartedEvent(
    DateTimeOffset OccurredAt,
    Guid SeasonId,
    int EventCount) : GameEvent(OccurredAt);

public sealed record SeasonRaceCompletedEvent(
    DateTimeOffset OccurredAt,
    Guid SeasonId,
    Guid EventId,
    IReadOnlyList<RaceResult> Results) : GameEvent(OccurredAt);

public sealed record SeasonAdvancedEvent(
    DateTimeOffset OccurredAt,
    Guid SeasonId,
    int PreviousEventIndex,
    int NewEventIndex) : GameEvent(OccurredAt);

public sealed record PracticeCompletedEvent(
    DateTimeOffset OccurredAt,
    Guid SeasonId,
    Guid EventId,
    PracticeFocus Focus,
    int RatingBonus) : GameEvent(OccurredAt);

public sealed record DriverSignedEvent(
    DateTimeOffset OccurredAt,
    Guid TeamId,
    Guid DriverId,
    string DriverName,
    int SalaryPerRace,
    int ContractSeasons) : GameEvent(OccurredAt);

/// <summary>
/// A driver or member of staff turned down the player's offer. They now ask
/// <paramref name="AskingSalary"/> and will hear <paramref name="OffersLeft"/>
/// more offers, or they walked out of talks.
/// </summary>
public sealed record ContractOfferRefusedEvent(
    DateTimeOffset OccurredAt,
    Guid TeamId,
    Guid PersonId,
    string Name,
    int OfferedSalary,
    int AskingSalary,
    int OffersLeft,
    bool WalkedOut) : GameEvent(OccurredAt);

public sealed record DriverContractExtendedEvent(
    DateTimeOffset OccurredAt,
    Guid TeamId,
    Guid DriverId,
    string DriverName,
    int SalaryPerRace,
    int SeasonsRemaining) : GameEvent(OccurredAt);

public sealed record DriverReleasedEvent(
    DateTimeOffset OccurredAt,
    Guid TeamId,
    Guid DriverId,
    string DriverName,
    int ReleaseFee) : GameEvent(OccurredAt);

public sealed record DriverContractExpiredEvent(
    DateTimeOffset OccurredAt,
    Guid TeamId,
    Guid DriverId,
    string DriverName) : GameEvent(OccurredAt);

public sealed record SeasonEvaluatedEvent(
    DateTimeOffset OccurredAt,
    Guid SeasonId,
    SeasonOutcome Outcome,
    string Reason) : GameEvent(OccurredAt);

/// <summary>The board has reviewed the season that just ended.</summary>
public sealed record SeasonReviewedEvent(
    DateTimeOffset OccurredAt,
    Guid SeasonId,
    SeasonReview Review) : GameEvent(OccurredAt);

/// <summary>A new season is ready to start: the old one is in the career history.</summary>
public sealed record NextSeasonPreparedEvent(
    DateTimeOffset OccurredAt,
    int SeasonNumber,
    int ConstructorsTarget,
    int Funding) : GameEvent(OccurredAt);

public sealed record FinancialTransactionEvent(
    DateTimeOffset OccurredAt,
    Guid TeamId,
    Guid TransactionId,
    TransactionKind Kind,
    int Amount,
    string Category,
    string Description) : GameEvent(OccurredAt);

public sealed record SponsorPaidEvent(
    DateTimeOffset OccurredAt,
    Guid TeamId,
    Guid SponsorId,
    int Amount) : GameEvent(OccurredAt);

public sealed record SponsorObjectiveUpdatedEvent(
    DateTimeOffset OccurredAt,
    Guid TeamId,
    Guid SponsorId,
    int TeamPosition,
    bool ObjectiveMet) : GameEvent(OccurredAt);

public sealed record SponsorWithheldEvent(
    DateTimeOffset OccurredAt,
    Guid TeamId,
    Guid SponsorId,
    string Reason) : GameEvent(OccurredAt);

public sealed record ObjectiveUpdatedEvent(
    DateTimeOffset OccurredAt,
    Guid TeamId,
    Guid ObjectiveId,
    int CurrentPosition,
    bool Completed) : GameEvent(OccurredAt);

public sealed record FacilityUpgradedEvent(
    DateTimeOffset OccurredAt,
    Guid TeamId,
    string FacilityName,
    int NewLevel,
    int Cost) : GameEvent(OccurredAt);

public sealed record DevelopmentStartedEvent(
    DateTimeOffset OccurredAt,
    Guid TeamId,
    VehicleComponent Component,
    int Cost) : GameEvent(OccurredAt);

public sealed record PartProjectStartedEvent(
    DateTimeOffset OccurredAt,
    Guid TeamId,
    CarPart Part,
    string Spec,
    int Cost,
    int Races) : GameEvent(OccurredAt);

/// <summary>A project finished after a race. A failure refunds part of the cost.</summary>
public sealed record PartProjectFinishedEvent(
    DateTimeOffset OccurredAt,
    Guid TeamId,
    CarPart Part,
    string Spec,
    bool Succeeded,
    int Refund) : GameEvent(OccurredAt);

public sealed record StaffHiredEvent(
    DateTimeOffset OccurredAt,
    Guid TeamId,
    Guid StaffId,
    string Name,
    string Role,
    int SalaryPerRace,
    int Fee) : GameEvent(OccurredAt);

public sealed record StaffLeftEvent(
    DateTimeOffset OccurredAt,
    Guid TeamId,
    Guid StaffId,
    string Name,
    string Role,
    string? NewTeam,
    int Payment) : GameEvent(OccurredAt);

public sealed record StaffOfferEvent(
    DateTimeOffset OccurredAt,
    Guid TeamId,
    Guid StaffId,
    string RivalTeam,
    int SalaryPerRace) : GameEvent(OccurredAt);

public sealed record StaffOfferAnsweredEvent(
    DateTimeOffset OccurredAt,
    Guid TeamId,
    Guid StaffId,
    bool Matched,
    int SalaryPerRace) : GameEvent(OccurredAt);

/// <summary>One of your drivers went up or down a whole point of pace.</summary>
public sealed record DriverPaceChangedEvent(
    DateTimeOffset OccurredAt,
    Guid TeamId,
    Guid DriverId,
    string DriverName,
    int PreviousPace,
    int NewPace) : GameEvent(OccurredAt);

/// <summary>A driver signed for next season, with you or with a rival.</summary>
public sealed record NextSeasonDealEvent(
    DateTimeOffset OccurredAt,
    Guid TeamId,
    string TeamName,
    Guid DriverId,
    string DriverName,
    int SalaryPerRace,
    int Seasons) : GameEvent(OccurredAt);

public sealed record StaffDealRenewedEvent(
    DateTimeOffset OccurredAt,
    Guid TeamId,
    Guid StaffId,
    string Name,
    int SalaryPerRace,
    int RacesRemaining) : GameEvent(OccurredAt);

/// <summary>A driver stopped racing over the winter.</summary>
public sealed record DriverRetiredEvent(
    DateTimeOffset OccurredAt,
    Guid DriverId,
    string DriverName,
    int Age) : GameEvent(OccurredAt);

/// <summary>An email arrived in the player's inbox.</summary>
public sealed record MailReceivedEvent(
    DateTimeOffset OccurredAt,
    int MailId,
    string Subject) : GameEvent(OccurredAt);

public sealed record MailReadEvent(
    DateTimeOffset OccurredAt,
    int MailId) : GameEvent(OccurredAt);

public sealed record PartReplacedEvent(
    DateTimeOffset OccurredAt,
    Guid TeamId,
    CarPart Part,
    int Cost) : GameEvent(OccurredAt);

public sealed record DevelopmentProgressedEvent(
    DateTimeOffset OccurredAt,
    Guid TeamId,
    VehicleComponent Component,
    int PreviousProgress,
    int NewProgress) : GameEvent(OccurredAt);

public sealed record DevelopmentCompletedEvent(
    DateTimeOffset OccurredAt,
    Guid TeamId,
    VehicleComponent Component,
    int RatingBonus) : GameEvent(OccurredAt);
