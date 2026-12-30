using PaddockMaster.Core;
using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Cli.RaceDisplay.Commentary;
using PaddockMaster.Cli.RaceDisplay.Session;
using PaddockMaster.Cli.RaceDisplay.Tutorial;
using PaddockMaster.Cli.Screens;
using PaddockMaster.Cli.Title;

namespace PaddockMaster.Cli;

/// <summary>
/// The tutorial race: a 20-car field away from the career, with two cars for
/// the player's "Academy" team: the strategy screen with its lessons, then the
/// guided steps on top of the pit wall.
/// Nothing it does touches the save.
/// </summary>
public sealed class RaceViewer
{
    public const string TutorialTeam = "Academy";
    public const string TutorialCircuit = "SIL";

    /// <summary>Half distance: a dry stop pays there, and never in a short race.</summary>
    public static readonly int TutorialLaps = Track.LapsFor(RaceLength.Half);

    private static Circuit Track => SeasonCalendar.Circuits.First(circuit => circuit.Code == TutorialCircuit);

    /// <summary>Plans and runs the race. False when the player went back from the plans.</summary>
    public async Task<bool> RunAsync(
        int lapCount,
        int seed,
        int speedMultiplier,
        Theme theme)
    {
        Spectre.Console.IAnsiConsole console = Spectre.Console.AnsiConsole.Console;
        var plans = new TutorialPlans(lapCount, seed);
        if (!RaceStrategyScreen.Run(console, new ConsoleKeyReader(), theme, plans.Board, plans.Set, practised: false, tutorial: new StrategyTutorial()))
        {
            return false;
        }

        console.Clear(true);
        PitWallScreenHost host = CreateTutorialHost(console, lapCount, seed, theme, plans: plans.Chosen);
        await host.RunUntilInterruptedAsync(speedMultiplier);
        return true;
    }

    /// <summary>Builds the tutorial race and its pit wall, ready to run.</summary>
    public static PitWallScreenHost CreateTutorialHost(
        Spectre.Console.IAnsiConsole console,
        int lapCount,
        int seed,
        Theme theme,
        RacePacer? pacer = null,
        IRaceKeyInput? keyInput = null,
        Func<TimeSpan, CancellationToken, Task>? frameDelay = null,
        IReadOnlyDictionary<string, CarStrategy>? plans = null)
    {
        RaceSimulationSession raceSession = CreateTutorialSession(lapCount, seed, plans);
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

    /// <summary>The race on the grid, with any plans on the player's cars.</summary>
    private static RaceSimulation CreateRace(int lapCount, int seed, IReadOnlyDictionary<string, CarStrategy>? plans)
    {
        // The harness grid has one car per team; the first two become the
        // player's, so there is a second car to select and call in.
        RaceEntry[] entries = HarnessRaceEntryBuilder.CreateBalancedGrid(seed)
            .Select((entry, index) => index >= 2 ? entry : entry with
            {
                TeamName = TutorialTeam,
                StartingTyre = plans?.GetValueOrDefault(entry.DriverName!)?.StartTyre ?? entry.StartingTyre
            })
            .ToArray();
        var race = new RaceSimulation(
            entries,
            lapCount,
            seed,
            Track.Character,
            RaceSettings.Full(TutorialTeam).At(RaceLength.Half, lapCount));
        race.RunQualifying();
        race.Start();
        foreach ((string driver, CarStrategy plan) in plans ?? new Dictionary<string, CarStrategy>())
        {
            race.QueueStrategy(TutorialTeam, driver, plan);
        }

        return race;
    }

    /// <summary>The player's two drivers in the tutorial race.</summary>
    private static string[] Drivers(int seed) =>
        HarnessRaceEntryBuilder.CreateBalancedGrid(seed).Take(2).Select(entry => entry.DriverName ?? "Driver").ToArray();

    public static RaceSimulationSession CreateTutorialSession(
        int lapCount, int seed, IReadOnlyDictionary<string, CarStrategy>? plans = null)
    {
        string commentaryPath = Path.Combine(AppContext.BaseDirectory, "content", "commentary.json");
        CommentaryService? commentary = File.Exists(commentaryPath)
            ? CommentaryService.Load(commentaryPath, seed)
            : null;
        return new RaceSimulationSession(
            CreateRace(lapCount, seed, plans),
            Guid.Empty,
            TutorialTeam,
            Drivers(seed),
            commentary,
            TutorialCircuit);
    }

    /// <summary>The plans made for the tutorial race. They live as long as the race and are never saved.</summary>
    public sealed class TutorialPlans(int lapCount, int seed)
    {
        private readonly Dictionary<string, CarStrategy> _chosen = new();

        public IReadOnlyDictionary<string, CarStrategy> Chosen => _chosen;

        public StrategyBoard Board() => CreateRace(lapCount, seed, null).BuildStrategyBoard(
            Track.Name,
            TutorialTeam,
            Drivers(seed).Select(driver => (driver, _chosen.GetValueOrDefault(driver))).ToArray());

        public CommandResult Set(string driver, CarStrategy plan)
        {
            string? wrong = StrategyRules.Check(plan, lapCount);
            if (wrong is null)
            {
                _chosen[driver] = plan;
            }

            return new CommandResult(wrong is null, wrong, Array.Empty<GameEvent>());
        }
    }
}
