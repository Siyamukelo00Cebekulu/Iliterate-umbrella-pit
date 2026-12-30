using PaddockMaster.Core;

namespace PaddockMaster.Cli.RaceDisplay;

/// <summary>
/// One of the player's cars. A null value is one the race has not given yet.
/// <see cref="FuelSpareKg"/> is what would be left at the next planned stop, or the flag.
/// </summary>
/// <param name="PlannedStopLap">The lap the race plan's stop is on, while it can still be called off.</param>
/// <param name="PlannedStopNear">Whether that stop is a lap away: the radio has said so.</param>
public sealed record OwnCarView(
    string DriverName,
    TyreCompound? TyreCompound,
    int? TyreAgeLaps,
    double? TyreWearPercent,
    double? FuelMassKg,
    double? FuelLapsRemaining,
    double? FuelSpareKg,
    string? FuelMix,
    int? BatteryChargePercent,
    string? BatteryDeploymentMode,
    string? PaceMode,
    string? Orders,
    int? CarNumber = null,
    int? GridPosition = null,
    bool StopPending = false,
    int? PlannedStopLap = null,
    bool PlannedStopNear = false);

/// <summary>Strategy for the selected car.</summary>
public sealed record RaceStrategyView(
    EstimatedValueView? PitWindow,
    TyreCompound? NextTyre,
    int? PlannedStops,
    EstimatedValueView? RejoinPosition,
    string? TrafficLevel,
    EstimatedValueView? TimeLostIfPittingNow,
    IReadOnlyList<RivalPitProjectionView>? RivalProjections,
    EstimatedValueView? SafetyCarPitTimeSaved = null,
    string? Recommendation = null,
    IReadOnlyList<RacePlan>? Plans = null,
    IReadOnlyList<TyreLifeEstimate>? Tyres = null,
    double? PitLossSeconds = null,
    int? WindowStartLap = null,
    int? WindowEndLap = null);

public sealed record RivalPitProjectionView(
    string DriverName,
    EstimatedValueView? Undercut,
    EstimatedValueView? Overcut);

/// <summary>The fight one of the player's cars is in.</summary>
public sealed record BattleView(
    int CarNumber,
    string DriverName,
    TyreCompound Tyre,
    int TyreAge,
    BattleProjection Battle);

public sealed record EstimatedValueView(
    string? Value,
    string? Range,
    EstimateConfidence? Confidence,
    bool IsExact = false);

public enum EstimateConfidence
{
    Low,
    Medium,
    High
}

public sealed record RadioPanelView(
    int UnreadCount,
    IReadOnlyList<RadioMessageView> Messages);

public sealed record RadioMessageView(
    int? Lap,
    string? Time,
    RadioMessageType Type,
    string Sender,
    string Recipient,
    string Text,
    bool IsUnread,
    bool NeedsReply,
    IReadOnlyList<string>? QuickOptions,
    bool AsksForStop = false);

public enum RadioMessageType
{
    Driver,
    Engineer,
    RaceControl
}

public sealed record WeatherView(
    double? AirTemperatureCelsius,
    double? TrackTemperatureCelsius,
    double? WindSpeedKph,
    string? WindDirection,
    int? HumidityPercent,
    TrackWetness? Wetness,
    double? GripIndex,
    int? RainProbabilityPercent,
    IReadOnlyList<WeatherForecastPoint>? Forecast,
    EstimateConfidence? ForecastConfidence,
    string? EngineerAdvice,
    int? RainLikelyLap = null);

public sealed record WeatherForecastPoint(
    int Lap,
    int? RainProbabilityPercent,
    EstimateConfidence? Confidence);

public enum TrackWetness
{
    Dry,
    Damp,
    Wet
}

/// <summary>
/// The selected car round the lap. <see cref="Lap"/> and <see cref="Reference"/>
/// are modelled speed traces at evenly spaced points; <see cref="SectorDeltas"/>
/// has one entry for each sector run, against the reference lap.
/// </summary>
public sealed record TelemetryView(
    TelemetrySampleView? LatestSample,
    IReadOnlyList<SpeedPoint>? Lap = null,
    IReadOnlyList<SpeedPoint>? Reference = null,
    IReadOnlyList<double>? SectorDeltas = null,
    string? ReferenceName = null,
    double? ReferenceSeconds = null);

public sealed record TelemetrySampleView(
    double? SpeedKph,
    int? Gear,
    double? RpmThousands,
    int? ThrottlePercent,
    int? BrakePercent,
    double? EngineTemperatureCelsius,
    double? BrakeTemperatureCelsius,
    double? TyreTemperatureCelsius,
    double? LapTimeSeconds = null,
    int? Sector = null);

public sealed record RaceControlLogView(
    IReadOnlyList<RaceControlMessageView> Messages);

public sealed record RaceControlMessageView(
    int? Lap,
    int? Sector,
    int Importance,
    RaceControlMessageType Type,
    string Description,
    IReadOnlyList<string>? InvolvedCars);

public enum RaceControlMessageType
{
    Incident,
    SafetyCarDeployed,
    SafetyCarEnding,
    FlagChanged,
    WeatherChanged
}
