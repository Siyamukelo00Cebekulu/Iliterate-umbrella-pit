namespace PaddockMaster.Core;

/// <summary>
/// A car's plan for the race, chosen between qualifying and the start. It
/// becomes ordinary race orders on the grid, so everything but the starting
/// tyre can still be changed from the pit wall.
/// </summary>
/// <param name="StopLap">The planned stop is served at the end of this lap; null plans no stop.</param>
/// <param name="NextTyre">What the planned stop fits.</param>
/// <param name="OpeningPace">The pace for the first <see cref="StrategyRules.OpeningLaps"/> laps; standard after them.</param>
/// <param name="RainStopLap">The lap the car boxes for rain tyres, if rain is there or due on the next lap.</param>
public sealed record CarStrategy(
    TyreCompound StartTyre,
    int? StopLap,
    TyreCompound NextTyre,
    PaceMode OpeningPace,
    int RainStopLap);

/// <summary>
/// Sets one of the player's cars' race plan. <paramref name="Strategy"/> null
/// clears it: the car starts on mediums and gets no orders.
/// </summary>
public sealed record SetRaceStrategyCommand(string DriverName, CarStrategy? Strategy) : GameCommand;

public static class StrategyRules
{
    /// <summary>Fewer laps than this leave no room to plan a stop, and the race runs without plans.</summary>
    public const int ShortestRace = 8;

    /// <summary>Laps the opening pace is held for.</summary>
    public const int OpeningLaps = 5;

    /// <summary>The first and last laps a stop can be planned for: outside them it only costs time.</summary>
    public const int FirstStopLap = 3;
    public static int LastStopLap(int laps) => laps - 2;

    public static IReadOnlyList<TyreCompound> Slicks { get; } =
        new[] { TyreCompound.Soft, TyreCompound.Medium, TyreCompound.Hard };

    public static IReadOnlyList<PaceMode> OpeningPaces { get; } =
        new[] { PaceMode.Push, PaceMode.Neutral, PaceMode.Conserve };

    /// <summary>What is wrong with a plan for a race of <paramref name="laps"/>, or null.</summary>
    public static string? Check(CarStrategy plan, int laps)
    {
        if (!Slicks.Contains(plan.StartTyre) || !Slicks.Contains(plan.NextTyre))
        {
            return "Plan with softs, mediums or hards: rain tyres are fitted when it rains.";
        }

        if (!OpeningPaces.Contains(plan.OpeningPace))
        {
            return "Open the race at push, standard or conserve.";
        }

        if (plan.StopLap is int stop && (stop < FirstStopLap || stop > LastStopLap(laps)))
        {
            return $"Plan the stop between lap {FirstStopLap} and lap {LastStopLap(laps)}.";
        }

        return plan.RainStopLap < 1 || plan.RainStopLap >= laps
            ? $"The rain stop has to be between lap 1 and lap {laps - 1}."
            : null;
    }
}

/// <summary>How a plan should go. Seconds are against the quickest of the car's ready plans; below zero is quicker.</summary>
/// <param name="OnBalance">Both weathers weighed by the chance of rain, against the best ready plan.</param>
/// <param name="TyreLifePercent">The most any set is used in the dry; above 100 it is past its life.</param>
/// <param name="WornFromLap">The first dry lap on a set past its life.</param>
/// <param name="FuelLeftKg">The least fuel in the tank before a stop or the flag.</param>
/// <param name="ExtraStop">One more stop that would beat this plan in the dry, and what it gains.</param>
public sealed record StrategyEstimate(
    double DryLoss,
    double RainLoss,
    double OnBalance,
    int TyreLifePercent,
    int? WornFromLap,
    double FuelLeftKg,
    IReadOnlyList<RacePlanStint> Dry,
    IReadOnlyList<RacePlanStint> Rain,
    (int Lap, TyreCompound Tyre, double Gain)? ExtraStop)
{
    /// <summary>The least fuel the plan leaves in the forecast rain; below zero the car runs dry.</summary>
    public double RainFuelLeftKg { get; init; }

    /// <summary>Whether the car runs out of fuel on this plan in a dry race.</summary>
    public bool RunsDry => FuelLeftKg < 0;

    /// <summary>Whether it runs out in the forecast rain.</summary>
    public bool RunsDryInRain => RainFuelLeftKg < 0;
}

public sealed record ReadyPlan(CarStrategy Plan, StrategyEstimate Estimate);

/// <param name="Plan">The plan on the car now: the player's, or the engineer's until one is set.</param>
/// <param name="Chosen">Whether the player set it.</param>
/// <param name="Ready">Four different plans, the engineer's pick first.</param>
/// <param name="BestStopLaps">The best lap to stop from this start tyre, for each next tyre.</param>
public sealed record StrategyCar(
    int CarNumber,
    string DriverName,
    int GridPosition,
    CarStrategy Plan,
    bool Chosen,
    StrategyEstimate Estimate,
    IReadOnlyList<ReadyPlan> Ready,
    IReadOnlyDictionary<TyreCompound, int> BestStopLaps);

public enum ForecastConfidence
{
    Low,
    Medium,
    High
}

/// <param name="ByLap">Chance of rain on each lap, seen from the grid.</param>
/// <param name="LikelyFrom">The first lap rain is likely; null when it is not.</param>
/// <param name="Chance">Chance of a race that needs rain tyres, in percent.</param>
/// <param name="StopLaps">The laps to choose from for the rain stop: before it starts, as it starts, a lap later.</param>
public sealed record RaceRainOutlook(
    IReadOnlyList<int> ByLap,
    int? LikelyFrom,
    int PeakLap,
    int PeakPercent,
    int Chance,
    ForecastConfidence Confidence,
    double TrackTemperature,
    IReadOnlyList<int> StopLaps);

/// <summary>A tyre here, for the average of the player's cars.</summary>
public sealed record StrategyTyre(TyreCompound Tyre, double PaceSeconds, double LossPerLap, int Laps);

/// <summary>A rival starting next to one of the player's cars.</summary>
/// <param name="StopLap">Where its strategist would stop in the dry; null when the tyres reach the flag.</param>
/// <param name="RainReactionLaps">Laps it takes to answer a wet track.</param>
/// <param name="PaceSeconds">Seconds a lap quicker than the player's nearest car on the same tyres; below zero is slower.</param>
public sealed record StrategyRival(
    int GridPosition,
    string DriverName,
    string TeamName,
    TyreCompound StartTyre,
    int? StopLap,
    TyreCompound? NextTyre,
    int RainReactionLaps,
    double PaceSeconds);

/// <summary>Everything the race strategy screen shows.</summary>
public sealed record StrategyBoard(
    string Circuit,
    int Laps,
    RaceRainOutlook Rain,
    IReadOnlyList<StrategyCar> Cars,
    IReadOnlyList<StrategyTyre> Tyres,
    double StopSeconds,
    double VirtualSafetyCarStopSeconds,
    double SafetyCarStopSeconds,
    IReadOnlyList<StrategyRival> Rivals);
