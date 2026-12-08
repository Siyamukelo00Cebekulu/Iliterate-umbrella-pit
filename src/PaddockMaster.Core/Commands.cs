namespace PaddockMaster.Core;

public abstract record GameCommand;

public sealed record CreateTeamCommand(string TeamName) : GameCommand;

public sealed record AdvancePhaseCommand(GamePhase TargetPhase) : GameCommand;

public sealed record AllocateRdCommand(
    int Power,
    int Aero,
    int Reliability) : GameCommand;

public sealed record CommandResult(
    bool Succeeded,
    string? Error,
    IReadOnlyList<GameEvent> Events);
