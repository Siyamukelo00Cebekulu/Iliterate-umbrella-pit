using System.Globalization;
using PaddockMaster.Cli.RaceDisplay.Layouts;
using Spectre.Console;
using Spectre.Console.Rendering;

namespace PaddockMaster.Cli.RaceDisplay;

/// <summary>
/// Compact pit wall for terminals from 80x24 up to the standard layout. It keeps
/// five regions: a one-line status bar, timing, the selected car, strategy,
/// radio, and the command line. Every line is cut to its panel width so nothing
/// wraps out of a fixed-height region.
/// </summary>
public sealed partial class PitWallScreenRenderer
{
    private const int CommandLineHeight = 3;
    private const int StatusBarHeight = 1;
    private const int PanelChrome = 4;

    private IRenderable BuildCompactLayout(RaceView view, int width, int height, int speedMultiplier)
    {
        int mainHeight = Math.Max(6, height - StatusBarHeight - CommandLineHeight);
        int sideWidth = Math.Clamp(width * 9 / 20, 34, 52);
        int sideInner = sideWidth - PanelChrome;
        int sideHeight = mainHeight;
        int carHeight = 6;
        int strategyHeight = 5;
        int radioHeight = Math.Max(3, sideHeight - carHeight - strategyHeight);

        var root = new Layout("Root").SplitRows(
            new Layout("Status").Size(StatusBarHeight),
            new Layout("Main").Size(mainHeight),
            new Layout("CommandLine").Size(CommandLineHeight));
        root["Main"].SplitColumns(
            new Layout("Timing"),
            new Layout("Side").Size(sideWidth));
        root["Side"].SplitRows(
            new Layout("Car").Size(carHeight),
            new Layout("Strategy").Size(strategyHeight),
            new Layout("Radio"));

        root["Status"].Update(BuildStatusBar(view, speedMultiplier, width));
        root["Timing"].Update(Fill(
            BuildCompactTimingPanel(
                view.TimingRows ?? Array.Empty<RaceTimingRow>(),
                width - sideWidth,
                mainHeight),
            mainHeight));
        root["Car"].Update(Fill(BuildCompactCarPanel(view, sideInner), carHeight));
        root["Strategy"].Update(Fill(
            BuildCompactStrategyPanel(view.Strategy, sideInner, strategyHeight - 2),
            strategyHeight));
        root["Radio"].Update(Fill(
            BuildCompactRadioPanel(view, sideInner, radioHeight - 2),
            radioHeight));
        root["CommandLine"].Update(Fill(
            BuildCompactCommandLine(view, width - PanelChrome),
            CommandLineHeight));
        return root;
    }

    private IRenderable BuildCompactFocusScreen(
        RaceView view,
        int width,
        int height,
        int speedMultiplier,
        PitWallScreenFocus focus)
    {
        int contentHeight = Math.Max(6, height - StatusBarHeight - CommandLineHeight);
        var root = new Layout("Root").SplitRows(
            new Layout("Status").Size(StatusBarHeight),
            new Layout("Content").Size(contentHeight),
            new Layout("Footer").Size(CommandLineHeight));
        root["Status"].Update(BuildStatusBar(view, speedMultiplier, width));
        root["Footer"].Update(Fill(BuildFocusFooter(), CommandLineHeight));
        root["Content"].Update(focus switch
        {
            PitWallScreenFocus.Timing => Fill(BuildCompactTimingPanel(
                view.TimingRows ?? Array.Empty<RaceTimingRow>(),
                width,
                contentHeight), contentHeight),
            PitWallScreenFocus.Data => BuildDataGrid(view, width, contentHeight),
            _ => throw new ArgumentOutOfRangeException(nameof(focus), focus, null)
        });
        return root;
    }

    private IRenderable BuildStatusBar(RaceView view, int speedMultiplier, int width)
    {
        string lap = view.CurrentSector > 0
            ? $"LAP {Math.Min(view.CurrentLap + 1, view.TotalLaps)}/{view.TotalLaps} S{view.CurrentSector}"
            : $"LAP {view.CurrentLap}/{view.TotalLaps}";
        string time = view.RaceTime?.ToString(@"hh\:mm\:ss", CultureInfo.InvariantCulture) ??
            "--:--:--";
        string speed = view.IsPaused ? "PAUSED" : $"SPEED {speedMultiplier}x";
        string plain = $"{lap} {BuildProgressBar(view.CurrentLap, view.TotalLaps)}  {time}  {speed}";
        return new Markup(
            $"{_theme.Header(Fit(plain, Math.Max(10, width - 16)))}  {_theme.Flag(view.Flag)}");
    }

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
            string driver = Fit(name.Length <= driverWidth ? name : Screens.SessionScreenRenderer.ShortName(name), driverWidth);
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

    private Panel BuildCompactCarPanel(RaceView view, int innerWidth)
    {
        IReadOnlyList<OwnCarView>? cars = view.OwnCars;
        if (cars is null || cars.Count == 0)
        {
            return BuildPanel("CAR", "No car data.");
        }

        OwnCarView selected = cars.FirstOrDefault(car => car.CarNumber == view.SelectedCar) ??
            cars[0];
        string separator = _theme.Ascii ? "-" : "·";
        var lines = new List<string>
        {
            $"{_theme.Header(_theme.OwnCarMarker)} " +
                _theme.Section(Fit(CarLabel(selected, separator), innerWidth - 2)),
            Markup.Escape(Fit(
                $"PACE {PlainPace(selected.PaceMode)}  TYRE {TyreLetter(selected)} " +
                $"{FormatNumberWithSuffix(selected.TyreAgeLaps, "L")}",
                innerWidth)),
            Markup.Escape(Fit(
                $"FUEL {FormatDouble(selected.FuelMassKg, "kg")}  " +
                $"{FormatDouble(selected.FuelLapsRemaining, " laps")}",
                innerWidth))
        };

        foreach (OwnCarView other in cars.Where(car => !ReferenceEquals(car, selected)))
        {
            RaceTimingRow? row = view.TimingRows?.FirstOrDefault(timing =>
                timing.IsPlayerCar && timing.DriverName == other.DriverName);
            string position = row is null ? string.Empty : $" P{row.Position}";
            lines.Add(_theme.Muted(Fit(
                $"  {CarLabel(other, separator)}{position} {PlainPace(other.PaceMode)}",
                innerWidth)));
        }

        return BuildMarkupPanel("CAR", string.Join(Environment.NewLine, lines));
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

    private Panel BuildCompactRadioPanel(RaceView view, int innerWidth, int innerHeight, bool countUnread = false)
    {
        RadioPanelView? radio = view.Radio;
        if (radio is null || radio.Messages.Count == 0)
        {
            return BuildPanel("RADIO", "Radio quiet.");
        }

        // A call waiting for a reply is shown first with its numbered options,
        // preferring the selected car's; the newest other messages fill the rest.
        string? selectedDriver = view.OwnCars?
            .FirstOrDefault(car => car.CarNumber == view.SelectedCar)?.DriverName;
        RadioMessageView? pending =
            radio.Messages.LastOrDefault(message =>
                message.NeedsReply && message.Recipient == selectedDriver) ??
            radio.Messages.LastOrDefault(message => message.NeedsReply);
        int? pendingCar = pending is null
            ? null
            : view.OwnCars?.FirstOrDefault(car => car.DriverName == pending.Recipient)?.CarNumber;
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

            lines.AddRange(wrapped.Select(Markup.Escape));
            if (pending.QuickOptions is { Count: > 0 } options)
            {
                lines.AddRange(options.Select((option, index) =>
                    _theme.Header(Fit($"{index + 1} {option}", innerWidth))));
            }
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

        string title = countUnread
            ? $"RADIO{(_theme.Ascii ? " | " : " · ")}{radio.UnreadCount} UNREAD"
            : radio.UnreadCount > 0 ? $"RADIO {radio.UnreadCount} NEW" : "RADIO";
        if (pending is not null)
        {
            // Replies go to the selected car: point at the other car's key when the call is theirs.
            title += $" {(_theme.Ascii ? "-" : "·")} " + (pendingCar is int car && car != view.SelectedCar
                ? $"pick car {car.ToString(CultureInfo.InvariantCulture)}"
                : "radio <n>");
        }

        return BuildMarkupPanel(title, string.Join(Environment.NewLine, lines.Take(innerHeight)));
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
        return $"{_theme.Muted(lap)} {_theme.RadioTag(message.Type)}{Markup.Escape(rest)}";
    }

    private Panel BuildCompactCommandLine(RaceView view, int innerWidth)
    {
        string prompt = view.SelectedCar > 0 ? $"CAR {view.SelectedCar} >" : ">";
        string input = view.CommandInput ?? string.Empty;
        string status = string.IsNullOrWhiteSpace(view.CommandStatus)
            ? "? help  1/2 car  +/- pace  Space pause  pit now hard"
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

    private static string CarLabel(OwnCarView car, string separator)
    {
        return car.CarNumber is int number
            ? $"CAR {number} {separator} {car.DriverName}"
            : car.DriverName;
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

    private static string TyreLetter(OwnCarView car) => TyreLetter(car.TyreCompound);

    private static string TyreLetter(Core.TyreCompound? compound)
    {
        return compound switch
        {
            Core.TyreCompound.Soft => "S",
            Core.TyreCompound.Medium => "M",
            Core.TyreCompound.Hard => "H",
            Core.TyreCompound.Intermediate => "I",
            Core.TyreCompound.Wet => "W",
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
