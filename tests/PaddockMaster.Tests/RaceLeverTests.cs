using PaddockMaster.Core;

namespace PaddockMaster.Tests;

public sealed class RaceLeverTests
{
    private const string Player = "Northstar";

    [Fact]
    public void TyreSaveWearsTyresLessThanPush()
    {
        double pushWear = PlayerAfterLaps(6, new SetPaceModeCommand(PaceMode.Push, Player, "Driver A"))
            .TyreWearPercent!.Value;
        double saveWear = PlayerAfterLaps(6, new SetPaceModeCommand(PaceMode.TyreSave, Player, "Driver A"))
            .TyreWearPercent!.Value;

        Assert.True(saveWear < pushWear * 0.6, $"tyre save {saveWear}% vs push {pushWear}%");
    }

    [Fact]
    public void FuelSaveAndLeanMixBurnLessFuel()
    {
        double standard = PlayerAfterLaps(6).FuelMassKg!.Value;
        double fuelSave = PlayerAfterLaps(6, new SetPaceModeCommand(PaceMode.FuelSave, Player, "Driver A"))
            .FuelMassKg!.Value;
        double lean = PlayerAfterLaps(6, new ChangeFuelMixCommand(FuelMix.Lean, Player, "Driver A"))
            .FuelMassKg!.Value;
        double rich = PlayerAfterLaps(6, new ChangeFuelMixCommand(FuelMix.Rich, Player, "Driver A"))
            .FuelMassKg!.Value;

        Assert.True(fuelSave > standard);
        Assert.True(lean > standard);
        Assert.True(rich < standard);
    }

    [Fact]
    public void AttackDeploymentDrainsTheBatteryAndHarvestRefillsIt()
    {
        RaceCarSnapshot attack = PlayerAfterLaps(3, new SetBatteryModeCommand(BatteryMode.Attack, Player, "Driver A"));
        RaceCarSnapshot balanced = PlayerAfterLaps(3);

        Assert.True(attack.BatteryPercent < 50, $"battery {attack.BatteryPercent}%");
        Assert.Equal(100, balanced.BatteryPercent);
        Assert.Equal(BatteryMode.Attack, attack.BatteryMode);

        RaceSimulation race = CreateRace(seed: 5);
        race.QueueCommand(new SetBatteryModeCommand(BatteryMode.Attack, Player, "Driver A"), 1);
        race.QueueCommand(new SetBatteryModeCommand(BatteryMode.Harvest, Player, "Driver A"), 13);
        RunTicks(race, 12);
        double drained = Car(race, "Driver A").BatteryPercent!.Value;
        RunTicks(race, 6);
        Assert.True(Car(race, "Driver A").BatteryPercent > drained);
    }

    [Fact]
    public void AttackDeploymentIsFasterWhileTheBatteryLasts()
    {
        double attackTime = 0;
        double balancedTime = 0;
        for (int seed = 1; seed <= 5; seed++)
        {
            attackTime += PlayerAfterLaps(3, seed, new SetBatteryModeCommand(BatteryMode.Attack, Player, "Driver A"))
                .TotalTimeSeconds;
            balancedTime += PlayerAfterLaps(3, seed).TotalTimeSeconds;
        }

        Assert.True(attackTime < balancedTime, $"attack {attackTime:0.0}s vs balanced {balancedTime:0.0}s");
    }

    [Fact]
    public void RichMixIsFasterThanLean()
    {
        double rich = 0;
        double lean = 0;
        for (int seed = 1; seed <= 5; seed++)
        {
            rich += PlayerAfterLaps(5, seed, new ChangeFuelMixCommand(FuelMix.Rich, Player, "Driver A")).TotalTimeSeconds;
            lean += PlayerAfterLaps(5, seed, new ChangeFuelMixCommand(FuelMix.Lean, Player, "Driver A")).TotalTimeSeconds;
        }

        Assert.True(rich < lean);
    }

    [Fact]
    public void AttackStanceWinsMorePassesThanNormalRacing()
    {
        int attackPasses = 0;
        int normalPasses = 0;
        for (int seed = 1; seed <= 40; seed++)
        {
            attackPasses += PassesBy("Driver A", seed, new SetBattleStanceCommand(BattleStance.Attack, Player, "Driver A"));
            normalPasses += PassesBy("Driver A", seed);
        }

        Assert.True(attackPasses > normalPasses, $"attack {attackPasses} vs normal {normalPasses}");
    }

    [Fact]
    public void BattleStanceWearsOffAfterThreeLaps()
    {
        RaceSimulation race = CreateRace(seed: 3);
        race.QueueCommand(new SetBattleStanceCommand(BattleStance.Defend, Player, "Driver B"), 1);
        RunTicks(race, 3);
        Assert.Equal(BattleStance.Defend, Car(race, "Driver B").Stance);

        RunTicks(race, RaceSimulation.BattleStanceLaps * RaceSimulation.SectorsPerLap);
        Assert.Equal(BattleStance.None, Car(race, "Driver B").Stance);
    }

    [Fact]
    public void SwapOrderLetsTheTrailingTeamMatePast()
    {
        RaceSimulation race = CreateRace(seed: 2, playerPaces: (80, 80), separateTeamMates: false);
        RunTicks(race, 3);
        string leader = TeamOrder(race)[0];
        string follower = TeamOrder(race)[1];

        race.QueueCommand(new TeamOrderCommand(TeamOrderKind.Swap, Player), race.CurrentTick + 1);
        RunTicks(race, 1);

        TeamOrderEvent order = race.Events.OfType<TeamOrderEvent>().Single();
        Assert.True(order.Applied, order.Detail);
        Assert.Equal(new[] { follower, leader }, TeamOrder(race));
    }

    [Fact]
    public void SwapIsRefusedWhenTheCarsAreFarApart()
    {
        RaceSimulation race = CreateRace(seed: 2, playerPaces: (95, 40), separateTeamMates: true);
        RunTicks(race, 15);

        race.QueueCommand(new TeamOrderCommand(TeamOrderKind.Swap, Player), race.CurrentTick + 1);
        RunTicks(race, 1);

        TeamOrderEvent order = race.Events.OfType<TeamOrderEvent>().Single();
        Assert.False(order.Applied);
        Assert.Contains("apart", order.Detail);
    }

    [Fact]
    public void HoldStopsTeamMatesRacingEachOther()
    {
        for (int seed = 1; seed <= 10; seed++)
        {
            RaceSimulation race = CreateRace(seed, playerPaces: (60, 95), separateTeamMates: false);
            race.QueueCommand(new TeamOrderCommand(TeamOrderKind.Hold, Player), 1);
            race.RunToEnd();

            Assert.DoesNotContain(
                race.Events.OfType<OvertakeEvent>(),
                pass => pass.ChallengerTeamName == Player && pass.OvertakenTeamName == Player);
        }
    }

    [Fact]
    public void ACarThatRunsDryRetires()
    {
        RaceEntry[] grid = Grid(playerPaces: (70, 70), separateTeamMates: true);
        var race = new RaceSimulation(grid, 40, 4);
        race.RunQualifying();
        race.Start();
        race.QueueCommand(new SetPaceModeCommand(PaceMode.Push, Player, "Driver A"), 1);
        race.QueueCommand(new ChangeFuelMixCommand(FuelMix.Rich, Player, "Driver A"), 1);
        race.RunToEnd();

        OutOfFuelEvent dry = Assert.Single(race.Events.OfType<OutOfFuelEvent>(), e => e.DriverName == "Driver A");
        Assert.True(dry.Lap < 40);
        Assert.Equal("Retired", race.GetResults().Single(result => result.DriverName == "Driver A").Status);
    }

    [Fact]
    public void NewCallsSurviveTheSaveRecordRoundTrip()
    {
        ScheduledRaceCommand[] commands =
        {
            new(1, new SetPaceModeCommand(PaceMode.TyreSave, Player, "Driver A")),
            new(2, new SetBatteryModeCommand(BatteryMode.Defend, Player, "Driver B")),
            new(3, new ChangeFuelMixCommand(FuelMix.Lean, Player, "Driver A")),
            new(4, new SetBattleStanceCommand(BattleStance.Attack, Player, "Driver B")),
            new(5, new TeamOrderCommand(TeamOrderKind.Swap, Player))
        };

        ScheduledRaceCommand[] restored = SeasonEngine.FromScheduledRecords(SeasonEngine.ToRecords(commands));

        Assert.Equal(commands, restored);
    }

    [Fact]
    public void ReplayingRecordedCallsGivesTheSameRace()
    {
        RaceSimulation live = CreateRace(seed: 8, playerPaces: (80, 78), separateTeamMates: false);
        live.QueueCommand(new SetBatteryModeCommand(BatteryMode.Attack, Player, "Driver A"), 2);
        live.QueueCommand(new ChangeFuelMixCommand(FuelMix.Rich, Player, "Driver B"), 4);
        live.QueueCommand(new TeamOrderCommand(TeamOrderKind.Swap, Player), 7);
        live.QueueCommand(new SetBattleStanceCommand(BattleStance.Attack, Player, "Driver B"), 9);
        live.RunToEnd();

        ScheduledRaceCommand[] restored = SeasonEngine.FromScheduledRecords(
            SeasonEngine.ToRecords(live.CommandHistory));
        RaceSimulation replay = CreateRace(seed: 8, playerPaces: (80, 78), separateTeamMates: false);
        IReadOnlyList<RaceResult> replayed = replay.ReplayScheduled(restored);

        Assert.Equal(live.GetResults(), replayed);
    }

    private static RaceCarSnapshot PlayerAfterLaps(int laps, params RaceCommand[] commands)
    {
        return PlayerAfterLaps(laps, 1, commands);
    }

    private static RaceCarSnapshot PlayerAfterLaps(int laps, int seed, params RaceCommand[] commands)
    {
        RaceSimulation race = CreateRace(seed);
        foreach (RaceCommand command in commands)
        {
            race.QueueCommand(command, 1);
        }

        RunTicks(race, laps * RaceSimulation.SectorsPerLap);
        return Car(race, "Driver A");
    }

    private static int PassesBy(string driver, int seed, params RaceCommand[] commands)
    {
        RaceSimulation race = CreateRace(seed, playerPaces: (70, 70), separateTeamMates: true);
        foreach (RaceCommand command in commands)
        {
            race.QueueCommand(command, 1);
        }

        RunTicks(race, RaceSimulation.BattleStanceLaps * RaceSimulation.SectorsPerLap);
        // Only Driver A gets a stance; Driver B's passes count in both runs.
        int passes = race.Events.OfType<OvertakeEvent>()
            .Count(pass => pass.ChallengerTeamName == Player);
        return passes;
    }

    private static string[] TeamOrder(RaceSimulation race)
    {
        return race.GetSnapshot(Player).Cars!
            .Where(car => car.TeamName == Player)
            .Select(car => car.DriverName!)
            .ToArray();
    }

    private static RaceCarSnapshot Car(RaceSimulation race, string driver)
    {
        return race.GetSnapshot(Player).Cars!.Single(car => car.DriverName == driver);
    }

    private static void RunTicks(RaceSimulation race, int ticks)
    {
        for (int tick = 0; tick < ticks; tick++)
        {
            race.Step();
        }
    }

    private static RaceSimulation CreateRace(
        int seed,
        (int A, int B)? playerPaces = null,
        bool separateTeamMates = true)
    {
        var race = new RaceSimulation(Grid(playerPaces ?? (70, 70), separateTeamMates), 20, seed);
        race.RunQualifying();
        race.Start();
        return race;
    }

    /// <summary>
    /// Twenty evenly matched, unbreakable cars. The player's two cars either
    /// start far apart or next to each other.
    /// </summary>
    private static RaceEntry[] Grid((int A, int B) playerPaces, bool separateTeamMates)
    {
        var grid = Enumerable.Range(1, 20)
            .Select(index => new RaceEntry($"Team {index}", 70, 70, 100, 70, DriverName: $"Rival {index}"))
            .ToArray();
        int second = separateTeamMates ? 15 : 10;
        grid[9] = new RaceEntry(Player, 70, 70, 100, playerPaces.A, DriverName: "Driver A");
        grid[second] = new RaceEntry(Player, 70, 70, 100, playerPaces.B, DriverName: "Driver B");
        return grid;
    }
}
