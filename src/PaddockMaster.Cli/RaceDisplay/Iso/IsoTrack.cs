using PaddockMaster.Cli.Screens;

namespace PaddockMaster.Cli.RaceDisplay.Iso;

/// <summary>A place on the road: where it is, which way it points and which way it bends.</summary>
/// <param name="Line">Where the racing line runs across the road, -1 to 1.</param>
/// <param name="Bend">Turning, in radians a lap: positive to the right.</param>
public readonly record struct RoadSpot(double X, double Y, double Heading, double Line, double Bend)
{
    /// <summary>The spot <paramref name="across"/> metres to the side (positive is the infield of a clockwise lap).</summary>
    public (double X, double Y) Beside(double across) => (X - Math.Sin(Heading) * across, Y + Math.Cos(Heading) * across);
}

/// <summary>
/// A circuit's stored outline (<see cref="TrackShape"/>) as a smooth road in
/// metres, with the speed a car carries through each part of the lap, so cars
/// slow down for corners instead of running at one speed.
/// </summary>
public sealed class IsoTrack
{
    private const int PointsPerSample = 12;
    private const double TopSpeed = 94;
    private const double Acceleration = 11;
    private const double Braking = 34;
    private readonly double[] _bend;
    private readonly double[] _line;
    private readonly double[] _time;

    private IsoTrack(TrackShape shape, double height, double roadWidth)
    {
        Height = height;
        Width = shape.Aspect * height;
        RoadWidth = roadWidth;
        List<(double X, double Y)> curve = Smooth(shape, Width, Height);
        var distance = new double[curve.Count + 1];
        for (int index = 0; index < curve.Count; index++)
        {
            distance[index + 1] = distance[index] + Gap(curve[index], curve[(index + 1) % curve.Count]);
        }

        Length = distance[^1];
        Count = (int)Math.Round(Length);
        double step = Length / Count;
        Points = new (double, double)[Count];
        for (int index = 0, at = 0; index < Count; index++)
        {
            while (distance[at + 1] < index * step)
            {
                at++;
            }

            double t = (index * step - distance[at]) / (distance[at + 1] - distance[at]);
            Points[index] = Mix(curve[at], curve[(at + 1) % curve.Count], t);
        }

        Directions = new (double, double)[Count];
        for (int index = 0; index < Count; index++)
        {
            (double X, double Y) a = Points[(index + Count - 1) % Count];
            (double X, double Y) b = Points[(index + 1) % Count];
            double length = Gap(a, b);
            Directions[index] = ((b.X - a.X) / length, (b.Y - a.Y) / length);
        }

        _bend = Bends();
        _line = RacingLine();
        _time = LapTimes(shape.LengthMetres / Count);
    }

    public double Width { get; }

    public double Height { get; }

    public double RoadWidth { get; }

    public double Length { get; }

    /// <summary>Points round the lap, about a metre apart.</summary>
    public int Count { get; }

    public (double X, double Y)[] Points { get; }

    public (double X, double Y)[] Directions { get; }

    /// <summary>The circuit sized so any outline fills the same diamond.</summary>
    public static IsoTrack Whole(TrackShape shape, double span, double roadWidth) =>
        new(shape, span / (1 + shape.Aspect), roadWidth);

    /// <summary>The circuit with a lap of <paramref name="length"/> metres.</summary>
    public static IsoTrack WithLap(TrackShape shape, double length, double roadWidth) =>
        new(shape, length / new IsoTrack(shape, 200, roadWidth).Length * 200, roadWidth);

    public double BendAt(int index) => _bend[index % Count];

    public double LineAt(int index) => _line[index % Count];

    /// <summary>The road at a fraction of the lap's distance (any value; it wraps).</summary>
    public RoadSpot At(double fraction)
    {
        double position = Wrap(fraction) * Count;
        int index = (int)position % Count;
        int next = (index + 1) % Count;
        double t = position - Math.Floor(position);
        (double x, double y) = Mix(Points[index], Points[next], t);
        (double dx, double dy) = Mix(Directions[index], Directions[next], t);
        return new RoadSpot(x, y, Math.Atan2(dy, dx), _line[index] + (_line[next] - _line[index]) * t, _bend[index]);
    }

    /// <summary>How far round the lap a car is after a share of the lap's time.</summary>
    public double DistanceAfter(double share)
    {
        double time = Wrap(share) * _time[Count];
        int index = Array.BinarySearch(_time, time);
        index = Math.Clamp(index < 0 ? ~index - 1 : index, 0, Count - 1);
        return (index + (time - _time[index]) / (_time[index + 1] - _time[index])) / Count;
    }

    /// <summary>Metres from a point to the middle of the road.</summary>
    public double DistanceTo(double x, double y)
    {
        double nearest = double.MaxValue;
        for (int index = 0; index < Count; index += 3)
        {
            (double dx, double dy) = (Points[index].X - x, Points[index].Y - y);
            nearest = Math.Min(nearest, dx * dx + dy * dy);
        }

        return Math.Sqrt(nearest);
    }

    public static double Wrap(double value) => value - Math.Floor(value);

    /// <summary>A Catmull-Rom curve through the stored points.</summary>
    private static List<(double X, double Y)> Smooth(TrackShape shape, double width, double height)
    {
        (double X, double Y) Corner(int index)
        {
            int at = (index + shape.Count) % shape.Count;
            return (shape.Coordinates[at * 2] * width, shape.Coordinates[at * 2 + 1] * height);
        }

        static double Curve(double a, double b, double c, double d, double t) => 0.5 *
            (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t * t + (3 * b - a - 3 * c + d) * t * t * t);

        var curve = new List<(double, double)>(shape.Count * PointsPerSample);
        for (int index = 0; index < shape.Count; index++)
        {
            ((double X, double Y) a, (double X, double Y) b) = (Corner(index - 1), Corner(index));
            ((double X, double Y) c, (double X, double Y) d) = (Corner(index + 1), Corner(index + 2));
            for (int part = 0; part < PointsPerSample; part++)
            {
                double t = part / (double)PointsPerSample;
                curve.Add((Curve(a.X, b.X, c.X, d.X, t), Curve(a.Y, b.Y, c.Y, d.Y, t)));
            }
        }

        return curve;
    }

    private double[] Bends()
    {
        int reach = Math.Max(2, (int)Math.Round(Count / 260d));
        return Enumerable.Range(0, Count).Select(index =>
        {
            (double X, double Y) a = Directions[(index + Count - reach) % Count];
            (double X, double Y) b = Directions[(index + reach) % Count];
            return Math.Asin(Math.Clamp(a.X * b.Y - a.Y * b.X, -1, 1)) / (2d * reach / Count);
        }).ToArray();
    }

    /// <summary>Cars drift towards the inside of a corner and back.</summary>
    private double[] RacingLine()
    {
        int window = Math.Max(1, (int)Math.Round(Count / 120d));
        return Enumerable.Range(0, Count)
            .Select(index => Enumerable.Range(-window, 2 * window + 1)
                .Average(offset => Math.Clamp(_bend[(index + offset + Count) % Count] / 14, -1, 1)))
            .ToArray();
    }

    /// <summary>Time to each point: slow in the bends, braking before them and accelerating out.</summary>
    private double[] LapTimes(double metres)
    {
        double[] speed = _bend.Select(bend => Math.Min(TopSpeed, 26 + 470 / (Math.Abs(bend) + 0.001))).ToArray();
        for (int lap = 0; lap < 2; lap++)
        {
            for (int index = 0; index < Count; index++)
            {
                int next = (index + 1) % Count;
                speed[next] = Math.Min(speed[next], Math.Sqrt(speed[index] * speed[index] + 2 * Acceleration * metres));
            }

            for (int index = Count; index > 0; index--)
            {
                double after = speed[index % Count];
                speed[index - 1] = Math.Min(speed[index - 1], Math.Sqrt(after * after + 2 * Braking * metres));
            }
        }

        var time = new double[Count + 1];
        for (int index = 0; index < Count; index++)
        {
            time[index + 1] = time[index] + 1 / speed[index];
        }

        return time;
    }

    private static double Gap((double X, double Y) a, (double X, double Y) b) =>
        Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Y - a.Y) * (b.Y - a.Y));

    private static (double X, double Y) Mix((double X, double Y) a, (double X, double Y) b, double t) =>
        (a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t);
}
