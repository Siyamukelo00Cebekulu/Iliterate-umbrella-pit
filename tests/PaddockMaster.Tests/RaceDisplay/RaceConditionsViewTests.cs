using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Cli.RaceDisplay.Commands;
using PaddockMaster.Cli.RaceDisplay.Layouts;
using PaddockMaster.Cli.RaceDisplay.Session;
using PaddockMaster.Core;
using Spectre.Console.Testing;

namespace PaddockMaster.Tests.RaceDisplay;

public sealed class RaceConditionsViewTests
{
    private static readonly Guid TeamId = Guid.NewGuid();
    private const string Player = "Northstar";

    [Fact]
    public void QuitMustBeTypedInFull()
    {
        Assert.IsType<QuitRaceCommand>(CommandParser.Parse("quit").Command);
        Assert.IsType<QuitRaceCommand>(CommandParser.Parse("QUIT").Command);
        Assert.False(CommandParser.Parse("qu").Succeeded);
        Assert.False(CommandParser.Parse("quit now").Succeeded);
    }

    [Fact]
    public void QuitAsksForConfirmationAndAnyOtherCommandCancelsIt()
    {
        var controller = new PitWallCommandController(CreateSession());

        CommandProcessingResult first = controller.Process("quit");
        Assert.Contains("Press Y to leave, N to stay", first.Feedback);
        Assert.False(controller.QuitRequested);

        controller.Process("pace push");
        controller.Process("quit");
        Assert.False(controller.QuitRequested);

        controller.Process("quit");
        Assert.True(controller.QuitRequested);
    }

    [Fact]
    public void RetiringFromTheSessionFinishesTheRaceWithBothCarsOut()
    {
        RaceSimulationSession session = CreateSession();
        for (int tick = 0; tick < 5; tick++)
        {
            session.Step();
        }

        session.RetirePlayerCarsAndFinish();

        Assert.True(session.IsFinished);
        Assert.All(
            session.Simulation.GetResults().Where(result => result.TeamName == Player),
            result => Assert.Equal("Retired", result.Status));
        Assert.Contains(session.CommandHistory, command => command.Command is RetireCarCommand);
    }

    [Fact]
    public void InterAndWetPitCallsAreAccepted()
    {
        RaceSimulationSession session = CreateSession();

        RaceCommandSubmission inter = session.Submit(new PitCallCommand(1, 0, PitWallTyre.Intermediate));
        RaceCommandSubmission wet = session.Submit(new PitCallCommand(2, 1, PitWallTyre.Wet));

        Assert.Equal(RaceCommandSubmissionStatus.Queued, inter.Status);
        Assert.Equal(RaceCommandSubmissionStatus.Queued, wet.Status);
    }

    [Fact]
    public void RainShowsInTheWeatherPanelAndTheEngineerCallsForTyres()
    {
        double[] rain = new double[] { 0 }.Concat(Enumerable.Repeat(0.9, 9)).ToArray();
        RaceSimulationSession session = CreateSession(
            new RaceSettings(true, false, true, new[] { Player }, rain));
        for (int tick = 0; tick < 9; tick++)
        {
            session.Step();
        }

        RaceView view = session.GetView(TeamId, 1);
        Assert.Equal(TrackWetness.Wet, view.Weather!.Wetness);
        Assert.Contains("wets", view.Weather.EngineerAdvice);
        Assert.Contains(view.RaceControl!.Messages, message =>
            message.Type == RaceControlMessageType.WeatherChanged);
        RadioMessageView call = view.Radio!.Messages.Last(message => message.NeedsReply);
        Assert.Contains("Box this lap (Wet)", call.QuickOptions!);

        CommandProcessingResult reply = new PitWallCommandController(session).Process("radio 1");
        Assert.True(reply.Succeeded, reply.Feedback);
        Assert.Contains(session.CommandHistory, command =>
            command.Command is PitCommand { Tyre: TyreCompound.Wet });
    }

    [Fact]
    public void ARadioReplyGoesToTheCarThatAskedWhicheverIsSelected()
    {
        double[] rain = new double[] { 0 }.Concat(Enumerable.Repeat(0.9, 9)).ToArray();
        RaceSimulationSession session = CreateSession(
            new RaceSettings(true, false, true, new[] { Player }, rain));
        for (int tick = 0; tick < 9; tick++)
        {
            session.Step();
        }

        var controller = new PitWallCommandController(session);
        bool Asks(string driver) => session.GetView(TeamId, 1).Radio!.Messages
            .Any(message => message.NeedsReply && message.Recipient == driver);
        if (Asks("Driver A") && Asks("Driver B"))
        {
            // Both drivers asked: answer car 1, so only car 2 is still waiting.
            Assert.True(controller.Process("radio 1").Succeeded, controller.Feedback);
        }

        int asking = Asks("Driver A") ? 1 : 2;
        int quiet = 3 - asking;
        Assert.True(controller.SelectCar(quiet, availableCars: 2));

        var console = new TestConsole().Width(80).Height(24);
        console.Write(new PitWallScreenRenderer(new Theme()).Build(
            session.GetView(TeamId, quiet), 80, 24, 1, PitWallScreenFocus.PitWall));
        CommandProcessingResult reply = controller.Process("radio 1");

        Assert.Contains(" Y  Box this lap", console.Output);
        Assert.True(reply.Succeeded, reply.Feedback);
        Assert.StartsWith(asking == 1 ? "Driver A:" : "Driver B:", reply.Feedback);
        Assert.True(controller.HasPitCall(asking));
    }

    [Fact]
    public void SafetyCarShowsAsAFlagAndOffersACheapStop()
    {
        for (int seed = 0; seed < 200; seed++)
        {
            RaceSimulationSession session = CreateSession(
                new RaceSettings(false, true, false, new[] { Player }),
                seed);
            session.Simulation.QueueCommand(new RetireCarCommand("Team 20"), 13);
            for (int tick = 0; tick < 13; tick++)
            {
                session.Step();
            }

            if (session.Simulation.Flag != TrackFlag.SafetyCar)
            {
                continue;
            }

            RaceView view = session.GetView(TeamId, 1);
            Assert.Equal(RaceFlagState.SafetyCar, view.Flag);
            Assert.Equal(RaceSessionPhase.SafetyCar, view.Phase);
            Assert.Equal("11s", view.Strategy!.SafetyCarPitTimeSaved!.Value);
            Assert.Contains(view.RaceControl!.Messages, message =>
                message.Type == RaceControlMessageType.SafetyCarDeployed);
            Assert.Contains(view.Radio!.Messages, message =>
                message.NeedsReply && message.Text.Contains("Safety car"));
            return;
        }

        Assert.Fail("No seed brought out a safety car.");
    }

    private static RaceSimulationSession CreateSession(RaceSettings? settings = null, int seed = 9)
    {
        RaceEntry[] grid = Enumerable.Range(1, 20)
            .Select(index => new RaceEntry($"Team {index}", 70, 70, 100, 70, DriverName: $"Rival {index}"))
            .ToArray();
        grid[4] = new RaceEntry(Player, 70, 70, 100, 72, DriverName: "Driver A");
        grid[5] = new RaceEntry(Player, 70, 70, 100, 71, DriverName: "Driver B");
        var simulation = new RaceSimulation(grid, 10, seed, settings: settings);
        simulation.RunQualifying();
        simulation.Start();
        return new RaceSimulationSession(simulation, TeamId, Player, new[] { "Driver A", "Driver B" });
    }
}
