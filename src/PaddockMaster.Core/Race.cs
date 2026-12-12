namespace PaddockMaster.Core;

public sealed record RaceEntry(
    string TeamName,
    int Power,
    int Aero,
    int Reliability,
    int DriverPace,
    TyreCompound StartingTyre = TyreCompound.Medium,
    string? DriverName = null,
    int StrategyRating = 50,
    CarAttributes? Attributes = null)
{
    /// <summary>
    /// The twelve attributes the race uses. Entries built without them (demo
    /// grids, unsigned opponents) get a car derived from the three legacy
    /// ratings. When both are set, a legacy rating that differs from its
    /// family average (a practice bonus, a test override) shifts that family.
    /// </summary>
    public CarAttributes ResolveCar()
    {
        if (Attributes is null)
        {
            return CarAttributes.FromLegacy(Power, Aero, Reliability, TeamName);
        }

        CarAttributes car = Attributes;
        car = Shift(car, CarFamily.Power, Power);
        car = Shift(car, CarFamily.Aero, Aero);
        return Shift(car, CarFamily.Reliability, Reliability);
    }

    private static CarAttributes Shift(CarAttributes car, CarFamily family, int target)
    {
        if (target >= 100)
        {
            return car.AddToFamily(family, 100);
        }

        int delta = target - car.FamilyAverage(family);
        return delta == 0 ? car : car.AddToFamily(family, delta);
    }
}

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
    IReadOnlyList<RaceCarSnapshot>? Cars = null,
    int CurrentTick = 0,
    int SectorsPerLap = 1)
{
    /// <summary>The sector (1-based) the next tick will run, or 0 when finished.</summary>
    public int NextSector => Status == RaceStatus.Finished || SectorsPerLap < 1
        ? 0
        : CurrentTick % SectorsPerLap + 1;
}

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
    IReadOnlyList<double>? LapTimes = null,
    IReadOnlyList<RaceTelemetrySample>? TelemetrySamples = null);

public sealed record RaceTelemetrySample(
    int Lap,
    int Sector,
    double SpeedKph,
    int Gear,
    double RpmThousands,
    int ThrottlePercent,
    int BrakePercent,
    double EngineTemperatureCelsius,
    double BrakeTemperatureCelsius,
    double TyreTemperatureCelsius,
    double? LapTimeSeconds);

public sealed record RaceStrategyProjectionSnapshot(
    string DriverName,
    PaceMode CurrentPaceMode,
    PaceMode RecommendedPaceMode,
    int? RecommendedPitLap,
    int? PitWindowStartLap,
    int? PitWindowEndLap,
    TyreCompound? RecommendedTyre,
    int PlannedStops,
    double ProjectedFinishTimeSeconds,
    double TimeDeltaPittingNextLapSeconds,
    int? RejoinPosition,
    int CarsWithinTwoSecondsAtRejoin,
    IReadOnlyList<RivalPitProjectionSnapshot> RivalProjections,
    string Recommendation);

public sealed record RivalPitProjectionSnapshot(
    string DriverName,
    double UndercutAdvantageSeconds,
    double OvercutAdvantageSeconds);

public abstract record RaceEvent;

public sealed record RaceStartedEvent(int LapCount, int EntryCount) : RaceEvent;

public sealed record LapCompletedEvent(int Lap, IReadOnlyList<string> OrderedTeamNames) : RaceEvent;

public sealed record PitCompletedEvent(
    string TeamName,
    TyreCompound Tyre,
    string? DriverName = null) : RaceEvent;

public sealed record PaceChangedEvent(
    string TeamName,
    PaceMode PaceMode,
    string? DriverName = null) : RaceEvent;

public sealed record MechanicalFailureEvent(string TeamName, int Lap) : RaceEvent;

public sealed record OvertakeEvent(
    string ChallengerTeamName,
    string OvertakenTeamName,
    int Lap) : RaceEvent;

public sealed record RaceFinishedEvent(IReadOnlyList<RaceResult> Results) : RaceEvent;
