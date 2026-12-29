using System.Text;
using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Core;
using Spectre.Console;

namespace PaddockMaster.Cli.Screens;

/// <summary>
/// The factory and the wind tunnel as they look at each level (design boards
/// 37 to 39), in braille dots: what is built is solid, the next level is a
/// green outline and what comes later is dotted.
/// </summary>
public static partial class FacilityPicture
{
    public const int Width = 100;
    public const int Height = 31;

    /// <summary>A building's name: on the picture (with where it goes) and, shorter, on its card.</summary>
    private sealed record Place(string Label, int Level, int Column, int Row, string? Card = null);

    private static readonly Place[] FactoryPlaces =
    {
        new("RACE SHOP", 1, 4, 2),
        new("TEST BAY", 2, 78, 25),
        new("THIRD BUILD BAY", 3, 5, 23, "THIRD BAY"),
        new("MACHINE SHOP", 4, 71, 6),
        new("DESIGN OFFICE", 5, 56, 1)
    };

    private static readonly Place[] TunnelPlaces =
    {
        new("CONTROL ROOM", 1, 24, 7, "OPEN TUNNEL"),
        new("FLOW SCREENS", 2, 9, 28),
        new("ROLLING ROAD", 3, 42, 28),
        new("MODEL SHOP", 4, 56, 6),
        new("RETURN DUCT", 5, 44, 2),
        new("FAN", 1, 88, 28)
    };

    /// <summary>What a level of a facility is called on its card.</summary>
    public static string PlaceName(string facility, int level)
    {
        Place place = Places(facility).First(place => place.Level == level);
        return place.Card ?? place.Label;
    }

    /// <summary>Rows the picture takes when it is <paramref name="columns"/> wide.</summary>
    public static int RowsFor(int columns) =>
        Math.Max(1, (int)Math.Ceiling(Math.Min(columns, Width) * (double)Height / Width));

    /// <summary>
    /// The facility at <paramref name="level"/> as Spectre markup, at most
    /// <paramref name="columns"/> by <paramref name="rows"/> characters. The
    /// names are written on it only at full size; smaller, they don't fit.
    /// </summary>
    public static IReadOnlyList<string> Draw(string facility, int level, int columns, int rows, Theme theme)
    {
        int index = Math.Clamp(level, 1, FacilityRules.TopLevel) - 1;
        string[] source = facility == FacilityRules.WindTunnel ? TunnelRows[index] : FactoryRows[index];
        bool full = columns >= Width && rows >= Height;
        double scale = full ? 1 : Math.Min(columns / (double)Width, rows / (double)Height);
        int wide = full ? Width : Math.Max(1, (int)(Width * scale));
        int high = full ? Height : Math.Max(1, (int)(Height * scale));

        var bits = new int[wide, high];
        var colours = new char[wide, high];
        for (int row = 0; row < Height; row++)
        {
            string dots = source[row * 2];
            string inks = source[row * 2 + 1];
            for (int column = 0; column < dots.Length; column++)
            {
                // Without the names, the lines leading to them point at nothing.
                if (!full && inks[column] is ('l' or 'n'))
                {
                    continue;
                }

                for (int dot = 0; dot < 8; dot++)
                {
                    // A braille character is U+2800 plus one bit for each of its eight dots.
                    int dx = dot & 1;
                    int dy = dot >> 1;
                    if (dots[column] == ' ' || ((dots[column] - 0x2800) & TrackMaps.BrailleBit(dx, dy)) == 0)
                    {
                        continue;
                    }

                    int x = (int)((column * 2 + dx) * scale);
                    int y = (int)((row * 4 + dy) * scale);
                    if (x >= wide * 2 || y >= high * 4)
                    {
                        continue;
                    }

                    bits[x / 2, y / 4] |= TrackMaps.BrailleBit(x % 2, y % 4);
                    // One colour a character: the one that matters most in it.
                    char now = colours[x / 2, y / 4];
                    if (now == '\0' || Rank(inks[column]) < Rank(now))
                    {
                        colours[x / 2, y / 4] = inks[column];
                    }
                }
            }
        }

        var lines = new List<string>(high);
        for (int row = 0; row < high; row++)
        {
            var line = new StringBuilder();
            Place[] labels = full ? Places(facility).Where(place => place.Row == row).OrderBy(place => place.Column).ToArray() : Array.Empty<Place>();
            for (int column = 0; column < wide;)
            {
                if (labels.FirstOrDefault(place => place.Column == column) is Place label)
                {
                    line.Append(Label(label, level, theme));
                    column += label.Label.Length + 4;
                    continue;
                }

                // One tag for a run of characters in the same colour.
                int until = labels.Select(place => place.Column).Where(start => start > column).DefaultIfEmpty(wide).Min();
                int end = column + 1;
                while (end < until && colours[end, row] == colours[column, row])
                {
                    end++;
                }

                var run = new StringBuilder();
                for (; column < end; column++)
                {
                    run.Append(Glyph(bits[column, row], colours[column, row], theme));
                }

                line.Append(Ink(run.ToString(), colours[end - 1, row], theme));
            }

            lines.Add(line.ToString());
        }

        return lines;
    }

    /// <summary>What the picture's colours mean; the last part goes when nothing is left to come.</summary>
    public static string Legend(int level, Theme theme, int width)
    {
        string Sentence(string built, string next, string later) =>
            theme.Header(theme.Ascii ? "# +" : theme.NoColor ? "Solid" : "Bright") + built +
            (level < FacilityRules.TopLevel
                ? "  " + theme.Good(theme.Ascii ? "o" : theme.NoColor ? "Outlined" : "Green") + next
                : string.Empty) +
            (level < FacilityRules.TopLevel - 1
                ? "  " + theme.Header(theme.Ascii ? "." : "Dotted") + later
                : string.Empty);
        return Sentence(" is built.", " is the level you can buy now.", " is still to come.") is string text &&
            TextBlocks.Visible(text) <= width
                ? text
                : Sentence(" built", " next", " to come");
    }

    private static Place[] Places(string facility) =>
        facility == FacilityRules.WindTunnel ? TunnelPlaces : FactoryPlaces;

    private static string Label(Place place, int level, Theme theme)
    {
        string number = $"L{place.Level}";
        return place.Level <= level ? $"{theme.Header(place.Label)}  {theme.Muted(number)}"
            : place.Level == level + 1 ? theme.Good($"{place.Label}  {number}")
            : $"{Markup.Escape(place.Label)}  {theme.Muted(number)}";
    }

    private static int Rank(char colour) => "bgnacmld".IndexOf(colour);

    private static char Glyph(int bits, char colour, Theme theme) => bits == 0
        ? ' '
        : !theme.Ascii
            ? (char)(0x2800 + bits)
            : colour switch { 'b' => '#', 'a' => '+', 'g' or 'n' => 'o', 'c' => '-', _ => '.' };

    private static string Ink(string text, char colour, Theme theme) => colour switch
    {
        'b' => theme.Header(text),
        'a' => theme.Lit(text),
        'g' or 'n' => theme.Good(text),
        'c' => theme.Look(text),
        'm' or 'l' => theme.Muted(text),
        'd' => theme.Shadow(text),
        _ => text
    };
}
