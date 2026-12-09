using PaddockMaster.Cli.RaceDisplay.Commands;
using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Cli.RaceDisplay.Session;
using PaddockMaster.Core;

namespace PaddockMaster.Tests.RaceDisplay;

public sealed class RaceSimulationSessionTests
{
    [Fact]
    public void LiveViewUpdatesAndShowsClassificationAtFinish()
    {
        Guid playerTeamId = Guid.NewGuid();
        const string playerTeamName = "Team 1";
        var simulation = new RaceSimulation(
            HarnessRaceEntryBuilder.CreateBalancedGrid(123),
            2,
            123);
        simulation.RunQualifying();
        simulation.Start();
        var session = new RaceSimulationSession(
            simulation,
            playerTeamId,
            playerTeamName);

        RaceView initial = session.GetView(playerTeamId);
        Assert.Equal(0, initial.CurrentLap);
        Assert.Equal(20, initial.TimingRows!.Count);
        Assert.Null(initial.Classification);
        Assert.Contains(
            initial.TimingRows,
            row => row.IsPlayerCar && row.TotalTime == "0.000s");

        session.Step();
        Assert.Equal(1, session.GetView(playerTeamId).CurrentLap);

        session.Step();
        RaceView finished = session.GetView(playerTeamId);
        Assert.Equal(RaceSessionPhase.Finished, finished.Phase);
        Assert.Equal(20, finished.Classification!.Count);
        Assert.Equal(
            simulation.GetResults()
                .Select(result => (double?)result.TotalTime)
                .ToArray(),
            finished.Classification
                .Select(result => result.TotalTimeSeconds)
                .ToArray());
        Assert.True(session.IsFinished);
    }

    [Fact]
    public void DrainEventsReturnsOnlyEventsNotPreviouslyDrained()
    {
        var simulation = new RaceSimulation(
            HarnessRaceEntryBuilder.CreateBalancedGrid(456),
            2,
            456);
        simulation.RunQualifying();
        simulation.Start();
        var session = new RaceSimulationSession(
            simulation,
            Guid.NewGuid(),
            "Demo");

        Assert.Single(session.DrainEvents());
        Assert.Empty(session.DrainEvents());

        session.Step();

        Assert.Contains(session.DrainEvents(), raceEvent => raceEvent is LapCompletedEvent);
    }

    [Fact]
    public void RaceCommandsAreExplicitlyRejectedByDisplayAdapter()
    {
        var simulation = new RaceSimulation(
            HarnessRaceEntryBuilder.CreateBalancedGrid(789),
            2,
            789);
        simulation.RunQualifying();
        simulation.Start();
        var session = new RaceSimulationSession(
            simulation,
            Guid.NewGuid(),
            "Demo");

        RaceCommandSubmission submission = session.Submit(
            new SetPaceCommand(1, PitWallPaceMode.Push));

        Assert.Equal(RaceCommandSubmissionStatus.Rejected, submission.Status);
        Assert.NotNull(submission.Reason);
    }
}
