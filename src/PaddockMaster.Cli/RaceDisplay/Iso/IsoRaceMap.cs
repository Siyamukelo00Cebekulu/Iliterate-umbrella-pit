using System.Globalization;
using PaddockMaster.Cli.RaceDisplay.Pixels;
using PaddockMaster.Cli.Screens;
using PaddockMaster.Core;
using Spectre.Console.Rendering;

namespace PaddockMaster.Cli.RaceDisplay.Iso;

public enum RaceCamera
{
    /// <summary>The whole circuit.</summary>
    Circuit,

    /// <summary>Beside the selected car.</summary>
    Follow
}

/// <summary>
/// The track seen from a corner, after the "isometric race view" boards: the
/// whole circuit as a model, or the camera beside the car you have selected.
/// Keeps each circuit it has built, and the still parts of the wide picture,
/// so a frame only has to draw what moves.
/// </summary>
public sealed class IsoRaceMap
{
    /// <summary>Smaller than this the circuit is a smudge, and the flat map reads better.</summary>
    public const int CircuitColumns = 54;
    public const int CircuitRows = 16;

    /// <summary>The camera beside a car needs room for the car and one ahead or behind.</summary>
    public const int FollowColumns = 30;
    public const int FollowRows = 8;

    /// <summary>Faster than this, the ground beside a car goes by in a blur of flashes.</summary>
    public const int FollowTopSpeed = 2;

    private const double CircuitSpan = 279;
    private const double CloseScale = 0.2;

    /// <summary>Cars are drawn a little large, or they would be lost on the road.</summary>
    private const double CloseSize = 1.3;
    private const double ModelSize = 1.4;
    private static readonly Rgb CarOne = Rgb.Hex(0x0dbc79);
    private static readonly Rgb CarTwo = Rgb.Hex(0xffb000);
    private static readonly Rgb Rival = Rgb.Hex(0xb8b8b8);
    private static readonly Rgb SlowRival = Rgb.Hex(0x7d7d7d);
    private static readonly Rgb SlowDot = Rgb.Hex(0x8a6a2c);
    private static readonly Rgb Dark = Rgb.Hex(0x191a1b);
    private static readonly Rgb White = Rgb.Hex(0xffffff);
    private static readonly Rgb SafetyCarRed = Rgb.Hex(0xc4342e);

    /// <summary>The second colour of each team in <see cref="Theme.TeamColours"/>.</summary>
    private static readonly Rgb[] TeamTrims =
        new[] { 0xffffff, 0xf14c4c, 0xffffff, 0x20313a, 0xffffff, 0xe8e8e8, 0x303030, 0xffffff, 0x303030, 0x3b78c4 }.Select(Rgb.Hex).ToArray();

    private readonly PixelScreen? _screen;
    private readonly CarMotion _motion = new();
    private readonly Dictionary<(string Code, IsoDetail Detail), (IsoTrack Track, IsoWorld World)> _worlds = new();
    private (string Code, IsoDetail Detail, int Columns, int Rows) _stillKey;
    private IsoScene? _still;
    private IsoScene? _frame;

    /// <param name="screen">Real pixels, where the terminal shows them.</param>
    public IsoRaceMap(PixelScreen? screen = null) => _screen = screen;

    /// <summary>Whether the picture is in real pixels rather than characters.</summary>
    public bool InPixels => _screen is { Supported: true };

    /// <summary>How long a frame stays up, and how long the loop rests after drawing one. Beside a car the ground moves fast.</summary>
    public static (int FrameMs, int RestMs) Pace(Theme theme, bool following, int flatFrameMs) =>
        following ? (30, 1) : (theme.Pixels is { Supported: true } ? Math.Min(90, flatFrameMs) : flatFrameMs, 50);

    /// <summary>The camera that will be used: following a car needs a car, and a race slow enough to watch.</summary>
    public static RaceCamera CameraFor(RaceView view, int speedMultiplier) =>
        view.Camera == RaceCamera.Follow && speedMultiplier <= FollowTopSpeed && Followed(view) is not null
            ? RaceCamera.Follow
            : RaceCamera.Circuit;

    /// <summary>In real pixels the circuit stays clear in a much smaller panel.</summary>
    public bool Fits(RaceCamera camera, int columns, int rows) => camera == RaceCamera.Follow || InPixels
        ? columns >= FollowColumns && rows >= FollowRows
        : columns >= CircuitColumns && rows >= CircuitRows;

    /// <summary>The race, each car's gap easing from one sector to the next.</summary>
    public IRenderable Build(RaceView view, RaceCamera camera, int columns, int rows, IRenderable fallback) =>
        Build(OfRace(view, camera), columns, rows, fallback);

    public IRenderable Build(IsoMapView view, int columns, int rows, IRenderable fallback)
    {
        bool close = view.Followed is not null;
        return InPixels
            ? BuildPixels(view, close, columns, rows, _screen!)
            : BuildSketch(view, close, columns, rows, fallback);
    }

    private IRenderable BuildSketch(IsoMapView view, bool close, int columns, int rows, IRenderable fallback)
    {
        TrackShape shape = TrackMaps.For(view.CircuitCode);
        Shot shot = Take(view, shape, close, close ? IsoDetail.Close : IsoDetail.Sketch,
            columns * IsoPicture.CellWidth, rows * IsoPicture.CellHeight,
            Math.Clamp(columns / 46d, 1.5, 4) * IsoPicture.CellWidth, IsoPicture.Night);
        var labels = new LabelBoard(columns, rows);
        if (HasSmallMap(close, columns, rows))
        {
            // First, so the names of cars behind it find room elsewhere.
            AddSmallMap(labels, shape, shot.Cars, columns);
        }

        AddTags(labels, view, shape, shot, close, IsoPicture.CellWidth, IsoPicture.CellHeight);
        return new IsoPicture(shot.Scene, labels.Labels, fallback);
    }

    private IRenderable BuildPixels(IsoMapView view, bool close, int columns, int rows, PixelScreen screen)
    {
        TrackShape shape = TrackMaps.For(view.CircuitCode);
        (int width, int height) = ((int)Math.Round(columns * screen.CellWidth), (int)Math.Round(rows * screen.CellHeight));
        // Pixels as large as the design's: one for the model, two beside a car, more on a dense screen.
        int scale = Math.Max(1, (int)Math.Round(screen.CellWidth / 8)) * (close ? 2 : 1);
        (int across, int down) = ((width + scale - 1) / scale, (height + scale - 1) / scale);
        Shot shot = Take(view, shape, close, close ? IsoDetail.Close : IsoDetail.Model,
            across, down, Math.Clamp(across / 46.8, 6, 12), screen.Background);
        Rgb[] pixels = PixelCanvas.Enlarge(shot.Scene, scale, width, height);
        var canvas = new PixelCanvas(pixels, width, height);
        var labels = new LabelBoard(columns, rows);
        // The picture is sent where its first cell is, so that cell is never text.
        labels.Block(0, 0, 1, 1);
        if (HasSmallMap(close, columns, rows))
        {
            const int MapColumns = 24;
            const int MapRows = 6;
            labels.Block(columns - MapColumns - 1, 0, MapColumns + 1, MapRows + 1);
            DrawSmallMap(canvas, shot, screen,
                (columns - MapColumns - 0.5) * screen.CellWidth, 0.5 * screen.CellHeight, MapColumns * screen.CellWidth, MapRows * screen.CellHeight);
        }

        foreach ((IsoLabel label, double x, double y) in AddTags(labels, view, shape, shot, close, screen.CellWidth / scale, screen.CellHeight / scale))
        {
            double foot = y * scale - 5;
            double from = (label.Row + 1) * screen.CellHeight;
            int stem = Math.Clamp((int)(x * scale), (int)(label.Column * screen.CellWidth) + 1, (int)((label.Column + label.Text.Length) * screen.CellWidth) - 2);
            canvas.Fill(stem, (int)from, stem + 2, (int)foot, label.Paper);
        }

        screen.Stage(new PixelImage(columns, rows, width, height, pixels, labels.Labels));
        return new PixelPicture(columns, rows, labels.Labels);
    }

    private static bool HasSmallMap(bool close, int columns, int rows) => close && columns >= 60 && rows >= 16;

    /// <summary>A drawn frame and where the cars are in it.</summary>
    private sealed record Shot(IsoScene Scene, IsoTrack Track, IReadOnlyList<PlacedCar> Cars);

    private Shot Take(IsoMapView view, TrackShape shape, bool close, IsoDetail detail, int width, int height, double closeZoom, Rgb background)
    {
        (IsoTrack track, IsoWorld world) = WorldFor(shape, detail);
        double size = close ? CloseSize : ModelSize;
        IReadOnlyList<PlacedCar> cars = Place(view, track, detail == IsoDetail.Sketch ? IsoCar.FarLength : IsoCar.Length * size);
        IsoScene scene = Scene(width, height);
        if (close)
        {
            PlacedCar mine = cars.First(car => car.View.DriverName == view.Followed!.DriverName);
            scene.Zoom = closeZoom;
            // Look a little up the road, where the race is coming from the player's point of view.
            scene.LookAt(mine.X + Math.Cos(mine.Heading) * 3, mine.Y + Math.Sin(mine.Heading) * 3);
            scene.Clear(background);
            world.Draw(scene);
        }
        else
        {
            scene.CopyFrom(StillCircuit(shape.Code, detail, track, world, width, height, background));
        }

        foreach (PlacedCar car in cars.Where(car => scene.Sees(car.X, car.Y, 12)))
        {
            if (detail == IsoDetail.Sketch)
            {
                IsoCar.DrawFar(scene, car.X, car.Y, car.Heading, car.Body);
            }
            else
            {
                IsoCar.Draw(scene, car.X, car.Y, car.Heading, car.Body, car.Trim, car.Tyre, size, Math.Clamp(car.Bend / 60, -0.35, 0.35));
            }
        }

        if (!close && SafetyCarSpot(view, track, cars) is RoadSpot ahead)
        {
            if (detail == IsoDetail.Sketch)
            {
                IsoCar.DrawFar(scene, ahead.X, ahead.Y, ahead.Heading, White);
            }
            else
            {
                IsoCar.Draw(scene, ahead.X, ahead.Y, ahead.Heading, White, SafetyCarRed, White, size);
            }
        }

        return new Shot(scene, track, cars);
    }

    private static RoadSpot? SafetyCarSpot(IsoMapView view, IsoTrack track, IReadOnlyList<PlacedCar> cars) =>
        view.SafetyCarLeads is not null && cars.FirstOrDefault(car => car.View.DriverName == view.SafetyCarLeads.DriverName) is PlacedCar leader
            ? track.At(leader.At + 0.02)
            : null;

    /// <summary>Names the cars and, from above, the corners. Returns each car's tag with the car's place in the scene.</summary>
    private static List<(IsoLabel Label, double X, double Y)> AddTags(
        LabelBoard labels, IsoMapView view, TrackShape shape, Shot shot, bool close, double cellWidth, double cellHeight)
    {
        var tags = new List<(IsoLabel, double, double)>();
        void Tag(double worldX, double worldY, string text, Rgb ink, Rgb paper)
        {
            (double x, double y) = shot.Scene.Project(new Point3(worldX, worldY, 0));
            (int column, int row) = ((int)Math.Floor(x / cellWidth), (int)Math.Floor(y / cellHeight));
            if (column >= 0 && column < labels.Columns && row >= 0 && row < labels.Rows &&
                labels.Above(column, row, close ? 3 : 2, text, ink, paper) is IsoLabel label)
            {
                tags.Add((label, x, y));
            }
        }

        foreach (PlacedCar car in shot.Cars.Where(car => car.View.IsPlayerCar || (close ? car.View.Rival : car.View.Named))
            .OrderByDescending(car => car.View.IsPlayerCar).ThenBy(car => car.View.Position))
        {
            Tag(car.X, car.Y, car.View.Tag, Dark,
                car.View.IsPlayerCar ? car.View.CarNumber == 1 ? CarOne : CarTwo : car.View.Slow ? SlowRival : Rival);
        }

        if (!close)
        {
            if (SafetyCarSpot(view, shot.Track, shot.Cars) is RoadSpot ahead)
            {
                Tag(ahead.X, ahead.Y, " SC ", White, SafetyCarRed);
            }

            NameCorners(labels, shape, shot.Track, shot.Scene, cellWidth, cellHeight);
        }

        return tags;
    }

    /// <summary>The car the camera is beside: the selected one, or your other car once it has retired.</summary>
    public static MapCarView? Followed(RaceView view)
    {
        MapCarView[] own = (view.MapCars ?? Array.Empty<MapCarView>()).Where(car => car.IsPlayerCar).ToArray();
        return own.FirstOrDefault(car => car.CarNumber == view.SelectedCar) ?? own.FirstOrDefault();
    }

    /// <summary>
    /// A three-letter code for each driver, all different: the start of the
    /// surname, and for drivers whose surnames start alike the first name's
    /// initial and two letters of the surname (LCO and MCO, not two COS).
    /// </summary>
    public static IReadOnlyDictionary<string, string> DriverCodes(IEnumerable<string> driverNames)
    {
        static string Letters(string text) => new string(text.Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();
        var drivers = driverNames.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).Select(name =>
        {
            string[] names = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            string surname = Letters(names.Length == 0 ? string.Empty : names[^1]).PadRight(3, 'X');
            string first = Letters(names.Length < 2 ? string.Empty : names[0]);
            return (Name: name, Surname: surname, Start: surname[..3], First: first);
        }).ToArray();
        ILookup<string, string> alike = drivers.ToLookup(driver => driver.Start, driver => driver.Name);
        Dictionary<string, string> codes = drivers
            .Where(driver => alike[driver.Start].Count() == 1)
            .ToDictionary(driver => driver.Name, driver => driver.Start, StringComparer.Ordinal);
        HashSet<string> taken = codes.Values.ToHashSet(StringComparer.Ordinal);
        foreach (var driver in drivers.Where(driver => !codes.ContainsKey(driver.Name)))
        {
            codes[driver.Name] = driver.First.Take(1).Select(initial => $"{initial}{driver.Surname[..2]}")
                .Concat(driver.First.Skip(1).Select(letter => $"{driver.First[0]}{letter}{driver.Surname[0]}"))
                .Concat(driver.Surname.Skip(2).Select(letter => $"{driver.Surname[..2]}{letter}"))
                .Concat(Enumerable.Range(1, 99).Select(number => string.Create(CultureInfo.InvariantCulture, $"{driver.Surname[0]}{number:00}")))
                .First(taken.Add);
        }

        return codes;
    }

    /// <summary>The drivers just ahead of and just behind each of your cars, in the order given.</summary>
    public static IReadOnlySet<string> NearestRivals(IReadOnlyList<(string DriverName, bool Own)> order, bool round = false)
    {
        var rivals = new HashSet<string>(StringComparer.Ordinal);
        for (int index = 0; index < order.Count; index++)
        {
            foreach (int beside in order[index].Own ? new[] { index - 1, index + 1 } : Array.Empty<int>())
            {
                int at = round ? (beside + order.Count) % order.Count : beside;
                if (at >= 0 && at < order.Count && !order[at].Own)
                {
                    rivals.Add(order[at].DriverName);
                }
            }
        }

        return rivals;
    }

    /// <summary>A tag: the player's cars by number, the others by position, if they have one yet. A note replaces the position.</summary>
    public static string TagText(string name, int? position, int? carNumber, string? note = null)
    {
        string place = string.Create(CultureInfo.InvariantCulture, $"P{position}");
        return carNumber is int number
            ? string.Create(CultureInfo.InvariantCulture, $" {number} {name} {note ?? place} ")
            : position is null ? $" {name} " : $" {place} {name} ";
    }

    private IsoMapView OfRace(RaceView view, RaceCamera camera)
    {
        IReadOnlyList<MapCarView> cars = view.MapCars ?? Array.Empty<MapCarView>();
        double moving = view.Phase == RaceSessionPhase.Finished ? 0 : view.SectorFraction;
        IReadOnlyDictionary<string, double> laps = _motion.Update(cars, moving, 1d / RaceSimulation.SectorsPerLap);
        Dictionary<string, RaceTimingRow> timing = (view.TimingRows ?? Array.Empty<RaceTimingRow>())
            .GroupBy(row => row.DriverName, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
        IReadOnlyDictionary<string, string> codes = DriverCodes((view.TimingRows ?? Array.Empty<RaceTimingRow>())
            .Select(row => row.DriverName).Concat(cars.Select(car => car.DriverName)));
        IReadOnlySet<string> rivals = NearestRivals(cars.OrderBy(car => car.Position).Select(car => (car.DriverName, car.IsPlayerCar)).ToArray());
        IsoMapCar[] shown = cars.Select(car =>
        {
            RaceTimingRow? row = timing.GetValueOrDefault(car.DriverName);
            int? number = car.IsPlayerCar ? car.CarNumber ?? 0 : null;
            return new IsoMapCar(car.DriverName, car.Position, number, laps[car.DriverName], row?.TeamColour ?? 1, row?.Tyre,
                TagText(codes[car.DriverName], car.Position, number), Named: car.Position == 1, Rival: rivals.Contains(car.DriverName));
        }).ToArray();
        string? followed = camera == RaceCamera.Follow ? Followed(view)?.DriverName : null;
        return new IsoMapView(
            view.CircuitCode,
            shown,
            shown.FirstOrDefault(car => car.DriverName == followed),
            view.Flag == RaceFlagState.SafetyCar ? shown.FirstOrDefault(car => car.Position == 1) : null);
    }

    private (IsoTrack Track, IsoWorld World) WorldFor(TrackShape shape, IsoDetail detail)
    {
        if (!_worlds.TryGetValue((shape.Code, detail), out (IsoTrack Track, IsoWorld World) built))
        {
            IsoTrack track = detail == IsoDetail.Close
                ? IsoTrack.WithLap(shape, shape.LengthMetres * CloseScale, 13)
                : IsoTrack.Whole(shape, CircuitSpan, detail == IsoDetail.Model ? 6 : 8);
            built = (track, new IsoWorld(track, detail));
            _worlds[(shape.Code, detail)] = built;
        }

        return built;
    }

    private IsoScene Scene(int width, int height) =>
        _frame is IsoScene frame && frame.Width == width && frame.Height == height ? frame : _frame = new IsoScene(width, height);

    private IsoScene StillCircuit(string code, IsoDetail detail, IsoTrack track, IsoWorld world, int width, int height, Rgb background)
    {
        if (_still is null || _stillKey != (code, detail, width, height))
        {
            _stillKey = (code, detail, width, height);
            _still = new IsoScene(width, height);
            double metres = (track.Width + track.Height + 34) * Math.Sqrt(0.5);
            _still.Zoom = Math.Min(width / metres, height / (metres / 2 + 14));
            _still.LookAt(track.Width / 2 + 3, track.Height / 2 + 3);
            _still.Clear(background);
            world.Draw(_still);
        }

        return _still;
    }

    // ---- Cars ------------------------------------------------------------------

    private sealed record PlacedCar(IsoMapCar View, double At, double X, double Y, double Heading, double Bend, Rgb Body, Rgb Trim, Rgb Tyre);

    private static IReadOnlyList<PlacedCar> Place(IsoMapView view, IsoTrack track, double carLength)
    {
        var spots = view.Cars
            .Select(car => (Car: car, At: track.DistanceAfter(car.Laps)))
            .ToArray();
        double room = carLength * 1.35;
        return spots.Select(spot =>
        {
            RoadSpot road = track.At(spot.At);
            // Cars side by side each keep to their own half of the road; whoever
            // comes first by name takes the left, so neither jumps across.
            double push = spots
                .Where(other => other.Car.DriverName != spot.Car.DriverName)
                .Sum(other =>
                {
                    double apart = Math.Abs(IsoTrack.Wrap(other.At - spot.At + 0.5) - 0.5) * track.Length;
                    int side = string.CompareOrdinal(spot.Car.DriverName, other.Car.DriverName) < 0 ? -1 : 1;
                    return side * Math.Max(0, 1 - apart / room);
                });
            double across = Math.Clamp(road.Line * 0.3 + Math.Clamp(push, -1, 1) * 0.26, -0.36, 0.36) * track.RoadWidth;
            (double x, double y) = road.Beside(across);
            int team = Math.Abs(spot.Car.TeamColour) % Theme.TeamColours.Count;
            Rgb body = Rgb.Hex(Theme.TeamColours[team]);
            Rgb trim = spot.Car.IsPlayerCar ? spot.Car.CarNumber == 1 ? CarOne : White : TeamTrims[team];
            return new PlacedCar(spot.Car, spot.At, x, y, road.Heading, road.Bend, body, trim, TyreColour(spot.Car.Tyre));
        }).ToArray();
    }

    private static Rgb TyreColour(string? tyre) => Rgb.Hex((tyre ?? string.Empty).Trim().ToUpperInvariant() switch
    {
        ['S', ..] => 0xf14c4c,
        ['H', ..] => 0xe6e6e6,
        ['I', ..] => 0x0dbc79,
        ['W', ..] => 0x3b8eea,
        _ => 0xe8dc00
    });

    // ---- Labels ----------------------------------------------------------------

    private static void NameCorners(LabelBoard labels, TrackShape shape, IsoTrack track, IsoScene scene, double cellWidth, double cellHeight)
    {
        (double middleX, double middleY) = scene.Project(new Point3(track.Width / 2, track.Height / 2, 0));
        foreach (TrackCorner corner in shape.Corners)
        {
            RoadSpot spot = track.At(corner.At);
            (double x, double y) = scene.Project(new Point3(spot.X, spot.Y, 0));
            int column = (int)(x / cellWidth) + (x > middleX ? 4 : -4 - corner.Name.Length);
            int row = (int)(y / cellHeight) + (y > middleY ? 1 : -1);
            labels.TryAdd(column, row, corner.Name, Rgb.Hex(0xd9a441), IsoPicture.Night);
        }
    }

    /// <summary>The whole lap in the corner of the close picture, in real pixels.</summary>
    private static void DrawSmallMap(PixelCanvas canvas, Shot shot, PixelScreen screen, double left, double top, double width, double height)
    {
        canvas.Fill((int)left, (int)top, (int)(left + width), (int)(top + height), screen.Background, 0.88);
        canvas.Frame((int)left, (int)top, (int)(left + width), (int)(top + height), Rgb.Hex(0x966400));
        IsoTrack track = shot.Track;
        double unit = screen.CellWidth / 8;
        // The same tilt as the picture.
        (double X, double Y) Flat(double x, double y) => (x - y, (x + y) / 2);
        var outline = Enumerable.Range(0, track.Count / 4 + 1)
            .Select(index => track.Points[index * 4 % track.Count])
            .Select(point => Flat(point.X, point.Y))
            .ToArray();
        (double minX, double maxX) = (outline.Min(point => point.X), outline.Max(point => point.X));
        (double minY, double maxY) = (outline.Min(point => point.Y), outline.Max(point => point.Y));
        double fit = Math.Min((width - 28 * unit) / (maxX - minX), (height - 24 * unit) / (maxY - minY));
        (double X, double Y) On((double X, double Y) point) => (
            left + width / 2 + (point.X - (minX + maxX) / 2) * fit,
            top + height / 2 + (point.Y - (minY + maxY) / 2) * fit);
        for (int index = 1; index < outline.Length; index++)
        {
            canvas.Stroke(On(outline[index - 1]), On(outline[index]), 1.3 * unit, Rgb.Hex(0x84641d));
        }

        foreach (PlacedCar car in shot.Cars.OrderBy(car => car.View.IsPlayerCar))
        {
            (double x, double y) = On(Flat(car.X, car.Y));
            canvas.Disc(x, y, (car.View.IsPlayerCar ? 4 : 2.2) * unit,
                car.View.IsPlayerCar ? car.View.CarNumber == 1 ? CarOne : White : car.View.Slow ? SlowDot : CarTwo);
        }
    }

    /// <summary>The whole lap in the corner of the close picture, so you know where on it you are.</summary>
    private static void AddSmallMap(LabelBoard labels, TrackShape shape, IReadOnlyList<PlacedCar> cars, int columns)
    {
        const int Width = 18;
        const int Height = 6;
        // The same tilt as the picture, in braille dots.
        double scale = Math.Min((Width * 2 - 3) / (shape.Aspect + 1), (Height * 4 - 3) * 2 / (shape.Aspect + 1));
        (int X, int Y) Dot(double at)
        {
            (double x, double y) = shape.PointAt(at);
            x *= shape.Aspect;
            return ((int)Math.Round(Width + (x - y - (shape.Aspect - 1) / 2) * scale),
                (int)Math.Round(Height * 2 + (x + y - (shape.Aspect + 1) / 2) * scale / 2));
        }

        var bits = new int[Width, Height];
        for (int step = 0; step < shape.Count * 6; step++)
        {
            (int x, int y) = Dot(step / (shape.Count * 6d));
            if (x >= 0 && x < Width * 2 && y >= 0 && y < Height * 4)
            {
                bits[x / 2, y / 4] |= TrackMaps.BrailleBit(x % 2, y % 4);
            }
        }

        int left = columns - Width - 1;
        for (int row = 0; row < Height; row++)
        {
            string text = string.Concat(Enumerable.Range(0, Width).Select(column => bits[column, row] == 0 ? ' ' : (char)(0x2800 + bits[column, row])));
            labels.Force(left, row, text, Rgb.Hex(0xb08428), IsoPicture.Night);
        }

        foreach (PlacedCar car in cars.OrderBy(car => car.View.IsPlayerCar))
        {
            (int x, int y) = Dot(car.At);
            labels.Force(left + Math.Clamp(x / 2, 0, Width - 1), Math.Clamp(y / 4, 0, Height - 1),
                car.View.IsPlayerCar ? $"{car.View.CarNumber}" : "•",
                car.View.IsPlayerCar ? car.View.CarNumber == 1 ? CarOne : White : car.View.Slow ? SlowDot : CarTwo, IsoPicture.Night);
        }
    }

    /// <summary>Labels that never cover each other: a tag that has no room moves up, and a corner name gives way.</summary>
    private sealed class LabelBoard(int columns, int rows)
    {
        private readonly List<(int Column, int Row, int Width, int Height)> _blocked = new();

        public int Columns => columns;

        public int Rows => rows;

        public List<IsoLabel> Labels { get; } = new();

        public void Force(int column, int row, string text, Rgb ink, Rgb paper) => Labels.Add(new IsoLabel(column, row, text, ink, paper));

        /// <summary>Cells no label may use.</summary>
        public void Block(int column, int row, int width, int height) => _blocked.Add((column, row, width, height));

        public IsoLabel? TryAdd(int column, int row, string text, Rgb ink, Rgb paper, bool bold = false)
        {
            if (column < 0 || column + text.Length > columns || row < 0 || row >= rows ||
                Labels.Any(label => label.Row == row && column <= label.Column + label.Text.Length && label.Column <= column + text.Length) ||
                _blocked.Any(area => row >= area.Row && row < area.Row + area.Height &&
                    column < area.Column + area.Width && area.Column < column + text.Length))
            {
                return null;
            }

            var added = new IsoLabel(column, row, text, ink, paper, bold);
            Labels.Add(added);
            return added;
        }

        public IsoLabel? Above(int column, int row, int lift, string text, Rgb ink, Rgb paper)
        {
            int left = Math.Clamp(column - text.Length / 2, 0, Math.Max(0, columns - text.Length));
            return new[] { lift, lift + 1, lift + 2, -2, -3 }
                .Select(up => TryAdd(left, row - up, text, ink, paper, bold: true))
                .FirstOrDefault(label => label is not null);
        }
    }
}
