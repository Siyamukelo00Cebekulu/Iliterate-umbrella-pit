using System.Globalization;

namespace PaddockMaster.Core;

/// <summary>Whether something was good or bad news for the player's team, for colour.</summary>
public enum DebriefTone
{
    Plain,
    Good,
    Bad,
    Flag,
    Rain
}

/// <summary>A run on one set of tyres: <paramref name="FirstLap"/> is the first lap driven on it.</summary>
public sealed record Stint(TyreCompound Tyre, int FirstLap, int Laps);

public sealed record DebriefMoment(int Lap, string Text, DebriefTone Tone);

/// <summary>What one car was told to do and what it cost: laps by pace mode, fuel and stops.</summary>
public sealed record DebriefCar(
    CarReport Car,
    string ShortName,
    bool Own,
    int Points,
    double? BestLap,
    int LapsLed,
    IReadOnlyList<Stint> Stints,
    string Plan,
    DebriefTone PlanTone,
    int PushLaps,
    int SavingLaps,
    double? LowestFuelKg,
    double? FuelAtFlagKg)
{
    public int Stops => Car.Laps.Count(lap => lap.NewTyre is not null);

    /// <summary>Places gained from the grid; negative for places lost.</summary>
    public int PlacesGained => Car.Grid - Car.Position;
}

/// <summary>The verdict on one of the player's cars.</summary>
public sealed record OwnCarVerdict(DebriefCar Car, string Text, DebriefTone Tone);

/// <summary>Cars that made the same choice and how it turned out on average.</summary>
public sealed record StrategyGroup(string Label, double Value, IReadOnlyList<string> Drivers, DebriefTone Tone);

/// <summary>
/// The choice that split the field. After rain it is the lap each car took
/// wet tyres, valued in seconds lost to the best lap; otherwise the number of
/// stops, valued in places gained.
/// </summary>
public sealed record StrategyComparison(bool Rain, int FromLap, IReadOnlyList<StrategyGroup> Groups, string Lesson);

/// <summary>How the race went for a rival, and where it left them against each of the player's cars.</summary>
public sealed record RivalCard(DebriefCar Car, string Orders, string Result, IReadOnlyList<(string Text, DebriefTone Tone)> VersusYou);

public sealed record TeamHabit(string TeamName, string Text);

/// <summary>
/// The race summary's reading of a <see cref="RaceReport"/>: what happened,
/// why, and what to take to the next race. Every line comes from the laps
/// that were driven; it is worked out for display and never saved.
/// </summary>
public sealed record RaceDebrief(
    RaceReport Report,
    string Weather,
    string Headline,
    IReadOnlyList<string> Story,
    IReadOnlyList<DebriefMoment> Moments,
    IReadOnlyList<DebriefCar> Cars,
    IReadOnlyList<OwnCarVerdict> OwnCars,
    string NextRace,
    StrategyComparison Comparison,
    IReadOnlyList<RivalCard> Rivals,
    IReadOnlyList<DebriefMoment> PlacesTraded,
    IReadOnlyList<TeamHabit> Habits)
{
    /// <summary>The most moments the summary lists.</summary>
    public const int MaximumMoments = 9;

    public static RaceDebrief Build(RaceReport report, string playerTeamName)
    {
        ArgumentNullException.ThrowIfNull(report);
        return new Builder(report, playerTeamName).Build();
    }

    public static IReadOnlyList<Stint> StintsOf(CarReport car)
    {
        var stints = new List<Stint>();
        TyreCompound tyre = car.StartingTyre;
        int first = 1;
        for (int index = 0; index < car.Laps.Count; index++)
        {
            // A set fitted at the flag never turns a lap.
            if (car.Laps[index].NewTyre is TyreCompound next && index + 1 < car.Laps.Count)
            {
                stints.Add(new Stint(tyre, first, index + 2 - first));
                tyre = next;
                first = index + 2;
            }
        }

        if (car.Laps.Count >= first)
        {
            stints.Add(new Stint(tyre, first, car.Laps.Count + 1 - first));
        }

        return stints;
    }

    /// <summary>Surnames, with an initial (or the whole name) where two drivers share one.</summary>
    public static IReadOnlyDictionary<string, string> ShortNames(IEnumerable<string> drivers)
    {
        string[] names = drivers.Distinct(StringComparer.Ordinal).ToArray();
        static string Surname(string name) => name.Split(' ', StringSplitOptions.RemoveEmptyEntries).LastOrDefault() ?? name;
        static string Initialled(string name) => name.Contains(' ') ? $"{name[0]}. {Surname(name)}" : name;
        return names.ToDictionary(
            name => name,
            name => names.Count(other => Surname(other) == Surname(name)) == 1 ? Surname(name)
                : names.Count(other => Initialled(other) == Initialled(name)) == 1 ? Initialled(name)
                : name,
            StringComparer.Ordinal);
    }

    private sealed class Builder
    {
        private readonly RaceReport _report;
        private readonly string _team;
        private readonly IReadOnlyDictionary<string, string> _names;
        private readonly int? _rainLap;
        private readonly int? _bestRainLap;
        private readonly DebriefCar[] _cars;

        public Builder(RaceReport report, string team)
        {
            _report = report;
            _team = team;
            _names = ShortNames(report.Cars.Select(car => car.DriverName));
            // The first lap that called for wet tyres after a dry start.
            int rain = report.Conditions.ToList().FindIndex(lap => lap.NeedsWetTyres);
            _rainLap = rain > 0 && report.Cars.Any(car => RaceWeather.IsSlick(car.StartingTyre)) ? rain + 1 : null;
            _bestRainLap = BestRainLap();
            _cars = report.Cars.Select(Describe).ToArray();
        }

        private string Name(CarReport car) => _names[car.DriverName];

        private bool Own(CarReport car) => car.TeamName == _team;

        public RaceDebrief Build()
        {
            OwnCarVerdict[] own = _cars.Where(car => car.Own).Select(Verdict).ToArray();
            StrategyComparison comparison = Compare();
            return new RaceDebrief(
                _report,
                WeatherLine(),
                Headline(),
                Story(),
                Moments(),
                _cars,
                own,
                NextRace(own),
                comparison,
                _cars.Where(car => !car.Own && !car.Car.Retired).Take(3).Select(Card).ToArray(),
                PlacesTraded(),
                Habits());
        }

        // ---- Each car ----------------------------------------------------------

        private DebriefCar Describe(CarReport car)
        {
            (string plan, DebriefTone tone) = Plan(car);
            return new DebriefCar(
                car,
                Name(car),
                Own(car),
                SeasonEngine.GetPoints(car.Position),
                car.Laps.Count == 0 ? null : car.Laps.Min(lap => lap.LapTime),
                car.Laps.Count(lap => lap.Position == 1),
                StintsOf(car),
                plan,
                tone,
                car.Laps.Count(lap => lap.Pace == PaceMode.Push),
                car.Laps.Count(lap => lap.Pace is PaceMode.Conserve or PaceMode.FuelSave or PaceMode.TyreSave),
                car.Laps.Count == 0 ? null : car.Laps.Min(lap => lap.FuelKg),
                car.Laps.Count == 0 ? null : car.Laps[^1].FuelKg);
        }

        /// <summary>Laps (1-based) a car stopped at the end of.</summary>
        private static int[] StopLaps(CarReport car) => car.Laps
            .Select((lap, index) => (lap, Lap: index + 1))
            .Where(item => item.lap.NewTyre is not null)
            .Select(item => item.Lap)
            .ToArray();

        private bool Neutralised(int lap) => lap >= 1 && lap <= _report.Conditions.Count && _report.Conditions[lap - 1].Neutralised;

        /// <summary>The lap a car first swapped slicks for wet tyres around the rain, or null.</summary>
        private static int? WetTyreLap(CarReport car)
        {
            int index = car.Laps.ToList().FindIndex(lap =>
                RaceWeather.IsSlick(lap.Tyre) && lap.NewTyre is TyreCompound tyre && !RaceWeather.IsSlick(tyre));
            return index < 0 ? null : index + 1;
        }

        private (string Text, DebriefTone Tone) Plan(CarReport car)
        {
            if (car.Retired)
            {
                return ($"out L{car.RetiredLap}, {car.RetiredReason}", DebriefTone.Bad);
            }

            int[] stops = StopLaps(car);
            var parts = new List<string>();
            int cheap = stops.Count(Neutralised);
            if (cheap > 0)
            {
                parts.Add("cheap stop");
            }

            DebriefTone tone = DebriefTone.Plain;
            if (_rainLap is not null && _bestRainLap is int best && RaceWeather.IsSlick(car.StartingTyre))
            {
                int? change = WetTyreLap(car);
                int late = (change ?? 0) - best;
                parts.Add(change is null ? "stayed on slicks"
                    : late == 0 ? "wets on time"
                    : late > 0 ? $"{Laps(late)} late" : $"{Laps(-late)} early");
                tone = change is null || Math.Abs(late) > 1 ? DebriefTone.Bad : late == 0 ? DebriefTone.Good : DebriefTone.Plain;
            }
            else
            {
                parts.Insert(0, stops.Length == 0 ? "no stop" : stops.Length == 1 ? "one stop" : $"{stops.Length} stops");
            }

            return (string.Join(", ", parts), tone);
        }

        // ---- Summary -----------------------------------------------------------

        private string WeatherLine()
        {
            IReadOnlyList<LapConditions> laps = _report.Conditions;
            int first = laps.ToList().FindIndex(lap => lap.NeedsWetTyres);
            if (first < 0)
            {
                return "DRY";
            }

            int last = laps.ToList().FindLastIndex(lap => lap.NeedsWetTyres);
            return (first, last) switch
            {
                (0, var end) when end == laps.Count - 1 => "WET THROUGHOUT",
                (0, _) => $"WET UNTIL L{last + 1}",
                (_, var end) when end == laps.Count - 1 => $"DRY, WET TRACK FROM L{first + 1}",
                _ => $"DRY, WET TRACK L{first + 1}-{last + 1}"
            };
        }

        private string Headline()
        {
            CarReport winner = _report.Cars[0];
            string text = $"{Name(winner)} wins from {(winner.Grid == 1 ? "pole" : $"P{winner.Grid}")}.";
            CarReport? other = _report.Cars
                .Where(car => Own(car) && car != winner)
                .MaxBy(car => car.Retired ? 100 : Math.Abs(car.Grid - car.Position));
            return other is null ? text : $"{text} {Journey(other)}";
        }

        private string Journey(CarReport car) =>
            car.Retired ? $"{Name(car)} is out on lap {car.RetiredLap}: {car.RetiredReason}."
            : car.Position < car.Grid ? $"{Name(car)} climbs from P{car.Grid} to P{car.Position}."
            : car.Position > car.Grid ? $"{Name(car)} falls from P{car.Grid} to P{car.Position}."
            : $"{Name(car)} holds P{car.Position}.";

        private IReadOnlyList<string> Story()
        {
            var story = new List<string>();
            var leads = _cars.Where(car => car.LapsLed > 0).OrderByDescending(car => car.LapsLed).ToArray();
            if (leads.Length > 0)
            {
                story.Add(leads.Length == 1
                    ? $"{leads[0].ShortName} led every lap."
                    : $"{Count(leads.Length, "driver")} led. {leads[0].ShortName} had the most laps in front, {leads[0].LapsLed} of {_report.LapCount}" +
                      $", then {leads[1].ShortName} with {leads[1].LapsLed}.");
            }

            int[] neutral = Enumerable.Range(1, _report.Conditions.Count).Where(Neutralised).ToArray();
            int cheap = _report.Cars.Count(car => StopLaps(car).Any(Neutralised));
            if (neutral.Length > 0)
            {
                story.Add($"The race was neutralised for {Laps(neutral.Length)}, and {Count(cheap, "car")} used it for a cheap stop.");
            }

            if (_rainLap is int rain)
            {
                int never = _report.Cars.Count(car => !car.Retired && WetTyreLap(car) is null && RaceWeather.IsSlick(car.StartingTyre));
                story.Add($"The track called for wet tyres from lap {rain}." +
                    (_bestRainLap is int best ? $" Changing at the end of lap {best} worked out best." : string.Empty) +
                    (never > 0 ? $" {Count(never, "car")} never changed." : string.Empty));
            }

            foreach (DebriefCar car in _cars.Where(car => car.Own))
            {
                string orders = car.PushLaps + car.SavingLaps == 0
                    ? "ran at standard pace throughout"
                    : "was told to " + string.Join(" and ", new[]
                    {
                        car.PushLaps > 0 ? $"push for {Laps(car.PushLaps)}" : null,
                        car.SavingLaps > 0 ? $"save for {Laps(car.SavingLaps)}" : null
                    }.OfType<string>());
                string fuel = car.LowestFuelKg is double low
                    ? string.Create(CultureInfo.InvariantCulture, $" and never had less than {low:0} kg of fuel")
                    : string.Empty;
                story.Add($"{car.ShortName} {orders}{fuel}.");
            }

            return story;
        }

        private IReadOnlyList<DebriefMoment> Moments()
        {
            var found = new List<(int Priority, DebriefMoment Moment)>();
            void Add(int priority, int lap, string text, DebriefTone tone = DebriefTone.Plain) =>
                found.Add((priority, new DebriefMoment(lap, text, tone)));

            // Who led, whenever it changed.
            CarReport? leader = _report.Cars.FirstOrDefault(car => car.Grid == 1);
            for (int lap = 1; lap <= _report.LapCount; lap++)
            {
                CarReport? now = _report.Cars.FirstOrDefault(car => lap <= car.Laps.Count && car.Laps[lap - 1].Position == 1);
                if (now is null || now == leader)
                {
                    continue;
                }

                bool pitted = leader is not null && lap <= leader.Laps.Count && leader.Laps[lap - 1].NewTyre is not null;
                string how = pitted ? $" as {Name(leader!)} pits" : string.Empty;
                Add(
                    Own(now) || (leader is not null && Own(leader)) ? 2 : 4,
                    lap,
                    $"{Name(now)} takes the lead{how}",
                    Own(now) ? DebriefTone.Good : leader is not null && Own(leader) ? DebriefTone.Bad : DebriefTone.Plain);
                leader = now;
            }

            foreach (RaceNote note in _report.Notes)
            {
                // Only the start of a safety car: green flags and yellows come and go.
                if (note.Kind == RaceNoteKind.Flag &&
                    (note.Text.StartsWith("Safety car:", StringComparison.Ordinal) ||
                     note.Text.StartsWith("Virtual safety car:", StringComparison.Ordinal)))
                {
                    Add(1, note.Lap, note.Text.TrimEnd('.'), DebriefTone.Flag);
                }
                else if (note.Kind == RaceNoteKind.PitProblem && note.TeamName == _team)
                {
                    Add(1, note.Lap, $"{(note.DriverName is null ? _team : _names[note.DriverName])}: {note.Text}", DebriefTone.Bad);
                }
            }

            for (int index = 0; index < _report.Conditions.Count; index++)
            {
                bool wet = _report.Conditions[index].NeedsWetTyres;
                bool before = index == 0 ? !RaceWeather.IsSlick(_report.Cars[0].StartingTyre) : _report.Conditions[index - 1].NeedsWetTyres;
                if (wet != before)
                {
                    Add(1, index + 1, wet ? "The track is wet enough for wet tyres" : "The track is dry enough for slicks", DebriefTone.Rain);
                }
            }

            foreach (CarReport car in _report.Cars)
            {
                if (car.Retired)
                {
                    Add(Own(car) ? 0 : 5, car.RetiredLap!.Value, $"{Name(car)} out: {car.RetiredReason}", Own(car) ? DebriefTone.Bad : DebriefTone.Plain);
                }

                if (!Own(car))
                {
                    continue;
                }

                foreach (int lap in StopLaps(car))
                {
                    int from = lap > 1 ? car.Laps[lap - 2].Position : car.Grid;
                    int to = car.Laps[lap - 1].Position;
                    Add(1, lap, $"{Name(car)} boxes for {TyreName(car.Laps[lap - 1].NewTyre!.Value)}, {(from == to ? $"holds P{to}" : $"P{from} to P{to}")}",
                        to > from + 5 ? DebriefTone.Bad : DebriefTone.Plain);
                }
            }

            CarReport winner = _report.Cars[0];
            CarReport? second = _report.Cars.Skip(1).FirstOrDefault(car => !car.Retired);
            Add(0, _report.LapCount, second is null
                    ? $"{Name(winner)} wins"
                    : string.Create(CultureInfo.InvariantCulture, $"{Name(winner)} wins by {second.TotalTime - winner.TotalTime:0.0}s from {Name(second)}"),
                Own(winner) ? DebriefTone.Good : DebriefTone.Plain);
            return found
                .Select((item, order) => (item.Priority, item.Moment, order))
                .OrderBy(item => item.Priority)
                .ThenBy(item => item.order)
                .Take(MaximumMoments)
                .OrderBy(item => item.Moment.Lap)
                .ThenBy(item => item.order)
                .Select(item => item.Moment)
                .ToArray();
        }

        // ---- Your cars ---------------------------------------------------------

        private OwnCarVerdict Verdict(DebriefCar car)
        {
            CarReport report = car.Car;
            if (report.Retired)
            {
                return new OwnCarVerdict(car, $"Out on lap {report.RetiredLap}: {report.RetiredReason}.", DebriefTone.Bad);
            }

            if (_bestRainLap is int best && RaceWeather.IsSlick(report.StartingTyre))
            {
                int? change = WetTyreLap(report);
                if (change is null)
                {
                    return new OwnCarVerdict(car, "Never took wet tyres on a wet track.", DebriefTone.Bad);
                }

                if (change != best)
                {
                    int off = Math.Abs(change.Value - best);
                    return new OwnCarVerdict(
                        car,
                        $"Wet tyres on lap {change}, {Laps(off)} {(change > best ? "after" : "before")} the best lap for it.",
                        off > 1 ? DebriefTone.Bad : DebriefTone.Plain);
                }

                return new OwnCarVerdict(car, $"Took wet tyres on lap {change}, the best lap for it.", DebriefTone.Good);
            }

            int worn = report.Laps.ToList().FindIndex(lap => lap.WearPercent > 100);
            if (worn >= 0)
            {
                return new OwnCarVerdict(car, $"The {TyreName(report.Laps[worn].Tyre)} were past their life from lap {worn + 1}.", DebriefTone.Bad);
            }

            if (car.LowestFuelKg < 5)
            {
                return new OwnCarVerdict(car, string.Create(CultureInfo.InvariantCulture, $"Ran down to {car.LowestFuelKg:0.0} kg of fuel."), DebriefTone.Bad);
            }

            double typical = _cars.Where(other => !other.Car.Retired).Average(other => other.Stops);
            return car.Stops > typical + 0.75
                ? new OwnCarVerdict(car, "Stopped more often than most of the field.", DebriefTone.Bad)
                : new OwnCarVerdict(car, "Tyres and fuel were kept in range all race.", DebriefTone.Good);
        }

        private string NextRace(IReadOnlyList<OwnCarVerdict> own)
        {
            DebriefCar[] cars = own.Select(item => item.Car).ToArray();
            if (_bestRainLap is int best)
            {
                int?[] changes = cars
                    .Where(car => !car.Car.Retired && RaceWeather.IsSlick(car.Car.StartingTyre))
                    .Select(car => WetTyreLap(car.Car))
                    .ToArray();
                if (changes.Any(lap => lap is null || lap > best))
                {
                    return "Watch the forecast and box for wet tyres as the track turns: every lap late on slicks is slow.";
                }

                if (changes.Any(lap => lap < best))
                {
                    return "Hold on a little longer before taking wet tyres: they are slow and wear fast on a dry track.";
                }
            }

            if (cars.Any(car => car.Car.Laps.Any(lap => lap.WearPercent > 100)))
            {
                return "Box before the wear reading passes 100%: past it, a tyre loses more time every lap.";
            }

            if (cars.Any(car => car.LowestFuelKg < 5))
            {
                return "Switch to a lean mix or fuel save earlier: a car with an empty tank retires.";
            }

            if (cars.Any(car => car.Car.RetiredReason == "mechanical failure"))
            {
                return "Check part wear in Car & parts before the race: worn parts are what break.";
            }

            if (cars.Length > 0 && cars.All(car => car.PushLaps == 0))
            {
                return "Neither car pushed. With tyres and fuel to spare near the end, use pace push.";
            }

            return "Keep the plan, and look for a cheap stop if the race is neutralised.";
        }

        // ---- Rivals ------------------------------------------------------------

        /// <summary>
        /// Average time each wet-tyre lap lost, measured from just before the
        /// first car changed to the flag. Gaps are to the leader, so only the
        /// differences between cars mean anything.
        /// </summary>
        private (int From, (int? Lap, double Loss, CarReport[] Cars)[] Groups) RainGroups()
        {
            CarReport[] cars = _report.Cars.Where(car => !car.Retired && RaceWeather.IsSlick(car.StartingTyre)).ToArray();
            int? first = cars.Select(WetTyreLap).Min();
            if (_rainLap is null || first is null)
            {
                return (0, Array.Empty<(int?, double, CarReport[])>());
            }

            int from = Math.Max(1, first.Value - 1);
            var groups = cars
                .GroupBy(WetTyreLap)
                .Select(group => (Lap: group.Key, Loss: group.Average(car => car.Laps[^1].Gap - car.Laps[from - 1].Gap), Cars: group.ToArray()))
                .OrderBy(group => group.Lap ?? int.MaxValue)
                .ToArray();
            double least = groups.Min(group => group.Loss);
            return (from, groups.Select(group => (group.Lap, group.Loss - least, group.Cars)).ToArray());
        }

        private int? BestRainLap()
        {
            var changed = RainGroups().Groups.Where(group => group.Lap is not null).ToArray();
            return changed.Length == 0 ? null : changed.MinBy(group => group.Loss).Lap;
        }

        private StrategyComparison Compare()
        {
            (int from, var rain) = RainGroups();
            if (rain.Length > 0)
            {
                StrategyGroup[] groups = rain.Select(group => new StrategyGroup(
                    group.Lap is int lap ? $"L{lap}" : "never",
                    Math.Round(group.Loss, 1),
                    group.Cars.Select(Name).ToArray(),
                    group.Loss < 3 ? DebriefTone.Good : group.Loss < 10 ? DebriefTone.Plain : DebriefTone.Bad)).ToArray();
                return new StrategyComparison(true, from, groups, $"The cars that changed on L{_bestRainLap} came out best.");
            }

            StrategyGroup[] stops = _cars
                .Where(car => !car.Car.Retired)
                .GroupBy(car => car.Stops)
                .OrderBy(group => group.Key)
                .Select(group =>
                {
                    double gained = Math.Round(group.Average(car => car.PlacesGained), 1);
                    return new StrategyGroup(
                        group.Key == 0 ? "no stop" : Count(group.Key, "stop"),
                        gained,
                        group.Select(car => car.ShortName).ToArray(),
                        gained > 0.5 ? DebriefTone.Good : gained < -0.5 ? DebriefTone.Bad : DebriefTone.Plain);
                })
                .ToArray();
            string lesson = stops.Length == 1
                ? $"Every car that finished made {(stops[0].Label == "no stop" ? "no stops" : stops[0].Label)}."
                : $"{stops.MaxBy(group => group.Value)!.Label} gained the most places on average.";
            return new StrategyComparison(false, 0, stops, char.ToUpperInvariant(lesson[0]) + lesson[1..]);
        }

        private RivalCard Card(DebriefCar car)
        {
            string orders = car.PushLaps + car.SavingLaps == 0
                ? "standard pace all race"
                : string.Join(", ", new[]
                {
                    car.PushLaps > 0 ? $"pushed {Laps(car.PushLaps)}" : null,
                    car.SavingLaps > 0 ? $"saved {Laps(car.SavingLaps)}" : null
                }.OfType<string>());
            string result = car.PlacesGained == 0
                ? $"held P{car.Car.Position}"
                : $"P{car.Car.Grid} to P{car.Car.Position}";
            return new RivalCard(car, orders, result, _cars
                .Where(own => own.Own)
                .Select(own =>
                {
                    if (own.Car.Retired)
                    {
                        return ($"{own.ShortName} retired", DebriefTone.Plain);
                    }

                    double gap = own.Car.TotalTime - car.Car.TotalTime;
                    return (string.Create(
                            CultureInfo.InvariantCulture,
                            $"{Math.Abs(gap):0.0}s {(gap > 0 ? "ahead of" : "behind")} {own.ShortName}"),
                        gap > 0 ? DebriefTone.Bad : DebriefTone.Good);
                })
                .ToArray());
        }

        /// <summary>
        /// Rivals who swapped places with a player's car between the grid and
        /// the flag, on the lap it happened for good and what happened that lap.
        /// </summary>
        private IReadOnlyList<DebriefMoment> PlacesTraded()
        {
            const int PerCar = 4;
            var traded = new List<DebriefMoment>();
            foreach (CarReport own in _report.Cars.Where(car => Own(car) && !car.Retired))
            {
                foreach (CarReport rival in _report.Cars
                    .Where(car => !Own(car) && !car.Retired && car.Grid < own.Grid != car.Position < own.Position)
                    .OrderBy(car => car.Position)
                    .Take(PerCar))
                {
                    bool lost = rival.Position < own.Position;
                    int lap = _report.LapCount;
                    while (lap > 1 && rival.Laps[lap - 2].Position < own.Laps[lap - 2].Position == lost)
                    {
                        lap--;
                    }

                    CarReport behind = lost ? own : rival;
                    string how = behind.Laps[lap - 1].NewTyre is not null ? $" as {Name(behind)} pitted" : " on track";
                    traded.Add(new DebriefMoment(
                        lap,
                        lost ? $"{Name(rival)} got ahead of {Name(own)} for good{how}" : $"{Name(own)} got ahead of {Name(rival)} for good{how}",
                        lost ? DebriefTone.Bad : DebriefTone.Good));
                }
            }

            return traded.OrderBy(item => item.Lap).ToArray();
        }

        private IReadOnlyList<TeamHabit> Habits() => _cars
            .Where(car => !car.Own)
            .GroupBy(car => car.Car.TeamName, StringComparer.Ordinal)
            .Take(4)
            .Select(team =>
            {
                DebriefCar[] cars = team.ToArray();
                var habits = new List<string>();
                int cheap = cars.Count(car => StopLaps(car.Car).Any(Neutralised));
                if (cheap > 0)
                {
                    habits.Add($"{(cheap == cars.Length && cheap > 1 ? "both cars" : "one car")} stopped while the race was neutralised");
                }

                int push = cars.Sum(car => car.PushLaps);
                int save = cars.Sum(car => car.SavingLaps);
                habits.Add(push > 0 ? $"pushed for {Laps(push)}{(cars.Length > 1 ? " between them" : string.Empty)}" : "never pushed");
                if (save > 0)
                {
                    habits.Add($"saved tyres or fuel for {Laps(save)}");
                }

                int fights = cars.Sum(car => car.Car.Orders.Count(order => order.Kind == CarOrderKind.Stance && order.Value == nameof(BattleStance.Attack)));
                if (fights > 0)
                {
                    habits.Add($"called {Count(fights, "attack")}");
                }

                string text = string.Join(", ", habits);
                return new TeamHabit(team.Key, char.ToUpperInvariant(text[0]) + text[1..] + ".");
            })
            .ToArray();

        // ---- Words -------------------------------------------------------------

        private static string Laps(int count) => Count(count, "lap");

        private static string Count(int count, string noun) => count == 1 ? $"1 {noun}" : $"{count} {noun}s";

        private static string TyreName(TyreCompound tyre) => tyre switch
        {
            TyreCompound.Soft => "softs",
            TyreCompound.Medium => "mediums",
            TyreCompound.Hard => "hards",
            TyreCompound.Intermediate => "inters",
            _ => "full wets"
        };
    }
}
