using PaddockMaster.Cli.RaceDisplay.Iso;
using PaddockMaster.Cli.RaceDisplay.Session;
using PaddockMaster.Core;
using Spectre.Console;
using Spectre.Console.Rendering;

namespace PaddockMaster.Cli.Screens;

/// <summary>The circuit seen from a corner, or the road beside your car, in the map panel of a session.</summary>
public sealed partial class SessionScreenRenderer
{
    /// <summary>
    /// The whole screen. The same lines as <see cref="Lines"/>, with the race's
    /// track picture in the map panel wherever a race would show it.
    /// </summary>
    public IRenderable Build(TrackSessionSnapshot snapshot, SessionScreenState state, int width = 80, int height = 24)
    {
        (int columns, int rows) = MapSize(width, height);
        RaceCamera camera = CameraFor(snapshot, state);
        if (_theme.Ascii || _theme.NoColor || !_isoMap.Fits(camera, columns, rows - 1))
        {
            return new Markup(string.Join("\n", Lines(snapshot, state, width, height)));
        }

        var flat = new Markup(string.Join("\n", MapRows(snapshot, state, columns, rows).Take(rows - 1)));
        IsoMapView view = PictureOf(snapshot, state);
        string[] under = Enumerable.Repeat(string.Empty, rows - 1).Append(BuildCameraBar(snapshot, state, view.Followed, columns)).ToArray();
        string title = view.Followed is null ? MapTitle(state) : $"{MapTitle(state)} · CAR {view.Followed.CarNumber}";
        // Below the status line and the panel's top edge, inside its left edge.
        return new Inset(
            new Markup(string.Join("\n", Screen(snapshot, state, width, height, title, under))),
            _isoMap.Build(view, columns, rows - 1, flat),
            column: 2,
            row: 2,
            columns,
            rows - 1);
    }

    /// <summary>The camera that will be used: beside the selected car, while it is out and the session slow enough to watch.</summary>
    public static RaceCamera CameraFor(TrackSessionSnapshot snapshot, SessionScreenState state) =>
        state.Camera == RaceCamera.Follow && state.Speed <= IsoRaceMap.FollowTopSpeed && Selected(snapshot, state) is SessionCarSnapshot car && IsOut(car)
            ? RaceCamera.Follow
            : RaceCamera.Circuit;

    private static SessionCarSnapshot? Selected(TrackSessionSnapshot snapshot, SessionScreenState state) =>
        snapshot.Cars.FirstOrDefault(car => car.CarNumber == state.SelectedCar);

    private static bool IsOut(SessionCarSnapshot car) =>
        car.State is SessionCarState.OutLap or SessionCarState.Flying or SessionCarState.InLap;

    /// <summary>
    /// The cars on track for the picture. The session moves every car a sector
    /// at a time, so cars on the same sector would drive inside each other:
    /// each keeps its own distance behind instead, the same all session. Your
    /// cars keep the least, so they cross the line as their time comes up.
    /// </summary>
    public static IsoMapView PictureOf(TrackSessionSnapshot snapshot, SessionScreenState state)
    {
        double moving = snapshot.Finished ? 0 : Math.Clamp(state.SectorFraction, 0, 1);
        string team = snapshot.Cars.FirstOrDefault(car => car.CarNumber is not null)?.TeamName ?? string.Empty;
        IReadOnlyDictionary<string, (string Code, int Colour)> teams = RaceSimulationSession.TeamCodes(snapshot.Cars.Select(car => car.TeamName), team);
        Dictionary<string, int> places = snapshot.Cars
            .OrderBy(car => car.CarNumber ?? int.MaxValue)
            .ThenBy(car => car.DriverName, StringComparer.Ordinal)
            .Select((car, index) => (car.DriverName, index))
            .ToDictionary(item => item.DriverName, item => item.index, StringComparer.Ordinal);
        double apart = 1d / RaceSimulation.SectorsPerLap / Math.Max(1, places.Count);
        IsoMapCar[] cars = snapshot.Cars.Where(IsOut).Select(car =>
        {
            // Before a first lap the place on the timing means nothing.
            bool timed = car.BestLap is not null;
            return new IsoMapCar(
                car.DriverName,
                car.Position,
                car.CarNumber,
                (SectorOf(car) + moving) / RaceSimulation.SectorsPerLap - places[car.DriverName] * apart,
                teams[car.TeamName].Colour,
                car.Tyre?.ToString(),
                IsoRaceMap.TagText(car.DriverName, timed ? car.Position : null, car.CarNumber, car.State switch
                {
                    SessionCarState.OutLap => "OUT LAP",
                    SessionCarState.InLap => "IN LAP",
                    _ => timed ? null : "NO LAP"
                }),
                Named: timed && car.Position == 1,
                Slow: car.State != SessionCarState.Flying);
        }).ToArray();
        return new IsoMapView(
            SeasonCalendar.Find(state.CircuitName).Code,
            cars,
            CameraFor(snapshot, state) == RaceCamera.Follow ? cars.First(car => car.CarNumber == state.SelectedCar) : null);
    }

    private string BuildCameraBar(TrackSessionSnapshot snapshot, SessionScreenState state, IsoMapCar? followed, int width)
    {
        string? waiting = state.Camera != RaceCamera.Follow || followed is not null ? null
            : state.Speed > IsoRaceMap.FollowTopSpeed ? $"follows a car at {IsoRaceMap.FollowTopSpeed}x or slower"
            : $"car {state.SelectedCar} is not on track";
        return CameraBar.Build(
            _theme,
            _isoMap.InPixels,
            snapshot.PlayerCars.Select(car => (car.CarNumber, car.DriverName)),
            followed?.CarNumber,
            waiting,
            width,
            _theme.Muted("GARAGE ") + snapshot.Cars.Count(car => car.State == SessionCarState.Garage));
    }

    /// <summary>One renderable with another laid over some of its cells.</summary>
    private sealed class Inset(IRenderable page, IRenderable picture, int column, int row, int columns, int rows) : IRenderable
    {
        public Measurement Measure(RenderOptions options, int maxWidth) => page.Measure(options, maxWidth);

        public IEnumerable<Segment> Render(RenderOptions options, int maxWidth)
        {
            List<SegmentLine> lines = Segment.SplitLines(page.Render(options, maxWidth), maxWidth);
            List<SegmentLine> laid = Segment.SplitLines(picture.Render(options, columns), columns);
            for (int index = 0; index < lines.Count; index++)
            {
                if (index > 0)
                {
                    yield return Segment.LineBreak;
                }

                bool covered = index >= row && index < row + rows && index - row < laid.Count;
                foreach (Segment segment in covered ? Cells(lines[index], 0, column) : lines[index])
                {
                    yield return segment;
                }

                if (covered)
                {
                    foreach (Segment segment in laid[index - row])
                    {
                        yield return segment;
                    }

                    int short_ = columns - laid[index - row].Sum(segment => segment.CellCount());
                    if (short_ > 0)
                    {
                        yield return Segment.Padding(short_);
                    }

                    foreach (Segment segment in Cells(lines[index], column + columns, int.MaxValue))
                    {
                        yield return segment;
                    }
                }
            }
        }

        /// <summary>The part of a line from one cell up to another.</summary>
        private static IEnumerable<Segment> Cells(IEnumerable<Segment> line, int from, int to)
        {
            int at = 0;
            foreach (Segment segment in line)
            {
                int length = segment.CellCount();
                (int start, int end) = (Math.Max(from, at), Math.Min(to, at + length));
                if (start < end)
                {
                    Segment rest = start > at ? segment.Split(start - at).Second! : segment;
                    yield return end < at + length ? rest.Split(end - start).First : rest;
                }

                at += length;
            }
        }
    }
}
