namespace PaddockMaster.Core;

public abstract record GameEvent(DateTimeOffset OccurredAt);

public sealed record TeamCreatedEvent(
    DateTimeOffset OccurredAt,
    Guid TeamId,
    string TeamName) : GameEvent(OccurredAt);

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

public sealed record SeasonEvaluatedEvent(
    DateTimeOffset OccurredAt,
    Guid SeasonId,
    SeasonOutcome Outcome,
    string Reason) : GameEvent(OccurredAt);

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
