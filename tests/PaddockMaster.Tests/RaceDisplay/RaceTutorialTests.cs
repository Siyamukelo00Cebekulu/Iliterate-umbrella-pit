using PaddockMaster.Cli;
using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Cli.RaceDisplay.Layouts;
using PaddockMaster.Cli.RaceDisplay.Session;
using PaddockMaster.Cli.RaceDisplay.Tutorial;
using Spectre.Console.Testing;

namespace PaddockMaster.Tests.RaceDisplay;

public sealed class RaceTutorialTests
{
    private static TutorialSignals Signals(
        int ticks = 0,
        bool paused = false,
        int car = 1,
        PitWallScreenFocus focus = PitWallScreenFocus.Map,
        bool helpOpen = false,
        int speed = 1,
        int pace = 0,
        int pits = 0,
        int helps = 0,
        int speedOrders = 0,
        int secondCar = 0,
        int? openPit = null) =>
        new(ticks, paused, car, focus, helpOpen, speed, pace, pits, helps, speedOrders, secondCar, OpenPitCar: openPit);

    [Fact]
    public void TheFirstStepPausesTheRaceAndClosesWhenThePlayerResumes()
    {
        var tutorial = new RaceTutorial();

        Assert.True(tutorial.HoldsAt(0));
        Assert.Equal(TutorialRequest.Pause, tutorial.Update(Signals()));
        Assert.Equal("THE RACE", tutorial.Current!.Title);
        Assert.False(tutorial.HoldsAt(0));

        Assert.Equal(TutorialRequest.None, tutorial.Update(Signals(paused: true)));
        Assert.NotNull(tutorial.Current);

        Assert.Equal(TutorialRequest.None, tutorial.Update(Signals(paused: false)));
        Assert.Null(tutorial.Current);
    }

    [Fact]
    public void TheNextStepWaitsALapAndTheRaceHoldsForIt()
    {
        var tutorial = new RaceTutorial();
        tutorial.Update(Signals(paused: true));
        tutorial.Update(Signals(ticks: 0, paused: false));

        Assert.False(tutorial.HoldsAt(RaceTutorial.TicksBetweenSteps - 1));
        Assert.Equal(TutorialRequest.None, tutorial.Update(Signals(ticks: RaceTutorial.TicksBetweenSteps - 1)));
        Assert.Null(tutorial.Current);

        Assert.True(tutorial.HoldsAt(RaceTutorial.TicksBetweenSteps));
        Assert.Equal(TutorialRequest.Pause, tutorial.Update(Signals(ticks: RaceTutorial.TicksBetweenSteps)));
        Assert.Equal("YOUR CARS", tutorial.Current!.Title);
    }

    [Fact]
    public void AStepIsOnlyDoneWhenThePlayerDoesWhatItAsks()
    {
        var tutorial = new RaceTutorial(new[]
        {
            new TutorialStep("PACE", new[] { "Pace." }, "Press +.", (start, now) => now.PaceChanges > start.PaceChanges)
        });
        tutorial.Update(Signals(pace: 2));

        // Something else happens: the step stays.
        Assert.Equal(TutorialRequest.None, tutorial.Update(Signals(paused: true, pace: 2, car: 2)));
        Assert.NotNull(tutorial.Current);

        // The pace changes: the step closes and the race resumes.
        Assert.Equal(TutorialRequest.Resume, tutorial.Update(Signals(paused: true, pace: 3)));
        Assert.Null(tutorial.Current);
        Assert.True(tutorial.IsFinished);
        Assert.False(tutorial.HoldsAt(100));
    }

    [Fact]
    public void AStepThePlayerAlreadyDidIsPassedOverWithoutPausing()
    {
        var tutorial = new RaceTutorial(new[]
        {
            new TutorialStep("PACE", new[] { "Pace." }, "Press +.", (_, now) => now.PaceChanges > 0),
            new TutorialStep("SPEED", new[] { "Speed." }, "Type speed 4.", (_, now) => now.SpeedOrders > 0),
            new TutorialStep("TIMING", new[] { "Timing." }, "Press F2.", (_, now) => now.Focus == PitWallScreenFocus.PitWall)
        });

        // Pace and speed were set before their cards came up.
        Assert.Equal(TutorialRequest.Pause, tutorial.Update(Signals(pace: 1, speedOrders: 1)));
        Assert.Equal("TIMING", tutorial.Current!.Title);
        Assert.Equal(3, tutorial.StepNumber);
    }

    [Fact]
    public void ATutorialWhoseEveryStepIsDoneEndsWithoutHoldingTheRace()
    {
        var tutorial = new RaceTutorial(new[]
        {
            new TutorialStep("PACE", new[] { "Pace." }, "Press +.", (_, now) => now.PaceChanges > 0)
        });

        Assert.Equal(TutorialRequest.None, tutorial.Update(Signals(pace: 1)));
        Assert.Null(tutorial.Current);
        Assert.True(tutorial.IsFinished);
        Assert.False(tutorial.HoldsAt(0));
    }

    [Fact]
    public void TheWaitForSpaceIsNotPassedOverBecauseTheRaceWasRunning()
    {
        // Before the first card the race runs; the card pauses it and waits.
        var tutorial = new RaceTutorial();

        Assert.Equal(TutorialRequest.Pause, tutorial.Update(Signals(paused: false)));
        Assert.Equal("THE RACE", tutorial.Current!.Title);
    }

    [Theory]
    [InlineData("PACE")]
    [InlineData("ORDERS")]
    [InlineData("PIT STOPS")]
    [InlineData("RACE SPEED")]
    [InlineData("HELP")]
    public void ARaceOrderGivenBeforeItsCardCountsForIt(string title)
    {
        TutorialStep step = RaceTutorial.DefaultSteps().Single(item => item.Title == title);
        // Already on 4x from the speed menu, and everything below done once.
        TutorialSignals before = Signals(ticks: 10, paused: true, speed: 4);
        TutorialSignals done = Signals(ticks: 10, paused: true, speed: 4, pace: 1, pits: 1, helps: 1, speedOrders: 1);

        done = done with { MenuOpens = 1 };
        Assert.False(step.Done(before, before));
        Assert.True(step.Done(done, done));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void ThePitLessonWaitsForTheEngineerAndAsksForOneKey(int car)
    {
        RaceTutorial tutorial = PitLesson();
        TutorialSignals running = Signals(ticks: 21, car: car);

        // No card stops the race while there is nothing to answer.
        Assert.Equal(TutorialRequest.None, tutorial.Update(running));
        Assert.Equal("WAIT FOR THE CALL", tutorial.Current!.Title);
        Assert.False(tutorial.HoldsAt(30));

        TutorialSignals asked = running with { Ticks = 30, StopCallCar = car };
        Assert.Equal(TutorialRequest.Pause, tutorial.Update(asked));
        Assert.Equal("Press `Y` to box, or `N` to stay out.", tutorial.Card!.Task);

        // The answer goes to the car that asked, so the card is the same with the other one picked.
        asked = asked with { Paused = true };
        tutorial.Update(asked with { SelectedCar = 3 - car });
        Assert.Equal("Press `Y` to box, or `N` to stay out.", tutorial.Card!.Task);

        Assert.Equal(TutorialRequest.Resume, tutorial.Update(asked with { PitCalls = 1, OpenPitCar = car }));
    }

    [Fact]
    public void ThePitLessonIsAlsoDoneWhenThePlayerDecidesToStayOut()
    {
        RaceTutorial tutorial = PitLesson();
        TutorialSignals asked = Signals(ticks: 30, paused: true) with { StopCallCar = 1 };
        tutorial.Update(asked);
        Assert.Equal("PIT STOPS", tutorial.Current!.Title);

        Assert.Equal(TutorialRequest.Resume, tutorial.Update(asked with { StopCallCar = null }));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void WithoutACallThePlayerPractisesOneAndTakesItBack(int car)
    {
        RaceTutorial tutorial = PitLesson();
        tutorial.Update(Signals(ticks: 21, car: car));
        TutorialSignals late = Signals(ticks: 51, paused: true, car: car) with { RaceDone = RaceTutorial.LatestStopLesson };
        tutorial.Update(late);
        Assert.Equal("Type `pit in 5 hard` and press `ENTER`.", tutorial.Card!.Task);

        // The practice call is made: the card asks for it back before it costs anything.
        TutorialSignals called = late with { PitCalls = 1, OpenPitCar = car };
        Assert.NotEqual(TutorialRequest.Resume, tutorial.Update(called));
        Assert.Equal("Type `pit cancel` and press `ENTER`.", tutorial.Card!.Task);
        tutorial.Update(called with { SelectedCar = 3 - car });
        Assert.StartsWith($"Press `{car}`, type `pit cancel`", tutorial.Card!.Task);

        Assert.Equal(TutorialRequest.Resume, tutorial.Update(called with { OpenPitCar = null }));
    }

    [Fact]
    public void ThePitLessonNeverAsksForARetiredCar()
    {
        RaceTutorial tutorial = PitLesson();
        TutorialSignals late = Signals(ticks: 51, paused: true) with { RaceDone = 0.7, RetiredCars = new[] { 1 } };
        tutorial.Update(late);
        Assert.StartsWith("Press `2`, type `pit in 5 hard`", tutorial.Card!.Task);

        // With both cars out there is nothing to practise on.
        Assert.Equal(TutorialRequest.Resume, tutorial.Update(late with { RetiredCars = new[] { 1, 2 } }));
    }

    private static RaceTutorial PitLesson() =>
        new(RaceTutorial.DefaultSteps().SkipWhile(step => step.Title != "WAIT FOR THE CALL").Take(2).ToArray());

    [Fact]
    public void TypingTheSpeedTheRaceAlreadyRunsAtStillCounts()
    {
        TutorialStep step = RaceTutorial.DefaultSteps().Single(item => item.Title == "RACE SPEED");
        TutorialSignals start = Signals(ticks: 30, paused: true, speed: 4);

        Assert.True(step.Done(start, start with { SpeedOrders = 1 }));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EveryCardFitsWithoutCuttingAndHidesTheHighlightMarks(bool ascii)
    {
        RaceTutorial tutorial = new();
        for (int index = 0; index < tutorial.Steps.Count; index++)
        {
            TutorialStep step = tutorial.Steps[index];
            var console = new TestConsole().Width(80);
            console.Write(TutorialCard.Build(new Theme(ascii: ascii), step, index + 1, tutorial.Steps.Count, paused: true, width: 80));

            string output = console.Output;
            Assert.DoesNotContain("...", output);
            Assert.DoesNotContain("{", output);
            Assert.DoesNotContain("`", output);
            foreach (string line in step.Lines)
            {
                Assert.Contains(TutorialCard.Plain(line), output);
            }

            Assert.Contains(TutorialCard.Plain(step.Task), output);
        }
    }

    [Fact]
    public void TheCardColoursPlacesToLookAndKeysToPress()
    {
        TutorialStep step = new RaceTutorial().Steps[0];
        var console = new TestConsole().Width(80).Colors(Spectre.Console.ColorSystem.TrueColor).EmitAnsiSequences();
        console.Write(TutorialCard.Build(new Theme(), step, 1, 10, paused: true, width: 80));

        string output = console.Output;
        // {TIMING} in light blue, so the eye goes to the timing panel.
        Assert.Contains("\u001b[1;38;2;90;200;255mTIMING", output);
        // `SPACE` as an amber keycap.
        Assert.Contains("48;2;255;176;0mSPACE", output);
        // The heading is a light-blue bar, so the card itself is easy to spot.
        Assert.Contains("48;2;90;200;255m TUTORIAL", output);
    }

    [Fact]
    public void TheCardFitsTheSmallestTerminalUnderThePitWall()
    {
        var console = new TestConsole().Width(80).Height(24);
        var host = RaceViewer.CreateTutorialHost(console, RaceViewer.TutorialLaps, 7, new Theme());
        host.Tutorial!.Update(Signals());

        host.RenderOnce();

        // Live draws the frame, then redraws it in place: check the first one.
        // The redraw starts straight after the first frame's last line.
        string[] lines = console.Output.Replace("\r", string.Empty).Split('\n').Take(24).ToArray();
        lines[^1] = lines[^1][..lines[^1].IndexOf('╝')] + "╝";
        Assert.StartsWith("LAP", lines[0]);
        Assert.StartsWith("╚", lines[^1]);
        Assert.All(lines, line => Assert.True(line.Length <= 80, line));
        string output = string.Join('\n', lines);
        Assert.Contains("TUTORIAL · 1/11 · THE RACE", output);
        Assert.Contains("Press SPACE to start the race.", output);
        Assert.Contains("TIMING", output);
    }

    [Fact]
    public void TheTutorialRaceGivesThePlayerTwoCars()
    {
        RaceSimulationSession session = RaceViewer.CreateTutorialSession(RaceViewer.TutorialLaps, 7);

        RaceView view = session.GetView(Guid.Empty, 1);

        Assert.Equal(2, view.OwnCars!.Count);
        Assert.Equal(2, view.TimingRows!.Count(row => row.IsPlayerCar));
        Assert.Equal("SIL", view.CircuitCode);
    }

    [Theory]
    [InlineData(1, "box this lap, (soft|medium|hard) tyres")]
    [InlineData(7, "box this lap, full wets")]
    public async Task APlayerWhoFollowsEveryStepFinishesTheTutorialAndTheRace(int seed, string stop)
    {
        var console = new TestConsole().Width(120).Height(30);
        PitWallScreenHost? host = null;
        bool At(string title) => host?.Tutorial?.Current?.Title == title;
        var script = new List<(Func<bool> Ready, ConsoleKeyInfo Key)>();
        void Press(string title, params ConsoleKeyInfo[] keys)
        {
            foreach (ConsoleKeyInfo key in keys)
            {
                script.Add((() => At(title), key));
            }
        }

        Press("THE RACE", Char(' '));
        Press("YOUR CARS", Char('2'));
        Press("PACE", Char('+'));
        Press("ORDERS", Key(ConsoleKey.Enter));
        Press("THE PIT WALL SCREEN", Key(ConsoleKey.F2));
        Press("BACK TO THE RACE", Key(ConsoleKey.F1));
        Press("RACE SPEED", Type("speed 4"));
        Press("HELP", Char('?'));
        script.Add((() => host?.IsHelpOpen == true, Key(ConsoleKey.Escape)));
        Press("PIT STOPS", Char('y'));

        // Once the last card is up the screen draws nothing until the flag: the
        // rest of the race runs between two frames, as it can on a busy machine.
        host = CreateHost(console, seed, script, raceAlone: () => At("YOU'RE READY"));

        await host.RunAsync(1).WaitAsync(TimeSpan.FromSeconds(60));

        Assert.True(host.Tutorial!.IsFinished);
        Assert.Contains("CHEQUERED FLAG", console.Output);
        Assert.Matches(stop, console.Output);
        Assert.Contains("TUTORIAL · 11/11 · YOU'RE READY", console.Output);
    }

    [Fact]
    public async Task APlayerWhoActsBeforeTheCardsAskIsNeverStuck()
    {
        var console = new TestConsole().Width(120).Height(30);
        PitWallScreenHost? host = null;
        bool At(string title) => host?.Tutorial?.Current?.Title == title;
        var script = new List<(Func<bool> Ready, ConsoleKeyInfo Key)>();
        void Press(string title, params ConsoleKeyInfo[] keys)
        {
            foreach (ConsoleKeyInfo key in keys)
            {
                script.Add((() => At(title), key));
            }
        }

        // On the first card: car 2, more pace, the speed it already runs at
        // and a pit call, all before their own cards. Then the race starts.
        Press(
            "THE RACE",
            new[] { Char('2'), Char('+') }
                .Concat(Type("speed 4"))
                .Concat(Type("pit now hard"))
                .Append(Char(' '))
                .ToArray());
        Press("ORDERS", Key(ConsoleKey.Enter));
        Press("THE PIT WALL SCREEN", Key(ConsoleKey.F2));
        Press("BACK TO THE RACE", Key(ConsoleKey.F1));
        Press("HELP", Char('?'));
        script.Add((() => host?.IsHelpOpen == true, Key(ConsoleKey.Escape)));

        host = CreateHost(console, 7, script, raceAlone: () => false);

        // Picked 4x on the speed menu, as a season race does.
        await host.RunAsync(4).WaitAsync(TimeSpan.FromSeconds(60));

        Assert.True(host.Tutorial!.IsFinished);
        Assert.Contains("TUTORIAL · 11/11 · YOU'RE READY", console.Output);
        Assert.DoesNotContain("TUTORIAL · 2/11 · YOUR CARS", console.Output);
        Assert.DoesNotContain("TUTORIAL · 3/11 · PACE", console.Output);
        Assert.DoesNotContain("TUTORIAL · 7/11 · RACE SPEED", console.Output);
        Assert.DoesNotContain("TUTORIAL · 9/11 · WAIT FOR THE CALL", console.Output);
        Assert.DoesNotContain("TUTORIAL · 10/11 · PIT STOPS", console.Output);
    }

    private static ConsoleKeyInfo Char(char value) => new(value, ConsoleKey.NoName, false, false, false);

    private static ConsoleKeyInfo Key(ConsoleKey key) => new('\0', key, false, false, false);

    private static ConsoleKeyInfo[] Type(string text) =>
        text.Select(Char).Append(new ConsoleKeyInfo('\r', ConsoleKey.Enter, false, false, false)).ToArray();

    /// <summary>
    /// The tutorial race with a player who presses each key once its condition
    /// holds, like someone reading the card first. The race and the screen take
    /// strict turns, so the race cannot run past a card on a slow machine. When
    /// <paramref name="raceAlone"/> turns true the race runs to the flag at once.
    /// </summary>
    private static PitWallScreenHost CreateHost(
        TestConsole console,
        int seed,
        IReadOnlyList<(Func<bool> Ready, ConsoleKeyInfo Key)> script,
        Func<bool> raceAlone)
    {
        RaceSimulationSession session = RaceViewer.CreateTutorialSession(RaceViewer.TutorialLaps, seed);
        int next = 0;
        bool alone = false;
        var clock = new LockstepRaceClock(
            () => session.IsFinished,
            writer =>
            {
                if (next < script.Count && script[next].Ready())
                {
                    writer.TryWrite(script[next++].Key);
                }
            });
        return new PitWallScreenHost(
            console,
            session,
            Guid.Empty,
            new Theme(noColor: true),
            new RacePacer((slice, token) => alone ? Task.CompletedTask : clock.PacerDelay(slice, token)),
            clock,
            frameDelay: (frame, token) =>
            {
                // Set while the race waits its turn, so it sees this on its next one.
                alone |= raceAlone();
                return clock.HostDelay(frame, token);
            },
            tutorial: new RaceTutorial())
        {
            WaitAtFlag = false
        };
    }
}
