using System.Globalization;

namespace PaddockMaster.Core;

/// <summary>
/// What the pit wall projects from the race: plans to the flag, tyre life,
/// fuel and the battle each player car is in. Everything here reads the race
/// and changes nothing in it; projections use expected times, never the dice.
/// </summary>
public sealed partial class RaceSimulation
{
    /// <summary>Laps a battle projection looks ahead.</summary>
    public const int BattleHorizonLaps = 3;

    /// <summary>Until this many laps are run a finish is given as a range of places.</summary>
    public const int PlanRangeLaps = 3;

    /// <summary>Most stops a plan is worked out for.</summary>
    private const int MaxPlannedStops = 3;

    private const int TrendLaps = 8;
    private const int ClosingLaps = 3;

    /// <summary>A forecast at least this likely is worth planning for.</summary>
    public const int RainLikelyPercent = 60;

    /// <summary>A forecast at least this likely is worth a mention.</summary>
    public const int RainPossiblePercent = 30;

    /// <summary>Lap-to-lap spread in seconds, from three sector draws of up to 0.8s.</summary>
    private const double LapSpreadSeconds = 0.85;

    private IReadOnlyDictionary<string, double> _gridLaps = new Dictionary<string, double>();
    private int _lastNeutralisedLap;
    private int _planCacheTick = -1;
    private string? _planCacheTeam;
    private IReadOnlyList<PitWallCarProjection> _planCache = Array.Empty<PitWallCarProjection>();

    /// <summary>What a mid-field car needs for a clear, dry lap here.</summary>
    public double ReferenceLapSeconds => _referenceLapSeconds;

    /// <summary>One projection per running car of the team, in race order.</summary>
    public IReadOnlyList<PitWallCarProjection> GetPitWallProjections(string playerTeamName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(playerTeamName);
        // Commands only take effect as a sector starts, so a tick's answer holds until the next.
        if (_planCacheTick == _currentTick && _planCacheTeam == playerTeamName)
        {
            return _planCache;
        }

        RuntimeEntry[] running = ShownOrder().Where(runtime => !runtime.Retired).ToArray();
        int remaining = _lapCount - CompletedLaps;
        IReadOnlyList<PitWallCarProjection> projections = Array.Empty<PitWallCarProjection>();
        if (remaining > 0 && Status != RaceStatus.Finished)
        {
            Dictionary<RuntimeEntry, double> finishes = running.ToDictionary(
                runtime => runtime,
                runtime => new StintTable(this, runtime, remaining).BestTotal());
            projections = running
                .Where(runtime => runtime.Entry.TeamName == playerTeamName)
                .Select(runtime => ProjectCar(runtime, running, finishes, remaining))
                .ToArray();
        }

        _planCacheTick = _currentTick;
        _planCacheTeam = playerTeamName;
        _planCache = projections;
        return projections;
    }

    /// <summary>The gap to <paramref name="other"/> at the end of recent laps, oldest first.</summary>
    private static double[] IntervalTrend(RuntimeEntry runtime, RuntimeEntry? other)
    {
        if (other is null || ReferenceEquals(runtime, other) || other.Retired)
        {
            return Array.Empty<double>();
        }

        int laps = Math.Min(runtime.LapEndTimes.Count, other.LapEndTimes.Count);
        return Enumerable.Range(0, laps)
            .Skip(Math.Max(0, laps - TrendLaps))
            .Select(lap => Math.Round(Math.Abs(runtime.LapEndTimes[lap] - other.LapEndTimes[lap]), 3))
            .ToArray();
    }

    // ---- Plans -----------------------------------------------------------------

    private sealed record Stop(int Offset, TyreCompound Tyre);

    private sealed record PlanTotal(double Total, IReadOnlyList<Stop> Stops);

    /// <summary>
    /// Expected race time by stint. Every stop fits new tyres and fills the
    /// tank, so a stint costs the same whenever it is run and each stint is
    /// worked out once instead of once a plan.
    /// </summary>
    private sealed class StintTable
    {
        private static readonly TyreCompound[] Slicks = { TyreCompound.Hard, TyreCompound.Medium, TyreCompound.Soft };
        private readonly RuntimeEntry _runtime;
        private readonly int _remaining;
        private readonly double[] _current;
        private readonly Dictionary<TyreCompound, double[]> _fresh;

        /// <summary>Quickest time for n laps from a stop, making exactly k more, and the laps to the next of them.</summary>
        private readonly double[][] _rest;
        private readonly int[][] _restStint;
        private readonly TyreCompound[] _freshTyre;
        private readonly double _burn;
        private readonly double _stopNow;
        private readonly double _stopLater;

        public StintTable(RaceSimulation race, RuntimeEntry runtime, int remaining)
        {
            _runtime = runtime;
            _remaining = remaining;
            _burn = FuelPerLap(runtime, runtime.PaceMode, runtime.FuelMix);
            _stopNow = race.PitLoss() + runtime.Entry.PitStopDelta;
            _stopLater = PitLossSeconds + runtime.Entry.PitStopDelta;
            _current = race.StintTimes(runtime, runtime.Tyre, runtime.TyreWear, runtime.LapStartFuel, remaining);
            _fresh = (race._wetness < RaceWeather.DampThreshold ? Slicks : race.PlanCompounds(runtime, remaining))
                .ToDictionary(tyre => tyre, tyre => race.StintTimes(runtime, tyre, 0, 100, remaining));
            _freshTyre = new TyreCompound[remaining + 1];
            _rest = new double[MaxPlannedStops][];
            _restStint = new int[MaxPlannedStops][];
            var stint = new double[remaining + 1];
            for (int laps = 0; laps <= remaining; laps++)
            {
                _freshTyre[laps] = _fresh.MinBy(tyre => tyre.Value[laps]).Key;
                stint[laps] = laps > 0 && Fuelled(100, laps) ? _fresh[_freshTyre[laps]][laps] : double.PositiveInfinity;
            }

            _rest[0] = stint;
            _restStint[0] = new int[remaining + 1];
            for (int more = 1; more < MaxPlannedStops; more++)
            {
                _rest[more] = new double[remaining + 1];
                _restStint[more] = new int[remaining + 1];
                for (int laps = 0; laps <= remaining; laps++)
                {
                    double best = double.PositiveInfinity;
                    for (int first = 1; first < laps; first++)
                    {
                        double total = stint[first] + _stopLater + _rest[more - 1][laps - first];
                        if (total < best)
                        {
                            best = total;
                            _restStint[more][laps] = first;
                        }
                    }

                    _rest[more][laps] = best;
                }
            }
        }

        /// <summary>Running to the flag on these tyres; null when the fuel would not last.</summary>
        public PlanTotal? NoStop() => Fuelled(_runtime.LapStartFuel, _remaining)
            ? new PlanTotal(_runtime.LapStartTotalTime + _current[_remaining], Array.Empty<Stop>())
            : null;

        /// <summary>The best plan with one stop at the end of the lap <paramref name="offset"/> laps on.</summary>
        public PlanTotal? OneStop(int offset) => PlanAt(offset, 1);

        /// <summary>The best plan of <paramref name="stops"/> stops with the first <paramref name="offset"/> laps on.</summary>
        public PlanTotal? PlanAt(int offset, int stops)
        {
            if (offset < 1 || offset >= _remaining || !Fuelled(_runtime.LapStartFuel, offset))
            {
                return null;
            }

            double rest = _rest[stops - 1][_remaining - offset];
            if (double.IsPositiveInfinity(rest))
            {
                return null;
            }

            var plan = new List<Stop>();
            int at = offset;
            for (int more = stops - 1; more >= 0; more--)
            {
                int stint = more == 0 ? _remaining - at : _restStint[more][_remaining - at];
                plan.Add(new Stop(at, _freshTyre[stint]));
                at += stint;
            }

            return new PlanTotal(_runtime.LapStartTotalTime + _current[offset] + Loss(offset) + rest, plan);
        }

        public PlanTotal? BestOneStop() => BestWith(1);

        /// <summary>The quickest plan with exactly <paramref name="stops"/> stops.</summary>
        public PlanTotal? BestWith(int stops)
        {
            int? best = null;
            double quickest = double.PositiveInfinity;
            for (int offset = 1; offset < _remaining && Fuelled(_runtime.LapStartFuel, offset); offset++)
            {
                double total = _current[offset] + Loss(offset) + _rest[stops - 1][_remaining - offset];
                if (total < quickest)
                {
                    quickest = total;
                    best = offset;
                }
            }

            return best is int first ? PlanAt(first, stops) : null;
        }

        /// <summary>The quickest finish on any plan, used to place rivals.</summary>
        public double BestTotal() => Enumerable.Range(1, MaxPlannedStops)
            .Select(BestWith)
            .Append(NoStop())
            .Where(plan => plan is not null)
            .Min(plan => (double?)plan!.Total) ?? RunOn().Total;

        /// <summary>For a car that cannot make the flag on any plan: what running on would take.</summary>
        public PlanTotal RunOn() => new(_runtime.LapStartTotalTime + _current[_remaining], Array.Empty<Stop>());

        private double Loss(int offset) => offset == 1 ? _stopNow : _stopLater;

        private bool Fuelled(double fuel, int laps) => fuel >= laps * _burn;
    }

    /// <summary>Running total of expected lap times over a stint: element n is n laps.</summary>
    private double[] StintTimes(RuntimeEntry runtime, TyreCompound tyre, double wear, double fuel, int laps, PaceMode? paceOverride = null, double dryLapCost = 0)
    {
        PaceMode pace = paceOverride ?? runtime.PaceMode;
        var totals = new double[laps + 1];
        double burn = FuelPerLap(runtime, pace, runtime.FuelMix);
        double wearPerLap = ExpectedLapWear(runtime, tyre, _wetness, pace);
        for (int lap = 1; lap <= laps; lap++)
        {
            totals[lap] = totals[lap - 1] +
                CalculateExpectedLapTime(runtime, tyre, wear, fuel, pace, runtime.FuelMix) +
                (fuel < burn ? dryLapCost : 0);
            fuel = Math.Max(0, fuel - burn);
            wear += wearPerLap;
        }

        return totals;
    }

    private static double ExpectedLapWear(RuntimeEntry runtime, TyreCompound tyre, double wetness, PaceMode? pace = null) => Math.Max(
        0.01,
        PaceWear(pace ?? runtime.PaceMode) * runtime.TyreWearFactor * RaceWeather.WearMultiplier(tyre, wetness));

    private PitWallCarProjection ProjectCar(
        RuntimeEntry car,
        RuntimeEntry[] running,
        Dictionary<RuntimeEntry, double> finishes,
        int remaining)
    {
        var table = new StintTable(this, car, remaining);
        PlanTotal? noStop = table.NoStop();
        PlanTotal? oneStop = table.BestOneStop();
        PlanTotal? twoStop = table.BestWith(2);
        PlanTotal pick = new[] { noStop, oneStop, twoStop, table.BestWith(3) }
            .Where(plan => plan is not null)
            .MinBy(plan => plan!.Total) ?? table.RunOn();

        double[] rivals = finishes.Where(item => !ReferenceEquals(item.Key, car)).Select(item => item.Value).ToArray();
        double margin = CompletedLaps < PlanRangeLaps ? LapSpreadSeconds * Math.Sqrt(remaining) : 0;
        RacePlan Describe(PlanTotal plan, RacePlanKind kind) => new(
            kind,
            Stints(car, plan.Stops),
            1 + rivals.Count(total => total < plan.Total - margin),
            1 + rivals.Count(total => total < plan.Total + margin),
            Math.Round(plan.Total - pick.Total, 1));

        var plans = new List<RacePlan> { Describe(pick, RacePlanKind.Pick) };
        int? rainLap = RainLikelyLap(car);
        if (rainLap is int rain)
        {
            plans.Add(RainPlan(car, pick, rain, remaining));
        }

        // On the grid nobody stops on lap 1, so "stop now" is only a plan once racing.
        PlanTotal? stopNow = _currentTick == 0 ? null : table.OneStop(1);
        foreach ((PlanTotal? plan, RacePlanKind kind) in new[]
        {
            (stopNow, RacePlanKind.StopNow),
            (noStop, RacePlanKind.StayOut),
            (oneStop, RacePlanKind.OneStop),
            (twoStop, RacePlanKind.TwoStop)
        })
        {
            if (plan is not null && plans.Count < 3 && !plan.Stops.SequenceEqual(pick.Stops) &&
                !(kind == RacePlanKind.OneStop && plan.Stops.SequenceEqual(stopNow?.Stops ?? Array.Empty<Stop>())))
            {
                plans.Add(Describe(plan, kind));
            }
        }

        int nextStop = pick.Stops.Count > 0 ? CompletedLaps + pick.Stops[0].Offset : _lapCount;
        double lapsToRun = nextStop - _currentTick / (double)SectorsPerLap;
        double burn = FuelPerLap(car, car.PaceMode, car.FuelMix);
        double fuelSpare = Math.Round(car.Fuel - lapsToRun * burn, 1);

        // Stops that cost no more than a second over the best one.
        int[] window = pick.Stops.Count == 0
            ? Array.Empty<int>()
            : Enumerable.Range(1, remaining - 1)
                .Where(offset => table.PlanAt(offset, pick.Stops.Count)?.Total <= pick.Total + 1)
                .ToArray();
        TyreCompound next = pick.Stops.Count > 0
            ? pick.Stops[0].Tyre
            : car.Tyre == TyreCompound.Hard ? TyreCompound.Medium : TyreCompound.Hard;
        return new PitWallCarProjection(
            car.Entry.DriverName ?? car.Entry.TeamName,
            plans,
            window.Length == 0 ? null : CompletedLaps + window.Min(),
            window.Length == 0 ? null : CompletedLaps + window.Max(),
            Math.Round(PitLoss() + car.Entry.PitStopDelta, 1),
            new[] { DescribeTyre(car, car.Tyre, fitted: true), DescribeTyre(car, next, fitted: false) }
                .DistinctBy(tyre => tyre.Tyre)
                .ToArray(),
            fuelSpare,
            rainLap,
            EngineerCall(pick, noStop, rainLap, fuelSpare),
            ProjectBattle(car, running));
    }

    private IReadOnlyList<RacePlanStint> Stints(RuntimeEntry car, IReadOnlyList<Stop> stops)
    {
        var stints = new List<RacePlanStint>();
        TyreCompound tyre = car.Tyre;
        int from = CompletedLaps + 1;
        foreach (Stop stop in stops)
        {
            int to = CompletedLaps + stop.Offset;
            stints.Add(new RacePlanStint(tyre, from, to));
            tyre = stop.Tyre;
            from = to + 1;
        }

        stints.Add(new RacePlanStint(tyre, from, _lapCount));
        return stints;
    }

    private TyreLifeEstimate DescribeTyre(RuntimeEntry car, TyreCompound tyre, bool fitted)
    {
        double wearPerLap = ExpectedLapWear(car, tyre, _wetness);
        double perLap = TyreDegradation(tyre, 1) * wearPerLap;
        int cliff = CompletedLaps + (int)Math.Floor((TyreLife(tyre) - (fitted ? car.TyreWear : 0)) / wearPerLap) + 1;
        return new TyreLifeEstimate(
            tyre,
            Math.Round(perLap, 2),
            fitted && cliff <= _lapCount ? Math.Max(CompletedLaps + 1, cliff) : null);
    }

    /// <summary>The first coming lap the forecast calls likely wet, for a car on slicks on a dry track.</summary>
    private int? RainLikelyLap(RuntimeEntry car)
    {
        if (!_settings.Weather || !RaceWeather.IsSlick(car.Tyre) ||
            _wetness >= RaceWeather.DampThreshold || RaceWeather.IsRaining(_rain))
        {
            return null;
        }

        return CreateConditionsSnapshot().Forecast
            .FirstOrDefault(point => point.RainProbabilityPercent >= RainLikelyPercent && point.Lap < _lapCount)?.Lap;
    }

    /// <summary>
    /// Stay out, then intermediates once the forecast rain arrives. Its time is
    /// against the pick in that same rain, taken as moderate; places are not
    /// given because every rival's race would change too.
    /// </summary>
    private RacePlan RainPlan(RuntimeEntry car, PlanTotal pick, int rainLap, int remaining)
    {
        const double ModerateRain = 0.5;
        Dictionary<int, int> forecast = CreateConditionsSnapshot().Forecast
            .ToDictionary(point => point.Lap, point => point.RainProbabilityPercent);
        var wetness = new double[remaining + 1];
        wetness[0] = _wetness;
        int last = 0;
        for (int offset = 1; offset <= remaining; offset++)
        {
            // Beyond the forecast the last lap it covers is taken to go on.
            int lap = CompletedLaps + offset;
            last = forecast.TryGetValue(lap, out int percent) ? percent : last;
            double wet = wetness[offset - 1];
            for (int sector = 0; sector < SectorsPerLap; sector++)
            {
                wet = RaceWeather.NextWetness(wet, last >= RainLikelyPercent - 10 ? ModerateRain : 0, _circuit.Heat);
            }

            wetness[offset] = wet;
        }

        int first = Math.Clamp(rainLap - CompletedLaps, 1, remaining);
        PlanTotal best = Enumerable.Range(first, Math.Min(3, Math.Max(1, remaining - first)))
            .Select(offset =>
            {
                var stops = new[] { new Stop(offset, TyreCompound.Intermediate) };
                return new PlanTotal(TimeInWeather(car, stops, wetness, remaining), stops);
            })
            .MinBy(plan => plan.Total)!;
        return new RacePlan(
            RacePlanKind.IfRain,
            Stints(car, best.Stops),
            null,
            null,
            Math.Round(best.Total - TimeInWeather(car, pick.Stops, wetness, remaining), 1));
    }

    private double TimeInWeather(RuntimeEntry car, IReadOnlyList<Stop> stops, double[] wetness, int remaining)
    {
        double total = car.LapStartTotalTime;
        double fuel = car.LapStartFuel;
        double wear = car.TyreWear;
        TyreCompound tyre = car.Tyre;
        double burn = FuelPerLap(car, car.PaceMode, car.FuelMix);
        for (int offset = 1; offset <= remaining; offset++)
        {
            double wet = wetness[offset];
            total += CalculateExpectedLapTime(car, tyre, wear, fuel, car.PaceMode, car.FuelMix) +
                WetnessCost(car, tyre, wet) - WetnessCost(car, tyre, _wetness);
            fuel = Math.Max(0, fuel - burn);
            wear += ExpectedLapWear(car, tyre, wet);
            if (stops.FirstOrDefault(stop => stop.Offset == offset) is Stop served)
            {
                total += PitLossSeconds + car.Entry.PitStopDelta;
                fuel = 100;
                wear = 0;
                tyre = served.Tyre;
            }
        }

        return total;
    }

    /// <summary>The weather's share of <see cref="CalculateExpectedSectorTime"/> over a lap.</summary>
    private static double WetnessCost(RuntimeEntry car, TyreCompound tyre, double wetness) =>
        RaceWeather.GripPenalty(tyre, wetness) - (car.Entry.DriverPace - 70) * 0.04 * wetness;

    private string EngineerCall(PlanTotal pick, PlanTotal? noStop, int? rainLap, double fuelSpare)
    {
        string call;
        if (pick.Stops.Count == 0)
        {
            call = fuelSpare < 0
                ? string.Create(CultureInfo.InvariantCulture, $"Fuel is {-fuelSpare:0.0} kg short of the flag: save fuel or stop.")
                : "Stay out to the flag: no stop wins time back.";
        }
        else
        {
            Stop stop = pick.Stops[0];
            string tyre = stop.Tyre switch
            {
                TyreCompound.Intermediate => "inters",
                _ => stop.Tyre.ToString().ToLowerInvariant() + "s"
            };
            string gain = noStop is null
                ? "the fuel will not last without a stop"
                : string.Create(CultureInfo.InvariantCulture, $"{noStop.Total - pick.Total:0.0}s better than staying out");
            call = $"Box on L{CompletedLaps + stop.Offset} for {tyre}{(pick.Stops.Count > 1 ? $", first of {pick.Stops.Count} stops" : string.Empty)}: {gain}.";
        }

        return rainLap is int lap ? $"{call} Rain likely from L{lap}: be ready for inters." : call;
    }

    // ---- Battles ---------------------------------------------------------------

    /// <summary>
    /// The fight that matters most to a car: the rival ahead or behind with the
    /// best chance of a pass, or the nearer one when no pass is likely.
    /// </summary>
    private BattleProjection? ProjectBattle(RuntimeEntry car, RuntimeEntry[] running)
    {
        int index = Array.IndexOf(running, car);
        RuntimeEntry? ahead = index > 0 ? running[index - 1] : null;
        RuntimeEntry? behind = index + 1 < running.Length ? running[index + 1] : null;
        return new[] { (Other: ahead, Ahead: true), (Other: behind, Ahead: false) }
            .Where(item => item.Other is not null)
            .Select(item => DescribeBattle(car, index + 1, item.Other!, item.Ahead))
            .OrderBy(battle => battle.TeamMate)
            .ThenByDescending(battle => battle.ChancePercent ?? 0)
            .ThenBy(battle => battle.GapSeconds)
            .FirstOrDefault();
    }

    private BattleProjection DescribeBattle(RuntimeEntry car, int position, RuntimeEntry other, bool otherAhead)
    {
        RuntimeEntry challenger = otherAhead ? car : other;
        RuntimeEntry defender = otherAhead ? other : car;
        double gap = challenger.TotalTime - defender.TotalTime;
        bool teamMate = car.Entry.TeamName == other.Entry.TeamName;

        // A stop or a safety car moves a gap without anyone being quicker.
        int from = Math.Max(Math.Max(car.LastPitLap, other.LastPitLap), _lastNeutralisedLap);
        int laps = Math.Min(car.LapEndTimes.Count, other.LapEndTimes.Count);
        double[] gaps = Enumerable.Range(1, laps)
            .Where(lap => lap > from)
            .Select(lap => challenger.LapEndTimes[lap - 1] - defender.LapEndTimes[lap - 1])
            .TakeLast(ClosingLaps + 1)
            .ToArray();
        double? closing = _flag == TrackFlag.Green && gaps.Length >= 2
            ? Math.Round((gaps[0] - gaps[^1]) / (gaps.Length - 1), 2)
            : null;

        double? lapsToRange = gap <= OvertakeWindowSeconds
            ? 0
            : closing is > 0.02 ? (gap - OvertakeWindowSeconds) / closing : null;
        int horizon = Math.Min(BattleHorizonLaps * SectorsPerLap, TotalTicks - _currentTick);
        int? chance = null;
        if (closing is not null)
        {
            int sectors = lapsToRange is double wait
                ? Math.Max(0, horizon - (int)Math.Ceiling(wait * SectorsPerLap))
                : 0;
            double perSector = OvertakeChancePerLap(challenger, defender, yielding: false) / (100d * SectorsPerLap);
            chance = teamMate && _holdingTeams.Contains(car.Entry.TeamName)
                ? 0
                : (int)Math.Round(100 * (1 - Math.Pow(1 - Math.Min(1, perSector), sectors)));
        }

        BattleCall call = teamMate || closing is null || chance is null or < 15
            ? BattleCall.Hold
            : otherAhead ? BattleCall.Attack : BattleCall.Defend;
        return new BattleProjection(
            position,
            other.Entry.DriverName ?? other.Entry.TeamName,
            otherAhead ? position - 1 : position + 1,
            otherAhead,
            teamMate,
            Math.Round(gap, 2),
            IntervalTrend(car, other),
            closing,
            lapsToRange is double laps2 && CompletedLaps + (int)Math.Ceiling(laps2) <= _lapCount
                ? CompletedLaps + (int)Math.Ceiling(laps2)
                : null,
            chance,
            Math.Min(_lapCount, CompletedLaps + BattleHorizonLaps),
            other.Tyre,
            other.TyreAge,
            call);
    }
}
