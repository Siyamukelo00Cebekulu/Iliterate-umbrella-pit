namespace PaddockMaster.Core;

public sealed record RaceEntry(
    string TeamName,
    int Power,
    int Aero,
    int Reliability,
    int DriverPace,
    TyreCompound StartingTyre = TyreCompound.Medium,
    string? DriverName = null,
    int StrategyRating = 50);

public enum TyreCompound
{
    Soft,
    Medium,
    Hard
}

public enum PaceMode
{
    Conserve,
    Neutral,
    Push
}

public enum RaceStatus
{
    Ready,
    QualifyingComplete,
    Racing,
    Finished
}

public sealed record QualifyingResult(string TeamName, double Score);

public sealed record RaceResult(
    int Position,
    string TeamName,
    int LapsCompleted,
    double TotalTime,
    string Status,
    string? DriverName = null);

public abstract record RaceCommand;

public sealed record SetPaceModeCommand(
    PaceMode PaceMode,
    string? TeamName = null,
    string? DriverName = null) : RaceCommand;

public sealed record PitCommand(
    TyreCompound? Tyre,
    string? TeamName = null,
    string? DriverName = null) : RaceCommand;

public sealed record ScheduledRaceCommand(int ApplyAtTick, RaceCommand Command);

public sealed record RaceSimulationSnapshot(
    RaceStatus Status,
    int CurrentLap,
    IReadOnlyList<int> StartingOrder,
    IReadOnlyList<RaceResult> Results,
    IReadOnlyList<RaceCarSnapshot>? Cars = null);

public sealed record RaceCarSnapshot(
    int Position,
    string TeamName,
    string? DriverName,
    int LapsCompleted,
    double TotalTimeSeconds,
    double? GapToLeaderSeconds,
    double? IntervalToAheadSeconds,
    double? LastLapTimeSeconds,
    double? BestLapTimeSeconds,
    TyreCompound Tyre,
    int TyreAgeLaps,
    int PitStops,
    int PositionDelta,
    bool Retired,
    PaceMode? PaceMode,
    double? FuelMassKg,
    double? FuelLapsRemaining,
    double? FuelBurnKgPerLap,
    IReadOnlyList<double>? LapTimes = null);

public abstract record RaceEvent;

public sealed record RaceStartedEvent(int LapCount, int EntryCount) : RaceEvent;

public sealed record LapCompletedEvent(int Lap, IReadOnlyList<string> OrderedTeamNames) : RaceEvent;

public sealed record PitCompletedEvent(string TeamName, TyreCompound Tyre) : RaceEvent;

public sealed record PaceChangedEvent(string TeamName, PaceMode PaceMode) : RaceEvent;

public sealed record MechanicalFailureEvent(string TeamName, int Lap) : RaceEvent;

public sealed record OvertakeEvent(
    string ChallengerTeamName,
    string OvertakenTeamName,
    int Lap) : RaceEvent;

public sealed record RaceFinishedEvent(IReadOnlyList<RaceResult> Results) : RaceEvent;
