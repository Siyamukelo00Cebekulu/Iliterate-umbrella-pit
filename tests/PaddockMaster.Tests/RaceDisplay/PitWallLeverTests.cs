using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Cli.RaceDisplay.Commands;
using PaddockMaster.Cli.RaceDisplay.Session;
using PaddockMaster.Core;

namespace PaddockMaster.Tests.RaceDisplay;

public sealed class PitWallLeverTests
{
    private static readonly Guid TeamId = Guid.NewGuid();

    [Theory]
    [InlineData(1, "batt attack")]
    [InlineData(2, "fuel lean")]
    [InlineData(1, "attack")]
    [InlineData(2, "defend")]
    [InlineData(1, "orders hold")]
    [InlineData(1, "pace tyresave")]
    [InlineData(2, "pace fuelsave")]
    public void PitWallCallsAreQueuedForTheNextSector(int car, string input)
    {
        RaceSimulationSession session = CreateSession();
        var controller = new PitWallCommandController(session);
        Assert.True(controller.SelectCar(car, availableCars: 2));

        CommandProcessingResult result = controller.Process(input);

        Assert.True(result.ParseResult.Succeeded, result.ParseResult.Error);
        Assert.Equal(RaceCommandSubmissionStatus.Queued, result.Submission!.Status);
        Assert.Equal(1, result.Submission.AppliesOnLap);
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
        Assert.Equal("Attack", car.BatteryDeploymentMode);
        Assert.True(car.BatteryChargePercent < 100);
        Assert.Equal("attack", car.Orders);
        Assert.True(car.TyreWearPercent > 0);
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
