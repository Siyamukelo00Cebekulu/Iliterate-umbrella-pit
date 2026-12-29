using System.Globalization;
using PaddockMaster.Cli.RaceDisplay.Commands;
using PaddockMaster.Cli.RaceDisplay.Layouts;
using PaddockMaster.Cli.Screens;
using PaddockMaster.Core;
using Spectre.Console;
using Spectre.Console.Rendering;

namespace PaddockMaster.Cli.RaceDisplay;

/// <summary>
/// What both race views share (the status line, the command line, fitting text)
/// and the small timing, strategy and radio panels beside the map. Every line
/// is cut to its panel width so nothing wraps out of a fixed-height region.
/// </summary>
public sealed partial class PitWallScreenRenderer
{
    private const int CommandLineHeight = 3;
    private const int StatusBarHeight = 1;
    private const int PanelChrome = 4;

    /// <summary>
    /// Lap, clock, speed and flag, which view is open, then the circuit, the
    /// surface and any rain on the way while they fit.
    /// </summary>
    private IRenderable BuildStatusLine(RaceView view, int speedMultiplier, int width, PitWallScreenFocus focus)
    {
        string lap = view.OnGrid
            ? $"LAP 0/{view.TotalLaps} GRID"
            : view.CurrentSector > 0
                ? $"LAP {Math.Min(view.CurrentLap + 1, view.TotalLaps)}/{view.TotalLaps} S{view.CurrentSector}"
                : $"LAP {view.CurrentLap}/{view.TotalLaps}";
        string time = view.RaceTime?.ToString(@"hh\:mm\:ss", CultureInfo.InvariantCulture) ?? "--:--:--";
        string speed = view.IsPaused ? "PAUSED" : $"SPEED {speedMultiplier}x";
        string marker = _theme.Ascii ? ">" : "▸";
        string Tab(PitWallScreenFocus tab, string text) =>
            tab == focus ? _theme.Header($"{marker}{text}") : _theme.Muted($" {text}");
        var conditions = new List<string>();
        if (TrackMaps.HasOutline(view.CircuitCode))
        {
            conditions.Add(CircuitName(view));
        }

        if (view.Weather is { } weather)
        {
            conditions.Add(_theme.Wetness(weather.Wetness));
            if (weather.RainLikelyLap is int rain)
            {
                conditions.Add($"RAIN LIKELY FROM L{rain}");
            }
        }

        return new Markup(OneLine(
            width - 1,
            _theme.Header($"{lap} {BuildProgressBar(view.CurrentLap, view.TotalLaps)}  {time}  {speed}"),
            _theme.Flag(view.Flag),
            Tab(PitWallScreenFocus.Map, "F1 RACE") + " " + Tab(PitWallScreenFocus.PitWall, "F2 WALL"),
            conditions.Count == 0 ? string.Empty : _theme.Muted(string.Join(Dot, conditions))));
    }

    /// <summary>A separating dot, or a dash in ASCII.</summary>
    private string Dot => _theme.Ascii ? " - " : " · ";

    private static string CircuitName(RaceView view) =>
        SeasonCalendar.Circuits.FirstOrDefault(circuit => circuit.Code == view.CircuitCode)?.Name.ToUpperInvariant() ?? "MAP";

    /// <summary>Joins the markup fields that fit in <paramref name="inner"/> with two spaces, leaving out those that do not.</summary>
    private static string OneLine(int inner, params string[] fields)
    {
        string line = string.Empty;
        int used = 0;
        foreach (string field in fields.Where(field => field.Length > 0))
        {
            int width = VisibleWidth(field) + (used > 0 ? 2 : 0);
            if (used + width <= inner)
            {
                line += (used > 0 ? "  " : string.Empty) + field;
                used += width;
            }
        }

        return line;
    }

    private static int VisibleWidth(string markup) => Markup.Remove(markup + "|").Length - 1;

    private Panel BuildCompactTimingPanel(
        IReadOnlyList<RaceTimingRow> rows,
        int panelWidth,
        int panelHeight)
    {
        if (rows.Count == 0)
        {
            return BuildPanel("TIMING", "Waiting for timing.");
        }

        // Borders take two rows and the column headings one.
        int visibleRows = Math.Max(1, panelHeight - 3);
        // P, GAP and TYR take 12 columns and the one-space gap after each column 4.
        int driverWidth = Math.Max(6, panelWidth - PanelChrome - 16);
        var cellPadding = new Padding(0, 0, 1, 0);
        var table = new Table()
            .Border(TableBorder.None)
            .AddColumn(new TableColumn("P").RightAligned().Padding(cellPadding))
            .AddColumn(new TableColumn("DRIVER").Padding(cellPadding))
            .AddColumn(new TableColumn("GAP").RightAligned().Padding(cellPadding))
            .AddColumn(new TableColumn("TYR").Padding(cellPadding));
        IReadOnlyList<RaceTimingRow> shown = SelectVisibleTimingRows(rows, visibleRows);
        foreach (RaceTimingRow row in shown)
        {
            string position = row.IsPlayerCar
                ? $"{_theme.OwnCarMarker}{row.Position}"
                : row.Position.ToString(CultureInfo.InvariantCulture);
            // A name too long for the column is shortened to "R. Torres" first.
            string name = row.DriverCode ?? row.DriverName;
            string driver = Fit(name.Length <= driverWidth ? name : SessionScreenRenderer.ShortName(name), driverWidth);
            string gap = row.PitStatus == "Retired"
                ? "OUT"
                : row.Position == 1
                    ? "LEADER"
                    : CompactGap(row.GapToLeader);
            string tyre = $"{row.Tyre ?? "-"}{FormatNumber(row.TyreAge)}";
            table.AddRow(
                Markup.Escape(position),
                row.IsPlayerCar ? _theme.Header(driver) : Markup.Escape(driver),
                Markup.Escape(gap),
                Markup.Escape(tyre));
        }

        return new Panel(table)
            .Header(_theme.Section(shown.Count < rows.Count ? $"TIMING · {shown.Count} OF {rows.Count}" : "TIMING"))
            .Border(_theme.Border)
            .BorderColor(_theme.BorderColor);
    }

    /// <summary>
    /// Picks the rows to show when the field does not fit: the leader and every
    /// player car always, then the cars nearest the player cars, then the front.
    /// </summary>
    public static IReadOnlyList<RaceTimingRow> SelectVisibleTimingRows(
        IReadOnlyList<RaceTimingRow> rows,
        int visibleRows)
    {
        RaceTimingRow[] ordered = rows.OrderBy(row => row.Position).ToArray();
        if (ordered.Length <= visibleRows)
        {
            return ordered;
        }

        var chosen = new HashSet<int> { 0 };
        int[] playerIndexes = ordered
            .Select((row, index) => (row, index))
            .Where(item => item.row.IsPlayerCar)
            .Select(item => item.index)
            .ToArray();
        foreach (int index in playerIndexes)
        {
            chosen.Add(index);
        }

        for (int distance = 1; chosen.Count < visibleRows && distance < ordered.Length; distance++)
        {
            foreach (int index in playerIndexes)
            {
                foreach (int candidate in new[] { index - distance, index + distance })
                {
                    if (chosen.Count < visibleRows &&
                        candidate >= 0 &&
                        candidate < ordered.Length)
                    {
                        chosen.Add(candidate);
                    }
                }
            }
        }

        for (int index = 0; chosen.Count < visibleRows && index < ordered.Length; index++)
        {
            chosen.Add(index);
        }

        return chosen.OrderBy(index => index).Select(index => ordered[index]).ToArray();
    }

    /// <summary>The plan, the next decision, then the cost of stopping now, as many as <paramref name="lineCount"/> allows.</summary>
    private Panel BuildCompactStrategyPanel(RaceView view, int innerWidth, int lineCount)
    {
        if (view.Strategy is not RaceStrategyView strategy)
        {
            return BuildPanel("STRATEGY", "No projection.");
        }

        RacePlan? pick = strategy.Plans?.FirstOrDefault();
        string[] lines =
        {
            OneLine(
                innerWidth,
                _theme.Muted("PLAN ") + Markup.Escape(pick is null ? "--" : PlanName(pick)),
                pick is null ? string.Empty : _theme.Header(FinishOf(pick))),
            NextDecision(view, strategy, innerWidth),
            OneLine(
                innerWidth,
                _theme.Muted("PIT NOW ") + Markup.Escape(strategy.TimeLostIfPittingNow?.Value ?? "--"),
                _theme.Muted("REJOIN ") + Markup.Escape(strategy.RejoinPosition?.Value ?? "--"))
        };
        return BuildMarkupPanel("STRATEGY", string.Join('\n', lines.Take(Math.Max(1, lineCount))));
    }

    /// <summary>What the player will have to decide next, and when: rain on the way or the pit window, whichever is first.</summary>
    private string NextDecision(RaceView view, RaceStrategyView strategy, int inner)
    {
        int lap = view.CurrentLap + 1;
        string When(int at) => at - lap <= 0 ? "next lap" : $"in {at - lap} lap{(at - lap == 1 ? string.Empty : "s")}";
        bool noStop = strategy.Plans?.FirstOrDefault() is { Stints.Count: 1 };
        int? opens = noStop ? null : strategy.WindowStartLap;
        int closes = strategy.WindowEndLap ?? opens ?? 0;
        (string next, string laps) = view.Weather?.RainLikelyLap is int rain && (opens is null || rain <= opens)
            ? (_theme.Cool($"rain likely {When(rain)}"), $"L{rain}")
            : opens is not int start || closes < lap
                ? (Markup.Escape(noStop || strategy.PitWindow is null ? "no stop planned" : $"pit window {strategy.PitWindow.Value}"), string.Empty)
            : start <= lap
                ? (_theme.Good("pit window open"), $"to L{closes}")
                : ($"pit window {When(start)}", start == closes ? $"L{start}" : $"L{start}-{closes}");
        return OneLine(inner, _theme.Muted("NEXT ") + next, laps);
    }

    private static string FinishOf(RacePlan plan) => plan.BestFinish is not int best ? "--"
        : plan.WorstFinish == best ? $"P{best}" : $"P{best}-{plan.WorstFinish}";

    private Panel BuildCompactRadioPanel(RaceView view, int innerWidth, int innerHeight)
    {
        RadioPanelView? radio = view.Radio;
        if (radio is null || radio.Messages.Count == 0)
        {
            return BuildPanel("RADIO", "Radio quiet.");
        }

        // A call waiting for an answer is shown first, in full: the decision bar
        // has the question and the keys. The newest other messages fill the rest.
        RadioMessageView? pending = PendingCall(view);
        var lines = new List<string>();
        if (pending is not null)
        {
            lines.Add(RadioHeading(pending, innerWidth));
            // When the call is longer than the room, its last line ends in an ellipsis.
            string[] typed = TypedAnswers(pending);
            int room = Math.Max(1, innerHeight - 1 - typed.Length);
            List<string> wrapped = Wrap(pending.Text, innerWidth).ToList();
            if (wrapped.Count > room)
            {
                wrapped = wrapped.Take(room).ToList();
                string end = _theme.Ascii ? "..." : "…";
                string last = wrapped[^1];
                if (last.Length + end.Length > innerWidth)
                {
                    last = last[..Math.Max(0, innerWidth - end.Length)];
                }

                wrapped[^1] = last.TrimEnd() + end;
            }

            lines.AddRange(wrapped.Select(_theme.Header));
            lines.AddRange(typed.Select(option => Markup.Escape(Fit(option, innerWidth))));
        }

        foreach (RadioMessageView message in radio.Messages
            .Where(message => !ReferenceEquals(message, pending))
            .Reverse())
        {
            if (lines.Count + 2 > innerHeight)
            {
                break;
            }

            lines.Add(RadioHeading(message, innerWidth));
            lines.Add(Markup.Escape(Fit(message.Text, innerWidth)));
        }

        string title = radio.UnreadCount > 0 ? $"RADIO {radio.UnreadCount} NEW" : "RADIO";
        return BuildMarkupPanel(title, string.Join(Environment.NewLine, lines.Take(innerHeight)));
    }

    /// <summary>The call waiting for a reply, preferring the selected car's.</summary>
    public static RadioMessageView? PendingCall(RaceView view)
    {
        string? selectedDriver = view.OwnCars?
            .FirstOrDefault(car => car.CarNumber == view.SelectedCar)?.DriverName;
        return view.Radio?.Messages.LastOrDefault(message =>
                message.NeedsReply && message.Recipient == selectedDriver) ??
            view.Radio?.Messages.LastOrDefault(message => message.NeedsReply);
    }

    /// <summary>What the player has to answer: a question of the game's own first, then the engineer's.</summary>
    public static DecisionView? OpenDecision(RaceView view)
    {
        if (view.Decision is not null || PendingCall(view) is not RadioMessageView call)
        {
            return view.Decision;
        }

        // The answer goes to the car that asked, whichever is selected.
        int? car = view.OwnCars?.FirstOrDefault(item => item.DriverName == call.Recipient)?.CarNumber;
        return new DecisionView(
            car is int number ? $"CAR {number}" : call.Recipient,
            call.Text,
            call.QuickOptions ?? Array.Empty<string>());
    }

    /// <summary>The answers without a key of their own, which a narrow decision bar leaves out.</summary>
    private static string[] TypedAnswers(RadioMessageView call) =>
        DecisionBar.Typed(call.QuickOptions ?? Array.Empty<string>()).ToArray();

    private string RadioHeading(RadioMessageView message, int innerWidth)
    {
        string lap = message.Lap is int value ? $"L{value}" : "--";
        // Engineer calls are labelled with the driver they are for.
        string who = message.Type == RadioMessageType.Engineer
            ? $"> {message.Recipient}"
            : message.Sender;
        int room = Math.Max(1, innerWidth - lap.Length - 6);
        string rest = Fit($" {who}", room);
        // A question stays bright until it is answered.
        return message.NeedsReply
            ? $"{_theme.Header(lap)} {_theme.RadioTag(message.Type)}{_theme.Warning(rest)}"
            : $"{_theme.Muted(lap)} {_theme.RadioTag(message.Type)}{Markup.Escape(rest)}";
    }

    /// <summary>The order panel, with the decision bar in its top edge while something waits for an answer.</summary>
    private IRenderable BuildOrderPanel(RaceView view, int width)
    {
        Panel panel = Fill(BuildCompactCommandLine(view, width - PanelChrome), CommandLineHeight);
        return OpenDecision(view) is DecisionView decision
            ? new Inset(panel, new Markup(DecisionBar.Draw(_theme, decision, width - 2)), column: 1, row: 0, columns: width - 2, rows: 1)
            : panel;
    }

    private Panel BuildCompactCommandLine(RaceView view, int innerWidth)
    {
        string prompt = view.SelectedCar > 0 ? $"CAR {view.SelectedCar} >" : ">";
        if (view.Menu is OrderMenuView menu)
        {
            return new Panel(new Markup(
                    $"{_theme.Header(prompt)} {OrderMenu.Draw(_theme, menu, innerWidth - prompt.Length - 1)}"))
                .Border(_theme.Border)
                .BorderColor(_theme.BorderColor);
        }

        string input = view.CommandInput ?? string.Empty;
        string status = string.IsNullOrWhiteSpace(view.CommandStatus)
            ? "Enter orders  ? help  1/2 car  +/- pace  Space pause"
            : view.CommandStatus;
        if (!string.IsNullOrWhiteSpace(view.PendingPitCall))
        {
            status = $"{view.PendingPitCall}  {status}";
        }

        if (_theme.Ascii)
        {
            status = status.Replace('·', '-');
        }

        int room = Math.Max(0, innerWidth - prompt.Length - input.Length - 3);
        string body = $"{_theme.Header(prompt)} {Markup.Escape(input)}  " +
            Markup.Escape(Fit(status, room));
        return new Panel(new Markup(body)).Border(_theme.Border)
            .BorderColor(_theme.BorderColor);
    }

    private static Panel Fill(Panel panel, int height)
    {
        panel.Expand = true;
        panel.Height = height;
        return panel;
    }

    private static string PlainPace(string? paceMode)
    {
        return paceMode switch
        {
            "Neutral" => "STD",
            "Conserve" => "SAVE",
            "Push" => "PUSH",
            null or "" => "--",
            _ => paceMode.ToUpperInvariant()
        };
    }

    private static string TyreLetter(TyreCompound? compound)
    {
        return compound switch
        {
            TyreCompound.Soft => "S",
            TyreCompound.Medium => "M",
            TyreCompound.Hard => "H",
            TyreCompound.Intermediate => "I",
            TyreCompound.Wet => "W",
            _ => "-"
        };
    }

    private static string CompactGap(string? gap)
    {
        if (string.IsNullOrWhiteSpace(gap))
        {
            return "--";
        }

        // "+12.345s" -> "+12.3"
        string trimmed = gap.TrimEnd('s');
        return double.TryParse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture, out double value)
            ? value.ToString("+0.0;-0.0;0.0", CultureInfo.InvariantCulture)
            : trimmed;
    }

    /// <summary>Cuts plain text to <paramref name="width"/> characters.</summary>
    public static string Fit(string text, int width)
    {
        if (width <= 0)
        {
            return string.Empty;
        }

        if (text.Length <= width)
        {
            return text;
        }

        return width <= 3 ? text[..width] : $"{text[..(width - 3)]}...";
    }

    private static IEnumerable<string> Wrap(string text, int width)
    {
        var line = new System.Text.StringBuilder();
        foreach (string word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (line.Length > 0 && line.Length + 1 + word.Length > width)
            {
                yield return line.ToString();
                line.Clear();
            }

            if (line.Length > 0)
            {
                line.Append(' ');
            }

            line.Append(Fit(word, width));
        }

        if (line.Length > 0)
        {
            yield return line.ToString();
        }
    }
}
