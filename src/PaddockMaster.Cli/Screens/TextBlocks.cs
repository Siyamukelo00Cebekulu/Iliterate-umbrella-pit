using PaddockMaster.Cli.RaceDisplay;
using Spectre.Console;

namespace PaddockMaster.Cli.Screens;

/// <summary>Lays out lines of Spectre markup: padding by visible width, boxes, side by side.</summary>
internal static class TextBlocks
{
    /// <summary>Cells the markup takes on screen. Spectre's Remove drops a line of only spaces, so those are counted here.</summary>
    public static int Visible(string markup) =>
        string.IsNullOrWhiteSpace(markup) ? markup.Length : Markup.Remove(markup).Length;

    public static string PadMarkup(string markup, int width)
    {
        int visible = Visible(markup);
        return visible >= width ? markup : markup + new string(' ', width - visible);
    }

    /// <summary><paramref name="left"/> and <paramref name="right"/> on one line of <paramref name="width"/>.</summary>
    public static string Spread(string left, string right, int width)
    {
        int gap = Math.Max(1, width - Visible(left) - Visible(right));
        return left + new string(' ', gap) + right;
    }

    /// <summary>A box <paramref name="width"/> wide with the title in its top edge; heavy draws a thick frame.</summary>
    public static IReadOnlyList<string> Box(
        Theme theme,
        string title,
        IReadOnlyList<string> body,
        int width,
        bool heavy = false)
    {
        (char h, string v, string tl, string tr, string bl, string br) = theme.Ascii
            ? ('-', "|", "+", "+", "+", "+")
            : heavy
                ? ('━', "┃", "┏", "┓", "┗", "┛")
                : ('─', "│", "┌", "┐", "└", "┘");
        string Edge(string text) => heavy ? theme.Header(text) : Markup.Escape(text);
        int fill = Math.Max(1, width - 5 - Visible(title));
        var lines = new List<string>
        {
            Edge($"{tl}{h} ") + title + Edge($" {new string(h, fill)}{tr}")
        };
        lines.AddRange(body.Select(line => Edge(v) + " " + PadMarkup(line, width - 4) + " " + Edge(v)));
        lines.Add(Edge(bl + new string(h, width - 2) + br));
        return lines;
    }

    /// <summary>Two blocks side by side after a one-space margin, one space apart.</summary>
    public static IEnumerable<string> Side(IReadOnlyList<string> left, IReadOnlyList<string> right, int leftWidth)
    {
        for (int row = 0; row < Math.Max(left.Count, right.Count); row++)
        {
            string a = row < left.Count ? left[row] : string.Empty;
            string b = row < right.Count ? right[row] : string.Empty;
            yield return " " + PadMarkup(a, leftWidth) + " " + b;
        }
    }

    /// <summary>
    /// The part of a list that fits <paramref name="room"/> lines around the
    /// selected row, with "▲ 2 more" and "▼ 3 more" where rows are left out.
    /// </summary>
    public static IReadOnlyList<string> Scrolled(Theme theme, IReadOnlyList<string> rows, int selected, int room)
    {
        if (rows.Count <= room || room < 3)
        {
            return rows.Take(Math.Max(0, room)).ToArray();
        }

        string More(string arrow, int count) => theme.Muted($"{arrow} {count} more");
        int shown = room - 2;
        int first = Math.Clamp(selected - shown / 2, 0, rows.Count - shown);
        // Next to an end, the arrow's line is worth more as a row.
        if (first <= 1)
        {
            return rows.Take(room - 1).Append(More(theme.Ascii ? "v" : "▼", rows.Count - room + 1)).ToArray();
        }

        if (first + shown >= rows.Count - 1)
        {
            return rows.Skip(rows.Count - room + 1).Prepend(More(theme.Ascii ? "^" : "▲", rows.Count - room + 1)).ToArray();
        }

        return rows.Skip(first).Take(shown)
            .Prepend(More(theme.Ascii ? "^" : "▲", first))
            .Append(More(theme.Ascii ? "v" : "▼", rows.Count - first - shown))
            .ToArray();
    }

    public static string Pad(string text, int width) =>
        text.Length >= width ? text[..width] : text.PadRight(width);

    public static string Fit(Theme theme, string text, int width)
    {
        if (width <= 0)
        {
            return string.Empty;
        }

        return text.Length <= width ? text : text[..Math.Max(0, width - 1)] + (theme.Ascii ? "." : "…");
    }
}
