namespace PaddockMaster.Core;

public abstract record GameCommand;

public sealed record CreateTeamCommand(string TeamName) : GameCommand;

public sealed record AdvancePhaseCommand(GamePhase TargetPhase) : GameCommand;

public sealed record AllocateRdCommand(
    int Power,
    int Aero,
    int Reliability) : GameCommand;

public sealed record StartSeasonCommand(
    int ConstructorsTargetPosition = 8,
    int MaximumFinalDriverPosition = 8) : GameCommand;

public sealed record CompleteCurrentSeasonRaceCommand(
    IReadOnlyList<RaceCommand>? Commands = null) : GameCommand;

public sealed record AdvanceToNextSeasonEventCommand : GameCommand;

public sealed record ApplyRecurringCostsCommand : GameCommand;

public sealed record ProcessSponsorPaymentsCommand : GameCommand;

public sealed record CommandResult(
    bool Succeeded,
    string? Error,
    IReadOnlyList<GameEvent> Events);
