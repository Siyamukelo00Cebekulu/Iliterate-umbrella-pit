using PaddockMaster.Core;
using Spectre.Console;

namespace PaddockMaster.Cli;

public static class SeasonRaceResultsRenderer
{
    public static void Render(
        IAnsiConsole console,
        string eventName,
        IReadOnlyList<RaceResult> results)
    {
        console.Write(new Rule(
                $"[bold cyan]Race Results - {Markup.Escape(eventName)}[/]")
            .RuleStyle("grey"));

        var table = new Table()
            .AddColumn("Position")
            .AddColumn("Driver")
            .AddColumn("Team")
            .AddColumn("Laps")
            .AddColumn("Status");

        foreach (RaceResult result in results.OrderBy(result => result.Position))
        {
            table.AddRow(
                result.Position.ToString(),
                Markup.Escape(result.DriverName ?? "Unknown driver"),
                Markup.Escape(result.TeamName),
                result.LapsCompleted.ToString(),
                Markup.Escape(result.Status));
        }

        console.Write(table);
    }
}
