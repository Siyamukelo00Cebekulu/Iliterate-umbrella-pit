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
        RaceSimulation race = CreateRace(lapCount, seed);
        race.RunQualifying();
        race.Start();
        var commentary = CommentaryService.Load(
            Path.Combine(AppContext.BaseDirectory, "content", "commentary.json"),
            seed);
        var raceSession = new RaceSimulationSession(
            race,
            Guid.Empty,
            "Team 1",
            commentaryService: commentary);
        var host = new PitWallScreenHost(
            Spectre.Console.AnsiConsole.Console,
            raceSession,
            Guid.Empty,
            theme);
        return host.RunUntilInterruptedAsync(speedMultiplier);
    }

    private static RaceSimulation CreateRace(int lapCount, int seed)
    {
        var entries = HarnessRaceEntryBuilder.CreateBalancedGrid(seed);
        return new RaceSimulation(entries, lapCount, seed);
    }
}
