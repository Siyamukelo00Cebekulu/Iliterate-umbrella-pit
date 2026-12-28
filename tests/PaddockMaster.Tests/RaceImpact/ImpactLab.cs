using PaddockMaster.Core;

namespace PaddockMaster.Tests.RaceImpact;

/// <summary>
/// One way for the player's team to go racing. An experiment runs two of these
/// that differ in exactly one thing.
/// </summary>
/// <param name="Team">Changes the measured team before the event.</param>
/// <param name="Weekend">Changes the weekend (setup, knowledge) after any practice.</param>
/// <param name="Orders">Standing orders from the pit wall; null is a car that is only pitted sensibly.</param>
/// <param name="Grid">Moves the player's cars on a grid that is otherwise the same.</param>
/// <param name="Rain">Rain for every lap in place of the event's own weather.</param>
internal sealed record Scenario(
    Func<Team, Team>? Team = null,
    Func<WeekendState, CircuitProfile, WeekendState>? Weekend = null,
    PitWallOrders? Orders = null,
    Func<IReadOnlyList<GridSlot>, string, IReadOnlyList<GridSlot>>? Grid = null,
    bool Practice = false,
    double? Rain = null);

/// <summary>What the pit wall does with both cars. Orders are given on the first lap and, for stances, renewed.</summary>
internal sealed record PitWallOrders(
    PaceMode? Pace = null,
    BatteryMode? Battery = null,
    FuelMix? Mix = null,
    BattleStance? Stance = null,
    TeamOrderKind? TeamOrder = null,
    int FromLap = 1,
    bool Stops = true,
    (int Lap, TyreCompound Tyre)? ForcedStop = null);

/// <summary>A race day to measure on: a real circuit, seed and field from a generated career.</summary>
internal sealed record RaceDay(Team Player, League League, IReadOnlyList<Team> Rivals, int Index, SeasonEvent Event);

/// <summary>What both of the player's cars did in one race.</summary>
/// <param name="Position">Average finishing position of the two cars.</param>
/// <param name="Points">Championship points of the two cars together.</param>
/// <param name="Pace">Seconds behind (or, negative, ahead of) the middle of the finishers; null when a car stopped.</param>
/// <param name="Fingerprint">Every result of the race. Equal fingerprints mean the change touched nothing.</param>
internal sealed record Outcome(double Position, int Points, int Retired, double? Pace, int Stops, string Fingerprint);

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
    public static IReadOnlyList<RaceDay> Days(int seasons) => Enumerable.Range(1, seasons).SelectMany(season =>
    {
        GameState state = StartCareer(season).State;
        Team player = Standard(state.PlayerTeam!);
        return state.Season!.Calendar.Select((raceDay, index) =>
            new RaceDay(player, state.League!, state.AiTeams!, index, raceDay)).ToArray();
    }).ToArray();

    public static GameSession StartCareer(int number)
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
        RaceSettings settings = RaceSettings.Full(team.Name).At(day.Event.Length) with
        {
            RainByLap = scenario.Rain is double rain ? Enumerable.Repeat(rain, day.Event.LapCount).ToArray() : null
        };
        var race = new RaceSimulation(
            Entries(day, team, WeekendFor(day, team, scenario), scenario),
            day.Event.LapCount,
            day.Event.Seed,
            Circuit(day),
            settings);
        race.SetGrid(scenario.Grid?.Invoke(grid, team.Name) ?? grid);
        race.Start();
        PitWallOrders orders = scenario.Orders ?? new PitWallOrders();
        while (race.Status != RaceStatus.Finished)
        {
            GiveOrders(race, team.Name, orders);
            race.Step();
        }

        return Read(race, team.Name);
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

    private static void GiveOrders(RaceSimulation race, string team, PitWallOrders orders)
    {
        int tick = race.CurrentTick;
        int lap = tick / RaceSimulation.SectorsPerLap + 1;
        if (tick == (orders.FromLap - 1) * RaceSimulation.SectorsPerLap)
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

        if (orders.Stance is BattleStance stance && tick % (RaceSimulation.BattleStanceLaps * RaceSimulation.SectorsPerLap) == 0)
        {
            race.QueueCommand(new SetBattleStanceCommand(stance, team));
        }

        if (tick % RaceSimulation.SectorsPerLap != RaceSimulation.SectorsPerLap - 1)
        {
            return;
        }

        // The last sector of the lap: a stop called now is served at the line.
        if (orders.ForcedStop is (int stopLap, TyreCompound fresh) && stopLap == lap)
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
            if (!RaceWeather.SuitsTrack(car.Tyre, race.Wetness))
            {
                race.QueueCommand(new PitCommand(RaceWeather.IsSlick(ideal) ? Slick(left) : ideal, team, car.DriverName));
            }
            else if (RaceWeather.IsSlick(car.Tyre) && car.TyreWearPercent >= 95 && left >= 3)
            {
                race.QueueCommand(new PitCommand(Slick(left), team, car.DriverName));
            }
        }
    }

    private static TyreCompound Slick(int laps) =>
        laps <= 10 ? TyreCompound.Soft : laps <= 18 ? TyreCompound.Medium : TyreCompound.Hard;
}
