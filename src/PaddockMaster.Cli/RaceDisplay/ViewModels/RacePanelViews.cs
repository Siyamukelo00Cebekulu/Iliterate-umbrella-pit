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
    IReadOnlyList<RivalPitProjectionView>? RivalProjections);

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
