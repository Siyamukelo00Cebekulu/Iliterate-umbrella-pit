using PaddockMaster.Cli.RaceDisplay.Session;
using PaddockMaster.Cli.Screens;
using PaddockMaster.Core;

namespace PaddockMaster.Tests;

/// <summary>The plans, battles and speed trace Core works out for the pit wall.</summary>
public sealed class PitWallProjectionTests
{
    private const string Team = "Northstar";

    [Fact]
    public void ReadingTheProjectionsNeverChangesTheRace()
    {
        RaceSimulation watched = Race(RaceSettings.Full(Team));
        RaceSimulation alone = Race(RaceSettings.Full(Team));
        for (int step = 0; step < 20 * RaceSimulation.SectorsPerLap; step++)
        {
            watched.GetPitWallProjections(Team);
            watched.GetSnapshot(Team);
            watched.Step();
            alone.Step();
        }

        Assert.Equal(RaceStatus.Finished, alone.Status);

        Assert.Equal(
            alone.GetResults().Select(result => (result.TeamName, result.TotalTime)),
            watched.GetResults().Select(result => (result.TeamName, result.TotalTime)));
    }

    [Fact]
    public void ThePickComesFirstAndNoOtherDryPlanIsQuicker()
    {
        RaceSimulation race = Race();
        do
        {
            foreach (PitWallCarProjection car in race.GetPitWallProjections(Team))
            {
                Assert.InRange(car.Plans.Count, 1, 3);
                Assert.Equal(RacePlanKind.Pick, car.Plans[0].Kind);
                Assert.Equal(0, car.Plans[0].DeltaSeconds);
                Assert.All(car.Plans, plan => Assert.True(plan.DeltaSeconds >= 0, $"{plan}"));
            }
        }
        while (race.Step());
    }

    [Fact]
    public void EveryPlanCoversTheRestOfTheRaceWithoutGaps()
    {
        RaceSimulation race = Race(RaceSettings.Full(Team));
        Steps(race, 13);

        foreach (RacePlan plan in race.GetPitWallProjections(Team).SelectMany(car => car.Plans))
        {
            Assert.Equal(5, plan.Stints[0].FromLap);
            Assert.Equal(20, plan.Stints[^1].ToLap);
            for (int stint = 1; stint < plan.Stints.Count; stint++)
            {
                Assert.Equal(plan.Stints[stint - 1].ToLap + 1, plan.Stints[stint].FromLap);
            }
        }
    }

    [Fact]
    public void PlacesAreRangesBeforeTheStartAndSinglePlacesOnceThePaceIsKnown()
    {
        RaceSimulation race = Race();
        RacePlan[] before = race.GetPitWallProjections(Team).Select(car => car.Plans[0]).ToArray();
        Assert.All(before, plan => Assert.True(plan.BestFinish <= plan.WorstFinish));
        Assert.Contains(before, plan => plan.BestFinish < plan.WorstFinish);

        Steps(race, 30);

        Assert.All(
            race.GetPitWallProjections(Team),
            car => Assert.Equal(car.Plans[0].BestFinish, car.Plans[0].WorstFinish));
    }

    [Fact]
    public void ForecastRainAddsAPlanForIntermediates()
    {
        double[] rain = Enumerable.Range(0, 20).Select(lap => lap < 9 ? 0 : 0.6).ToArray();
        RaceSimulation race = Race(new RaceSettings(true, false, false, new[] { Team }, rain));
        Steps(race, 12);

        PitWallCarProjection car = race.GetPitWallProjections(Team)[0];

        Assert.NotNull(car.RainLikelyLap);
        RacePlan plan = Assert.Single(car.Plans, plan => plan.Kind == RacePlanKind.IfRain);
        Assert.Equal(TyreCompound.Intermediate, plan.Stints[1].Tyre);
        Assert.Contains($"L{car.RainLikelyLap}", car.EngineerCall);
    }

    [Fact]
    public void ABattleReportsTheGapTheTimingShowsAndARivalNextToTheCar()
    {
        RaceSimulation race = Race();
        Steps(race, 20);
        IReadOnlyList<RaceCarSnapshot> cars = race.GetSnapshot(Team).Cars!;

        foreach (PitWallCarProjection projection in race.GetPitWallProjections(Team))
        {
            BattleProjection battle = projection.Battle!;
            RaceCarSnapshot own = cars.Single(car => car.DriverName == projection.DriverName);
            RaceCarSnapshot rival = cars.Single(car => car.DriverName == battle.OpponentName);
            Assert.Equal(own.Position, battle.Position);
            Assert.Equal(rival.Position, battle.OpponentPosition);
            Assert.Equal(battle.OpponentAhead ? -1 : 1, rival.Position - own.Position);
            Assert.Equal(Math.Abs(own.TotalTimeSeconds - rival.TotalTimeSeconds), battle.GapSeconds, 2);
            Assert.InRange(battle.ChancePercent ?? 0, 0, 100);
        }
    }

    [Fact]
    public void TheGridIsShownInQualifyingOrder()
    {
        RaceEntry[] entries = Entries();
        var race = new RaceSimulation(entries, 20, 9);
        // The slowest start first, so pace cannot give the same order by chance.
        race.SetGrid(entries.Reverse()
            .Select((entry, index) => new GridSlot(index + 1, entry.TeamName, entry.DriverName, 90 + index, SessionPart.Q3))
            .ToArray());
        race.Start();

        RaceCarSnapshot[] cars = race.GetSnapshot(Team).Cars!.ToArray();

        Assert.Equal(entries.Reverse().Select(entry => entry.DriverName), cars.Select(car => car.DriverName));
        Assert.All(cars, car => Assert.Equal(car.Position, car.StartingPosition));
        Assert.All(cars, car => Assert.Equal(89d + car.Position, car.QualifyingLapSeconds));
        Assert.All(race.GetPitWallProjections(Team), car =>
            Assert.Equal(cars.Single(item => item.DriverName == car.DriverName).Position, car.Battle!.Position));
    }

    [Theory]
    [InlineData("SIL")]
    [InlineData("SPA")]
    [InlineData("SUZ")]
    public void TheSpeedTraceTakesTheLapTimeItIsDrawnFor(string circuit)
    {
        const double Metres = 5400;
        double[] shares = { 1, 1, 1 };
        IReadOnlyList<double> profile = SpeedTrace.Profile(TrackMaps.For(circuit).Coordinates, Metres);

        IReadOnlyList<SpeedPoint> lap = SpeedTrace.Lap(profile, Metres, 90, shares);
        IReadOnlyList<SpeedPoint> slowStart = SpeedTrace.Lap(profile, Metres, 90, shares, new[] { 33d }, new[] { 30d, 30, 30 });

        double seconds = lap.Sum(point => Metres / lap.Count / (point.SpeedKph / 3.6));
        Assert.Equal(90, seconds, 0);
        Assert.All(lap, point =>
        {
            Assert.InRange(point.SpeedKph, 40, 400);
            Assert.InRange(point.Gear, 1, 8);
            Assert.False(point.ThrottlePercent == 100 && point.BrakePercent > 0);
        });
        Assert.True(slowStart[10].SpeedKph < lap[10].SpeedKph);
        Assert.Equal(lap[^1].SpeedKph, slowStart[^1].SpeedKph);
    }

    [Fact]
    public void TeamCodesAreShortAndNeverShared()
    {
        string[] teams = { "Apex Racing", "Apex GP", "Apx", "Al", "Borealis", "Northstar" };

        IReadOnlyDictionary<string, (string Code, int Colour)> codes =
            RaceSimulationSession.TeamCodes(teams, "Northstar");

        Assert.All(codes.Values, code => Assert.Equal(3, code.Code.Length));
        Assert.Equal(teams.Length, codes.Values.Select(code => code.Code).Distinct().Count());
        Assert.Equal(teams.Length, codes.Values.Select(code => code.Colour).Distinct().Count());
        Assert.Equal(("NOR", 0), codes["Northstar"]);
    }

    private static void Steps(RaceSimulation race, int steps)
    {
        for (int step = 0; step < steps; step++)
        {
            race.Step();
        }
    }

    private static RaceSimulation Race(RaceSettings? settings = null)
    {
        var race = new RaceSimulation(Entries(), 20, 9, settings: settings);
        race.RunQualifying();
        race.Start();
        return race;
    }

    private static RaceEntry[] Entries()
    {
        RaceEntry[] grid = Enumerable.Range(1, 20)
            .Select(index => new RaceEntry($"Team {index}", 80 - index, 70, 100, 70, DriverName: $"Rival {index}"))
            .ToArray();
        grid[4] = new RaceEntry(Team, 75, 70, 100, 72, DriverName: "Driver A");
        grid[9] = new RaceEntry(Team, 70, 70, 100, 71, DriverName: "Driver B");
        return grid;
    }
}
