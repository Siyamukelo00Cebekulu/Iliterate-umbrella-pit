using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Cli.RaceDisplay.Session;
using PaddockMaster.Cli.RaceDisplay.Tutorial;
using PaddockMaster.Cli.Screens;
using PaddockMaster.Core;
using Spectre.Console;
using Spectre.Console.Testing;

namespace PaddockMaster.Tests;

public sealed class SessionScreenTests
{
    [Theory]
    [InlineData(SessionKind.Qualifying, 0)]
    [InlineData(SessionKind.Qualifying, 6)]
    [InlineData(SessionKind.Qualifying, 20)]
    [InlineData(SessionKind.Qualifying, 33)]
    [InlineData(SessionKind.Practice, 0)]
    [InlineData(SessionKind.Practice, 14)]
    public void ScreenFitsEightyByTwentyFour(SessionKind kind, int ticks)
    {
        (GameSession game, TrackSession track) = Create(kind);
        string driver = game.State.PlayerTeam!.Drivers[0].Name;
        track.Submit(new SessionRunCommand(driver, kind == SessionKind.Practice ? TyreCompound.Medium : TyreCompound.Soft, kind == SessionKind.Practice ? 4 : 1));
        for (int tick = 0; tick < ticks && !track.IsFinished; tick++)
        {
            track.Step();
        }

        foreach (Theme theme in new[] { new Theme(), new Theme(noColor: true, ascii: true) })
        {
            var renderer = new SessionScreenRenderer(theme);
            IReadOnlyList<string> lines = renderer.Lines(
                track.GetSnapshot(),
                new SessionScreenState("Silverstone", Messages: new[] { "Q1 is green.", "D. Driver 1:21.004 PB" }));
            Assert.Equal(23, lines.Count);
            Assert.All(lines, line => Assert.Equal(80, Markup.Remove(line).Length));
            string text = string.Join('\n', lines.Select(Markup.Remove));
            Assert.Contains(kind == SessionKind.Practice ? "PRACTICE [" : track.IsFinished ? "QUALIFYING" : $"{track.Part} [", text);
            Assert.Contains("TIMING", text);
            Assert.Contains("YOUR CARS", text);
            Assert.Contains("MAP · SILVERSTONE".Replace('·', theme.Ascii ? '-' : '·'), text);
            Assert.Contains("> Press ENTER for ", text);
            foreach (PlayerSessionCarSnapshot own in track.GetSnapshot().PlayerCars)
            {
                // Your cars always stay on the timing table.
                string name = SessionScreenRenderer.ShortName(own.DriverName);
                Assert.Contains(text.Split('\n'), line => line.Contains($"{theme.OwnCarMarker}") && line.Contains(name));
                Assert.Contains($"{own.CarNumber} {name.ToUpperInvariant()}", text);
            }

            if (kind == SessionKind.Qualifying && track.GetSnapshot().Part == SessionPart.Q1)
            {
                Assert.Contains("P16-P20 OUT", text);
            }
        }
    }

    [Fact]
    public void FinishedQualifyingScreenStillFits()
    {
        (_, TrackSession track) = Create(SessionKind.Qualifying, simulate: true);
        track.RunToEnd();
        IReadOnlyList<string> lines = new SessionScreenRenderer(new Theme()).Lines(track.GetSnapshot(), new SessionScreenState("Spa"));
        Assert.Equal(23, lines.Count);
        Assert.All(lines, line => Assert.True(Markup.Remove(line).Length == 80, Markup.Remove(line)));
        Assert.Contains("CHEQUERED FLAG", string.Join('\n', lines.Select(Markup.Remove)));
    }

    [Theory]
    [InlineData("run", 1, null, 1)]
    [InlineData("run out soft", 2, TyreCompound.Soft, 1)]
    [InlineData("run soft 3", 1, TyreCompound.Soft, 3)]
    [InlineData("r m x5", 2, TyreCompound.Medium, 5)]
    [InlineData("run inter 2 laps", 1, TyreCompound.Intermediate, 2)]
    [InlineData("run 2 soft", 1, TyreCompound.Soft, 2)]
    public void RunCommandsGoToTheSelectedCar(string input, int car, TyreCompound? tyre, int laps)
    {
        string[] drivers = { "Ana One", "Ben Two" };
        SessionInput parsed = SessionScreenHost.Parse(input, car, drivers);
        SessionRunCommand run = Assert.IsType<SessionRunCommand>(parsed.Command);
        Assert.Equal(drivers[car - 1], run.DriverName);
        Assert.Equal(tyre, run.Tyre);
        Assert.Equal(laps, run.Laps);
    }

    [Fact]
    public void OtherInputsParse()
    {
        string[] drivers = { "Ana One", "Ben Two" };
        Assert.IsType<SessionAbortCommand>(SessionScreenHost.Parse("abort", 1, drivers).Command);
        Assert.Equal("Ben Two", SessionScreenHost.Parse("abort", 2, drivers).Command!.DriverName);
        // A car number is the old syntax: the car is picked with 1 or 2.
        Assert.Contains("no longer take a car number", SessionScreenHost.Parse("abort 2", 1, drivers).Error);
        Assert.Contains("no longer take a car number", SessionScreenHost.Parse("run 1 soft 3", 1, drivers).Error);
        Assert.IsType<SessionAutoCommand>(SessionScreenHost.Parse("auto", 1, drivers).Command);
        Assert.Equal(4, SessionScreenHost.Parse("speed 4", 1, drivers).Speed);
        Assert.NotNull(SessionScreenHost.Parse("speed 3", 1, drivers).Error);
        Assert.Equal(2, SessionScreenHost.Parse("2", 1, drivers).SelectCar);
        Assert.True(SessionScreenHost.Parse("skip", 1, drivers).Skip);
        Assert.True(SessionScreenHost.Parse("p", 1, drivers).TogglePause);
        Assert.True(SessionScreenHost.Parse("?", 1, drivers).Help);
        Assert.NotNull(SessionScreenHost.Parse("fly away", 1, drivers).Error);
        Assert.NotNull(SessionScreenHost.Parse("run banana", 1, drivers).Error);
    }

    [Fact]
    public void HostSendsCommandsAndSkipFinishesWithTheTeamPlan()
    {
        (GameSession game, TrackSession track) = Create(SessionKind.Qualifying);
        var host = new SessionScreenHost(new TestConsole(), track, game.State.PlayerTeam!.Name, "Monza", new Theme());
        host.Submit("2");
        host.Submit("run soft");
        Assert.Contains("out you go", host.Feedback);
        track.Step();
        host.Submit("run soft");
        Assert.Contains("already on track", host.Feedback);
        host.SkipToEnd();
        Assert.True(track.IsFinished);
        Assert.All(track.GetSnapshot().PlayerCars, car => Assert.True(car.Auto));
        Assert.InRange(host.Messages.Count, 1, 12);

        Assert.True(game.Execute(new RunTrackSessionCommand(SessionKind.Qualifying, Commands: track.CommandHistory)).Succeeded);
        Assert.Equal(
            track.Grid().Select(slot => slot.DriverName),
            game.CurrentWeekend()!.Grid!.Select(slot => slot.DriverName));
    }

    [Fact]
    public async Task LiveLoopTakesOrdersFromTheMenuAndSkipEndsTheSession()
    {
        (GameSession game, TrackSession track) = Create(SessionKind.Practice);
        string keys = PaddockMaster.Tests.RaceDisplay.MenuKeys.Session("run medium 3", track) + PaddockMaster.Tests.RaceDisplay.MenuKeys.Session("skip", track);
        var host = new SessionScreenHost(
            new TestConsole().Width(80).Height(24),
            track,
            game.State.PlayerTeam!.Name,
            "Monza",
            new Theme(noColor: true),
            pacer: new RacePacer((_, token) => Task.Delay(TimeSpan.FromMilliseconds(1), token)),
            keyInput: new PaddockMaster.Tests.RaceDisplay.BufferedKeys(PaddockMaster.Tests.RaceDisplay.MenuKeys.Keys(keys)),
            frameDelay: (_, token) => Task.Delay(TimeSpan.FromMilliseconds(1), token));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        await host.RunAsync(8, timeout.Token);

        Assert.True(track.IsFinished);
        Assert.Contains(track.CommandHistory, item => item.Command is SessionRunCommand { Laps: 3, Tyre: TyreCompound.Medium });
        Assert.Contains(track.CommandHistory, item => item.Command is SessionAutoCommand);
        Assert.True(game.Execute(new RunTrackSessionCommand(SessionKind.Practice, Commands: track.CommandHistory)).Succeeded);
        Assert.Equal(
            track.UpdateWeekend(WeekendRules.NewWeekend(game.State.PlayerTeam!.Drivers.Take(2).Select(driver => driver.Name))).Cars.Select(car => car.Setup),
            game.CurrentWeekend()!.Cars.Select(car => car.Setup));
    }

    [Theory]
    [InlineData(80, 24)]
    [InlineData(100, 28)]
    [InlineData(120, 30)]
    [InlineData(159, 53)]
    [InlineData(200, 60)]
    public void EveryLineFillsTheScreenAllThroughBothSessions(int width, int height)
    {
        foreach (SessionKind kind in Enum.GetValues<SessionKind>())
        {
            (_, TrackSession track) = Create(kind);
            var host = new SessionScreenHost(new TestConsole(), track, "Northstar", "Monza", new Theme());
            for (int tick = 0; !track.IsFinished; tick++)
            {
                host.Submit(tick % 2 == 0 ? "1" : "2");
                host.Submit(kind == SessionKind.Practice && tick % 5 == 0 ? "setup" : "run soft");
                foreach (int rows in new[] { height, height - TutorialCard.Height })
                {
                    IReadOnlyList<string> lines = host.BuildLines(width, rows);
                    Assert.Equal(rows < 24 ? rows : rows - 1, lines.Count);
                    Assert.All(lines, line => Assert.Equal(width, Markup.Remove(line).Length));
                }

                track.Step();
            }

            Assert.Contains("Press any key", string.Join('\n', host.BuildLines(width, height)));
        }
    }

    [Fact]
    public void PracticeNeverShowsColumnsWithoutTheirHeading()
    {
        (_, TrackSession track) = Create(SessionKind.Practice);
        var host = new SessionScreenHost(new TestConsole(), track, "Northstar", "Monza", new Theme());
        for (int height = 18; height <= 60; height++)
        {
            string text = Text(host, 80, height);
            Assert.Contains("DRIVER FEEDBACK", text);
            Assert.Equal(text.Contains("Install lap"), text.Contains("PROGRAMME"));
        }
    }

    [Fact]
    public void ACarWithoutALapHasADashForItsPosition()
    {
        (_, TrackSession track) = Create(SessionKind.Practice);
        var host = new SessionScreenHost(new TestConsole(), track, "Northstar", "Monza", new Theme());
        Assert.Equal(2, Text(host).Split('\n').Count(line => line.Contains(" P-  -:--.---")));
        Assert.DoesNotContain("P1 ", Text(host));

        host.Submit("run soft 1");
        while (track.GetSnapshot().Cars.Single(car => car.CarNumber == 1).BestLap is null)
        {
            track.Step();
        }

        int place = track.GetSnapshot().Cars.Single(car => car.CarNumber == 1).Position;
        Assert.Contains($" P{place} ", Text(host));
        Assert.Single(Text(host).Split('\n'), line => line.Contains(" P-  -:--.---"));
    }

    [Fact]
    public void TheClockRunsDownWithoutJumps()
    {
        foreach (SessionKind kind in Enum.GetValues<SessionKind>())
        {
            (_, TrackSession track) = Create(kind);
            SessionPart part = track.Part;
            int last = SessionScreenRenderer.SecondsLeft(track.GetSnapshot(), 0);
            Assert.Equal(track.GetSnapshot().SecondsLeft, last);
            while (track.Part == part && !track.IsFinished)
            {
                foreach (double sector in new[] { 0, 0.25, 0.5, 0.75, 1 })
                {
                    int now = SessionScreenRenderer.SecondsLeft(track.GetSnapshot(), sector);
                    Assert.InRange(last - now, 0, 30);
                    last = now;
                }

                track.Step();
            }

            Assert.Equal(0, last);
        }
    }

    [Fact]
    public void TheLargePracticeScreenHasSetupFeedbackAndProgramme()
    {
        (_, TrackSession track) = Create(SessionKind.Practice);
        var host = new SessionScreenHost(new TestConsole(), track, "Northstar", "Monza", new Theme());
        Assert.Contains("Press ENTER for all orders  1/2 car  ? help", Text(host));
        host.Submit("run soft 1");
        Assert.Contains("OUT LAP", Text(host));
        while (track.GetSnapshot().Cars.Single(car => car.CarNumber == 1).Laps == 0)
        {
            track.Step();
        }

        string text = Text(host, 159, 53);
        foreach (string expected in new[]
        {
            "MAP · MONZA", "TIMING · BEST LAPS", "SETUP car 1", "Front wing", "Brake bias", "guess",
            "DRIVER FEEDBACK", "PROGRAMME", "Install lap", "Long run, mediums", "GARAGE", "FUEL"
        })
        {
            Assert.Contains(expected, text);
        }

        track.Step();
        host.Submit("setup");
        Assert.Contains("SETUP CHANGE", Text(host));
        Assert.Contains("4:00 left", Text(host));
    }

    [Fact]
    public void TheLargeQualifyingScreenFollowsTheLapAndTheKnockouts()
    {
        (_, TrackSession track) = Create(SessionKind.Qualifying);
        var host = new SessionScreenHost(new TestConsole(), track, "Northstar", "Monza", new Theme());
        host.Submit("run soft");
        track.Step();
        track.Step();
        string text = Text(host, 159, 53);
        foreach (string expected in new[]
        {
            "TIMING · Q1", "SEC STA", "PSH", "PREDICTED", "CUT FOR Q2", "LIVE · CAR 1", "PUSH LAP", "best of all",
            "20 CARS · 5 KNOCKED OUT AT THE FLAG", "DROP ZONE · P16-P20 OUT"
        })
        {
            Assert.Contains(expected, text);
        }

        while (track.Part == SessionPart.Q1)
        {
            track.Step();
        }

        text = Text(host, 159, 53);
        Assert.Contains("TIMING · Q2", text);
        Assert.Contains("── OUT IN Q1 ─", text);
    }

    [Fact]
    public void TheMapShowsCarsOnTrackOnly()
    {
        (_, TrackSession track) = Create(SessionKind.Practice);
        Assert.DoesNotContain(SessionScreenRenderer.MapMarkers(track.GetSnapshot(), 0), marker => marker.Style == MapMarkerStyle.Player);
        track.Submit(new SessionRunCommand(track.GetSnapshot().PlayerCars[0].DriverName));
        MapMarker leaving = Assert.Single(
            SessionScreenRenderer.MapMarkers(track.GetSnapshot(), 0.5), marker => marker.Style == MapMarkerStyle.Player);
        Assert.Equal("1", leaving.Text);
        Assert.Equal(2.5 / 3, leaving.At, 6);
        track.Step();
        Assert.Equal(0.5 / 3, SessionScreenRenderer.MapMarkers(track.GetSnapshot(), 0.5)
            .Single(marker => marker.Style == MapMarkerStyle.Player).At, 6);
        Assert.Contains(SessionScreenRenderer.MapMarkers(track.GetSnapshot(), 0), marker => marker.Text == "●");
    }

    [Fact]
    public void PaceStepsAndNewOrdersParse()
    {
        string[] drivers = { "Ana One", "Ben Two" };
        SessionInput longRun = SessionScreenHost.Parse("long run", 2, drivers);
        Assert.Equal(new SessionRunCommand("Ben Two", null, SetupRules.LongRunLaps), longRun.Command);
        Assert.Equal(new SessionRunCommand("Ana One", TyreCompound.Hard, 4), SessionScreenHost.Parse("long hard 4", 1, drivers).Command);
        Assert.Equal(new SessionSetupCommand("Ana One"), SessionScreenHost.Parse("setup", 1, drivers).Command);
        Assert.NotNull(SessionScreenHost.Parse("setup wings", 1, drivers).Error);
        Assert.Equal(new SessionPaceCommand("Ben Two", PaceMode.Push), SessionScreenHost.Parse("pace push", 2, drivers).Command);
        Assert.NotNull(SessionScreenHost.Parse("pace warp", 2, drivers).Error);
        Assert.Equal(1, SessionScreenHost.Parse("+", 1, drivers).PaceStep);
        Assert.IsType<SessionAbortCommand>(SessionScreenHost.Parse("abort lap", 1, drivers).Command);

        (_, TrackSession track) = Create(SessionKind.Qualifying);
        var host = new SessionScreenHost(new TestConsole(), track, "Northstar", "Monza", new Theme());
        host.Submit("-");
        Assert.Contains("save pace", host.Feedback);
        // The next press counts from the order still waiting for its tick.
        host.Submit("-");
        Assert.Contains("already on save", host.Feedback);
        host.Submit("+");
        Assert.Contains("standard pace", host.Feedback);
    }

    private static string Text(SessionScreenHost host, int width = 80, int height = 24) =>
        string.Join('\n', host.BuildLines(width, height).Select(Markup.Remove));

    [Fact]
    public void SessionHelpTopicExists()
    {
        var help = PaddockMaster.Cli.Help.HelpContent.Load(Path.Combine(AppContext.BaseDirectory, "content", "help.json"));
        Assert.Contains(help.Topics, topic => topic.Id == "sessions" && topic.Aliases!.Contains("qualifying"));
    }

    private static (GameSession Game, TrackSession Track) Create(SessionKind kind, bool simulate = false)
    {
        GameSession session = GameSession.Create(2026, new NamePools(
            Enumerable.Range(1, 12).Select(index => $"Team {index}").ToArray(),
            Enumerable.Range(1, 20).Select(index => $"Driver {index}").ToArray(),
            Enumerable.Range(1, 4).Select(index => $"Staff {index}").ToArray()));
        Assert.True(session.Execute(new CreateTeamCommand("Northstar")).Succeeded);
        Assert.True(session.Execute(new AdvancePhaseCommand(GamePhase.Management)).Succeeded);
        Assert.True(session.Execute(new StartSeasonCommand(12, 20)).Succeeded);
        return (session, session.CreateTrackSession(kind, simulate));
    }
}
