namespace PaddockMaster.Core;

/// <summary>Laps run on one set of tyres, first and last lap included.</summary>
public sealed record RacePlanStint(TyreCompound Tyre, int FromLap, int ToLap);

public enum RacePlanKind
{
    /// <summary>The quickest plan to the flag.</summary>
    Pick,
    StopNow,
    StayOut,
    OneStop,
    TwoStop,
    /// <summary>Only right if the forecast rain arrives.</summary>
    IfRain
}

/// <summary>
/// A way to the flag. The places are a range, equal once the race has settled,
/// and null when they cannot be known. <see cref="DeltaSeconds"/> is against
/// the pick: positive is slower.
/// </summary>
public sealed record RacePlan(
    RacePlanKind Kind,
    IReadOnlyList<RacePlanStint> Stints,
    int? BestFinish,
    int? WorstFinish,
    double DeltaSeconds);

/// <summary>What a tyre loses each lap, and the lap the fitted set falls off its cliff (null if it lasts).</summary>
public sealed record TyreLifeEstimate(TyreCompound Tyre, double SecondsPerLap, int? CliffLap);

public enum BattleCall
{
    Hold,
    Attack,
    Defend
}

/// <summary>
/// The fight a car is in. <see cref="ClosingSecondsPerLap"/> is positive when
/// the car behind is catching, and null until two clean laps can be compared;
/// <see cref="ChancePercent"/> is the chance of a pass by <see cref="ChanceByLap"/>.
/// </summary>
public sealed record BattleProjection(
    int Position,
    string OpponentName,
    int OpponentPosition,
    bool OpponentAhead,
    bool TeamMate,
    double GapSeconds,
    IReadOnlyList<double> GapTrend,
    double? ClosingSecondsPerLap,
    int? InRangeLap,
    int? ChancePercent,
    int ChanceByLap,
    TyreCompound OpponentTyre,
    int OpponentTyreAge,
    BattleCall Call);

/// <summary>Everything the pit wall projects for one car.</summary>
public sealed record PitWallCarProjection(
    string DriverName,
    IReadOnlyList<RacePlan> Plans,
    int? WindowStartLap,
    int? WindowEndLap,
    double PitLossSeconds,
    IReadOnlyList<TyreLifeEstimate> Tyres,
    double FuelSpareKg,
    int? RainLikelyLap,
    string EngineerCall,
    BattleProjection? Battle);
