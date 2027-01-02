using PaddockMaster.Cli.Help;
using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Core;
using Spectre.Console;
using static PaddockMaster.Cli.Screens.TextBlocks;

namespace PaddockMaster.Cli.Screens;

/// <summary>What the screens about people share (design boards 66 to 71): folders, boxes of a set height, rows under the cursor.</summary>
internal static class PeopleLayout
{
    /// <summary>The smallest body the boards' layout fits; anything less gets the compact one.</summary>
    private const int WideWidth = 150;
    public const int WideRows = 43;

    public static bool IsWide(int width, int rows) => width >= WideWidth && rows >= WideRows;

    /// <summary>The folders or drivers LEFT/RIGHT moves through, on one line.</summary>
    public static string Strip(Theme theme, IReadOnlyList<string> names, int current, int width)
    {
        string all = string.Join(" ", names.Select((name, index) => index == current ? theme.Selected($" {name} ") : theme.Muted($" {name} ")));
        string arrows = $"{theme.Muted(theme.Ascii ? "<" : "◀")} {all} {theme.Muted(theme.Ascii ? ">" : "▶")}";
        return Visible(arrows) <= width ? arrows : all;
    }

    public static string Rule(Theme theme, int width) => theme.Muted(new string(theme.Ascii ? '-' : '─', Math.Max(0, width)));

    /// <summary>A row that can be under the cursor: a dark amber bar, or a ">" in front without colour.</summary>
    public static string Pick(Theme theme, string markup, int width, bool selected)
    {
        if (theme.NoColor)
        {
            return (selected ? ">" : " ") + PadMarkup(markup, width - 1);
        }

        return selected ? theme.On(" " + PadMarkup(markup, width - 1), 74, 48, 0) : " " + PadMarkup(markup, width - 1);
    }

    /// <summary>A box <paramref name="rows"/> high with its border, filled up or cut to that.</summary>
    public static IReadOnlyList<string> Panel(Theme theme, string title, string note, IReadOnlyList<string> body, int width, int rows)
    {
        string heading = theme.Header(Fit(theme, title, width - 6));
        int left = width - 7 - title.Length;
        if (note.Length > 0 && left > 3)
        {
            heading += " " + theme.Muted(Fit(theme, note, left - 1));
        }

        string[] filled = body.Take(rows - 2).Concat(Enumerable.Repeat(string.Empty, Math.Max(0, rows - 2 - body.Count))).ToArray();
        return Box(theme, heading, filled, width);
    }

    /// <summary>Boxes of one height side by side, <paramref name="gap"/> columns apart.</summary>
    public static IEnumerable<string> Row(int gap, params IReadOnlyList<string>[] boxes) =>
        Enumerable.Range(0, boxes.Max(box => box.Count)).Select(row => string.Join(new string(' ', gap), boxes.Select(box => box[row])));

    public static IEnumerable<string> Words(Theme theme, string text, int width) => HelpContent.Wrap(text, width).Select(theme.Muted);

    /// <summary>A dim label with its value, which is markup.</summary>
    public static string Fact(Theme theme, string label, string value, int width) => theme.Muted(Pad(label, width)) + value;

    /// <summary>The face with facts beside it.</summary>
    public static IEnumerable<string> Portrait(Theme theme, string name, int age, Outfit outfit, IReadOnlyList<string> facts)
    {
        (IReadOnlyList<string> face, _) = Faces.Block(theme, name, age, outfit);
        return face.Select((line, row) => line + "  " + (row < facts.Count ? facts[row] : string.Empty));
    }

    public static string Range(PotentialRange range) =>
        range.Minimum == range.Maximum ? $"{range.Maximum}" : $"{range.Minimum} to {range.Maximum}";

    /// <summary>"Hassan" for Idris Hassan.</summary>
    public static string Last(string name) => name.IndexOf(' ') is > 0 and int split ? name[(split + 1)..] : name;

    /// <summary>An age, or a dash for a driver from a save without ages.</summary>
    public static string Age(int age) => age > 0 ? $"{age}" : "-";

    public static string Money(int amount) => CarPartsRenderer.Money(amount);

    public static string Races(int count) => NegotiationRules.Races(count);

    public static string Signed(double value, string format = "0.00") =>
        value.ToString($"+{format};-{format};{format}", System.Globalization.CultureInfo.CurrentCulture);
}
