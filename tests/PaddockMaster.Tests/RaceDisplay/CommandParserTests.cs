using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Cli.RaceDisplay.Commands;
using PaddockMaster.Cli.RaceDisplay.Session;
using PaddockMaster.Core;

namespace PaddockMaster.Tests.RaceDisplay;

public sealed class CommandParserTests
{
    [Theory]
    [InlineData("pit now soft")]
    [InlineData("pi in 3 h")]
    [InlineData("pit cancel")]
    [InlineData("pace push")]
    [InlineData("pa tyresave")]
    [InlineData("batt balanced")]
    [InlineData("fuel rich")]
    [InlineData("attack")]
    [InlineData("defend")]
    [InlineData("orders letthrough")]
    [InlineData("radio 3")]
    [InlineData("speed 8")]
    [InlineData("skip")]
    public void ParsedCommandCanBeSubmittedToSession(string input)
    {
        var session = new FakeRaceSession();
        CommandParseResult parsed = CommandParser.Parse(input);

        Assert.True(parsed.Succeeded, parsed.Error);
        Assert.NotNull(parsed.Command);
        RaceCommandSubmission submission = session.Submit(parsed.Command);

        Assert.Same(parsed.Command, session.SubmittedCommand);
        Assert.Equal(RaceCommandSubmissionStatus.Queued, submission.Status);
        string answer = CommandFeedback.Format(parsed.Command, submission);
        Assert.EndsWith(".", answer);
        Assert.NotEqual("Done.", answer);
    }

    [Fact]
    public void ParserAcceptsCaseInsensitiveUnambiguousPrefixes()
    {
        CommandParseResult parsed = CommandParser.Parse("PaCe PuS");

        Assert.Equal(new SetPaceCommand(null, PitWallPaceMode.Push), parsed.Command);
    }

    [Theory]
    [InlineData("p", "Ambiguous")]
    [InlineData("s", "Ambiguous")]
    [InlineData("pace 3 push", "one pace mode")]
    [InlineData("radio 0", "positive option")]
    [InlineData("attack now", "does not take arguments")]
    [InlineData("pit in zero hard", "positive whole number")]
    [InlineData("speed 3", "Unsupported race speed")]
    [InlineData("pace", "mode is missing")]
    [InlineData("unknown", "Unknown option")]
    public void ParserReturnsUsefulErrorsInsteadOfThrowing(string input, string expectedError)
    {
        CommandParseResult parsed = CommandParser.Parse(input);

        Assert.False(parsed.Succeeded);
        Assert.Contains(expectedError, parsed.Error, StringComparison.OrdinalIgnoreCase);
        Assert.NotNull(parsed.Hint);
        Assert.Contains("INVALID:", CommandFeedback.Format(parsed));
    }

    [Theory]
    [InlineData("pit 1 now soft")]
    [InlineData("pit 2 in 3 hard")]
    [InlineData("pit cancel 1")]
    [InlineData("pace 2 push")]
    [InlineData("batt 1 attack")]
    [InlineData("fuel 2 lean")]
    [InlineData("attack 1")]
    [InlineData("defend 2")]
    [InlineData("radio 1 2")]
    public void TheOldCarNumberSyntaxSaysHowToPickTheCar(string input)
    {
        CommandParseResult parsed = CommandParser.Parse(input);

        Assert.False(parsed.Succeeded);
        Assert.Equal("Commands no longer take a car number.", parsed.Error);
        Assert.Contains("Press 1 or 2", parsed.Hint);
    }

    [Theory]
    [InlineData('1', RaceHotkeyAction.SelectCarOne)]
    [InlineData('2', RaceHotkeyAction.SelectCarTwo)]
    [InlineData('+', RaceHotkeyAction.IncreasePace)]
    [InlineData('=', RaceHotkeyAction.IncreasePace)]
    [InlineData('-', RaceHotkeyAction.DecreasePace)]
    [InlineData(' ', RaceHotkeyAction.TogglePause)]
    [InlineData('p', RaceHotkeyAction.Unknown)]
    [InlineData('s', RaceHotkeyAction.Unknown)]
    [InlineData('q', RaceHotkeyAction.Unknown)]
    [InlineData('y', RaceHotkeyAction.AnswerYes)]
    [InlineData('N', RaceHotkeyAction.AnswerNo)]
    public void HotkeyMapRecognizesRaceActions(char key, RaceHotkeyAction expected)
    {
        Assert.Equal(
            expected,
            HotkeyMap.Map(new ConsoleKeyInfo(key, ConsoleKey.NoName, false, false, false)));
    }

    [Theory]
    [InlineData(ConsoleKey.F1, RaceHotkeyAction.FocusMap)]
    [InlineData(ConsoleKey.F2, RaceHotkeyAction.FocusPitWall)]
    [InlineData(ConsoleKey.F3, RaceHotkeyAction.SwitchCamera)]
    [InlineData(ConsoleKey.F4, RaceHotkeyAction.Unknown)]
    [InlineData(ConsoleKey.F5, RaceHotkeyAction.Unknown)]
    [InlineData(ConsoleKey.F6, RaceHotkeyAction.TogglePause)]
    [InlineData(ConsoleKey.F7, RaceHotkeyAction.Unknown)]
    [InlineData(ConsoleKey.Tab, RaceHotkeyAction.SwitchFocus)]
    public void HotkeyMapRecognizesFocusKeys(ConsoleKey key, RaceHotkeyAction expected)
    {
        Assert.Equal(
            expected,
            HotkeyMap.Map(new ConsoleKeyInfo('\0', key, false, false, false)));
    }

    [Fact]
    public void FeedbackAndPendingPitCallAreFormattedForTheStatusLine()
    {
        Assert.Equal(
            "Leila Novak: push pace.",
            CommandFeedback.Format(new SetPaceCommand(1, PitWallPaceMode.Push), new RaceCommandSubmission(
                RaceCommandSubmissionStatus.Accepted,
                DriverName: "Leila Novak")));
        Assert.Equal(
            "REJECTED: pit entry already passed",
            CommandFeedback.Format(new PitCallCommand(1, 0, null), new RaceCommandSubmission(
                RaceCommandSubmissionStatus.Rejected,
                Reason: "pit entry already passed")));
        Assert.Equal(
            "BOX IN 3 · HARD",
            CommandFeedback.PendingPit(new PitCallCommand(1, 3, PitWallTyre.Hard)));
        Assert.Equal(
            "BOX THIS LAP",
            CommandFeedback.PendingPit(new PitCallCommand(null, 0, null)));
        Assert.Equal(string.Empty, CommandFeedback.PendingPit(null));
    }

    [Fact]
    public void ControllerSubmitsCommandsTracksPendingPitAndHandlesSpeedLocally()
    {
        var session = new FakeRaceSession();
        var controller = new PitWallCommandController(session);

        CommandProcessingResult pit = controller.Process("pit in 3 hard");

        Assert.True(pit.Succeeded);
        Assert.Equal("Car 1: box in 3 laps, hard tyres.", controller.Feedback);
        Assert.Equal("CAR 1 BOX IN 3 · HARD", controller.PendingPitIndicator);
        Assert.Equal(new PitCallCommand(1, 3, PitWallTyre.Hard), session.SubmittedCommand);

        CommandProcessingResult speed = controller.Process("speed 4");

        Assert.True(speed.Succeeded);
        Assert.Equal(4, controller.SpeedMultiplier);
        Assert.Equal(
            new PitCallCommand(1, 3, PitWallTyre.Hard),
            session.SubmittedCommand);

        CommandProcessingResult cancel = controller.Process("pit cancel");

        Assert.True(cancel.Succeeded);
        Assert.Null(controller.PendingPitIndicator);
        Assert.Equal(new CancelPitCallCommand(1), session.SubmittedCommand);
    }

    [Theory]
    [InlineData("pause", true)]
    [InlineData("PAUSE", true)]
    [InlineData("resume", false)]
    public void PauseAndResumeMustBeTypedInFull(string input, bool paused)
    {
        CommandParseResult result = CommandParser.Parse(input);

        Assert.Equal(new SetPausedCommand(paused), result.Command);
        Assert.IsType<SetPaceCommand>(CommandParser.Parse("pa push").Command);
        Assert.False(CommandParser.Parse("pause now").Succeeded);
    }

    [Fact]
    public void ControllerPausesWithoutSubmittingToTheRaceSession()
    {
        var session = new FakeRaceSession();
        var controller = new PitWallCommandController(session);

        Assert.True(controller.Process("pause").Succeeded);
        Assert.True(controller.IsPaused);
        Assert.Null(session.SubmittedCommand);

        controller.Process("resume");
        Assert.False(controller.IsPaused);

        controller.TogglePause();
        Assert.True(controller.IsPaused);
        Assert.StartsWith("PAUSED", controller.Feedback);
    }

    [Theory]
    [InlineData("pit now soft", "PitCallCommand { CarNumber = 2")]
    [InlineData("pit cancel", "CancelPitCallCommand { CarNumber = 2")]
    [InlineData("pace push", "SetPaceCommand { CarNumber = 2")]
    [InlineData("batt attack", "SetBatteryCommand { CarNumber = 2")]
    [InlineData("fuel lean", "SetFuelMixCommand { CarNumber = 2")]
    [InlineData("attack", "BattleCommand { CarNumber = 2")]
    [InlineData("defend", "BattleCommand { CarNumber = 2")]
    [InlineData("radio 1", "ReplyToRadioCommand { CarNumber = 2")]
    public void CommandsGoToTheSelectedCar(string input, string expected)
    {
        var session = new FakeRaceSession();
        var controller = new PitWallCommandController(session);
        Assert.True(controller.SelectCar(2, availableCars: 2));

        controller.Process(input);

        Assert.StartsWith(expected, session.SubmittedCommand!.ToString());
    }

    [Fact]
    public void SelectingACarTheTeamDoesNotHaveIsRejected()
    {
        var controller = new PitWallCommandController(new FakeRaceSession());

        Assert.False(controller.SelectCar(2, availableCars: 1));

        Assert.Equal(1, controller.SelectedCar);
        Assert.Equal("REJECTED: Car 2 is not in this race.", controller.Feedback);
    }

    [Theory]
    [InlineData("Neutral", 1, PitWallPaceMode.Push)]
    [InlineData("Neutral", -1, PitWallPaceMode.Conserve)]
    [InlineData("Conserve", 1, PitWallPaceMode.Standard)]
    [InlineData("Push", -1, PitWallPaceMode.Standard)]
    public void StepPaceMovesTheSelectedCarOneStep(
        string current,
        int direction,
        PitWallPaceMode expected)
    {
        var session = new FakeRaceSession();
        var controller = new PitWallCommandController(session);
        controller.SelectCar(2, availableCars: 2);

        Assert.True(controller.StepPace(direction, current).Succeeded);

        Assert.Equal(new SetPaceCommand(2, expected), session.SubmittedCommand);
    }

    [Fact]
    public void StepPaceStopsAtTheEndsOfTheRange()
    {
        var session = new FakeRaceSession();
        var controller = new PitWallCommandController(session);

        Assert.False(controller.StepPace(1, "Push").Succeeded);

        Assert.Null(session.SubmittedCommand);
        Assert.Equal("REJECTED: Car 1 is already on push pace.", controller.Feedback);
    }

    [Theory]
    [InlineData("pit now hard", "J. Laurent: box this lap, hard tyres.")]
    [InlineData("pit now", "J. Laurent: box this lap.")]
    [InlineData("pit in 2 inter", "J. Laurent: box on lap 8, inters.")]
    [InlineData("pit cancel", "J. Laurent: pit call cancelled, staying out.")]
    [InlineData("pace push", "J. Laurent: push pace.")]
    [InlineData("batt attack", "J. Laurent: battery on attack.")]
    [InlineData("radio 2", "J. Laurent: staying out.")]
    [InlineData("speed 4", "Race speed 4x.")]
    public void AnOrderIsAnsweredWithTheOrderInPlainWords(string typed, string answer)
    {
        var controller = new PitWallCommandController(new FakeRaceSession
        {
            NextSubmission = new RaceCommandSubmission(
                RaceCommandSubmissionStatus.Queued,
                AppliesAtTick: 16,
                AppliesOnLap: 8,
                DriverName: "Jade Laurent")
        });

        Assert.Equal(answer, controller.Process(typed).Feedback);
    }

    [Fact]
    public void AnAnswerClearsAfterALapButTheQuitQuestionWaits()
    {
        var controller = new PitWallCommandController(new FakeRaceSession());
        controller.Process("pace push");
        controller.ExpireFeedback(10);
        controller.ExpireFeedback(10 + PitWallCommandController.FeedbackTicks - 1);
        Assert.NotNull(controller.Feedback);
        controller.ExpireFeedback(10 + PitWallCommandController.FeedbackTicks);
        Assert.Null(controller.Feedback);

        controller.Process("quit");
        controller.ExpireFeedback(20);
        controller.ExpireFeedback(60);
        Assert.Contains("Press Y to leave", controller.Feedback);
    }

    [Fact]
    public void OnlyAPitCallTheRaceHasNotTakenCanStillBeCancelled()
    {
        // The call is taken as sector 4 starts.
        var controller = new PitWallCommandController(new FakeRaceSession());
        controller.SelectCar(2, availableCars: 2);
        controller.Process("pit in 3 hard");

        Assert.Equal(2, controller.CarWithOpenPitCall(3));
        Assert.Null(controller.CarWithOpenPitCall(4));
        controller.Process("pit cancel");
        Assert.Null(controller.CarWithOpenPitCall(3));
    }

    [Fact]
    public void PendingPitCallsAreTrackedPerCar()
    {
        var session = new FakeRaceSession
        {
            NextSubmission = new RaceCommandSubmission(
                RaceCommandSubmissionStatus.Queued,
                AppliesOnLap: 5)
        };
        var controller = new PitWallCommandController(session);
        controller.Process("pit in 3 hard");
        session.NextSubmission = new RaceCommandSubmission(
            RaceCommandSubmissionStatus.Queued,
            AppliesOnLap: 2);
        controller.SelectCar(2, availableCars: 2);
        controller.Process("pit now soft");

        Assert.Equal(
            "CAR 1 BOX IN 3 · HARD  CAR 2 BOX THIS LAP · SOFT",
            controller.PendingPitIndicator);

        controller.UpdateCurrentLap(2);
        Assert.Equal("CAR 1 BOX IN 3 · HARD", controller.PendingPitIndicator);

        controller.SelectCar(1, availableCars: 2);
        controller.Process("pit cancel");
        Assert.Null(controller.PendingPitIndicator);
    }

    [Fact]
    public void AFastRaceSlowsOnceForTheLastLapAndThePlayerCanHurryItAgain()
    {
        var controller = new PitWallCommandController(new FakeRaceSession());
        controller.SetInitialSpeed(8);

        Assert.False(controller.SlowForFinalLap(completedLaps: 18, totalLaps: 20));
        Assert.Equal(8, controller.SpeedMultiplier);

        Assert.True(controller.SlowForFinalLap(completedLaps: 19, totalLaps: 20));
        Assert.Equal(PitWallCommandController.FinalLapSpeed, controller.SpeedMultiplier);
        Assert.Contains("LAST LAP", controller.Feedback);

        controller.Process("speed 8");
        Assert.False(controller.SlowForFinalLap(completedLaps: 19, totalLaps: 20));
        Assert.Equal(8, controller.SpeedMultiplier);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void ARaceAlreadySlowEnoughKeepsItsSpeedOnTheLastLap(int speed)
    {
        var controller = new PitWallCommandController(new FakeRaceSession());
        controller.SetInitialSpeed(speed);

        Assert.False(controller.SlowForFinalLap(completedLaps: 19, totalLaps: 20));
        Assert.Equal(speed, controller.SpeedMultiplier);
    }

    [Fact]
    public void ControllerClearsPendingPitIndicatorAfterItsScheduledLap()
    {
        var session = new FakeRaceSession();
        var controller = new PitWallCommandController(session);
        controller.Process("pit in 3 hard");

        controller.UpdateCurrentLap(3);
        Assert.Equal("CAR 1 BOX IN 3 · HARD", controller.PendingPitIndicator);

        controller.UpdateCurrentLap(4);
        Assert.Null(controller.PendingPitIndicator);
    }

    [Fact]
    public void RejectedPitCallDoesNotReplaceCurrentPendingCall()
    {
        var session = new FakeRaceSession
        {
            NextSubmission = new RaceCommandSubmission(
                RaceCommandSubmissionStatus.Queued,
                AppliesAtTick: 4)
        };
        var controller = new PitWallCommandController(session);
        controller.Process("pit in 3 hard");

        session.NextSubmission = new RaceCommandSubmission(
            RaceCommandSubmissionStatus.Rejected,
            Reason: "pit entry already passed");
        controller.SelectCar(2, availableCars: 2);
        CommandProcessingResult rejected = controller.Process("pit now soft");

        Assert.False(rejected.Succeeded);
        Assert.Equal("REJECTED: pit entry already passed", controller.Feedback);
        Assert.Equal("CAR 1 BOX IN 3 · HARD", controller.PendingPitIndicator);
    }

    private sealed class FakeRaceSession : IRaceSession
    {
        public PitWallCommand? SubmittedCommand { get; private set; }

        public RaceCommandSubmission NextSubmission { get; set; } =
            new(RaceCommandSubmissionStatus.Queued, AppliesAtTick: 4);

        public bool IsFinished => false;

        public RaceView GetView(Guid teamId)
        {
            _ = teamId;
            return new RaceView(
                0,
                20,
                TimeSpan.Zero,
                RaceSessionPhase.Racing,
                RaceFlagState.Green,
                true);
        }

        public IReadOnlyList<RaceEvent> DrainEvents()
        {
            return Array.Empty<RaceEvent>();
        }

        public RaceCommandSubmission Submit(PitWallCommand command)
        {
            SubmittedCommand = command;
            return NextSubmission;
        }

        public void Step()
        {
            throw new NotSupportedException();
        }
    }
}
