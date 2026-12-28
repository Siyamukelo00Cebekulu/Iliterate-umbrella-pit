namespace PaddockMaster.Cli.RaceDisplay.Iso;

/// <summary>A point in the world: x east, y south, z up, in car metres.</summary>
public readonly record struct Point3(double X, double Y, double Z);

/// <summary>A colour, and the same colour in more or less light.</summary>
public readonly record struct Rgb(byte R, byte G, byte B)
{
    public static Rgb Hex(int value) => new((byte)(value >> 16), (byte)(value >> 8), (byte)value);

    public Rgb Lit(double light) => new(Scale(R, light), Scale(G, light), Scale(B, light));

    private static byte Scale(byte value, double light) => (byte)Math.Clamp((int)(value * light), 0, 255);
}

/// <summary>
/// A small software renderer for the isometric race view: flat-shaded solids,
/// depth-tested, seen from a corner at a fixed 2:1 tilt. Colours go into a
/// pixel buffer that <see cref="IsoPicture"/> turns into half blocks.
/// </summary>
public sealed class IsoScene
{
    private const double Diagonal = 0.70710678118654757;
    private const double Upright = 0.8660254037844386;
    private static readonly Point3 Light = new(-0.40, 0.42, 0.81);
    private readonly double[] _depth;
    private double _originX;
    private double _originY;

    public IsoScene(int width, int height)
    {
        Width = width;
        Height = height;
        Pixels = new Rgb[width * height];
        _depth = new double[width * height];
    }

    public int Width { get; }

    public int Height { get; }

    /// <summary>Pixels to a metre.</summary>
    public double Zoom { get; set; } = 1;

    public Rgb[] Pixels { get; }

    public void Clear(Rgb colour)
    {
        Array.Fill(Pixels, colour);
        Array.Fill(_depth, double.NegativeInfinity);
    }

    /// <summary>Starts from a finished picture of the same size, depths included.</summary>
    public void CopyFrom(IsoScene other)
    {
        other.Pixels.CopyTo(Pixels, 0);
        other._depth.CopyTo(_depth, 0);
        (Zoom, _originX, _originY) = (other.Zoom, other._originX, other._originY);
    }

    /// <summary>Puts a point of the world in the middle of the picture.</summary>
    public void LookAt(double x, double y)
    {
        (_originX, _originY) = (0, 0);
        (double across, double down) = Project(new Point3(x, y, 0));
        (_originX, _originY) = (Math.Round(Width / 2d - across), Math.Round(Height / 2d - down));
    }

    /// <summary>The whole illusion: where a point of the world lands in the picture.</summary>
    public (double X, double Y) Project(Point3 point) => (
        (point.X - point.Y) * Diagonal * Zoom + _originX,
        ((point.X + point.Y) * Diagonal * 0.5 - point.Z * Upright) * Zoom + _originY);

    private static double DepthOf(Point3 point) => (point.X + point.Y) * Diagonal * Upright + point.Z * 0.5;

    /// <summary>Whether anything within <paramref name="reach"/> metres of a point can show.</summary>
    public bool Sees(double x, double y, double reach)
    {
        (double across, double down) = Project(new Point3(x, y, 0));
        double margin = reach * Zoom;
        return across > -margin && across < Width + margin && down > -margin && down < Height + margin;
    }

    /// <summary>Colours the flat ground, asking for the colour of each metre that shows; null leaves the background.</summary>
    public void Ground(Func<double, double, Rgb?> colourAt)
    {
        double metres = 1 / (Diagonal * Zoom);
        for (int row = 0; row < Height; row++)
        {
            double sum = (row + 0.5 - _originY) * 2 * metres;
            for (int column = 0; column < Width; column++)
            {
                double difference = (column + 0.5 - _originX) * metres;
                (double x, double y) = ((sum + difference) / 2, (sum - difference) / 2);
                if (colourAt(x, y) is Rgb colour)
                {
                    Pixels[row * Width + column] = colour;
                    _depth[row * Width + column] = (x + y) * Diagonal * Upright;
                }
            }
        }
    }

    /// <summary>A flat quad in one colour. <paramref name="bias"/> lifts paint off the road it lies on.</summary>
    public void Quad(Point3 a, Point3 b, Point3 c, Point3 d, Rgb colour, double bias = 0)
    {
        Triangle(a, b, c, colour, bias);
        Triangle(a, c, d, colour, bias);
    }

    /// <summary>A quad lit by the sun in a few steps of brightness, so it reads as pixel art.</summary>
    public void Face(Point3 a, Point3 b, Point3 c, Point3 d, Rgb colour)
    {
        (double ux, double uy, double uz) = (c.X - a.X, c.Y - a.Y, c.Z - a.Z);
        (double vx, double vy, double vz) = (d.X - b.X, d.Y - b.Y, d.Z - b.Z);
        (double nx, double ny, double nz) = (uy * vz - uz * vy, uz * vx - ux * vz, ux * vy - uy * vx);
        double length = Math.Sqrt(nx * nx + ny * ny + nz * nz);
        if (length < 1e-12)
        {
            return;
        }

        // Every face is lit on the side that is seen.
        double side = (nx + ny) * Diagonal * Upright + nz * 0.5 < 0 ? -length : length;
        double light = Math.Max(0, (nx * Light.X + ny * Light.Y + nz * Light.Z) / side);
        Quad(a, b, c, d, colour.Lit(0.42 + Math.Round(light * 6) / 6 * 0.68));
    }

    /// <summary>
    /// A six-sided solid between two upright ends. <paramref name="place"/>
    /// turns its own x (forward), y (left) and z (up) into the world's.
    /// </summary>
    public void Solid(Func<double, double, double, Point3> place, double from, double to, SolidEnd back, SolidEnd front, Rgb colour)
    {
        Point3 a = place(from, back.Right, back.Bottom);
        Point3 b = place(from, back.Left, back.Bottom);
        Point3 c = place(from, back.Left, back.Top);
        Point3 d = place(from, back.Right, back.Top);
        Point3 e = place(to, front.Right, front.Bottom);
        Point3 f = place(to, front.Left, front.Bottom);
        Point3 g = place(to, front.Left, front.Top);
        Point3 h = place(to, front.Right, front.Top);
        Face(a, b, c, d, colour);
        Face(e, f, g, h, colour);
        Face(d, c, g, h, colour);
        Face(a, d, h, e, colour);
        Face(b, c, g, f, colour);
    }

    private void Triangle(Point3 a, Point3 b, Point3 c, Rgb colour, double bias)
    {
        (double ax, double ay) = Project(a);
        (double bx, double by) = Project(b);
        (double cx, double cy) = Project(c);
        int left = Math.Max(0, (int)Math.Ceiling(Math.Min(ax, Math.Min(bx, cx)) - 0.5));
        int right = Math.Min(Width - 1, (int)Math.Floor(Math.Max(ax, Math.Max(bx, cx)) - 0.5));
        int top = Math.Max(0, (int)Math.Ceiling(Math.Min(ay, Math.Min(by, cy)) - 0.5));
        int bottom = Math.Min(Height - 1, (int)Math.Floor(Math.Max(ay, Math.Max(by, cy)) - 0.5));
        double area = (bx - ax) * (cy - ay) - (cx - ax) * (by - ay);
        if (left > right || top > bottom || Math.Abs(area) < 1e-9)
        {
            return;
        }

        (double depthA, double depthB, double depthC) = (DepthOf(a) + bias, DepthOf(b) + bias, DepthOf(c) + bias);
        for (int row = top; row <= bottom; row++)
        {
            double y = row + 0.5;
            for (int column = left; column <= right; column++)
            {
                double x = column + 0.5;
                double v = ((x - ax) * (cy - ay) - (cx - ax) * (y - ay)) / area;
                double w = ((bx - ax) * (y - ay) - (x - ax) * (by - ay)) / area;
                double u = 1 - v - w;
                if (u < -1e-6 || v < -1e-6 || w < -1e-6)
                {
                    continue;
                }

                double depth = u * depthA + v * depthB + w * depthC;
                int index = row * Width + column;
                if (depth >= _depth[index])
                {
                    _depth[index] = depth;
                    Pixels[index] = colour;
                }
            }
        }
    }
}

/// <summary>One end of a solid: its sides and its height.</summary>
public readonly record struct SolidEnd(double Right, double Left, double Bottom, double Top);
