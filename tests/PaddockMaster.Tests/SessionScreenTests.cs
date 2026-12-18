using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Cli.RaceDisplay.Session;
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
                new SessionScreenState("Silverstone", Input: "run soft 2", Messages: new[] { "Q1 is green.", "D. Driver 1:21.004 PB" }));
            Assert.Equal(23, lines.Count);
            Assert.All(lines, line => Assert.Equal(80, Markup.Remove(line).Length));
            string text = string.Join('\n', lines.Select(Markup.Remove));
            Assert.Contains(kind == SessionKind.Practice ? "PRACTICE" : "QUALIFYING", text);
            Assert.Contains("TIMING", text);
            Assert.Contains("YOUR CARS", text);
            Assert.Contains("> run soft 2", text);
            foreach (PlayerSessionCarSnapshot own in track.GetSnapshot().PlayerCars)
            {
                // Your cars always stay on the timing table.
                Assert.True(text.Split('\n').Count(line => line.Contains(SessionScreenRenderer.ShortName(own.DriverName))) >= 2);
            }

            if (kind == SessionKind.Qualifying && track.GetSnapshot().Part == SessionPart.Q1)
            {
                Assert.Contains("DROP ZONE: P16-P20 OUT", text);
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
        Assert.All(lines, line => Assert.Equal(80, Markup.Remove(line).Length));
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
    public async Task LiveLoopTakesTypedCommandsAndSkipEndsTheSession()
    {
        (GameSession game, TrackSession track) = Create(SessionKind.Practice);
        string keys = "run medium 3\rskip\r";
        var host = new SessionScreenHost(
            new TestConsole().Width(80).Height(24),
            track,
            game.State.PlayerTeam!.Name,
            "Monza",
            new Theme(noColor: true),
            pacer: new RacePacer((_, token) => Task.Delay(TimeSpan.FromMilliseconds(1), token)),
            keyInput: new PaddockMaster.Tests.RaceDisplay.BufferedKeys(keys.Select(character => new ConsoleKeyInfo(
                character, character == '\r' ? ConsoleKey.Enter : ConsoleKey.A, false, false, false))),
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
