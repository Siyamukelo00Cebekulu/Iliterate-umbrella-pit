using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Core;
using Spectre.Console;
using Spectre.Console.Rendering;

namespace PaddockMaster.Cli;

/// <summary>
/// Draws the season calendar: a two-line strip for the dashboard and a full
/// table for the calendar screen. Both fit an 80-column terminal.
/// </summary>
public sealed class CalendarRenderer
{
    public const int StripCellWidth = 6;
    public const int StripLabelWidth = 9;
    public const int WinnerWidth = 16;

    private readonly Theme _theme;
    private readonly IAnsiConsole _console;

    public CalendarRenderer(Theme theme, IAnsiConsole console)
    {
        _theme = theme;
        _console = console;
    }

    public void RenderStrip(CalendarSnapshot calendar)
    {
        foreach (string line in BuildStrip(calendar))
        {
            _console.MarkupLine(line);
        }
    }

    public IReadOnlyList<string> BuildStrip(CalendarSnapshot calendar)
    {
        string label = calendar.IsPreview ? "PREVIEW" : $"{calendar.PlayerPointsTotal} PTS";
        var codes = new System.Text.StringBuilder(Style("bold", Pad("CALENDAR", StripLabelWidth)));
        var results = new System.Text.StringBuilder(Style("bold", Pad(label, StripLabelWidth)));

        foreach (CalendarRow row in calendar.Rows)
        {
            string style = row.Status switch
            {
                CalendarStatus.Done => "",
                CalendarStatus.Next => "bold yellow",
                _ => "dim"
            };
            codes.Append(Style(style, Pad(row.Code, StripCellWidth)));

            (string text, string resultStyle) = row.Status switch
            {
                CalendarStatus.Next => ("NEXT", "bold yellow"),
                CalendarStatus.Upcoming => ("-", "dim"),
                _ => StripResult(row)
            };
            results.Append(Style(resultStyle, Pad(text, StripCellWidth)));
        }

        return new[] { codes.ToString().TrimEnd(), results.ToString().TrimEnd() };
    }

    public void RenderTable(CalendarSnapshot calendar)
    {
        _console.Write(BuildTable(calendar));
    }

    public IRenderable BuildTable(CalendarSnapshot calendar)
    {
        var parts = new List<IRenderable>();
        if (calendar.IsPreview)
        {
            parts.Add(new Markup(_theme.Muted(
                "Preview - the season has not started. Every round is " +
                $"{SeasonCalendar.DefaultLapCount} laps.")));
        }
        else
        {
            int done = calendar.Rows.Count(row => row.Status == CalendarStatus.Done);
            parts.Add(new Markup(
                $"{_theme.Section($"Rounds completed: {done}/{calendar.Rows.Count}")}   " +
                $"{_theme.Section($"Your points: {calendar.PlayerPointsTotal}")}"));
        }

        var table = new Table().Border(TableBorder.None);
        AddColumn(table, "Rd", 2, Justify.Right);
        AddColumn(table, "Circuit", 11);
        AddColumn(table, "Country", 9);
        AddColumn(table, "Laps", 4, Justify.Right);
        AddColumn(table, "Status", 8);
        AddColumn(table, "You", 7);
        AddColumn(table, "Winner", WinnerWidth);
        AddColumn(table, "Pts", 3, Justify.Right, last: true);

        foreach (CalendarRow row in calendar.Rows)
        {
            bool done = row.Status == CalendarStatus.Done;
            string status = row.Status switch
            {
                CalendarStatus.Done => Style("green", "DONE"),
                CalendarStatus.Next => Style("bold yellow", "NEXT"),
                _ => Style("dim", "UPCOMING")
            };
            string circuit = Markup.Escape(row.Circuit);
            if (row.Status == CalendarStatus.Next)
            {
                circuit = Style("bold yellow", row.Circuit);
            }

            table.AddRow(
                row.Round.ToString(),
                circuit,
                Markup.Escape(row.Country),
                row.LapCount.ToString(),
                status,
                done ? FormatFinishes(row) : Style("dim", "-"),
                done ? FormatWinner(row) : Style("dim", "-"),
                done ? FormatPoints(row.PlayerPoints ?? 0) : Style("dim", "-"));
        }

        parts.Add(
            new Panel(table)
                .Header(_theme.Header(calendar.IsPreview ? "Season preview" : "Season calendar"))
                .Border(_theme.Border)
                .BorderColor(_theme.BorderColor));
        return new Rows(parts);
    }

    private (string Text, string Style) StripResult(CalendarRow row)
    {
        if (row.PlayerFinishes.Count == 0)
        {
            return ("DONE", "");
        }

        if (row.BestPlayerPosition is not int best)
        {
            return ("DNF", "red");
        }

        string style = best == 1
            ? "bold green"
            : best <= 10 ? "green" : "";
        return ($"P{best}", style);
    }

    private string FormatFinishes(CalendarRow row)
    {
        if (row.PlayerFinishes.Count == 0)
        {
            return Style("dim", "-");
        }

        return string.Join(" ", row.PlayerFinishes.Select(finish =>
            finish == "DNF"
                ? Style("red", finish)
                : int.Parse(finish[1..]) <= 10 ? Style("green", finish) : Markup.Escape(finish)));
    }

    private string FormatWinner(CalendarRow row)
    {
        string name = Truncate(row.Winner ?? "-", WinnerWidth);
        return row.BestPlayerPosition == 1
            ? Style("bold green", name)
            : Markup.Escape(name);
    }

    private string FormatPoints(int points)
    {
        return points > 0 ? Style("bold green", $"+{points}") : Style("dim", "0");
    }

    private void AddColumn(
        Table table,
        string header,
        int width,
        Justify justify = Justify.Left,
        bool last = false)
    {
        var column = new TableColumn(_theme.Header(header))
        {
            Alignment = justify,
            NoWrap = true,
            Width = width,
            Padding = new Padding(0, 0, last ? 0 : 2, 0)
        };
        table.AddColumn(column);
    }

    private string Style(string style, string text)
    {
        string escaped = Markup.Escape(text);
        return _theme.NoColor || style.Length == 0 ? escaped : $"[{style}]{escaped}[/]";
    }

    private static string Pad(string text, int width)
    {
        return Truncate(text, width - 1).PadRight(width);
    }

    private static string Truncate(string text, int width)
    {
        return text.Length <= width ? text : text[..(width - 1)] + ".";
    }
}
