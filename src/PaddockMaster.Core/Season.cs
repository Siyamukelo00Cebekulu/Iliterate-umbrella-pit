namespace PaddockMaster.Core;

public sealed record SeasonEvent(
    Guid Id,
    string Name,
    int LapCount,
    int Seed,
    bool RaceCompleted,
    IReadOnlyList<RaceResult>? Results,
    IReadOnlyList<RaceCommandRecord>? CommandHistory,
    PracticeResult? Practice = null,
    WeekendState? Weekend = null,
    RaceReport? Report = null,
    RaceLength Length = RaceLength.Short);

public enum PracticeFocus
{
    Power,
    Aerodynamics,
    Reliability,
    DriverPreparation,
    RaceStrategy
}

public sealed record PracticeResult(
    PracticeFocus Focus,
    int RatingBonus);

public sealed record RaceCommandRecord(
    string Kind,
    string? TeamName,
    PaceMode? PaceMode,
    TyreCompound? Tyre,
    string? DriverName = null,
    int? ApplyAtTick = null,
    string? Mode = null);

/// <summary>
/// One line of a championship table. In the drivers' table
/// <paramref name="TeamName"/> is the team the driver races for now, or
/// <see cref="FreeAgent"/> for a driver who scored points and then lost the seat.
/// </summary>
public sealed record ChampionshipStanding(
    string Name,
    string TeamName,
    int Points,
    int Wins)
{
    /// <summary>The team name shown for a driver who has points but no seat.</summary>
    public const string FreeAgent = "Free agent";
}

public sealed record Objective(
    string Name,
    int MaximumFinalPosition,
    bool Completed);

public sealed record SeasonEvaluation(
    SeasonOutcome Outcome,
    string Reason,
    bool ObjectivesMet,
    bool ConstructorsTargetMet,
    bool Bankrupt);

public enum SeasonOutcome
{
    InProgress,
    Won,
    Lost
}

/// <summary>
/// One season. <paramref name="Number"/> counts from 1 over a career, and
/// <paramref name="Review"/> is the board's verdict once the last race is run.
/// Past seasons are kept in <see cref="GameState.CareerHistory"/>.
/// </summary>
public sealed record Season(
    Guid Id,
    string PlayerTeamName,
    IReadOnlyList<SeasonEvent> Calendar,
    int CurrentEventIndex,
    IReadOnlyList<ChampionshipStanding> DriverStandings,
    IReadOnlyList<ChampionshipStanding> ConstructorStandings,
    Objective Objective,
    int ConstructorsTargetPosition,
    SeasonOutcome Outcome,
    string? OutcomeExplanation,
    int Number = 1,
    SeasonReview? Review = null);

public sealed record SeasonSnapshot(
    IReadOnlyList<SeasonEventSnapshot> Calendar,
    int CurrentEventIndex,
    IReadOnlyList<ChampionshipStandingSnapshot> DriverStandings,
    IReadOnlyList<ChampionshipStandingSnapshot> ConstructorStandings,
    Objective Objective,
    int ConstructorsTargetPosition,
    SeasonOutcome Outcome,
    string? OutcomeExplanation,
    int Number = 1,
    SeasonReview? Review = null);

public sealed record SeasonEventSnapshot(
    string Name,
    int LapCount,
    bool RaceCompleted,
    PracticeResultSnapshot? Practice = null,
    IReadOnlyList<RaceResult>? Results = null,
    WeekendState? Weekend = null,
    RaceReport? Report = null,
    SessionForecast? RaceForecast = null);

public sealed record PracticeResultSnapshot(
    PracticeFocus Focus,
    int RatingBonus);

public sealed record ChampionshipStandingSnapshot(
    string Name,
    string TeamName,
    int Points,
    int Wins);
