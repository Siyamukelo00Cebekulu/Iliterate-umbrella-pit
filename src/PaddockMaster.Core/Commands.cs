namespace PaddockMaster.Core;

public abstract record GameCommand;

public sealed record CreateTeamCommand(string TeamName) : GameCommand;

public sealed record AdvancePhaseCommand(GamePhase TargetPhase) : GameCommand;

public sealed record AllocateRdCommand(
    int Power,
    int Aero,
    int Reliability) : GameCommand;

public sealed record StartSeasonCommand(
    int ConstructorsTargetPosition = 6,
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

/// <summary>
/// Signs a free agent or a rival's staff member. A rival is paid the release
/// fee. Whoever holds the seat now leaves with severance. For a race
/// engineer, <paramref name="Seat"/> picks the car (1 or 2).
/// </summary>
public sealed record HireStaffCommand(Guid StaffId, int Seat = 0) : GameCommand;

/// <summary>Lets a member of staff go, paying up to three races of salary.</summary>
public sealed record FireStaffCommand(Guid StaffId) : GameCommand;

/// <summary>Answers a rival's offer: match their salary, or let your staff member go for the release fee.</summary>
public sealed record AnswerStaffOfferCommand(bool Match) : GameCommand;

public sealed record CommandResult(
    bool Succeeded,
    string? Error,
    IReadOnlyList<GameEvent> Events);
