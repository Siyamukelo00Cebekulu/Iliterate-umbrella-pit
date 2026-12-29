using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Cli.RaceDisplay.Iso;
using PaddockMaster.Cli.RaceDisplay.Layouts;
using PaddockMaster.Cli.RaceDisplay.Pixels;
using PaddockMaster.Cli.RaceDisplay.Session;
using PaddockMaster.Cli.Screens;
using PaddockMaster.Core;
using Spectre.Console;
using Spectre.Console.Rendering;
using Spectre.Console.Testing;

namespace PaddockMaster.Tests.RaceDisplay;

/// <summary>The race seen from a corner: when it is shown, what is on it, and how the cars move.</summary>
public sealed class IsoRaceMapTests
{
    private const char HalfBlock = '▀';

    [Theory]
    [InlineData(80, 24, RaceCamera.Circuit, false)]
    [InlineData(80, 24, RaceCamera.Follow, true)]
    [InlineData(120, 30, RaceCamera.Circuit, true)]
    [InlineData(120, 30, RaceCamera.Follow, true)]
    [InlineData(173, 51, RaceCamera.Circuit, true)]
    [InlineData(173, 51, RaceCamera.Follow, true)]
    [InlineData(220, 60, RaceCamera.Follow, true)]
    public void BothCamerasFillTheTerminalExactly(int width, int height, RaceCamera camera, bool model)
    {
        string[] lines = Render(LiveView() with { Camera = camera }, width, height);

        Assert.Equal(height, lines.Length);
        Assert.All(lines, line => Assert.True(line.Length <= width, $"{line.Length} > {width}: {line}"));
        string all = string.Join('\n', lines);
        Assert.Equal(all.Count(c => c == '╭'), all.Count(c => c == '╰'));
        Assert.Equal(all.Count(c => c == '╮'), all.Count(c => c == '╯'));
        Assert.Equal(model, all.Contains(HalfBlock));
        Assert.Contains("MAP · SILVERSTONE", all);
        Assert.Contains("F3", all);
    }

    [Fact]
    public void TheCircuitNamesItsCornersAndYourCars()
    {
        RaceView view = LiveView();
        string all = string.Join('\n', Render(view, 173, 51));

        Assert.Contains("COPSE", all);
        foreach (MapCarView car in view.MapCars!.Where(car => car.IsPlayerCar))
        {
            Assert.Contains($"{car.CarNumber} {Code(view, car)} P{car.Position}", all);
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void TheCameraFollowsTheSelectedCar(int selected)
    {
        RaceView view = LiveView() with { Camera = RaceCamera.Follow, SelectedCar = selected };
        MapCarView car = view.MapCars!.Single(item => item.CarNumber == selected);
        string all = string.Join('\n', Render(view, 173, 51));

        Assert.Contains($"SILVERSTONE · CAR {selected}", all);
        Assert.Contains($"{selected} {Code(view, car)} P{car.Position}", all);
    }

    [Fact]
    public void TheCameraMovesToYourOtherCarWhenTheSelectedOneRetires()
    {
        RaceView view = LiveView() with { Camera = RaceCamera.Follow, SelectedCar = 1 };
        MapCarView[] without = view.MapCars!.Where(car => car.CarNumber != 1).ToArray();

        Assert.Equal(2, IsoRaceMap.Followed(view with { MapCars = without })!.CarNumber);
        Assert.Contains("CAR 2", string.Join('\n', Render(view with { MapCars = without }, 173, 51)));

        RaceView none = view with { MapCars = without.Where(car => !car.IsPlayerCar).ToArray() };
        Assert.Equal(RaceCamera.Circuit, IsoRaceMap.CameraFor(none, 1));
        Assert.Contains(HalfBlock, string.Join('\n', Render(none, 173, 51)));
    }

    [Theory]
    [InlineData(1, RaceCamera.Follow)]
    [InlineData(2, RaceCamera.Follow)]
    [InlineData(4, RaceCamera.Circuit)]
    [InlineData(8, RaceCamera.Circuit)]
    public void AFastRaceIsShownFromAbove(int speed, RaceCamera expected)
    {
        RaceView view = LiveView() with { Camera = RaceCamera.Follow };

        Assert.Equal(expected, IsoRaceMap.CameraFor(view, speed));
        Assert.Equal(expected == RaceCamera.Circuit, string.Join('\n', Render(view, 173, 51, speed: speed)).Contains("at 2x or slower"));
    }

    [Theory]
    [InlineData(true, false, ColorSystem.TrueColor)]
    [InlineData(false, true, ColorSystem.TrueColor)]
    [InlineData(false, false, ColorSystem.Standard)]
    [InlineData(false, false, ColorSystem.NoColors)]
    public void WithoutTheColoursTheFlatMapIsShown(bool ascii, bool noColor, ColorSystem colours)
    {
        foreach (RaceCamera camera in Enum.GetValues<RaceCamera>())
        {
            string[] lines = Render(LiveView() with { Camera = camera }, 173, 51, new Theme(noColor: noColor, ascii: ascii), colours: colours);
            string all = string.Join('\n', lines);

            Assert.Equal(51, lines.Length);
            Assert.DoesNotContain(HalfBlock, all);
            Assert.Contains("MAP · SILVERSTONE", all);
            Assert.Contains(all, character => ascii ? character == '|' : character is > '⠀' and <= '⣿');
        }
    }

    [Fact]
    public void EveryCircuitCanBeDrawnWithBothCameras()
    {
        RaceView live = LiveView();
        foreach (string? code in SeasonCalendar.Circuits.Select(circuit => (string?)circuit.Code).Append(null))
        {
            foreach (RaceCamera camera in Enum.GetValues<RaceCamera>())
            {
                string[] lines = Render(live with { CircuitCode = code, Camera = camera }, 120, 30);
                Assert.Equal(30, lines.Length);
                Assert.True(lines.Sum(line => line.Count(c => c == HalfBlock)) > 200, $"{code} {camera}");
            }
        }
    }

    [Fact]
    public void DrawingTheSameMomentTwiceGivesTheSamePicture()
    {
        RaceView view = LiveView() with { Camera = RaceCamera.Follow, SectorFraction = 0.4 };
        var renderer = new PitWallScreenRenderer(new Theme());

        Assert.Equal(Colours(renderer, view), Colours(renderer, view));
        Assert.NotEqual(Colours(renderer, view), Colours(renderer, view with { SectorFraction = 0.5 }));
    }

    [Fact]
    public void F3SwitchesTheCameraAndComesBackFromThePitWall()
    {
        (RaceSimulationSession race, Guid team) = CreateRace();
        var host = new PitWallScreenHost(new TestConsole().Width(120).Height(40), race, team, new Theme());
        var f3 = new ConsoleKeyInfo('\0', ConsoleKey.F3, false, false, false);
        var f2 = new ConsoleKeyInfo('\0', ConsoleKey.F2, false, false, false);

        Assert.Equal(RaceCamera.Circuit, host.Camera);
        Assert.True(host.HandleFocusHotkey(f3));
        Assert.Equal(RaceCamera.Follow, host.Camera);
        Assert.True(host.HandleFocusHotkey(f3));
        Assert.Equal(RaceCamera.Circuit, host.Camera);

        host.HandleFocusHotkey(f3);
        host.HandleFocusHotkey(f2);
        Assert.True(host.HandleFocusHotkey(f3));
        Assert.Equal(PitWallScreenFocus.Map, host.Focus);
        Assert.Equal(RaceCamera.Follow, host.Camera);
    }

    // ---- In real pixels ------------------------------------------------------

    [Theory]
    [InlineData(80, 24)]
    [InlineData(120, 30)]
    [InlineData(134, 48)]
    [InlineData(173, 51)]
    public void InRealPixelsBothCamerasFillThePanelAtEverySize(int width, int height)
    {
        foreach (RaceCamera camera in Enum.GetValues<RaceCamera>())
        {
            string[] lines = Render(LiveView() with { Camera = camera }, width, height, PixelTheme());
            string all = string.Join('\n', lines);

            Assert.Equal(height, lines.Length);
            Assert.All(lines, line => Assert.True(line.Length <= width, line));
            Assert.Contains(PixelScreen.Cell, all);
            Assert.DoesNotContain(HalfBlock, all);
            Assert.DoesNotContain("help picture", all);
            Assert.Equal(all.Count(c => c == '╭'), all.Count(c => c == '╰'));
            // The picture is sent from its first cell, so no label may cover that one.
            string first = lines.First(line => line.Contains(PixelScreen.Cell));
            Assert.Equal(PixelScreen.Cell, first[2]);
        }
    }

    [Fact]
    public void OnlyWherePicturesAreCoarseTheScreenSaysHowToGetThemSharp()
    {
        Assert.Contains("sharper picture: help picture", string.Join('\n', Render(LiveView(), 173, 51)));
        Assert.DoesNotContain("sharper picture", string.Join('\n', Render(LiveView(), 173, 51, PixelTheme())));
        Assert.Contains("CAMERA", string.Join('\n', Render(LiveView(), 173, 51)));
    }

    [Fact]
    public void ThePictureHasNoEdgeOfItsOwnRoundTheModel()
    {
        TestConsole console = new TestConsole().Width(173).Height(51).Colors(ColorSystem.TrueColor);
        var options = new RenderOptions(console.Profile.Capabilities, new Size(173, 51)) { Height = 51 };
        Segment[] segments = new PitWallScreenRenderer(new Theme()).Build(LiveView(), 173, 51, 1, PitWallScreenFocus.Map)
            .Render(options, 173).ToArray();

        // Round the model the terminal's own background stays: nothing is painted in the night colour but the labels.
        Assert.DoesNotContain(segments, segment => segment.Style.Background == new Color(IsoPicture.Night.R, IsoPicture.Night.G, IsoPicture.Night.B) &&
            !segment.Text.Any(char.IsLetterOrDigit) && !string.IsNullOrWhiteSpace(segment.Text) && !segment.Text.Any(c => c is >= '\u2800' and <= '\u28ff'));
    }

    // ---- How the cars move ---------------------------------------------------

    [Fact]
    public void APassIsSeenHappeningOverTheSector()
    {
        const double Sector = 1d / 3;
        var motion = new CarMotion();
        motion.Update(Cars(("A", 1), ("B", 0.99)), 0, Sector);
        double leader = 1 + Sector;
        MapCarView[] after = Cars(("B", leader), ("A", leader - 0.01));

        double[] ahead = Enumerable.Range(0, 21)
            .Select(step => motion.Update(after, step / 20d, Sector))
            .Select(laps => laps["A"] - laps["B"])
            .ToArray();

        Assert.Equal(0.01, ahead[0], 6);
        Assert.Equal(-0.01, ahead[^1], 6);
        for (int step = 1; step < ahead.Length; step++)
        {
            Assert.InRange(ahead[step - 1] - ahead[step], 0, 0.002);
        }
    }

    [Fact]
    public void CarsNeverJumpBetweenFramesOfARealRace()
    {
        (RaceSimulationSession race, Guid team) = CreateRace();
        const double Sector = 1d / RaceSimulation.SectorsPerLap;
        const int Frames = 10;
        var motion = new CarMotion();
        IReadOnlyDictionary<string, double>? last = null;
        for (int sector = 0; sector < 30; sector++)
        {
            race.Step();
            IReadOnlyList<MapCarView> cars = race.GetView(team, 1).MapCars!;
            for (int frame = 0; frame < Frames; frame++)
            {
                IReadOnlyDictionary<string, double> now = motion.Update(cars, frame / (double)Frames, Sector);
                foreach ((string driver, double laps) in now)
                {
                    if (last is not null && last.TryGetValue(driver, out double before))
                    {
                        // A frame moves a car a tenth of a sector; a stop spreads its loss over the whole sector.
                        Assert.InRange(laps - before, -0.12, 0.12);
                    }
                }

                last = now;
            }
        }
    }

    [Fact]
    public void ARaceThatSkipsAheadIsNotAnimatedAcrossTheGap()
    {
        var motion = new CarMotion();
        motion.Update(Cars(("A", 1), ("B", 0.5)), 0, 1d / 3);

        IReadOnlyDictionary<string, double> laps = motion.Update(Cars(("B", 9), ("A", 8.9)), 0, 1d / 3);

        Assert.Equal(9, laps["B"], 6);
        Assert.Equal(8.9, laps["A"], 6);
        Assert.Empty(motion.Update(Array.Empty<MapCarView>(), 0, 1d / 3));
    }

    // ---- Helpers -------------------------------------------------------------

    private static Theme PixelTheme() => new() { Pixels = PixelScreen.With(8, 17, IsoPicture.Night) };

    private static string Code(RaceView view, MapCarView car) =>
        IsoRaceMap.DriverCodes(view.TimingRows!.Select(row => row.DriverName))[car.DriverName];

    [Fact]
    public void NoTwoDriversShareACode()
    {
        string[] grid =
        {
            "Luis Costa", "Maria Costa", "Marco Costa", "Ken Tanaka", "Yui Tanaka", "Ada Okafor", "Amy Okafor",
            "Ann Tan", "Bo Li", "Bo Lim", "Cher", "Ivy O'Neil", "Priya Shah"
        };
        IReadOnlyDictionary<string, string> codes = IsoRaceMap.DriverCodes(grid);

        Assert.Equal(grid.Length, codes.Values.Distinct().Count());
        Assert.All(codes.Values, code => Assert.Equal(3, code.Length));
        Assert.Equal("SHA", codes["Priya Shah"]);
        Assert.Equal("LCO", codes["Luis Costa"]);
        // The same whatever order the cars are in.
        Assert.Equal(codes.OrderBy(item => item.Key), IsoRaceMap.DriverCodes(grid.Reverse()).OrderBy(item => item.Key));
    }

    [Fact]
    public void OnlyTheCarsNextToYoursAreRivals()
    {
        (string, bool)[] order = { ("A", false), ("B", false), ("Mine", true), ("C", false), ("D", false), ("Mate", true) };

        Assert.Equal(new[] { "B", "C", "D" }, IsoRaceMap.NearestRivals(order).Order());
        // Round a lap, the last car on the road is just behind the first.
        Assert.Equal(new[] { "A", "B", "C", "D" }, IsoRaceMap.NearestRivals(order, round: true).Order());
    }

    private static MapCarView[] Cars(params (string Name, double Laps)[] cars) =>
        cars.Select((car, index) => new MapCarView(index + 1, null, car.Name, false, car.Laps)).ToArray();

    private static string[] Render(
        RaceView view,
        int width,
        int height,
        Theme? theme = null,
        int speed = 1,
        ColorSystem colours = ColorSystem.TrueColor)
    {
        TestConsole console = new TestConsole().Width(width).Height(height).Colors(colours);
        console.Write(new PitWallScreenRenderer(theme ?? new Theme()).Build(view, width, height, speed, PitWallScreenFocus.Map));
        return console.Output.TrimEnd('\n').Replace("\r", string.Empty).Split('\n');
    }

    /// <summary>The frame with its colours: the letters alone are half blocks whatever is drawn.</summary>
    private static string Colours(PitWallScreenRenderer renderer, RaceView view)
    {
        TestConsole console = new TestConsole().Width(120).Height(30).Colors(ColorSystem.TrueColor);
        var options = new RenderOptions(console.Profile.Capabilities, new Size(120, 30)) { Height = 30 };
        return string.Concat(renderer.Build(view, 120, 30, 1, PitWallScreenFocus.Map)
            .Render(options, 120)
            .Select(segment => $"{segment.Text}{segment.Style.Foreground.ToHex()}{segment.Style.Background.ToHex()}"));
    }

    private static RaceView LiveView()
    {
        (RaceSimulationSession race, Guid team) = CreateRace();
        for (int step = 0; step < 13; step++)
        {
            race.Step();
        }

        return race.GetView(team, 1);
    }

    private static (RaceSimulationSession Race, Guid Team) CreateRace()
    {
        RaceEntry[] entries = HarnessRaceEntryBuilder.CreateBalancedGrid(78)
            .Select((entry, index) => entry with { DriverName = $"Dan Racer{(char)('a' + index)}", TeamName = $"Team {index / 2}" })
            .ToArray();
        Circuit circuit = SeasonCalendar.Circuits.First(item => item.Code == "SIL");
        var race = new RaceSimulation(entries, 26, 78, circuit.Character, RaceSettings.Full("Team 0"));
        race.RunQualifying();
        race.Start();
        Guid team = Guid.NewGuid();
        return (new RaceSimulationSession(race, team, "Team 0", new[] { "Dan Racera", "Dan Racerb" }, circuitCode: "SIL"), team);
    }
}
