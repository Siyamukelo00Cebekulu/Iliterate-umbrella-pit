using PaddockMaster.Cli;
using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Cli.RaceDisplay.Session;
using PaddockMaster.Cli.RaceDisplay.Tutorial;
using PaddockMaster.Cli.Screens;
using PaddockMaster.Cli.Title;
using PaddockMaster.Core;
using Spectre.Console.Testing;

namespace PaddockMaster.Tests;

public sealed class FirstSessionTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "pm-tutorial-" + Path.GetRandomFileName());

    [Fact]
    public void AFirstTimePlayerIsOfferedTheWelcomeAndNoCardsUntilTheyStart()
    {
        var tutorial = new FirstSessionTutorial();

        Assert.True(tutorial.OffersWelcome);
        Assert.False(tutorial.Active);
        Assert.Null(tutorial.TipFor("TEAM HQ"));

        tutorial.Start();
        Assert.Equal(TutorialStop.Hq, tutorial.Current);
        Assert.Equal("TEAM HQ", tutorial.TipFor("TEAM HQ")!.Title);
    }

    [Fact]
    public void TheStepsFollowThePlayerFromTeamHqThroughTheRehearsalWeekend()
    {
        var tutorial = new FirstSessionTutorial(new TutorialProgress(Started: true));

        // A screen out of turn changes nothing; its card points back to Team HQ.
        tutorial.Visit(TutorialStop.Staff);
        Assert.Equal(TutorialStop.Hq, tutorial.Current);
        FirstSessionTip back = tutorial.TipFor("STAFF")!;
        Assert.Equal("NEXT: TEAM HQ", back.Title);
        Assert.Contains("`ESC`", back.Task);

        tutorial.Visit(TutorialStop.Parts);
        Assert.Equal(TutorialStop.Parts, tutorial.Current);
        Assert.Equal(2, tutorial.TipFor("CAR & PARTS · NO-01")!.Step);
        // Team HQ now points the way instead of explaining itself.
        Assert.Equal("NEXT: CAR & PARTS", tutorial.TipFor("TEAM HQ")!.Title);

        tutorial.Visit(TutorialStop.Development);
        Assert.Equal(3, tutorial.TipFor("DEVELOPMENT · FLOOR")!.Step);
        Assert.False(tutorial.Complete(TutorialStop.Development));
        Assert.Equal(TutorialStop.Staff, tutorial.Current);

        tutorial.Visit(TutorialStop.TeamView);
        Assert.Equal(TutorialStop.TeamView, tutorial.Current);
        tutorial.Complete(TutorialStop.TeamView);
        Assert.Equal(TutorialStop.Practice, tutorial.Current);
        Assert.Equal(6, tutorial.TipFor("CIRCUIT GUIDE · SPA")!.Step);
        Assert.Equal("NEXT: PRACTICE", tutorial.TipFor("TEAM HQ")!.Title);

        // The rehearsal weekend goes in order: the race can't be ticked off first.
        Assert.False(tutorial.Complete(TutorialStop.Race));
        Assert.Equal(TutorialStop.Practice, tutorial.Current);
        Assert.False(tutorial.Complete(TutorialStop.Practice));
        Assert.Equal("NEXT: QUALIFYING", tutorial.TipFor("TEAM HQ")!.Title);
        Assert.False(tutorial.Complete(TutorialStop.Qualifying));
        Assert.Equal("NEXT: RACE", tutorial.TipFor("TEAM HQ")!.Title);
        Assert.NotNull(tutorial.WeekendLock);
        Assert.True(tutorial.Complete(TutorialStop.Race));

        Assert.False(tutorial.Active);
        Assert.Null(tutorial.WeekendLock);
        Assert.False(tutorial.OffersWelcome);
        Assert.Null(tutorial.TipFor("TEAM HQ"));
    }

    [Fact]
    public void SkippingStopsTheCardsAndRestartingBeginsAtStepOne()
    {
        var tutorial = new FirstSessionTutorial(new TutorialProgress(Started: true, Done: new[] { 1, 2 }));

        tutorial.Skip();
        Assert.False(tutorial.Active);
        Assert.False(tutorial.OffersWelcome);

        tutorial.Restart();
        Assert.Equal(TutorialStop.Hq, tutorial.Current);
        Assert.False(tutorial.IsDone(TutorialStop.Parts));
    }

    [Fact]
    public void EachCareerKeepsItsOwnProgressAndANewGameStartsAfresh()
    {
        string saves = Path.Combine(_folder, "saves");
        TutorialProgressStore first = TutorialProgressStore.ForSlot(saves, "Slot 1");
        Assert.Equal(Path.Combine(_folder, "tutorial", SaveSlotStore.ToFileName("Slot 1") + ".json"), first.Path);

        var tutorial = new FirstSessionTutorial(first.Open(newCareer: true), first.Save);
        Assert.True(tutorial.OffersWelcome);
        tutorial.Start();
        tutorial.Visit(TutorialStop.Parts);

        // Quitting and loading the same career carries on where it was.
        TutorialProgress loaded = TutorialProgressStore.ForSlot(saves, "Slot 1").Open(newCareer: false);
        Assert.True(loaded.Started);
        Assert.Equal(new[] { 1 }, loaded.Steps);

        // Another slot is another career, with its own welcome.
        TutorialProgressStore second = TutorialProgressStore.ForSlot(saves, "Slot 2");
        Assert.NotEqual(first.Path, second.Path);
        Assert.True(new FirstSessionTutorial(second.Open(newCareer: true)).OffersWelcome);
        Assert.Equal(new[] { 1 }, first.Load()!.Steps);

        // A new game in a used slot starts from the welcome again.
        var replaced = new FirstSessionTutorial(TutorialProgressStore.ForSlot(saves, "Slot 1").Open(newCareer: true));
        Assert.True(replaced.OffersWelcome);
        Assert.Empty(first.Load()!.Steps);

        // A career saved before the tutorial existed: no welcome, Office ▸ Tutorial instead.
        var older = new FirstSessionTutorial(TutorialProgressStore.ForSlot(saves, "Slot 3").Open(newCareer: false));
        Assert.False(older.OffersWelcome);
        Assert.False(older.Active);

        File.WriteAllText(first.Path, "{ not json");
        Assert.False(first.Open(newCareer: false).Started);
    }

    [Fact]
    public void DeletingACareerForgetsItsTutorialProgress()
    {
        string saves = Path.Combine(_folder, "saves");
        TutorialProgressStore store = TutorialProgressStore.ForSlot(saves, "Slot 1");
        store.Save(new TutorialProgress(Started: true, Done: new[] { 1 }));

        store.Delete();
        store.Delete();

        Assert.False(File.Exists(store.Path));
        Assert.Null(store.Load());
    }

    [Fact]
    public void AfterEachKeyTheScreenThePlayerLandsOnSaysTheNextKey()
    {
        var tutorial = new FirstSessionTutorial(new TutorialProgress(Started: true, Done: new[] { 1 }));
        string Task(string screen) => tutorial.TipFor(screen, new())!.Task;

        Assert.Contains("`D`", Task("CAR & PARTS · NO-01"));
        tutorial.VisitDevelopment(projectRunning: false);
        Assert.Contains("`ENTER`", Task("DEVELOPMENT · FLOOR"));

        // The project starts: the card moves on with the player, one key at a time.
        Assert.False(tutorial.Complete(TutorialStop.Development));
        Assert.Equal("NEXT: STAFF", tutorial.TipFor("DEVELOPMENT · FLOOR")!.Title);
        Assert.Contains("`ESC`", Task("DEVELOPMENT · FLOOR"));
        Assert.Contains("`ESC`", Task("CAR & PARTS · NO-01"));
        Assert.Contains("`S`", Task("TEAM HQ"));

        tutorial.Visit(TutorialStop.Staff);
        Assert.Contains("`V`", Task("STAFF"));
    }

    [Fact]
    public void AProjectStartedBeforeTheDevelopmentCardCountsAsThatStepDone()
    {
        var waiting = new FirstSessionTutorial(new TutorialProgress(Started: true, Done: new[] { 1, 2 }));
        waiting.VisitDevelopment(projectRunning: false);
        Assert.Equal(TutorialStop.Development, waiting.Current);

        // Slots full or the part already building: the card can't ask for another.
        var started = new FirstSessionTutorial(new TutorialProgress(Started: true, Done: new[] { 1, 2 }));
        started.VisitDevelopment(projectRunning: true);
        Assert.Equal(TutorialStop.Staff, started.Current);

        // Opening the upgrades from Car & parts finishes that step first.
        var fromParts = new FirstSessionTutorial(new TutorialProgress(Started: true, Done: new[] { 1 }));
        fromParts.VisitDevelopment(projectRunning: true);
        Assert.Equal(TutorialStop.Staff, fromParts.Current);
    }

    [Fact]
    public void EveryPointerAsksForOneKeyAndFitsTheCard()
    {
        const int inner = 76;
        string[] screens = { "TEAM HQ", "CAR & PARTS · NO-01", "DEVELOPMENT · FLOOR", "STAFF", "TEAM VIEW", "CIRCUIT GUIDE · SPA" };
        var contexts = new FirstSessionTutorial.HqContext[] { new(), new(CarOpen: false) };
        foreach (TutorialStop current in Enum.GetValues<TutorialStop>())
        {
            var tutorial = new FirstSessionTutorial(
                new TutorialProgress(Started: true, Done: Enumerable.Range(1, (int)current - 1).ToArray()));
            foreach (string screen in screens)
            {
                foreach (FirstSessionTutorial.HqContext hq in contexts)
                {
                    FirstSessionTip tip = tutorial.TipFor(screen, hq)!;
                    Assert.NotNull(tip);
                    Assert.All(tip.Lines, line => Assert.True(TutorialCard.Plain(line).Length <= inner, line));
                    Assert.True(TutorialCard.Plain(tip.Task).Length <= inner - 2, tip.Task);
                    if (tip.Title.StartsWith("NEXT:", StringComparison.Ordinal))
                    {
                        Assert.True(tip.Task.Count(character => character == '`') == 2, $"{screen} → {current}: {tip.Task}");
                    }
                }
            }
        }

        // The steps whose cards used to chain keys now ask for one.
        foreach (TutorialStop stop in new[] { TutorialStop.Parts, TutorialStop.Development, TutorialStop.Practice })
        {
            string task = FirstSessionTutorial.Tip(stop, new()).Task;
            Assert.True(task.Count(character => character == '`') == 2, task);
        }
    }

    [Fact]
    public void TeamHqAsksForAKeyThatWorksInEachPhase()
    {
        var tutorial = new FirstSessionTutorial(new TutorialProgress(Started: true));

        string setup = tutorial.TipFor("TEAM HQ", new(CarOpen: false))!.Task;
        Assert.Contains("green bar", setup);
        Assert.Contains("`C`", tutorial.TipFor("TEAM HQ", new())!.Task);

        var weekend = new FirstSessionTutorial(new TutorialProgress(Started: true, Done: new[] { 1, 2, 3, 4, 5 }));
        Assert.Contains(FirstSessionTutorial.TryPractice, weekend.TipFor("TEAM HQ", new())!.Task);
        Assert.Contains("nothing in it counts", weekend.TipFor("TEAM HQ", new())!.Task);
    }

    [Fact]
    public void EveryTipFitsTheCardWithoutBeingCut()
    {
        const int inner = 76;
        var contexts = new FirstSessionTutorial.HqContext[] { new(), new(CarOpen: false) };
        foreach (TutorialStop stop in Enum.GetValues<TutorialStop>())
        {
            int[] done = Enumerable.Range(1, (int)stop - 1).ToArray();
            var tutorial = new FirstSessionTutorial(new TutorialProgress(Started: true, Done: done));
            foreach (FirstSessionTutorial.HqContext hq in contexts)
            {
                FirstSessionTip[] tips =
                {
                    FirstSessionTutorial.Tip(stop, hq),
                    tutorial.TipFor("TEAM HQ", hq)!
                };
                foreach (FirstSessionTip tip in tips)
                {
                    Assert.All(tip.Lines, line => Assert.True(TutorialCard.Plain(line).Length <= inner, line));
                    Assert.True(TutorialCard.Plain(tip.Task).Length <= inner - 2, tip.Task);
                }
            }
        }

        foreach (IReadOnlyList<TutorialStep> steps in new[]
        {
            FirstSessionTutorial.PracticeSteps(),
            FirstSessionTutorial.QualifyingSteps(),
            RaceTutorial.DefaultSteps()
        })
        {
            for (int index = 0; index < steps.Count; index++)
            {
                var console = new TestConsole().Width(80);
                console.Write(TutorialCard.Build(new Theme(), steps[index], index + 1, steps.Count, paused: true, width: 80));
                Assert.DoesNotContain("...", console.Output);
                Assert.DoesNotContain("`", console.Output);
            }
        }
    }

    [Fact]
    public void TeamHqShowsTheCardAndStillTheWholeMenuAtEightyByTwentyFour()
    {
        GameSession session = CreateSession(startSeason: true);
        var tutorial = new FirstSessionTutorial(new TutorialProgress(Started: true));
        var console = new TestConsole().Width(80).Height(24);
        ManagementScreen screen = CreateScreen(console, session, Keys(ConsoleKey.Escape, ConsoleKey.Enter));
        screen.Tutorial = title => tutorial.TipFor(title);
        List<MenuItem> items = HomeMenu.Build(session);

        string chosen = screen.Home(items, key => key.Key == ConsoleKey.Escape ? "Skip tutorial" : null);

        Assert.Equal("Skip tutorial", chosen);
        string[] frame = LastFrame(console.Output);
        Assert.Equal(23, frame.Length);
        Assert.All(frame, line => Assert.Equal(80, line.Length));
        string text = string.Join('\n', frame);
        Assert.Contains("TUTORIAL 1 OF 8 · TEAM HQ", text);
        Assert.Contains("▶ Press C for Car & parts", text);
        Assert.Contains("Car & parts", text[..text.IndexOf("TUTORIAL 1 OF 8", StringComparison.Ordinal)]);
        Assert.Contains("Exit", text);
        // The card stands in for the key hints.
        Assert.DoesNotContain("ARROWS move  ENTER select", text);
    }

    [Fact]
    public void TeamHqKeepsTheWholeMenuWhenAMessageShowsWithTheCard()
    {
        GameSession session = CreateSession(startSeason: true);
        var tutorial = new FirstSessionTutorial(new TutorialProgress(Started: true));
        var console = new TestConsole().Width(80).Height(24);
        ManagementScreen screen = CreateScreen(console, session, Keys(ConsoleKey.Escape));
        screen.Tutorial = title => tutorial.TipFor(title);
        screen.SetStatus("Season started. Targets: a driver in the top 8 and P6 in the constructors.");
        List<MenuItem> items = HomeMenu.Build(session);

        screen.Home(items, key => key.Key == ConsoleKey.Escape ? "Skip tutorial" : null);

        string text = string.Join('\n', LastFrame(console.Output));
        Assert.Contains("Season started.", text);
        Assert.Contains("Exit", text);
        Assert.Contains("TUTORIAL 1 OF 8 · TEAM HQ", text);
    }

    [Fact]
    public void ScreensWithACardGiveTheirBodyThreeFewerRows()
    {
        GameSession session = CreateSession(startSeason: true);
        var tutorial = new FirstSessionTutorial(new TutorialProgress(Started: true, Done: new[] { 1, 2, 3 }));
        var console = new TestConsole().Width(80).Height(24);
        ManagementScreen screen = CreateScreen(console, session, Keys(ConsoleKey.Escape));
        int without = screen.BodyRows;
        screen.Tutorial = title => tutorial.TipFor(title);
        int rows = 0;

        screen.Browse("Staff", 0, 0, (_, _) =>
        {
            rows = screen.BodyRows;
            return new[] { "body" };
        }, "hints");

        Assert.Equal(without - 3, rows);
        string text = string.Join('\n', LastFrame(console.Output));
        Assert.Contains("TUTORIAL 4 OF 8 · STAFF", text);
        Assert.Contains("Press V for the team view", text);
    }

    [Fact]
    public void WelcomeAndReadingAScreenFitEightyByTwentyFour()
    {
        GameSession session = CreateSession(startSeason: false);
        var tutorial = new FirstSessionTutorial(new TutorialProgress(Started: true, Done: new[] { 1 }));
        var renderer = new WelcomeRenderer(new Theme());

        foreach (Func<int, IReadOnlyList<string>> page in new Func<int, IReadOnlyList<string>>[]
        {
            width => renderer.Welcome("Northstar", tutorial, 0, width),
            width => renderer.Reading("R9 420 000", width)
        })
        {
            var console = new TestConsole().Width(80).Height(24);
            ManagementScreen screen = CreateScreen(console, session, Keys(ConsoleKey.Escape));
            screen.Browse("Welcome", 0, 0, (_, width) => page(width), WelcomeRenderer.WelcomeHints);

            string[] frame = LastFrame(console.Output);
            Assert.Equal(23, frame.Length);
            Assert.All(frame, line => Assert.Equal(80, line.Length));
            Assert.True(page(76).Count <= screen.BodyRows);
            Assert.All(page(76), line => Assert.True(Spectre.Console.Markup.Remove(line).Length <= 76, line));
        }

        string welcome = Spectre.Console.Markup.Remove(string.Join('\n', renderer.Welcome("Northstar", tutorial, 0, 76)));
        Assert.Contains("CONTINUE TUTORIAL", welcome);
        Assert.Contains("✓1 Team HQ", welcome);
        Assert.Contains("Skip for now", welcome);
    }

    [Fact]
    public void OfficeOffersTheTutorialOnlyWhenItIsNotRunning()
    {
        GameSession session = CreateSession(startSeason: true);

        Assert.DoesNotContain(HomeMenu.Build(session), item => item.Label == "Tutorial");
        Assert.DoesNotContain(
            HomeMenu.Build(session, new FirstSessionTutorial(new TutorialProgress(Started: true))),
            item => item.Label == "Tutorial");
        Assert.Contains(
            HomeMenu.Build(session, new FirstSessionTutorial(new TutorialProgress(Skipped: true))),
            item => item.Label == "Tutorial");
    }

    [Fact]
    public void TheSeasonWeekendIsLockedUntilTheRehearsalIsDone()
    {
        GameSession session = CreateSession(startSeason: true);
        var tutorial = new FirstSessionTutorial(new TutorialProgress(Started: true, Done: new[] { 1, 2, 3, 4, 5 }));

        List<MenuItem> items = HomeMenu.Build(session, tutorial);
        Assert.Equal(FirstSessionTutorial.TryPractice, items[HomeLayout.From(items).Primary!.Value].Label);
        Assert.NotNull(Item(items, FirstSessionTutorial.TryQualifying).Locked);
        Assert.NotNull(Item(items, FirstSessionTutorial.TryRace).Locked);
        // Only the session that is due shows, locked, with no sim beside it.
        Assert.Equal(tutorial.WeekendLock, Item(items, "Practice").Locked);
        Assert.DoesNotContain(items, item => item.Label is "Qualifying" or "Start the race" or
            "Sim practice" or "Sim qualifying");
        Assert.Equal(tutorial.WeekendLock, Item(items, "Tutorial race").Locked);

        tutorial.Complete(TutorialStop.Practice);
        items = HomeMenu.Build(session, tutorial);
        Assert.DoesNotContain(items, item => item.Label == FirstSessionTutorial.TryPractice);
        Assert.Equal(FirstSessionTutorial.TryQualifying, items[HomeLayout.From(items).Primary!.Value].Label);

        tutorial.Complete(TutorialStop.Qualifying);
        Assert.Equal(FirstSessionTutorial.TryRace, HomeMenu.Build(session, tutorial)[0].Label);
        Assert.Null(HomeMenu.Build(session, tutorial)[0].Locked);

        tutorial.Complete(TutorialStop.Race);
        items = HomeMenu.Build(session, tutorial);
        Assert.DoesNotContain(items, item => item.Label.StartsWith("Try ", StringComparison.Ordinal));
        // Nothing waits for the tutorial any more; the summary waits for a race.
        Assert.Equal("Race summary", Assert.Single(items, item => item.Locked is not null).Label);
        Assert.Equal("Practice", items[HomeLayout.From(items).Primary!.Value].Label);
        Assert.Contains(items, item => item.Label == "Sim practice");
    }

    [Fact]
    public void EnterOnALockedSessionSaysWhyAndTheMenuStillFitsEightyByTwentyFour()
    {
        GameSession session = CreateSession(startSeason: true);
        var tutorial = new FirstSessionTutorial(new TutorialProgress(Started: true, Done: new[] { 1, 2, 3, 4, 5 }));
        var console = new TestConsole().Width(80).Height(24);
        ManagementScreen screen = CreateScreen(
            console,
            session,
            Keys(ConsoleKey.DownArrow, ConsoleKey.Enter, ConsoleKey.Escape));
        screen.Tutorial = title => tutorial.TipFor(title, new());

        string chosen = screen.Home(
            HomeMenu.Build(session, tutorial),
            key => key.Key == ConsoleKey.Escape ? "Skip tutorial" : null);

        // ENTER on the locked Try qualifying explained itself instead of choosing it.
        Assert.Equal("Skip tutorial", chosen);
        string[] frame = LastFrame(console.Output);
        Assert.Equal(23, frame.Length);
        Assert.All(frame, line => Assert.Equal(80, line.Length));
        string text = string.Join('\n', frame);
        Assert.Contains("Try practice comes first.", text);
        Assert.Contains("× Try the race", text);
        Assert.Contains("× Practice", text);
        Assert.Contains("× Tutorial race", text);
        Assert.Contains("Exit", text);
        Assert.Contains("TUTORIAL 6 OF 8 · NEXT: PRACTICE", text);
    }

    [Theory]
    [InlineData(SessionKind.Practice, "TUTORIAL · 1/7 · PRACTICE")]
    [InlineData(SessionKind.Qualifying, "TUTORIAL · 1/5 · QUALIFYING")]
    public void TheRehearsalSessionShowsItsCardUnderTheSessionAtEightyByTwentyFour(SessionKind kind, string heading)
    {
        GameSession session = CreateSession(startSeason: true);
        GameSession rehearsal = session.CreateRehearsal();
        TrackSession track = rehearsal.CreateTrackSession(kind, simulate: false);
        var host = new SessionScreenHost(
            new TestConsole(),
            track,
            "Northstar",
            "Spa",
            new Theme(),
            tutorial: new RaceTutorial(kind == SessionKind.Practice
                ? FirstSessionTutorial.PracticeSteps()
                : FirstSessionTutorial.QualifyingSteps()));

        host.StepTutorial();

        Assert.NotNull(host.Tutorial!.Current);
        Assert.True(host.IsPaused);
        var console = new TestConsole().Width(80).Height(24);
        console.Write(host.BuildFrame());
        string[] lines = console.Output.Replace("\r", string.Empty).TrimEnd('\n').Split('\n');
        Assert.Equal(24, lines.Length);
        Assert.All(lines, line => Assert.True(line.Length <= 80, line));
        string text = string.Join('\n', lines);
        Assert.Contains(heading, text);
        Assert.Contains("Press SPACE to start the clock.", text);
        Assert.Contains("YOUR CARS", text);
        Assert.Contains("MAP · SPA", text);
        Assert.Contains(kind == SessionKind.Practice ? "SETUP car 1" : "DROP ZONE", text);
        Assert.Contains("Press ENTER for all orders  1/2 car  ? help", text);
        Assert.Contains("Nothing in it counts for your career.", text);
        Assert.DoesNotContain("...", text);
    }

    [Theory]
    [InlineData(SessionKind.Practice, "long run", "PACE")]
    [InlineData(SessionKind.Qualifying, "run soft", "READ THE LAP")]
    public void CarsSentOutBeforeTheirCardsAreNotAskedForAgain(SessionKind kind, string run, string next)
    {
        GameSession session = CreateSession(startSeason: true);
        GameSession rehearsal = session.CreateRehearsal();
        TrackSession track = rehearsal.CreateTrackSession(kind, simulate: false);
        IReadOnlyList<TutorialStep> steps = kind == SessionKind.Practice
            ? FirstSessionTutorial.PracticeSteps()
            : FirstSessionTutorial.QualifyingSteps();
        var host = new SessionScreenHost(
            new TestConsole(),
            track,
            "Northstar",
            "Spa",
            new Theme(),
            // From the step after SPACE: those are the cards that ask for a run.
            tutorial: new RaceTutorial(steps.Skip(1).ToArray()));

        // Both cars go out first; once on track, a car refuses another run,
        // so a card asking for one again could never be done.
        host.Submit("2");
        host.Submit(run);
        host.Submit("1");
        host.Submit(run);
        track.Step();
        Assert.Contains("already on track", Rejected(host, run));
        host.StepTutorial();

        Assert.Equal(next, host.Tutorial!.Current!.Title);
    }

    [Theory]
    [InlineData(SessionKind.Practice)]
    [InlineData(SessionKind.Qualifying)]
    public async Task APlayerWhoDoesWhatEachCardAsksReachesTheEnd(SessionKind kind)
    {
        TrackSession track = CreateSession(startSeason: true).CreateRehearsal().CreateTrackSession(kind, simulate: false);
        IReadOnlyList<TutorialStep> steps = kind == SessionKind.Practice
            ? FirstSessionTutorial.PracticeSteps()
            : FirstSessionTutorial.QualifyingSteps();
        var tutorial = new RaceTutorial(steps);
        var player = new CardFollower(tutorial, track);
        // The player answers a card once per turn of the screen. Typing on a
        // real timer could press SPACE twice for one card on a busy machine,
        // which pauses the session for good.
        var clock = new RaceDisplay.LockstepRaceClock(() => track.IsFinished, player.Answer);
        var host = new SessionScreenHost(
            new TestConsole().Width(80).Height(24),
            track,
            "Northstar",
            "Spa",
            new Theme(),
            PaddockMaster.Cli.Help.HelpContent.Load(Path.Combine(AppContext.BaseDirectory, "content", "help.json")),
            new RacePacer(clock.PacerDelay),
            clock,
            clock.HostDelay,
            tutorial);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(50));

        await host.RunAsync(8, timeout.Token);

        Assert.True(tutorial.IsFinished, $"Stuck on {tutorial.Current?.Title}.");
        Assert.Equal(steps.Select(step => step.Title), player.Seen);
        Assert.Equal(2, track.CommandHistory.Select(item => item.Command).OfType<SessionRunCommand>().Select(run => run.DriverName).Distinct().Count());
        Assert.Equal(kind == SessionKind.Practice, track.CommandHistory.Any(item => item.Command is SessionSetupCommand));
    }

    /// <summary>Presses only the key the card on screen marks in its task, again if the card still asks next turn.</summary>
    private sealed class CardFollower(RaceTutorial tutorial, TrackSession track)
    {
        public List<string> Seen { get; } = new();

        public void Answer(System.Threading.Channels.ChannelWriter<ConsoleKeyInfo> writer)
        {
            TutorialStep? step = tutorial.Card;
            if (step is null)
            {
                if (track.IsFinished)
                {
                    Press(writer, "\r");
                }

                return;
            }

            if (Seen.LastOrDefault() != step.Title)
            {
                Seen.Add(step.Title);
            }

            // One key a card: after each, the card names the next.
            if (RaceDisplay.MenuKeys.Asked(step) is { Count: > 0 } keys)
            {
                writer.TryWrite(Assert.Single(keys));
            }
        }

        private static void Press(System.Threading.Channels.ChannelWriter<ConsoleKeyInfo> writer, string keys)
        {
            foreach (ConsoleKeyInfo key in RaceDisplay.MenuKeys.Keys(keys))
            {
                writer.TryWrite(key);
            }
        }
    }

    [Theory]
    [InlineData(SetupStage.NeedsRun, "Run")]
    [InlineData(SetupStage.NeedsBox, "Box")]
    [InlineData(SetupStage.Ready, "Setup")]
    [InlineData(SetupStage.OnFirstLap, null)]
    [InlineData(SetupStage.ComingIn, null)]
    public void TheSetupCardAsksOnlyForTheOrderThatWorksNow(SetupStage stage, string? order)
    {
        var tutorial = new RaceTutorial(new[] { FirstSessionTutorial.PracticeSteps().Single(step => step.Title == "SETUP") });
        tutorial.Update(new TutorialSignals(9, false, 1, PaddockMaster.Cli.RaceDisplay.Layouts.PitWallScreenFocus.PitWall, false, 1, 0, 1, 0, Setup: stage));

        string task = tutorial.Card!.Task;
        Assert.True(TutorialCard.Plain(task).Length <= 74, task);
        foreach (string word in new[] { "Run", "Box", "Setup" })
        {
            Assert.Equal(word == order, task.Contains($"{{{word}}}", StringComparison.Ordinal));
        }
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void TheLapCardOffersBoxOnlyForALapThatMissesTheCut(bool? worthFinishing, bool offersBox)
    {
        var tutorial = new RaceTutorial(new[] { FirstSessionTutorial.QualifyingSteps().Single(step => step.Title == "READ THE LAP") });
        tutorial.Update(new TutorialSignals(9, false, 1, PaddockMaster.Cli.RaceDisplay.Layouts.PitWallScreenFocus.PitWall, false, 1, 0, 1, 0, LapWorthFinishing: worthFinishing));

        Assert.True(TutorialCard.Plain(tutorial.Card!.Task).Length <= 74, tutorial.Card.Task);
        Assert.Equal(offersBox, tutorial.Card.Task.Contains("{Box}", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(SessionKind.Practice, "SEND A CAR OUT")]
    [InlineData(SessionKind.Qualifying, "SET A LAP")]
    public void TheSendACarOutCardFollowsTheClockStartingAtOnce(SessionKind kind, string title)
    {
        TrackSession track = CreateSession(startSeason: true).CreateRehearsal().CreateTrackSession(kind, simulate: false);
        var host = new SessionScreenHost(new TestConsole(), track, "Northstar", "Spa", new Theme(),
            tutorial: new RaceTutorial(kind == SessionKind.Practice
                ? FirstSessionTutorial.PracticeSteps()
                : FirstSessionTutorial.QualifyingSteps()));
        host.StepTutorial();

        host.Submit("p");
        host.StepTutorial();

        Assert.Equal(title, host.Tutorial!.Current!.Title);
        Assert.True(host.IsPaused);
    }

    [Theory]
    [InlineData(SessionKind.Practice, "SEND A CAR OUT", 1, "Press `UP` for a run of two laps.")]
    [InlineData(SessionKind.Practice, "SEND A CAR OUT", 2, "Press `ENTER` on {Soft}.")]
    [InlineData(SessionKind.Qualifying, "SET A LAP", 1, "Press `ENTER` on {Soft}.")]
    [InlineData(SessionKind.Qualifying, "BOTH CARS", 1, "Press `ENTER` on {Soft}.")]
    public void WithTheRunListOpenTheCardSaysUpAndDownSetTheLaps(SessionKind kind, string title, int laps, string task)
    {
        TutorialStep step = (kind == SessionKind.Practice ? FirstSessionTutorial.PracticeSteps() : FirstSessionTutorial.QualifyingSteps())
            .Single(item => item.Title == title);
        var menu = new PaddockMaster.Cli.RaceDisplay.Commands.OrderMenuView(
            $"RUN {laps} LAPS", new[] { "Soft", "Medium", "Hard" }, 0, Counts: true, List: "Run", Count: laps);
        var now = new TutorialSignals(
            9, true, title == "BOTH CARS" ? 2 : 1, PaddockMaster.Cli.RaceDisplay.Layouts.PitWallScreenFocus.PitWall, false, 1, 0, 0, 0, Menu: menu);

        TutorialStep card = step.Live!(step, now);

        Assert.Equal(task, card.Task);
        Assert.Contains("`UP`", card.Lines[0]);
        Assert.Contains("`DOWN`", card.Lines[0]);
        Assert.All(card.Lines, line => Assert.True(TutorialCard.Plain(line).Length <= 76, line));
    }

    [Theory]
    [InlineData(SessionKind.Practice)]
    [InlineData(SessionKind.Qualifying)]
    public void TheOrderLineNamesTheKeysForTheLapsOfARun(SessionKind kind)
    {
        TrackSession track = CreateSession(startSeason: true).CreateRehearsal().CreateTrackSession(kind, simulate: false);
        var menu = new PaddockMaster.Cli.RaceDisplay.Commands.OrderMenu();
        var build = PaddockMaster.Cli.RaceDisplay.Commands.OrderMenu.ForSession(track.GetSnapshot(), 1);
        menu.Open();
        menu.Handle(new ConsoleKeyInfo('\r', ConsoleKey.Enter, false, false, false), build);
        menu.Handle(new ConsoleKeyInfo('\0', ConsoleKey.UpArrow, false, false, false), build);

        // The room the order line has at 80 columns.
        string line = Spectre.Console.Markup.Remove(PaddockMaster.Cli.RaceDisplay.Commands.OrderMenu.Draw(new Theme(), menu.View(build)!, 68));

        Assert.Contains("RUN 2 LAPS", line);
        Assert.Contains("↑↓ laps", line);
        Assert.True(line.Length <= 68, line);
    }

    [Fact]
    public void BoxAsksFirstWhenAQualifyingLapIsOnForTheCut()
    {
        TrackSession track = CreateSession(startSeason: true).CreateRehearsal().CreateTrackSession(SessionKind.Qualifying, simulate: false);
        var host = new SessionScreenHost(new TestConsole(), track, "Northstar", "Spa", new Theme());
        host.Submit("run soft");
        for (int tick = 0; tick < 20 && track.GetSnapshot().LapWorthFinishing(1) is null; tick++)
        {
            track.Step();
        }

        // Few cars have a time this early, so the first lap is inside the cut.
        Assert.True(track.GetSnapshot().LapWorthFinishing(1));
        host.Submit("box");
        string Screen() => string.Join('\n', host.BuildLines().Select(Spectre.Console.Markup.Remove));
        Assert.Contains("Give the lap up?", Screen());
        Assert.DoesNotContain(track.CommandHistory, item => item.Command is SessionAbortCommand);

        // Other orders leave it open: it is still waiting for its answer.
        host.Submit("2");
        host.Submit("+");
        host.Submit("1");
        Assert.Contains("Give the lap up?", Screen());

        host.Submit("box");
        Assert.Contains("box, box", host.Feedback);
        Assert.Contains(track.CommandHistory, item => item.Command is SessionAbortCommand);
        Assert.DoesNotContain("Give the lap up?", Screen());
    }

    [Fact]
    public void TheQuestionAboutALapGoesWhenTheLapIsOver()
    {
        TrackSession track = CreateSession(startSeason: true).CreateRehearsal().CreateTrackSession(SessionKind.Qualifying, simulate: false);
        var host = new SessionScreenHost(new TestConsole(), track, "Northstar", "Spa", new Theme());
        host.Submit("run soft");
        for (int tick = 0; tick < 20 && track.GetSnapshot().LapWorthFinishing(1) != true; tick++)
        {
            track.Step();
        }

        host.Submit("box");
        string Screen() => string.Join('\n', host.BuildLines().Select(Spectre.Console.Markup.Remove));
        while (track.GetSnapshot().Cars.Single(car => car.CarNumber == 1).State == SessionCarState.Flying)
        {
            Assert.Contains("Give the lap up?", Screen());
            track.Step();
        }

        Assert.DoesNotContain("Give the lap up?", Screen());
    }

    [Theory]
    [InlineData(80, 24)]
    [InlineData(120, 40)]
    public void TheSessionKeepsItsSizeBetweenTwoCards(int width, int height)
    {
        TrackSession track = CreateSession(startSeason: true).CreateRehearsal().CreateTrackSession(SessionKind.Practice, simulate: false);
        var never = new TutorialStep("LATER", new[] { "One." }, "Wait.", (_, _) => false);
        var first = new TutorialStep("PACE", new[] { "One." }, "Press `+`.", (_, now) => now.PaceChanges > 0);
        var console = new TestConsole().Width(width).Height(height);
        var host = new SessionScreenHost(console, track, "Northstar", "Spa", new Theme(), tutorial: new RaceTutorial(new[] { first, never }));
        string[] Frame()
        {
            var shown = new TestConsole().Width(width).Height(height);
            shown.Write(host.BuildFrame());
            return shown.Output.TrimEnd('\n').Replace("\r", string.Empty).Split('\n');
        }

        // From before the first card to between two of them, every panel stays where it is.
        static int[] Edges(string[] lines) => lines.Select((line, row) => (line, row))
            .Where(item => item.line.StartsWith('╭') || item.line.StartsWith('╰') || item.line.StartsWith('╔'))
            .Select(item => item.row).ToArray();
        string[] before = Frame();
        host.StepTutorial();
        string[] card = Frame();
        host.Submit("+");
        host.StepTutorial();
        string[] between = Frame();

        Assert.Contains("PACE", string.Join('\n', card));
        Assert.Contains("TUTORIAL · 1/2 · DONE", string.Join('\n', between));
        Assert.Equal(Edges(card), Edges(before));
        Assert.Equal(Edges(card), Edges(between));
        Assert.Contains("DRIVER FEEDBACK", string.Join('\n', card));
    }

    [Fact]
    public void TeamHqShowsTheSameRainAsTheCircuitGuide()
    {
        GameSession session = CreateSession(startSeason: true);
        SessionForecast race = session.GetWeekendForecast().Single(item => item.Session == "Race");
        SeasonEventSnapshot current = session.GetSnapshot().Season!.Calendar[0];
        Assert.Equal(race, current.RaceForecast);
        Assert.All(session.GetSnapshot().Season!.Calendar.Skip(1), item => Assert.Null(item.RaceForecast));

        var console = new TestConsole().Width(80).Height(24);
        ManagementScreen screen = CreateScreen(console, session, Keys(ConsoleKey.Escape));
        screen.Home(HomeMenu.Build(session), key => key.Key == ConsoleKey.Escape ? "x" : null);
        Assert.Contains(
            race.PeakRain < 0.1 ? "Dry race" : $"Rain {(int)Math.Round(race.PeakRain * 100)}%",
            console.Output);
    }

    private static string Rejected(SessionScreenHost host, string run)
    {
        host.Submit(run);
        return host.Feedback ?? string.Empty;
    }

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    private static GameSession CreateSession(bool startSeason)
    {
        GameSession session = GameSession.Create(2026, new NamePools(
            Enumerable.Range(1, 12).Select(index => $"Team {index}").ToArray(),
            Enumerable.Range(1, 30).Select(index => $"Driver {index}").ToArray(),
            Enumerable.Range(1, 4).Select(index => $"Staff {index}").ToArray()));
        Assert.True(session.Execute(new CreateTeamCommand("Northstar")).Succeeded);
        if (startSeason)
        {
            Assert.True(session.Execute(new AdvancePhaseCommand(GamePhase.Management)).Succeeded);
            Assert.True(session.Execute(new StartSeasonCommand(8, 6)).Succeeded);
        }

        return session;
    }

    private static MenuItem Item(IEnumerable<MenuItem> items, string label) =>
        items.Single(item => item.Label == label);

    private static ManagementScreen CreateScreen(TestConsole console, GameSession session, IEnumerable<ConsoleKeyInfo> keys) =>
        new(console, new KeyQueue(keys), new Theme(), session.GetSnapshot, animate: false, sleep: _ => { });

    private static string[] LastFrame(string output)
    {
        string text = output.Replace("\r", string.Empty);
        int start = text.LastIndexOf('╔');
        int end = text.IndexOf('╝', start);
        return text[start..(end + 1)].Split('\n');
    }

    private static IEnumerable<ConsoleKeyInfo> Keys(params ConsoleKey[] keys) =>
        keys.Select(key => new ConsoleKeyInfo('\0', key, false, false, false));

    private sealed class KeyQueue : IKeyReader
    {
        private readonly Queue<ConsoleKeyInfo> _keys;

        public KeyQueue(IEnumerable<ConsoleKeyInfo> keys)
        {
            _keys = new Queue<ConsoleKeyInfo>(keys);
        }

        public bool KeyAvailable => _keys.Count > 0;

        public ConsoleKeyInfo ReadKey() => _keys.Dequeue();
    }
}
