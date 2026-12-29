using System.Text.Json;
using System.Text.Json.Nodes;
using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Cli.Screens;
using PaddockMaster.Cli.Title;
using PaddockMaster.Core;
using Spectre.Console;
using Spectre.Console.Testing;

namespace PaddockMaster.Tests;

public sealed class RaceSummaryTests
{
    // ---- The record --------------------------------------------------------

    [Fact]
    public void ASeasonRaceKeepsEveryLapOfEveryCar()
    {
        GameSession session = RacedSession();
        SeasonEvent raced = session.State.Season!.Calendar[0];
        RaceReport report = raced.Report!;

        Assert.Equal(20, report.Cars.Count);
        Assert.Equal(raced.LapCount, report.Conditions.Count);
        Assert.Equal(raced.Results!.Select(result => result.DriverName), report.Cars.Select(car => car.DriverName));
        Assert.All(report.Cars.Where(car => !car.Retired), car => Assert.Equal(raced.LapCount, car.Laps.Count));
        Assert.Same(report, session.GetSnapshot().Season!.Calendar[0].Report);
        for (int lap = 0; lap < raced.LapCount; lap++)
        {
            int[] positions = report.Cars.Where(car => lap < car.Laps.Count).Select(car => car.Laps[lap].Position).Order().ToArray();
            Assert.Equal(Enumerable.Range(1, positions.Length), positions);
        }
    }

    [Fact]
    public void OrdersAndFuelAreRecordedForThePlayerAndTheRivals()
    {
        RaceSimulation race = Race(seed: 11);
        race.QueueCommand(new SetPaceModeCommand(PaceMode.Push, "Team 0", "Driver 0"), 5);
        race.QueueCommand(new ChangeFuelMixCommand(FuelMix.Rich, "Team 0", "Driver 0"), 5);
        race.QueueCommand(new SetBattleStanceCommand(BattleStance.Attack, "Team 0", "Driver 0"), 7);
        race.QueueCommand(new PitCommand(TyreCompound.Hard, "Team 0", "Driver 0"), 28);
        race.RunToEnd();
        RaceReport report = race.GetReport();
        CarReport own = report.Cars.Single(car => car.DriverName == "Driver 0");

        // Tick 5 is lap 2, sector 2; an attack call lasts three laps.
        Assert.Equal(
            new[]
            {
                new CarOrder(2, 2, CarOrderKind.Pace, "Push"),
                new CarOrder(2, 2, CarOrderKind.Mix, "Rich"),
                new CarOrder(3, 1, CarOrderKind.Stance, "Attack"),
                new CarOrder(6, 1, CarOrderKind.Stance, "None")
            },
            own.Orders);
        Assert.Equal(PaceMode.Neutral, own.Laps[0].Pace);
        Assert.Equal(PaceMode.Push, own.Laps[1].Pace);
        Assert.True(own.Laps[2].FuelKg < own.Laps[1].FuelKg);

        // The stop at the end of lap 10 refuels: the lap shows what was left, the next one a full tank burnt for a lap.
        Assert.Equal(TyreCompound.Hard, own.Laps[9].NewTyre);
        Assert.True(own.Laps[9].FuelKg < 75);
        Assert.True(own.Laps[10].FuelKg > 90);
        Assert.Equal(TyreCompound.Hard, own.Laps[10].Tyre);
        Assert.Equal(1, own.Laps[10].TyreAge);

        Assert.Contains(report.Cars, car => car.TeamName != "Team 0" && car.Orders.Count > 0);
    }

    [Fact]
    public void AReportNeedsAFinishedRace()
    {
        Assert.Throws<InvalidOperationException>(() => Race(seed: 1).GetReport());
    }

    [Fact]
    public void AReportSurvivesTheSaveFileInACompactForm()
    {
        RaceReport report = RacedSession().State.Season!.Calendar[0].Report!;

        string json = JsonSerializer.Serialize(report);
        RaceReport loaded = JsonSerializer.Deserialize<RaceReport>(json)!;

        Assert.Equal(json, JsonSerializer.Serialize(loaded));
        Assert.Equal(report.Cars[3].Laps, loaded.Cars[3].Laps);
        Assert.Equal(report.Cars[3].Orders, loaded.Cars[3].Orders);
        Assert.Equal(report.Conditions, loaded.Conditions);
        Assert.True(json.Length < 60_000, $"{json.Length} characters");
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<CarLap>("\"1 2 nonsense\""));
    }

    [Fact]
    public void PracticeSetupReachesTheReportPartByPart()
    {
        GameSession session = StartedSession();
        Assert.True(session.Execute(new RunTrackSessionCommand(SessionKind.Practice, Simulate: true)).Succeeded);
        IReadOnlyList<double> found = session.CurrentWeekend()!.Cars[0].Areas!;
        Assert.True(session.Execute(new RunTrackSessionCommand(SessionKind.Qualifying, Simulate: true)).Succeeded);
        Assert.True(session.Execute(new CompleteCurrentSeasonRaceCommand()).Succeeded);

        SeasonEvent raced = session.State.Season!.Calendar[0];
        CarWeekend weekend = raced.Weekend!.Cars[0];
        CarReport own = raced.Report!.Cars.Single(car => car.DriverName == weekend.DriverName);
        Assert.Equal(weekend.Setup, own.Setup);
        Assert.Equal(SetupRules.Areas.Count, own.SetupAreas!.Count);
        // Qualifying carries on from the parts practice found.
        Assert.All(found.Zip(weekend.Areas!), pair => Assert.True(pair.Second >= pair.First));
        Assert.All(raced.Report.Cars.Where(car => car.TeamName != "Northstar"), car => Assert.Null(car.Setup));
    }

    // ---- The debrief -------------------------------------------------------

    [Fact]
    public void TheDebriefFindsTheBestLapForWetTyres()
    {
        RaceDebrief debrief = RaceDebrief.Build(RainRace(), "Team 0");

        Assert.StartsWith("DRY, WET TRACK", debrief.Weather);
        Assert.True(debrief.Comparison.Rain);
        Assert.Contains(debrief.Comparison.Groups, group => group.Value == 0);
        // The player's cars were left out on slicks.
        Assert.All(debrief.OwnCars.Where(car => !car.Car.Car.Retired), car => Assert.Equal(DebriefTone.Bad, car.Tone));
        Assert.Contains(debrief.Moments, moment => moment.Tone == DebriefTone.Rain);
        Assert.True(debrief.Moments.Count <= RaceDebrief.MaximumMoments);
        Assert.Equal(debrief.Moments.OrderBy(moment => moment.Lap), debrief.Moments);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(8)]
    public void StintsAndTradedPlacesAgreeWithTheLaps(int seed)
    {
        RaceSimulation race = Race(seed);
        race.RunToEnd();
        RaceReport report = race.GetReport();
        RaceDebrief debrief = RaceDebrief.Build(report, "Team 0");

        Assert.All(debrief.Cars, car =>
        {
            Assert.Equal(car.Car.Laps.Count, car.Stints.Sum(stint => stint.Laps));
            Assert.All(car.Stints, stint => Assert.Equal(stint.Tyre, car.Car.Laps[stint.FirstLap - 1].Tyre));
        });
        Assert.Equal(report.LapCount, debrief.Cars.Sum(car => car.LapsLed));
        Assert.All(debrief.PlacesTraded, item => Assert.InRange(item.Lap, 1, report.LapCount));
    }

    [Theory]
    [InlineData(9, "Hold on")]
    [InlineData(17, "Watch the forecast")]
    public void TheAdviceDependsOnWhetherTheStopWasEarlyOrLate(int lap, string advice)
    {
        RaceSimulation race = Race(5, Enumerable.Range(0, 20).Select(index => index >= 11 ? 0.45 : 0).ToArray());
        race.QueueCommand(new PitCommand(TyreCompound.Intermediate, "Team 0"), lap * RaceSimulation.SectorsPerLap);
        race.RunToEnd();

        RaceDebrief debrief = RaceDebrief.Build(race.GetReport(), "Team 0");

        Assert.Contains(debrief.OwnCars, car => !car.Car.Car.Retired);
        Assert.StartsWith(advice, debrief.NextRace);
    }

    [Fact]
    public void DriversWhoShareASurnameAreToldApart()
    {
        IReadOnlyDictionary<string, string> names = RaceDebrief.ShortNames(
            new[] { "Felix Becker", "Jade Laurent", "Lina Laurent", "Ana Berg", "Alex Berg" });

        Assert.Equal("Becker", names["Felix Becker"]);
        Assert.Equal("J. Laurent", names["Jade Laurent"]);
        Assert.Equal("Alex Berg", names["Alex Berg"]);
    }

    // ---- The screen --------------------------------------------------------

    public static TheoryData<int, int, bool> Sizes => new()
    {
        { 80, 24, false }, { 80, 24, true }, { 120, 30, false }, { 120, 30, true }, { 174, 54, false }, { 220, 60, false }
    };

    [Theory]
    [MemberData(nameof(Sizes))]
    public void EveryPageFitsTheTerminalExactly(int width, int height, bool plain)
    {
        var theme = new Theme(plain, plain);
        foreach (RaceReport report in new[] { RainRace(), RacedSession().State.Season!.Calendar[0].Report!, RetiredRace() })
        {
            string team = report.Cars.Any(car => car.TeamName == "Northstar") ? "Northstar" : "Team 0";
            var renderer = new RaceSummaryRenderer(theme, report, team, "Silverstone");
            foreach (RaceSummaryPage page in Enum.GetValues<RaceSummaryPage>())
            {
                foreach (int car in new[] { 0, 10, 19 })
                {
                    int limit = renderer.MaximumScroll(page, width, height, car);
                    foreach (int scroll in new[] { 0, limit / 2, limit })
                    {
                        IReadOnlyList<string> lines = renderer.Build(page, width, height, scroll, car);
                        Assert.Equal(height, lines.Count);
                        Assert.All(lines, line => Assert.True(
                            Markup.Remove(line).Length <= width, $"{page} at {width}: {Markup.Remove(line)}"));
                        if (plain)
                        {
                            Assert.All(lines, line => Assert.All(Markup.Remove(line), letter => Assert.True(letter < 128, Markup.Remove(line))));
                        }
                    }
                }
            }
        }
    }

    [Fact]
    public void TheKeysMoveBetweenPagesAndCarsAndEnterLeaves()
    {
        RaceReport report = RainRace();
        var theme = new Theme();
        var renderer = new RaceSummaryRenderer(theme, report, "Team 0", "Monza");
        var console = new TestConsole().Width(120).Height(40);
        var keys = new Keys(
            Press('2'), Press('3'), Press('4'), Press(ConsoleKey.DownArrow), Press(ConsoleKey.PageDown),
            Press(ConsoleKey.RightArrow), Press(ConsoleKey.Enter));

        RaceSummaryScreen.Run(console, keys, theme, renderer);

        Assert.Contains("POSITIONS LAP BY LAP", console.Output);
        Assert.Contains("YOUR SETUPS", console.Output);
        Assert.Contains("WHO GOT THE RAIN RIGHT", console.Output);
        Assert.Contains("ORDERS TO EVERY CAR", console.Output);
        string next = report.Cars[(renderer.InitialCar + 1) % report.Cars.Count].DriverName;
        Assert.Contains($"{next.ToUpperInvariant()} · LAP BY LAP", console.Output);
        Assert.False(keys.KeyAvailable);
    }

    [Fact]
    public void TheMenuOffersTheSummaryOnceARaceIsRun()
    {
        Assert.Equal("Opens after your first race.",
            Assert.Single(HomeMenu.Build(StartedSession()), item => item.Label == "Race summary").Locked);
        Assert.Null(Assert.Single(HomeMenu.Build(RacedSession()), item => item.Label == "Race summary").Locked);
    }

    // ---- Set-up ------------------------------------------------------------

    internal static GameSession StartedSession()
    {
        var pools = new NamePools(
            Enumerable.Range(1, 12).Select(index => $"Team {index}").ToArray(),
            Enumerable.Range(1, 30).Select(index => $"Driver {index}").ToArray(),
            Enumerable.Range(1, 4).Select(index => $"Staff {index}").ToArray());
        GameSession session = GameSession.Create(2026, pools);
        Assert.True(session.Execute(new CreateTeamCommand("Northstar")).Succeeded);
        Assert.True(session.Execute(new AdvancePhaseCommand(GamePhase.Management)).Succeeded);
        Assert.True(session.Execute(new StartSeasonCommand()).Succeeded);
        return session;
    }

    internal static GameSession RacedSession()
    {
        GameSession session = StartedSession();
        Assert.True(session.Execute(new CompleteCurrentSeasonRaceCommand()).Succeeded);
        return session;
    }

    private static RaceSimulation Race(int seed, IReadOnlyList<double>? rain = null)
    {
        RaceEntry[] entries = Enumerable.Range(0, 20)
            .Select(index => new RaceEntry(
                $"Team {index / 2}", 70, 70, 90, 78 - index / 3, DriverName: $"Driver {index}", StrategyRating: 40 + index * 2))
            .ToArray();
        var race = new RaceSimulation(
            entries, 20, seed, settings: new RaceSettings(PlayerTeams: new[] { "Team 0" }, RainByLap: rain ?? new double[20]));
        race.RunQualifying();
        race.Start();
        return race;
    }

    private static RaceReport RainRace()
    {
        RaceSimulation race = Race(5, Enumerable.Range(0, 20).Select(lap => lap >= 11 ? 0.45 : 0).ToArray());
        race.RunToEnd();
        return race.GetReport();
    }

    private static RaceReport RetiredRace()
    {
        RaceSimulation race = Race(3);
        race.QueueCommand(new RetireCarCommand("Team 0"), 1);
        race.RunToEnd();
        return race.GetReport();
    }

    private static ConsoleKeyInfo Press(char character) => new(character, ConsoleKey.D0 + (character - '0'), false, false, false);

    private static ConsoleKeyInfo Press(ConsoleKey key) => new('\0', key, false, false, false);

    private sealed class Keys(params ConsoleKeyInfo[] keys) : IKeyReader
    {
        private readonly Queue<ConsoleKeyInfo> _keys = new(keys);

        public bool KeyAvailable => _keys.Count > 0;

        public ConsoleKeyInfo ReadKey() => _keys.Dequeue();
    }
}
