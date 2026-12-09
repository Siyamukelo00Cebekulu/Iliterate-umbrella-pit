using PaddockMaster.Core;

namespace PaddockMaster.Cli.RaceDisplay;

// TODO(core): Expose own-car tyre, fuel, battery, power-unit, damage, and driver-state telemetry.
public sealed record OwnCarView(
    string DriverName,
    TyreCompound? TyreCompound,
    int? TyreAgeLaps,
    CornerValues? TyreWearPercent,
    CornerValues? TyreTemperatureCelsius,
    double? FuelMassKg,
    double? FuelLapsRemaining,
    double? FuelBurnKgPerLap,
    string? FuelMix,
    int? BatteryChargePercent,
    string? BatteryDeploymentMode,
    string? PaceMode,
    int? EngineHealthPercent,
    int? BrakeHealthPercent,
    int? GearboxHealthPercent,
    double? EngineTemperatureCelsius,
    double? BrakeTemperatureCelsius,
    double? GearboxTemperatureCelsius,
    double? DamagePercent,
    string? CurrentStintPlan,
    string? ObedienceHint,
    string? MoodHint,
    EstimatedValueView? TyreCliffWindow,
    EstimatedValueView? FuelMarginToFinish);

public sealed record CornerValues(
    double? FrontLeft,
    double? FrontRight,
    double? RearLeft,
    double? RearRight);

// TODO(core): Expose pit windows, rejoin/traffic projections, time loss, and undercut/overcut estimates.
public sealed record RaceStrategyView(
    EstimatedValueView? PitWindow,
    TyreCompound? NextTyre,
    int? PlannedStops,
    EstimatedValueView? RejoinPosition,
    string? TrafficLevel,
    EstimatedValueView? TimeLostIfPittingNow,
    IReadOnlyList<RivalPitProjectionView>? RivalProjections,
    EstimatedValueView? SafetyCarPitTimeSaved = null,
    string? Recommendation = null);

public sealed record RivalPitProjectionView(
    string DriverName,
    EstimatedValueView? Undercut,
    EstimatedValueView? Overcut);

// TODO(core): Expose battle closing rates, catch projections, and pass/defend probabilities.
public sealed record BattleTargetView(
    BattleTargetRelation Relation,
    string DriverName,
    string? IntervalSeconds,
    string? ClosingRateSecondsPerLap,
    EstimatedValueView? LapsToCatch,
    EstimatedValueView? Probability);

public enum BattleTargetRelation
{
    Ahead,
    Behind
}

public sealed record EstimatedValueView(
    string? Value,
    string? Range,
    EstimateConfidence? Confidence);

public enum EstimateConfidence
{
    Low,
    Medium,
    High
}

// TODO(core): Add filtered driver-radio and race-control message events with reply options.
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
    IReadOnlyList<string>? QuickOptions);

public enum RadioMessageType
{
    Driver,
    Engineer,
    RaceControl
}

// TODO(core): Provide weather state, rain probabilities, per-lap forecasts, and forecast confidence.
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
    string? EngineerAdvice);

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

// TODO(core): Provide selected-car telemetry samples or per-sector speed aggregates.
public sealed record TelemetryView(
    TelemetrySampleView? LatestSample,
    IReadOnlyList<TelemetrySampleView>? LastLapSamples,
    SectorTelemetryView? LastLapSectors);

public sealed record TelemetrySampleView(
    double? SpeedKph,
    int? Gear,
    double? RpmThousands,
    int? ThrottlePercent,
    int? BrakePercent,
    double? EngineTemperatureCelsius,
    double? BrakeTemperatureCelsius,
    double? TyreTemperatureCelsius,
    double? LapTimeSeconds = null);

public sealed record SectorTelemetryView(
    SectorSpeedAggregate? Sector1,
    SectorSpeedAggregate? Sector2,
    SectorSpeedAggregate? Sector3);

public sealed record SectorSpeedAggregate(
    double? AverageSpeedKph,
    double? TopSpeedKph,
    double? MinimumSpeedKph);

// TODO(core): Emit filtered incidents, safety-car, flag, and weather-change events.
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
