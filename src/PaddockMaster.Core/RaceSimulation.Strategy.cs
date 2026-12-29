namespace PaddockMaster.Core;

/// <summary>
/// Race plans: turning them into orders on the grid, deciding at the time
/// whether a planned stop still makes sense, and estimating how a plan goes.
/// </summary>
public sealed partial class RaceSimulation
{
    /// <summary>Rain is taken as real for a planned stop from this forecast up.</summary>
    private const int RainStopPercent = 50;

    /// <summary>Laps an estimated shower lasts, and how hard it rains, when the forecast names none.</summary>
    private const double TypicalRain = 0.5;

    /// <summary>The most seconds an AI strategist gets a plan wrong by, for each rating point short of 100.</summary>
    private const double MisjudgedPerRatingPoint = 0.1;

    /// <summary>The fuel a plan likes to have left at the end of a stint, and what each kilogram short of it counts against the stop lap.</summary>
    private const double FuelReserveKg = 8;
    private const double TightFuelSecondsPerKg = 1;

    /// <summary>How far past its life a set may go, as a share of it, before an AI car gives up its plan.</summary>
    private const double PlanWearLimit = 1.25;

    /// <summary>
    /// Queues a car's plan as orders. They are in the command history like any
    /// other, so a replay of the history must not queue them again.
    /// </summary>
    public void QueueStrategy(string teamName, string driverName, CarStrategy plan)
    {
        if (plan.OpeningPace != PaceMode.Neutral)
        {
            QueueCommand(new SetPaceModeCommand(plan.OpeningPace, teamName, driverName), 1);
            if (_lapCount > StrategyRules.OpeningLaps)
            {
                QueueCommand(new SetPaceModeCommand(PaceMode.Neutral, teamName, driverName), FirstTickOf(StrategyRules.OpeningLaps + 1));
            }
        }

        QueueCommand(new PitCommand(null, teamName, driverName, StopPlan.IfRain), FirstTickOf(plan.RainStopLap));
        if (plan.StopLap is int stop)
        {
            QueueCommand(new PitCommand(plan.NextTyre, teamName, driverName, StopPlan.Planned), FirstTickOf(stop));
        }
    }

    private static int FirstTickOf(int lap) => (lap - 1) * SectorsPerLap + 1;

    /// <summary>Serves a planned stop at the end of this lap, or drops it when the race has moved on.</summary>
    private void ApplyPlannedStop(RuntimeEntry car, PitCommand pit)
    {
        int lap = CompletedLaps + 1;
        bool forRain = pit.Plan == StopPlan.IfRain;
        bool rainNear = RainNear(lap);
        string? off = car.PitRequested ? "the car is already boxing this lap"
            : forRain && !RaceWeather.IsSlick(car.Tyre) ? "the car is already on rain tyres"
            : forRain && !rainNear ? "there is no rain"
            : !forRain && car.PitStops > 0 ? "the car has already stopped"
            : !forRain && rainNear ? "the track is not dry enough for slicks"
            : null;
        TyreCompound? tyre = forRain ? RainTyre(car) : pit.Tyre;
        if (off is null)
        {
            car.PitRequested = true;
            car.PitRequestedTyre = tyre;
        }

        _events.Add(new PlannedStopEvent(car.Entry.TeamName, car.Entry.DriverName, lap, tyre ?? car.Tyre, forRain, off));
    }

    /// <summary>Whether the track is wet, or rain is there or due by the lap after this one.</summary>
    private bool RainNear(int lap) => _settings.Weather &&
        (RaceWeather.IsRaining(_rain) || _wetness >= RaceWeather.DampThreshold ||
            Enumerable.Range(lap, 2).Any(next => next <= _lapCount &&
                _weather.ForecastPercent(next, CompletedLaps, _circuit.RainChance) >= RainStopPercent));

    // ---- The rivals' plans -----------------------------------------------------

    /// <summary>
    /// Every AI car picks from the same four ready plans the player is offered,
    /// timed for that car. Its strategist misjudges each plan by a few seconds,
    /// a weaker one by more, so rivals split where the plans are close. The
    /// dice are their own, so nothing else in the race moves.
    /// </summary>
    private void PlanRivals()
    {
        if (!_settings.RivalPlans || !_settings.AiStrategy || _lapCount < StrategyRules.ShortestRace || _wetness >= RaceWeather.DampThreshold)
        {
            return;
        }

        RaceRainOutlook rain = RainOutlook();
        var dice = new SeededRandom(unchecked(_seed * 31 + 40487));
        foreach (RuntimeEntry car in _runtime.Where(car => !_settings.IsPlayerTeam(car.Entry.TeamName)))
        {
            double misjudged = Math.Max(0, 100 - car.Entry.StrategyRating) * MisjudgedPerRatingPoint;
            car.Plan = new StrategyEstimator(this, car, rain).Ranked()
                .Select(item => (item.Plan, Seems: item.OnBalance + dice.NextInt(0, 1001) / 1000d * misjudged))
                .MinBy(item => item.Seems).Plan;
            car.Tyre = car.Plan.StartTyre;
        }
    }

    /// <summary>The tyres an AI car's plan has it box for at the end of the lap it just finished, by the same rules as the player's.</summary>
    private TyreCompound? PlannedCall(RuntimeEntry car)
    {
        int lap = car.LapsCompleted;
        if (car.Plan is not CarStrategy plan || _lapCount - lap < 1 || (lap != plan.RainStopLap && lap != plan.StopLap))
        {
            return null;
        }

        bool rainNear = RainNear(lap);
        return lap == plan.RainStopLap && rainNear && RaceWeather.IsSlick(car.Tyre) ? RainTyre(car)
            : lap == plan.StopLap && !rainNear && car.PitStops == 0 ? plan.NextTyre
            : null;
    }

    /// <summary>
    /// Whether an AI car runs on to its planned stop, or to the flag when none is
    /// planned, instead of boxing as soon as its tyres look worn. A set far
    /// past its life ends the plan.
    /// </summary>
    private bool KeepsToPlan(RuntimeEntry car) =>
        car.Plan is CarStrategy plan && car.PitStops == 0 &&
        car.LapsCompleted < (plan.StopLap ?? _lapCount) &&
        car.TyreWear < TyreLife(car.Tyre) * PlanWearLimit;

    /// <summary>Intermediates or wets, whichever the coming laps suit better.</summary>
    private TyreCompound RainTyre(RuntimeEntry car)
    {
        int remaining = _lapCount - CompletedLaps;
        double[] wetness = ExpectedWetness(remaining);
        return new[] { TyreCompound.Intermediate, TyreCompound.Wet }
            .MinBy(tyre => Enumerable.Range(1, Math.Min(TyreCallLaps, remaining)).Sum(lap => TyreCost(tyre, lap - 1, wetness[lap])));
    }

    // ---- The board -------------------------------------------------------------

    /// <summary>
    /// The strategy screen's figures, for a race on the grid. The grid is dry:
    /// a shower builds up, so even rain from the first lap finds it dry.
    /// </summary>
    public StrategyBoard BuildStrategyBoard(string circuit, string teamName, IReadOnlyList<(string Driver, CarStrategy? Plan)> plans)
    {
        RuntimeEntry[] own = plans
            .Select(item => _runtime.First(car => car.Entry.TeamName == teamName && car.Entry.DriverName == item.Driver))
            .ToArray();
        RaceRainOutlook rain = RainOutlook();
        StrategyCar[] cars = own
            .Select((car, index) => new StrategyEstimator(this, car, rain).Describe(index + 1, plans[index].Plan))
            .ToArray();
        double stopDelta = own.Average(car => car.Entry.PitStopDelta);
        return new StrategyBoard(
            circuit,
            _lapCount,
            rain,
            cars,
            StrategyRules.Slicks.Append(TyreCompound.Intermediate).Select(tyre =>
            {
                double wear = own.Average(car => PaceWear(PaceMode.Neutral) * car.TyreWearFactor);
                return new StrategyTyre(
                    tyre,
                    CompoundPace(tyre),
                    Math.Round(TyreDegradation(tyre, 1) * wear, 2),
                    (int)Math.Round(TyreLife(tyre) / wear));
            }).ToArray(),
            Math.Round(PitLossSeconds + stopDelta, 1),
            Math.Round(VirtualSafetyCarPitLossSeconds + stopDelta, 1),
            Math.Round(SafetyCarPitLossSeconds + stopDelta, 1),
            StrategyRivals(own, rain));
    }

    private RaceRainOutlook RainOutlook()
    {
        int[] byLap = Enumerable.Range(1, _lapCount)
            .Select(lap => _settings.Weather ? _weather.ForecastPercent(lap, 0, _circuit.RainChance) : 0)
            .ToArray();
        int likely = Array.FindIndex(byLap, percent => percent >= RainStopPercent);
        // The first and last laps have one neighbour, so noise alone could make them the peak.
        double[] smooth = _lapCount < 3 ? Smooth(byLap) : Smooth(byLap)[1..^1];
        int peak = likely >= 0 ? Array.IndexOf(byLap, byLap.Max()) : Array.IndexOf(smooth, smooth.Max()) + (_lapCount < 3 ? 0 : 1);
        int chance = (int)Math.Round(likely >= 0
            ? byLap.Where(percent => percent >= RainStopPercent).Average()
            : smooth.Max());
        int start = likely >= 0 ? likely + 1 : TypicalShower(peak + 1).From;
        return new RaceRainOutlook(
            byLap,
            likely >= 0 ? likely + 1 : null,
            peak + 1,
            byLap[peak],
            chance,
            Math.Abs(chance - 50) switch
            {
                >= 30 => ForecastConfidence.High,
                >= 15 => ForecastConfidence.Medium,
                _ => ForecastConfidence.Low
            },
            CreateConditionsSnapshot().TrackTemperatureCelsius,
            RainStopLaps(start));
    }

    /// <summary>The shower to plan for when none is likely: a quarter of the race from the peak, all before the flag.</summary>
    private (int From, int To) TypicalShower(int peakLap)
    {
        int length = Math.Min(_lapCount, Math.Max(4, _lapCount / 4));
        int from = Math.Min(peakLap, _lapCount - length + 1);
        return (from, from + length - 1);
    }

    private int[] RainStopLaps(int start)
    {
        int first = Math.Clamp(start - 1, 1, Math.Max(1, _lapCount - 3));
        return Enumerable.Range(first, 3).Where(lap => lap < _lapCount).ToArray();
    }

    /// <summary>Each lap averaged with the laps beside it: one lap's forecast is a guess.</summary>
    private static double[] Smooth(int[] byLap) => byLap
        .Select((_, index) => byLap.Skip(Math.Max(0, index - 1)).Take(index == 0 ? 2 : 3).Average())
        .ToArray();

    /// <summary>Up to four rivals starting beside the player's cars, front to back.</summary>
    private StrategyRival[] StrategyRivals(RuntimeEntry[] own, RaceRainOutlook rain) => _runtime
        .Where(car => !own.Contains(car))
        .OrderBy(car => own.Min(mine => Math.Abs(mine.StartingPosition - car.StartingPosition)))
        .ThenBy(car => car.StartingPosition)
        .Take(4)
        .OrderBy(car => car.StartingPosition)
        .Select(car =>
        {
            RuntimeEntry nearest = own.MinBy(mine => Math.Abs(mine.StartingPosition - car.StartingPosition))!;
            CarStrategy guess = new StrategyEstimator(this, car, rain).Ranked()[0].Plan;
            return new StrategyRival(
                car.StartingPosition,
                car.Entry.DriverName ?? car.Entry.TeamName,
                car.Entry.TeamName,
                guess.StartTyre,
                guess.StopLap,
                guess.StopLap is null ? null : guess.NextTyre,
                car.Entry.StrategyRating >= 75 ? 1 : car.Entry.StrategyRating >= 45 ? 2 : 3,
                Math.Round(DryLap(nearest) - DryLap(car), 1));
        })
        .ToArray();

    private double DryLap(RuntimeEntry car) =>
        CalculateExpectedLapTime(car, TyreCompound.Medium, 0, 100, PaceMode.Neutral, FuelMix.Standard, wetness: 0);

    // ---- Estimates -------------------------------------------------------------

    /// <summary>
    /// Times plans for one car, in the dry and in the forecast rain, by the
    /// race's own lap model without its dice, traffic or safety cars. A stint
    /// is worked out once for each lap it can start on.
    /// </summary>
    private sealed class StrategyEstimator
    {
        private readonly record struct Stint(double[] Time, double[] Wear, double[] Fuel);

        private sealed record Weather(double[] Wetness, bool[] Rain);

        private sealed record Run(double Total, IReadOnlyList<RacePlanStint> Stints, double Life, double Fuel, int? WornFrom);

        private readonly RaceSimulation _race;
        private readonly RuntimeEntry _car;
        private readonly RaceRainOutlook _outlook;
        private readonly int _laps;
        private readonly Weather _dry;
        private readonly Weather _rain;
        private readonly bool _alwaysDry;
        private readonly Dictionary<(TyreCompound, int, PaceMode, bool), Stint> _stints = new();
        private readonly Dictionary<(TyreCompound, int, bool), (double Time, int Change, TyreCompound Tyre)> _tails = new();

        public StrategyEstimator(RaceSimulation race, RuntimeEntry car, RaceRainOutlook outlook)
        {
            _race = race;
            _car = car;
            _outlook = outlook;
            _laps = race._lapCount;
            _dry = Forecast(new double[_laps + 1]);
            _rain = Forecast(ExpectedRain());
            _alwaysDry = _dry.Wetness.All(wetness => wetness == 0);
        }

        private double Stop => PitLossSeconds + _car.Entry.PitStopDelta;

        /// <summary>The ready plans, best first, with the seconds each gives away on balance.</summary>
        public IReadOnlyList<(CarStrategy Plan, double OnBalance)> Ranked()
        {
            (CarStrategy Plan, double Time)[] plans = Ready()
                .Select(plan => (plan, (_outlook.Chance * Drive(plan, rain: true).Total + (100 - _outlook.Chance) * Drive(plan, rain: false).Total) / 100))
                .ToArray();
            double best = plans.Min(item => item.Time);
            return plans.Select(item => (item.Plan, item.Time - best)).ToArray();
        }

        public StrategyCar Describe(int number, CarStrategy? chosen)
        {
            CarStrategy[] ready = Ready();
            (Run Dry, Run Rain)[] runs = ready.Select(plan => (Drive(plan, rain: false), Drive(plan, rain: true))).ToArray();
            double dry = runs.Min(run => run.Dry.Total);
            double rain = runs.Min(run => run.Rain.Total);
            double Weigh(Run dryRun, Run rainRun) =>
                (_outlook.Chance * (rainRun.Total - rain) + (100 - _outlook.Chance) * (dryRun.Total - dry)) / 100;
            double balance = runs.Min(run => Weigh(run.Dry, run.Rain));
            StrategyEstimate Estimate(CarStrategy plan)
            {
                Run inDry = Drive(plan, rain: false);
                Run inRain = Drive(plan, rain: true);
                return new StrategyEstimate(
                    Math.Round(inDry.Total - dry, 1),
                    Math.Round(inRain.Total - rain, 1),
                    Math.Round(Weigh(inDry, inRain) - balance, 1),
                    (int)Math.Round(inDry.Life * 100),
                    inDry.WornFrom,
                    Math.Round(inDry.Fuel, 1),
                    inDry.Stints,
                    inRain.Stints,
                    ExtraStop(inDry))
                {
                    RainFuelLeftKg = Math.Round(inRain.Fuel, 1)
                };
            }

            CarStrategy plan = chosen ?? ready[0];
            return new StrategyCar(
                number,
                _car.Entry.DriverName!,
                _car.StartingPosition,
                plan,
                chosen is not null,
                Estimate(plan),
                ready.Select(item => new ReadyPlan(item, Estimate(item))).ToArray(),
                StrategyRules.Slicks.ToDictionary(tyre => tyre, tyre => BestStop(plan.StartTyre, tyre, plan.OpeningPace)));
        }

        /// <summary>
        /// The best plan on balance, then the best in the dry, in the rain, with
        /// the other number of stops and from each other start tyre, until there
        /// are four different ones.
        /// </summary>
        private CarStrategy[] Ready()
        {
            var plans = StrategyRules.Slicks
                .SelectMany(start => StrategyRules.Slicks
                    .Select(next => (Start: start, Next: next, Stop: (int?)BestStop(start, next, PaceMode.Neutral)))
                    .Append((Start: start, Next: start == TyreCompound.Hard ? TyreCompound.Medium : TyreCompound.Hard, Stop: null)))
                .Select(item => _outlook.StopLaps
                    .Select(lap => new CarStrategy(item.Start, item.Stop, item.Next, PaceMode.Neutral, lap))
                    .MinBy(plan => Drive(plan, rain: true).Total)!)
                .Select(plan => (Plan: plan, Dry: Drive(plan, rain: false), Rain: Drive(plan, rain: true)))
                .ToArray();
            // A plan that runs dry is no plan, unless every one does.
            var fuelled = plans.Where(item => item.Dry.Fuel >= 0).ToArray();
            plans = fuelled.Length >= 4 ? fuelled : plans;
            var ordered = plans
                .OrderBy(item => _outlook.Chance * item.Rain.Total + (100 - _outlook.Chance) * item.Dry.Total)
                .Select(item => item.Plan)
                .ToArray();
            CarStrategy pick = ordered[0];
            var chosen = new List<CarStrategy> { pick };
            void Add(CarStrategy? plan)
            {
                if (plan is not null && chosen.Count < 4 && !chosen.Contains(plan))
                {
                    chosen.Add(plan);
                }
            }

            Add(plans.MinBy(item => item.Dry.Total).Plan);
            // Plans that box for rain on the same lap finish level in it: then the dry decides.
            Add(plans.OrderBy(item => Math.Round(item.Rain.Total, 1)).ThenBy(item => item.Dry.Total).First().Plan);
            Add(ordered.FirstOrDefault(plan => plan.StopLap is null != pick.StopLap is null));
            foreach (TyreCompound start in StrategyRules.Slicks)
            {
                if (chosen.All(plan => plan.StartTyre != start))
                {
                    Add(ordered.FirstOrDefault(plan => plan.StartTyre == start));
                }
            }

            foreach (CarStrategy plan in ordered)
            {
                Add(plan);
            }

            return chosen.Take(1).Concat(ordered.Where(plan => plan != pick && chosen.Contains(plan))).ToArray();
        }

        /// <summary>
        /// The quickest lap to change from one slick to another in the dry, with a
        /// little fuel kept back in both stints for a fight, when there is a choice.
        /// </summary>
        private int BestStop(TyreCompound start, TyreCompound next, PaceMode opening)
        {
            Stint first = StintFrom(start, 1, opening, rain: false);
            return Enumerable.Range(StrategyRules.FirstStopLap, StrategyRules.LastStopLap(_laps) - StrategyRules.FirstStopLap + 1)
                .MinBy(lap =>
                {
                    Stint second = StintFrom(next, lap + 1, opening, rain: false);
                    return first.Time[lap] + second.Time[_laps - lap] + Tight(first.Fuel[lap]) + Tight(second.Fuel[_laps - lap]);
                });
        }

        private static double Tight(double fuel) => Math.Max(0, FuelReserveKg - fuel) * TightFuelSecondsPerKg;

        /// <summary>The race this plan gives, dropping a planned stop the race itself would drop.</summary>
        private Run Drive(CarStrategy plan, bool rain)
        {
            Weather weather = rain ? _rain : _dry;
            var stops = new List<(int Lap, TyreCompound Tyre)>();
            TyreCompound start = plan.StartTyre;
            int? box = rain && RainNear(weather, plan.RainStopLap) ? plan.RainStopLap : null;
            if (plan.StopLap is int stop && !(stop >= box) && Suits(weather, stop))
            {
                stops.Add((stop, plan.NextTyre));
            }

            if (box is int lap)
            {
                int from = stops.Count > 0 ? stops[^1].Lap + 1 : 1;
                TyreCompound tyre = new[] { TyreCompound.Intermediate, TyreCompound.Wet }
                    .MinBy(option => Tail(option, Math.Max(lap, from) + 1, rain).Time);
                stops.Add((Math.Max(lap, from), tyre));
            }

            // Past the plan the engineer calls the weather: one more change if it pays.
            if (rain)
            {
                int from = stops.Count > 0 ? stops[^1].Lap + 1 : 1;
                TyreCompound fitted = stops.Count > 0 ? stops[^1].Tyre : start;
                (_, int change, TyreCompound next) = Tail(fitted, from, rain, from == 1 ? plan.OpeningPace : PaceMode.Neutral);
                if (change > 0)
                {
                    stops.Add((change, next));
                }
            }

            return Total(start, stops, plan.OpeningPace, rain);
        }

        private Run Total(TyreCompound start, IReadOnlyList<(int Lap, TyreCompound Tyre)> stops, PaceMode opening, bool rain)
        {
            var stints = new List<RacePlanStint>();
            double total = 0;
            double life = 0;
            double fuel = 100;
            int? worn = null;
            TyreCompound tyre = start;
            int from = 1;
            foreach ((int to, TyreCompound? next) in stops
                .Select(item => (item.Lap, (TyreCompound?)item.Tyre))
                .Append((_laps, null)))
            {
                Stint stint = StintFrom(tyre, from, opening, rain);
                int laps = to - from + 1;
                stints.Add(new RacePlanStint(tyre, from, to));
                total += stint.Time[laps] + (next is null ? 0 : Stop);
                life = Math.Max(life, stint.Wear[laps] / TyreLife(tyre));
                fuel = Math.Min(fuel, stint.Fuel[laps]);
                int cliff = Array.FindIndex(stint.Wear, wear => wear > TyreLife(tyre));
                worn ??= cliff >= 0 && cliff < laps ? from + cliff : null;
                tyre = next ?? tyre;
                from = to + 1;
            }

            return new Run(total, stints, life, fuel, worn);
        }

        /// <summary>The best way to run from a lap to the flag, with at most one change; Change 0 is none.</summary>
        private (double Time, int Change, TyreCompound Tyre) Tail(TyreCompound tyre, int from, bool rain, PaceMode opening = PaceMode.Neutral)
        {
            if (from > _laps)
            {
                return (0, 0, tyre);
            }

            bool plain = opening == PaceMode.Neutral;
            if (plain && _tails.TryGetValue((tyre, from, rain), out var known))
            {
                return known;
            }

            Stint current = StintFrom(tyre, from, opening, rain);
            (double Time, int Change, TyreCompound Tyre) best = (current.Time[_laps - from + 1], 0, tyre);
            foreach (TyreCompound next in Enum.GetValues<TyreCompound>())
            {
                for (int lap = from + 1; lap < _laps; lap++)
                {
                    double time = current.Time[lap - from + 1] + Stop + StintFrom(next, lap + 1, opening, rain).Time[_laps - lap];
                    if (time < best.Time)
                    {
                        best = (time, lap, next);
                    }
                }
            }

            if (plain)
            {
                _tails[(tyre, from, rain)] = best;
            }

            return best;
        }

        /// <summary>One more dry stop after the plan's last, when it wins back more than a second.</summary>
        private (int, TyreCompound, double)? ExtraStop(Run dry)
        {
            RacePlanStint last = dry.Stints[^1];
            if (last.ToLap - last.FromLap < 2)
            {
                return null;
            }

            // The opening pace only touches a first stint; its change is timed at standard.
            (double time, int lap, TyreCompound tyre) = Tail(last.Tyre, last.FromLap, rain: false);
            double gain = StintFrom(last.Tyre, last.FromLap, PaceMode.Neutral, rain: false).Time[_laps - last.FromLap + 1] - time;
            return lap > 0 && gain > 1 ? (lap, tyre, Math.Round(gain, 1)) : null;
        }

        /// <summary>
        /// Running totals from a lap to the flag, or further, on a new set and a full
        /// tank; element n is after n laps. Laps on an empty tank are charged
        /// <see cref="DryLapSeconds"/> each, so no plan leans on them.
        /// </summary>
        private Stint StintFrom(TyreCompound tyre, int from, PaceMode opening, bool rain)
        {
            PaceMode early = from <= StrategyRules.OpeningLaps ? opening : PaceMode.Neutral;
            // On a dry track a stint runs the same from every lap, so one from lap 1 serves them all.
            from = !rain && early == PaceMode.Neutral && _alwaysDry ? 1 : from;
            if (_stints.TryGetValue((tyre, from, early, rain), out Stint known))
            {
                return known;
            }

            int laps = Math.Max(0, _laps - from + 1);
            var stint = new Stint(new double[laps + 1], new double[laps + 1], new double[laps + 1]);
            stint.Fuel[0] = 100;
            double[] wetness = (rain ? _rain : _dry).Wetness;
            for (int done = 0; done < laps; done++)
            {
                int lap = from + done;
                PaceMode pace = lap <= StrategyRules.OpeningLaps ? early : PaceMode.Neutral;
                stint.Time[done + 1] = stint.Time[done] + _race.CalculateExpectedLapTime(
                    _car, tyre, stint.Wear[done], Math.Max(0, stint.Fuel[done]), pace, FuelMix.Standard, wetness[lap]);
                stint.Wear[done + 1] = stint.Wear[done] + ExpectedLapWear(_car, tyre, wetness[lap], pace);
                stint.Fuel[done + 1] = stint.Fuel[done] - FuelPerLap(_car, pace, FuelMix.Standard);
                stint.Time[done + 1] += stint.Fuel[done + 1] < 0 ? DryLapSeconds : 0;
            }

            return _stints[(tyre, from, early, rain)] = stint;
        }

        /// <summary>Whether a planned stop for slicks would go ahead at the end of this lap.</summary>
        private static bool Suits(Weather weather, int lap) =>
            weather.Wetness[lap - 1] < RaceWeather.DampThreshold && !RainNear(weather, lap);

        private static bool RainNear(Weather weather, int lap) =>
            weather.Rain[lap] || (lap + 1 < weather.Rain.Length && weather.Rain[lap + 1]);

        /// <summary>How hard the forecast rain falls on each lap; a typical shower when none is likely.</summary>
        private double[] ExpectedRain()
        {
            var rain = new double[_laps + 1];
            int[] byLap = _outlook.ByLap.ToArray();
            if (_outlook.LikelyFrom is not int from)
            {
                (int first, int last) = _race.TypicalShower(_outlook.PeakLap);
                for (int lap = first; lap <= last; lap++)
                {
                    rain[lap] = TypicalRain;
                }

                return rain;
            }

            // The forecast reads 55% for the lightest rain and 100% for the heaviest.
            double[] smooth = Smooth(byLap);
            int to = Array.FindLastIndex(byLap, percent => percent >= RainStopPercent) + 1;
            for (int lap = from; lap <= to; lap++)
            {
                rain[lap] = Math.Clamp((smooth[lap - 1] - 55) / 45, 0.1, 1);
            }

            return rain;
        }

        private Weather Forecast(double[] rain)
        {
            var wetness = new double[_laps + 1];
            wetness[0] = _race._wetness;
            double wet = _race._wetness;
            for (int lap = 1; lap <= _laps; lap++)
            {
                double sum = 0;
                for (int sector = 0; sector < SectorsPerLap; sector++)
                {
                    wet = RaceWeather.NextWetness(wet, rain[lap], _race._circuit.Heat);
                    sum += wet;
                }

                wetness[lap] = sum / SectorsPerLap;
            }

            return new Weather(wetness, rain.Select(RaceWeather.IsRaining).ToArray());
        }
    }
}
