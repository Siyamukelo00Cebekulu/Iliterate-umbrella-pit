using PaddockMaster.Core;
using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Cli.RaceDisplay.Commentary;
using PaddockMaster.Cli.RaceDisplay.Session;

namespace PaddockMaster.Cli;

public sealed class RaceViewer
{
    public Task RunAsync(
        int lapCount,
        int seed,
        int speedMultiplier,
        Theme theme)
    {
        IReadOnlyList<RaceEntry> entries = HarnessRaceEntryBuilder.CreateBalancedGrid(seed);
        RaceEntry playerEntry = entries.Single(entry => entry.TeamName == "Team 1");
        var race = new RaceSimulation(
            entries,
            lapCount,
            seed,
            settings: RaceSettings.Full(playerEntry.TeamName));
        race.RunQualifying();
        race.Start();
        var commentary = CommentaryService.Load(
            Path.Combine(AppContext.BaseDirectory, "content", "commentary.json"),
            seed);
        var raceSession = new RaceSimulationSession(
            race,
            Guid.Empty,
            playerEntry.TeamName,
            new[] { playerEntry.DriverName ?? "Driver 1" },
            commentaryService: commentary);
        var host = new PitWallScreenHost(
            Spectre.Console.AnsiConsole.Console,
            raceSession,
            Guid.Empty,
            theme);
        return host.RunUntilInterruptedAsync(speedMultiplier);
    }
}
