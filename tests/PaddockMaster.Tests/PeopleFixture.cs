using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Cli.Screens;
using PaddockMaster.Cli.Title;
using PaddockMaster.Core;
using Spectre.Console.Testing;

namespace PaddockMaster.Tests;

/// <summary>Careers and scripted keys for the tests about drivers, staff deals and next season.</summary>
internal static class PeopleFixture
{
    public static CommandResult Run(GameSession session, GameCommand command)
    {
        CommandResult result = session.Execute(command);
        Assert.True(result.Succeeded, result.Error);
        return result;
    }

    public static GameSession Season(int races = 0, int seed = 2026)
    {
        GameSession session = GameSession.Create(seed, Pools());
        Run(session, new CreateTeamCommand("Northstar"));
        Run(session, new AdvancePhaseCommand(GamePhase.Management));
        Run(session, new StartSeasonCommand(8, 8));
        Race(session, races);
        return session;
    }

    public static void Race(GameSession session, int races = 1)
    {
        for (int race = 0; race < races; race++)
        {
            if (session.State.Season!.Calendar[session.State.Season.CurrentEventIndex].RaceCompleted)
            {
                Run(session, new AdvanceToNextSeasonEventCommand());
            }

            // A rival's offer left alone would take one of the staff the test is about.
            if (session.State.StaffOffer is not null)
            {
                Run(session, new AnswerStaffOfferCommand(true));
            }

            Run(session, new CompleteCurrentSeasonRaceCommand());
        }
    }

    /// <summary>The career with its state changed, by way of a save.</summary>
    public static GameSession With(GameSession session, Func<GameState, GameState> change)
    {
        string path = Path.Combine(Path.GetTempPath(), $"paddock-people-{Guid.NewGuid():N}.json");
        try
        {
            File.WriteAllText(path, GameStore.Serialize(change(session.State)));
            return GameStore.Restore(path, Pools());
        }
        finally
        {
            File.Delete(path);
        }
    }

    public static GameSession WithTeam(GameSession session, Func<Team, Team> change) =>
        With(session, state => state with { PlayerTeam = change(state.PlayerTeam!) });

    /// <summary>Every one of your drivers' deals runs this many seasons, counting this one.</summary>
    public static GameSession WithDeals(GameSession session, params int[] seasons) => WithTeam(session, team => team with
    {
        DriverContracts = team.Drivers
            .Select((driver, index) => new DriverContract(driver.Id, 90_000, seasons[Math.Min(index, seasons.Length - 1)]))
            .ToArray()
    });

    public static GameSession WithStaff(GameSession session, string role, Func<Staff, Staff> change, int seat = 0) => WithTeam(session, team => team with
    {
        Staff = team.Staff.Select(member => member.Role == role && member.Seat == seat ? change(member) : member).ToArray()
    });

    public static Staff Holder(GameSession session, string role, int seat = 0) =>
        StaffRules.Holder(session.State.PlayerTeam!, role, seat)!;

    public static NamePools Pools() => new(
        Enumerable.Range(1, 12).Select(index => $"Dynamic Motorsport {index}").ToArray(),
        Enumerable.Range(1, 40).Select(index => $"Gabriel Nakamura {index}").ToArray(),
        Enumerable.Range(1, 4).Select(index => $"Staff {index}").ToArray());

    /// <summary>What another part of the game was asked to open.</summary>
    public sealed class Opened
    {
        public List<string> Calls { get; } = new();
    }

    /// <summary>Opens a people screen, presses the keys and then ESC until it closes. Returns every frame drawn, as text.</summary>
    public static IReadOnlyList<string> Show(
        GameSession session, Action<PeopleScreens> open, string keys = "", int width = 160, int height = 51, Theme? theme = null, Opened? opened = null)
    {
        var console = new TestConsole().Width(width).Height(height);
        theme ??= new Theme();
        var screen = new ManagementScreen(console, new Script(keys), theme, session.GetSnapshot, animate: false, sleep: _ => { });
        opened ??= new Opened();
        open(new PeopleScreens(session, screen, theme, new PeopleLinks(
            seat => opened.Calls.Add($"driver {seat}"),
            (role, seat) => opened.Calls.Add($"{role} {seat}"),
            () => opened.Calls.Add("offer"),
            () => opened.Calls.Add("parts"),
            driver =>
            {
                opened.Calls.Add($"sign {driver.Name}");
                return false;
            },
            id => session.Execute(new ReadMailCommand(id)))));
        char corner = theme.Ascii ? '+' : '╔';
        return theme.Ascii
            ? new[] { console.Output }
            : console.Output.Split(corner, StringSplitOptions.RemoveEmptyEntries).Where(frame => frame.Contains('╝'))
                .Select(frame => corner + frame[..(frame.IndexOf('╝') + 1)]).ToArray();
    }

    /// <summary>The frame as lines, checked to fill the window exactly.</summary>
    public static string[] Lines(string frame, int width, int height)
    {
        string[] lines = frame.Split('\n').Select(line => line.TrimEnd('\r')).ToArray();
        Assert.Equal(height - 1, lines.Length);
        Assert.All(lines, line => Assert.Equal(width, line.Length));
        return lines;
    }

    /// <summary>^ v &lt; &gt; are the arrows, ! is ENTER, # is ESC; anything else types itself. ESC for ever after.</summary>
    private sealed class Script(string keys) : IKeyReader
    {
        private readonly Queue<char> _keys = new(keys);

        public bool KeyAvailable => true;

        public ConsoleKeyInfo ReadKey()
        {
            char key = _keys.Count > 0 ? _keys.Dequeue() : '#';
            return key switch
            {
                '^' => Special(ConsoleKey.UpArrow),
                'v' => Special(ConsoleKey.DownArrow),
                '<' => Special(ConsoleKey.LeftArrow),
                '>' => Special(ConsoleKey.RightArrow),
                '!' => Special(ConsoleKey.Enter),
                '#' => Special(ConsoleKey.Escape),
                ' ' => new ConsoleKeyInfo(' ', ConsoleKey.Spacebar, false, false, false),
                _ => new ConsoleKeyInfo(key, ConsoleKey.NoName, false, false, false)
            };
        }

        private static ConsoleKeyInfo Special(ConsoleKey key) => new('\0', key, false, false, false);
    }
}
