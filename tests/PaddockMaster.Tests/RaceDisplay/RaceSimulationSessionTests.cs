using PaddockMaster.Cli.RaceDisplay.Commentary;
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
        RaceEntry[] entries = HarnessRaceEntryBuilder.CreateBalancedGrid(123)
            .Select(entry => entry.TeamName == playerTeamName
                ? entry with { Reliability = 100 }
                : entry)
            .ToArray();
        var simulation = new RaceSimulation(entries, 2, 123);
        simulation.RunQualifying();
        simulation.Start();
        var session = new RaceSimulationSession(
            simulation,
            playerTeamId,
            playerTeamName,
            new[] { entries.Single(entry => entry.TeamName == playerTeamName).DriverName! });

        RaceView initial = session.GetView(playerTeamId);
        Assert.Equal(0, initial.CurrentLap);
        RaceTimingRow[] initialRows = initial.TimingRows!.ToArray();
        Assert.Equal(20, initialRows.Length);
        Assert.Null(initial.Classification);
        Assert.Contains(
            initialRows,
            row => row.IsPlayerCar && row.TotalTime == "0:00.000");
        OwnCarView ownCar = Assert.Single(initial.OwnCars!);
        Assert.Equal(TyreCompound.Medium, ownCar.TyreCompound);
        Assert.Equal(100d, ownCar.FuelMassKg);
        Assert.NotNull(ownCar.FuelLapsRemaining);
        Assert.Equal("Neutral", ownCar.PaceMode);
        Assert.True(initial.Strategy!.PitWindow!.IsExact);
        Assert.NotNull(initial.Strategy.TimeLostIfPittingNow);
        Assert.False(string.IsNullOrWhiteSpace(initial.Strategy.Recommendation));
        Assert.True(initial.OnGrid);
        Assert.NotEmpty(initial.Strategy.Plans!);
        Assert.Null(initial.Telemetry!.SectorDeltas);
        Assert.Null(initialRows.First(row => !row.IsPlayerCar).PaceMode);
        Assert.NotNull(initialRows.First(row => !row.IsPlayerCar).TotalTime);
        RaceCarSnapshot rivalSnapshot = simulation
            .GetSnapshot(playerTeamName)
            .Cars!
            .First(car => car.TeamName != playerTeamName);
        Assert.Null(rivalSnapshot.FuelMassKg);
        Assert.Null(rivalSnapshot.FuelLapsRemaining);
        Assert.True(initial.RaceTime.HasValue);

        StepLap(session);
        RaceView oneLap = session.GetView(playerTeamId);
        Assert.Equal(1, oneLap.CurrentLap);
        RaceTimingRow ownRow = oneLap.TimingRows!.Single(row => row.IsPlayerCar);
        Assert.NotNull(ownRow.LastLap);
        Assert.NotNull(ownRow.BestLap);
        Assert.NotNull(oneLap.Telemetry!.LatestSample!.LapTimeSeconds);
        Assert.False(oneLap.OnGrid);
        Assert.NotEmpty(oneLap.Telemetry.Lap!);

        StepLap(session);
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

        StepLap(session);

        Assert.Contains(session.DrainEvents(), raceEvent => raceEvent is LapCompletedEvent);
    }

    [Fact]
    public void PaceCommandIsQueuedAndAppliedToSelectedPlayerCar()
    {
        const string playerTeamName = "Team 1";
        RaceEntry[] entries = HarnessRaceEntryBuilder.CreateBalancedGrid(789)
            .Select(entry => entry.TeamName == playerTeamName
                ? entry with { Reliability = 100 }
                : entry)
            .ToArray();
        var simulation = new RaceSimulation(
            entries,
            2,
            789);
        simulation.RunQualifying();
        simulation.Start();
        Guid playerTeamId = Guid.NewGuid();
        var session = new RaceSimulationSession(
            simulation,
            playerTeamId,
            playerTeamName,
            new[] { entries.Single(entry => entry.TeamName == playerTeamName).DriverName! });

        RaceCommandSubmission submission = session.Submit(
            new SetPaceCommand(1, PitWallPaceMode.Push));

        Assert.Equal(RaceCommandSubmissionStatus.Queued, submission.Status);
        Assert.Equal(1, submission.AppliesAtTick);
        Assert.Single(session.CommandHistory);

        StepLap(session);

        OwnCarView ownCar = Assert.Single(session.GetView(playerTeamId).OwnCars!);
        Assert.Equal("Push", ownCar.PaceMode);
    }

    [Fact]
    public void FuelStrategyRadioOffersActionsThatQueueRealRaceCommands()
    {
        const string playerTeamName = "Team 1";
        const int seed = 78;
        RaceEntry[] entries = HarnessRaceEntryBuilder.CreateBalancedGrid(seed).ToArray();
        RaceEntry playerEntry = entries.Single(entry => entry.TeamName == playerTeamName);
        Guid playerTeamId = Guid.NewGuid();
        var simulation = new RaceSimulation(entries, 40, seed);
        simulation.RunQualifying();
        simulation.Start();
        PlanAStopOutOfReach(simulation, playerEntry);
        var session = new RaceSimulationSession(
            simulation,
            playerTeamId,
            playerTeamName,
            new[] { playerEntry.DriverName! });

        RaceView initial = session.GetView(playerTeamId);

        RadioMessageView message = Assert.Single(initial.Radio!.Messages);
        Assert.Equal(RadioMessageType.Engineer, message.Type);
        Assert.Contains("Fuel range", message.Text, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(
            message.QuickOptions!,
            option => option.StartsWith("Box this lap", StringComparison.Ordinal));
        Assert.Contains("Save pace", message.QuickOptions!);
        Assert.Contains("Stay out", message.QuickOptions!);
        Assert.Contains("the fuel will not last", initial.Strategy!.Recommendation);

        RaceCommandSubmission submission = session.Submit(
            new ReplyToRadioCommand(1, 2));
        Assert.Equal(RaceCommandSubmissionStatus.Queued, submission.Status);
        Assert.Equal(1, submission.AppliesAtTick);

        StepLap(session);

        Assert.Equal(
            "Conserve",
            Assert.Single(session.GetView(playerTeamId).OwnCars!).PaceMode);
        RadioMessageView[] history = session.GetView(playerTeamId).Radio!.Messages.ToArray();
        Assert.NotEmpty(history);
        // Standard pace would be quicker, and leave the car short of its stop again.
        Assert.DoesNotContain(history, message => message.NeedsReply);
        session.Submit(new CancelPitCallCommand(1));
        StepLap(session);
        RadioMessageView nextAdvice = Assert.Single(
            session.GetView(playerTeamId).Radio!.Messages.Where(message => message.NeedsReply));
        Assert.StartsWith("Back to standard pace?", nextAdvice.Text);
        Assert.Contains("Standard pace", nextAdvice.QuickOptions!);
    }

    [Fact]
    public void RadioBoxReplySchedulesAndExecutesAPitStop()
    {
        const string playerTeamName = "Team 1";
        const int seed = 79;
        RaceEntry[] entries = HarnessRaceEntryBuilder.CreateBalancedGrid(seed).ToArray();
        RaceEntry playerEntry = entries.Single(entry => entry.TeamName == playerTeamName);
        Guid playerTeamId = Guid.NewGuid();
        var simulation = new RaceSimulation(entries, 40, seed);
        simulation.RunQualifying();
        simulation.Start();
        PlanAStopOutOfReach(simulation, playerEntry);
        var session = new RaceSimulationSession(
            simulation,
            playerTeamId,
            playerTeamName,
            new[] { playerEntry.DriverName! });

        RaceCommandSubmission submission = session.Submit(
            new ReplyToRadioCommand(1, 1));

        Assert.Equal(RaceCommandSubmissionStatus.Queued, submission.Status);
        Assert.Contains(session.CommandHistory, command =>
            command.Command is PitCommand &&
            command.ApplyAtTick == 1);
        StepLap(session);
        RaceCarSnapshot playerCar = simulation.GetSnapshot(playerTeamName)
            .Cars!.Single(car => car.TeamName == playerTeamName);
        Assert.Equal(1, playerCar.PitStops);
        Assert.Contains(session.DrainEvents(), raceEvent => raceEvent is PitCompletedEvent);
        Assert.Contains(
            session.GetView(playerTeamId).Radio!.Messages,
            message => message.Type == RadioMessageType.Driver &&
                message.Text.StartsWith("Box complete", StringComparison.Ordinal));
    }

    [Fact]
    public void ScheduledCommandsReplayToTheSameRaceResults()
    {
        const string playerTeamName = "Team 1";
        const int seed = 321;
        RaceEntry[] entries = HarnessRaceEntryBuilder.CreateBalancedGrid(seed)
            .Select(entry => entry.TeamName == playerTeamName
                ? entry with { Reliability = 100 }
                : entry)
            .ToArray();
        RaceSimulation liveSimulation = new(entries, 4, seed);
        liveSimulation.RunQualifying();
        liveSimulation.Start();
        var session = new RaceSimulationSession(
            liveSimulation,
            Guid.NewGuid(),
            playerTeamName,
            new[] { entries.Single(entry => entry.TeamName == playerTeamName).DriverName! });

        Assert.Equal(
            RaceCommandSubmissionStatus.Queued,
            session.Submit(new SetPaceCommand(1, PitWallPaceMode.Push)).Status);
        StepLap(session);
        Assert.Equal(
            RaceCommandSubmissionStatus.Queued,
            session.Submit(new PitCallCommand(1, 1, PitWallTyre.Hard)).Status);
        StepLap(session);
        StepLap(session);
        StepLap(session);

        RaceSimulation replay = new(entries, 4, seed);
        replay.RunQualifying();
        replay.Start();
        replay.ReplayScheduled(session.CommandHistory);

        Assert.Equal(liveSimulation.GetResults(), replay.GetResults());
        Assert.Equal(
            new[] { 1, 7 },
            session.CommandHistory.Select(command => command.ApplyAtTick).ToArray());
    }

    [Fact]
    public void PitCallNowBoxesAtTheEndOfTheLapInProgress()
    {
        const string playerTeamName = "Team 1";
        const int seed = 321;
        RaceEntry[] entries = HarnessRaceEntryBuilder.CreateBalancedGrid(seed)
            .Select(entry => entry.TeamName == playerTeamName
                ? entry with { Reliability = 100 }
                : entry)
            .ToArray();
        var simulation = new RaceSimulation(entries, 4, seed);
        simulation.RunQualifying();
        simulation.Start();
        Guid playerTeamId = Guid.NewGuid();
        var session = new RaceSimulationSession(
            simulation,
            playerTeamId,
            playerTeamName,
            new[] { entries.Single(entry => entry.TeamName == playerTeamName).DriverName! });
        session.Step();
        session.Step();
        Assert.Equal(3, session.GetView(playerTeamId).CurrentSector);

        // Called while the car is in sector 3 of lap 1: it still makes this lap.
        RaceCommandSubmission submission = session.Submit(
            new PitCallCommand(1, 0, PitWallTyre.Soft));

        Assert.Equal(RaceCommandSubmissionStatus.Queued, submission.Status);
        Assert.Equal(3, submission.AppliesAtTick);
        Assert.Equal(1, submission.AppliesOnLap);
        session.Step();
        Assert.Contains(session.DrainEvents(), raceEvent => raceEvent is PitCompletedEvent);
        RaceView view = session.GetView(playerTeamId);
        Assert.Equal(1, view.CurrentLap);
        Assert.Equal(1, view.CurrentSector);
    }

    [Fact]
    public void NoStopIsCalledForTheLastLapWhereItWouldBeServedAtTheFlag()
    {
        const string playerTeamName = "Team 1";
        const int seed = 321;
        RaceEntry[] entries = HarnessRaceEntryBuilder.CreateBalancedGrid(seed)
            .Select(entry => entry.TeamName == playerTeamName
                ? entry with { Reliability = 100 }
                : entry)
            .ToArray();
        var simulation = new RaceSimulation(entries, 3, seed);
        simulation.RunQualifying();
        simulation.Start();
        var session = new RaceSimulationSession(
            simulation,
            Guid.NewGuid(),
            playerTeamName,
            new[] { entries.Single(entry => entry.TeamName == playerTeamName).DriverName! });

        // On lap 1 of 3: a stop next lap is fine, a stop on the last lap is not.
        RaceCommandSubmission inTwo = session.Submit(new PitCallCommand(1, 2, PitWallTyre.Soft));
        Assert.Equal(RaceCommandSubmissionStatus.Rejected, inTwo.Status);
        Assert.Contains("last lap", inTwo.Reason);
        Assert.Equal(
            RaceCommandSubmissionStatus.Queued,
            session.Submit(new PitCallCommand(1, 1, PitWallTyre.Soft)).Status);

        for (int sector = 0; sector < 2 * RaceSimulation.SectorsPerLap; sector++)
        {
            session.Step();
        }

        RaceCommandSubmission now = session.Submit(new PitCallCommand(1, 0, PitWallTyre.Soft));
        Assert.Equal(RaceCommandSubmissionStatus.Rejected, now.Status);
        Assert.Contains("last lap", now.Reason);
    }

    [Fact]
    public void CarPanelsFollowTheSelectedCar()
    {
        const int seed = 55;
        RaceEntry[] entries = HarnessRaceEntryBuilder.CreateBalancedGrid(seed)
            .Select(entry => entry with { Reliability = 100 })
            .ToArray();
        // Give Team 1 a second car so the player has two drivers.
        entries[1] = entries[1] with { TeamName = "Team 1", DriverName = "Second Driver" };
        string[] drivers = { entries[0].DriverName!, "Second Driver" };
        var simulation = new RaceSimulation(entries, 5, seed);
        simulation.RunQualifying();
        simulation.Start();
        Guid playerTeamId = Guid.NewGuid();
        var session = new RaceSimulationSession(simulation, playerTeamId, "Team 1", drivers);
        session.Submit(new SetPaceCommand(2, PitWallPaceMode.Push));
        StepLap(session);

        RaceView carOne = session.GetView(playerTeamId, 1);
        RaceView carTwo = session.GetView(playerTeamId, 2);

        Assert.Equal(new int?[] { 1, 2 }, carOne.OwnCars!.Select(car => car.CarNumber));
        Assert.Equal(drivers, carOne.OwnCars!.Select(car => car.DriverName));
        Assert.Equal("Push", carTwo.OwnCars![1].PaceMode);
        Assert.NotEqual(
            carOne.Telemetry!.LatestSample!.ThrottlePercent,
            carTwo.Telemetry!.LatestSample!.ThrottlePercent);
        Assert.Equal(96, carTwo.Telemetry.LatestSample.ThrottlePercent);
    }

    [Fact]
    public void GetViewIsReadOnly()
    {
        (RaceSimulationSession session, Guid teamId) = CreateFuelShortSession();
        session.Step();

        RaceView first = session.GetView(teamId);
        RaceView second = session.GetView(teamId, 1);

        Assert.True(first.Radio!.UnreadCount > 0);
        Assert.Equal(first.Radio.UnreadCount, second.Radio!.UnreadCount);
        Assert.Equal(first.Radio.Messages, second.Radio.Messages);
        Assert.Equal(first.Commentary, second.Commentary);
        Assert.True(Assert.Single(session.CommandHistory).Command is PitCommand { Plan: StopPlan.Planned });
    }

    [Fact]
    public void RadioAndCommentaryFollowTheRaceWithoutDrainingEvents()
    {
        (RaceSimulationSession session, Guid teamId) = CreateFuelShortSession(
            CommentaryService.Load(
                Path.Combine(AppContext.BaseDirectory, "content", "commentary.json"),
                seed: 7));
        Assert.Equal(
            RaceCommandSubmissionStatus.Queued,
            session.Submit(new ReplyToRadioCommand(1, 1)).Status);

        StepLap(session);

        RaceView view = session.GetView(teamId);
        Assert.Contains(view.Radio!.Messages, message =>
            message.Text.StartsWith("Box complete", StringComparison.Ordinal));
        Assert.NotEmpty(view.Commentary!);
    }

    [Fact]
    public void RadioMessagesStopBeingNewAfterALapButAQuestionStaysOpen()
    {
        (RaceSimulationSession session, Guid teamId) = CreateFuelShortSession();
        RadioMessageView question = Assert.Single(session.GetView(teamId).Radio!.Messages);
        Assert.True(question.NeedsReply);
        session.Submit(new SetBatteryCommand(1, BatteryDeploymentMode.Harvest));
        RadioMessageView note = session.GetView(teamId).Radio!.Messages[^1];
        Assert.True(note.IsUnread);

        StepLap(session);

        RadioMessageView[] later = session.GetView(teamId).Radio!.Messages.ToArray();
        Assert.False(later.First(message => message.Text == note.Text).IsUnread);
        Assert.True(later.First(message => message.Text == question.Text).IsUnread);
    }

    [Fact]
    public void AnsweredRadioCallsAreNotNew()
    {
        (RaceSimulationSession session, Guid teamId) = CreateFuelShortSession();

        session.Submit(new ReplyToRadioCommand(1, 3));

        RadioMessageView answered = session.GetView(teamId).Radio!.Messages[0];
        Assert.False(answered.NeedsReply);
        Assert.False(answered.IsUnread);
    }

    private static (RaceSimulationSession Session, Guid TeamId) CreateFuelShortSession(
        CommentaryService? commentary = null)
    {
        // The planned stop is further than the tank goes, so the engineer raises
        // a reply-needed call at the start.
        const string playerTeamName = "Team 1";
        RaceEntry[] entries = HarnessRaceEntryBuilder.CreateBalancedGrid(78)
            .Select(entry => entry with { Reliability = 100 })
            .ToArray();
        var simulation = new RaceSimulation(entries, 40, 78);
        simulation.RunQualifying();
        simulation.Start();
        PlanAStopOutOfReach(simulation, entries.Single(entry => entry.TeamName == playerTeamName));
        Guid teamId = Guid.NewGuid();
        var session = new RaceSimulationSession(
            simulation,
            teamId,
            playerTeamName,
            new[] { entries.Single(entry => entry.TeamName == playerTeamName).DriverName! },
            commentary);
        return (session, teamId);
    }

    private static void PlanAStopOutOfReach(RaceSimulation race, RaceEntry car) => race.QueueCommand(
        new PitCommand(TyreCompound.Hard, car.TeamName, car.DriverName, StopPlan.Planned),
        (race.LapCount - 2) * RaceSimulation.SectorsPerLap + 1);

    private static void StepLap(RaceSimulationSession session)
    {
        for (int sector = 0; sector < RaceSimulation.SectorsPerLap; sector++)
        {
            session.Step();
        }
    }
}
