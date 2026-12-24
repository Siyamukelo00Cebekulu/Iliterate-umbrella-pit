using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Cli.RaceDisplay.Commands;
using PaddockMaster.Cli.RaceDisplay.Layouts;
using PaddockMaster.Cli.RaceDisplay.Session;
using PaddockMaster.Cli.Screens;
using PaddockMaster.Core;
using Spectre.Console;
using Spectre.Console.Testing;

namespace PaddockMaster.Tests;

public sealed class TrackMapTests
{
    [Fact]
    public void EveryCalendarCircuitHasATracedOutline()
    {
        foreach (Circuit circuit in SeasonCalendar.Circuits)
        {
            Assert.True(TrackMaps.HasOutline(circuit.Code), circuit.Code);
            TrackShape shape = TrackMaps.For(circuit.Code);
            Assert.Equal(120, shape.Count);
            Assert.InRange(shape.LengthMetres, 4000, 7500);
            Assert.All(shape.Coordinates, value => Assert.InRange(value, 0, 1));
            Assert.All(shape.Corners, corner => Assert.InRange(corner.At, 0, 1));
        }

        Assert.Same(TrackMaps.Test, TrackMaps.For(null));
        Assert.Same(TrackMaps.Test, TrackMaps.For("NOPE"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MapsRenderExactlyToSizeWithCarsOnTop(bool ascii)
    {
        var theme = new Theme(noColor: ascii, ascii: ascii);
        var markers = new[]
        {
            new MapMarker(0.25, "1", MapMarkerStyle.Player),
            new MapMarker(2.6, "2", MapMarkerStyle.Player),
            new MapMarker(0.9, "SC", MapMarkerStyle.SafetyCar)
        };
        foreach (Circuit circuit in SeasonCalendar.Circuits)
        {
            IReadOnlyList<string> lines = TrackMaps.Render(theme, TrackMaps.For(circuit.Code), 40, 14, markers);
            Assert.Equal(14, lines.Count);
            Assert.All(lines, line => Assert.Equal(40, Visible(line)));
            string text = string.Join('\n', lines.Select(Plain));
            Assert.Contains("1", text);
            Assert.Contains("2", text);
            Assert.Contains("SC", text);
            Assert.Contains(ascii ? "|" : "▮", text);
            if (ascii)
            {
                Assert.All(text, character => Assert.True(character < 128, $"{circuit.Code}: {character}"));
            }
            else
            {
                Assert.Contains(text, character => character is >= '⠁' and <= '⣿');
            }
        }
    }

    [Fact]
    public void SpaShowsItsCornerNamesWhereTheyFit()
    {
        string text = string.Join('\n', TrackMaps.Render(new Theme(), TrackMaps.For("SPA"), 40, 14).Select(Plain));
        Assert.Contains("LA SOURCE", text);
        Assert.Contains("BLANCHIMONT", text);
        Assert.DoesNotContain("LA SOURCE", string.Join('\n', TrackMaps.Render(new Theme(), TrackMaps.For("SPA"), 40, 14, labels: false).Select(Plain)));
    }

    [Fact]
    public void MarkersFollowTheRaceAndTheSafetyCarLeads()
    {
        var view = new RaceView(3, 20, null, RaceSessionPhase.SafetyCar, RaceFlagState.SafetyCar, true,
            MapCars: new[]
            {
                new MapCarView(1, null, "Leader", false, 3.0),
                new MapCarView(2, 1, "Mine", true, 2.9),
                new MapCarView(3, 2, "Other mine", true, 2.8)
            },
            SectorFraction: 0.6);
        IReadOnlyList<MapMarker> markers = PitWallScreenRenderer.MapMarkers(view);
        Assert.Equal(4, markers.Count);
        Assert.Equal(3.2, markers.Single(marker => marker.Style == MapMarkerStyle.Leader).At, 3);
        Assert.Equal(new[] { "1", "2" }, markers.Where(marker => marker.Style == MapMarkerStyle.Player).Select(marker => marker.Text));
        Assert.Equal(3.22, markers.Single(marker => marker.Style == MapMarkerStyle.SafetyCar).At, 3);
    }

    [Fact]
    public void MapScreenFitsTheCompactTerminalMidRace()
    {
        (GameSession game, RaceSimulationSession race) = CreateRace();
        for (int tick = 0; tick < 12; tick++)
        {
            race.Step();
        }

        Team team = game.State.PlayerTeam!;
        RaceView view = race.GetView(team.Id, 1);
        Assert.Equal("SIL", view.CircuitCode);
        Assert.Equal(view.TimingRows!.Count(row => row.PitStatus != "Retired"), view.MapCars!.Count);
        Assert.Equal(2, view.MapCars!.Count(car => car.IsPlayerCar));
        Assert.True(view.MapCars!.Single(car => car.Position == 1).Laps >= view.MapCars!.Max(car => car.Laps) - 0.0001);

        var console = new TestConsole().Width(80).Height(24);
        console.Write(new PitWallScreenRenderer(new Theme()).Build(view, 80, 24, 1, PitWallScreenFocus.Map));
        string[] lines = console.Output.Replace("\r", string.Empty).TrimEnd('\n').Split('\n');
        Assert.InRange(lines.Length, 20, 24);
        Assert.All(lines, line => Assert.True(line.Length <= 80, line));
        string text = string.Join('\n', lines);
        Assert.Contains("MAP · SILVERSTONE", text);
        Assert.Contains("YOUR CARS", text);
        Assert.Contains("TIMING", text);
    }

    [Fact]
    public void TheRaceOpensOnTheMapAndF1ComesBackToIt()
    {
        Assert.Equal(RaceHotkeyAction.FocusMap, HotkeyMap.Map(new ConsoleKeyInfo('\0', ConsoleKey.F1, false, false, false)));
        (GameSession game, RaceSimulationSession race) = CreateRace();
        var console = new TestConsole().Width(80).Height(24);
        var host = new PitWallScreenHost(console, race, game.State.PlayerTeam!.Id, new Theme());
        Assert.Equal(PitWallScreenFocus.Map, host.Focus);
        host.RenderOnce();
        Assert.Contains("MAP · SILVERSTONE", console.Output);

        Assert.True(host.HandleFocusHotkey(new ConsoleKeyInfo('\t', ConsoleKey.Tab, false, false, false)));
        Assert.Equal(PitWallScreenFocus.PitWall, host.Focus);
        Assert.True(host.HandleFocusHotkey(new ConsoleKeyInfo('\0', ConsoleKey.F1, false, false, false)));
        Assert.Equal(PitWallScreenFocus.Map, host.Focus);
    }

    [Fact]
    public void PacerReportsProgressThroughTheSector()
    {
        var pacer = new RacePacer((_, token) => Task.CompletedTask);
        Assert.Equal(0, pacer.SectorProgress);
        int steps = 0;
        bool sawProgress = false;
        pacer.RunAsync(
            () => steps >= 2,
            () => steps++,
            () => 1,
            () => { },
            isPaused: () =>
            {
                sawProgress |= pacer.SectorProgress is > 0 and < 1;
                return false;
            }).GetAwaiter().GetResult();
        Assert.True(sawProgress);
    }

    [Fact]
    public void CircuitGuideFitsThePageAndShowsTheForecast()
    {
        GameSession game = CreateSeason();
        Assert.True(game.Execute(new RunTrackSessionCommand(SessionKind.Practice, Simulate: true)).Succeeded);
        IReadOnlyList<SessionForecast> forecast = game.GetWeekendForecast();
        Assert.Equal(new[] { "Practice", "Qualifying", "Race" }, forecast.Select(item => item.Session));

        foreach (Theme theme in new[] { new Theme(), new Theme(noColor: true, ascii: true) })
        {
            IReadOnlyList<string> lines = new CircuitPreviewRenderer(theme).Lines(
                SeasonCalendar.Find("Spa"), 3, 10, 20, forecast, game.CurrentWeekend(), "Northstar");
            Assert.Equal(18, lines.Count);
            Assert.All(lines, line => Assert.Equal(76, Visible(line)));
            string text = string.Join('\n', lines.Select(Plain));
            Assert.Contains("SPA · BELGIUM", text);
            Assert.Contains("CHARACTER", text);
            Assert.Contains("FORECAST", text);
            Assert.Contains("Qualifying", text);
            Assert.Contains("setup", text);
        }
    }

    [Fact]
    public void ForecastMatchesThePracticeWeather()
    {
        GameSession game = CreateSeason();
        SessionForecast practice = game.GetWeekendForecast()[0];
        TrackSession session = game.CreateTrackSession(SessionKind.Practice, simulate: true);
        double peak = 0;
        for (int tick = 0; tick < TrackSession.PartTicks[SessionPart.Practice]; tick++)
        {
            peak = Math.Max(peak, session.GetSnapshot().Rain);
            session.Step();
        }

        Assert.Equal(practice.PeakRain, Math.Round(peak, 2), 2);
    }

    [Fact]
    public void BootSequenceFramesFitAndEndOnTheCareer()
    {
        GameSession game = CreateSeason();
        IReadOnlyList<string>[] frames = BootSequence.Frames(game.GetSnapshot(), new Theme()).ToArray();
        Assert.True(frames.Length > 10);
        Assert.All(frames, frame =>
        {
            Assert.Equal(BootSequence.Height, frame.Count);
            Assert.All(frame, line => Assert.Equal(BootSequence.Width, Visible(line)));
        });
        string last = string.Join('\n', frames[^1].Select(Plain));
        Assert.Contains("NORTHSTAR", last);
        Assert.Contains("ROUND 1 OF 10", last);
        Assert.Contains("ENTERING TEAM HQ", last);

        var console = new TestConsole().Width(80).Height(24);
        int sleeps = 0;
        BootSequence.Play(console, game.GetSnapshot(), new Theme(), () => sleeps >= 3, _ => sleeps++);
        Assert.Equal(3, sleeps);
    }

    [Fact]
    public void CircuitGuideIsOnTheMenuOnceASeasonRuns()
    {
        GameSession game = CreateSeason();
        Assert.Contains(HomeMenu.Build(game), item => item.Label == "Circuit guide" && item.Group == "CAR");
    }

    // Markup.Remove drops all-blank lines, so measure with a sentinel.
    private static int Visible(string markup) => Markup.Remove(markup + "|").Length - 1;

    private static string Plain(string markup) => Markup.Remove(markup + "|")[..^1];

    private static GameSession CreateSeason()
    {
        GameSession session = GameSession.Create(2026, new NamePools(
            Enumerable.Range(1, 12).Select(index => $"Team {index}").ToArray(),
            Enumerable.Range(1, 20).Select(index => $"Driver {index}").ToArray(),
            Enumerable.Range(1, 4).Select(index => $"Staff {index}").ToArray()));
        Assert.True(session.Execute(new CreateTeamCommand("Northstar")).Succeeded);
        Assert.True(session.Execute(new AdvancePhaseCommand(GamePhase.Management)).Succeeded);
        Assert.True(session.Execute(new StartSeasonCommand(12, 20)).Succeeded);
        return session;
    }

    private static (GameSession Game, RaceSimulationSession Race) CreateRace()
    {
        GameSession game = CreateSeason();
        Team team = game.State.PlayerTeam!;
        var race = new RaceSimulationSession(
            game.CreateCurrentSeasonRaceSimulation(),
            team.Id,
            team.Name,
            team.Drivers.Take(2).Select(driver => driver.Name).ToArray(),
            circuitCode: "SIL");
        return (game, race);
    }
}
