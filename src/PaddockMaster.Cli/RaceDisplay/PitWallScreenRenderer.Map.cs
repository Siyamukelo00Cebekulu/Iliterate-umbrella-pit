using System.Globalization;
using PaddockMaster.Cli.RaceDisplay.Iso;
using PaddockMaster.Cli.RaceDisplay.Layouts;
using PaddockMaster.Cli.Screens;
using PaddockMaster.Core;
using Spectre.Console;
using Spectre.Console.Rendering;

namespace PaddockMaster.Cli.RaceDisplay;

/// <summary>
/// The race view, the home screen of a race: the circuit seen from a corner
/// (<see cref="IsoRaceMap"/>), or drawn flat in braille where that cannot be
/// shown, with every running car on it and your two cars below it; on the right the timing,
/// with strategy and the radio below; the command line along the bottom, so
/// you can race from this screen.
/// </summary>
public sealed partial class PitWallScreenRenderer
{
    private const int MapCarsHeight = 4;

    /// <summary>Timing keeps at least three cars: the leader and your two.</summary>
    private const int MapTimingMinimum = 6;

    /// <summary>From this size the race view is the whole design board: the track view with every panel round it.</summary>
    private const int BoardWidth = 126;
    private const int BoardHeight = 44;

    /// <summary>
    /// The race view on a large terminal, after boards 33 and 34: the track
    /// view with timing and strategy beside it, and both cars, the battles,
    /// the radio and the weather below.
    /// </summary>
    private IRenderable BuildBoard(RaceView view, int width, int height, int speedMultiplier)
    {
        IReadOnlyList<RaceTimingRow> rows = view.TimingRows ?? Array.Empty<RaceTimingRow>();
        int mainHeight = height - StatusBarHeight - CommandLineHeight;
        int sideWidth = Math.Clamp(width * 3 / 10, 47, 60);
        int leftWidth = width - sideWidth;
        int battleWidth = Math.Clamp(leftWidth * 38 / 100, 30, 64);
        int carsWidth = leftWidth - battleWidth;
        // The upper part keeps 28 rows: the whole field and three lines of strategy.
        int lower = Math.Clamp(Math.Min(mainHeight / 3, mainHeight - 28), 12, 18);
        int upper = mainHeight - lower;
        int timing = Math.Min(rows.Count + 3, upper - 5);
        const int CarsRows = 8;

        var root = new Layout("Root").SplitRows(
            new Layout("Status").Size(StatusBarHeight),
            new Layout("Main").Size(mainHeight),
            new Layout("CommandLine").Size(CommandLineHeight));
        root["Main"].SplitColumns(new Layout("Left").Size(leftWidth), new Layout("Side"));
        root["Left"].SplitRows(new Layout("Map").Size(upper), new Layout("Below").Size(lower));
        root["Below"].SplitColumns(new Layout("Own").Size(carsWidth), new Layout("Battle"));
        root["Own"].SplitRows(new Layout("Cars").Size(CarsRows), new Layout("Radio").Size(lower - CarsRows));
        root["Side"].SplitRows(
            new Layout("Timing").Size(timing),
            new Layout("Strategy").Size(upper - timing),
            new Layout("Weather").Size(lower));

        void Show(string name, int rowsHigh, Func<int, Panel> build) => root[name].Update(Fill(build(rowsHigh - 2), rowsHigh));
        root["Status"].Update(BuildStatusLine(view, speedMultiplier, width, PitWallScreenFocus.Map));
        Show("Map", upper, inner => BuildMapPanel(view, leftWidth - PanelChrome, inner, speedMultiplier));
        Show("Cars", CarsRows, inner => WallCars(view, carsWidth - PanelChrome, inner, "YOUR CARS"));
        Show("Radio", lower - CarsRows, inner => WallRadio(view, carsWidth - PanelChrome, inner));
        Show("Battle", lower, inner => WallBattle(view, battleWidth - PanelChrome, inner));
        Show("Timing", timing, inner => WallTiming(view, rows, sideWidth - PanelChrome, inner, teams: true));
        Show("Strategy", upper - timing, inner => WallStrategy(view, sideWidth - PanelChrome, inner));
        Show("Weather", lower, inner => WallWeather(view, sideWidth - PanelChrome, inner));
        root["CommandLine"].Update(Fill(BuildCompactCommandLine(view, width - PanelChrome), CommandLineHeight));
        return root;
    }

    private IRenderable BuildMapScreen(RaceView view, int width, int height, int speedMultiplier)
    {
        if (width >= BoardWidth && height >= BoardHeight)
        {
            return BuildBoard(view, width, height, speedMultiplier);
        }

        int mainHeight = Math.Max(8, height - StatusBarHeight - CommandLineHeight);
        int sideWidth = Math.Clamp(width * 2 / 5, 30, 48);
        int mapWidth = width - sideWidth;
        int mapHeight = mainHeight - MapCarsHeight;
        IReadOnlyList<RaceTimingRow> rows = view.TimingRows ?? Array.Empty<RaceTimingRow>();
        (int timingHeight, int strategyHeight, int radioHeight) = MapSideHeights(mainHeight, rows.Count);

        var side = new List<Layout> { new Layout("Timing").Size(timingHeight) };
        if (strategyHeight > 0)
        {
            side.Add(new Layout("Strategy").Size(strategyHeight));
        }

        side.Add(new Layout("Radio").Size(radioHeight));
        var root = new Layout("Root").SplitRows(
            new Layout("Status").Size(StatusBarHeight),
            new Layout("Main").Size(mainHeight),
            new Layout("CommandLine").Size(CommandLineHeight));
        root["Main"].SplitColumns(
            new Layout("Left").Size(mapWidth),
            new Layout("Side"));
        root["Left"].SplitRows(
            new Layout("Map").Size(mapHeight),
            new Layout("Cars").Size(MapCarsHeight));
        root["Side"].SplitRows(side.ToArray());

        root["Status"].Update(BuildStatusLine(view, speedMultiplier, width, PitWallScreenFocus.Map));
        root["Map"].Update(Fill(BuildMapPanel(view, mapWidth - PanelChrome, mapHeight - 2, speedMultiplier), mapHeight));
        root["Cars"].Update(Fill(BuildMapCarsPanel(view, mapWidth - PanelChrome), MapCarsHeight));
        root["Timing"].Update(Fill(BuildCompactTimingPanel(rows, sideWidth, timingHeight), timingHeight));
        if (strategyHeight > 0)
        {
            root["Strategy"].Update(Fill(
                BuildCompactStrategyPanel(view.Strategy, sideWidth - PanelChrome, strategyHeight - 2),
                strategyHeight));
        }

        root["Radio"].Update(Fill(
            BuildCompactRadioPanel(view, sideWidth - PanelChrome, radioHeight - 2),
            radioHeight));
        root["CommandLine"].Update(Fill(BuildCompactCommandLine(view, width - PanelChrome), CommandLineHeight));
        return root;
    }

    /// <summary>
    /// Shares the column beside the map. Strategy keeps two lines, three once
    /// the column is 24 rows; the radio about a third of the column (7 to 10
    /// rows); timing the rest. When rows are short the radio gives way first,
    /// then strategy, so timing always shows the leader and your cars. Timing
    /// never takes more rows than the field needs: the radio gets any spare.
    /// </summary>
    public static (int Timing, int Strategy, int Radio) MapSideHeights(int height, int cars)
    {
        int strategy = height >= 24 ? 5 : 4;
        int radio = Math.Clamp(height / 3, 7, 10);
        int timing = height - strategy - radio;
        if (timing < MapTimingMinimum)
        {
            radio = Math.Max(4, height - strategy - MapTimingMinimum);
            timing = height - strategy - radio;
        }

        if (timing < MapTimingMinimum)
        {
            strategy = 0;
            timing = height - radio;
        }

        int wanted = Math.Max(MapTimingMinimum, cars + 3);
        if (timing > wanted)
        {
            radio += timing - wanted;
            timing = wanted;
        }

        return (timing, strategy, radio);
    }

    private readonly IsoRaceMap _isoMap;

    private Panel BuildMapPanel(RaceView view, int innerWidth, int innerHeight, int speedMultiplier)
    {
        TrackShape shape = TrackMaps.For(view.CircuitCode);
        IReadOnlyList<string> lines = TrackMaps.Render(
            _theme,
            shape,
            innerWidth,
            Math.Max(2, innerHeight - 1),
            MapMarkers(view));
        string legend = _theme.Good("1 2") + _theme.Muted(" you  ") +
            _theme.Section(_theme.Ascii ? "o" : "•") + _theme.Muted(" field  ") +
            _theme.Bad("SC") + _theme.Muted(" safety car") +
            (_theme.Ascii || _theme.NoColor ? string.Empty : "  " + _theme.Good("F3") + _theme.Muted(" follow"));
        string title = TrackMaps.HasOutline(view.CircuitCode)
            ? SeasonCalendar.Circuits.FirstOrDefault(circuit => circuit.Code == view.CircuitCode)?.Name.ToUpperInvariant() ?? "MAP"
            : "TEST TRACK";
        IRenderable map = new Markup(string.Join("\n", lines.Append(legend)));
        string header = $"MAP · {title}";
        int rows = Math.Max(2, innerHeight - 1);
        RaceCamera camera = IsoRaceMap.CameraFor(view, speedMultiplier);
        if (!_theme.Ascii && !_theme.NoColor && _isoMap.Fits(camera, innerWidth, rows))
        {
            string shown = CameraBar(view, camera, innerWidth);
            map = _isoMap.Build(view, camera, innerWidth, rows, new Markup(string.Join("\n", lines)));
            map = new Rows(map, new Markup(shown));
            if (camera == RaceCamera.Follow)
            {
                header = $"{header} · CAR {IsoRaceMap.Followed(view)!.CarNumber}";
            }
        }

        return new Panel(map)
            .Header(_theme.Section(header))
            .Border(_theme.Border)
            .BorderColor(_theme.BorderColor);
    }

    /// <summary>Under the picture: which camera is on, and how to change it.</summary>
    private string CameraBar(RaceView view, RaceCamera camera, int inner)
    {
        string Choice(string text, bool on) => on ? _theme.Selected($" {text} ") : _theme.Header($" {text} ");
        MapCarView? followed = IsoRaceMap.Followed(view);
        var fields = new List<string> { _theme.Muted("CAMERA"), Choice("CIRCUIT", camera == RaceCamera.Circuit) };
        fields.AddRange((view.OwnCars ?? Array.Empty<OwnCarView>()).Take(2).Select(car => Choice(
            $"{car.CarNumber} {LastName(car.DriverName).ToUpperInvariant()}",
            camera == RaceCamera.Follow && car.CarNumber == followed?.CarNumber)));
        string keys = camera == RaceCamera.Follow
            ? _theme.Good("F3") + _theme.Muted(" circuit  ") + _theme.Good("1/2") + _theme.Muted(" car")
            : view.Camera == RaceCamera.Follow
                ? _theme.Muted($"follows a car at {IsoRaceMap.FollowTopSpeed}x or slower")
                : _theme.Good("F3") + _theme.Muted(" follow");
        // The keys matter most, so they are the last to go when it is narrow.
        while (fields.Count > 0 && VisibleWidth(string.Join(" ", fields)) + 2 + VisibleWidth(keys) > inner)
        {
            fields.RemoveAt(fields.Count > 1 ? fields.Count - 1 : 0);
        }

        string bar = string.Join(" ", fields.Append(" " + keys));
        const string Hint = "sharper picture: help picture";
        return !_isoMap.InPixels && VisibleWidth(bar) + 3 + Hint.Length <= inner
            ? bar + new string(' ', inner - VisibleWidth(bar) - Hint.Length) + _theme.Muted(Hint)
            : bar;
    }

    /// <summary>Running cars, moved on through the sector being driven, and the safety car just ahead of the leader.</summary>
    public static IReadOnlyList<MapMarker> MapMarkers(RaceView view)
    {
        IReadOnlyList<MapCarView> cars = view.MapCars ?? Array.Empty<MapCarView>();
        double moving = view.Phase == RaceSessionPhase.Finished
            ? 0
            : Math.Clamp(view.SectorFraction, 0, 1) / RaceSimulation.SectorsPerLap;
        var markers = cars
            .Select(car => new MapMarker(
                car.Laps + moving,
                car.IsPlayerCar && car.CarNumber is int number ? number.ToString(CultureInfo.InvariantCulture) : "•",
                car.IsPlayerCar ? MapMarkerStyle.Player : car.Position == 1 ? MapMarkerStyle.Leader : MapMarkerStyle.Field))
            .ToList();
        MapCarView? leader = cars.OrderBy(car => car.Position).FirstOrDefault();
        if (view.Flag == RaceFlagState.SafetyCar && leader is not null)
        {
            markers.Add(new MapMarker(leader.Laps + moving + 0.02, "SC", MapMarkerStyle.SafetyCar));
        }

        return markers;
    }

    private Panel BuildMapCarsPanel(RaceView view, int innerWidth)
    {
        IReadOnlyList<OwnCarView> cars = view.OwnCars ?? Array.Empty<OwnCarView>();
        IReadOnlyList<RaceTimingRow> timing = view.TimingRows ?? Array.Empty<RaceTimingRow>();
        // Under a narrow map each car still fits one line: a shorter name,
        // a shorter wear bar, fuel in whole kilograms and the pace as STD.
        bool roomy = innerWidth >= 60;
        int nameWidth = roomy ? 12 : 11;
        var lines = new List<string>();
        foreach (OwnCarView car in cars.Take(2))
        {
            RaceTimingRow? row = timing.FirstOrDefault(item => item.IsPlayerCar && item.DriverName == car.DriverName);
            string position = row is null ? "P-" : row.PitStatus == "Retired" ? "OUT" : $"P{row.Position}";
            string delta = row?.PositionDelta is int change && change != 0
                ? (change > 0 ? $" ▲{change}" : $" ▼{-change}")
                : string.Empty;
            string fuel = car.FuelMassKg is double kg
                ? kg.ToString(roomy ? "0.0" : "0", CultureInfo.InvariantCulture) + "kg"
                : "--";
            string name = Fit(SessionScreenRenderer.ShortName(car.DriverName).ToUpperInvariant(), nameWidth);
            string head = $"{car.CarNumber ?? 0} {name.PadRight(nameWidth)} {position}{delta}";
            bool selected = car.CarNumber == view.SelectedCar;
            string text = (selected ? _theme.Good(head) : Markup.Escape(head)) + (roomy ? "  " : " ") +
                _theme.Tyre(car.TyreCompound) + Markup.Escape($" {car.TyreAgeLaps ?? 0}L ") +
                _theme.PercentBar(car.TyreWearPercent is double used ? (int)Math.Round(100 - used) : null, roomy ? 8 : 5) +
                Markup.Escape(roomy
                    ? $"  FUEL {fuel}  {car.PaceMode ?? "-"}"
                    : $" {fuel} {PlainPace(car.PaceMode)}");
            lines.Add(text);
        }

        if (lines.Count == 0)
        {
            lines.Add(_theme.Muted("No cars of yours in this race."));
        }

        return new Panel(new Markup(string.Join("\n", lines)))
            .Header(_theme.Section("YOUR CARS"))
            .Border(_theme.Border)
            .BorderColor(_theme.BorderColor);
    }
}
