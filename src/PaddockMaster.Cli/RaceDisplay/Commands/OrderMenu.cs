using PaddockMaster.Cli.Screens;
using PaddockMaster.Core;

namespace PaddockMaster.Cli.RaceDisplay.Commands;

/// <summary>
/// One choice in the order menu. It sends <see cref="Order"/>, in the words
/// <see cref="CommandParser"/> reads, opens a further list, or shows a <see cref="Note"/>
/// saying why there is nothing to choose.
/// </summary>
public sealed record OrderMenuItem(string Label, string? Order = null, OrderMenuLevel? Opens = null, string? Note = null);

/// <summary>
/// A list of choices. <see cref="Start"/> is the item the marker begins on.
/// Up and Down count from <see cref="MinCount"/> to <see cref="MaxCount"/>,
/// for the lap of a pit stop or the length of a run.
/// </summary>
public sealed record OrderMenuLevel(
    string Title,
    IReadOnlyList<OrderMenuItem> Items,
    int Start = 0,
    int MinCount = 0,
    int MaxCount = 0);

/// <summary>
/// The menu as it is drawn on the order line; <see cref="Counts"/> is whether Up and Down change the
/// number in the title, <see cref="Count"/> that number, and <see cref="List"/> the choice that opened this list, null for the first one.
/// </summary>
public sealed record OrderMenuView(string Title, IReadOnlyList<string> Items, int Selected, bool Counts, string? List = null, int Count = 0);

/// <summary>What a key did: an order to send, a note to show, or only a move.</summary>
public sealed record OrderMenuResult(string? Order = null, string? Note = null);

/// <summary>
/// The menu Enter opens on the order line: the one way to give an order, apart
/// from the few keys that act at once. The arrows choose, Enter picks and Esc
/// steps back. The lists are built again for every
/// frame from what the screen shows, by a function of the lap count.
/// </summary>
public sealed class OrderMenu
{
    private string? _open;
    private int _index;
    private int _count;
    private IReadOnlyList<string> _shown = Array.Empty<string>();

    public bool IsOpen { get; private set; }

    public void Open()
    {
        IsOpen = true;
        ToRoot(0);
    }

    public void Close() => IsOpen = false;

    /// <summary>Back to the first list, as when the other car is picked.</summary>
    public void Reset() => ToRoot(0);

    /// <summary>The menu to draw, or null when it is closed.</summary>
    public OrderMenuView? View(Func<int, OrderMenuLevel> build)
    {
        if (!IsOpen)
        {
            return null;
        }

        OrderMenuLevel level = Current(build);
        string[] labels = level.Items.Select(item => item.Label).ToArray();
        if (_open is not null && !labels.SequenceEqual(_shown))
        {
            // The choices changed under the marker, for example because the
            // engineer now asks something else: Enter must not pick unseen.
            ToRoot(IndexOf(build(0), _open));
            level = Current(build);
            labels = level.Items.Select(item => item.Label).ToArray();
        }

        _shown = labels;
        _index = Math.Clamp(_index, 0, Math.Max(0, labels.Length - 1));
        return new OrderMenuView(level.Title, labels, _index, level.MaxCount > level.MinCount, _open, Math.Max(level.MinCount, _count));
    }

    /// <summary>Handles a menu key; null when the key is not one of the menu's.</summary>
    public OrderMenuResult? Handle(ConsoleKeyInfo key, Func<int, OrderMenuLevel> build)
    {
        if (!IsOpen)
        {
            return null;
        }

        OrderMenuLevel level = Current(build);
        switch (key.Key)
        {
            case ConsoleKey.RightArrow:
                Move(1, level);
                return new OrderMenuResult();
            case ConsoleKey.LeftArrow:
                Move(-1, level);
                return new OrderMenuResult();
            case ConsoleKey.Home or ConsoleKey.End:
                _index = key.Key == ConsoleKey.Home ? 0 : Math.Max(0, level.Items.Count - 1);
                return new OrderMenuResult();
            case ConsoleKey.UpArrow or ConsoleKey.DownArrow:
                bool up = key.Key == ConsoleKey.UpArrow;
                if (level.MaxCount > level.MinCount)
                {
                    _count = Math.Clamp(_count + (up ? 1 : -1), level.MinCount, level.MaxCount);
                }
                else
                {
                    Move(up ? -1 : 1, level);
                }

                return new OrderMenuResult();
            case ConsoleKey.Escape or ConsoleKey.Backspace:
                if (_open is null)
                {
                    Close();
                }
                else
                {
                    ToRoot(IndexOf(build(0), _open));
                }

                return new OrderMenuResult();
            case ConsoleKey.Enter:
                return Pick(level);
            default:
                return null;
        }
    }

    private OrderMenuResult Pick(OrderMenuLevel level)
    {
        OrderMenuItem? item = level.Items.ElementAtOrDefault(_index);
        if (item?.Opens is OrderMenuLevel next)
        {
            _open = item.Label;
            _index = next.Start;
            _count = next.MinCount;
            _shown = next.Items.Select(choice => choice.Label).ToArray();
            return new OrderMenuResult();
        }

        Close();
        return new OrderMenuResult(item?.Order, item?.Note);
    }

    private void Move(int step, OrderMenuLevel level) =>
        _index = level.Items.Count == 0 ? 0 : (_index + step + level.Items.Count) % level.Items.Count;

    private OrderMenuLevel Current(Func<int, OrderMenuLevel> build)
    {
        OrderMenuLevel root = build(_count);
        if (_open is null)
        {
            return root;
        }

        if (root.Items.FirstOrDefault(item => item.Label == _open)?.Opens is OrderMenuLevel level)
        {
            return level;
        }

        // The list is gone, such as the replies once the question is withdrawn.
        ToRoot(IndexOf(root, _open));
        return root;
    }

    private static int IndexOf(OrderMenuLevel root, string label) =>
        Math.Max(0, root.Items.ToList().FindIndex(item => item.Label == label));

    private void ToRoot(int index)
    {
        _open = null;
        _count = 0;
        _index = index;
    }

    /// <summary>The answer to a letter that is no key: orders were typed here once.</summary>
    public const string NoTyping = "Orders are picked, not typed: press ENTER for the menu.";

    // ---- The race --------------------------------------------------------------

    /// <summary>What the race menu holds, for the line that says how to open it.</summary>
    public const string RaceOrders = "pit, pace, battery, fuel, battle, team orders and race speed";

    /// <summary>Every order there is in a race, for the selected car.</summary>
    public static Func<int, OrderMenuLevel> ForRace(RaceView view, int selectedCar, bool pitCalled) => count =>
    {
        OwnCarView? car = view.OwnCars?.FirstOrDefault(own => own.CarNumber == selectedCar);
        RadioMessageView? question = PitWallScreenRenderer.PendingCall(view);
        return new OrderMenuLevel(string.Empty, new[]
        {
            new OrderMenuItem("Pit", Opens: PitLevel(view, count, pitCalled)),
            new OrderMenuItem("Pace", Opens: PaceLevel(car?.PaceMode)),
            new OrderMenuItem("Battery", Opens: BatteryLevel(car?.BatteryDeploymentMode)),
            new OrderMenuItem("Fuel", Opens: FuelLevel(car?.FuelMix)),
            new OrderMenuItem("Battle", Opens: BattleLevel),
            new OrderMenuItem("Team orders", Opens: TeamLevel),
            question is { QuickOptions.Count: > 0 }
                ? new OrderMenuItem("Reply", Opens: ReplyLevel(question))
                : new OrderMenuItem("Reply", Note: "The engineer has no question waiting."),
            new OrderMenuItem("Race", Opens: RaceLevel)
        });
    };

    private static OrderMenuLevel PitLevel(RaceView view, int count, bool pitCalled)
    {
        string when = count == 0 ? "now" : $"in {count}";
        var items = Tyres
            .Select(tyre => new OrderMenuItem(tyre.Label, $"pit {when} {tyre.Word}"))
            .ToList();
        if (pitCalled)
        {
            items.Add(new OrderMenuItem("Cancel stop", "pit cancel"));
        }

        int advised = Array.FindIndex(Tyres, tyre => tyre.Compound == view.Strategy?.NextTyre);
        return new OrderMenuLevel(
            count == 0 ? "PIT THIS LAP" : $"PIT LAP {view.CurrentLap + 1 + count}",
            items,
            Math.Max(0, advised),
            // A stop on the last lap would be served at the flag.
            MaxCount: Math.Max(0, view.TotalLaps - view.CurrentLap - 2));
    }

    private static OrderMenuLevel PaceLevel(string? current) => Modes(
        "PACE",
        current,
        ("Save", "pace conserve", "Conserve"),
        ("Standard", "pace std", "Neutral"),
        ("Push", "pace push", "Push"),
        ("Save tyres", "pace tyresave", "TyreSave"),
        ("Save fuel", "pace fuelsave", "FuelSave"));

    private static OrderMenuLevel BatteryLevel(string? current) => Modes(
        "BATTERY",
        current,
        ("Harvest", "batt harvest", "Harvest"),
        ("Balanced", "batt balanced", "Balanced"),
        ("Attack", "batt attack", "Attack"),
        ("Defend", "batt defend", "Defend"));

    private static OrderMenuLevel FuelLevel(string? current) => Modes(
        "FUEL MIX",
        current,
        ("Lean", "fuel lean", "Lean"),
        ("Standard", "fuel std", "Standard"),
        ("Rich", "fuel rich", "Rich"));

    private static readonly OrderMenuLevel BattleLevel = new($"FOR {RaceSimulation.BattleStanceLaps} LAPS", new[]
    {
        new OrderMenuItem("Attack the car ahead", "attack"),
        new OrderMenuItem("Defend the place", "defend")
    });

    private static readonly OrderMenuLevel TeamLevel = new("BOTH CARS", new[]
    {
        new OrderMenuItem("Hold position", "orders hold"),
        new OrderMenuItem("Swap places", "orders swap"),
        new OrderMenuItem("Let faster cars by", "orders letthrough")
    });

    private static readonly OrderMenuLevel RaceLevel = new("SPEED", new[]
    {
        new OrderMenuItem("1x", "speed 1"),
        new OrderMenuItem("2x", "speed 2"),
        new OrderMenuItem("4x", "speed 4"),
        new OrderMenuItem("8x", "speed 8"),
        new OrderMenuItem("Skip to the flag", "skip"),
        new OrderMenuItem("Leave the race", "quit")
    });

    /// <summary>A list of settings with the marker on the one in use.</summary>
    private static OrderMenuLevel Modes(string title, string? current, params (string Label, string Order, string Mode)[] modes) => new(
        title,
        modes.Select(mode => new OrderMenuItem(mode.Label, mode.Order)).ToArray(),
        Math.Max(0, Array.FindIndex(modes, mode => string.Equals(mode.Mode, current, StringComparison.OrdinalIgnoreCase))));

    private static OrderMenuLevel ReplyLevel(RadioMessageView question) => new(
        SessionScreenRenderer.ShortName(question.Recipient).ToUpperInvariant(),
        question.QuickOptions!.Select((option, index) => new OrderMenuItem(option, $"radio {index + 1}")).ToArray());

    // ---- Practice and qualifying -----------------------------------------------

    /// <summary>What the menu holds in practice or qualifying, for the line that says how to open it.</summary>
    public static string SessionOrders(SessionKind kind) =>
        kind == SessionKind.Practice ? "run, long run, box, setup, pace and speed" : "run, box, pace and speed";

    private static readonly OrderMenuLevel SessionLevel = new("SPEED", RaceLevel.Items
        .Where(item => item.Order!.StartsWith("speed", StringComparison.Ordinal))
        .Append(new OrderMenuItem("Team runs both cars to the end", "skip"))
        .ToArray());

    /// <summary>Every order there is in practice or qualifying, for the selected car.</summary>
    public static Func<int, OrderMenuLevel> ForSession(TrackSessionSnapshot snapshot, int selectedCar) => count =>
    {
        PlayerSessionCarSnapshot? car = snapshot.PlayerCars.FirstOrDefault(own => own.CarNumber == selectedCar);
        bool practice = snapshot.Kind == SessionKind.Practice;
        int laps = Math.Max(1, count);
        bool wet = snapshot.Wetness >= RaceWeather.DampThreshold;
        var items = new List<OrderMenuItem>
        {
            new("Run", Opens: new OrderMenuLevel(
                laps == 1 ? "RUN 1 LAP" : $"RUN {laps} LAPS",
                Tyres.Select(tyre => new OrderMenuItem(tyre.Label, $"run {tyre.Word} {laps}")).ToArray(),
                wet ? Array.FindIndex(Tyres, tyre => tyre.Compound == TyreCompound.Intermediate) : 0,
                MinCount: 1,
                MaxCount: TrackSession.MaxRunLaps(snapshot.Kind)))
        };
        if (practice)
        {
            items.Add(new OrderMenuItem("Long run", "long run"));
        }

        items.Add(new OrderMenuItem("Box", "box"));
        if (practice)
        {
            items.Add(new OrderMenuItem("Setup", "setup"));
        }

        items.Add(new OrderMenuItem("Pace", Opens: Modes(
            "PACE",
            car?.Pace.ToString(),
            ("Save", "pace save", "Conserve"),
            ("Standard", "pace std", "Neutral"),
            ("Push", "pace push", "Push"))));
        items.Add(new OrderMenuItem("Team runs it", "auto"));
        items.Add(new OrderMenuItem("Session", Opens: SessionLevel));
        return new OrderMenuLevel(string.Empty, items);
    };

    private static readonly (string Label, string Word, TyreCompound Compound)[] Tyres =
    {
        ("Soft", "soft", TyreCompound.Soft),
        ("Medium", "medium", TyreCompound.Medium),
        ("Hard", "hard", TyreCompound.Hard),
        ("Inter", "inter", TyreCompound.Intermediate),
        ("Wet", "wet", TyreCompound.Wet)
    };

    // ---- Drawing ---------------------------------------------------------------

    /// <summary>
    /// The order line while the menu is closed: how to open it and what it holds,
    /// with the keys that act at once while they fit. An answer to an order comes
    /// first and keeps the way in beside it when there is room.
    /// </summary>
    public static string DrawClosed(Theme theme, string? answer, string orders, int width)
    {
        if (!string.IsNullOrWhiteSpace(answer))
        {
            const string Again = " for orders";
            string text = theme.Ascii ? answer.Replace('·', '-') : answer;
            return text.Length + "   ENTER".Length + Again.Length <= width
                ? $"{Spectre.Console.Markup.Escape(text)}   {theme.Key("ENTER")}{theme.Muted(Again)}"
                : Spectre.Console.Markup.Escape(PitWallScreenRenderer.Fit(text, width));
        }

        (string Key, string Does)[] keys = { ("1/2", "car"), ("?", "help"), ("+/-", "pace"), ("SPACE", "pause") };
        int all = keys.Sum(key => key.Key.Length + key.Does.Length + 3);
        string menu = new[] { $" for the order menu: {orders}", " for all orders" }
            .First(text => text.Length <= 15 || "Press ENTER".Length + text.Length + all <= width);
        string line = theme.Header("Press ") + theme.Key("ENTER") + theme.Header(menu);
        int used = "Press ENTER".Length + menu.Length;
        foreach ((string key, string does) in keys)
        {
            used += key.Length + does.Length + 3;
            if (used <= width)
            {
                line += $"  {theme.Lit(key)} {theme.Muted(does)}";
            }
        }

        return line;
    }

    /// <summary>
    /// The menu on one line of <paramref name="width"/>: the title, the choices
    /// with a marker on the selected one, then the keys while they fit. Choices
    /// too many for the line scroll so the selected one always shows.
    /// </summary>
    public static string Draw(Theme theme, OrderMenuView menu, int width)
    {
        string marker = theme.Ascii ? ">" : "▸";
        string arrows = menu.Counts ? theme.Ascii ? " Up/Dn" : " ↑↓" : string.Empty;
        string title = menu.Title.Length == 0 ? string.Empty : $"{menu.Title}{arrows}  ";
        int room = width - title.Length;
        int first = 0;
        int Width(int from, int to) => menu.Items.Skip(from).Take(to - from + 1).Sum(label => label.Length + 3) - 1;
        while (first < menu.Selected && Width(first, menu.Selected) > room)
        {
            first++;
        }

        var parts = new List<string>();
        int used = 0;
        for (int index = first; index < menu.Items.Count; index++)
        {
            string label = menu.Items[index];
            int needs = label.Length + (parts.Count == 0 ? 1 : 3);
            if (used + needs > room)
            {
                if (index != menu.Selected)
                {
                    break;
                }

                label = PitWallScreenRenderer.Fit(label, room - 1);
                needs = label.Length + 1;
            }

            parts.Add(index == menu.Selected
                ? theme.Key(marker + label)
                : " " + Spectre.Console.Markup.Escape(label));
            used += needs;
        }

        string line = (title.Length == 0 ? string.Empty : theme.Header(title)) + string.Join("  ", parts);
        string across = $"{(theme.Ascii ? "Left/Right" : "←→")} {(menu.Counts ? "tyre" : "choose")}  Enter  Esc back";
        string laps = $"{(theme.Ascii ? "Up/Dn" : "↑↓")} laps";
        foreach (string keys in menu.Counts ? new[] { $"{laps}  {across}", $"{laps}  Esc back", laps } : new[] { across, "Esc back" })
        {
            if (used + keys.Length + 3 <= room)
            {
                return line + "   " + theme.Muted(keys);
            }
        }

        return line;
    }
}
