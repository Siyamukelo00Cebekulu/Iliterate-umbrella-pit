using PaddockMaster.Core;

namespace PaddockMaster.Tests;

/// <summary>AI cars use the player's race levers (phase J).</summary>
public sealed class AiLeverTests
{
    private const string Player = "Team 10";

    [Fact]
    public void AiCarsAttackAndDefendRealBattlesAndPushOnlyAtTheEnd()
    {
        const int laps = 18;
        var seen = new List<(int LapsLeft, RaceCarSnapshot Car)>();
        RaceSimulation race = CreateRace(seed: 3, Grid(), laps);
        RunWatching(race, laps, seen, AiTeams());

        Assert.Contains(seen, item => item.Car.Stance == BattleStance.Attack);
        Assert.Contains(seen, item =>
            item.Car.Stance == BattleStance.Defend && item.Car.BatteryMode == BatteryMode.Defend);
        Assert.Contains(seen, item => item.Car.BatteryMode == BatteryMode.Attack);
        Assert.Contains(seen, item => item.Car.PaceMode == PaceMode.Push);
        Assert.All(
            seen.Where(item => item.Car.PaceMode == PaceMode.Push),
            item => Assert.InRange(item.LapsLeft, 0, 3));
        Assert.All(
            seen.Where(item => item.Car.PaceMode == PaceMode.Push),
            item => Assert.Equal(FuelMix.Rich, item.Car.FuelMix));
    }

    [Fact]
    public void PlayerCarsAreNeverDrivenByTheAi()
    {
        var seen = new List<(int LapsLeft, RaceCarSnapshot Car)>();
        RaceSimulation race = CreateRace(seed: 3, Grid(), 18);
        RunWatching(race, 18, seen, new[] { Player });

        Assert.NotEmpty(seen);
        Assert.All(seen, item => AssertUntouched(item.Car));
        Assert.DoesNotContain(race.Events.OfType<TeamOrderEvent>(), order => order.TeamName == Player);
    }

    [Fact]
    public void ClassicRacesLeaveEveryCarAlone()
    {
        var race = new RaceSimulation(Grid(), 18, 3);
        race.RunQualifying();
        race.Start();
        var seen = new List<(int LapsLeft, RaceCarSnapshot Car)>();
        RunWatching(race, 18, seen, AiTeams());

        Assert.All(seen, item => AssertUntouched(item.Car));
        Assert.Empty(race.Events.OfType<TeamOrderEvent>());
    }

    [Fact]
    public void AiStretchesWornTyresToTheFlagInsteadOfStopping()
    {
        // Softs last 14 laps; at 15 laps a short tyre-save run beats a 20s stop.
        RaceEntry[] grid = Grid().Select(entry => entry with { StartingTyre = TyreCompound.Soft }).ToArray();
        var seen = new List<(int LapsLeft, RaceCarSnapshot Car)>();
        RaceSimulation race = CreateRace(seed: 5, grid, 15);
        RunWatching(race, 15, seen, AiTeams());

        Assert.Contains(seen, item => item.Car.PaceMode == PaceMode.TyreSave);
        Assert.All(
            seen.Where(item => item.Car.PaceMode == PaceMode.TyreSave),
            item => Assert.InRange(item.LapsLeft, 0, 6));
        Assert.Contains(
            race.GetSnapshot().Cars!,
            car => car.TeamName != Player && !car.Retired && car.PitStops == 0);
    }

    [Fact]
    public void AiSavesFuelInsteadOfStoppingForIt()
    {
        // Tyres that last all race, and a race about 15% longer than a tank.
        RaceEntry[] grid = Grid()
            .Select(entry => entry with { StartingTyre = TyreCompound.Hard, TyreWearScale = 0.3 })
            .ToArray();
        RaceSimulation probe = CreateRace(seed: 7, grid, 40);
        double burn = probe.GetSnapshot("Team 1").Cars!.First(car => car.TeamName == "Team 1").FuelBurnKgPerLap!.Value;
        int laps = (int)Math.Ceiling(100 * 1.15 / burn);

        var seen = new List<(int LapsLeft, RaceCarSnapshot Car)>();
        RaceSimulation race = CreateRace(seed: 7, grid, laps);
        RunWatching(race, laps, seen, AiTeams());

        Assert.Contains(seen, item => item.Car.PaceMode == PaceMode.FuelSave && item.Car.FuelMix == FuelMix.Lean);
        Assert.Empty(race.Events.OfType<OutOfFuelEvent>().Where(stop => stop.TeamName != Player));
        Assert.All(
            race.GetSnapshot().Cars!.Where(car => car.TeamName != Player && !car.Retired),
            car => Assert.Equal(0, car.PitStops));
    }

    [Fact]
    public void AiWavesAQuickerTeamMateThrough()
    {
        // Each team's slower driver starts ahead of the quicker one.
        RaceEntry[] grid = Grid();
        RaceSimulation race = CreateRace(seed: 11, grid, 18, slowerTeamMateAhead: true);

        race.RunToEnd();

        TeamOrderEvent[] orders = race.Events.OfType<TeamOrderEvent>().ToArray();
        Assert.Contains(orders, order => order.Order == TeamOrderKind.Swap && order.Applied);
        Assert.All(orders, order => Assert.Equal(TeamOrderKind.Swap, order.Order));
        Assert.All(orders, order => Assert.NotEqual(Player, order.TeamName));
    }

    [Fact]
    public void WeakStrategistsReviewTheLeversLessOften()
    {
        Assert.Equal(1, RaceSimulation.AiLeverInterval(90));
        Assert.Equal(2, RaceSimulation.AiLeverInterval(60));
        Assert.Equal(3, RaceSimulation.AiLeverInterval(20));

        Assert.True(
            LeverChanges(strategyRating: 90) > LeverChanges(strategyRating: 20),
            "a strong strategist should change the levers more often");
    }

    [Fact]
    public void AiLeverCallsRepeatForTheSameSeed()
    {
        RaceSimulation first = CreateRace(seed: 21, Grid(), 18);
        RaceSimulation second = CreateRace(seed: 21, Grid(), 18);

        first.RunToEnd();
        second.RunToEnd();

        Assert.Equal(first.GetResults(), second.GetResults());
        Assert.Equal(first.Events.Count, second.Events.Count);
    }

    private static int LeverChanges(int strategyRating)
    {
        RaceEntry[] grid = Grid().Select(entry => entry with { StrategyRating = strategyRating }).ToArray();
        RaceSimulation race = CreateRace(seed: 3, grid, 18);
        var last = new Dictionary<string, (PaceMode?, BatteryMode?, FuelMix?)>();
        int changes = 0;
        while (race.Step())
        {
            if (race.CurrentTick % RaceSimulation.SectorsPerLap != 0)
            {
                continue;
            }

            foreach (string team in AiTeams())
            {
                foreach (RaceCarSnapshot car in race.GetSnapshot(team).Cars!.Where(car => car.TeamName == team))
                {
                    var levers = (car.PaceMode, car.BatteryMode, car.FuelMix);
                    string key = car.DriverName!;
                    if (last.TryGetValue(key, out var before) && before != levers)
                    {
                        changes++;
                    }

                    last[key] = levers;
                }
            }
        }

        return changes;
    }

    private static void RunWatching(
        RaceSimulation race,
        int laps,
        List<(int LapsLeft, RaceCarSnapshot Car)> seen,
        IReadOnlyList<string> teams)
    {
        while (race.Step())
        {
            if (race.CurrentTick % RaceSimulation.SectorsPerLap != 0)
            {
                continue;
            }

            foreach (string team in teams)
            {
                RaceSimulationSnapshot snapshot = race.GetSnapshot(team);
                foreach (RaceCarSnapshot car in snapshot.Cars!.Where(car => car.TeamName == team && !car.Retired))
                {
                    seen.Add((laps - car.LapsCompleted, car));
                }
            }
        }
    }

    private static void AssertUntouched(RaceCarSnapshot car)
    {
        Assert.Equal(PaceMode.Neutral, car.PaceMode);
        Assert.Equal(BatteryMode.Balanced, car.BatteryMode);
        Assert.Equal(FuelMix.Standard, car.FuelMix);
        Assert.Equal(BattleStance.None, car.Stance);
    }

    private static RaceSimulation CreateRace(int seed, RaceEntry[] grid, int laps, bool slowerTeamMateAhead = false)
    {
        var race = new RaceSimulation(
            grid,
            laps,
            seed,
            settings: new RaceSettings(Weather: false, RaceControl: false, PlayerTeams: new[] { Player }));
        if (slowerTeamMateAhead)
        {
            race.SetGrid(grid
                .OrderBy(entry => entry.TeamName == Player ? 1 : 0)
                .ThenBy(entry => entry.TeamName, StringComparer.Ordinal)
                .ThenBy(entry => entry.DriverPace)
                .Select((entry, index) => new GridSlot(index + 1, entry.TeamName, entry.DriverName, null, SessionPart.Q3))
                .ToArray());
        }
        else
        {
            race.RunQualifying();
        }

        race.Start();
        return race;
    }

    private static string[] AiTeams() => Enumerable.Range(1, 9).Select(index => $"Team {index}").ToArray();

    /// <summary>Ten two-car teams with a quicker and a slower driver; Team 10 is the player's.</summary>
    private static RaceEntry[] Grid() => Enumerable.Range(1, 20)
        .Select(index => new RaceEntry(
            $"Team {(index + 1) / 2}",
            70,
            70,
            100,
            index % 2 == 0 ? 74 : 66,
            DriverName: $"Driver {index}",
            StrategyRating: 80))
        .ToArray();
}
