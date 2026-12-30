using PaddockMaster.Cli;
using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Cli.RaceDisplay.Commands;
using PaddockMaster.Cli.RaceDisplay.Layouts;
using PaddockMaster.Cli.RaceDisplay.Session;
using PaddockMaster.Cli.RaceDisplay.Tutorial;
using PaddockMaster.Cli.Screens;
using PaddockMaster.Core;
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
            new TutorialStep("SPEED", new[] { "Speed." }, "Pick 4x.", (_, now) => now.SpeedOrders > 0),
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
        Assert.Equal("Press `ENTER` for the order menu: {Pit}.", tutorial.Card!.Task);

        // The practice call is made: the card asks for it back before it costs anything.
        TutorialSignals called = late with { PitCalls = 1, OpenPitCar = car };
        Assert.NotEqual(TutorialRequest.Resume, tutorial.Update(called));
        Assert.Equal("Press `ENTER` for the order menu: {Pit}, then {Cancel stop}.", tutorial.Card!.Task);
        tutorial.Update(called with { SelectedCar = 3 - car });
        Assert.Equal($"Press `{car}` to pick car {car}.", tutorial.Card!.Task);

        Assert.Equal(TutorialRequest.Resume, tutorial.Update(called with { OpenPitCar = null }));
    }

    [Fact]
    public void ThePitLessonNeverAsksForARetiredCar()
    {
        RaceTutorial tutorial = PitLesson();
        TutorialSignals late = Signals(ticks: 51, paused: true) with { RaceDone = 0.7, RetiredCars = new[] { 1 } };
        tutorial.Update(late);
        Assert.Equal("Press `2` to pick car 2.", tutorial.Card!.Task);

        // With both cars out there is nothing to practise on.
        Assert.Equal(TutorialRequest.Resume, tutorial.Update(late with { RetiredCars = new[] { 1, 2 } }));
    }

    [Fact]
    public void WithAPlanThePitLessonIsAboutTheStopThePlanMakes()
    {
        RaceTutorial tutorial = PitLesson();
        // Late in the race, but the plan's stop is still to come: practising one would take its place.
        TutorialSignals waiting = Signals(ticks: 51) with { RaceDone = 0.7, PlannedStop = new PlannedStopSignal(2, 20, Near: false) };
        Assert.Equal(TutorialRequest.None, tutorial.Update(waiting));
        Assert.Equal("WAIT FOR THE STOP", tutorial.Card!.Title);
        Assert.Contains("car 2 in on lap 20", tutorial.Card.Lines[0]);

        TutorialSignals near = waiting with { Ticks = 57, PlannedStop = new PlannedStopSignal(2, 20, Near: true) };
        Assert.Equal(TutorialRequest.Pause, tutorial.Update(near));
        near = near with { Paused = true };
        Assert.Equal(TutorialRequest.None, tutorial.Update(near));
        Assert.Equal("Press `SPACE` to race on and let it come in.", tutorial.Card!.Task);
        Assert.All(tutorial.Card.Lines, line => Assert.True(TutorialCard.Plain(line).Length <= 76, line));

        tutorial.Update(near with { Paused = false });
        Assert.True(tutorial.IsFinished);
    }

    private static RaceTutorial PitLesson() =>
        new(RaceTutorial.DefaultSteps().SkipWhile(step => step.Title != "WAIT FOR THE CALL").Take(2).ToArray());

    [Fact]
    public void PickingTheSpeedTheRaceAlreadyRunsAtStillCounts()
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
        var seen = new List<string>();

        // Once the last card is up the screen draws nothing until the flag: the
        // rest of the race runs between two frames, as it can on a busy machine.
        host = CreateHost(
            console,
            seed,
            () => Follow(host!, seen),
            raceAlone: () => host?.Tutorial?.Current?.Title == "YOU'RE READY");

        await host.RunAsync(1).WaitAsync(TimeSpan.FromSeconds(60));

        Assert.True(host.Tutorial!.IsFinished);
        Assert.Contains("CHEQUERED FLAG", console.Output);
        Assert.Matches(stop, console.Output);
        Assert.Contains("TUTORIAL · 11/11 · YOU'RE READY", console.Output);
        // In a wet race the engineer can ask before the card that waits for the question is due.
        static IEnumerable<string> ButTheWait(IEnumerable<string> titles) => titles.Where(title => title != "WAIT FOR THE CALL");
        Assert.Equal(ButTheWait(host.Tutorial.Steps.Select(step => step.Title)), ButTheWait(seen));
    }

    [Fact]
    public async Task WithPlansOnTheCarsEveryStepIsStillReachedAndThePlannedStopIsMade()
    {
        var plans = new RaceViewer.TutorialPlans(RaceViewer.TutorialLaps, 1);
        foreach (StrategyCar car in plans.Board().Cars)
        {
            Assert.True(plans.Set(car.DriverName, car.Plan with { StopLap = 16, NextTyre = TyreCompound.Hard }).Succeeded);
        }

        var console = new TestConsole().Width(120).Height(30);
        PitWallScreenHost? host = null;
        var seen = new List<string>();
        host = CreateHost(
            console,
            1,
            () => Follow(host!, seen),
            raceAlone: () => host?.Tutorial?.Current?.Title == "YOU'RE READY",
            plans: plans.Chosen);

        await host.RunAsync(1).WaitAsync(TimeSpan.FromSeconds(60));

        Assert.True(host.Tutorial!.IsFinished);
        Assert.Contains("WAIT FOR THE STOP", console.Output);
        Assert.Contains("let it come in", console.Output);
        Assert.Contains("TUTORIAL · 11/11 · YOU'RE READY", console.Output);
    }

    [Fact]
    public async Task ThePractisedStopIsCalledAndTakenBackOneKeyAtATime()
    {
        var console = new TestConsole().Width(80).Height(24);
        PitWallScreenHost? host = null;
        var seen = new List<string>();
        var steps = RaceTutorial.DefaultSteps().Where(step => step.Title == "PIT STOPS").ToArray();
        int keys = 0;

        // Up at once, before the engineer could ask, so the card practises the call.
        host = CreateHost(
            console,
            7,
            () => host!.Tutorial!.IsFinished ? null : Follow(host, seen, () => keys++),
            raceAlone: () => host?.Tutorial?.IsFinished == true,
            steps);

        await host.RunAsync(1).WaitAsync(TimeSpan.FromSeconds(60));

        Assert.True(host.Tutorial!.IsFinished);
        // Enter, Enter on Pit, Enter on the tyre; then Enter, Enter, and Left to Cancel stop, Enter.
        Assert.InRange(keys, 7, 12);
        Assert.Contains("so practise the call", console.Output);
        Assert.Contains("until Cancel stop is marked", console.Output);
    }

    [Fact]
    public void TheMenuCardNamesTheNextKeyFromWhereverTheMarkerIs()
    {
        var menu = new OrderMenu();
        Func<int, OrderMenuLevel> lists = OrderMenu.ForRace(
            new RaceView(0, 30, TimeSpan.Zero, RaceSessionPhase.Racing, RaceFlagState.Green, true), 1, pitCalled: false);
        TutorialStep card = RaceTutorial.DefaultSteps().Single(step => step.Title == "RACE SPEED");
        string Task() => card.Live!(card, Signals(paused: true) with { Menu = menu.View(lists) }).Task;
        void Press(ConsoleKey key) => menu.Handle(Key(key), lists);

        Assert.Equal("Press `ENTER` for the order menu: {Race}, then {4x}.", Task());
        menu.Open();
        // Race is the last list, one step to the left of the first.
        Assert.Equal("Press `LEFT` until {Race} is marked.", Task());
        // The wrong list first: the card leads back out of it.
        Press(ConsoleKey.Enter);
        Assert.Equal("Press `ESC` to go back: this order is under {Race}.", Task());
        Press(ConsoleKey.Escape);
        Press(ConsoleKey.LeftArrow);
        Assert.Equal("Press `ENTER` on {Race}.", Task());
        Press(ConsoleKey.Enter);
        Assert.Equal("Press `RIGHT` until {4x} is marked.", Task());
        Press(ConsoleKey.RightArrow);
        Press(ConsoleKey.RightArrow);
        Assert.Equal("Press `ENTER` on {4x}.", Task());
        Assert.False(card.Done(Signals(), Signals(paused: true)));
    }

    [Fact]
    public void TheOrdersCardStaysWhileThePlayerLooksRoundTheMenu()
    {
        var tutorial = new RaceTutorial(RaceTutorial.DefaultSteps().Where(step => step.Title == "ORDERS").ToArray());
        tutorial.Update(Signals());
        Assert.Equal("Press `ENTER` to open the menu.", tutorial.Card!.Task);

        var open = new OrderMenuView(string.Empty, new[] { "Pit", "Pace" }, 0, false);
        TutorialSignals looking = Signals(paused: true) with { MenuOpens = 1, Menu = open };
        Assert.Equal(TutorialRequest.None, tutorial.Update(looking));
        Assert.Contains("press `ESC` to close it", tutorial.Card!.Task);
        tutorial.Update(looking with { Menu = open with { List = "Pace" } });
        Assert.Equal("Press `ESC` to go back to the first list.", tutorial.Card!.Task);

        Assert.Equal(TutorialRequest.Resume, tutorial.Update(looking with { Menu = null }));
    }

    [Fact]
    public void NoCardSaysToTypeAndEveryOrderACardNamesIsInTheMenu()
    {
        string[] places =
        {
            "MAP", "YOUR CARS", "TIMING", "STRATEGY", "RADIO", "BATTLE", "WEATHER", "marker",
            "the order line", "the bright bar"
        };
        GameSession rehearsal = StartedCareer().CreateRehearsal();
        string[] race = Labels(OrderMenu.ForRace(
            new RaceView(0, 30, TimeSpan.Zero, RaceSessionPhase.Racing, RaceFlagState.Green, true), 1, pitCalled: true)(0));
        string[] Session(SessionKind kind) =>
            Labels(OrderMenu.ForSession(rehearsal.CreateTrackSession(kind, simulate: false).GetSnapshot(), 1)(0));

        foreach ((IReadOnlyList<TutorialStep> steps, string[] orders) in new[]
        {
            (RaceTutorial.DefaultSteps(), race),
            (FirstSessionTutorial.PracticeSteps(), Session(SessionKind.Practice)),
            (FirstSessionTutorial.QualifyingSteps(), Session(SessionKind.Qualifying))
        })
        {
            // As each card can read: with every need car 1 can have, a lap that misses the cut, and either car picked.
            var cards =
                from step in steps
                from setup in Enum.GetValues<SetupStage>()
                from car in new[] { 1, 2 }
                let now = Signals(car: car) with { Setup = setup, LapWorthFinishing = false }
                select step.Live?.Invoke(step, now) ?? step;
            foreach (TutorialStep card in cards)
            {
                foreach (string text in card.Lines.Append(card.Task))
                {
                    Assert.DoesNotMatch("(?i)\\b(type|typed|command)\\b", text);
                    Assert.True(TutorialCard.Plain(text).Length <= (text == card.Task ? 74 : 76), text);
                    Assert.All(
                        System.Text.RegularExpressions.Regex.Matches(text, "{([^}]+)}").Select(match => match.Groups[1].Value),
                        name => Assert.Contains(name, places.Concat(orders)));
                }
            }
        }
    }

    private static string[] Labels(OrderMenuLevel level) =>
        level.Items.SelectMany(item => (item.Opens is null ? Array.Empty<string>() : Labels(item.Opens)).Prepend(item.Label)).ToArray();

    private static GameSession StartedCareer()
    {
        GameSession session = GameSession.Create(2026, new NamePools(
            Enumerable.Range(1, 12).Select(index => $"Team {index}").ToArray(),
            Enumerable.Range(1, 30).Select(index => $"Driver {index}").ToArray(),
            Enumerable.Range(1, 4).Select(index => $"Staff {index}").ToArray()));
        Assert.True(session.Execute(new CreateTeamCommand("Northstar")).Succeeded);
        Assert.True(session.Execute(new AdvancePhaseCommand(GamePhase.Management)).Succeeded);
        Assert.True(session.Execute(new StartSeasonCommand(8, 6)).Succeeded);
        return session;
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
                .Concat(Order("speed 4"))
                .Concat(Order("pit now hard"))
                .Append(Char(' '))
                .ToArray());
        Press("THE PIT WALL SCREEN", Key(ConsoleKey.F2));
        Press("BACK TO THE RACE", Key(ConsoleKey.F1));
        Press("HELP", Char('?'));
        script.Add((() => host?.IsHelpOpen == true, Key(ConsoleKey.Escape)));

        int next = 0;
        host = CreateHost(
            console,
            7,
            () => next < script.Count && script[next].Ready() ? script[next++].Key : null,
            raceAlone: () => false);

        // Picked 4x on the speed menu, as a season race does.
        await host.RunAsync(4).WaitAsync(TimeSpan.FromSeconds(60));

        Assert.True(host.Tutorial!.IsFinished);
        Assert.Contains("TUTORIAL · 11/11 · YOU'RE READY", console.Output);
        Assert.DoesNotContain("TUTORIAL · 2/11 · YOUR CARS", console.Output);
        Assert.DoesNotContain("TUTORIAL · 3/11 · PACE", console.Output);
        Assert.DoesNotContain("TUTORIAL · 4/11 · ORDERS", console.Output);
        Assert.DoesNotContain("TUTORIAL · 7/11 · RACE SPEED", console.Output);
        Assert.DoesNotContain("TUTORIAL · 9/11 · WAIT FOR THE CALL", console.Output);
        Assert.DoesNotContain("TUTORIAL · 10/11 · PIT STOPS", console.Output);
    }

    private static ConsoleKeyInfo Char(char value) => new(value, ConsoleKey.NoName, false, false, false);

    private static ConsoleKeyInfo Key(ConsoleKey key) => new('\0', key, false, false, false);

    private static ConsoleKeyInfo[] Order(string order) => MenuKeys.Keys(MenuKeys.Race(order)).ToArray();

    /// <summary>The first key the card marks; with the help open, the last, which closes it.</summary>
    private static ConsoleKeyInfo? Follow(PitWallScreenHost host, List<string> seen, Action? pressed = null)
    {
        if (host.Tutorial!.Card is not TutorialStep card)
        {
            return null;
        }

        if (seen.LastOrDefault() != card.Title)
        {
            seen.Add(card.Title);
        }

        IReadOnlyList<ConsoleKeyInfo> keys = MenuKeys.Asked(card);
        if (keys.Count == 0)
        {
            return null;
        }

        pressed?.Invoke();
        return host.IsHelpOpen ? keys[^1] : keys[0];
    }

    /// <summary>
    /// The tutorial race with a player asked for a key every turn, like someone
    /// reading the card first. The race and the screen take
    /// strict turns, so the race cannot run past a card on a slow machine. When
    /// <paramref name="raceAlone"/> turns true the race runs to the flag at once.
    /// </summary>
    private static PitWallScreenHost CreateHost(
        TestConsole console,
        int seed,
        Func<ConsoleKeyInfo?> nextKey,
        Func<bool> raceAlone,
        IReadOnlyList<TutorialStep>? steps = null,
        IReadOnlyDictionary<string, CarStrategy>? plans = null)
    {
        RaceSimulationSession session = RaceViewer.CreateTutorialSession(RaceViewer.TutorialLaps, seed, plans);
        bool alone = false;
        var clock = new LockstepRaceClock(
            () => session.IsFinished,
            writer =>
            {
                if (nextKey() is ConsoleKeyInfo key)
                {
                    writer.TryWrite(key);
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
            tutorial: new RaceTutorial(steps))
        {
            WaitAtFlag = false
        };
    }
}
