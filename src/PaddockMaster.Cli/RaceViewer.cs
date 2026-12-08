using PaddockMaster.Core;
using Spectre.Console;

namespace PaddockMaster.Cli;

public sealed class RaceViewer
{
    public void Run(int lapCount, int delayMilliseconds)
    {
        RaceSimulation race = CreateRace(lapCount);
        IReadOnlyList<QualifyingResult> qualifying = race.RunQualifying();
        race.Start();

        AnsiConsole.Write(new Rule("[blue]Qualifying[/]").RuleStyle("grey"));
        var qualifyingTable = new Table()
            .AddColumn("Position")
            .AddColumn("Team")
            .AddColumn("Score");
        for (int index = 0; index < qualifying.Count; index++)
        {
            qualifyingTable.AddRow(
                (index + 1).ToString(),
                Markup.Escape(qualifying[index].TeamName),
                qualifying[index].Score.ToString("F1"));
        }
        AnsiConsole.Write(qualifyingTable);

        while (race.Status != RaceStatus.Finished)
        {
            race.Step();
            RenderLap(race);
            if (delayMilliseconds > 0)
            {
                Thread.Sleep(delayMilliseconds);
            }
        }

        AnsiConsole.MarkupLine("[green]Race finished[/]");
    }

    private static RaceSimulation CreateRace(int lapCount)
    {
        var entries = HarnessRaceEntryBuilder.CreateBalancedGrid(2026);
        return new RaceSimulation(entries, lapCount, 2026);
    }

    private static void RenderLap(RaceSimulation race)
    {
        RaceSimulationSnapshot snapshot = race.GetSnapshot();
        var table = new Table()
            .AddColumn("Position")
            .AddColumn("Team")
            .AddColumn("Lap")
            .AddColumn("Status");

        foreach (RaceResult result in snapshot.Results.Take(10))
        {
            table.AddRow(
                result.Position.ToString(),
                Markup.Escape(result.TeamName),
                result.LapsCompleted.ToString(),
                result.Status);
        }

        AnsiConsole.Clear();
        AnsiConsole.Write(new Rule($"[blue]Lap {snapshot.CurrentLap}[/]").RuleStyle("grey"));
        AnsiConsole.Write(table);
    }
}
