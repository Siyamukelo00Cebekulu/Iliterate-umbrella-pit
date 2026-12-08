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
