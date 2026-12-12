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
    IReadOnlyList<RaceCommand>? Commands = null,
    IReadOnlyList<ScheduledRaceCommand>? ScheduledCommands = null) : GameCommand;

public sealed record AdvanceToNextSeasonEventCommand : GameCommand;

public sealed record RunPracticeCommand(PracticeFocus Focus) : GameCommand;

public sealed record SignDriverCommand(
    Guid DriverId,
    int SalaryPerRace,
    int ContractRaces) : GameCommand;

public sealed record ReleaseDriverCommand(Guid DriverId) : GameCommand;

public sealed record ApplyRecurringCostsCommand(string? PeriodKey = null) : GameCommand;

internal sealed record ApplyDriverPayrollCommand(
    Guid EventId,
    string EventName) : GameCommand;

internal sealed record EvaluateAiSponsorObjectivesCommand(
    IReadOnlyList<ChampionshipStanding> ConstructorStandings) : GameCommand;

public sealed record ProcessSponsorPaymentsCommand : GameCommand;

public sealed record UpgradeFacilityCommand(string FacilityName) : GameCommand;

public sealed record StartDevelopmentCommand(VehicleComponent Component) : GameCommand;

public sealed record AdvanceDevelopmentCommand : GameCommand;

/// <summary>Starts building a new spec of a part in a free development slot.</summary>
public sealed record StartPartProjectCommand(CarPart Part, string Spec) : GameCommand;

/// <summary>Fits a new copy of the current spec, restoring the part to full condition.</summary>
public sealed record ReplacePartCommand(CarPart Part) : GameCommand;

public sealed record CommandResult(
    bool Succeeded,
    string? Error,
    IReadOnlyList<GameEvent> Events);
