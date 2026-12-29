using System.Text.Json.Nodes;
using PaddockMaster.Core;

namespace PaddockMaster.Tests;

public sealed class RaceLengthTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"paddock-length-{Guid.NewGuid():N}");

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, true);
        }
    }

    [Theory]
    [InlineData("Silverstone", 52, 26)]
    [InlineData("Monza", 53, 27)]
    [InlineData("Spa", 44, 22)]
    [InlineData("Suzuka", 53, 27)]
    [InlineData("Austin", 56, 28)]
    [InlineData("Interlagos", 71, 36)]
    [InlineData("Barcelona", 66, 33)]
    [InlineData("Montreal", 70, 35)]
    [InlineData("Melbourne", 58, 29)]
    [InlineData("Bahrain", 57, 29)]
    public void EachCircuitHasItsOfficialDistance(string name, int official, int half)
    {
        Circuit circuit = SeasonCalendar.Find(name);

        Assert.Equal(official, circuit.LapsFor(RaceLength.Full));
        Assert.Equal(half, circuit.LapsFor(RaceLength.Half));
        Assert.Equal(20, circuit.LapsFor(RaceLength.Short));
    }

    [Fact]
    public void TheSettingChangesOnlyRoundsNotBegun()
    {
        GameSession game = TrackSessionTests.CreateRaceWeekendSession(11);
        Assert.Equal(RaceLength.Half, game.State.RaceLength);
        Assert.True(game.Execute(new RunTrackSessionCommand(SessionKind.Practice, Simulate: true)).Succeeded);

        Assert.True(game.Execute(new SetRaceLengthCommand(RaceLength.Full)).Succeeded);

        IReadOnlyList<SeasonEvent> rounds = game.State.Season!.Calendar;
        Assert.Equal((26, RaceLength.Half), (rounds[0].LapCount, rounds[0].Length));
        Assert.All(rounds.Skip(1), round =>
        {
            Assert.Equal(SeasonCalendar.Find(round.Name).OfficialLaps, round.LapCount);
            Assert.Equal(RaceLength.Full, round.Length);
        });
        Assert.Equal(RaceLength.Full, game.GetSnapshot().RaceLength);
        Assert.False(game.Execute(new SetRaceLengthCommand((RaceLength)9)).Succeeded);
    }

    [Fact]
    public void AVersionSevenSaveMovesTheRoundsStillToComeToHalfDistance()
    {
        var store = new SaveSlotStore(_directory);
        store.Save("Northstar", RaceSummaryTests.RacedSession().State);
        string path = store.PathFor("Northstar");
        JsonObject json = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
        Assert.True(json.Remove("RaceLength"));
        foreach (JsonNode? round in json["Season"]!["Calendar"]!.AsArray())
        {
            Assert.True(round!.AsObject().Remove("Length"));
            round["LapCount"] = 20;
        }

        json["SaveVersion"] = 7;
        File.WriteAllText(path, json.ToJsonString());

        GameState loaded = store.Load("Northstar", TestPools()).State;

        Assert.Equal(SaveMigrations.CurrentVersion, loaded.SaveVersion);
        Assert.Equal(RaceLength.Half, loaded.RaceLength);
        Assert.Equal((20, RaceLength.Short), (loaded.Season!.Calendar[0].LapCount, loaded.Season.Calendar[0].Length));
        Assert.All(loaded.Season.Calendar.Skip(1), round =>
            Assert.Equal(SeasonCalendar.Find(round.Name).LapsFor(RaceLength.Half), round.LapCount));
    }

    [Fact]
    public void AFullDistanceIsDecidedByStopsAndNotByBreakdowns()
    {
        (double stops, double retired, _) = Season(RaceLength.Full, hold: true);

        // A season grid averages 1.8 stops and three retirements, as real races
        // do. This plain grid in the dry is a little easier on its tyres.
        Assert.InRange(stops, 1.0, 2.4);
        Assert.InRange(retired, 1.5, 4.5);
    }

    [Fact]
    public void ARaceOfOneLengthUsesAboutTheSameTyresAndFuelAtEveryCircuit()
    {
        foreach (RaceLength length in Enum.GetValues<RaceLength>())
        {
            RaceRates[] rates = SeasonCalendar.Circuits.Select(circuit => RaceRates.For(length, circuit.LapsFor(length))).ToArray();
            double[] fuel = rates.Zip(SeasonCalendar.Circuits, (rate, circuit) => rate.Fuel * circuit.LapsFor(length)).ToArray();
            double[] wear = rates.Zip(SeasonCalendar.Circuits, (rate, circuit) => rate.TyreWear * circuit.LapsFor(length)).ToArray();

            Assert.Equal(fuel.Min(), fuel.Max(), 6);
            Assert.Equal(wear.Min(), wear.Max(), 6);
        }

        // An odd lap count cannot ask for a tank a lap.
        Assert.InRange(RaceRates.For(RaceLength.Short, 3).Fuel, 1, 2.2);
    }

    [Fact]
    public void ACarNobodyCallsInBoxesBeforeItsTankIsEmptyAndRivalsNeverRunDry()
    {
        for (int circuit = 0; circuit < SeasonCalendar.Circuits.Count; circuit++)
        {
            RaceSimulation race = Race(RaceLength.Half, circuit, hold: true, player: "Team 1");
            race.RunToEnd();

            Assert.Empty(race.Events.OfType<OutOfFuelEvent>());
            RaceCarSnapshot car = race.GetSnapshot().Cars!.Single(item => item.TeamName == "Team 1");
            LowFuelStopEvent[] stops = race.Events.OfType<LowFuelStopEvent>().Where(stop => stop.TeamName == "Team 1").ToArray();
            Assert.Equal(car.PitStops, stops.Length);
            Assert.True(car.Retired || stops.Length > 0, SeasonCalendar.Circuits[circuit].Name);
        }
    }

    [Fact]
    public void RivalsShortOfFuelTakeTheirStopBehindTheSafetyCar()
    {
        int cheap = 0;
        for (int seed = 1; seed <= 30; seed++)
        {
            RaceSimulation race = Race(RaceLength.Half, seed % SeasonCalendar.Circuits.Count, hold: true, player: "Team 1", seed: seed);
            var stops = new Dictionary<string, int>();
            while (race.Step())
            {
                RaceSimulationSnapshot now = race.GetSnapshot();
                foreach (RaceCarSnapshot car in now.Cars!.Where(car => car.TeamName != "Team 1"))
                {
                    if (car.PitStops > stops.GetValueOrDefault(car.DriverName!) && now.Conditions!.Flag is TrackFlag.SafetyCar or TrackFlag.VirtualSafetyCar)
                    {
                        cheap++;
                    }

                    stops[car.DriverName!] = car.PitStops;
                }
            }
        }

        Assert.True(cheap >= 20, $"{cheap}");
    }

    [Fact]
    public void AThriftyCarCarriesLessFuelForTheSameLaps()
    {
        double Range(int efficiency, RaceSettings settings, out double racing)
        {
            CarAttributes car = CarAttributes.Uniform(75) with { FuelEfficiency = efficiency };
            RaceEntry[] entries = HarnessRaceEntryBuilder.CreateBalancedGrid(3)
                .Select((entry, index) => index == 0
                    ? entry with { TeamName = "Player", DriverName = "Driver 0", Attributes = car, Power = car.FamilyAverage(CarFamily.Power),
                        Aero = car.FamilyAverage(CarFamily.Aero), Reliability = car.FamilyAverage(CarFamily.Reliability) }
                    : entry with { DriverName = $"Driver {index}" })
                .ToArray();
            var race = new RaceSimulation(entries, 28, 3, SeasonCalendar.Find("Melbourne").Character, settings);
            race.RunQualifying();
            race.Start();
            RaceCarSnapshot own = race.GetSnapshot("Player").Cars!.Single(item => item.TeamName == "Player");
            racing = race.GetStrategyProjections("Player")[0].ProjectedFinishTimeSeconds - own.TotalTimeSeconds;
            return own.FuelLapsRemaining!.Value;
        }

        RaceSettings half = RaceSettings.Full("Player").At(RaceLength.Half, 28) with { Weather = false, RaceControl = false };
        Assert.True(Range(95, half, out double thrifty) > Range(55, half, out double thirsty) + 2);
        Assert.True(thrifty < thirsty, $"{thrifty} {thirsty}");
    }

    [Fact]
    public void CarsHoldTheirPlaceUntilAPassComesOff()
    {
        (_, _, double held) = Season(RaceLength.Half, hold: true);
        (_, _, double free) = Season(RaceLength.Half, hold: false);

        Assert.InRange(held, 5, 40);
        Assert.True(free > held * 4, $"{free} swaps without holding, {held} with");
    }

    [Fact]
    public void EveryChangeOfPlaceOnTrackIsARecordedPass()
    {
        RaceSimulation race = Race(RaceLength.Half, 3, hold: true);
        Dictionary<string, RaceCarSnapshot> before = Running(race);
        int passes = 0;
        int seen = 0;
        while (race.Step())
        {
            Dictionary<string, RaceCarSnapshot> now = Running(race);
            int recorded = race.Events.OfType<OvertakeEvent>().Count() - passes;
            passes += recorded;
            // A stop or a retirement in the same sector moves cars without a pass, or undoes one.
            if (now.Count == before.Count && now.Keys.All(car => before[car].PitStops == now[car].PitStops))
            {
                Assert.Equal(Swapped(before, now), recorded);
                seen += recorded;
            }

            before = now;
        }

        Assert.True(seen > 5, $"{seen}");
    }

    [Fact]
    public void TheAdvicePlansMoreThanOneStopWhenThatIsQuicker()
    {
        // Cars this hard on their tyres want more than the one stop the fuel asks for.
        RaceSimulation race = Race(RaceLength.Full, 3, hold: true, player: "Team 1", wear: 1.5);
        RaceStrategyProjectionSnapshot advice = race.GetStrategyProjections("Team 1")[0];
        PitWallCarProjection wall = race.GetPitWallProjections("Team 1")[0];

        Assert.InRange(advice.PlannedStops, 2, 3);
        Assert.InRange(wall.Plans[0].Stints.Count, 3, 4);
        Assert.Contains($"first of {wall.Plans[0].Stints.Count - 1} stops", wall.EngineerCall);
        // The stints cover the race with no gap.
        Assert.Equal(1, wall.Plans[0].Stints[0].FromLap);
        Assert.Equal(race.LapCount, wall.Plans[0].Stints[^1].ToLap);
        foreach ((RacePlanStint stint, RacePlanStint next) in wall.Plans[0].Stints.Zip(wall.Plans[0].Stints.Skip(1)))
        {
            Assert.Equal(stint.ToLap + 1, next.FromLap);
        }
    }

    [Theory]
    [InlineData(RaceLength.Short, false)]
    [InlineData(RaceLength.Half, true)]
    [InlineData(RaceLength.Full, true)]
    public void TheEngineerAsksForStopsOnlyAtDistancesWhereTheyPay(RaceLength length, bool asks)
    {
        // Silverstone in the dry: one car makes the stops it is advised to, then never stops.
        // A stop can rejoin in traffic and lose a single race, so the gain is judged on average.
        var gains = new List<double>();
        for (int seed = 1; seed <= 12; seed++)
        {
            RaceSimulation advised = StopRace(length, seed);
            int stops = 0;
            while (advised.Status != RaceStatus.Finished)
            {
                int lap = advised.CurrentTick / RaceSimulation.SectorsPerLap;
                if (advised.CurrentTick % RaceSimulation.SectorsPerLap == 0 && lap < advised.LapCount - 2 &&
                    advised.GetStrategyProjections("Player")[0] is { PlannedStops: > 0 } advice &&
                    advice.RecommendedPitLap == lap + 1)
                {
                    advised.QueueCommand(new PitCommand(advice.RecommendedTyre, "Player"), advised.CurrentTick + 1);
                    stops++;
                }

                advised.Step();
            }

            Assert.Equal(asks, stops > 0);
            if (asks)
            {
                RaceSimulation stayedOut = StopRace(length, seed);
                stayedOut.RunToEnd();
                gains.Add(Time(stayedOut) - Time(advised));
            }
        }

        if (asks)
        {
            Assert.True(gains.Average() > 2, $"The advised stops gain {gains.Average():0.0}s on average.");
        }

        static double Time(RaceSimulation race) =>
            race.GetSnapshot().Cars!.Single(car => car.TeamName == "Player").TotalTimeSeconds;
    }

    private static RaceSimulation StopRace(RaceLength length, int seed)
    {
        Circuit track = SeasonCalendar.Find("Silverstone");
        RaceEntry[] entries = HarnessRaceEntryBuilder.CreateBalancedGrid(seed)
            .Select((entry, index) => entry with { TeamName = index == 0 ? "Player" : entry.TeamName, DriverName = $"Driver {index}" })
            .ToArray();
        // No breakdowns or crashes, so the only difference is the stops.
        var race = new RaceSimulation(entries, track.LapsFor(length), seed, track.Character,
            RaceSettings.Full("Player").At(length, track.LapsFor(length)) with { Weather = false, RaceControl = false });
        race.RunQualifying();
        race.Start();
        return race;
    }

    private static NamePools TestPools() => new(
        Enumerable.Range(1, 12).Select(index => $"Team {index}").ToArray(),
        Enumerable.Range(1, 20).Select(index => $"Driver {index}").ToArray(),
        Enumerable.Range(1, 4).Select(index => $"Staff {index}").ToArray());

    private static (double Stops, double Retired, double Swaps) Season(RaceLength length, bool hold)
    {
        var stops = new List<double>();
        var retired = new List<double>();
        var swaps = new List<double>();
        for (int circuit = 0; circuit < SeasonCalendar.Circuits.Count; circuit++)
        {
            for (int seed = 1; seed <= 3; seed++)
            {
                RaceSimulation race = Race(length, circuit, hold, seed: seed * 101 + circuit);
                swaps.Add(Swaps(race));
                IReadOnlyList<RaceCarSnapshot> cars = race.GetSnapshot().Cars!;
                stops.Add(cars.Where(car => !car.Retired).Average(car => car.PitStops));
                retired.Add(cars.Count(car => car.Retired));
            }
        }

        return (stops.Average(), retired.Average(), swaps.Average());
    }

    private static RaceSimulation Race(RaceLength length, int circuit, bool hold, string? player = null, int seed = 7, double wear = 1)
    {
        Circuit track = SeasonCalendar.Circuits[circuit];
        RaceEntry[] entries = HarnessRaceEntryBuilder.CreateBalancedGrid(seed)
            .Select((entry, index) => entry with { DriverName = $"Driver {index}", TyreWearScale = wear })
            .ToArray();
        RaceSettings settings = (player is null ? RaceSettings.Full() : RaceSettings.Full(player)).At(length, track.LapsFor(length)) with
        {
            HoldTrackPosition = hold,
            Weather = false
        };
        var race = new RaceSimulation(entries, track.LapsFor(length), seed, track.Character, settings);
        race.RunQualifying();
        race.Start();
        return race;
    }

    /// <summary>Runs the race, counting places that changed hands between cars that did not stop.</summary>
    private static int Swaps(RaceSimulation race)
    {
        int swaps = 0;
        Dictionary<string, RaceCarSnapshot> before = Running(race);
        bool more = true;
        while (more)
        {
            more = race.Step();
            Dictionary<string, RaceCarSnapshot> now = Running(race);
            swaps += Swapped(before, now);
            before = now;
        }

        return swaps;
    }

    private static Dictionary<string, RaceCarSnapshot> Running(RaceSimulation race) => race.GetSnapshot().Cars!
        .Where(car => !car.Retired)
        .ToDictionary(car => car.DriverName!);

    /// <summary>Pairs of cars that changed order between two moments, leaving out cars that stopped.</summary>
    private static int Swapped(Dictionary<string, RaceCarSnapshot> before, Dictionary<string, RaceCarSnapshot> now)
    {
        string[] cars = now.Keys.Where(car => before[car].PitStops == now[car].PitStops).ToArray();
        return cars.SelectMany((car, index) => cars.Skip(index + 1).Select(other => (car, other)))
            .Count(pair => before[pair.car].Position < before[pair.other].Position !=
                now[pair.car].Position < now[pair.other].Position);
    }
}
