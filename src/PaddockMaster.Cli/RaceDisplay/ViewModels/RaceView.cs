using PaddockMaster.Cli.RaceDisplay.Commentary;
using PaddockMaster.Cli.RaceDisplay.Layouts;

namespace PaddockMaster.Cli.RaceDisplay;

public enum RaceSessionPhase
{
    Formation,
    Racing,
    SafetyCar,
    VirtualSafetyCar,
    Red,
    Finished
}

public enum RaceFlagState
{
    Green,
    Yellow,
    SafetyCar,
    VirtualSafetyCar,
    Red
}

public sealed record RaceView(
    int CurrentLap,
    int TotalLaps,
    TimeSpan? RaceTime,
    RaceSessionPhase Phase,
    RaceFlagState Flag,
    bool PitLaneOpen,
    IReadOnlyList<RaceTimingRow>? TimingRows = null,
    IReadOnlyList<OwnCarView>? OwnCars = null,
    RaceStrategyView? Strategy = null,
    IReadOnlyList<BattleTargetView>? Battles = null,
    string? CommandStatus = null,
    string? PendingPitCall = null,
    IReadOnlyList<CommentaryLine>? Commentary = null,
    RadioPanelView? Radio = null,
    WeatherView? Weather = null,
    TelemetryView? Telemetry = null,
    RaceControlLogView? RaceControl = null,
    IReadOnlyList<RaceClassificationRow>? Classification = null);

public sealed record RaceClassificationRow(
    int Position,
    string DriverName,
    string TeamName,
    int LapsCompleted,
    double? TotalTimeSeconds,
    string Status);

// TODO(core): Add sector, interval, tyre-age, pit, battery, and pace timing data to the filtered race snapshot.
public sealed record RaceTimingRow(
    int Position,
    int? CarNumber,
    string? DriverCode,
    string DriverName,
    string TeamName,
    string? GapToLeader,
    string? IntervalToAhead,
    string? LastLap,
    string? BestLap,
    SectorTiming? Sector1,
    SectorTiming? Sector2,
    SectorTiming? Sector3,
    string? Tyre,
    int? TyreAge,
    int? PitStops,
    string? PitStatus,
    int? PositionDelta,
    int? BatteryPercent,
    string? PaceMode,
    bool IsPlayerCar,
    string? TeamCode = null,
    string? TotalTime = null);

public sealed record SectorTiming(string Time, SectorTimingClass Class);

public enum SectorTimingClass
{
    OverallBest,
    PersonalBest,
    Slower
}
