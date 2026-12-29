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
    CarAttributes? Attributes = null,
    int WornPartRisk = 0,
    double PitStopDelta = 0,
    int PitErrorPerMille = 0,
    int PenaltyPerMille = 0,
    double TyreWearScale = 1,
    double Form = 0,
    CarSetup? Setup = null)
{
    /// <summary>Largest weekend form swing, in pace points either way.</summary>
    public const double MaximumForm = 3.5;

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
    Hard,
    /// <summary>For a damp track; slow and short-lived once it dries.</summary>
    Intermediate,
    /// <summary>Full wets for standing water.</summary>
    Wet
}

/// <summary>Race control's state of the track.</summary>
public enum TrackFlag
{
    Green,
    /// <summary>Local yellow: no overtaking for a sector.</summary>
    Yellow,
    /// <summary>Every car slows to the same delta; gaps freeze and stops are cheap.</summary>
    VirtualSafetyCar,
    /// <summary>The field queues behind the safety car; gaps close and stops are cheap.</summary>
    SafetyCar
}

public enum PaceMode
{
    Conserve,
    Neutral,
    Push,
    /// <summary>Slower, but the tyres wear far less.</summary>
    TyreSave,
    /// <summary>Lift and coast: slower, but burns much less fuel.</summary>
    FuelSave
}

/// <summary>How the hybrid battery is used each sector.</summary>
public enum BatteryMode
{
    /// <summary>Recharge: no deployment, a little slower.</summary>
    Harvest,
    /// <summary>Deploy about what is harvested.</summary>
    Balanced,
    /// <summary>Deploy hard for lap time until the battery runs flat.</summary>
    Attack,
    /// <summary>Keep charge in reserve and spend it when a car is close behind.</summary>
    Defend
}

public enum FuelMix
{
    Lean,
    Standard,
    Rich
}

public enum BattleStance
{
    None,
    Attack,
    Defend
}

public enum TeamOrderKind
{
    /// <summary>Team-mates hold position and do not race each other.</summary>
    Hold,
    /// <summary>The leading team-mate lets the other one past now.</summary>
    Swap,
    /// <summary>For one lap, do not fight faster cars from behind.</summary>
    LetThrough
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

/// <param name="Plan">A stop from the race plan is dropped when it no longer makes sense; an order is always served.</param>
public sealed record PitCommand(
    TyreCompound? Tyre,
    string? TeamName = null,
    string? DriverName = null,
    StopPlan Plan = StopPlan.Order) : RaceCommand;

/// <summary>Where a pit call came from.</summary>
public enum StopPlan
{
    /// <summary>The pit wall called it.</summary>
    Order,
    /// <summary>The race plan's stop for slicks.</summary>
    Planned,
    /// <summary>The race plan's stop for rain tyres, only if there is rain.</summary>
    IfRain
}

public sealed record SetBatteryModeCommand(
    BatteryMode Mode,
    string? TeamName = null,
    string? DriverName = null) : RaceCommand;

public sealed record ChangeFuelMixCommand(
    FuelMix Mix,
    string? TeamName = null,
    string? DriverName = null) : RaceCommand;

/// <summary>Attack or defend flat out for <see cref="RaceSimulation.BattleStanceLaps"/> laps.</summary>
public sealed record SetBattleStanceCommand(
    BattleStance Stance,
    string? TeamName = null,
    string? DriverName = null) : RaceCommand;

public sealed record TeamOrderCommand(TeamOrderKind Order, string TeamName) : RaceCommand;

/// <summary>The team parks the car (for example when the player walks away mid-race).</summary>
public sealed record RetireCarCommand(string TeamName, string? DriverName = null) : RaceCommand;

public sealed record ScheduledRaceCommand(int ApplyAtTick, RaceCommand Command);

public sealed record RaceSimulationSnapshot(
    RaceStatus Status,
    int CurrentLap,
    IReadOnlyList<int> StartingOrder,
    IReadOnlyList<RaceResult> Results,
    IReadOnlyList<RaceCarSnapshot>? Cars = null,
    int CurrentTick = 0,
    int SectorsPerLap = 1,
    RaceConditionsSnapshot? Conditions = null)
{
    /// <summary>The sector (1-based) the next tick will run, or 0 when finished.</summary>
    public int NextSector => Status == RaceStatus.Finished || SectorsPerLap < 1
        ? 0
        : CurrentTick % SectorsPerLap + 1;
}

/// <summary>Weather and race control as the pit wall sees them.</summary>
public sealed record RaceConditionsSnapshot(
    TrackFlag Flag,
    int? FlagLapsRemaining,
    double Wetness,
    double RainIntensity,
    double AirTemperatureCelsius,
    double TrackTemperatureCelsius,
    IReadOnlyList<RainForecastSnapshot> Forecast)
{
    /// <summary>The tyre the track calls for right now.</summary>
    public TyreCompound IdealTyreFamily => RaceWeather.IdealTyre(Wetness);
}

/// <summary>Forecast chance of rain on a coming lap; less certain further ahead.</summary>
public sealed record RainForecastSnapshot(int Lap, int RainProbabilityPercent, int LapsAhead);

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
    IReadOnlyList<RaceTelemetrySample>? TelemetrySamples = null,
    double? TyreWearPercent = null,
    double? BatteryPercent = null,
    BatteryMode? BatteryMode = null,
    FuelMix? FuelMix = null,
    BattleStance? Stance = null,
    int StartingPosition = 0,
    double? QualifyingLapSeconds = null,
    IReadOnlyList<double>? IntervalTrend = null,
    IReadOnlyList<double>? LapSectorSeconds = null,
    IReadOnlyList<double>? ReferenceSectorSeconds = null);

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
    string Recommendation)
{
    /// <summary>What the best plan with a stop gains on staying out to the flag; below zero when staying out is quicker.</summary>
    public double StopGainSeconds { get; init; }

    /// <summary>Whether the stop has to be made: the fuel will not reach the flag without it.</summary>
    public bool StopForFuel { get; init; }

    /// <summary>How far the fuel on board goes at the recommended pace.</summary>
    public double FuelLapsAtRecommendedPace { get; init; }
}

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

/// <summary>A slow stop or a penalty at a pit stop: time lost, and why.</summary>
public sealed record PitStopIssueEvent(
    string TeamName,
    string? DriverName,
    int Lap,
    string Description,
    double SecondsLost) : RaceEvent;

/// <summary>A car boxed without a call: its tank would not have lasted another lap.</summary>
public sealed record LowFuelStopEvent(string TeamName, string? DriverName, int Lap) : RaceEvent;

/// <summary>A stop from the race plan came up: the car boxes at the end of this lap, or stays out and why.</summary>
public sealed record PlannedStopEvent(
    string TeamName,
    string? DriverName,
    int Lap,
    TyreCompound Tyre,
    bool ForRain,
    string? OffBecause) : RaceEvent;

public sealed record PaceChangedEvent(
    string TeamName,
    PaceMode PaceMode,
    string? DriverName = null) : RaceEvent;

public sealed record MechanicalFailureEvent(string TeamName, int Lap) : RaceEvent;

/// <summary>A car crashed or spun out of the race.</summary>
public sealed record IncidentEvent(
    string TeamName,
    string? DriverName,
    int Lap,
    int Sector,
    string Description) : RaceEvent;

/// <summary>The team retired a car on purpose.</summary>
public sealed record CarRetiredEvent(string TeamName, string? DriverName, int Lap) : RaceEvent;

/// <summary>
/// Race control changed the flag. <paramref name="Ending"/> marks the warning
/// that a safety car comes in at the end of this lap.
/// </summary>
public sealed record FlagChangedEvent(
    TrackFlag Flag,
    int Lap,
    int Sector,
    string Description,
    bool Ending = false) : RaceEvent;

public sealed record WeatherChangedEvent(
    int Lap,
    double Wetness,
    double RainIntensity,
    string Description) : RaceEvent;

public sealed record OutOfFuelEvent(string TeamName, int Lap, string? DriverName = null) : RaceEvent;

public sealed record TeamOrderEvent(
    string TeamName,
    TeamOrderKind Order,
    bool Applied,
    string Detail,
    int Lap) : RaceEvent;

/// <summary>
/// One car passes another. The driver names tell two cars of the same team
/// apart; they are null for entries without a named driver.
/// </summary>
public sealed record OvertakeEvent(
    string ChallengerTeamName,
    string OvertakenTeamName,
    int Lap,
    string? ChallengerDriverName = null,
    string? OvertakenDriverName = null) : RaceEvent;

public sealed record RaceFinishedEvent(IReadOnlyList<RaceResult> Results) : RaceEvent;
