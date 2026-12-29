using System.Threading.Channels;
using PaddockMaster.Cli;
using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Cli.RaceDisplay.Commands;
using PaddockMaster.Cli.RaceDisplay.Layouts;
using PaddockMaster.Cli.RaceDisplay.Session;
using PaddockMaster.Cli.RaceDisplay.Tutorial;
using PaddockMaster.Core;
using Spectre.Console.Testing;

namespace PaddockMaster.Tests.RaceDisplay;

public sealed class OrderMenuTests
{
    private static RaceView View(
        TyreCompound? advised = null,
        string pace = "Neutral",
        string battery = "Balanced",
        string[]? options = null,
        string asks = "Ada Vale",
        int lap = 9) => new(
        lap,
        26,
        TimeSpan.Zero,
        RaceSessionPhase.Racing,
        RaceFlagState.Green,
        true,
        OwnCars: new[] { Car("Ada Vale", 1, pace, battery), Car("Bo Reyes", 2, "Push", "Attack") },
        Strategy: new RaceStrategyView(null, advised, null, null, null, null, null),
        Radio: options is null
            ? null
            : new RadioPanelView(1, new[]
            {
                new RadioMessageView(9, null, RadioMessageType.Engineer, "Chief Engineer", asks, "Box?", true, true, options)
            }),
        SelectedCar: 1);

    private static OwnCarView Car(string driver, int number, string pace, string battery) =>
        new(driver, TyreCompound.Medium, 5, 20, 50, 20, 0, "Standard", 60, battery, pace, null, number);

    [Theory]
    [InlineData("Enter,Enter", "pit now soft")]
    [InlineData("Enter,Right,Right,Enter", "pit now hard")]
    [InlineData("Enter,Up,Up,Right,Enter", "pit in 2 medium")]
    [InlineData("Enter,Up,Down,Down,Enter", "pit now soft")]
    [InlineData("Right,Enter,Right,Enter", "pace push")]
    [InlineData("Right,Right,Enter,Right,Enter", "batt attack")]
    [InlineData("Enter,Escape,Right,Enter,Left,Enter", "pace conserve")]
    public void TheArrowsAndEnterMakeAnOrder(string keys, string order)
    {
        (OrderMenu menu, OrderMenuResult last) = Drive(keys, View());

        Assert.Equal(order, last.Order);
        Assert.False(menu.IsOpen);
        // Whatever the menu sends could have been typed.
        Assert.True(CommandParser.Parse(order).Succeeded);
    }

    [Fact]
    public void EveryChoiceIsAnOrderThePitWallUnderstands()
    {
        foreach (int count in new[] { 0, 3 })
        {
            OrderMenuLevel root = OrderMenu.ForRace(View(options: new[] { "Box this lap (Soft)", "Stay out" }), 1, pitCalled: true)(count);
            Assert.Equal(new[] { "Pit", "Pace", "Battery", "Reply" }, root.Items.Select(item => item.Label));
            foreach (OrderMenuItem item in root.Items.SelectMany(item => item.Opens!.Items))
            {
                Assert.True(CommandParser.Parse(item.Order!).Succeeded, item.Order);
            }
        }
    }

    [Theory]
    [InlineData(SessionKind.Practice)]
    [InlineData(SessionKind.Qualifying)]
    public void EverySessionChoiceIsAnOrderTheSessionUnderstands(SessionKind kind)
    {
        TrackSessionSnapshot snapshot = CreateTrackSession(kind).GetSnapshot();
        string[] drivers = snapshot.PlayerCars.Select(car => car.DriverName).ToArray();
        OrderMenuLevel root = OrderMenu.ForSession(snapshot, 1)(2);

        Assert.All(root.Items.SelectMany(item => item.Opens?.Items ?? new[] { item }), item =>
            Assert.Null(SessionScreenHost.Parse(item.Order!, 1, drivers).Error));
        Assert.Equal(kind == SessionKind.Practice, root.Items.Any(item => item.Label == "Setup"));
        var run = Assert.IsType<SessionRunCommand>(SessionScreenHost.Parse(root.Items[0].Opens!.Items[2].Order!, 1, drivers).Command);
        Assert.Equal((TyreCompound.Hard, 2), (run.Tyre, run.Laps));
    }

    [Fact]
    public void ListsOpenOnTheAdvisedTyreAndTheSettingInUse()
    {
        Assert.Equal("pit now hard", Drive("Enter,Enter", View(advised: TyreCompound.Hard)).Last.Order);
        Assert.Equal("pace push", Drive("Right,Enter,Enter", View(pace: "Push")).Last.Order);
        Assert.Equal("batt harvest", Drive("Right,Right,Enter,Enter", View(battery: "Harvest")).Last.Order);
    }

    [Fact]
    public void NoStopIsOfferedForTheLastLap()
    {
        // Lap 25 of 26 is being run: only this lap is left to stop on.
        OrderMenuLevel pit = OrderMenu.ForRace(View(lap: 24), 1, pitCalled: false)(0).Items[0].Opens!;
        Assert.Equal(0, pit.MaxCount);
        Assert.Equal("PIT LAP 13", OrderMenu.ForRace(View(lap: 9), 1, pitCalled: false)(3).Items[0].Opens!.Title);
    }

    [Fact]
    public void ReplySaysWhenNothingWasAskedAndListsTheAnswersWhenItWas()
    {
        Assert.Equal("The engineer has no question waiting.", Drive("Left,Enter", View()).Last.Note);
        Assert.Equal("radio 2", Drive("Left,Enter,Right,Enter", View(options: new[] { "Box this lap (Soft)", "Stay out" })).Last.Order);
    }

    [Fact]
    public void AQuestionThatChangesUnderTheMarkerIsNotAnsweredByTheNextEnter()
    {
        var menu = new OrderMenu();
        menu.Open();
        Func<int, OrderMenuLevel> first = OrderMenu.ForRace(View(options: new[] { "Box this lap (Soft)", "Stay out" }), 1, false);
        menu.View(first);
        menu.Handle(Key(ConsoleKey.LeftArrow), first);
        menu.Handle(Key(ConsoleKey.Enter), first);
        Assert.Equal("Box this lap (Soft)", menu.View(first)!.Items[0]);

        Func<int, OrderMenuLevel> second = OrderMenu.ForRace(View(options: new[] { "Set Push pace", "Keep this pace" }), 1, false);
        OrderMenuView shown = menu.View(second)!;

        Assert.Equal((4, 3), (shown.Items.Count, shown.Selected));
        Assert.Null(menu.Handle(Key(ConsoleKey.Enter), second)!.Order);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EveryListFitsTheSmallestScreenWithItsMarkedChoice(bool ascii)
    {
        var theme = new Theme(ascii: ascii);
        string[] replies = { "Box this lap (Intermediate)", "Set Conserve pace", "Stay out" };
        foreach (string open in new[] { "", "Enter", "Right,Enter", "Right,Right,Enter", "Left,Enter" })
        {
            for (int moves = 0; moves < 6; moves++)
            {
                Func<int, OrderMenuLevel> build = OrderMenu.ForRace(View(options: replies, asks: "Maximilian Featherstone"), 1, pitCalled: true);
                var menu = new OrderMenu();
                menu.Open();
                foreach (string key in $"{open},{string.Concat(Enumerable.Repeat("Right,", moves))}".Split(',', StringSplitOptions.RemoveEmptyEntries))
                {
                    menu.View(build);
                    menu.Handle(Key(Named(key)), build);
                }

                OrderMenuView view = menu.View(build)!;
                string line = Spectre.Console.Markup.Remove(OrderMenu.Draw(theme, view, 68));
                Assert.True(line.Length <= 68, line);
                Assert.Contains((ascii ? ">" : "▸") + view.Items[view.Selected], line);
            }
        }
    }

    [Theory]
    [InlineData(80, 24, PitWallScreenFocus.Map)]
    [InlineData(80, 24, PitWallScreenFocus.PitWall)]
    [InlineData(150, 45, PitWallScreenFocus.Map)]
    public async Task EnterOpensTheMenuOnBothRaceScreensAndPicksAStop(int width, int height, PitWallScreenFocus focus)
    {
        var console = new TestConsole().Width(width).Height(height);
        var session = RaceViewer.CreateTutorialSession(RaceViewer.TutorialLaps, 3);
        var keys = new List<ConsoleKeyInfo>
        {
            Key(focus == PitWallScreenFocus.Map ? ConsoleKey.F1 : ConsoleKey.F2),
            Key(ConsoleKey.Enter),
            Key(ConsoleKey.Enter),
            Key(ConsoleKey.UpArrow),
            Key(ConsoleKey.Enter)
        };
        await Play(console, session, keys);

        Assert.Contains(session.CommandHistory, command => command.Command is PitCommand);
        Assert.Contains("▸Pit", console.Output);
        Assert.Contains("PIT THIS LAP", console.Output);
        Assert.Contains("PIT LAP 2", console.Output);
        // The title names the lap the order answers with.
        Assert.Contains("box on lap 2", console.Output);
    }

    [Fact]
    public async Task EnterOpensTheOrdersInPracticeToo()
    {
        var console = new TestConsole().Width(80).Height(24);
        TrackSession track = CreateTrackSession(SessionKind.Practice);
        await Play(console, track, new[]
        {
            Key(ConsoleKey.Enter), Key(ConsoleKey.Enter), Key(ConsoleKey.UpArrow), Key(ConsoleKey.RightArrow), Key(ConsoleKey.Enter)
        });

        Assert.Contains("▸Run", console.Output);
        Assert.Contains("RUN 2 LAPS ↑↓", console.Output);
        var run = Assert.IsType<SessionRunCommand>(Assert.Single(track.CommandHistory).Command);
        Assert.Equal((TyreCompound.Medium, 2), (run.Tyre, run.Laps));
    }

    [Theory]
    [InlineData('y', true)]
    [InlineData('n', false)]
    public async Task YAndNSettleWhetherAGoodQualifyingLapIsGivenUp(char key, bool boxes)
    {
        TrackSession track = CreateTrackSession(SessionKind.Qualifying);
        Assert.Null(track.Submit(new SessionRunCommand(track.GetSnapshot().PlayerCars[0].DriverName, TyreCompound.Soft)));
        for (int tick = 0; tick < 20 && track.GetSnapshot().LapWorthFinishing(1) != true; tick++)
        {
            track.Step();
        }

        var console = new TestConsole().Width(80).Height(24);
        await Play(console, track, "box".Select(Char).Append(Key(ConsoleKey.Enter)).Append(Char(key)).ToArray());

        Assert.Contains("CAR 1  Give the lap up?", console.Output);
        Assert.Contains("Y Box now  N Finish the lap", console.Output);
        Assert.Equal(boxes, track.CommandHistory.Any(item => item.Command is SessionAbortCommand));
    }

    [Fact]
    public async Task TheAnswerGoesToTheCarAskedAboutAfterPickingTheOther()
    {
        TrackSession track = CreateTrackSession(SessionKind.Qualifying);
        string driver = track.GetSnapshot().PlayerCars[0].DriverName;
        Assert.Null(track.Submit(new SessionRunCommand(driver, TyreCompound.Soft)));
        for (int tick = 0; tick < 20 && track.GetSnapshot().LapWorthFinishing(1) != true; tick++)
        {
            track.Step();
        }

        await Play(
            new TestConsole().Width(80).Height(24),
            track,
            "box".Select(Char).Append(Key(ConsoleKey.Enter)).Append(Char('2')).Append(Char('+')).Append(Char('y')).ToArray());

        Assert.Equal(driver, track.CommandHistory.Select(item => item.Command).OfType<SessionAbortCommand>().Single().DriverName);
    }

    [Fact]
    public async Task TheRaceKeepsItsSizeBetweenTwoTutorialCards()
    {
        var first = new TutorialStep("PACE", new[] { "One." }, "Press `+`.", (_, now) => now.PaceChanges > 0);
        var second = new TutorialStep("LATER", new[] { "One." }, "Wait.", (_, _) => false);
        var console = new TestConsole().Width(80).Height(24);
        // The race stands still, so the second card never comes up.
        await Play(
            console,
            RaceViewer.CreateTutorialSession(RaceViewer.TutorialLaps, 3),
            new[] { Char('+'), Char('1') },
            new RaceTutorial(new[] { first, second }));

        string[] lines = console.Output.Replace("\r", string.Empty).Split('\n');
        int[] tops = Enumerable.Range(0, lines.Length).Where(row => lines[row].Contains("LAP 0/")).ToArray();
        int[] cards = Enumerable.Range(0, lines.Length).Where(row => lines[row].Contains("TUTORIAL · ")).ToArray();
        Assert.Contains(cards, row => lines[row].Contains("1/2 · PACE"));
        Assert.Contains(cards, row => lines[row].Contains("1/2 · DONE"));
        Assert.Equal(tops.Length, cards.Length);
        Assert.All(tops.Zip(cards), pair => Assert.Equal(24 - TutorialCard.Height, pair.Second - pair.First));
    }

    [Fact]
    public async Task TheQuestionBeforeQuittingIsInTheDecisionBar()
    {
        var console = new TestConsole().Width(80).Height(24);
        await Play(
            console,
            RaceViewer.CreateTutorialSession(RaceViewer.TutorialLaps, 3),
            "quit".Select(Char).Append(Key(ConsoleKey.Enter)).ToArray());

        Assert.Contains("RACE  QUIT? Both cars retire (DNF).", console.Output);
        Assert.Contains("Y Leave the race  N Stay", console.Output);
        // Asked in one place only.
        Assert.DoesNotContain("Press Y to leave", console.Output);
    }

    [Fact]
    public async Task TypingClosesTheMenuAndStartsTheOrder()
    {
        var console = new TestConsole().Width(120).Height(30);
        var session = RaceViewer.CreateTutorialSession(RaceViewer.TutorialLaps, 3);
        var keys = new List<ConsoleKeyInfo> { Key(ConsoleKey.Enter) };
        keys.AddRange("box soft".Select(Char));
        keys.Add(Key(ConsoleKey.Enter));
        await Play(console, session, keys);

        Assert.Contains(session.CommandHistory, command => command.Command is PitCommand { Tyre: TyreCompound.Soft });
    }

    [Theory]
    [InlineData('y', true)]
    [InlineData('Y', true)]
    [InlineData('n', false)]
    public void YAndNAnswerTheCarThatAskedWithoutPickingItFirst(char key, bool boxes)
    {
        Assert.Equal(boxes ? RaceHotkeyAction.AnswerYes : RaceHotkeyAction.AnswerNo, HotkeyMap.Map(Char(key)));
        RaceSimulationSession session = RunToStopCall(out string asked);
        var controller = new PitWallCommandController(session);
        int car = session.GetView(Guid.Empty).OwnCars!.Single(own => own.DriverName == asked).CarNumber!.Value;
        string other = session.GetView(Guid.Empty).OwnCars!.Single(own => own.DriverName != asked).DriverName;
        controller.SelectCar(3 - car, 2);
        while (session.GetView(Guid.Empty).Radio!.Messages.Any(message => message.NeedsReply && message.Recipient == other))
        {
            // The selected car's own question comes first: settle it.
            controller.Answer(yes: false);
        }

        CommandProcessingResult answer = controller.Answer(boxes);

        Assert.True(answer.Succeeded, answer.Feedback);
        Assert.Contains(boxes ? "box this lap" : "staying out", answer.Feedback);
        Assert.Contains(asked.Split(' ')[^1], answer.Feedback);
        Assert.Equal(boxes, controller.HasPitCall(car));
        Assert.False(controller.HasPitCall(3 - car));
        Assert.Equal(boxes, session.CommandHistory.Any(command => command.Command is PitCommand pit && pit.DriverName == asked));
        Assert.DoesNotContain(session.GetView(Guid.Empty).Radio!.Messages, message => message.NeedsReply && message.Recipient == asked);
    }

    [Fact]
    public void YWithNothingAskedGivesNoOrder()
    {
        RaceSimulationSession session = RunToStopCall(out _);
        var controller = new PitWallCommandController(session);
        while (session.GetView(Guid.Empty).Radio!.Messages.Any(message => message.NeedsReply))
        {
            controller.Answer(yes: false);
        }

        int orders = session.CommandHistory.Count;
        CommandProcessingResult answer = controller.Answer(yes: true);

        Assert.False(answer.Succeeded);
        Assert.Contains("no question waiting", answer.Feedback);
        Assert.Equal(orders, session.CommandHistory.Count);
    }

    [Fact]
    public void WhileQuittingIsAskedYAndNAnswerThatAndNotTheEngineer()
    {
        RaceSimulationSession session = RunToStopCall(out _);
        var controller = new PitWallCommandController(session);
        controller.Process("quit");
        Assert.Contains("Press Y to leave, N to stay", controller.Feedback);

        controller.Answer(yes: false);
        Assert.False(controller.QuitRequested);
        Assert.Contains(session.GetView(Guid.Empty).Radio!.Messages, message => message.NeedsReply);

        controller.Process("quit");
        controller.Answer(yes: true);
        Assert.True(controller.QuitRequested);
        Assert.DoesNotContain(session.CommandHistory, command => command.Command is PitCommand);
    }

    [Theory]
    [InlineData("box", "pit now")]
    [InlineData("box soft", "pit now soft")]
    [InlineData("box now h", "pit now hard")]
    [InlineData("BOX in 3 hard", "pit in 3 hard")]
    [InlineData("box cancel", "pit cancel")]
    public void BoxIsAPitCallInTheRace(string typed, string same)
    {
        Assert.Equal(CommandParser.Parse(same).Command, CommandParser.Parse(typed).Command);
        Assert.NotNull(CommandParser.Parse(typed).Command);
    }

    [Theory]
    [InlineData("pit")]
    [InlineData("pit now")]
    [InlineData("box")]
    public void PitBringsACarInDuringPracticeToo(string typed)
    {
        SessionInput parsed = SessionScreenHost.Parse(typed, 2, new[] { "Ada Vale", "Bo Reyes" });
        Assert.Equal(new SessionAbortCommand("Bo Reyes"), parsed.Command);
    }

    private static (OrderMenu Menu, OrderMenuResult Last) Drive(string keys, RaceView view)
    {
        Func<int, OrderMenuLevel> build = OrderMenu.ForRace(view, 1, pitCalled: false);
        var menu = new OrderMenu();
        menu.Open();
        OrderMenuResult last = new();
        foreach (string key in keys.Split(','))
        {
            Assert.NotNull(menu.View(build));
            last = menu.Handle(Key(Named(key)), build)!;
        }

        return (menu, last);
    }

    private static RaceSimulationSession RunToStopCall(out string asked)
    {
        RaceSimulationSession session = RaceViewer.CreateTutorialSession(RaceViewer.TutorialLaps, 1);
        while (!session.IsFinished)
        {
            if (session.GetView(Guid.Empty).Radio!.Messages.LastOrDefault(message => message.AsksForStop) is RadioMessageView call)
            {
                asked = call.Recipient;
                return session;
            }

            session.Step();
        }

        throw new InvalidOperationException("The engineer never asked for a stop.");
    }

    private static TrackSession CreateTrackSession(SessionKind kind)
    {
        GameSession game = GameSession.Create(2026, new NamePools(
            Enumerable.Range(1, 12).Select(index => $"Team {index}").ToArray(),
            Enumerable.Range(1, 30).Select(index => $"Driver {index}").ToArray(),
            Enumerable.Range(1, 4).Select(index => $"Staff {index}").ToArray()));
        Assert.True(game.Execute(new CreateTeamCommand("Northstar")).Succeeded);
        return game.CreateRehearsal().CreateTrackSession(kind, simulate: false);
    }

    /// <summary>Plays the keys, each after the last one has been drawn, then leaves the race.</summary>
    private static async Task Play(
        TestConsole console,
        RaceSimulationSession session,
        IReadOnlyList<ConsoleKeyInfo> keys,
        RaceTutorial? tutorial = null)
    {
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        int frames = 0;
        var host = new PitWallScreenHost(
            console,
            session,
            Guid.Empty,
            new Theme(noColor: true),
            // The race stands still, so the laps in the menu are known.
            new RacePacer((_, token) => Task.Delay(Timeout.Infinite, token)),
            new KeysAfterFrames(keys, () => Volatile.Read(ref frames), stop.Cancel),
            frameDelay: (_, token) =>
            {
                Interlocked.Increment(ref frames);
                return Task.Delay(1, token);
            },
            tutorial: tutorial);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => host.RunAsync(1, stop.Token));
    }

    /// <summary>The same for practice and qualifying, with the clock standing still.</summary>
    private static async Task Play(TestConsole console, TrackSession track, IReadOnlyList<ConsoleKeyInfo> keys)
    {
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        int frames = 0;
        var host = new SessionScreenHost(
            console,
            track,
            "Northstar",
            "Silverstone",
            new Theme(noColor: true),
            pacer: new RacePacer((_, token) => Task.Delay(Timeout.Infinite, token)),
            keyInput: new KeysAfterFrames(keys, () => Volatile.Read(ref frames), stop.Cancel),
            frameDelay: (_, token) =>
            {
                Interlocked.Increment(ref frames);
                return Task.Delay(1, token);
            });
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => host.RunAsync(1, stop.Token));
    }

    private static ConsoleKey Named(string key) => key switch
    {
        "Left" => ConsoleKey.LeftArrow,
        "Right" => ConsoleKey.RightArrow,
        "Up" => ConsoleKey.UpArrow,
        "Down" => ConsoleKey.DownArrow,
        "Escape" => ConsoleKey.Escape,
        _ => ConsoleKey.Enter
    };

    private static ConsoleKeyInfo Key(ConsoleKey key) => new(key == ConsoleKey.Enter ? '\r' : '\0', key, false, false, false);

    private static ConsoleKeyInfo Char(char value) => new(value, ConsoleKey.NoName, false, false, false);

    /// <summary>Sends each key once the screen has been drawn twice since the last one.</summary>
    private sealed class KeysAfterFrames : IRaceKeyInput
    {
        private readonly IReadOnlyList<ConsoleKeyInfo> _keys;
        private readonly Func<int> _frames;
        private readonly Action _done;

        public KeysAfterFrames(IReadOnlyList<ConsoleKeyInfo> keys, Func<int> frames, Action done)
        {
            _keys = keys;
            _frames = frames;
            _done = done;
        }

        public async Task ReadKeysAsync(ChannelWriter<ConsoleKeyInfo> writer, CancellationToken cancellationToken)
        {
            foreach (ConsoleKeyInfo key in _keys)
            {
                writer.TryWrite(key);
                int drawn = _frames();
                while (_frames() < drawn + 2)
                {
                    await Task.Delay(1, cancellationToken);
                }
            }

            _done();
        }
    }
}
