namespace PaddockMaster.Core;

public sealed record SeasonEvent(
    Guid Id,
    string Name,
    int LapCount,
    int Seed,
    bool RaceCompleted,
    IReadOnlyList<RaceResult>? Results,
    IReadOnlyList<RaceCommandRecord>? CommandHistory);

public sealed record RaceCommandRecord(
    string Kind,
    string? TeamName,
    PaceMode? PaceMode,
    TyreCompound? Tyre);

public sealed record ChampionshipStanding(
    string Name,
    string TeamName,
    int Points,
    int Wins);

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
    string? OutcomeExplanation);

public sealed record SeasonSnapshot(
    IReadOnlyList<SeasonEventSnapshot> Calendar,
    int CurrentEventIndex,
    IReadOnlyList<ChampionshipStandingSnapshot> DriverStandings,
    IReadOnlyList<ChampionshipStandingSnapshot> ConstructorStandings,
    Objective Objective,
    int ConstructorsTargetPosition,
    SeasonOutcome Outcome,
    string? OutcomeExplanation);

public sealed record SeasonEventSnapshot(
    string Name,
    int LapCount,
    bool RaceCompleted);

public sealed record ChampionshipStandingSnapshot(
    string Name,
    string TeamName,
    int Points,
    int Wins);
