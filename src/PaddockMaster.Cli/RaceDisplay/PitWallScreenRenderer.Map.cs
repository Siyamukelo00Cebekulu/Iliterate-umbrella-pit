using System.Globalization;
using PaddockMaster.Cli.Screens;
using PaddockMaster.Core;
using Spectre.Console;
using Spectre.Console.Rendering;

namespace PaddockMaster.Cli.RaceDisplay;

/// <summary>
/// The MAP wall, the home screen of a race: the circuit drawn in braille with
/// every running car on it and your two cars below it; on the right the timing,
/// with strategy and the radio below; the command line along the bottom, so
/// you can race from this screen.
/// </summary>
public sealed partial class PitWallScreenRenderer
{
    private const int MapCarsHeight = 4;

    /// <summary>Timing keeps at least three cars: the leader and your two.</summary>
    private const int MapTimingMinimum = 6;

    private IRenderable BuildMapScreen(RaceView view, int width, int height, int speedMultiplier, bool compact)
    {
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

        root["Status"].Update(compact
            ? BuildStatusBar(view, speedMultiplier, width)
            : BuildLargeStatusLine(view, speedMultiplier, width));
        root["Map"].Update(Fill(BuildMapPanel(view, mapWidth - PanelChrome, mapHeight - 2), mapHeight));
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

    private Panel BuildMapPanel(RaceView view, int innerWidth, int innerHeight)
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
            _theme.Bad("SC") + _theme.Muted(" safety car");
        string title = TrackMaps.HasOutline(view.CircuitCode)
            ? SeasonCalendar.Circuits.FirstOrDefault(circuit => circuit.Code == view.CircuitCode)?.Name.ToUpperInvariant() ?? "MAP"
            : "TEST TRACK";
        return new Panel(new Markup(string.Join("\n", lines.Append(legend))))
            .Header(_theme.Section($"MAP · {title}"))
            .Border(_theme.Border)
            .BorderColor(_theme.BorderColor);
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
            double? wear = car.TyreWearPercent is { } corners
                ? new[] { corners.FrontLeft, corners.FrontRight, corners.RearLeft, corners.RearRight }
                    .Where(value => value is not null)
                    .Select(value => value!.Value)
                    .DefaultIfEmpty(0)
                    .Max()
                : null;
            string fuel = car.FuelMassKg is double kg
                ? kg.ToString(roomy ? "0.0" : "0", CultureInfo.InvariantCulture) + "kg"
                : "--";
            string name = Fit(SessionScreenRenderer.ShortName(car.DriverName).ToUpperInvariant(), nameWidth);
            string head = $"{car.CarNumber ?? 0} {name.PadRight(nameWidth)} {position}{delta}";
            bool selected = car.CarNumber == view.SelectedCar;
            string text = (selected ? _theme.Good(head) : Markup.Escape(head)) + (roomy ? "  " : " ") +
                _theme.Tyre(car.TyreCompound) + Markup.Escape($" {car.TyreAgeLaps ?? 0}L ") +
                _theme.PercentBar(wear is double used ? (int)Math.Round(100 - used) : null, roomy ? 8 : 5) +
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
