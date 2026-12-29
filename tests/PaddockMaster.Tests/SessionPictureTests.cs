using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Cli.RaceDisplay.Iso;
using PaddockMaster.Cli.RaceDisplay.Pixels;
using PaddockMaster.Cli.RaceDisplay.Session;
using PaddockMaster.Cli.Screens;
using PaddockMaster.Core;
using PaddockMaster.Tests.RaceDisplay;
using Spectre.Console;
using Spectre.Console.Rendering;
using Spectre.Console.Testing;

namespace PaddockMaster.Tests;

/// <summary>Practice and qualifying seen from a corner, with the race's track picture.</summary>
public sealed class SessionPictureTests
{
    [Theory]
    [InlineData(80, 24)]
    [InlineData(100, 28)]
    [InlineData(134, 46)]
    [InlineData(200, 60)]
    public void ThePictureFillsTheMapPanelAndNothingElse(int width, int height)
    {
        foreach (SessionKind kind in Enum.GetValues<SessionKind>())
        {
            TrackSessionSnapshot snapshot = OnTrack(kind).GetSnapshot();
            foreach (RaceCamera camera in Enum.GetValues<RaceCamera>())
            {
                var state = new SessionScreenState("Silverstone", SectorFraction: 0.4, Camera: camera);
                string[] flat = new SessionScreenRenderer(PixelTheme()).Lines(snapshot, state, width, height).Select(Markup.Remove).ToArray();
                string[] lines = Render(PixelTheme(), snapshot, state, width, height);

                Assert.Equal(height - 1, lines.Length);
                Assert.All(lines, line => Assert.Equal(width, line.Length));
                string[] picture = lines.Where(line => line.Contains(PixelScreen.Cell)).ToArray();
                Assert.NotEmpty(picture);
                // The picture is sent from its first cell, so no label may cover that one.
                Assert.Equal(PixelScreen.Cell, picture[0][2]);
                Assert.Equal(PixelScreen.Cell, lines[2][2]);
                Assert.Contains("F3", string.Join('\n', lines));
                // Everything beside and below the map is what the flat screen shows.
                int map = lines[1].IndexOf('╮') + 1;
                Assert.Equal(flat.Select(line => line[map..]), lines.Select(line => line[map..]));
                Assert.Equal(flat[^7..], lines[^7..]);
            }
        }
    }

    [Fact]
    public void WithoutImagesTheCircuitIsDrawnInBlocks()
    {
        TrackSessionSnapshot snapshot = OnTrack(SessionKind.Qualifying).GetSnapshot();
        string all = string.Join('\n', Render(new Theme(), snapshot, new SessionScreenState("Silverstone"), 160, 45));

        Assert.Contains('▀', all);
        Assert.Contains("COPSE", all);
        Assert.Contains("GARAGE", all);
        Assert.Contains("help picture", all);
    }

    [Theory]
    [InlineData(true, false, 160, 45)]
    [InlineData(false, true, 160, 45)]
    // Too small for a circuit in blocks.
    [InlineData(false, false, 80, 24)]
    public void WhereThePictureCannotBeShownTheMapStaysFlat(bool ascii, bool noColor, int width, int height)
    {
        TrackSessionSnapshot snapshot = OnTrack(SessionKind.Practice).GetSnapshot();
        var theme = new Theme(noColor: noColor, ascii: ascii);
        var state = new SessionScreenState("Silverstone");

        Assert.Equal(
            new SessionScreenRenderer(theme).Lines(snapshot, state, width, height).Select(line => Markup.Remove(line).TrimEnd()),
            Render(theme, snapshot, state, width, height).Select(line => line.TrimEnd()));
    }

    [Fact]
    public void TheCameraIsBesideTheSelectedCarOnlyWhileItIsOut()
    {
        TrackSessionSnapshot snapshot = OnTrack(SessionKind.Qualifying).GetSnapshot();
        var state = new SessionScreenState("Silverstone", Camera: RaceCamera.Follow);

        Assert.Equal(RaceCamera.Follow, SessionScreenRenderer.CameraFor(snapshot, state));
        Assert.Equal(1, SessionScreenRenderer.PictureOf(snapshot, state).Followed!.CarNumber);
        Assert.Contains("SILVERSTONE · CAR 1", string.Join('\n', Render(PixelTheme(), snapshot, state, 134, 46)));

        SessionScreenState other = state with { SelectedCar = 2 };
        Assert.Equal(RaceCamera.Circuit, SessionScreenRenderer.CameraFor(snapshot, other));
        Assert.Contains("car 2 is not on track", string.Join('\n', Render(PixelTheme(), snapshot, other, 134, 46)));

        SessionScreenState fast = state with { Speed = 4 };
        Assert.Equal(RaceCamera.Circuit, SessionScreenRenderer.CameraFor(snapshot, fast));
        Assert.Contains("at 2x or slower", string.Join('\n', Render(PixelTheme(), snapshot, fast, 134, 46)));
    }

    [Fact]
    public void CarsDriveOnSmoothlyAndNeverInsideEachOther()
    {
        foreach (SessionKind kind in Enum.GetValues<SessionKind>())
        {
            TrackSession track = OnTrack(kind);
            Dictionary<string, double> last = new();
            int together = 0;
            while (!track.IsFinished)
            {
                TrackSessionSnapshot snapshot = track.GetSnapshot();
                IReadOnlyList<IsoMapCar> start = SessionScreenRenderer.PictureOf(snapshot, new SessionScreenState("Silverstone")).Cars;
                // A car on an out lap has been in the garage since, even if only between two parts of qualifying.
                HashSet<string> leaving = snapshot.Cars.Where(car => car.State == SessionCarState.OutLap).Select(car => car.DriverName).ToHashSet();
                Assert.All(start.Where(car => last.ContainsKey(car.DriverName) && !leaving.Contains(car.DriverName)), car =>
                    Assert.InRange(Around(car.Laps - last[car.DriverName]), -1e-6, 1e-6));
                foreach (IsoMapCar car in start)
                {
                    foreach (IsoMapCar other in start.Where(other => other.DriverName != car.DriverName))
                    {
                        Assert.True(Math.Abs(Around(car.Laps - other.Laps)) > 0.9 / 3 / snapshot.Cars.Count, $"{car.DriverName} {other.DriverName}");
                    }
                }

                together = Math.Max(together, start.Count);
                last = SessionScreenRenderer.PictureOf(snapshot, new SessionScreenState("Silverstone", SectorFraction: 1)).Cars
                    .ToDictionary(car => car.DriverName, car => car.Laps);
                track.Step();
            }

            Assert.True(together > 5, $"{kind}: {together}");
        }
    }

    [Fact]
    public void TagsSayWhatACarIsDoing()
    {
        (_, TrackSession track) = Create(SessionKind.Practice);
        string driver = track.GetSnapshot().PlayerCars[0].DriverName;
        Assert.DoesNotContain(Cars(track), car => car.IsPlayerCar);

        track.Submit(new SessionRunCommand(driver));
        IsoMapCar leaving = Assert.Single(Cars(track), car => car.IsPlayerCar);
        Assert.EndsWith(" OUT LAP ", leaving.Tag);
        Assert.True(leaving.Slow);

        track.Step();
        IsoMapCar pushing = Assert.Single(Cars(track), car => car.IsPlayerCar);
        // P1 of nobody with a time would only confuse.
        Assert.EndsWith(" NO LAP ", pushing.Tag);
        Assert.False(pushing.Slow);

        while (Cars(track).Single(car => car.IsPlayerCar) is { Slow: false })
        {
            track.Step();
        }

        Assert.EndsWith(" IN LAP ", Cars(track).Single(car => car.IsPlayerCar).Tag);
        // A car has the colour of its team, and both cars of a team the same.
        Assert.All(Cars(track).Where(car => !car.IsPlayerCar), car => Assert.NotEqual(0, car.TeamColour));
    }

    [Fact]
    public async Task F3SwitchesTheCameraDuringASession()
    {
        (_, TrackSession track) = Create(SessionKind.Practice);
        // Then the team runs the rest at once, so the test never plays the whole session.
        IEnumerable<ConsoleKeyInfo> keys = MenuKeys.Keys(MenuKeys.Session("skip", track))
            .Prepend(new ConsoleKeyInfo('\0', ConsoleKey.F3, false, false, false));
        var host = new SessionScreenHost(
            new TestConsole().Width(120).Height(40),
            track,
            "Northstar",
            "Monza",
            PixelTheme(),
            pacer: new RacePacer((_, token) => Task.Delay(TimeSpan.FromMilliseconds(1), token)),
            keyInput: new BufferedKeys(keys),
            frameDelay: (_, token) => Task.Delay(TimeSpan.FromMilliseconds(1), token));
        Assert.Equal(RaceCamera.Circuit, host.Camera);

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await host.RunAsync(8, timeout.Token);

        Assert.True(track.IsFinished);
        Assert.Equal(RaceCamera.Follow, host.Camera);
        Assert.Contains(track.CommandHistory, item => item.Command is SessionAutoCommand);
    }

    // ---- Helpers -------------------------------------------------------------

    /// <summary>The short way round the lap from one place to another.</summary>
    private static double Around(double laps) => laps - Math.Round(laps);

    private static IReadOnlyList<IsoMapCar> Cars(TrackSession track) =>
        SessionScreenRenderer.PictureOf(track.GetSnapshot(), new SessionScreenState("Silverstone")).Cars;

    private static Theme PixelTheme() => new() { Pixels = PixelScreen.With(8, 17, IsoPicture.Night) };

    private static string[] Render(Theme theme, TrackSessionSnapshot snapshot, SessionScreenState state, int width, int height)
    {
        TestConsole console = new TestConsole().Width(width).Height(height).Colors(ColorSystem.TrueColor);
        IRenderable screen = new SessionScreenRenderer(theme).Build(snapshot, state, width, height);
        console.Write(screen);
        return console.Output.TrimEnd('\n').Replace("\r", string.Empty).Split('\n');
    }

    /// <summary>A session a few sectors old, with car 1 on a timed lap and car 2 in the garage.</summary>
    private static TrackSession OnTrack(SessionKind kind)
    {
        (_, TrackSession track) = Create(kind);
        track.Step();
        track.Submit(new SessionRunCommand(track.GetSnapshot().PlayerCars[0].DriverName));
        track.Step();
        return track;
    }

    private static (GameSession Game, TrackSession Track) Create(SessionKind kind)
    {
        GameSession session = GameSession.Create(2026, new NamePools(
            Enumerable.Range(1, 12).Select(index => $"Team {index}").ToArray(),
            Enumerable.Range(1, 20).Select(index => $"Driver {index}").ToArray(),
            Enumerable.Range(1, 4).Select(index => $"Staff {index}").ToArray()));
        Assert.True(session.Execute(new CreateTeamCommand("Northstar")).Succeeded);
        Assert.True(session.Execute(new AdvancePhaseCommand(GamePhase.Management)).Succeeded);
        Assert.True(session.Execute(new StartSeasonCommand(12, 20)).Succeeded);
        return (session, session.CreateTrackSession(kind));
    }
}
