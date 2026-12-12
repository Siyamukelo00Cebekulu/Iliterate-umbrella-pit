using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Cli.RaceDisplay.Commands;
using PaddockMaster.Cli.RaceDisplay.Session;
using PaddockMaster.Core;

namespace PaddockMaster.Tests.RaceDisplay;

public sealed class PitWallLeverTests
{
    private static readonly Guid TeamId = Guid.NewGuid();

    [Theory]
    [InlineData("batt 1 attack")]
    [InlineData("fuel 2 lean")]
    [InlineData("attack 1")]
    [InlineData("defend 2")]
    [InlineData("orders hold")]
    [InlineData("pace 1 tyresave")]
    [InlineData("pace 2 fuelsave")]
    public void PitWallCallsAreQueuedForTheNextSector(string input)
    {
        RaceSimulationSession session = CreateSession();
        CommandParseResult parsed = CommandParser.Parse(input);
        Assert.True(parsed.Succeeded, parsed.Error);

        RaceCommandSubmission result = session.Submit(parsed.Command!);

        Assert.Equal(RaceCommandSubmissionStatus.Queued, result.Status);
        Assert.Equal(1, result.AppliesOnLap);
    }

    [Fact]
    public void OwnCarPanelShowsBatteryMixAndWear()
    {
        RaceSimulationSession session = CreateSession();
        session.Submit(new SetBatteryCommand(1, BatteryDeploymentMode.Attack));
        session.Submit(new SetFuelMixCommand(1, FuelMixMode.Rich));
        session.Submit(new BattleCommand(1, Attack: true));
        for (int tick = 0; tick < 6; tick++)
        {
            session.Step();
        }

        OwnCarView car = session.GetView(TeamId, 1).OwnCars!.First();
        Assert.Equal("Rich", car.FuelMix);
        Assert.StartsWith("Attack (Attack", car.BatteryDeploymentMode);
        Assert.True(car.BatteryChargePercent < 100);
        Assert.True(car.TyreWearPercent!.FrontLeft > 0);
    }

    private static RaceSimulationSession CreateSession()
    {
        RaceEntry[] grid = Enumerable.Range(1, 20)
            .Select(index => new RaceEntry($"Team {index}", 70, 70, 100, 70, DriverName: $"Rival {index}"))
            .ToArray();
        grid[4] = new RaceEntry("Northstar", 70, 70, 100, 72, DriverName: "Driver A");
        grid[5] = new RaceEntry("Northstar", 70, 70, 100, 71, DriverName: "Driver B");
        var simulation = new RaceSimulation(grid, 10, 9);
        simulation.RunQualifying();
        simulation.Start();
        return new RaceSimulationSession(simulation, TeamId, "Northstar", new[] { "Driver A", "Driver B" });
    }
}
