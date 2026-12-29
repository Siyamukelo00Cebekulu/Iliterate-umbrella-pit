using PaddockMaster.Cli.RaceDisplay.Commands;
using PaddockMaster.Cli.RaceDisplay.Commentary;
using PaddockMaster.Cli.RaceDisplay.Iso;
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
    IReadOnlyList<BattleView>? Battles = null,
    string? CommandStatus = null,
    string? PendingPitCall = null,
    IReadOnlyList<CommentaryLine>? Commentary = null,
    RadioPanelView? Radio = null,
    WeatherView? Weather = null,
    TelemetryView? Telemetry = null,
    RaceControlLogView? RaceControl = null,
    IReadOnlyList<RaceClassificationRow>? Classification = null,
    string? CommandInput = null,
    int CurrentSector = 0,
    bool IsPaused = false,
    int SelectedCar = 0,
    string? CircuitCode = null,
    IReadOnlyList<MapCarView>? MapCars = null,
    double SectorFraction = 0,
    bool OnGrid = false,
    RaceCamera Camera = RaceCamera.Circuit,
    OrderMenuView? Menu = null,
    DecisionView? Decision = null);

/// <summary>A running car on the track map: <see cref="Laps"/> is how far it has gone (only the fraction is drawn).</summary>
public sealed record MapCarView(
    int Position,
    int? CarNumber,
    string DriverName,
    bool IsPlayerCar,
    double Laps);

public sealed record RaceClassificationRow(
    int Position,
    string DriverName,
    string TeamName,
    int LapsCompleted,
    double? TotalTimeSeconds,
    string Status);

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
    string? Tyre,
    int? TyreAge,
    int? PitStops,
    string? PitStatus,
    int? PositionDelta,
    int? BatteryPercent,
    string? PaceMode,
    bool IsPlayerCar,
    string? TeamCode = null,
    string? TotalTime = null,
    int TeamColour = 0,
    IReadOnlyList<double>? IntervalTrend = null,
    string? QualifyingLap = null,
    string? GapToPole = null,
    string? GridNote = null);
