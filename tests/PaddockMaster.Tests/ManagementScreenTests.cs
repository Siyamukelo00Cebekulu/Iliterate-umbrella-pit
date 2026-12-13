using PaddockMaster.Cli;
using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Cli.Screens;
using PaddockMaster.Cli.Title;
using PaddockMaster.Core;
using Spectre.Console.Testing;

namespace PaddockMaster.Tests;

public sealed class ManagementScreenTests
{
    private static readonly MenuItem[] Items =
    {
        new("View", MenuKind.Info),
        new("Season calendar", MenuKind.Info),
        new("Start season", MenuKind.Race),
        new("Allocate R&D"),
        new("Help", MenuKind.Info),
        new("Exit", MenuKind.System)
    };

    [Fact]
    public void HomeFrameFillsEightyByTwentyFourWithoutScrolling()
    {
        var console = new TestConsole().Width(80).Height(24);
        ManagementScreen screen = CreateScreen(console, Keys(ConsoleKey.Enter), out _);

        screen.Home(Items);

        string[] frame = LastFrame(console.Output);
        Assert.Equal(23, frame.Length);
        Assert.All(frame, line => Assert.True(line.Length <= 80, line));
        string text = string.Join('\n', frame);
        Assert.Contains("PADDOCK MASTER · TEAM HQ", text);
        Assert.Contains("NORTHSTAR", text);
        Assert.Contains("NEXT EVENT", text);
        Assert.Contains("BUDGET", text);
        Assert.Contains("RACES [SIL]", text);
        Assert.Contains("▶ START SEASON", text);
        Assert.Contains("Allocate R&D", text);
        Assert.Contains("ENTER select", frame[^2]);
    }

    [Fact]
    public void HomeStartsOnTheMainActionMovesThroughColumnsAndRemembersTheLastChoice()
    {
        var console = new TestConsole().Width(80).Height(24);
        ManagementScreen screen = CreateScreen(
            console,
            Keys(ConsoleKey.Enter,
                ConsoleKey.DownArrow, ConsoleKey.DownArrow, ConsoleKey.Enter,
                ConsoleKey.RightArrow, ConsoleKey.Enter,
                ConsoleKey.UpArrow, ConsoleKey.Enter),
            out _);

        Assert.Equal("Start season", screen.Home(Items));
        Assert.Equal("Season calendar", screen.Home(Items));
        Assert.Equal("Allocate R&D", screen.Home(Items));
        Assert.Equal("Start season", screen.Home(Items));
    }

    [Fact]
    public void QuestionMarkOpensHelpAndEscapeMovesToExit()
    {
        var console = new TestConsole().Width(80).Height(24);
        ManagementScreen screen = CreateScreen(
            console,
            new[] { Char('?') }.Concat(Keys(ConsoleKey.Escape, ConsoleKey.Enter)),
            out _);

        Assert.Equal("Help", screen.Home(Items));
        Assert.Equal("Exit", screen.Home(Items));
    }

    [Fact]
    public void ChooseReturnsTheIndexOrNullAndScrollsLongLists()
    {
        var console = new TestConsole().Width(80).Height(24);
        ManagementScreen screen = CreateScreen(
            console,
            Keys(ConsoleKey.DownArrow, ConsoleKey.DownArrow, ConsoleKey.Enter, ConsoleKey.Escape),
            out _);
        string[] options = Enumerable.Range(1, 40).Select(index => $"Option {index}").ToArray();

        Assert.Equal(2, screen.Choose("Pick one", options));
        Assert.Contains("more", console.Output);
        Assert.Null(screen.Choose("Pick one", options));
    }

    [Fact]
    public void AskNumberValidatesUsesTheDefaultAndCancels()
    {
        var console = new TestConsole().Width(80).Height(24);
        IEnumerable<ConsoleKeyInfo> keys = Digits("150")
            .Concat(Keys(ConsoleKey.Enter, ConsoleKey.Backspace, ConsoleKey.Backspace, ConsoleKey.Enter))
            .Concat(Keys(ConsoleKey.Enter))
            .Concat(Keys(ConsoleKey.Escape));
        ManagementScreen screen = CreateScreen(console, keys, out _);

        Assert.Equal(1, screen.AskNumber("R&D", "Power:", 0, 100));
        Assert.Contains("Enter a whole number from 0 to 100.", console.Output);
        Assert.Equal(42, screen.AskNumber("R&D", "Power:", 0, 100, 42));
        Assert.Null(screen.AskNumber("R&D", "Power:", 0, 100, 42));
    }

    [Fact]
    public void SectionsPageLeftAndRightAndScroll()
    {
        var console = new TestConsole().Width(80).Height(24);
        ManagementScreen screen = CreateScreen(
            console,
            Keys(ConsoleKey.RightArrow, ConsoleKey.DownArrow, ConsoleKey.LeftArrow,
                ConsoleKey.LeftArrow, ConsoleKey.Escape),
            out _);

        screen.ShowSection(DashboardSection.Overview);

        Assert.Contains("SEASON CALENDAR", console.Output);
        Assert.Contains("CHAMPIONSHIP", console.Output);
        Assert.Contains("LEFT/RIGHT screens", console.Output);
    }

    [Fact]
    public void StatusTypesOutAndThenShowsInFull()
    {
        var console = new TestConsole().Width(80).Height(24);
        ManagementScreen screen = CreateScreen(
            console,
            Keys(ConsoleKey.Enter),
            out List<TimeSpan> sleeps,
            animate: true,
            holdChecks: 100);

        screen.SetStatus("Season started.", StatusKind.Good);
        screen.Home(Items);

        string lastFrame = string.Join('\n', LastFrame(console.Output));
        Assert.True(lastFrame.Contains("Season started."), lastFrame);
        Assert.Null(screen.Status);
    }

    [Fact]
    public void FrameStaysInsideAWideTerminal()
    {
        var console = new TestConsole().Width(120).Height(30);
        ManagementScreen screen = CreateScreen(console, Keys(ConsoleKey.Enter), out _);

        screen.Home(Items);

        string[] frame = LastFrame(console.Output);
        Assert.Equal(29, frame.Length);
        Assert.All(frame, line => Assert.True(line.Length <= 120, line));
    }

    private static ManagementScreen CreateScreen(
        TestConsole console,
        IEnumerable<ConsoleKeyInfo> keys,
        out List<TimeSpan> sleeps,
        bool animate = false,
        int holdChecks = 0)
    {
        GameSession session = GameSession.Create(2026, CreateNamePools());
        Assert.True(session.Execute(new CreateTeamCommand("Northstar")).Succeeded);
        var recorded = new List<TimeSpan>();
        sleeps = recorded;
        return new ManagementScreen(
            console,
            new KeyQueue(keys) { HoldChecks = holdChecks },
            new Theme(),
            session.GetSnapshot,
            animate,
            recorded.Add);
    }

    private static string[] LastFrame(string output)
    {
        string text = output.Replace("\r", string.Empty);
        int start = text.LastIndexOf('╔');
        int end = text.IndexOf('╝', start);
        return text[start..(end + 1)].Split('\n');
    }

    private static IEnumerable<ConsoleKeyInfo> Keys(params ConsoleKey[] keys)
    {
        return keys.Select(key => new ConsoleKeyInfo('\0', key, false, false, false));
    }

    private static ConsoleKeyInfo Char(char character)
    {
        return new ConsoleKeyInfo(character, ConsoleKey.Oem2, false, false, false);
    }

    private static IEnumerable<ConsoleKeyInfo> Digits(string digits)
    {
        return digits.Select(digit => new ConsoleKeyInfo(
            digit,
            ConsoleKey.D0 + (digit - '0'),
            false,
            false,
            false));
    }

    private static NamePools CreateNamePools()
    {
        return new NamePools(
            Enumerable.Range(1, 12).Select(index => $"Team {index}").ToArray(),
            Enumerable.Range(1, 20).Select(index => $"Driver {index}").ToArray(),
            Enumerable.Range(1, 4).Select(index => $"Staff {index}").ToArray());
    }

    /// <summary>Scripted keys that are always available; running out is a test bug.</summary>
    private sealed class KeyQueue : IKeyReader
    {
        private readonly Queue<ConsoleKeyInfo> _keys;

        public KeyQueue(IEnumerable<ConsoleKeyInfo> keys)
        {
            _keys = new Queue<ConsoleKeyInfo>(keys);
        }

        /// <summary>How many availability checks say "no key yet" first.</summary>
        public int HoldChecks { get; set; }

        public bool KeyAvailable => HoldChecks-- > 0 || (_keys.Count > 0
            ? true
            : throw new InvalidOperationException("The screen waited for more keys than the test scripted."));

        public ConsoleKeyInfo ReadKey() => _keys.Dequeue();
    }
}
