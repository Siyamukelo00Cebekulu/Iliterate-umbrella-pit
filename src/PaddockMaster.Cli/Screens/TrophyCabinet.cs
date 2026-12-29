using System.Text;
using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Core;
using static PaddockMaster.Cli.Screens.TextBlocks;

namespace PaddockMaster.Cli.Screens;

/// <summary>
/// The trophy cabinet (design boards 40 and 41): the two titles on the top
/// shelf and one trophy per circuit below, solid once won and a dotted
/// outline until then. A lower window shrinks the trophies.
/// </summary>
public static partial class TrophyCabinet
{
    /// <summary>Trophies side by side on a shelf; the titles stand over the second and the fourth.</summary>
    private const int Slots = 5;
    private const int TitleRows = 13;
    private const int CircuitRows = 9;
    private const int WidestCircuit = 16;

    /// <summary>A shelf and the two lines of names under it.</summary>
    private const int RowsUnder = 3;
    private const double LeastScale = 0.5;

    public const int LeastWidth = Slots * 12;

    /// <summary>The fewest rows the cabinet can be drawn in.</summary>
    public static int LeastRows => RowsFor(LeastScale);

    /// <summary>A trophy <paramref name="Columns"/> by <paramref name="Rows"/> characters; <paramref name="Middle"/> stands at the middle of its place.</summary>
    private sealed record Trophy(int Columns, int Rows, int Middle, string[] Outline, string[] Won)
    {
        public bool IsTitle => Rows == TitleRows;
    }

    /// <summary>The cabinet as <paramref name="rows"/> lines of markup, <paramref name="width"/> wide.</summary>
    public static IReadOnlyList<string> Draw(CareerOutlookSnapshot career, int width, int rows, Theme theme)
    {
        double scale = 1;
        while ((RowsFor(scale) > rows || WidestCircuit * scale > width / Slots) && scale > LeastScale)
        {
            scale -= 0.02;
        }

        int Slot(int index) => (int)((index + 0.5) * width / Slots);
        var lines = new List<string>();
        // The top row stays clear, as on the board, when there is room for it.
        if (RowsFor(scale) < rows)
        {
            lines.Add(new string(' ', width));
        }

        Shelf(lines, new[]
        {
            (Slot(1), ConstructorsCup, "CONSTRUCTORS CHAMPIONS", career.ConstructorsTitles),
            (Slot(3), DriversCup, "DRIVERS CHAMPION", career.DriversTitles)
        }, Height(TitleRows, scale), width / 2, width, scale, theme);
        foreach (CircuitTrophySnapshot[] shelf in career.Circuits.Chunk(Slots))
        {
            Shelf(
                lines,
                shelf.Select((item, index) => (Slot(index), CircuitTrophies[item.Circuit], item.Circuit, item.Seasons)).ToArray(),
                Height(CircuitRows, scale),
                width / Slots,
                width,
                scale,
                theme);
        }

        while (lines.Count < rows)
        {
            lines.Add(new string(' ', width));
        }

        return lines;
    }

    /// <summary>The seasons something was won in: "S3, S4", or "5 times" when they don't fit. A title won once reads "season 4".</summary>
    public static string Seasons(IReadOnlyList<int> seasons, int width, bool title = false)
    {
        if (title && seasons.Count == 1)
        {
            return $"season {seasons[0]}";
        }

        string all = string.Join(", ", seasons.Select(season => $"S{season}"));
        return seasons.Count == 0 ? "not won yet" : all.Length <= width ? all : $"{seasons.Count} times";
    }

    private static int Height(int rows, double scale) => (int)Math.Ceiling(rows * scale - 0.001);

    private static int RowsFor(double scale) => Height(TitleRows, scale) + 2 * Height(CircuitRows, scale) + 3 * RowsUnder;

    private static void Shelf(
        List<string> lines,
        IReadOnlyList<(int Middle, Trophy Trophy, string Name, IReadOnlyList<int> Seasons)> trophies,
        int rows,
        int place,
        int width,
        double scale,
        Theme theme)
    {
        var bits = new int[width, rows];
        var colours = new char[width, rows];
        foreach ((int middle, Trophy trophy, _, IReadOnlyList<int> seasons) in trophies)
        {
            int wide = (int)Math.Ceiling(trophy.Columns * scale);
            int high = Height(trophy.Rows, scale);
            (int[,] dots, char[,] inks) = BraillePicture.Scale(
                seasons.Count > 0 ? trophy.Won : trophy.Outline, wide, high, scale, "bam".IndexOf);
            int left = middle - (int)Math.Round(trophy.Middle * scale);
            for (int column = Math.Max(0, -left); column < wide && left + column < width; column++)
            {
                for (int row = 0; row < high; row++)
                {
                    if (dots[column, row] != 0)
                    {
                        bits[left + column, rows - high + row] = dots[column, row];
                        colours[left + column, rows - high + row] = inks[column, row];
                    }
                }
            }
        }

        for (int row = 0; row < rows; row++)
        {
            var line = new StringBuilder();
            for (int column = 0; column < width;)
            {
                char ink = colours[column, row];
                var run = new StringBuilder();
                for (; column < width && colours[column, row] == ink; column++)
                {
                    run.Append(bits[column, row] == 0 ? ' '
                        : !theme.Ascii ? (char)(0x2800 + bits[column, row])
                        : ink switch { 'b' => '#', 'a' => '+', _ => '.' });
                }

                line.Append(ink switch
                {
                    'b' => theme.Header(run.ToString()),
                    'a' => theme.Lit(run.ToString()),
                    'm' => theme.Muted(run.ToString()),
                    _ => run.ToString()
                });
            }

            lines.Add(line.ToString());
        }

        lines.Add(theme.Lit(new string(theme.Ascii ? '=' : '⠭', width)));
        lines.Add(Names(trophies.Select(item => (item.Middle, item.Name, item.Seasons.Count > 0 ? (Func<string, string>)theme.Header : theme.Lit)), place, width, theme));
        lines.Add(Names(trophies.Select(item => (item.Middle, Seasons(item.Seasons, place - 2, item.Trophy.IsTitle), item.Seasons.Count > 0 ? (Func<string, string>)theme.Good : theme.Muted)), place, width, theme));
    }

    private static string Names(IEnumerable<(int Middle, string Text, Func<string, string> Ink)> names, int place, int width, Theme theme)
    {
        string line = string.Empty;
        foreach ((int middle, string text, Func<string, string> ink) in names)
        {
            string name = Fit(theme, text, place - 1);
            line = PadMarkup(line, Math.Max(0, middle - name.Length / 2)) + ink(name);
        }

        return PadMarkup(line, width);
    }
}
