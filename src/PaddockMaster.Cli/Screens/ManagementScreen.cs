using System.Diagnostics;
using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Cli.Title;
using PaddockMaster.Core;
using Spectre.Console;
using Spectre.Console.Rendering;

namespace PaddockMaster.Cli.Screens;

public enum StatusKind
{
    Info,
    Good,
    Warning,
    Bad
}

/// <summary>How a menu item is coloured, so kinds of option are easy to tell apart.</summary>
public enum MenuKind
{
    /// <summary>Screens to look at: view, calendar, help.</summary>
    Info,

    /// <summary>Team decisions: R&amp;D, facilities, drivers, money.</summary>
    Action,

    /// <summary>Moves the season on: start season, race, practice.</summary>
    Race,

    /// <summary>Save, exit and going back.</summary>
    System
}

/// <summary>
/// A home menu item. The first <see cref="MenuKind.Race"/> item is the main
/// action, drawn on a green bar with <paramref name="Detail"/>; the rest sit
/// in columns by <paramref name="Group"/> (by kind when there is none).
/// A <paramref name="Locked"/> item is shown dimmed and says why instead of opening.
/// A <paramref name="Badge"/> is a short highlighted note after the label, such as an unread count.
/// </summary>
public sealed record MenuItem(
    string Label,
    MenuKind Kind = MenuKind.Action,
    string? Group = null,
    string? Detail = null,
    string? Locked = null,
    string? Badge = null);

/// <summary>
/// The management game screen: one fixed frame the size of the terminal that
/// is redrawn in place. Menus, choices, number entry and pages all happen
/// inside the frame, and results show on a status line instead of scrolling.
/// </summary>
public sealed class ManagementScreen
{
    private const int TypewriterDelayMs = 12;

    /// <summary>The news ticker moves one column this often.</summary>
    private const int TickerStepMs = 150;
    private readonly Func<TimeSpan> _clock;
    private bool _tickerOn;
    private readonly IAnsiConsole _console;
    private readonly IKeyReader _keys;
    private readonly Theme _theme;
    private readonly DashboardRenderer _dashboard;
    private readonly Func<GameSnapshot> _snapshot;
    private readonly bool _animate;
    private readonly Action<TimeSpan> _sleep;
    private string? _status;
    private StatusKind _statusKind;
    private bool _statusTyped = true;
    private string? _lastHomeChoice;
    private string _activeScreen = string.Empty;

    /// <summary>Rows the first-session tutorial card takes at the foot of the frame.</summary>
    public const int TutorialCardRows = 4;

    public ManagementScreen(
        IAnsiConsole console,
        IKeyReader keys,
        Theme theme,
        Func<GameSnapshot> snapshot,
        bool animate = true,
        Action<TimeSpan>? sleep = null,
        Func<TimeSpan>? clock = null)
    {
        Stopwatch stopwatch = Stopwatch.StartNew();
        _clock = clock ?? (() => stopwatch.Elapsed);
        _console = console;
        _keys = keys;
        _theme = theme;
        _snapshot = snapshot;
        _animate = animate;
        _sleep = sleep ?? Thread.Sleep;
        _dashboard = new DashboardRenderer(theme, console);
    }

    public string? Status => _status;

    private int Width => Math.Clamp(_console.Profile.Width, 40, 160);

    // One line short of the terminal so drawing the frame never scrolls it.
    private int Height => Math.Clamp(_console.Profile.Height - 1, 16, 60);

    private int InnerWidth => Width - 4;

    private int BodyHeight => Height - 2 - 3;

    /// <summary>The window has no room for a long line of key hints.</summary>
    public bool IsNarrow => InnerWidth < 110;

    /// <summary>Lines the body of a framed page can show, less the tutorial card when one is up.</summary>
    public int BodyRows => BodyHeight - CardRows(_activeScreen);

    /// <summary>
    /// The first-session tutorial's card for a screen, by its title; null for
    /// none. The card sits at the foot of the frame in place of the key hints.
    /// </summary>
    public Func<string, FirstSessionTip?>? Tutorial { get; set; }

    private int CardRows(string screen) => Tutorial?.Invoke(screen) is null ? 0 : TutorialCardRows - 1;

    public void SetStatus(string text, StatusKind kind = StatusKind.Info)
    {
        _status = text;
        _statusKind = kind;
        _statusTyped = !_animate;
    }

    public void ClearStatus()
    {
        _status = null;
        _statusTyped = true;
    }

    /// <summary>Draws the home screen once, for output that is not a terminal.</summary>
    public void RenderStatic(IReadOnlyList<MenuItem> items)
    {
        _console.Write(HomeFrame(items, 0, _status));
    }

    /// <summary>The home screen: team summary and the action menu. Returns the chosen label.</summary>
    public string Home(IReadOnlyList<MenuItem> items, Func<ConsoleKeyInfo, string?>? hotkeys = null)
    {
        _activeScreen = "TEAM HQ";
        HomeLayout layout = HomeLayout.From(items);
        int remembered = items.ToList().FindIndex(item => item.Label == _lastHomeChoice);
        int selected = remembered >= 0 ? remembered : layout.Primary ?? 0;
        string? chosen = null;
        _tickerOn = true;
        Run(() => HomeFrame(items, selected, _status), context =>
        {
            TypeStatus(context, typed => HomeFrame(items, selected, typed));
            while (chosen is null)
            {
                ConsoleKeyInfo key = WaitKey(context, () => HomeFrame(items, selected, _status));
                switch (key.Key)
                {
                    case ConsoleKey.UpArrow:
                        selected = layout.Up(selected);
                        break;
                    case ConsoleKey.DownArrow:
                        selected = layout.Down(selected);
                        break;
                    case ConsoleKey.LeftArrow:
                        selected = layout.Side(selected, -1);
                        break;
                    case ConsoleKey.RightArrow:
                    case ConsoleKey.Tab:
                        selected = layout.Side(selected, 1);
                        break;
                    case ConsoleKey.Enter when items[selected].Locked is string reason:
                        SetStatus(reason, StatusKind.Warning);
                        break;
                    case ConsoleKey.Enter:
                        chosen = items[selected].Label;
                        break;
                    case ConsoleKey.Escape when hotkeys?.Invoke(key) is string escape:
                        chosen = escape;
                        break;
                    case ConsoleKey.Escape:
                        selected = Math.Max(0, items.ToList().FindIndex(item => item.Label == "Exit"));
                        break;
                    default:
                        if (hotkeys?.Invoke(key) is string label)
                        {
                            chosen = label;
                        }
                        else if (key.KeyChar == '?' && items.Any(item => item.Label == "Help"))
                        {
                            chosen = "Help";
                        }

                        break;
                }

                context.UpdateTarget(HomeFrame(items, selected, _status));
            }
        });

        _tickerOn = false;
        _lastHomeChoice = chosen;
        ClearStatus();
        return chosen!;
    }

    /// <summary>A pick list inside the frame. Returns the index, or null on Esc.</summary>
    public int? Choose(
        string title,
        IReadOnlyList<string> options,
        int initial = 0,
        string? detail = null)
    {
        if (options.Count == 0)
        {
            return null;
        }

        int selected = Math.Clamp(initial, 0, options.Count - 1);
        int? result = null;
        bool done = false;
        Run(() => ChooseFrame(title, options, selected, detail), context =>
        {
            while (!done)
            {
                ConsoleKeyInfo key = WaitKey(context, () => ChooseFrame(title, options, selected, detail));
                switch (key.Key)
                {
                    case ConsoleKey.UpArrow:
                        selected = (selected + options.Count - 1) % options.Count;
                        break;
                    case ConsoleKey.DownArrow:
                        selected = (selected + 1) % options.Count;
                        break;
                    case ConsoleKey.Enter:
                        result = selected;
                        done = true;
                        break;
                    case ConsoleKey.Escape:
                    case ConsoleKey.Backspace:
                        done = true;
                        break;
                }

                context.UpdateTarget(ChooseFrame(title, options, selected, detail));
            }
        });

        return result;
    }

    /// <summary>
    /// A custom screen with a selectable row. Up/Down move the selection;
    /// Enter, and any key <paramref name="handles"/> accepts, return it with
    /// the selection. Esc returns null. <paramref name="body"/> draws the
    /// body lines for a selection and the inner width.
    /// <paramref name="shown"/> hears of each selection just before it is drawn.
    /// </summary>
    public (ConsoleKeyInfo Key, int Selected)? Browse(
        string title,
        int count,
        int selected,
        Func<int, int, IReadOnlyList<string>> body,
        string hints,
        Func<ConsoleKeyInfo, bool>? handles = null,
        Func<int, string?>? advice = null,
        Action<int>? shown = null)
    {
        selected = Math.Clamp(selected, 0, Math.Max(0, count - 1));
        _activeScreen = title.ToUpperInvariant();
        (ConsoleKeyInfo, int)? result = null;
        bool done = false;
        IRenderable Frame(string? status) => this.Frame(
            title.ToUpperInvariant(),
            new List<IRenderable> { new Markup(string.Join(Environment.NewLine, body(selected, InnerWidth))) },
            status ?? WholeSentences(advice?.Invoke(selected), InnerWidth),
            hints);
        shown?.Invoke(selected);
        Run(() => Frame(_status), context =>
        {
            TypeStatus(context, Frame);
            while (!done)
            {
                ConsoleKeyInfo key = WaitKey(context, () => Frame(_status));
                switch (key.Key)
                {
                    case ConsoleKey.UpArrow when count > 0:
                        selected = (selected + count - 1) % count;
                        shown?.Invoke(selected);
                        ClearStatus();
                        break;
                    case ConsoleKey.DownArrow when count > 0:
                        selected = (selected + 1) % count;
                        shown?.Invoke(selected);
                        ClearStatus();
                        break;
                    case ConsoleKey.Escape:
                    case ConsoleKey.Backspace:
                        done = true;
                        break;
                    case ConsoleKey.Enter:
                        result = (key, selected);
                        done = true;
                        break;
                    default:
                        if (handles?.Invoke(key) == true)
                        {
                            result = (key, selected);
                            done = true;
                        }

                        break;
                }

                context.UpdateTarget(Frame(_status));
            }
        });

        ClearStatus();
        return result;
    }

    /// <summary>Whole-number entry inside the frame. Returns null on Esc.</summary>
    public int? AskNumber(
        string title,
        string label,
        int minimum,
        int maximum,
        int? defaultValue = null,
        string? detail = null)
    {
        string buffer = string.Empty;
        string? error = null;
        int? result = null;
        bool done = false;
        IRenderable Frame() => NumberFrame(title, label, buffer, minimum, maximum, defaultValue, detail, error);
        Run(Frame, context =>
        {
            while (!done)
            {
                ConsoleKeyInfo key = WaitKey(context, Frame);
                if (key.Key == ConsoleKey.Escape)
                {
                    done = true;
                }
                else if (key.Key == ConsoleKey.Backspace)
                {
                    buffer = buffer.Length > 0 ? buffer[..^1] : buffer;
                    error = null;
                }
                else if (key.Key == ConsoleKey.Enter)
                {
                    if (buffer.Length == 0 && defaultValue is int fallback)
                    {
                        result = fallback;
                        done = true;
                    }
                    else if (int.TryParse(buffer, out int value) && value >= minimum && value <= maximum)
                    {
                        result = value;
                        done = true;
                    }
                    else
                    {
                        error = $"Enter a whole number from {minimum} to {maximum}.";
                    }
                }
                else if (char.IsDigit(key.KeyChar) && buffer.Length < 9)
                {
                    buffer += key.KeyChar;
                    error = null;
                }

                context.UpdateTarget(Frame());
            }
        });

        return result;
    }

    public enum PageExit
    {
        Close,
        Previous,
        Next
    }

    /// <summary>
    /// A scrollable page. Up/Down/PageUp/PageDown scroll; with
    /// <paramref name="canPage"/>, Left/Right ask for the previous or next page.
    /// </summary>
    public PageExit ShowPage(string title, IRenderable content, bool canPage = false)
    {
        int offset = 0;
        PageExit? exit = null;
        _activeScreen = title.ToUpperInvariant();
        int total = Viewport.CountLines(_console, content, InnerWidth);
        Run(() => PageFrame(title, content, offset, total, canPage), context =>
        {
            TypeStatus(context, typed => PageFrame(title, content, offset, total, canPage, typed));
            while (exit is null)
            {
                int page = Math.Max(1, BodyRows);
                int maxOffset = Math.Max(0, total - page);
                ConsoleKeyInfo key = WaitKey(context, () => PageFrame(title, content, offset, total, canPage));
                switch (key.Key)
                {
                    case ConsoleKey.UpArrow:
                        offset = Math.Max(0, offset - 1);
                        break;
                    case ConsoleKey.DownArrow:
                        offset = Math.Min(maxOffset, offset + 1);
                        break;
                    case ConsoleKey.PageUp:
                        offset = Math.Max(0, offset - page);
                        break;
                    case ConsoleKey.PageDown:
                    case ConsoleKey.Spacebar:
                        offset = Math.Min(maxOffset, offset + page);
                        break;
                    case ConsoleKey.Home:
                        offset = 0;
                        break;
                    case ConsoleKey.End:
                        offset = maxOffset;
                        break;
                    case ConsoleKey.LeftArrow when canPage:
                        exit = PageExit.Previous;
                        break;
                    case ConsoleKey.RightArrow when canPage:
                        exit = PageExit.Next;
                        break;
                    case ConsoleKey.Escape:
                    case ConsoleKey.Enter:
                    case ConsoleKey.Backspace:
                        exit = PageExit.Close;
                        break;
                }

                context.UpdateTarget(PageFrame(title, content, offset, total, canPage));
            }
        });

        ClearStatus();
        return exit!.Value;
    }

    /// <summary>Dashboard sections as pages; Left/Right move between sections.</summary>
    public void ShowSection(DashboardSection section)
    {
        DashboardSection[] sections = Enum.GetValues<DashboardSection>();
        while (true)
        {
            IRenderable content = _dashboard.Build(_snapshot(), section, includeHeader: false);
            PageExit exit = ShowPage(DashboardRenderer.GetSectionTitle(section), content, canPage: true);
            if (exit == PageExit.Close)
            {
                return;
            }

            int index = Array.IndexOf(sections, section);
            int step = exit == PageExit.Next ? 1 : -1;
            section = sections[(index + step + sections.Length) % sections.Length];
        }
    }

    // ---- Frames -------------------------------------------------------

    private IRenderable HomeFrame(IReadOnlyList<MenuItem> items, int selected, string? status)
    {
        GameSnapshot snapshot = _snapshot();
        var lines = new List<string>(new HomeRenderer(_theme).Dashboard(snapshot, InnerWidth));
        bool card = Tutorial?.Invoke("TEAM HQ") is not null;
        if (card)
        {
            // Make room for the tutorial card: the divider rules go, so the
            // whole menu stays on screen at 80x24.
            lines.RemoveAll(IsRule);
        }

        string? advice = string.IsNullOrEmpty(status) ? HomeRenderer.Advice(snapshot) : null;
        if (card && !string.IsNullOrEmpty(advice ?? status))
        {
            // A message needs the card's spare row: the championship line gives way.
            lines.RemoveAll(line => Markup.Remove(line).TrimStart().StartsWith("CHAMPIONSHIP", StringComparison.Ordinal));
        }

        string? ticker = card ? null : Ticker(snapshot);
        List<string> menu = MenuLines(items, selected).ToList();
        if (!card)
        {
            // The menu is never cut off: the divider rules give way first, the lowest one before the top one.
            int room = BodyHeight - (ticker is null ? 0 : 1);
            while (lines.Count + menu.Count > room && lines.FindLastIndex(IsRule) is >= 0 and int rule)
            {
                lines.RemoveAt(rule);
            }
        }

        // A taller window fills the space above the menu with the next track, the car and the tables.
        int spare = BodyRows - (ticker is null ? 0 : 1) - lines.Count - menu.Count;
        lines.AddRange(new HomeRenderer(_theme).Extras(snapshot, InnerWidth, spare));
        lines.AddRange(menu);

        // With nothing else to say, the status line explains the item under the cursor.
        MenuItem item = items[selected];
        if (!card && string.IsNullOrEmpty(status))
        {
            if (item.Locked is string reason)
            {
                (advice, status) = (null, reason);
            }
            else if (advice is null && item.Detail is string detail && HomeLayout.From(items).Primary != selected)
            {
                return Frame(
                    "TEAM HQ",
                    new List<IRenderable> { new Markup(string.Join(Environment.NewLine, lines)) },
                    $"{item.Label}: {detail}",
                    "ARROWS move  ENTER select  ? help",
                    ticker,
                    StatusKind.Info);
            }
        }

        return Frame(
            "TEAM HQ",
            new List<IRenderable> { new Markup(string.Join(Environment.NewLine, lines)) },
            advice ?? status,
            "ARROWS move  ENTER select  ? help",
            ticker,
            advice is null ? null : StatusKind.Warning);
    }

    /// <summary>A line of the dashboard that only divides.</summary>
    private static bool IsRule(string line) =>
        Markup.Remove(line).Trim() is { Length: > 0 } text && text.All(character => character is '─' or '-');

    private IRenderable ChooseFrame(string title, IReadOnlyList<string> options, int selected, string? detail)
    {
        var parts = new List<IRenderable>();
        AddStrip(parts, _snapshot());
        parts.Add(new Markup(_theme.Header(title.ToUpperInvariant())));
        int used = StripLines() + 1;
        if (!string.IsNullOrWhiteSpace(detail))
        {
            parts.Add(new Markup(Markup.Escape(detail)));
            used += Viewport.CountLines(_console, new Markup(Markup.Escape(detail)), InnerWidth);
        }

        int room = Math.Max(1, BodyHeight - used - 1);
        int first = Math.Clamp(selected - room + 1, 0, Math.Max(0, options.Count - room));
        var lines = new List<string>();
        for (int index = first; index < Math.Min(options.Count, first + room); index++)
        {
            string label = Fit(options[index], InnerWidth - 4);
            lines.Add(index == selected
                ? _theme.Selected($" > {label} ")
                : $"   {Markup.Escape(label)}");
        }

        if (first + room < options.Count)
        {
            lines.Add(_theme.Muted($"   {(_theme.Ascii ? "v" : "▼")} {options.Count - first - room} more"));
        }

        parts.Add(new Markup(string.Join(Environment.NewLine, lines)));
        return Frame(title.ToUpperInvariant(), parts, _status, "UP/DOWN choose  ENTER select  ESC back");
    }

    private IRenderable NumberFrame(
        string title,
        string label,
        string buffer,
        int minimum,
        int maximum,
        int? defaultValue,
        string? detail,
        string? error)
    {
        var parts = new List<IRenderable>();
        AddStrip(parts, _snapshot());
        parts.Add(new Markup(_theme.Header(title.ToUpperInvariant())));
        if (!string.IsNullOrWhiteSpace(detail))
        {
            parts.Add(new Markup(Markup.Escape(detail)));
        }

        parts.Add(new Markup(" "));
        parts.Add(new Markup(Markup.Escape(label)));
        parts.Add(new Markup($"{_theme.Header(" > ")}{Markup.Escape(buffer)}{_theme.Header("_")}"));
        string range = $"{minimum} to {maximum}" +
            (defaultValue is int value ? $", or Enter for {value}" : string.Empty);
        parts.Add(new Markup(_theme.Muted(range)));
        if (error is not null)
        {
            parts.Add(new Markup(_theme.Warning(error)));
        }

        return Frame(title.ToUpperInvariant(), parts, _status, "TYPE digits  ENTER confirm  ESC cancel");
    }

    private IRenderable PageFrame(
        string title,
        IRenderable content,
        int offset,
        int total,
        bool canPage,
        string? status = null)
    {
        string position = total > BodyRows
            ? $"  {offset + 1}-{Math.Min(total, offset + BodyRows)}/{total}"
            : string.Empty;
        string hints = (total > BodyRows ? "UP/DOWN scroll  " : string.Empty) +
            (canPage ? "LEFT/RIGHT screens  " : string.Empty) + "ESC back" + position;
        return Frame(
            title.ToUpperInvariant(),
            new List<IRenderable> { new Viewport(content, offset, BodyRows) },
            status ?? _status,
            hints);
    }

    private IRenderable Frame(
        string screen,
        List<IRenderable> parts,
        string? status,
        string hints,
        string? ticker = null,
        StatusKind? statusKind = null)
    {
        FirstSessionTip? tip = Tutorial?.Invoke(screen);
        // With no message, the card takes the status row too.
        bool quiet = tip is not null && string.IsNullOrEmpty(status);
        var rows = new List<IRenderable>
        {
            TopBar(screen),
            new Viewport(new Rows(parts), 0, BodyHeight - (ticker is null ? 0 : 1) - CardRows(screen) + (quiet ? 1 : 0))
        };
        if (tip is null)
        {
            rows.Add(new Markup(StatusMarkup(status, statusKind)));
            rows.Add(new Markup(_theme.Muted(Fit(hints, InnerWidth))));
        }
        else
        {
            // The card replaces the key hints: its last line says what to press.
            rows.AddRange(TutorialCardLines(tip).Take(3).Select(line => new Markup(line)));
            if (!quiet)
            {
                rows.Add(new Markup(StatusMarkup(status, statusKind)));
            }

            rows.Add(new Markup(TutorialCardLines(tip)[3]));
        }

        if (ticker is not null)
        {
            rows.Add(new Markup(ticker));
        }

        var panel = new Panel(new Rows(rows))
        {
            Border = _theme.FrameBorder,
            BorderStyle = new Style(_theme.NoColor ? Color.Default : RetroPalette.Amber),
            Expand = true,
            Width = Width,
            Height = Height,
            Padding = new Padding(1, 0, 1, 0)
        };
        return new AmberTint(panel, enabled: !_theme.NoColor);
    }

    /// <summary>The tutorial card: a heading rule, two lines of text, then the key to press.</summary>
    public IReadOnlyList<string> TutorialCardLines(FirstSessionTip tip)
    {
        char rule = _theme.Ascii ? '-' : '─';
        string separator = _theme.Ascii ? " - " : " · ";
        string heading = $" TUTORIAL {tip.Step} OF {FirstSessionTutorial.StepCount}{separator}{tip.Title} ";
        int fill = Math.Max(0, InnerWidth - 2 - heading.Length);
        var lines = new List<string>
        {
            _theme.Muted(rule + " ") + _theme.TutorialHeading(Fit(heading, InnerWidth - 2)) + _theme.Muted(new string(rule, fill))
        };
        foreach (string line in tip.Lines.Take(2).Concat(Enumerable.Repeat(string.Empty, 2)).Take(2))
        {
            lines.Add(RaceDisplay.Tutorial.TutorialCard.Highlight(_theme, line, InnerWidth, Markup.Escape));
        }

        string arrow = _theme.Ascii ? "> " : "▶ ";
        lines.Add(_theme.Good(arrow) + RaceDisplay.Tutorial.TutorialCard.Highlight(_theme, tip.Task, InnerWidth - 2, _theme.Good));
        return lines;
    }

    private IRenderable TopBar(string screen)
    {
        GameSnapshot snapshot = _snapshot();
        string separator = _theme.Ascii ? " | " : " · ";
        string left = "PADDOCK MASTER" + separator + screen;
        string right = snapshot.Team is null
            ? string.Empty
            : $"{snapshot.Team.Name}{separator}{snapshot.Team.Budget:C0}";
        int gap = InnerWidth - left.Length - right.Length;
        if (gap < 2)
        {
            right = Fit(right, Math.Max(0, InnerWidth - left.Length - 2));
            gap = Math.Max(1, InnerWidth - left.Length - right.Length);
        }

        return new Markup(
            _theme.Header(Fit(left, InnerWidth)) + new string(' ', gap) + _theme.Section(right));
    }

    /// <summary>
    /// The news ticker: the latest team news, newest first, scrolling right
    /// to left when it is wider than the screen. Null when there is no news.
    /// </summary>
    private string? Ticker(GameSnapshot snapshot)
    {
        NewsItem[] items = (snapshot.News ?? Array.Empty<NewsItem>()).Reverse().Take(8).ToArray();
        if (items.Length == 0)
        {
            return null;
        }

        string label = _theme.Ascii ? "NEWS > " : "NEWS ▸ ";
        string separator = _theme.Ascii ? "   *   " : "   ◆   ";
        var text = new System.Text.StringBuilder();
        var styles = new List<Func<string, string>>();
        void Add(string value, Func<string, string> style)
        {
            text.Append(value);
            styles.AddRange(Enumerable.Repeat(style, value.Length));
        }

        foreach (NewsItem item in items)
        {
            string tag = item.Kind switch
            {
                NewsKind.Result => "RESULT",
                NewsKind.Upgrade => "UPGRADE",
                NewsKind.Facility => "FACILITY",
                NewsKind.Parts => "PARTS",
                NewsKind.Team => "TEAM",
                _ => "RIVALS"
            };
            Add((item.Round > 0 ? $"R{item.Round} " : string.Empty) + tag + " ", _theme.Header);
            Add(item.Text, item.Kind switch
            {
                NewsKind.Result => _theme.Good,
                NewsKind.Parts when item.Text.Contains("down to", StringComparison.Ordinal) => _theme.Warning,
                NewsKind.Rival => _theme.Muted,
                _ => Markup.Escape
            });
            Add(separator, _theme.Muted);
        }

        int width = InnerWidth - label.Length;
        string all = text.ToString();
        int[] window;
        if (all.Length - separator.Length <= width)
        {
            window = Enumerable.Range(0, all.Length - separator.Length).ToArray();
        }
        else
        {
            int start = TickerOffset % all.Length;
            window = Enumerable.Range(0, width).Select(index => (start + index) % all.Length).ToArray();
        }

        var markup = new System.Text.StringBuilder(_theme.Header(label));
        for (int index = 0; index < window.Length;)
        {
            Func<string, string> style = styles[window[index]];
            var run = new System.Text.StringBuilder();
            while (index < window.Length && styles[window[index]] == style)
            {
                run.Append(all[window[index]]);
                index++;
            }

            markup.Append(style(run.ToString()));
        }

        return markup.ToString();
    }

    private int TickerOffset => _animate ? (int)(_clock().TotalMilliseconds / TickerStepMs) : 0;

    private void AddStrip(List<IRenderable> parts, GameSnapshot snapshot)
    {
        if (snapshot.Team is not null && snapshot.Calendar is not null)
        {
            foreach (string line in new CalendarRenderer(_theme, _console).BuildStrip(snapshot.Calendar))
            {
                parts.Add(new Markup(line));
            }

            parts.Add(Divider());
        }
    }

    private int StripLines()
    {
        GameSnapshot snapshot = _snapshot();
        return snapshot.Team is not null && snapshot.Calendar is not null ? 3 : 0;
    }

    private IRenderable Divider()
    {
        return new Markup(_theme.Muted(new string(_theme.Ascii ? '-' : '─', InnerWidth)));
    }

    private IEnumerable<string> MenuLines(IReadOnlyList<MenuItem> items, int selected)
    {
        HomeLayout layout = HomeLayout.From(items);
        if (layout.Primary is int primary)
        {
            MenuItem item = items[primary];
            string arrow = _theme.Ascii ? ">" : "▶";
            string text = $" {arrow} {item.Label.ToUpperInvariant()}" +
                (item.Detail is null ? string.Empty : $" · {item.Detail}");
            int width = InnerWidth - 2;
            string bar = Fit(text, width - 8).PadRight(width - 7) + "ENTER  ";
            yield return " " + (primary == selected ? _theme.Primary(bar) : _theme.Good(bar));
        }

        if (layout.Columns.Count == 0)
        {
            yield break;
        }

        // The column headings are the only highlighted text in the menu;
        // every item is plain, and the selected one is the only other colour.
        // A badge is highlighted too: it says something new is waiting.
        int column = InnerWidth / layout.Columns.Count;
        yield return string.Concat(layout.Columns.Select(group =>
            _theme.Header("  " + group.Name) + new string(' ', Math.Max(0, column - group.Name.Length - 2))));
        for (int row = 0; row < layout.Rows; row++)
        {
            yield return string.Concat(layout.Columns.Select(group => row < group.Items.Count
                ? MenuCell(items, group.Items[row], selected, column)
                : new string(' ', column)));
        }
    }

    private string MenuCell(IReadOnlyList<MenuItem> items, int index, int selected, int width)
    {
        string badge = items[index].Badge is string note ? " " + note : string.Empty;
        string label = Fit(items[index].Label, width - 4 - badge.Length);
        if (index == selected)
        {
            return _theme.Selected($" > {label}{badge}".PadRight(width - 1)) + " ";
        }

        string marker = items[index].Locked is null ? " " : _theme.Ascii ? "x" : "×";
        return Markup.Escape($" {marker} {label}") + _theme.Header(badge) +
            new string(' ', Math.Max(0, width - label.Length - badge.Length - 3));
    }

    /// <summary>Advice cut after the last sentence that fits, so a narrow window never shows half a sentence.</summary>
    private static string? WholeSentences(string? text, int width)
    {
        if (text is null || text.Length <= width)
        {
            return text;
        }

        int end = text.LastIndexOf(". ", width - 1, StringComparison.Ordinal);
        return end < 0 ? text : text[..(end + 1)];
    }

    private string StatusMarkup(string? status, StatusKind? kind = null)
    {
        if (string.IsNullOrEmpty(status))
        {
            return " ";
        }

        string text = Fit(status, InnerWidth);
        return (kind ?? _statusKind) switch
        {
            StatusKind.Good => _theme.Good(text),
            StatusKind.Warning => _theme.Warning(text),
            StatusKind.Bad => _theme.Bad(text),
            _ => _theme.Header(text)
        };
    }

    // ---- Loop helpers -------------------------------------------------

    private void Run(Func<IRenderable> frame, Action<LiveDisplayContext> loop)
    {
        _console.Clear(true);
        _console.Live(frame()).Start(context =>
        {
            // Live draws nothing until the first refresh; draw now, not after a key.
            context.Refresh();
            loop(context);
        });
    }

    /// <summary>Types the status line out letter by letter; any key finishes it.</summary>
    private void TypeStatus(LiveDisplayContext context, Func<string?, IRenderable> frame)
    {
        if (_statusTyped || string.IsNullOrEmpty(_status))
        {
            _statusTyped = true;
            return;
        }

        string text = Fit(_status, InnerWidth);
        for (int length = 1; length < text.Length && !_keys.KeyAvailable; length++)
        {
            context.UpdateTarget(frame(text[..length]));
            _sleep(TimeSpan.FromMilliseconds(TypewriterDelayMs));
        }

        _statusTyped = true;
        context.UpdateTarget(frame(_status));
    }

    /// <summary>Waits for a key, redrawing if the terminal is resized meanwhile.</summary>
    private ConsoleKeyInfo WaitKey(LiveDisplayContext context, Func<IRenderable> frame)
    {
        (int, int) size = (_console.Profile.Width, _console.Profile.Height);
        int tick = TickerOffset;
        while (!_keys.KeyAvailable)
        {
            _sleep(TimeSpan.FromMilliseconds(40));
            if (_tickerOn && TickerOffset != tick)
            {
                tick = TickerOffset;
                context.UpdateTarget(frame());
            }

            (int, int) now = (_console.Profile.Width, _console.Profile.Height);
            if (now != size)
            {
                size = now;
                _console.Clear(true);
                context.UpdateTarget(frame());
            }
        }

        return _keys.ReadKey();
    }

    private string Fit(string text, int width)
    {
        if (width <= 0)
        {
            return string.Empty;
        }

        return text.Length <= width
            ? text
            : text[..Math.Max(0, width - 1)] + (_theme.Ascii ? "." : "…");
    }
}
