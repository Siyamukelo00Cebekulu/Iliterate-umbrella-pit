using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Cli.Screens;
using PaddockMaster.Core;
using Spectre.Console;
using Spectre.Console.Rendering;

namespace PaddockMaster.Cli;

public static class SeasonRaceResultsRenderer
{
    public static void Render(
        IAnsiConsole console,
        string eventName,
        IReadOnlyList<RaceResult> results)
    {
        console.Write(new Rule(
                $"[bold]Race Results - {Markup.Escape(eventName)}[/]")
            .RuleStyle("grey"));
        console.Write(Build(results, null, new Theme()));
    }

    /// <summary>The classification, your team's rows highlighted, with points.</summary>
    public static IRenderable Build(
        IReadOnlyList<RaceResult> results,
        string? playerTeamName,
        Theme theme)
    {
        var table = new Table()
            .Border(theme.TableBorder)
            .BorderColor(theme.BorderColor);
        table.AddColumn(new TableColumn(theme.Header("P")).RightAligned());
        table.AddColumn(theme.Header("Driver"));
        table.AddColumn(theme.Header("Team"));
        table.AddColumn(new TableColumn(theme.Header("Laps")).RightAligned());
        table.AddColumn(theme.Header("Status"));
        table.AddColumn(new TableColumn(theme.Header("Pts")).RightAligned());

        foreach (RaceResult result in results.OrderBy(result => result.Position))
        {
            bool own = playerTeamName is not null && result.TeamName == playerTeamName;
            string Cell(string text) => own ? theme.Header(text) : Markup.Escape(text);
            int points = SeasonEngine.GetPoints(result.Position);
            string status = result.Status == "Retired"
                ? theme.Bad("DNF")
                : Cell(result.Status);
            table.AddRow(
                Cell((own ? "> " : string.Empty) + result.Position),
                Cell(TextBlocks.Fit(theme, result.DriverName ?? "Unknown driver", 19)),
                Cell(TextBlocks.Fit(theme, result.TeamName, 18)),
                Cell(result.LapsCompleted.ToString()),
                status,
                points > 0 ? theme.Good($"+{points}") : theme.Muted("0"));
        }

        return table;
    }
}
