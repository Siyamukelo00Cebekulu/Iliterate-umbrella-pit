using PaddockMaster.Core;

namespace PaddockMaster.Tests;

public sealed class WeatherRaceControlTests
{
    private const string Player = "Northstar";
    private const int Laps = 20;

    /// <summary>Dry for two laps, then heavy rain to the end.</summary>
    private static readonly double[] RainFromLapThree =
        new double[] { 0, 0 }.Concat(Enumerable.Repeat(0.95, Laps - 2)).ToArray();

    [Fact]
    public void ClassicRacesStayDryAndGreen()
    {
        RaceSimulation race = CreateRace(5, RaceSettings.Classic with { });
        race.RunToEnd();

        Assert.Equal(0, race.Wetness);
        Assert.DoesNotContain(race.Events, raceEvent =>
            raceEvent is WeatherChangedEvent or FlagChangedEvent or IncidentEvent);
    }

    [Fact]
    public void RainSoaksTheTrackAndRaisesWeatherEvents()
    {
        RaceSimulation race = CreateRace(3, Settings(rain: RainFromLapThree, raceControl: false));
        RunLaps(race, 6);

        Assert.True(race.Wetness >= RaceWeather.WetThreshold, $"wetness {race.Wetness}");
        Assert.Contains(race.Events, raceEvent =>
            raceEvent is WeatherChangedEvent { Description: var text } && text.Contains("rain", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(TyreCompound.Wet, race.GetSnapshot(Player).Conditions!.IdealTyreFamily);
    }

    [Fact]
    public void BoxingForWetsBeatsStayingOutOnSlicks()
    {
        double stayedOut = PlayerFinish(Settings(rain: RainFromLapThree, raceControl: false));
        double boxed = PlayerFinish(
            Settings(rain: RainFromLapThree, raceControl: false),
            new ScheduledRaceCommand(7, new PitCommand(TyreCompound.Wet, Player, "Driver A")));

        // A wet stint on slicks costs far more than one pit stop.
        Assert.True(boxed < stayedOut - 60, $"boxed {boxed:0.0}s vs stayed out {stayedOut:0.0}s");
    }

    [Fact]
    public void SlicksInStandingWaterCrashMoreOften()
    {
        int slickCrashes = 0;
        int wetCrashes = 0;
        for (int seed = 0; seed < 30; seed++)
        {
            slickCrashes += PlayerCrashes(seed, tyre: null);
            wetCrashes += PlayerCrashes(seed, TyreCompound.Wet);
        }

        Assert.True(slickCrashes > wetCrashes + 5, $"slicks {slickCrashes} vs wets {wetCrashes}");
    }

    [Fact]
    public void AiTeamsSwitchToWetTyresWhenItRains()
    {
        RaceSimulation race = CreateRace(8, Settings(rain: RainFromLapThree, raceControl: false));
        race.RunToEnd();

        PitCompletedEvent[] aiWetStops = race.Events.OfType<PitCompletedEvent>()
            .Where(pit => pit.TeamName != Player && !RaceWeather.IsSlick(pit.Tyre))
            .ToArray();
        Assert.True(aiWetStops.Length >= 15, $"{aiWetStops.Length} AI stops for wet tyres");
        Assert.DoesNotContain(race.Events.OfType<PitCompletedEvent>(), pit => pit.TeamName == Player);
    }

    [Fact]
    public void AWetStartPutsEveryoneOnWetTyresAndTheyChangeToSlicksAsItDries()
    {
        double[] rain = new double[Laps];
        rain[0] = 1;
        rain[1] = 1;
        RaceSimulation race = CreateRace(4, Settings(rain: rain, raceControl: false));

        Assert.All(race.GetSnapshot(Player).Cars!, car => Assert.Equal(TyreCompound.Wet, car.Tyre));
        race.RunToEnd();

        Assert.True(race.Wetness < RaceWeather.DampThreshold);
        RaceCarSnapshot[] aiCars = race.GetSnapshot(Player).Cars!
            .Where(car => car.TeamName != Player && !car.Retired)
            .ToArray();
        Assert.All(aiCars, car => Assert.True(RaceWeather.IsSlick(car.Tyre), $"{car.DriverName} on {car.Tyre}"));
    }

    [Fact]
    public void TheForecastSeesRainComing()
    {
        double[] rain = new double[Laps];
        for (int lap = 6; lap < Laps; lap++)
        {
            rain[lap] = 0.8;
        }

        RaceSimulation race = CreateRace(2, Settings(rain: rain, raceControl: false));
        RunLaps(race, 4);
        IReadOnlyList<RainForecastSnapshot> forecast = race.GetSnapshot(Player).Conditions!.Forecast;

        Assert.Equal(5, forecast[0].Lap);
        Assert.True(forecast.Single(point => point.Lap == 7).RainProbabilityPercent >= 60);
        Assert.True(forecast.Single(point => point.Lap == 5).RainProbabilityPercent < 40);
    }

    [Fact]
    public void ASafetyCarBunchesTheFieldAndStopsOvertaking()
    {
        (RaceSimulation race, int deployIndex) = FindNeutralisation(TrackFlag.SafetyCar);
        FlagChangedEvent deployed = (FlagChangedEvent)race.Events[deployIndex];
        int greenIndex = IndexOf(race, deployIndex, raceEvent => raceEvent is FlagChangedEvent { Flag: TrackFlag.Green });

        Assert.True(greenIndex > deployIndex);
        Assert.DoesNotContain(
            race.Events.Skip(deployIndex).Take(greenIndex - deployIndex),
            raceEvent => raceEvent is OvertakeEvent);
        Assert.Contains(
            race.Events.Skip(deployIndex).Take(greenIndex - deployIndex),
            raceEvent => raceEvent is FlagChangedEvent { Ending: true });
        Assert.True(deployed.Lap < Laps);
    }

    [Fact]
    public void SafetyCarClosesTheGapsInTheTrain()
    {
        for (int seed = 0; seed < 200; seed++)
        {
            RaceSimulation race = CreateRace(seed, Settings(rain: null, weather: false, ai: false), grid: SpreadGrid());
            // Late enough that the staggered field has spread out further than a safety-car train.
            race.QueueCommand(new RetireCarCommand("Team 20"), 12 * RaceSimulation.SectorsPerLap + 1);
            RunLaps(race, 12);
            double spreadBefore = Spread(race);
            race.Step();
            if (race.Flag != TrackFlag.SafetyCar)
            {
                continue;
            }

            for (int tick = 0; tick < RaceSimulation.SectorsPerLap * 2 - 1 && race.Flag == TrackFlag.SafetyCar; tick++)
            {
                race.Step();
            }

            double spreadAfter = Spread(race);
            RaceCarSnapshot[] running = race.GetSnapshot().Cars!.Where(car => !car.Retired).ToArray();
            // A full train: every car queued 0.7s behind the next.
            double fullTrain = (running.Length - 1) * 0.7;
            Assert.True(spreadBefore > fullTrain + 2, $"spread before {spreadBefore:0.0}s");
            Assert.True(spreadAfter < fullTrain + 0.5, $"spread {spreadBefore:0.0}s -> {spreadAfter:0.0}s");
            Assert.All(running.Skip(1), car => Assert.True(car.IntervalToAheadSeconds >= 0.69, $"{car.IntervalToAheadSeconds}"));
            return;
        }

        Assert.Fail("No seed brought out a safety car.");
    }

    [Fact]
    public void AVirtualSafetyCarFreezesTheGaps()
    {
        for (int seed = 0; seed < 200; seed++)
        {
            RaceSimulation race = CreateRace(seed, Settings(rain: null, weather: false, ai: false));
            race.QueueCommand(new RetireCarCommand("Team 20"), 4 * RaceSimulation.SectorsPerLap + 1);
            RunLaps(race, 4);
            race.Step();
            if (race.Flag != TrackFlag.VirtualSafetyCar)
            {
                continue;
            }

            double[] before = Gaps(race);
            race.Step();
            race.Step();
            Assert.Equal(TrackFlag.VirtualSafetyCar, race.Flag);
            double[] after = Gaps(race);
            Assert.Equal(before.Length, after.Length);
            for (int index = 0; index < before.Length; index++)
            {
                Assert.Equal(before[index], after[index], 2);
            }

            return;
        }

        Assert.Fail("No seed brought out a virtual safety car.");
    }

    [Fact]
    public void AStopUnderTheSafetyCarCostsLessThanUnderGreen()
    {
        for (int seed = 0; seed < 200; seed++)
        {
            RaceSimulation probe = CreateRace(seed, Settings(rain: null, weather: false, ai: false));
            probe.QueueCommand(new RetireCarCommand("Team 20"), 4 * RaceSimulation.SectorsPerLap + 1);
            RunLaps(probe, 4);
            probe.Step();
            if (probe.Flag != TrackFlag.SafetyCar)
            {
                continue;
            }

            // Box at the end of lap 5 (under the safety car) or of lap 2 (green).
            double underSafetyCar = PitCost(seed, boxLap: 5);
            double underGreen = PitCost(seed, boxLap: 2);
            Assert.True(underSafetyCar < underGreen - 5, $"SC stop {underSafetyCar:0.0}s vs green {underGreen:0.0}s");
            return;
        }

        Assert.Fail("No seed brought out a safety car.");
    }

    [Fact]
    public void AiTeamsTakeCheapStopsUnderTheSafetyCar()
    {
        (RaceSimulation race, int deployIndex) = FindNeutralisation(TrackFlag.SafetyCar, ai: true, retireLap: 9);
        int greenIndex = IndexOf(race, deployIndex, raceEvent => raceEvent is FlagChangedEvent { Flag: TrackFlag.Green });

        Assert.Contains(
            race.Events.Skip(deployIndex).Take(greenIndex - deployIndex),
            raceEvent => raceEvent is PitCompletedEvent pit && pit.TeamName != Player);
    }

    [Fact]
    public void RetiringTheCarsIsADnfThatSurvivesARecordRoundTrip()
    {
        var scheduled = new[] { new ScheduledRaceCommand(10, new RetireCarCommand(Player)) };
        RaceSimulation race = CreateRace(6, RaceSettings.Full(Player));
        race.ReplayScheduled(scheduled);

        Assert.All(
            race.GetResults().Where(result => result.TeamName == Player),
            result => Assert.Equal("Retired", result.Status));
        Assert.Equal(2, race.Events.OfType<CarRetiredEvent>().Count());

        ScheduledRaceCommand[] restored = SeasonEngine.FromScheduledRecords(SeasonEngine.ToRecords(scheduled));
        Assert.Equal(scheduled, restored);
        RaceSimulation replay = CreateRace(6, RaceSettings.Full(Player));
        Assert.Equal(race.GetResults(), replay.ReplayScheduled(restored));
    }

    [Fact]
    public void FullRacesWithRainAreRepeatable()
    {
        CircuitProfile wetCircuit = CircuitProfile.Neutral with { RainChance = 1 };
        for (int seed = 0; seed < 5; seed++)
        {
            RaceSimulation first = CreateRace(seed, RaceSettings.Full(Player), wetCircuit);
            RaceSimulation second = CreateRace(seed, RaceSettings.Full(Player), wetCircuit);
            first.RunToEnd();
            second.RunToEnd();

            Assert.Equal(first.GetResults(), second.GetResults());
            Assert.Equal(first.Events.Count, second.Events.Count);
            Assert.Contains(first.Events, raceEvent => raceEvent is WeatherChangedEvent);
        }
    }

    [Fact]
    public void RaceWeatherCrossoversMatchTheThresholds()
    {
        Assert.True(RaceWeather.GripPenalty(TyreCompound.Medium, 0) < RaceWeather.GripPenalty(TyreCompound.Intermediate, 0));
        Assert.True(RaceWeather.GripPenalty(TyreCompound.Intermediate, 0.4) < RaceWeather.GripPenalty(TyreCompound.Medium, 0.4));
        Assert.True(RaceWeather.GripPenalty(TyreCompound.Intermediate, 0.4) < RaceWeather.GripPenalty(TyreCompound.Wet, 0.4));
        Assert.True(RaceWeather.GripPenalty(TyreCompound.Wet, 0.9) < RaceWeather.GripPenalty(TyreCompound.Intermediate, 0.9));
        Assert.Equal(TyreCompound.Intermediate, RaceWeather.IdealTyre(0.4));
    }

    private static (RaceSimulation Race, int DeployIndex) FindNeutralisation(
        TrackFlag flag,
        bool ai = false,
        int retireLap = 5)
    {
        for (int seed = 0; seed < 200; seed++)
        {
            RaceSimulation race = CreateRace(seed, Settings(rain: null, weather: false, ai: ai));
            race.QueueCommand(new RetireCarCommand("Team 20"), (retireLap - 1) * RaceSimulation.SectorsPerLap + 1);
            race.RunToEnd();
            int index = race.Events
                .Select((raceEvent, position) => (raceEvent, position))
                .Where(item => item.raceEvent is FlagChangedEvent changed && changed.Flag == flag && !changed.Ending)
                .Select(item => item.position)
                .DefaultIfEmpty(-1)
                .First();
            if (index >= 0 && race.Events[index - 1] is CarRetiredEvent)
            {
                return (race, index);
            }
        }

        throw new InvalidOperationException($"No seed brought out a {flag}.");
    }

    private static int IndexOf(RaceSimulation race, int from, Func<RaceEvent, bool> match)
    {
        for (int index = from + 1; index < race.Events.Count; index++)
        {
            if (match(race.Events[index]))
            {
                return index;
            }
        }

        return race.Events.Count;
    }

    private static double PitCost(int seed, int boxLap)
    {
        RaceSimulation race = CreateRace(seed, Settings(rain: null, weather: false, ai: false));
        race.QueueCommand(new RetireCarCommand("Team 20"), 4 * RaceSimulation.SectorsPerLap + 1);
        race.QueueCommand(
            new PitCommand(TyreCompound.Medium, Player, "Driver A"),
            (boxLap - 1) * RaceSimulation.SectorsPerLap + 1);
        RunLaps(race, boxLap - 1);
        RunTicks(race, RaceSimulation.SectorsPerLap - 1);
        double before = race.GetSnapshot(Player).Cars!.Single(car => car.DriverName == "Driver A").TotalTimeSeconds;
        double otherBefore = race.GetSnapshot(Player).Cars!.Single(car => car.DriverName == "Rival 1").TotalTimeSeconds;
        race.Step();
        double after = race.GetSnapshot(Player).Cars!.Single(car => car.DriverName == "Driver A").TotalTimeSeconds;
        double otherAfter = race.GetSnapshot(Player).Cars!.Single(car => car.DriverName == "Rival 1").TotalTimeSeconds;
        // Time lost relative to a car that stayed out over the same sector.
        return (after - before) - (otherAfter - otherBefore);
    }

    private static int PlayerCrashes(int seed, TyreCompound? tyre)
    {
        RaceSimulation race = CreateRace(seed, Settings(rain: RainFromLapThree, weather: true, ai: false));
        if (tyre is TyreCompound wet)
        {
            race.QueueCommand(new PitCommand(wet, Player), 4);
        }

        race.RunToEnd();
        return race.Events.OfType<IncidentEvent>().Count(incident => incident.TeamName == Player);
    }

    private static double PlayerFinish(RaceSettings settings, params ScheduledRaceCommand[] commands)
    {
        RaceSimulation race = CreateRace(11, settings);
        race.ReplayScheduled(commands);
        return race.GetSnapshot(Player).Cars!.Single(car => car.DriverName == "Driver A").TotalTimeSeconds;
    }

    private static double Spread(RaceSimulation race)
    {
        RaceCarSnapshot[] running = race.GetSnapshot().Cars!.Where(car => !car.Retired).ToArray();
        return running[^1].TotalTimeSeconds - running[0].TotalTimeSeconds;
    }

    private static double[] Gaps(RaceSimulation race)
    {
        RaceCarSnapshot[] running = race.GetSnapshot().Cars!.Where(car => !car.Retired).ToArray();
        return running.Skip(1).Select(car => car.IntervalToAheadSeconds!.Value).ToArray();
    }

    private static RaceSettings Settings(
        IReadOnlyList<double>? rain,
        bool weather = true,
        bool raceControl = true,
        bool ai = true)
    {
        return new RaceSettings(weather, raceControl, ai, new[] { Player }, rain);
    }

    private static void RunLaps(RaceSimulation race, int laps) =>
        RunTicks(race, laps * RaceSimulation.SectorsPerLap);

    private static void RunTicks(RaceSimulation race, int ticks)
    {
        for (int tick = 0; tick < ticks; tick++)
        {
            race.Step();
        }
    }

    private static RaceSimulation CreateRace(
        int seed,
        RaceSettings settings,
        CircuitProfile? circuit = null,
        RaceEntry[]? grid = null)
    {
        var race = new RaceSimulation(grid ?? Grid(), Laps, seed, circuit, settings);
        race.RunQualifying();
        race.Start();
        return race;
    }

    /// <summary>Like <see cref="Grid"/>, but each car's driver is 3 points slower than the one before, so the field strings out.</summary>
    private static RaceEntry[] SpreadGrid()
    {
        RaceEntry[] grid = Grid();
        return grid.Select((entry, index) => entry with { DriverPace = 98 - index * 3 }).ToArray();
    }

    /// <summary>Twenty evenly matched, unbreakable cars; the player has two of them.</summary>
    private static RaceEntry[] Grid()
    {
        RaceEntry[] grid = Enumerable.Range(1, 20)
            .Select(index => new RaceEntry($"Team {index}", 70, 70, 100, 70, DriverName: $"Rival {index}"))
            .ToArray();
        grid[9] = new RaceEntry(Player, 70, 70, 100, 70, DriverName: "Driver A");
        grid[15] = new RaceEntry(Player, 70, 70, 100, 70, DriverName: "Driver B");
        return grid;
    }
}
