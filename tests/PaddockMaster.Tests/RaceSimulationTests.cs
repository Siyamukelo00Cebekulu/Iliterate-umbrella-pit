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
    public void SteppingPausesAtLapBoundaries()
    {
        RaceSimulation race = CreateRace(5);
        race.RunQualifying();
        race.Start();
        race.QueueCommand(new SetPaceModeCommand(PaceMode.Conserve));

        Assert.True(race.Step());
        Assert.Equal(1, race.GetSnapshot().CurrentLap);
        Assert.Contains(race.Events, gameEvent => gameEvent is PaceChangedEvent);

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
        first.Step();
        second.Step();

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
        first.Step();
        second.Step();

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
