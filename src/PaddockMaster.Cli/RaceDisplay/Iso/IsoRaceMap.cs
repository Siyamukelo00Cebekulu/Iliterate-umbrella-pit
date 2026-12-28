using System.Globalization;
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
/// The race seen from a corner, after the "isometric race view" boards: the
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

    private const int Smoothing = 3;
    private const double CircuitSpan = 279;
    private const double CloseScale = 0.2;

    /// <summary>Cars are drawn a little large, or they would be lost on the road.</summary>
    private const double CloseSize = 1.3;
    private static readonly Rgb CarOne = Rgb.Hex(0x0dbc79);
    private static readonly Rgb CarTwo = Rgb.Hex(0xffb000);
    private static readonly Rgb Rival = Rgb.Hex(0xb8b8b8);
    private static readonly Rgb Dark = Rgb.Hex(0x191a1b);
    private static readonly Rgb White = Rgb.Hex(0xffffff);

    private readonly CarMotion _motion = new();
    private readonly Dictionary<(string Code, bool Close), (IsoTrack Track, IsoWorld World)> _worlds = new();
    private (string Code, int Columns, int Rows) _stillKey;
    private IsoScene? _still;
    private IsoScene? _frame;

    /// <summary>The camera that will be used: following a car needs a car, and a race slow enough to watch.</summary>
    public static RaceCamera CameraFor(RaceView view, int speedMultiplier) =>
        view.Camera == RaceCamera.Follow && speedMultiplier <= FollowTopSpeed && Followed(view) is not null
            ? RaceCamera.Follow
            : RaceCamera.Circuit;

    public static bool Fits(RaceCamera camera, int columns, int rows) => camera == RaceCamera.Follow
        ? columns >= FollowColumns && rows >= FollowRows
        : columns >= CircuitColumns && rows >= CircuitRows;

    public IRenderable Build(RaceView view, RaceCamera camera, int columns, int rows, IRenderable fallback)
    {
        bool close = camera == RaceCamera.Follow;
        TrackShape shape = TrackMaps.For(view.CircuitCode);
        (IsoTrack track, IsoWorld world) = WorldFor(shape, close);
        IReadOnlyList<PlacedCar> cars = Place(view, track, close);
        IsoScene scene = Scene(columns * Smoothing, rows * 2 * Smoothing);
        if (close)
        {
            PlacedCar mine = cars.First(car => car.View.DriverName == Followed(view)!.DriverName);
            scene.Zoom = Math.Clamp(columns / 46d, 1.5, 4) * Smoothing;
            // Look a little up the road, where the race is coming from the player's point of view.
            scene.LookAt(mine.X + Math.Cos(mine.Heading) * 3, mine.Y + Math.Sin(mine.Heading) * 3);
            scene.Clear(IsoPicture.Night);
            world.Draw(scene);
        }
        else
        {
            scene.CopyFrom(StillCircuit(shape.Code, track, world, scene.Width, scene.Height));
        }

        foreach (PlacedCar car in cars.Where(car => scene.Sees(car.X, car.Y, 12)))
        {
            if (close)
            {
                IsoCar.Draw(scene, car.X, car.Y, car.Heading, car.Body, car.Trim, car.Tyre, CloseSize, Math.Clamp(car.Bend / 60, -0.35, 0.35));
            }
            else
            {
                IsoCar.DrawFar(scene, car.X, car.Y, car.Heading, car.Body);
            }
        }

        var labels = new LabelBoard(columns, rows);
        if (close && columns >= 60 && rows >= 16)
        {
            // First, so the names of cars behind it find room elsewhere.
            AddSmallMap(labels, shape, cars, columns);
        }

        foreach (PlacedCar car in cars.Where(car => close || car.View.IsPlayerCar || car.View.Position == 1)
            .OrderByDescending(car => car.View.IsPlayerCar).ThenBy(car => car.View.Position))
        {
            (double x, double y) = scene.Project(new Point3(car.X, car.Y, 0));
            (int column, int row) = ((int)(x / Smoothing), (int)(y / Smoothing / 2));
            if (column >= 0 && column < columns && row >= 0 && row < rows)
            {
                Rgb paper = car.View.IsPlayerCar ? car.View.CarNumber == 1 ? CarOne : CarTwo : Rival;
                labels.Above(column, row, close ? 3 : 2, Tag(car.View), Dark, paper);
            }
        }

        if (!close)
        {
            if (view.Flag == RaceFlagState.SafetyCar && cars.FirstOrDefault(car => car.View.Position == 1) is PlacedCar leader)
            {
                RoadSpot ahead = track.At(leader.At + 0.02);
                (double x, double y) = scene.Project(new Point3(ahead.X, ahead.Y, 0));
                IsoCar.DrawFar(scene, ahead.X, ahead.Y, ahead.Heading, White);
                labels.Above((int)(x / Smoothing), (int)(y / Smoothing / 2), 2, " SC ", White, Rgb.Hex(0xc4342e));
            }

            NameCorners(labels, shape, track, scene);
        }

        return new IsoPicture(columns, rows, IsoPicture.Shrink(scene, Smoothing), labels.Labels, fallback);
    }

    /// <summary>The car the camera is beside: the selected one, or your other car once it has retired.</summary>
    public static MapCarView? Followed(RaceView view)
    {
        MapCarView[] own = (view.MapCars ?? Array.Empty<MapCarView>()).Where(car => car.IsPlayerCar).ToArray();
        return own.FirstOrDefault(car => car.CarNumber == view.SelectedCar) ?? own.FirstOrDefault();
    }

    private static string Tag(MapCarView car)
    {
        string[] names = car.DriverName.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        string name = names.Length == 0 ? "?" : names[^1].ToUpperInvariant();
        string place = string.Create(CultureInfo.InvariantCulture, $"P{car.Position}");
        return car.IsPlayerCar ? $" {car.CarNumber} {name} {place} " : $" {place} {name} ";
    }

    private (IsoTrack Track, IsoWorld World) WorldFor(TrackShape shape, bool close)
    {
        if (!_worlds.TryGetValue((shape.Code, close), out (IsoTrack Track, IsoWorld World) built))
        {
            IsoTrack track = close
                ? IsoTrack.WithLap(shape, shape.LengthMetres * CloseScale, 11)
                : IsoTrack.Whole(shape, CircuitSpan, 8);
            built = (track, new IsoWorld(track, close));
            _worlds[(shape.Code, close)] = built;
        }

        return built;
    }

    private IsoScene Scene(int width, int height) =>
        _frame is IsoScene frame && frame.Width == width && frame.Height == height ? frame : _frame = new IsoScene(width, height);

    private IsoScene StillCircuit(string code, IsoTrack track, IsoWorld world, int width, int height)
    {
        if (_still is null || _stillKey != (code, width, height))
        {
            _stillKey = (code, width, height);
            _still = new IsoScene(width, height);
            double metres = (track.Width + track.Height + 34) * Math.Sqrt(0.5);
            _still.Zoom = Math.Min(width / metres, height / (metres / 2 + 14));
            _still.LookAt(track.Width / 2 + 3, track.Height / 2 + 3);
            _still.Clear(IsoPicture.Night);
            world.Draw(_still);
        }

        return _still;
    }

    // ---- Cars ------------------------------------------------------------------

    private sealed record PlacedCar(MapCarView View, double At, double X, double Y, double Heading, double Bend, Rgb Body, Rgb Trim, Rgb Tyre);

    private IReadOnlyList<PlacedCar> Place(RaceView view, IsoTrack track, bool close)
    {
        IReadOnlyList<MapCarView> cars = view.MapCars ?? Array.Empty<MapCarView>();
        double moving = view.Phase == RaceSessionPhase.Finished ? 0 : view.SectorFraction;
        IReadOnlyDictionary<string, double> laps = _motion.Update(cars, moving, 1d / RaceSimulation.SectorsPerLap);
        Dictionary<string, RaceTimingRow> timing = (view.TimingRows ?? Array.Empty<RaceTimingRow>())
            .GroupBy(row => row.DriverName, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
        var spots = cars
            .Select(car => (Car: car, At: track.DistanceAfter(laps[car.DriverName])))
            .ToArray();
        double room = (close ? IsoCar.Length * CloseSize : IsoCar.FarLength) * 1.35;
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
            RaceTimingRow? row = timing.GetValueOrDefault(spot.Car.DriverName);
            Rgb body = Rgb.Hex(Theme.TeamColours[Math.Abs(row?.TeamColour ?? 1) % Theme.TeamColours.Count]);
            Rgb trim = spot.Car.IsPlayerCar ? spot.Car.CarNumber == 1 ? CarOne : White : Rgb.Hex(0xe8e8e8);
            return new PlacedCar(spot.Car, spot.At, x, y, road.Heading, road.Bend, body, trim, TyreColour(row?.Tyre));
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

    private static void NameCorners(LabelBoard labels, TrackShape shape, IsoTrack track, IsoScene scene)
    {
        (double middleX, double middleY) = scene.Project(new Point3(track.Width / 2, track.Height / 2, 0));
        foreach (TrackCorner corner in shape.Corners)
        {
            RoadSpot spot = track.At(corner.At);
            (double x, double y) = scene.Project(new Point3(spot.X, spot.Y, 0));
            int column = (int)(x / Smoothing) + (x > middleX ? 4 : -4 - corner.Name.Length);
            int row = (int)(y / Smoothing / 2) + (y > middleY ? 1 : -1);
            labels.TryAdd(column, row, corner.Name, Rgb.Hex(0xd9a441), IsoPicture.Night);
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
                car.View.IsPlayerCar ? car.View.CarNumber == 1 ? CarOne : White : CarTwo, IsoPicture.Night);
        }
    }

    /// <summary>Labels that never cover each other: a tag that has no room moves up, and a corner name gives way.</summary>
    private sealed class LabelBoard(int columns, int rows)
    {
        public List<IsoLabel> Labels { get; } = new();

        public void Force(int column, int row, string text, Rgb ink, Rgb paper) => Labels.Add(new IsoLabel(column, row, text, ink, paper));

        public bool TryAdd(int column, int row, string text, Rgb ink, Rgb paper, bool bold = false)
        {
            if (column < 0 || column + text.Length > columns || row < 0 || row >= rows ||
                Labels.Any(label => label.Row == row && column <= label.Column + label.Text.Length && label.Column <= column + text.Length))
            {
                return false;
            }

            Labels.Add(new IsoLabel(column, row, text, ink, paper, bold));
            return true;
        }

        public void Above(int column, int row, int lift, string text, Rgb ink, Rgb paper)
        {
            int left = Math.Clamp(column - text.Length / 2, 0, Math.Max(0, columns - text.Length));
            foreach (int up in new[] { lift, lift + 1, lift + 2, -2, -3 })
            {
                if (TryAdd(left, row - up, text, ink, paper, bold: true))
                {
                    return;
                }
            }
        }
    }
}
