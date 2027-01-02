namespace PaddockMaster.Core;

public abstract record GameCommand;

public sealed record CreateTeamCommand(string TeamName) : GameCommand;

public sealed record AdvancePhaseCommand(GamePhase TargetPhase) : GameCommand;

public sealed record AllocateRdCommand(
    int Power,
    int Aero,
    int Reliability) : GameCommand;

/// <summary>
/// Starts the season's first race weekend. Targets left out are the board's:
/// P6 and a top-8 driver in a first season, then whatever the last season's
/// review set.
/// </summary>
public sealed record StartSeasonCommand(
    int? ConstructorsTargetPosition = null,
    int? MaximumFinalDriverPosition = null) : GameCommand;

/// <summary>
/// Closes a reviewed season and gets the team ready for the next: contracts
/// count down, the car carries over half its development, and the new
/// season's funding arrives. Then sign drivers and start the season.
/// </summary>
public sealed record StartNextSeasonCommand : GameCommand;

/// <summary>
/// Sets how long races are: every round whose weekend has not begun, and the
/// seasons after. A round already practised or qualified keeps its laps.
/// </summary>
public sealed record SetRaceLengthCommand(RaceLength Length) : GameCommand;

public sealed record CompleteCurrentSeasonRaceCommand(
    IReadOnlyList<RaceCommand>? Commands = null,
    IReadOnlyList<ScheduledRaceCommand>? ScheduledCommands = null) : GameCommand;

public sealed record AdvanceToNextSeasonEventCommand : GameCommand;

public sealed record RunPracticeCommand(PracticeFocus Focus) : GameCommand;

/// <summary>
/// Offers a free agent a deal. <paramref name="ContractSeasons"/> counts the
/// current season: 1 runs to the end of it. The driver signs if the salary is
/// at least the lowest they will take; otherwise they counter or walk out of
/// talks (a <see cref="ContractOfferRefusedEvent"/>). See <see cref="NegotiationRules"/>.
/// </summary>
public sealed record SignDriverCommand(
    Guid DriverId,
    int SalaryPerRace,
    int ContractSeasons) : GameCommand;

/// <summary>Adds seasons to a driver's deal. The driver asks for at least the market rate for their pace.</summary>
public sealed record ExtendDriverContractCommand(
    Guid DriverId,
    int Seasons) : GameCommand;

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
/// Offers a free agent or a rival's staff member a deal. Without
/// <paramref name="SalaryPerRace"/> the offer is what they ask, which they
/// always take; a lower offer is negotiated like a driver's (see
/// <see cref="NegotiationRules"/>). Once they sign, a rival is paid the
/// release fee and whoever holds the seat now leaves with severance. For a
/// race engineer, <paramref name="Seat"/> picks the car (1 or 2).
/// </summary>
public sealed record HireStaffCommand(Guid StaffId, int Seat = 0, int? SalaryPerRace = null) : GameCommand;

/// <summary>
/// Puts a setup on one of the player's cars for this race weekend, until
/// qualifying starts. Null hands the car back to the crew.
/// </summary>
public sealed record SetCarSetupCommand(string DriverName, CarSetup? Setup) : GameCommand;

/// <summary>
/// Keeps a car's setup for the next visit to the circuit, replacing the one
/// kept before. It is the setup on the car now or, with
/// <paramref name="EventIndex"/>, the one it raced with in that round.
/// </summary>
public sealed record SaveCarSetupCommand(string DriverName, int? EventIndex = null) : GameCommand;

/// <summary>Lets a member of staff go, paying up to three races of salary.</summary>
public sealed record FireStaffCommand(Guid StaffId) : GameCommand;

/// <summary>Answers a rival's offer: match their salary, or let your staff member go for the release fee.</summary>
public sealed record AnswerStaffOfferCommand(bool Match) : GameCommand;

/// <summary>Marks an email in the inbox as read.</summary>
public sealed record ReadMailCommand(int MailId) : GameCommand;

/// <summary>Puts a to-do item off until after the next race, if its deadline allows.</summary>
public sealed record PutOffTodoCommand(string Key) : GameCommand;

/// <summary>A new deal for a member of staff near the end of theirs: 10 or 20 more races.</summary>
public sealed record RenewStaffCommand(Guid StaffId, int Races = StaffRules.ContractRaces) : GameCommand;

/// <summary>Chooses what happens when a staff deal runs out.</summary>
public sealed record SetDealEndCommand(Guid StaffId, DealEnd AtTheEnd) : GameCommand;

/// <summary>Gives a race engineer or the HR manager a job until it is changed. Scouting needs a driver to watch.</summary>
public sealed record SetStaffJobCommand(Guid StaffId, StaffJob Job, Guid? DriverId = null) : GameCommand;

/// <summary>The two race engineers change cars. Each pair starts again on knowing each other.</summary>
public sealed record SwapRaceEngineersCommand : GameCommand;

/// <summary>
/// Offers a driver a deal from next season, in car <paramref name="Seat"/>.
/// The offer is negotiated like any other (see <see cref="NegotiationRules"/>).
/// </summary>
public sealed record SignNextSeasonDriverCommand(
    Guid DriverId,
    int Seat,
    int SalaryPerRace,
    int Seasons) : GameCommand;

/// <summary>Starts interviews with up to three drivers for next season.</summary>
public sealed record StartInterviewsCommand(IReadOnlyList<Guid> DriverIds) : GameCommand;

public sealed record AskInterviewQuestionCommand(Guid DriverId, InterviewQuestion Question) : GameCommand;

/// <summary>Books a test day: after the next race the scouts know much more about the driver's limit.</summary>
public sealed record BookTestDayCommand(Guid DriverId) : GameCommand;

public sealed record DropInterviewCommand(Guid DriverId) : GameCommand;

public sealed record CommandResult(
    bool Succeeded,
    string? Error,
    IReadOnlyList<GameEvent> Events);
