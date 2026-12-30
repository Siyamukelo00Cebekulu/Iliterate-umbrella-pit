using PaddockMaster.Cli.RaceDisplay;

namespace PaddockMaster.Cli.Screens;

/// <summary>
/// The sponsor's logo and the car with the sponsor's name on its side and
/// rear wing (design board 56). Both shrink to the room there is.
/// </summary>
public static partial class SponsorPicture
{
    private const int PeaksWide = 54;
    private const int PeaksHigh = 10;
    private const int CarWide = 92;
    private const int CarHigh = 12;

    /// <summary>The logo in the middle of <paramref name="rows"/> lines of markup, <paramref name="width"/> wide.</summary>
    public static IReadOnlyList<string> Logo(int width, int rows, Theme theme)
    {
        var canvas = new DotCanvas(theme, width, rows);
        Draw(canvas, Peaks, PeaksWide, PeaksHigh, width, rows);
        return canvas.Lines();
    }

    /// <summary>The car, with <paramref name="sponsor"/> on its side and the first word of it on the rear wing.</summary>
    public static IReadOnlyList<string> SponsoredCar(string sponsor, int width, int rows, Theme theme)
    {
        var canvas = new DotCanvas(theme, width, rows);
        (double scale, int left, int top) = Draw(canvas, Car, CarWide, CarHigh, width, rows);
        string name = sponsor.ToUpperInvariant();
        // Each name sits around the middle of its panel, as on the board.
        void Plate(string text, double column, double row, double room)
        {
            string plate = TextBlocks.Fit(theme, text, (int)(room * scale) - 2);
            if (plate.Length > 0)
            {
                canvas.Word(
                    left + (int)Math.Round(column * scale) - (plate.Length + 2) / 2,
                    top + (int)(row * scale),
                    theme.Podium(1, $" {plate} "));
            }
        }

        Plate(name.Split(' ')[0], 84, 3.5, 10);
        Plate(name, 53, 7.5, 30);
        return canvas.Lines();
    }

    private static (double Scale, int Left, int Top) Draw(DotCanvas canvas, string[] picture, int wide, int high, int width, int rows)
    {
        double scale = Math.Min(1, Math.Min(width / (double)wide, rows / (double)high));
        int columns = Math.Min(width, (int)Math.Ceiling(wide * scale));
        int lines = Math.Min(rows, (int)Math.Ceiling(high * scale));
        (int left, int top) = ((width - columns) / 2, (rows - lines) / 2);
        (int[,] bits, char[,] colours) = BraillePicture.Scale(picture, columns, lines, scale, "bad".IndexOf);
        for (int x = 0; x < columns * 2; x++)
        {
            for (int y = 0; y < lines * 4; y++)
            {
                if ((bits[x / 2, y / 4] & TrackMaps.BrailleBit(x % 2, y % 4)) != 0)
                {
                    (DotInk ink, char mark) = colours[x / 2, y / 4] switch
                    {
                        'b' => (DotInk.Header, '#'),
                        'a' => (DotInk.Lit, '+'),
                        _ => (DotInk.Shadow, '.')
                    };
                    canvas.Dot(left * 2 + x, top * 4 + y, ink, mark);
                }
            }
        }

        return (scale, left, top);
    }
}
