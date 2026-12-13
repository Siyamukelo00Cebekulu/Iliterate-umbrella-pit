using System.Globalization;
using PaddockMaster.Cli.Screens;
using PaddockMaster.Core;
using Spectre.Console;
using Spectre.Console.Rendering;

namespace PaddockMaster.Cli.RaceDisplay;

/// <summary>
/// The MAP wall: the circuit drawn in braille with every running car on it,
/// the top of the timing beside it, your two cars below, and the command line,
/// so you can race from this screen.
/// </summary>
public sealed partial class PitWallScreenRenderer
{
    private const int MapCarsHeight = 4;

    private IRenderable BuildMapScreen(RaceView view, int width, int height, int speedMultiplier)
    {
        int mainHeight = Math.Max(8, height - StatusBarHeight - MapCarsHeight - CommandLineHeight);
        int timingWidth = Math.Clamp(width * 2 / 5, 30, 48);
        int mapWidth = width - timingWidth;
        var root = new Layout("Root").SplitRows(
            new Layout("Status").Size(StatusBarHeight),
            new Layout("Main").Size(mainHeight),
            new Layout("Cars").Size(MapCarsHeight),
            new Layout("CommandLine").Size(CommandLineHeight));
        root["Main"].SplitColumns(
            new Layout("Map").Size(mapWidth),
            new Layout("Timing"));
        root["Status"].Update(BuildStatusBar(view, speedMultiplier, width));
        root["Map"].Update(Fill(BuildMapPanel(view, mapWidth - PanelChrome, mainHeight - 2), mainHeight));
        root["Timing"].Update(Fill(
            BuildCompactTimingPanel(view.TimingRows ?? Array.Empty<RaceTimingRow>(), timingWidth, mainHeight),
            mainHeight));
        root["Cars"].Update(Fill(BuildMapCarsPanel(view, width - PanelChrome), MapCarsHeight));
        root["CommandLine"].Update(Fill(BuildCompactCommandLine(view, width - PanelChrome), CommandLineHeight));
        return root;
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
            string fuel = car.FuelMassKg is double kg ? kg.ToString("0.0", CultureInfo.InvariantCulture) + "kg" : "--";
            string head = $"{car.CarNumber ?? 0} {Fit(SessionScreenRenderer.ShortName(car.DriverName).ToUpperInvariant(), 12),-12} {position}{delta}";
            bool selected = car.CarNumber == view.SelectedCar;
            string text = (selected ? _theme.Good(head) : Markup.Escape(head)) + "  " +
                _theme.Tyre(car.TyreCompound) + Markup.Escape($" {car.TyreAgeLaps ?? 0}L ") +
                _theme.PercentBar(wear is double used ? (int)Math.Round(100 - used) : null, 8) +
                Markup.Escape($"  FUEL {fuel}  {car.PaceMode ?? "-"}");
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
