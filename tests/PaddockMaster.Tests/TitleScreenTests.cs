using PaddockMaster.Cli.Title;
using PaddockMaster.Core;
using Spectre.Console.Testing;

namespace PaddockMaster.Tests;

public sealed class TitleScreenTests
{
    private static readonly SaveSlotInfo Career = new(
        "Northstar Racing", "a.json", "Northstar Racing", GamePhase.RaceWeekend, 3, 10, DateTime.UtcNow);

    private static readonly SaveSlotInfo Damaged = new(
        "Broken", "b.json", null, null, null, null, DateTime.UtcNow, "bad json");

    [Fact]
    public void ContinueIsTheFirstChoiceWhenASaveExists()
    {
        TitleSelection selection = Run(new[] { Career }, Key(ConsoleKey.Enter));

        Assert.Equal(new ContinueSelection(Career), selection);
    }

    [Fact]
    public void WithoutSavesTheMenuStartsAtStart()
    {
        TitleScreen screen = Create(out TestConsole console, Key(ConsoleKey.DownArrow), Key(ConsoleKey.DownArrow), Key(ConsoleKey.Enter));

        TitleSelection selection = screen.Run(Array.Empty<SaveSlotInfo>(), _ => false);

        Assert.IsType<ExitSelection>(selection);
        Assert.DoesNotContain("CONTINUE", console.Output);
    }

    [Fact]
    public void StartAsksForATeamName()
    {
        TitleSelection selection = Run(
            Array.Empty<SaveSlotInfo>(),
            Keys("Enter", "R", "e", "d", " ", "Bull", "Backspace", "Enter"));

        Assert.Equal(new NewGameSelection("Red Bul"), selection);
    }

    [Fact]
    public void EmptyTeamNameIsNotAccepted()
    {
        TitleScreen screen = Create(out TestConsole console, Keys("Enter", "Enter", "X", "Enter"));

        TitleSelection selection = screen.Run(Array.Empty<SaveSlotInfo>(), _ => false);

        Assert.Equal(new NewGameSelection("X"), selection);
        Assert.Contains("TYPE A TEAM NAME FIRST", console.Output);
    }

    [Fact]
    public void ReusingASaveNameAsksBeforeReplacingIt()
    {
        TitleScreen screen = Create(
            out TestConsole console,
            Keys("DownArrow", "Enter", "A", "Enter", "n", "Enter", "y"));

        TitleSelection selection = screen.Run(new[] { Career }, name => name == "A");

        Assert.Equal(new NewGameSelection("A"), selection);
        Assert.Contains("REPLACE IT?", console.Output);
    }

    [Fact]
    public void LoadListsSavesAndSkipsDamagedOnes()
    {
        TitleScreen screen = Create(
            out TestConsole console,
            Keys("DownArrow", "DownArrow", "Enter", "DownArrow", "Enter", "UpArrow", "Enter"));

        TitleSelection selection = screen.Run(new[] { Career, Damaged }, _ => false);

        Assert.Equal(new LoadSelection(Career), selection);
        Assert.Contains("ROUND 3/10", console.Output);
        Assert.Contains("DAMAGED SAVE", console.Output);
    }

    [Fact]
    public void LoadDeletesASaveOnlyAfterTheyConfirm()
    {
        var deleted = new List<SaveSlotInfo>();
        TitleScreen screen = Create(
            out TestConsole console,
            // Load, move to the damaged save, refuse once, then delete it and load what is left.
            Keys("DownArrow", "DownArrow", "Enter", "DownArrow", "d", "n", "Delete", "y", "Enter"));

        TitleSelection selection = screen.Run(new[] { Career, Damaged }, _ => false, deleted.Add);

        Assert.Equal(new[] { Damaged }, deleted);
        Assert.Equal(new LoadSelection(Career), selection);
        Assert.Contains("D DELETE", console.Output);
        Assert.Contains("THIS CANNOT BE UNDONE.", console.Output);
        Assert.Contains("DELETED \"BROKEN\"", console.Output);
    }

    [Fact]
    public void DeletingTheLastSaveReturnsToAMenuWithoutContinue()
    {
        var deleted = new List<SaveSlotInfo>();
        TitleScreen screen = Create(
            out TestConsole console,
            // After the delete the cursor stays on LOAD, so one step down is EXIT.
            Keys("DownArrow", "DownArrow", "Enter", "d", "y", "DownArrow", "Enter"));

        TitleSelection selection = screen.Run(new[] { Career }, _ => false, deleted.Add);

        Assert.IsType<ExitSelection>(selection);
        Assert.Equal(new[] { Career }, deleted);
        string lastFrame = console.Output[console.Output.LastIndexOf('╔')..];
        Assert.DoesNotContain("CONTINUE", lastFrame);
    }

    [Fact]
    public void SaveThatCannotBeDeletedStaysListed()
    {
        TitleScreen screen = Create(
            out TestConsole console,
            Keys("DownArrow", "DownArrow", "Enter", "d", "y", "Enter"));

        TitleSelection selection = screen.Run(
            new[] { Career },
            _ => false,
            _ => throw new IOException("in use"));

        Assert.Equal(new LoadSelection(Career), selection);
        Assert.Contains("COULD NOT DELETE THAT SAVE", console.Output);
    }

    [Fact]
    public void LoadOffersNoDeleteWithoutADeleteAction()
    {
        TitleScreen screen = Create(out TestConsole console, Keys("DownArrow", "DownArrow", "Enter", "d", "Enter"));

        TitleSelection selection = screen.Run(new[] { Career }, _ => false);

        Assert.Equal(new LoadSelection(Career), selection);
        Assert.DoesNotContain("DELETE", console.Output);
    }

    [Fact]
    public void LoadWithoutSavesSaysSo()
    {
        TitleScreen screen = Create(out TestConsole console, Keys("DownArrow", "Enter", "DownArrow", "Enter"));

        TitleSelection selection = screen.Run(Array.Empty<SaveSlotInfo>(), _ => false);

        Assert.IsType<ExitSelection>(selection);
        Assert.Contains("NO SAVED GAMES YET", console.Output);
    }

    [Fact]
    public void EscapeFromNewCareerReturnsToTheMenu()
    {
        TitleSelection selection = Run(
            Array.Empty<SaveSlotInfo>(),
            Keys("Enter", "Z", "Escape", "DownArrow", "DownArrow", "Enter"));

        Assert.IsType<ExitSelection>(selection);
    }

    [Fact]
    public void IntroPlaysTheLightsSequenceAndAKeySkipsIt()
    {
        // A key arrives three checks into the intro: it skips the rest.
        var keys = new ScriptedKeys(Keys("Spacebar", "Enter", "X", "Enter")) { AvailableBeforeEach = 3 };
        var console = new TestConsole().Width(80).Height(24);
        int sleeps = 0;
        var screen = new TitleScreen(console, keys, "9.9.9", animate: true, sleep: _ => sleeps++);

        TitleSelection selection = screen.Run(Array.Empty<SaveSlotInfo>(), _ => false);

        Assert.Equal(new NewGameSelection("X"), selection);
        Assert.Contains("LIGHTS OUT", console.Output);
        Assert.Contains("VERSION 9.9.9", console.Output);
        // Five square lamps on the start gantry.
        Assert.Contains(string.Join("   ", Enumerable.Repeat("░░░░", 5)), console.Output);
        // The full intro waits hundreds of 20ms slices; skipping stops after a few.
        Assert.InRange(sleeps, 1, 10);
        // Once the intro ends, all five lamps stay lit on the menu.
        Assert.Contains(string.Join("   ", Enumerable.Repeat("████", 5)), console.Output);
    }

    [Fact]
    public void FullIntroTypesTheSloganBeforeShowingTheMenu()
    {
        var console = new TestConsole().Width(80).Height(24);
        var screen = new TitleScreen(console, new ScriptedKeys(Keys("DownArrow", "DownArrow", "Enter")), "9.9.9", animate: true, sleep: _ => { });

        screen.Run(Array.Empty<SaveSlotInfo>(), _ => false);

        string output = console.Output;
        int partial = output.IndexOf("LIGHTS OUT AND", StringComparison.Ordinal);
        int full = output.IndexOf("LIGHTS OUT AND AWAY WE GO", StringComparison.Ordinal);
        int menu = output.IndexOf("START", StringComparison.Ordinal);
        // The slogan is typed a letter at a time: a partial line is drawn first.
        Assert.InRange(partial, 0, full - 1);
        // The menu only shows after the slogan is complete.
        Assert.True(menu > full, "menu drawn before the slogan finished");
    }

    [Fact]
    public void MenuWithoutIntroShowsAllFiveLampsLit()
    {
        TitleScreen screen = Create(out TestConsole console, Keys("Enter"));
        screen.Run(new[] { Career }, _ => false);

        string lastFrame = console.Output[console.Output.LastIndexOf('╔')..];
        Assert.Contains(string.Join("   ", Enumerable.Repeat("████", 5)), lastFrame);
        Assert.DoesNotContain("░░░░", lastFrame);
    }

    [Fact]
    public void FrameIsEightyByTwentyFour()
    {
        TitleScreen screen = Create(out TestConsole console, Keys("Enter"));
        screen.Run(new[] { Career }, _ => false);

        // Live redraws are recorded back to back; check the last frame drawn.
        string lastFrame = console.Output[console.Output.LastIndexOf('╔')..];
        string[] lines = lastFrame.Split('\n')
            .Select(line => line.TrimEnd('\r'))
            .Where(line => line.Length > 0)
            .ToArray();
        Assert.All(lines, line => Assert.True(line.Length <= 80, line));
        Assert.Equal(80, lines[0].Length);
        Assert.Equal(24, lines.Length);
    }

    [Fact]
    public void AtTheGamesOwnSizeTheFrameFillsTheWindowWithTheTitleInItsMiddle()
    {
        var console = new TestConsole().Width(160).Height(51);
        new TitleScreen(console, new ScriptedKeys(new[] { Key(ConsoleKey.Enter) }), "0.5.0", animate: false).Run(new[] { Career }, _ => false);

        string[] lines = console.Output[console.Output.LastIndexOf('╔')..].Split('\n')
            .Select(line => line.TrimEnd('\r'))
            .Where(line => line.Length > 0)
            .ToArray();
        Assert.Equal(51, lines.Length);
        Assert.Equal(160, lines[0].Length);
        Assert.InRange(Array.FindIndex(lines, line => line.Contains("CONTINUE", StringComparison.Ordinal)), 20, 32);
    }

    private static TitleSelection Run(IReadOnlyList<SaveSlotInfo> slots, params ConsoleKeyInfo[] keys)
    {
        return Create(out _, keys).Run(slots, _ => false);
    }

    private static TitleScreen Create(out TestConsole console, params ConsoleKeyInfo[] keys)
    {
        console = new TestConsole().Width(80).Height(24);
        return new TitleScreen(console, new ScriptedKeys(keys), "0.5.0", animate: false);
    }

    private static ConsoleKeyInfo Key(ConsoleKey key, char character = '\0') =>
        new(character, key, false, false, false);

    /// <summary>Named keys ("Enter", "DownArrow") or text typed character by character.</summary>
    private static ConsoleKeyInfo[] Keys(params string[] script)
    {
        return script.SelectMany(item => Enum.TryParse(item, out ConsoleKey key) && item.Length > 1
                ? new[] { Key(key, key == ConsoleKey.Spacebar ? ' ' : '\0') }
                : item.Select(character => Key(
                    char.IsLetter(character)
                        ? (ConsoleKey)char.ToUpperInvariant(character)
                        : character == ' ' ? ConsoleKey.Spacebar : ConsoleKey.NoName,
                    character)))
            .ToArray();
    }

    private sealed class ScriptedKeys : IKeyReader
    {
        private readonly Queue<ConsoleKeyInfo> _keys;
        private int _checks;

        public ScriptedKeys(IEnumerable<ConsoleKeyInfo> keys)
        {
            _keys = new Queue<ConsoleKeyInfo>(keys);
        }

        /// <summary>How many availability checks report "no key" before a key is pressed.</summary>
        public int AvailableBeforeEach { get; init; } = int.MaxValue;

        public bool KeyAvailable => _keys.Count > 0 && ++_checks > AvailableBeforeEach;

        public ConsoleKeyInfo ReadKey()
        {
            return _keys.Count > 0
                ? _keys.Dequeue()
                : throw new InvalidOperationException("The title screen asked for more keys than the test scripted.");
        }
    }
}
