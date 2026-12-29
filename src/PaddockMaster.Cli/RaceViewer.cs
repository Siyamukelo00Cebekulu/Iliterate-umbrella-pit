using PaddockMaster.Core;
using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Cli.RaceDisplay.Commentary;
using PaddockMaster.Cli.RaceDisplay.Session;
using PaddockMaster.Cli.RaceDisplay.Tutorial;

namespace PaddockMaster.Cli;

/// <summary>
/// The tutorial race: a 20-car field away from the career, with two cars for
/// the player's "Academy" team and the guided steps on top of the pit wall.
/// Nothing it does touches the save.
/// </summary>
public sealed class RaceViewer
{
    public const string TutorialTeam = "Academy";
    public const string TutorialCircuit = "SIL";

    /// <summary>Half distance: a dry stop pays there, and never in a short race.</summary>
    public static readonly int TutorialLaps = Track.LapsFor(RaceLength.Half);

    private static Circuit Track => SeasonCalendar.Circuits.First(circuit => circuit.Code == TutorialCircuit);

    public Task RunAsync(
        int lapCount,
        int seed,
        int speedMultiplier,
        Theme theme)
    {
        PitWallScreenHost host = CreateTutorialHost(
            Spectre.Console.AnsiConsole.Console,
            lapCount,
            seed,
            theme);
        return host.RunUntilInterruptedAsync(speedMultiplier);
    }

    /// <summary>Builds the tutorial race and its pit wall, ready to run.</summary>
    public static PitWallScreenHost CreateTutorialHost(
        Spectre.Console.IAnsiConsole console,
        int lapCount,
        int seed,
        Theme theme,
        RacePacer? pacer = null,
        IRaceKeyInput? keyInput = null,
        Func<TimeSpan, CancellationToken, Task>? frameDelay = null)
    {
        RaceSimulationSession raceSession = CreateTutorialSession(lapCount, seed);
        return new PitWallScreenHost(
            console,
            raceSession,
            Guid.Empty,
            theme,
            pacer,
            keyInput,
            frameDelay: frameDelay,
            tutorial: new RaceTutorial());
    }

    public static RaceSimulationSession CreateTutorialSession(int lapCount, int seed)
    {
        // The harness grid has one car per team; the first two become the
        // player's, so there is a second car to select and call in.
        RaceEntry[] entries = HarnessRaceEntryBuilder.CreateBalancedGrid(seed)
            .Select((entry, index) => index < 2 ? entry with { TeamName = TutorialTeam } : entry)
            .ToArray();
        var race = new RaceSimulation(
            entries,
            lapCount,
            seed,
            Track.Character,
            RaceSettings.Full(TutorialTeam).At(RaceLength.Half, lapCount));
        race.RunQualifying();
        race.Start();
        string commentaryPath = Path.Combine(AppContext.BaseDirectory, "content", "commentary.json");
        CommentaryService? commentary = File.Exists(commentaryPath)
            ? CommentaryService.Load(commentaryPath, seed)
            : null;
        return new RaceSimulationSession(
            race,
            Guid.Empty,
            TutorialTeam,
            entries.Take(2).Select(entry => entry.DriverName ?? "Driver").ToArray(),
            commentary,
            TutorialCircuit);
    }
}
