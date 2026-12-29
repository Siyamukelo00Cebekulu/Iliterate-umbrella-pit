using PaddockMaster.Core;

namespace PaddockMaster.Tests.RaceImpact;

/// <summary>
/// One way for the player's team to go racing. An experiment runs two of these
/// that differ in exactly one thing.
/// </summary>
/// <param name="Team">Changes the measured team before the event.</param>
/// <param name="Weekend">Changes the weekend (setup, knowledge) after any practice.</param>
/// <param name="Orders">Standing orders from the pit wall; null is a car that is only pitted sensibly.</param>
/// <param name="Plan">Each car's race plan, from what the strategy screen shows; null is the engineer's, which Enter locks in.</param>
/// <param name="Grid">Moves the player's cars on a grid that is otherwise the same.</param>
/// <param name="Rain">Rain for every lap in place of the event's own weather.</param>
internal sealed record Scenario(
    Func<Team, Team>? Team = null,
    Func<WeekendState, CircuitProfile, WeekendState>? Weekend = null,
    PitWallOrders? Orders = null,
    Func<IReadOnlyList<GridSlot>, string, IReadOnlyList<GridSlot>>? Grid = null,
    bool Practice = false,
    double? Rain = null,
    Func<StrategyCar, int, CarStrategy?>? Plan = null);

/// <summary>What the pit wall does with both cars. Orders are given once and, for stances, renewed.</summary>
/// <param name="LastLaps">The orders are for this many laps to the flag; null is the whole race.</param>
/// <param name="ExtraStop">A stop for these tyres with a quarter of the race left, on top of the plan.</param>
internal sealed record PitWallOrders(
    PaceMode? Pace = null,
    BatteryMode? Battery = null,
    FuelMix? Mix = null,
    BattleStance? Stance = null,
    TeamOrderKind? TeamOrder = null,
    int? LastLaps = null,
    bool Stops = true,
    TyreCompound? ExtraStop = null)
{
    public int FromLap(int laps) => LastLaps is int last ? Math.Max(1, laps - last + 1) : 1;
}

/// <summary>A race day to measure on: a real circuit, seed and field from a generated career.</summary>
internal sealed record RaceDay(Team Player, League League, IReadOnlyList<Team> Rivals, int Index, SeasonEvent Event);

/// <summary>What both of the player's cars did in one race.</summary>
/// <param name="Position">Average finishing position of the two cars.</param>
/// <param name="Points">Championship points of the two cars together.</param>
/// <param name="Pace">Seconds behind (or, negative, ahead of) the middle of the finishers; null when a car stopped.</param>
/// <param name="LeastFuel">The least fuel either car had left at the end of a lap, in kilograms; a stop fills the tank.</param>
/// <param name="Fingerprint">Every result of the race. Equal fingerprints mean the change touched nothing.</param>
internal sealed record Outcome(double Position, int Points, int Retired, double? Pace, int Stops, string Fingerprint, double LeastFuel = 0);

/// <summary>The paired difference between two scenarios. Positive is good for the team.</summary>
internal sealed record Effect(
    int Races,
    bool Identical,
    double Places,
    double PlacesError,
    double Points,
    double PointsError,
    double Seconds,
    double SecondsError,
    double RetirementsPercent)
{
    /// <summary>The finishing places gained are clear of chance (99%).</summary>
    public bool PlacesClear => Math.Abs(Places) > PlacesError;

    /// <summary>The race time gained is clear of chance (99%).</summary>
    public bool SecondsClear => Math.Abs(Seconds) > SecondsError;
}

/// <summary>
/// Measures what a change is worth on race day by racing it: the same days,
/// circuits, rivals and seeds with and without the change. It uses the game's
/// own steps (weekend, grid, race) and sends the player's cars the same
/// commands the pit wall does.
/// </summary>
internal static class ImpactLab
{
    private const string PlayerName = "Impact Racing";

    /// <summary>
    /// Where the measured team starts: midfield, so a change can win places as
    /// well as lose them. Staff at 60 give no pace bonus and no loss.
    /// </summary>
    public const int BaseRating = 75;
    public const int BaseDriverPace = 80;
    public const int BaseStaff = 60;

    /// <summary>
    /// Whole seasons of race days, so each circuit counts equally. Each season
    /// is another career with other rivals.
    /// </summary>
    public static IReadOnlyList<RaceDay> Days(int seasons, RaceLength length = RaceLength.Half) => Enumerable.Range(1, seasons).SelectMany(season =>
    {
        GameState state = StartCareer(season, length).State;
        Team player = Standard(state.PlayerTeam!);
        return state.Season!.Calendar.Select((raceDay, index) =>
            new RaceDay(player, state.League!, state.AiTeams!, index, raceDay)).ToArray();
    }).ToArray();

    public static GameSession StartCareer(int number, RaceLength length = RaceLength.Half)
    {
        var pools = new NamePools(
            Teams: Enumerable.Range(1, 40).Select(index => $"Rival Team {index}").ToArray(),
            Drivers: Enumerable.Range(1, 40).Select(index => $"Driver {index}").ToArray(),
            Staff: Enumerable.Range(1, 4).Select(index => $"Staff {index}").ToArray());
        GameSession session = GameSession.Create(number * 7919, pools);
        foreach (GameCommand command in new GameCommand[]
                 {
                     new CreateTeamCommand(PlayerName),
                     new AdvancePhaseCommand(GamePhase.Management),
                     new SetRaceLengthCommand(length),
                     new StartSeasonCommand()
                 })
        {
            CommandResult result = session.Execute(command);
            Assert.True(result.Succeeded, result.Error);
        }

        return session;
    }

    /// <summary>The team with nothing special about it: every measurement starts here.</summary>
    private static Team Standard(Team team) => team with
    {
        Car = new Car(CarAttributes.Uniform(BaseRating)),
        Drivers = team.Drivers.Select(driver => driver with { Pace = BaseDriverPace }).ToArray(),
        Staff = team.Staff.Select(member => member with { Rating = BaseStaff }).ToArray()
    };

    /// <summary>The two scenarios raced on every day, each from the grid it qualifies for.</summary>
    public static Effect Compare(IReadOnlyList<RaceDay> days, Scenario control, Scenario change) =>
        Compare(RaceAll(days, control), RaceAll(days, change));

    /// <summary>The same, for scenarios already raced on the same days.</summary>
    public static Effect Compare(IReadOnlyList<Outcome> control, IReadOnlyList<Outcome> change)
    {
        (Outcome Control, Outcome Change)[] pairs = control.Zip(change).ToArray();

        (double places, double placesError) = Mean(pairs.Select(pair => pair.Control.Position - pair.Change.Position));
        (double points, double pointsError) = Mean(pairs.Select(pair => (double)(pair.Change.Points - pair.Control.Points)));
        (double seconds, double secondsError) = Mean(pairs
            .Where(pair => pair.Control.Pace is not null && pair.Change.Pace is not null)
            .Select(pair => pair.Control.Pace!.Value - pair.Change.Pace!.Value));
        return new Effect(
            pairs.Length,
            pairs.All(pair => pair.Control.Fingerprint == pair.Change.Fingerprint),
            places,
            placesError,
            points,
            pointsError,
            seconds,
            secondsError,
            pairs.Average(pair => pair.Change.Retired - pair.Control.Retired) / 2 * 100);
    }

    public static IReadOnlyList<Outcome> RaceAll(IReadOnlyList<RaceDay> days, Scenario scenario) =>
        days.AsParallel().AsOrdered().Select(day => Race(day, scenario, Qualify(day, scenario))).ToArray();

    /// <summary>The average and the half-width of its 99% confidence interval.</summary>
    private static (double Mean, double Error) Mean(IEnumerable<double> samples)
    {
        double[] values = samples.ToArray();
        if (values.Length < 2)
        {
            return (double.NaN, double.PositiveInfinity);
        }

        double mean = values.Average();
        double variance = values.Sum(value => (value - mean) * (value - mean)) / (values.Length - 1);
        return (mean, 2.576 * Math.Sqrt(variance / values.Length));
    }

    // ---- One race day ------------------------------------------------------

    private static CircuitProfile Circuit(RaceDay day) => SeasonCalendar.Find(day.Event.Name).Character;

    private static Team TeamFor(RaceDay day, Scenario scenario) => scenario.Team?.Invoke(day.Player) ?? day.Player;

    private static IReadOnlyList<RaceEntry> Entries(RaceDay day, Team team, WeekendState weekend, Scenario scenario) =>
        SeasonEngine.BuildGrid(
            team,
            day.League,
            new SeededRandom(day.Event.Seed),
            null,
            day.Rivals,
            day.Index,
            weekend,
            Circuit(day),
            LooksWet(day, scenario));

    /// <summary>GameSession's own rule: rain on a quarter of the race.</summary>
    private static bool LooksWet(RaceDay day, Scenario scenario)
    {
        if (scenario.Rain is double scripted)
        {
            return scripted >= 0.2;
        }

        int ticks = day.Event.LapCount * RaceSimulation.SectorsPerLap;
        RaceWeather weather = RaceWeather.Generate(Circuit(day), day.Event.LapCount, day.Event.Seed);
        return Math.Round(Enumerable.Range(0, ticks).Count(tick => weather.RainAt(tick) >= 0.2) / (double)ticks, 2) >= 0.25;
    }

    private static TrackSession Session(RaceDay day, Team team, WeekendState weekend, Scenario scenario, SessionKind kind)
    {
        var session = new TrackSession(
            kind,
            Entries(day, team, weekend, scenario),
            Circuit(day),
            unchecked(day.Event.Seed * 31 + (kind == SessionKind.Practice ? 1 : 2)),
            team.Name,
            weekend,
            team.Drivers.Take(2)
                .Select((driver, index) => (driver.Name, Gain: WeekendRules.SetupGain(team, index + 1)))
                .ToDictionary(item => item.Name, item => item.Gain),
            autoPlayer: true);
        session.RunToEnd();
        return session;
    }

    private static WeekendState WeekendFor(RaceDay day, Team team, Scenario scenario)
    {
        WeekendState weekend = WeekendRules.For(day.Event, team);
        if (scenario.Practice)
        {
            weekend = Session(day, team, weekend, scenario, SessionKind.Practice).UpdateWeekend(weekend);
        }

        return scenario.Weekend?.Invoke(weekend, Circuit(day)) ?? weekend;
    }

    public static IReadOnlyList<GridSlot> Qualify(RaceDay day, Scenario scenario)
    {
        Team team = TeamFor(day, scenario);
        return Session(day, team, WeekendFor(day, team, scenario), scenario, SessionKind.Qualifying).Grid();
    }

    public static Outcome Race(RaceDay day, Scenario scenario, IReadOnlyList<GridSlot> grid)
    {
        Team team = TeamFor(day, scenario);
        RaceSettings settings = RaceSettings.Full(team.Name).At(day.Event.Length, day.Event.LapCount) with
        {
            RainByLap = scenario.Rain is double rain ? Enumerable.Repeat(rain, day.Event.LapCount).ToArray() : null
        };
        IReadOnlyList<RaceEntry> entries = Entries(day, team, WeekendFor(day, team, scenario), scenario);
        RaceSimulation OnTheGrid(IReadOnlyList<RaceEntry> field, bool rivalPlans)
        {
            var started = new RaceSimulation(field, day.Event.LapCount, day.Event.Seed, Circuit(day), settings with { RivalPlans = rivalPlans });
            started.SetGrid(scenario.Grid?.Invoke(grid, team.Name) ?? grid);
            started.Start();
            return started;
        }

        // The strategy screen's own figures, then the race with the plans it led to.
        PitWallOrders orders = scenario.Orders ?? new PitWallOrders();
        Dictionary<string, CarStrategy> plans = day.Event.LapCount < StrategyRules.ShortestRace ? new() : OnTheGrid(entries, rivalPlans: false)
            .BuildStrategyBoard(day.Event.Name, team.Name, team.Drivers.Take(2).Select(driver => (driver.Name, (CarStrategy?)null)).ToArray())
            .Cars
            .Select(car => (car.DriverName, Plan: scenario.Plan is null ? car.Ready[0].Plan : scenario.Plan(car, day.Event.LapCount)))
            .Where(item => item.Plan is not null)
            .ToDictionary(item => item.DriverName, item => item.Plan!);
        RaceSimulation race = OnTheGrid(
            entries.Select(entry => entry.TeamName == team.Name && plans.TryGetValue(entry.DriverName!, out CarStrategy? plan)
                ? entry with { StartingTyre = plan.StartTyre }
                : entry).ToArray(),
            rivalPlans: true);
        foreach ((string driver, CarStrategy plan) in plans)
        {
            // An order for pace replaces the plan's opening pace, as it does on the pit wall.
            bool ordered = orders.Pace is not null && orders.FromLap(race.LapCount) <= StrategyRules.OpeningLaps;
            race.QueueStrategy(team.Name, driver, ordered ? plan with { OpeningPace = PaceMode.Neutral } : plan);
        }

        double leastFuel = 100;
        while (race.Status != RaceStatus.Finished)
        {
            GiveOrders(race, team.Name, orders, plans, day.Event.Length);
            race.Step();
            if (race.CurrentTick % RaceSimulation.SectorsPerLap == RaceSimulation.SectorsPerLap - 1)
            {
                leastFuel = race.GetSnapshot(team.Name).Cars!
                    .Where(car => car.TeamName == team.Name && !car.Retired)
                    .Aggregate(leastFuel, (least, car) => Math.Min(least, car.FuelMassKg ?? least));
            }
        }

        return Read(race, team.Name) with { LeastFuel = leastFuel };
    }

    public static Outcome Read(RaceSimulation race, string team)
    {
        IReadOnlyList<RaceResult> results = race.GetResults();
        RaceResult[] own = results.Where(result => result.TeamName == team).ToArray();
        double[] others = results
            .Where(result => result.TeamName != team && result.Status == "Finished")
            .Select(result => result.TotalTime)
            .ToArray();
        bool finished = own.All(result => result.Status == "Finished") && others.Length > 0;
        return new Outcome(
            own.Average(result => result.Position),
            own.Sum(result => SeasonEngine.GetPoints(result.Position)),
            own.Count(result => result.Status != "Finished"),
            finished ? own.Average(result => result.TotalTime) - others[others.Length / 2] : null,
            race.GetSnapshot().Cars!.Where(car => car.TeamName == team).Sum(car => car.PitStops),
            string.Join('|', results.Select(result => FormattableString.Invariant(
                $"{result.DriverName}:{result.LapsCompleted}:{result.TotalTime}:{result.Status}"))));
    }

    // ---- The pit wall ------------------------------------------------------

    /// <summary>How far past its life a set may go before the crew gives up the plan, as the rivals' crews do.</summary>
    private const int PlanWearPercent = 125;

    private static void GiveOrders(
        RaceSimulation race, string team, PitWallOrders orders, IReadOnlyDictionary<string, CarStrategy> plans, RaceLength length)
    {
        int tick = race.CurrentTick;
        int lap = tick / RaceSimulation.SectorsPerLap + 1;
        if (tick == (orders.FromLap(race.LapCount) - 1) * RaceSimulation.SectorsPerLap)
        {
            if (orders.Pace is PaceMode pace)
            {
                race.QueueCommand(new SetPaceModeCommand(pace, team));
            }

            if (orders.Battery is BatteryMode battery)
            {
                race.QueueCommand(new SetBatteryModeCommand(battery, team));
            }

            if (orders.Mix is FuelMix mix)
            {
                race.QueueCommand(new ChangeFuelMixCommand(mix, team));
            }

            if (orders.TeamOrder is TeamOrderKind order)
            {
                race.QueueCommand(new TeamOrderCommand(order, team));
            }
        }

        if (orders.Stance is BattleStance stance && lap >= orders.FromLap(race.LapCount) && tick % (RaceSimulation.BattleStanceLaps * RaceSimulation.SectorsPerLap) == 0)
        {
            race.QueueCommand(new SetBattleStanceCommand(stance, team));
        }

        if (tick % RaceSimulation.SectorsPerLap != RaceSimulation.SectorsPerLap - 1)
        {
            return;
        }

        // The last sector of the lap: a stop called now is served at the line.
        if (orders.ExtraStop is TyreCompound fresh && lap == race.LapCount * 3 / 4)
        {
            race.QueueCommand(new PitCommand(fresh, team));
        }

        int left = race.LapCount - lap;
        if (!orders.Stops || left < 1)
        {
            return;
        }

        foreach (RaceCarSnapshot car in race.GetSnapshot(team).Cars!.Where(car => car.TeamName == team && !car.Retired))
        {
            TyreCompound ideal = RaceWeather.IdealTyre(race.Wetness);
            CarStrategy? plan = plans.GetValueOrDefault(car.DriverName!);
            bool onPlan = car.PitStops == 0 && plan is not null && lap <= (plan.StopLap ?? race.LapCount);
            if (!RaceWeather.SuitsTrack(car.Tyre, race.Wetness))
            {
                race.QueueCommand(new PitCommand(RaceWeather.IsSlick(ideal) ? Slick(left, length, race.LapCount) : ideal, team, car.DriverName));
            }
            else if ((RaceWeather.IsSlick(car.Tyre) && car.TyreWearPercent >= (onPlan ? PlanWearPercent : 95) && left >= 3) ||
                (OutOfFuelNextLap(car, left) && !(onPlan && plan!.StopLap == lap)))
            {
                TyreCompound next = RaceWeather.IsSlick(car.Tyre) ? Slick(left, length, race.LapCount) : car.Tyre;
                race.QueueCommand(new PitCommand(next, team, car.DriverName));
            }
        }
    }

    /// <summary>In the last sector of a lap: whether the tank is too low for the next one, and the flag further than it goes.</summary>
    private static bool OutOfFuelNextLap(RaceCarSnapshot car, int left)
    {
        const double ThisSector = 1d / RaceSimulation.SectorsPerLap;
        return car.FuelLapsRemaining is double range && range < 1.1 + ThisSector && range < left + ThisSector + 0.1;
    }

    /// <summary>The softest tyre whose life covers most of the laps left; longer races wear them more slowly.</summary>
    private static TyreCompound Slick(int laps, RaceLength length, int raceLaps)
    {
        double worn = laps * RaceRates.For(length, raceLaps).TyreWear;
        return worn <= 10 ? TyreCompound.Soft : worn <= 18 ? TyreCompound.Medium : TyreCompound.Hard;
    }
}
