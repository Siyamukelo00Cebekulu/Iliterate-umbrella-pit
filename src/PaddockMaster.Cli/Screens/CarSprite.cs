using System.Text;
using System.Text.RegularExpressions;
using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Core;

namespace PaddockMaster.Cli.Screens;

/// <summary>
/// The car as an amber x-ray (design board 04c): the car's outline in dark
/// amber, with one part lit up. Drawn in braille, two dots across and four
/// down per character, so the 160x40 sprite fits a few terminal rows.
/// </summary>
public static partial class CarSprite
{
    public const int Width = 160;
    public const int Height = 40;

    private static readonly Lazy<IReadOnlyDictionary<CarPart, bool[,]>> Masks = new(BuildMasks);

    /// <summary>Character rows needed to draw the car <paramref name="columns"/> wide.</summary>
    public static int RowsFor(int columns) =>
        Math.Max(1, (int)Math.Ceiling(columns * 2d * Height / Width / 4));

    /// <summary>Whether a sprite pixel belongs to <paramref name="part"/>.</summary>
    public static bool IsPart(CarPart part, int x, int y) => Masks.Value[part][x, y];

    /// <summary>Whether a sprite pixel is the car's outline.</summary>
    public static bool IsOutline(int x, int y) => BaseRows[y][x] == 'o';

    /// <summary>Whether a sprite pixel is the rubber of a tyre: a ring round each wheel.</summary>
    public static bool IsTyre(int x, int y) => BaseRows[y][x] != '.' && new[] { 33, 140 }.Any(centre =>
        Math.Sqrt((x - centre) * (x - centre) + (y - 28) * (y - 28)) is > 7.4 and < 11);

    /// <summary>
    /// The car <paramref name="columns"/> wide and at most <paramref name="rows"/>
    /// tall (Spectre markup, one string per row, each exactly
    /// <paramref name="columns"/> visible characters), with
    /// <paramref name="lit"/> lit up.
    /// </summary>
    public static IReadOnlyList<string> XRay(CarPart? lit, int columns, int rows, Theme theme) =>
        XRay(lit is CarPart part ? (x, y) => IsPart(part, x, y) : null, columns, rows, theme);

    /// <summary>The car with every pixel <paramref name="lit"/> picks lit up.</summary>
    public static IReadOnlyList<string> XRay(Func<int, int, bool>? lit, int columns, int rows, Theme theme)
    {
        int dotsWide = columns * 2;
        int dotsHigh = rows * 4;
        double scale = Math.Min(dotsWide / (double)Width, dotsHigh / (double)Height);
        int spriteWide = Math.Max(1, (int)Math.Round(Width * scale));
        int spriteHigh = Math.Max(1, (int)Math.Round(Height * scale));
        int left = (dotsWide - spriteWide) / 2;
        int top = (dotsHigh - spriteHigh) / 2;

        var ink = new bool[dotsWide, dotsHigh];
        var hot = new bool[dotsWide, dotsHigh];
        for (int dy = 0; dy < spriteHigh; dy++)
        {
            int y0 = dy * Height / spriteHigh;
            int y1 = Math.Max(y0 + 1, (dy + 1) * Height / spriteHigh);
            for (int dx = 0; dx < spriteWide; dx++)
            {
                int x0 = dx * Width / spriteWide;
                int x1 = Math.Max(x0 + 1, (dx + 1) * Width / spriteWide);
                for (int y = y0; y < y1 && !hot[left + dx, top + dy]; y++)
                {
                    for (int x = x0; x < x1; x++)
                    {
                        if (lit?.Invoke(x, y) == true)
                        {
                            hot[left + dx, top + dy] = true;
                            ink[left + dx, top + dy] = true;
                            break;
                        }

                        if (BaseRows[y][x] == 'o')
                        {
                            ink[left + dx, top + dy] = true;
                        }
                    }
                }
            }
        }

        var lines = new List<string>(rows);
        for (int row = 0; row < rows; row++)
        {
            var line = new StringBuilder();
            for (int column = 0; column < columns; column++)
            {
                int bits = 0;
                bool cellHot = false;
                for (int sub = 0; sub < 8; sub++)
                {
                    // Braille dot order: 1-3 down the left, 4-6 down the right, then 7 and 8.
                    (int ox, int oy) = sub switch
                    {
                        0 => (0, 0), 1 => (0, 1), 2 => (0, 2), 3 => (1, 0),
                        4 => (1, 1), 5 => (1, 2), 6 => (0, 3), _ => (1, 3)
                    };
                    int x = column * 2 + ox;
                    int y = row * 4 + oy;
                    if (ink[x, y])
                    {
                        bits |= 1 << sub;
                        cellHot |= hot[x, y];
                    }
                }

                line.Append(Cell(bits, cellHot, theme));
            }

            lines.Add(line.ToString());
        }

        return lines;
    }

    private static string Cell(int bits, bool hot, Theme theme)
    {
        if (bits == 0)
        {
            return " ";
        }

        if (theme.Ascii)
        {
            return hot ? theme.Lit("#") : theme.Shadow(".");
        }

        // Without colour the lit part is drawn solid so it still stands out.
        string glyph = hot && theme.NoColor ? "⣿" : ((char)(0x2800 + bits)).ToString();
        return hot ? theme.Lit(glyph) : theme.Shadow(glyph);
    }

    private static IReadOnlyDictionary<CarPart, bool[,]> BuildMasks()
    {
        var masks = new Dictionary<CarPart, bool[,]>();
        foreach ((CarPart part, (string bright, string edge)) in PartRuns)
        {
            var mask = new bool[Width, Height];
            foreach (Match run in Runs().Matches(bright + edge))
            {
                int x = int.Parse(run.Groups[1].Value);
                int y = int.Parse(run.Groups[2].Value);
                int length = int.Parse(run.Groups[3].Value);
                for (int offset = 0; offset < length; offset++)
                {
                    mask[x + offset, y] = true;
                }
            }

            masks[part] = mask;
        }

        return masks;
    }

    [GeneratedRegex(@"M(\d+) (\d+)h(\d+)")]
    private static partial Regex Runs();
}
