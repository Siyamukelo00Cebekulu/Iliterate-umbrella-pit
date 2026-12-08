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
