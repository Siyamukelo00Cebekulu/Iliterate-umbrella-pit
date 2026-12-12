using PaddockMaster.Cli.Help;
using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Cli.RaceDisplay.Commands;
using PaddockMaster.Cli.RaceDisplay.Session;
using PaddockMaster.Cli.Screens;
using PaddockMaster.Cli.Title;
using PaddockMaster.Core;
using PaddockMaster.Tests.RaceDisplay;
using Spectre.Console.Testing;

namespace PaddockMaster.Tests;

/// <summary>
/// Spectre's Live display draws nothing until it is refreshed. Every screen
/// must draw before it waits for the first key, or the player sees a blank
/// terminal until they press something.
/// </summary>
public sealed class FirstFrameTests
{
    [Fact]
    public void ManagementHomeIsDrawnBeforeTheFirstKey()
    {
        var console = new TestConsole().Width(80).Height(24);
        var keys = new SnoopingKeys(() => console.Output, ConsoleKey.Enter);
        GameSession session = GameSession.Create(2026, Pools());
        Assert.True(session.Execute(new CreateTeamCommand("Northstar")).Succeeded);
        var screen = new ManagementScreen(console, keys, new Theme(), session.GetSnapshot, animate: false);

        screen.Home(new[] { new MenuItem("View"), new MenuItem("Exit") });

        Assert.Contains("PADDOCK MASTER", keys.OutputAtFirstKey);
        Assert.Contains("View", keys.OutputAtFirstKey);
    }

    [Fact]
    public void ManagementChoiceIsDrawnBeforeTheFirstKey()
    {
        var console = new TestConsole().Width(80).Height(24);
        var keys = new SnoopingKeys(() => console.Output, ConsoleKey.Escape);
        GameSession session = GameSession.Create(2026, Pools());
        Assert.True(session.Execute(new CreateTeamCommand("Northstar")).Succeeded);
        var screen = new ManagementScreen(console, keys, new Theme(), session.GetSnapshot, animate: false);

        screen.Choose("Race speed", new[] { "1x", "2x" });

        Assert.Contains("RACE SPEED", keys.OutputAtFirstKey);
    }

    [Fact]
    public void HelpBrowserIsDrawnBeforeTheFirstKey()
    {
        var console = new TestConsole().Width(80).Height(24);
        var keys = new SnoopingKeys(() => console.Output, ConsoleKey.Escape);

        HelpBrowser.Run(console, keys, HelpContent.Load(HelpContent.DefaultPath), new Theme());

        Assert.Contains("HELP", keys.OutputAtFirstKey);
    }

    [Fact]
    public async Task RaceScreenIsDrawnBeforeTheFirstTickOrKey()
    {
        var console = new TestConsole().Width(80).Height(24);
        var host = new PitWallScreenHost(
            console,
            new IdleSession(),
            Guid.Empty,
            new Theme(noColor: true),
            new RacePacer((_, token) => Task.Delay(Timeout.Infinite, token)),
            new BufferedKeys(Array.Empty<ConsoleKeyInfo>()));

        using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => host.RunAsync(1, cancellation.Token));

        Assert.Contains("LAP", console.Output);
    }

    private static NamePools Pools()
    {
        return new NamePools(
            Enumerable.Range(1, 12).Select(index => $"Team {index}").ToArray(),
            Enumerable.Range(1, 20).Select(index => $"Driver {index}").ToArray(),
            Enumerable.Range(1, 4).Select(index => $"Staff {index}").ToArray());
    }

    /// <summary>Records what was on screen when the screen first asked for a key.</summary>
    private sealed class SnoopingKeys : IKeyReader
    {
        private readonly Func<string> _output;
        private readonly Queue<ConsoleKey> _keys;

        public SnoopingKeys(Func<string> output, params ConsoleKey[] keys)
        {
            _output = output;
            _keys = new Queue<ConsoleKey>(keys);
        }

        public string? OutputAtFirstKey { get; private set; }

        public bool KeyAvailable
        {
            get
            {
                OutputAtFirstKey ??= _output();
                return _keys.Count > 0;
            }
        }

        public ConsoleKeyInfo ReadKey()
        {
            OutputAtFirstKey ??= _output();
            return new ConsoleKeyInfo('\0', _keys.Dequeue(), false, false, false);
        }
    }

    private sealed class IdleSession : IRaceSession
    {
        public bool IsFinished => false;

        public RaceView GetView(Guid teamId)
        {
            return new RaceView(
                0,
                20,
                TimeSpan.Zero,
                RaceSessionPhase.Racing,
                RaceFlagState.Green,
                true);
        }

        public IReadOnlyList<RaceEvent> DrainEvents() => Array.Empty<RaceEvent>();

        public RaceCommandSubmission Submit(PitWallCommand command)
        {
            return new RaceCommandSubmission(RaceCommandSubmissionStatus.Accepted);
        }

        public void Step()
        {
        }
    }
}
