using PaddockMaster.Core;
using System.Text.Json;

namespace PaddockMaster.Tests;

public sealed class RaceSimulationTests
{
    [Fact]
    public void SameSeedAndEntriesProduceSameRace()
    {
        RaceSimulation first = CreateRace(2026);
        RaceSimulation second = CreateRace(2026);

        first.RunToEnd();
        second.RunToEnd();

        Assert.Equal(first.GetResults(), second.GetResults());
    }

    [Fact]
    public void RaceHasTwentyEntriesAndFinishes()
    {
        RaceSimulation race = CreateRace(42);
        race.RunToEnd();

        Assert.Equal(RaceStatus.Finished, race.Status);
        Assert.Equal(20, race.GetResults().Count);
        Assert.All(race.GetResults(), result =>
            Assert.True(result.LapsCompleted == 20 || result.Status == "Retired"));
    }

    [Fact]
    public void QualifyingProducesTwentyOrderedResults()
    {
        RaceSimulation race = CreateRace(77);
        IReadOnlyList<QualifyingResult> qualifying = race.RunQualifying();

        Assert.Equal(20, qualifying.Count);
        Assert.True(qualifying.Zip(qualifying.Skip(1)).All(pair => pair.First.Score >= pair.Second.Score));
        Assert.Equal(RaceStatus.QualifyingComplete, race.Status);
    }

    [Fact]
    public void PaceAndPitCommandsReplayDeterministically()
    {
        RaceSimulation race = CreateRace(99);
        var commands = new RaceCommand[]
        {
            new SetPaceModeCommand(PaceMode.Push),
            new PitCommand(TyreCompound.Hard)
        };

        IReadOnlyList<RaceResult> first = race.Replay(commands);
        RaceSimulation replay = CreateRace(99);
        IReadOnlyList<RaceResult> second = replay.Replay(commands);

        Assert.Equal(first, second);
        Assert.Contains(replay.Events, gameEvent => gameEvent is PitCompletedEvent);
        Assert.Contains(replay.Events, gameEvent => gameEvent is PaceChangedEvent);
    }

    [Fact]
    public void SteppingAdvancesOneSectorAtATime()
    {
        RaceSimulation race = CreateRace(5);
        race.RunQualifying();
        race.Start();
        race.QueueCommand(new SetPaceModeCommand(PaceMode.Conserve));

        Assert.True(race.Step());
        Assert.Contains(race.Events, gameEvent => gameEvent is PaceChangedEvent);
        Assert.Equal(1, race.CurrentTick);
        Assert.Equal(0, race.GetSnapshot().CurrentLap);
        Assert.Equal(2, race.GetSnapshot().NextSector);
        Assert.DoesNotContain(race.Events, gameEvent => gameEvent is LapCompletedEvent);

        race.Step();
        race.Step();
        Assert.Equal(1, race.GetSnapshot().CurrentLap);
        Assert.Equal(1, race.GetSnapshot().NextSector);
        Assert.Single(race.Events.OfType<LapCompletedEvent>());

        while (race.Status != RaceStatus.Finished)
        {
            race.Step();
        }

        Assert.Equal(RaceStatus.Finished, race.Status);
    }

    [Fact]
    public void ReplayWithoutCommandsMatchesFullRace()
    {
        RaceSimulation race = CreateRace(123);
        race.RunToEnd();
        RaceSimulation replay = CreateRace(123);

        Assert.Equal(race.GetResults(), replay.Replay(Array.Empty<RaceCommand>()));
    }

    [Fact]
    public void RaceMatchesGoldenOutput()
    {
        RaceSimulation race = CreateRace(123);
        race.RunToEnd();
        string actual = JsonSerializer.Serialize(race.GetResults());
        string goldenPath = Path.Combine(
            AppContext.BaseDirectory,
            "..", "..", "..",
            "golden", "race-123.json");
        string expected = File.ReadAllText(Path.GetFullPath(goldenPath));
        Assert.Equal(
            JsonSerializer.Serialize(JsonSerializer.Deserialize<RaceResult[]>(expected)),
            actual);
    }

    [Fact]
    public void TwentyPointsOfDriverPaceAreWorthAboutASecondALap()
    {
        RaceEntry[] grid = Enumerable.Range(1, 20)
            .Select(index => new RaceEntry($"Team {index}", 70, 70, 100, 70))
            .ToArray();
        grid[0] = grid[0] with { DriverPace = 90 };
        const int laps = 20;
        var race = new RaceSimulation(grid, laps, 11);

        race.RunToEnd();

        IReadOnlyList<RaceResult> results = race.GetResults();
        double fastest = results.Single(result => result.TeamName == "Team 1").TotalTime;
        double median = results
            .Where(result => result.TeamName != "Team 1")
            .Select(result => result.TotalTime)
            .OrderBy(time => time)
            .ElementAt(9);
        // 20 points x 0.45 weight x SecondsPerPacePoint, about 1 s a lap.
        Assert.InRange((median - fastest) / laps, 0.5, 2.0);
    }

    [Fact]
    public void StrategyRatingImprovesFuelEfficiency()
    {
        RaceEntry[] conservativeGrid = CreateEntries();
        RaceEntry[] efficientGrid = CreateEntries();
        conservativeGrid[0] = conservativeGrid[0] with { StrategyRating = 0 };
        efficientGrid[0] = efficientGrid[0] with { StrategyRating = 100 };
        var conservativeRace = new RaceSimulation(conservativeGrid, 20, 7);
        var efficientRace = new RaceSimulation(efficientGrid, 20, 7);

        conservativeRace.RunToEnd();
        efficientRace.RunToEnd();

        double conservativeTime = conservativeRace.GetResults()
            .Single(result => result.TeamName == "Team 1").TotalTime;
        double efficientTime = efficientRace.GetResults()
            .Single(result => result.TeamName == "Team 1").TotalTime;
        Assert.True(efficientTime < conservativeTime);
    }

    [Fact]
    public void StrategyProjectionsAreStableForTheSameRaceState()
    {
        RaceEntry[] entries = CreateEntries();
        entries[0] = entries[0] with { Reliability = 100, DriverName = "Driver 1" };
        var first = new RaceSimulation(entries, 20, 91);
        var second = new RaceSimulation(entries, 20, 91);
        first.RunQualifying();
        second.RunQualifying();
        first.Start();
        second.Start();
        first.StepLap();
        second.StepLap();

        RaceStrategyProjectionSnapshot projection =
            Assert.Single(first.GetStrategyProjections("Team 1"));
        RaceStrategyProjectionSnapshot replayed =
            Assert.Single(second.GetStrategyProjections("Team 1"));

        Assert.Equal(projection with { RivalProjections = Array.Empty<RivalPitProjectionSnapshot>() },
            replayed with { RivalProjections = Array.Empty<RivalPitProjectionSnapshot>() });
        Assert.Equal(projection.RivalProjections, replayed.RivalProjections);
        Assert.InRange(projection.PlannedStops, 0, 1);
        Assert.True(projection.ProjectedFinishTimeSeconds > 0);
        Assert.True(double.IsFinite(projection.TimeDeltaPittingNextLapSeconds));
        if (projection.PitWindowStartLap is int start &&
            projection.PitWindowEndLap is int end)
        {
            Assert.True(start <= end);
        }
    }

    [Fact]
    public void PlayerTelemetryContainsDeterministicSectorSamples()
    {
        RaceEntry[] entries = CreateEntries();
        entries[0] = entries[0] with { Reliability = 100 };
        var first = new RaceSimulation(entries, 3, 92);
        var second = new RaceSimulation(entries, 3, 92);
        first.RunQualifying();
        second.RunQualifying();
        first.Start();
        second.Start();
        first.StepLap();
        second.StepLap();

        RaceTelemetrySample[] samples = first.GetSnapshot("Team 1")
            .Cars!
            .Single(car => car.TeamName == "Team 1")
            .TelemetrySamples!
            .ToArray();
        RaceTelemetrySample[] replayed = second.GetSnapshot("Team 1")
            .Cars!
            .Single(car => car.TeamName == "Team 1")
            .TelemetrySamples!
            .ToArray();

        Assert.Equal(new[] { 1, 2, 3 }, samples.Select(sample => sample.Sector));
        Assert.Equal(samples, replayed);
        Assert.All(samples, sample =>
        {
            Assert.InRange(sample.SpeedKph, 50, 400);
            Assert.InRange(sample.Gear, 1, 8);
            Assert.InRange(sample.ThrottlePercent, 0, 100);
            Assert.InRange(sample.BrakePercent, 0, 100);
        });
    }

    [Fact]
    public void PitCallIsServedWhenTheCarCompletesTheLap()
    {
        RaceEntry[] entries = CreateEntries();
        entries[0] = entries[0] with { Reliability = 100, DriverName = "Driver 1" };
        var race = new RaceSimulation(entries, 5, 17);
        race.RunQualifying();
        race.Start();
        race.Step();

        // Called during sector 2 of lap 1: the car boxes at the end of lap 1.
        race.QueueCommand(new PitCommand(TyreCompound.Hard, "Team 1"), race.CurrentTick + 1);
        race.Step();
        Assert.DoesNotContain(race.Events, gameEvent => gameEvent is PitCompletedEvent);

        race.Step();
        PitCompletedEvent pit = Assert.Single(race.Events.OfType<PitCompletedEvent>());
        Assert.Equal(TyreCompound.Hard, pit.Tyre);
        RaceCarSnapshot car = race.GetSnapshot("Team 1").Cars!
            .Single(snapshot => snapshot.TeamName == "Team 1");
        Assert.Equal(1, car.PitStops);
        Assert.Equal(0, car.TyreAgeLaps);
        Assert.Equal(100d, car.FuelMassKg);
    }

    [Fact]
    public void CommandsCannotTargetTicksBeyondTheRace()
    {
        var race = new RaceSimulation(CreateEntries(), 2, 3);
        race.RunQualifying();
        race.Start();

        Assert.Equal(6, race.TotalTicks);
        race.QueueCommand(new SetPaceModeCommand(PaceMode.Push), 6);
        Assert.Throws<ArgumentOutOfRangeException>(
            () => race.QueueCommand(new SetPaceModeCommand(PaceMode.Push), 7));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(2026)]
    public void EveryReportedOvertakeChangesTheRunningOrder(int seed)
    {
        var race = new RaceSimulation(
            HarnessRaceEntryBuilder.CreateBalancedGrid(seed),
            30,
            seed);
        race.RunQualifying();
        race.Start();
        int overtakes = 0;

        while (race.Status != RaceStatus.Finished)
        {
            int eventCount = race.Events.Count;
            race.Step();
            string[] after = RunningOrder(race);
            RaceEvent[] stepEvents = race.Events.Skip(eventCount).ToArray();
            // A pit stop at the line can legitimately drop a car back again.
            HashSet<string> pitted = stepEvents
                .OfType<PitCompletedEvent>()
                .Select(pit => pit.TeamName)
                .ToHashSet();
            foreach (OvertakeEvent overtake in stepEvents.OfType<OvertakeEvent>())
            {
                overtakes++;
                if (pitted.Contains(overtake.ChallengerTeamName))
                {
                    continue;
                }

                Assert.True(
                    Array.IndexOf(after, overtake.ChallengerTeamName) <
                        Array.IndexOf(after, overtake.OvertakenTeamName),
                    $"{overtake.ChallengerTeamName} did not get ahead of {overtake.OvertakenTeamName}.");
            }
        }

        Assert.InRange(overtakes, 1, 200);
    }

    [Fact]
    public void EveryPassInASeasonRaceNamesBothDrivers()
    {
        GameSession session = GameSession.Create(2026, new NamePools(
            Enumerable.Range(1, 12).Select(index => $"Team {index}").ToArray(),
            Enumerable.Range(1, 30).Select(index => $"Driver {index}").ToArray(),
            Enumerable.Range(1, 4).Select(index => $"Staff {index}").ToArray()));
        Assert.True(session.Execute(new CreateTeamCommand("Northstar")).Succeeded);
        Assert.True(session.Execute(new AdvancePhaseCommand(GamePhase.Management)).Succeeded);
        Assert.True(session.Execute(new StartSeasonCommand()).Succeeded);
        RaceSimulation race = session.CreateCurrentSeasonRaceSimulation();

        race.RunToEnd();

        OvertakeEvent[] passes = race.Events.OfType<OvertakeEvent>().ToArray();
        Assert.NotEmpty(passes);
        Assert.All(passes, pass =>
        {
            Assert.False(string.IsNullOrEmpty(pass.ChallengerDriverName));
            Assert.False(string.IsNullOrEmpty(pass.OvertakenDriverName));
            Assert.NotEqual(pass.ChallengerDriverName, pass.OvertakenDriverName);
        });
    }

    [Fact]
    public void LapTimesStillAddUpAfterOvertakes()
    {
        RaceEntry[] entries = HarnessRaceEntryBuilder.CreateBalancedGrid(1)
            .Select(entry => entry with { Reliability = 100 })
            .ToArray();
        // Snapshots keep the last 20 lap times, so keep the race within that.
        var race = new RaceSimulation(entries, 20, 1);
        race.RunToEnd();
        Assert.NotEmpty(race.Events.OfType<OvertakeEvent>());

        foreach (RaceEntry entry in entries)
        {
            RaceCarSnapshot car = race.GetSnapshot(entry.TeamName).Cars!
                .Single(snapshot => snapshot.TeamName == entry.TeamName);
            Assert.Equal(car.TotalTimeSeconds, car.LapTimes!.Sum(), 1);
        }
    }

    private static string[] RunningOrder(RaceSimulation race)
    {
        return race.GetSnapshot().Cars!
            .Where(car => !car.Retired)
            .Select(car => car.TeamName)
            .ToArray();
    }

    private static RaceSimulation CreateRace(int seed)
    {
        return new RaceSimulation(CreateEntries(), 20, seed);
    }

    private static RaceEntry[] CreateEntries()
    {
        var entries = new RaceEntry[20];
        for (int index = 0; index < entries.Length; index++)
        {
            entries[index] = new RaceEntry(
                $"Team {index + 1}",
                60 + index,
                55 + index,
                75 + (index % 20),
                60 + index);
        }

        return entries;
    }
}
