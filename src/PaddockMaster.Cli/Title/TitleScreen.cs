using System.Globalization;
using PaddockMaster.Core;
using Spectre.Console;
using Spectre.Console.Rendering;

namespace PaddockMaster.Cli.Title;

public abstract record TitleSelection;

public sealed record ContinueSelection(SaveSlotInfo Slot) : TitleSelection;

public sealed record NewGameSelection(string TeamName) : TitleSelection;

public sealed record LoadSelection(SaveSlotInfo Slot) : TitleSelection;

public sealed record ExitSelection : TitleSelection;

/// <summary>
/// The amber title screen: FIGlet logo, a lights-out start sequence, and the
/// Continue / Start / Load / Exit menu with its new-career and load screens.
/// Everything is drawn in the middle of one double-line frame as large as the game.
/// </summary>
public sealed class TitleScreen
{
    /// <summary>The rows the screens are laid out in; a higher frame has them in its middle.</summary>
    private const int ContentHeight = 24;
    public const int MaxTeamNameLength = 24;
    private const int LightCount = 5;
    private const string MasterLine = "M   A   S   T   E   R";
    private const string Slogan = "LIGHTS OUT AND AWAY WE GO";

    private readonly IAnsiConsole _console;
    private readonly IKeyReader _keys;
    private readonly string _version;
    private readonly Action<TimeSpan> _sleep;
    private bool _animate;

    public TitleScreen(
        IAnsiConsole console,
        IKeyReader keys,
        string version,
        bool animate = true,
        Action<TimeSpan>? sleep = null)
    {
        _console = console;
        _keys = keys;
        _version = version;
        _animate = animate;
        _sleep = sleep ?? Thread.Sleep;
    }

    private enum MenuItem
    {
        Continue,
        Start,
        Load,
        Exit
    }

    private sealed class State
    {
        public int LightsOn { get; set; }

        public bool LightsOut { get; set; }

        public int MasterChars { get; set; } = MasterLine.Length;

        public int SloganChars { get; set; } = Slogan.Length;

        public int VersionChars { get; set; } = int.MaxValue;

        public string? Message { get; set; }
    }

    /// <summary>
    /// Shows the title screen until the player picks something.
    /// <paramref name="slotExists"/> is used to warn before overwriting a save.
    /// When <paramref name="deleteSlot"/> is given, the load screen offers to
    /// delete saves through it; it may throw an IO error, which is shown.
    /// </summary>
    public TitleSelection Run(
        IReadOnlyList<SaveSlotInfo> slots,
        Func<string, bool> slotExists,
        Action<SaveSlotInfo>? deleteSlot = null)
    {
        // Deleting a save on the load screen removes it from this list too.
        var saves = slots.ToList();
        var state = new State();
        TitleSelection? selection = null;

        _console.Live(Frame(new Text(string.Empty))).Start(context =>
        {
            void Show(IRenderable body) => context.UpdateTarget(Frame(body));

            if (_animate)
            {
                PlayIntro(state, () => Show(MenuBody(state, MenuItems(saves), -1)));
                _animate = false;
            }
            else
            {
                state.LightsOn = LightCount;
                state.LightsOut = true;
            }

            MenuItem selected = MenuItems(saves)[0];
            while (selection is null)
            {
                // Continue goes once the last save is deleted; the cursor stays on its item.
                MenuItem[] items = MenuItems(saves);
                int index = Math.Max(0, Array.IndexOf(items, selected));
                Show(MenuBody(state, items, index));
                ConsoleKeyInfo key = _keys.ReadKey();
                state.Message = null;
                switch (key.Key)
                {
                    case ConsoleKey.UpArrow:
                        selected = items[(index + items.Length - 1) % items.Length];
                        break;
                    case ConsoleKey.DownArrow:
                        selected = items[(index + 1) % items.Length];
                        break;
                    case ConsoleKey.Enter:
                        selected = items[index];
                        selection = Choose(selected, saves, slotExists, deleteSlot, state, Show);
                        break;
                }
            }
        });

        return selection!;
    }

    private static MenuItem[] MenuItems(IReadOnlyList<SaveSlotInfo> slots) =>
        slots.Any(slot => slot.IsReadable)
            ? new[] { MenuItem.Continue, MenuItem.Start, MenuItem.Load, MenuItem.Exit }
            : new[] { MenuItem.Start, MenuItem.Load, MenuItem.Exit };

    private TitleSelection? Choose(
        MenuItem item,
        List<SaveSlotInfo> slots,
        Func<string, bool> slotExists,
        Action<SaveSlotInfo>? deleteSlot,
        State state,
        Action<IRenderable> show)
    {
        switch (item)
        {
            case MenuItem.Continue:
                return new ContinueSelection(slots.First(slot => slot.IsReadable));
            case MenuItem.Start:
                return NewCareer(slotExists, show);
            case MenuItem.Load:
                if (slots.Count == 0)
                {
                    state.Message = "NO SAVED GAMES YET";
                    return null;
                }

                SaveSlotInfo? slot = PickSlot(slots, deleteSlot, state, show);
                return slot is null ? null : new LoadSelection(slot);
            case MenuItem.Exit:
                return new ExitSelection();
            default:
                throw new ArgumentOutOfRangeException(nameof(item), item, null);
        }
    }

    private void PlayIntro(State state, Action redraw)
    {
        state.MasterChars = 0;
        state.SloganChars = 0;
        state.VersionChars = 0;
        bool skipped = false;

        bool Wait(int milliseconds)
        {
            if (skipped)
            {
                return true;
            }

            for (int waited = 0; waited < milliseconds; waited += 20)
            {
                if (_keys.KeyAvailable)
                {
                    _ = _keys.ReadKey();
                    skipped = true;
                    return true;
                }

                _sleep(TimeSpan.FromMilliseconds(20));
            }

            return false;
        }

        redraw();
        // Typewriter: the MASTER line, then the version line.
        while (!skipped && state.MasterChars < MasterLine.Length)
        {
            state.MasterChars++;
            redraw();
            Wait(35);
        }

        Wait(250);
        // Lights come on one by one and stay lit in their colours.
        for (int light = 1; !skipped && light <= LightCount; light++)
        {
            state.LightsOn = light;
            redraw();
            Wait(450);
        }

        Wait(700);
        // Typewriter the slogan; the menu appears once it is complete.
        while (!skipped && state.SloganChars < Slogan.Length)
        {
            state.SloganChars++;
            redraw();
            Wait(40);
        }

        Wait(300);
        state.SloganChars = Slogan.Length;
        state.LightsOn = LightCount;
        state.LightsOut = true;
        redraw();
        string version = VersionLine();
        while (!skipped && state.VersionChars < version.Length)
        {
            state.VersionChars++;
            redraw();
            Wait(20);
        }

        state.MasterChars = MasterLine.Length;
        state.SloganChars = Slogan.Length;
        state.VersionChars = int.MaxValue;
        state.LightsOn = LightCount;
        state.LightsOut = true;
    }

    private IRenderable MenuBody(State state, IReadOnlyList<MenuItem> items, int selectedIndex)
    {
        var lines = new List<IRenderable>
        {
            new FigletText("PADDOCK").Color(RetroPalette.Amber).Centered(),
            Centered(RetroPalette.Bright(MasterLine[..state.MasterChars].PadRight(MasterLine.Length))),
            new Text(string.Empty),
            Lights(state.LightsOn),
            Centered(state.SloganChars > 0
                ? RetroPalette.Bright(Slogan[..state.SloganChars].PadRight(Slogan.Length))
                : RetroPalette.Dim(" ")),
            new Text(string.Empty)
        };

        if (state.LightsOut)
        {
            for (int index = 0; index < items.Count; index++)
            {
                string label = items[index].ToString().ToUpperInvariant();
                lines.Add(Centered(index == selectedIndex
                    ? RetroPalette.Selected($" > {label,-8} ")
                    : RetroPalette.Normal($"   {label,-8} ")));
            }
        }

        lines.Add(new Text(string.Empty));
        lines.Add(Centered(state.Message is null
            ? RetroPalette.Dim(Typed(VersionLine(), state.VersionChars))
            : RetroPalette.Bright(state.Message)));
        return new Rows(lines);
    }

    private TitleSelection? NewCareer(Func<string, bool> slotExists, Action<IRenderable> show)
    {
        string name = string.Empty;
        string? error = null;
        while (true)
        {
            show(Screen(
                "NEW CAREER",
                RetroPalette.Normal("NAME YOUR TEAM"),
                string.Empty,
                RetroPalette.Bright($"> {name}_".PadRight(MaxTeamNameLength + 3)),
                string.Empty,
                error is null ? string.Empty : RetroPalette.Bright(error),
                string.Empty,
                RetroPalette.Dim("ENTER START CAREER    ESC BACK")));
            ConsoleKeyInfo key = _keys.ReadKey();
            error = null;
            switch (key.Key)
            {
                case ConsoleKey.Escape:
                    return null;
                case ConsoleKey.Backspace:
                    if (name.Length > 0)
                    {
                        name = name[..^1];
                    }

                    continue;
                case ConsoleKey.Enter:
                    string trimmed = name.Trim();
                    if (trimmed.Length == 0)
                    {
                        error = "TYPE A TEAM NAME FIRST";
                        continue;
                    }

                    if (slotExists(trimmed) && !ConfirmOverwrite(trimmed, show))
                    {
                        continue;
                    }

                    return new NewGameSelection(trimmed);
            }

            if (IsNameCharacter(key.KeyChar) && name.Length < MaxTeamNameLength)
            {
                name += key.KeyChar;
            }
        }
    }

    private bool ConfirmOverwrite(string name, Action<IRenderable> show)
    {
        while (true)
        {
            show(Screen(
                "SAVE EXISTS",
                RetroPalette.Normal($"A SAVED CAREER NAMED \"{name.ToUpperInvariant()}\" EXISTS."),
                RetroPalette.Normal("STARTING AGAIN WILL REPLACE IT."),
                string.Empty,
                RetroPalette.Bright("REPLACE IT?  Y / N")));
            ConsoleKeyInfo key = _keys.ReadKey();
            switch (char.ToUpperInvariant(key.KeyChar))
            {
                case 'Y':
                    return true;
                case 'N':
                    return false;
            }

            if (key.Key == ConsoleKey.Escape)
            {
                return false;
            }
        }
    }

    private bool ConfirmDelete(SaveSlotInfo slot, Action<IRenderable> show)
    {
        while (true)
        {
            show(Screen(
                "DELETE CAREER",
                RetroPalette.Normal($"DELETE THE SAVED CAREER \"{Fit(slot.Name, 40).ToUpperInvariant()}\"?"),
                RetroPalette.Normal("THIS CANNOT BE UNDONE."),
                string.Empty,
                RetroPalette.Bright("DELETE IT?  Y / N")));
            ConsoleKeyInfo key = _keys.ReadKey();
            switch (char.ToUpperInvariant(key.KeyChar))
            {
                case 'Y':
                    return true;
                case 'N':
                    return false;
            }

            if (key.Key == ConsoleKey.Escape)
            {
                return false;
            }
        }
    }

    /// <summary>
    /// The load screen. Returns the slot to load, or null to go back to the
    /// menu, which also happens once the last save is deleted.
    /// </summary>
    private SaveSlotInfo? PickSlot(
        List<SaveSlotInfo> slots,
        Action<SaveSlotInfo>? deleteSlot,
        State state,
        Action<IRenderable> show)
    {
        const int Visible = 12;
        const int RowWidth = 66;
        string keys = deleteSlot is null
            ? "ENTER LOAD    ESC BACK"
            : "ENTER LOAD    D DELETE    ESC BACK";
        int index = 0;
        string? message = null;
        while (true)
        {
            int first = Math.Clamp(index - Visible / 2, 0, Math.Max(0, slots.Count - Visible));
            var lines = new List<string>
            {
                RetroPalette.Dim($"   {"CAREER",-26}{"PROGRESS",-16}SAVED".PadRight(RowWidth)),
            };
            for (int row = first; row < Math.Min(slots.Count, first + Visible); row++)
            {
                // Rows share one width so their columns line up once centered.
                string text = $" {(row == index ? ">" : " ")} {DescribeSlot(slots[row])}".PadRight(RowWidth);
                lines.Add(row == index
                    ? RetroPalette.Selected(text)
                    : slots[row].IsReadable ? RetroPalette.Normal(text) : RetroPalette.Dim(text));
            }

            lines.Add(message is null ? string.Empty : RetroPalette.Bright(message));
            lines.Add(RetroPalette.Dim(keys));
            show(Screen("LOAD CAREER", lines.ToArray()));

            ConsoleKeyInfo key = _keys.ReadKey();
            message = null;
            switch (key.Key)
            {
                case ConsoleKey.D or ConsoleKey.Delete when deleteSlot is not null:
                    SaveSlotInfo doomed = slots[index];
                    if (!ConfirmDelete(doomed, show))
                    {
                        break;
                    }

                    try
                    {
                        deleteSlot(doomed);
                    }
                    catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                    {
                        message = "COULD NOT DELETE THAT SAVE";
                        break;
                    }

                    slots.RemoveAt(index);
                    message = $"DELETED \"{Fit(doomed.Name, 40).ToUpperInvariant()}\"";
                    if (slots.Count == 0)
                    {
                        state.Message = message;
                        return null;
                    }

                    index = Math.Min(index, slots.Count - 1);
                    break;
                case ConsoleKey.UpArrow:
                    index = (index + slots.Count - 1) % slots.Count;
                    break;
                case ConsoleKey.DownArrow:
                    index = (index + 1) % slots.Count;
                    break;
                case ConsoleKey.Escape:
                    return null;
                case ConsoleKey.Enter when slots[index].IsReadable:
                    return slots[index];
            }
        }
    }

    public static string DescribeSlot(SaveSlotInfo slot)
    {
        string name = Fit(slot.Name, 24);
        if (!slot.IsReadable)
        {
            return $"{name,-24}  {"DAMAGED SAVE",-16}";
        }

        string progress = slot.Round is int round && slot.RoundCount is int count
            ? $"ROUND {round}/{count}"
            : slot.Phase switch
            {
                GamePhase.TeamCreation or GamePhase.Management => "PRE-SEASON",
                null => "--",
                _ => slot.Phase.ToString()!.ToUpperInvariant()
            };
        string saved = slot.SavedAtUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
        return $"{name,-24}  {progress,-16}{saved}";
    }

    private IRenderable Screen(string title, params string[] lines)
    {
        var rows = new List<IRenderable>
        {
            new FigletText("PADDOCK").Color(RetroPalette.AmberDim).Centered(),
            Centered(RetroPalette.Bright(title)),
            new Text(string.Empty)
        };
        // An empty Markup renders no line at all, so blanks need a space.
        rows.AddRange(lines.Select(line => Centered(line.Length == 0 ? " " : line)));
        return new Rows(rows);
    }

    private Panel Frame(IRenderable body)
    {
        int width = Math.Clamp(_console.Profile.Width, 20, GameWindow.Width);
        int height = Math.Clamp(_console.Profile.Height, 10, GameWindow.Height);
        int above = Math.Max(0, (height - ContentHeight) / 2);
        return new Panel(new Padder(body, new Padding(0, above, 0, 0)))
        {
            Border = BoxBorder.Double,
            BorderStyle = new Style(RetroPalette.Amber),
            Width = width,
            Height = height,
            Expand = true
        };
    }

    private static IRenderable Lights(int lightsOn)
    {
        // Two rows of five lamps, like a start gantry, coming on one at a
        // time: red, red, amber, amber, then green.
        string Lamp(int light) => light > lightsOn
            ? RetroPalette.Dim("░░░░")
            : light == LightCount ? RetroPalette.StartLightGreen("████")
            : light >= LightCount - 2 ? RetroPalette.Bright("████")
            : RetroPalette.StartLightRed("████");
        string row = string.Join("   ", Enumerable.Range(1, LightCount).Select(Lamp));
        return new Rows(Centered(row), Centered(row));
    }

    private static IRenderable Centered(string markup) => new Markup(markup).Centered();

    private string VersionLine() => $"VERSION {_version}   ·   UP/DOWN + ENTER";

    private static string Typed(string text, int characters) =>
        characters >= text.Length ? text : text[..characters];

    private static bool IsNameCharacter(char character) =>
        char.IsLetterOrDigit(character) || character is ' ' or '-' or '\'' or '.' or '&';

    private static string Fit(string text, int width) =>
        text.Length <= width ? text : text[..(width - 3)] + "...";
}
