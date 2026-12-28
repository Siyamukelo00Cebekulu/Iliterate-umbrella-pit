using PaddockMaster.Cli.RaceDisplay.Iso;

namespace PaddockMaster.Cli.RaceDisplay.Pixels;

/// <summary>Flat drawing on top of a finished picture, with smooth edges: the small map and the lines under the name tags.</summary>
public sealed class PixelCanvas(Rgb[] pixels, int width, int height)
{
    /// <summary>A scene enlarged a whole number of times; the last pixels fill any remainder.</summary>
    public static Rgb[] Enlarge(IsoScene scene, int scale, int width, int height)
    {
        var large = new Rgb[width * height];
        for (int row = 0; row < height; row++)
        {
            ReadOnlySpan<Rgb> source = scene.Pixels.AsSpan(Math.Min(scene.Height - 1, row / scale) * scene.Width, scene.Width);
            Span<Rgb> target = large.AsSpan(row * width, width);
            for (int column = 0; column < width; column++)
            {
                target[column] = source[Math.Min(scene.Width - 1, column / scale)];
            }
        }

        return large;
    }

    public void Fill(int left, int top, int right, int bottom, Rgb colour, double strength = 1)
    {
        for (int row = Math.Max(0, top); row < Math.Min(height, bottom); row++)
        {
            for (int column = Math.Max(0, left); column < Math.Min(width, right); column++)
            {
                Blend(row * width + column, colour, strength);
            }
        }
    }

    public void Frame(int left, int top, int right, int bottom, Rgb colour)
    {
        Fill(left, top, right, top + 1, colour);
        Fill(left, bottom - 1, right, bottom, colour);
        Fill(left, top + 1, left + 1, bottom - 1, colour);
        Fill(right - 1, top + 1, right, bottom - 1, colour);
    }

    public void Disc(double x, double y, double radius, Rgb colour) => Stroke((x, y), (x, y), radius, colour);

    /// <summary>A line with round ends.</summary>
    public void Stroke((double X, double Y) from, (double X, double Y) to, double radius, Rgb colour)
    {
        (double dx, double dy) = (to.X - from.X, to.Y - from.Y);
        double length = dx * dx + dy * dy;
        for (int row = Math.Max(0, (int)(Math.Min(from.Y, to.Y) - radius - 1)); row <= Math.Min(height - 1, Math.Max(from.Y, to.Y) + radius + 1); row++)
        {
            for (int column = Math.Max(0, (int)(Math.Min(from.X, to.X) - radius - 1)); column <= Math.Min(width - 1, Math.Max(from.X, to.X) + radius + 1); column++)
            {
                (double x, double y) = (column + 0.5 - from.X, row + 0.5 - from.Y);
                double along = length == 0 ? 0 : Math.Clamp((x * dx + y * dy) / length, 0, 1);
                double distance = Math.Sqrt(Math.Pow(x - along * dx, 2) + Math.Pow(y - along * dy, 2));
                // Few steps, so smooth edges add few colours.
                Blend(row * width + column, colour, Math.Round(Math.Clamp(radius + 0.5 - distance, 0, 1) * 4) / 4);
            }
        }
    }

    private void Blend(int index, Rgb colour, double strength)
    {
        Rgb under = pixels[index];
        byte Mix(byte a, byte b) => (byte)Math.Round(a + (b - a) * strength);
        pixels[index] = new Rgb(Mix(under.R, colour.R), Mix(under.G, colour.G), Mix(under.B, colour.B));
    }
}
