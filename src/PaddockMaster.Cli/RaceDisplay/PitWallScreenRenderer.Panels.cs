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

    /// <summary>Pit window and next tyre, the cost of stopping now, then traffic, as many as <paramref name="lineCount"/> allows.</summary>
    private Panel BuildCompactStrategyPanel(RaceStrategyView? strategy, int innerWidth, int lineCount)
    {
        if (strategy is null)
        {
            return BuildPanel("STRATEGY", "No projection.");
        }

        string[] lines =
        {
            Fit(
                $"WINDOW {strategy.PitWindow?.Value ?? "--"}  " +
                $"NEXT {TyreLetter(strategy.NextTyre)}",
                innerWidth),
            Fit(
                $"PIT NOW {strategy.TimeLostIfPittingNow?.Value ?? "--"}  " +
                $"REJOIN {strategy.RejoinPosition?.Value ?? "--"}",
                innerWidth),
            Fit($"TRAFFIC {strategy.TrafficLevel ?? "--"}", innerWidth)
        };
        return BuildPanel("STRATEGY", string.Join(Environment.NewLine, lines.Take(Math.Max(1, lineCount))));
    }

    private Panel BuildCompactRadioPanel(RaceView view, int innerWidth, int innerHeight)
    {
        RadioPanelView? radio = view.Radio;
        if (radio is null || radio.Messages.Count == 0)
        {
            return BuildPanel("RADIO", "Radio quiet.");
        }

        // A call waiting for a reply is shown first with its options and their keys;
        // the newest other messages fill the rest.
        RadioMessageView? pending = PendingCall(view);
        var lines = new List<string>();
        if (pending is not null)
        {
            lines.Add(RadioHeading(pending, innerWidth));
            // When the call is longer than the room, its last line ends in an ellipsis.
            int room = Math.Max(1, innerHeight - 1 - (pending.QuickOptions?.Count ?? 0));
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
            lines.AddRange(ReplyOptions(pending).Select(option => _theme.Header(Fit(option, innerWidth))));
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
        title += ReplyHint(pending);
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

    /// <summary>How to answer: the keys go to the car that asked, whichever is selected.</summary>
    private string ReplyHint(RadioMessageView? pending) =>
        pending is null ? string.Empty : $"{Dot}Y/N";

    /// <summary>The replies with the key for each: Y takes the first, N the last, and any between are typed.</summary>
    private static IEnumerable<string> ReplyOptions(RadioMessageView call)
    {
        IReadOnlyList<string> options = call.QuickOptions ?? Array.Empty<string>();
        return options.Select((option, index) =>
            index == 0 ? $"Y {option}"
            : index == options.Count - 1 ? $"N {option}"
            : $"radio {(index + 1).ToString(CultureInfo.InvariantCulture)} {option}");
    }

    private string RadioHeading(RadioMessageView message, int innerWidth)
    {
        string lap = message.Lap is int value ? $"L{value}" : "--";
        string reply = message.NeedsReply ? " [reply]" : string.Empty;
        // Engineer calls are labelled with the driver they are for.
        string who = message.Type == RadioMessageType.Engineer
            ? $"> {message.Recipient}"
            : message.Sender;
        // Shorten the name, never the [reply] tag.
        int room = Math.Max(1, innerWidth - lap.Length - 6 - reply.Length);
        string rest = Fit($" {who}", room) + reply;
        // A question stays bright until it is answered.
        return message.NeedsReply
            ? $"{_theme.Header(lap)} {_theme.RadioTag(message.Type)}{_theme.Warning(rest)}"
            : $"{_theme.Muted(lap)} {_theme.RadioTag(message.Type)}{Markup.Escape(rest)}";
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
