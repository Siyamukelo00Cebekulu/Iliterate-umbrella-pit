using System.Globalization;
using PaddockMaster.Cli.RaceDisplay.Commentary;
using PaddockMaster.Cli.RaceDisplay.Layouts;
using PaddockMaster.Cli.Screens;
using PaddockMaster.Core;
using Spectre.Console;
using Spectre.Console.Rendering;

namespace PaddockMaster.Cli.RaceDisplay;

/// <summary>
/// The pit wall (F2): timing, telemetry and radio on the left; both cars,
/// strategy, battles and weather on the right. One layout serves every size:
/// each panel says how many rows it can use, the rows are shared out, and a
/// panel short of rows keeps its most important lines. On the grid the same
/// panels show what is known before the start instead of blanks.
/// </summary>
public sealed partial class PitWallScreenRenderer
{
    /// <summary>A panel's claim on a column: the least that is useful, a comfortable size, and all it can fill.</summary>
    public sealed record PanelClaim(int Minimum, int Comfortable, int Wanted);

    /// <summary>
    /// A line of a panel. When rows are short the lowest priorities stay, and a
    /// line whose text ran on into a dropped one shows <paramref name="WhenCut"/>.
    /// </summary>
    private sealed record WallLine(int Priority, string Markup, string? WhenCut = null);

    private IRenderable BuildPitWall(RaceView view, int width, int height, int speedMultiplier)
    {
        int mainHeight = Math.Max(8, height - StatusBarHeight - CommandLineHeight);
        int leftWidth = (width + 1) / 2;
        int left = leftWidth - PanelChrome;
        int right = width - leftWidth - PanelChrome;
        IReadOnlyList<RaceTimingRow> rows = view.TimingRows ?? Array.Empty<RaceTimingRow>();

        // Rows go to the claims in this order, which is not the order drawn.
        int[] leftRows = ShareRows(
            mainHeight,
            new PanelClaim(6, 12, Math.Max(6, rows.Count + 3)),
            new PanelClaim(4, 5, 5),
            new PanelClaim(3, 3, 18));
        int[] rightRows = ShareRows(
            mainHeight,
            new PanelClaim(4, 6, 8),
            new PanelClaim(4, 6, 15),
            new PanelClaim(3, 4, 9),
            new PanelClaim(3, 4, 14));

        var root = new Layout("Root").SplitRows(
            new Layout("Status").Size(StatusBarHeight),
            new Layout("Main").Size(mainHeight),
            new Layout("CommandLine").Size(CommandLineHeight));
        root["Main"].SplitColumns(new Layout("Left").Size(leftWidth), new Layout("Right"));
        void Column(string side, params (string Name, int Height, Func<int, Panel> Build)[] panels)
        {
            var shown = panels.Where(panel => panel.Height > 0).ToArray();
            root[side].SplitRows(shown.Select(panel => new Layout(panel.Name).Size(panel.Height)).ToArray());
            foreach ((string name, int panelHeight, Func<int, Panel> build) in shown)
            {
                root[name].Update(Fill(build(panelHeight - 2), panelHeight));
            }
        }

        root["Status"].Update(BuildStatusLine(view, speedMultiplier, width, PitWallScreenFocus.PitWall));
        Column(
            "Left",
            ("Timing", leftRows[0], inner => WallTiming(view, rows, left, inner)),
            ("Telemetry", leftRows[2], inner => WallTelemetry(view, left, inner)),
            ("Radio", leftRows[1], inner => WallRadio(view, left, inner)));
        Column(
            "Right",
            ("Cars", rightRows[0], inner => WallCars(view, right, inner)),
            ("Strategy", rightRows[1], inner => WallStrategy(view, right, inner)),
            ("Battle", rightRows[2], inner => WallBattle(view, right, inner)),
            ("Weather", rightRows[3], inner => WallWeather(view, right, inner)));
        root["CommandLine"].Update(BuildOrderPanel(view, width));
        return root;
    }

    /// <summary>
    /// Shares a column. Every claim gets its minimum, then each in turn is
    /// raised to comfortable, then to wanted; rows nobody can use go to the
    /// second claim, whose text can always run on.
    /// </summary>
    public static int[] ShareRows(int rows, params PanelClaim[] claims)
    {
        var given = new int[claims.Length];
        foreach (Func<PanelClaim, int> level in new Func<PanelClaim, int>[]
        {
            claim => claim.Minimum,
            claim => claim.Comfortable,
            claim => claim.Wanted
        })
        {
            for (int index = 0; index < claims.Length; index++)
            {
                int more = Math.Min(rows, level(claims[index]) - given[index]);
                // A panel under its minimum would be an empty box.
                if (more > 0 && given[index] + more >= claims[index].Minimum)
                {
                    given[index] += more;
                    rows -= more;
                }
            }
        }

        given[1] += rows;
        return given;
    }

    private Panel WallPanel(string title, IEnumerable<WallLine> lines, int height)
    {
        WallLine[] all = lines.ToArray();
        HashSet<WallLine> kept = all
            .Select((line, index) => (line, index))
            .OrderBy(item => item.line.Priority)
            .ThenBy(item => item.index)
            .Take(Math.Max(1, height))
            .Select(item => item.line)
            .ToHashSet<WallLine>(ReferenceEqualityComparer.Instance);
        return BuildMarkupPanel(title, string.Join('\n', all
            .Select((line, index) => (line, Cut: index + 1 < all.Length && !kept.Contains(all[index + 1])))
            .Where(item => kept.Contains(item.line))
            .Select(item => item.Cut ? item.line.WhenCut ?? item.line.Markup : item.line.Markup)));
    }

    // ---- Timing ----------------------------------------------------------------

    private sealed record TimingColumn(string Heading, int Width, bool Right, Func<RaceTimingRow, string> Cell);

    /// <param name="teams">Whether the teams matter more than the lap times, as they do beside the track view.</param>
    private Panel WallTiming(RaceView view, IReadOnlyList<RaceTimingRow> rows, int inner, int height, bool teams = false)
    {
        if (rows.Count == 0)
        {
            return BuildPanel("TIMING", "Waiting for timing.");
        }

        IReadOnlyList<RaceTimingRow> shown = SelectVisibleTimingRows(rows, Math.Max(1, height - 1));
        string? fastest = rows.Select(row => row.BestLap).Where(lap => lap is not null).Min(StringComparer.Ordinal);
        bool Out(RaceTimingRow row) => row.PitStatus == "Retired";
        string Text(RaceTimingRow row, string text) =>
            row.IsPlayerCar ? _theme.Header(text) : Out(row) ? _theme.Muted(text) : Markup.Escape(text);
        string Lap(RaceTimingRow row, string? lap, bool last) =>
            lap is null ? _theme.Muted("--")
            : lap == fastest ? _theme.Best(lap)
            : last && lap == row.BestLap ? _theme.Good(lap)
            : last ? Text(row, lap) : _theme.Muted(lap);

        var position = new TimingColumn("P", 3, true, row =>
            Text(row, row.IsPlayerCar ? $"{_theme.OwnCarMarker}{row.Position}" : $"{row.Position}"));
        var tyre = new TimingColumn("TYR", view.OnGrid ? 5 : 4, false, row =>
            TyreMarkup(row.Tyre) + (view.OnGrid ? _theme.Muted(" new") : Text(row, FormatNumber(row.TyreAge).PadLeft(3))));
        var team = new TimingColumn("TEAM", 5, false, row =>
            $"{_theme.TeamChip(row.TeamColour)} " + _theme.Muted(row.TeamCode ?? "--"));
        // Each optional column with the order it is given room in.
        var optional = view.OnGrid
            ? new (int Order, TimingColumn Column)[]
            {
                (0, new TimingColumn("QUALI", 8, true, row => Text(row, row.QualifyingLap ?? "--"))),
                (2, new TimingColumn("TO POLE", 7, true, row => Text(row, row.GapToPole ?? "--"))),
                (1, tyre),
                (4, new TimingColumn("NOTE", 16, false, row => _theme.Muted(row.GridNote ?? string.Empty))),
                (3, team)
            }.Where(item => item.Order is not (0 or 2) || rows.Any(row => row.QualifyingLap is not null)).ToArray()
            : new (int Order, TimingColumn Column)[]
            {
                (0, new TimingColumn("GAP", 6, true, row => Out(row)
                    ? _theme.Muted("OUT")
                    : Text(row, row.Position == 1 ? "LEADER" : CompactGap(row.GapToLeader)))),
                (2, new TimingColumn("INT", 6, true, row =>
                    row.Position == 1 || Out(row) ? string.Empty
                    : Seconds(row.IntervalToAhead) is < 1 and >= 0 ? _theme.Bad(CompactGap(row.IntervalToAhead))
                    : Text(row, CompactGap(row.IntervalToAhead)))),
                (1, tyre),
                (3, new TimingColumn("LAST", 8, true, row => Lap(row, row.LastLap, last: true))),
                (5, new TimingColumn("BEST", 8, true, row => Lap(row, row.BestLap, last: false))),
                (7, new TimingColumn("PIT", 3, true, row => Text(row, FormatNumber(row.PitStops)))),
                (4, new TimingColumn("TREND", 6, false, Trend)),
                (teams ? 2 : 6, team)
            };

        const int DriverMinimum = 12;
        int used = position.Width + 1 + DriverMinimum;
        var fitted = new HashSet<TimingColumn>();
        foreach ((_, TimingColumn column) in optional.OrderBy(item => item.Order))
        {
            if (used + 1 + column.Width > inner)
            {
                break;
            }

            fitted.Add(column);
            used += 1 + column.Width;
        }

        int driverWidth = DriverMinimum + Math.Min(inner - used, 8);
        var driver = new TimingColumn("DRIVER", driverWidth, false, row => Text(row, Fit(
            row.DriverName.Length <= driverWidth ? row.DriverName : SessionScreenRenderer.ShortName(row.DriverName),
            driverWidth)));
        TimingColumn[] columns = new[] { position, driver }
            .Concat(optional.Select(item => item.Column).Where(fitted.Contains))
            .ToArray();
        string Cell(TimingColumn column, string markup)
        {
            string space = new(' ', Math.Max(0, column.Width - VisibleWidth(markup)));
            return column.Right ? space + markup : markup + space;
        }

        var lines = new List<string>
        {
            string.Join(' ', columns.Select(column => Cell(column, _theme.Muted(column.Heading))))
        };
        lines.AddRange(shown.Select(row => string.Join(' ', columns.Select(column => Cell(column, column.Cell(row))))));
        string title = "TIMING" +
            (view.OnGrid ? $"{Dot}STARTING GRID" : string.Empty) +
            (shown.Count < rows.Count ? $"{Dot}{shown.Count} OF {rows.Count}" : string.Empty);
        return BuildMarkupPanel(title, string.Join('\n', lines.Select(line => line.TrimEnd())));
    }

    /// <summary>
    /// The gap to the car ahead over recent laps (the leader's is to second):
    /// falling is catching, green for your cars and red for anyone else's.
    /// </summary>
    private string Trend(RaceTimingRow row)
    {
        double[] gaps = (row.IntervalTrend ?? Array.Empty<double>()).TakeLast(6).ToArray();
        if (gaps.Length < 2)
        {
            return string.Empty;
        }

        string line = _theme.Sparkline(gaps.Select(gap => (double?)gap).ToArray());
        double change = gaps[^1] - gaps[0];
        bool catching = row.Position == 1 ? change > 0 : change < 0;
        return Math.Abs(change) < 0.3 ? _theme.Muted(line)
            : catching == row.IsPlayerCar ? _theme.Good(line)
            : row.IsPlayerCar || catching ? _theme.Bad(line)
            : _theme.Muted(line);
    }

    private static double? Seconds(string? gap) =>
        double.TryParse(gap?.TrimEnd('s'), NumberStyles.Float, CultureInfo.InvariantCulture, out double value) ? value : null;

    private string TyreMarkup(string? letter) => letter switch
    {
        "S" => _theme.Tyre(TyreCompound.Soft),
        "M" => _theme.Tyre(TyreCompound.Medium),
        "H" => _theme.Tyre(TyreCompound.Hard),
        "I" => _theme.Tyre(TyreCompound.Intermediate),
        "W" => _theme.Tyre(TyreCompound.Wet),
        _ => "-"
    };

    // ---- Radio -----------------------------------------------------------------

    /// <summary>
    /// The call waiting for an answer, then the latest radio and commentary,
    /// one line each, newest at the bottom.
    /// </summary>
    private Panel WallRadio(RaceView view, int inner, int height)
    {
        RadioMessageView[] messages = view.Radio?.Messages.ToArray() ?? Array.Empty<RadioMessageView>();
        RadioMessageView? pending = PendingCall(view);
        string title = $"RADIO{Dot}{view.Radio?.UnreadCount ?? 0} UNREAD";
        var lines = new List<string>();
        if (pending is not null)
        {
            string heading = RadioHeading(pending, inner);
            string[] options = TypedAnswers(pending).Select(Markup.Escape).ToArray();
            List<string> choices = Flow(options, inner);
            int room = Math.Max(1, height - choices.Count);
            // The call follows its heading when there is width for it.
            int beside = inner - VisibleWidth(heading) - 2;
            if (pending.Text.Length <= beside || room == 1)
            {
                lines.Add(heading + "  " + _theme.Header(Shorten(pending.Text, beside)));
            }
            else
            {
                lines.Add(heading);
                List<string> wrapped = Wrap(pending.Text, inner).ToList();
                if (wrapped.Count > room - 1)
                {
                    string rest = string.Join(' ', wrapped.Skip(room - 2));
                    wrapped = wrapped.Take(room - 2).Append(Shorten(rest, inner)).ToList();
                }

                lines.AddRange(wrapped.Select(_theme.Header));
            }

            lines.AddRange(choices);
        }

        IEnumerable<(int Lap, string Line)> talk = messages
            .Where(message => !ReferenceEquals(message, pending))
            .Select(message => (message.Lap ?? 0, RadioLine(message, inner)));
        IEnumerable<(int Lap, string Line)> commentary = (view.Commentary ?? Array.Empty<CommentaryLine>())
            .Select(line => (line.Lap ?? 0, _theme.Muted(Shorten($"L{line.Lap ?? 0} COM {line.Text}", inner))));
        lines.AddRange(commentary
            .Concat(talk)
            .OrderBy(item => item.Lap)
            .TakeLast(Math.Max(0, height - lines.Count))
            .Select(item => item.Line));
        return lines.Count == 0
            ? BuildPanel(title, "Radio quiet.")
            : BuildMarkupPanel(title, string.Join('\n', lines.Take(height)));
    }

    private string RadioLine(RadioMessageView message, int inner)
    {
        string lap = message.Lap is int value ? $"L{value}" : "--";
        string name = SessionScreenRenderer.ShortName(message.Type == RadioMessageType.Engineer ? message.Recipient : message.Sender);
        string who = message.Type == RadioMessageType.Engineer ? $"> {name}" : name;
        string start = $"{_theme.Muted(lap)} {_theme.RadioTag(message.Type)} {_theme.Header(who)}  ";
        return start + Markup.Escape(Shorten(message.Text, inner - VisibleWidth(start)));
    }

    /// <summary>Cuts text to <paramref name="width"/>, showing that it was cut.</summary>
    private string Shorten(string text, int width)
    {
        string end = _theme.Ascii ? "..." : "…";
        return text.Length <= width ? text
            : width <= end.Length ? text[..Math.Max(0, width)]
            : text[..(width - end.Length)].TrimEnd() + end;
    }

    /// <summary>Joins fields with two spaces, starting a new line whenever the next would not fit.</summary>
    private static List<string> Flow(IEnumerable<string> fields, int inner)
    {
        var lines = new List<string>();
        foreach (string field in fields)
        {
            if (lines.Count > 0 && VisibleWidth(lines[^1]) + 2 + VisibleWidth(field) <= inner)
            {
                lines[^1] += "  " + field;
            }
            else
            {
                lines.Add(field);
            }
        }

        return lines;
    }

    // ---- Cars ------------------------------------------------------------------

    private Panel WallCars(RaceView view, int inner, int height, string title = "CARS")
    {
        OwnCarView[] cars = (view.OwnCars ?? Array.Empty<OwnCarView>()).Take(2).ToArray();
        if (cars.Length == 0)
        {
            return BuildPanel(title, "No cars of yours in this race.");
        }

        int label = inner >= 60 ? 9 : 6;
        int cell = (inner - label) / 2;
        // The longest wording that fits its half of the panel.
        string Line(string name, Func<OwnCarView, string[]> wordings)
        {
            string line = _theme.Muted(name[..Math.Min(name.Length, label - 1)].PadRight(label));
            foreach (OwnCarView car in cars)
            {
                string text = wordings(car).FirstOrDefault(wording => VisibleWidth(wording) < cell) ?? "--";
                line += text + new string(' ', Math.Max(0, cell - VisibleWidth(text)));
            }

            return line.TrimEnd();
        }

        string Position(OwnCarView car)
        {
            RaceTimingRow? row = view.TimingRows?.FirstOrDefault(item => item.IsPlayerCar && item.DriverName == car.DriverName);
            return row?.PitStatus == "Retired" ? "OUT"
                : view.OnGrid && car.GridPosition is int grid ? $"GRID {grid}"
                : row is null ? "P-" : $"P{row.Position}";
        }

        string Heading(OwnCarView car, string text)
        {
            bool selected = car.CarNumber == view.SelectedCar;
            return selected ? _theme.Good($"{_theme.OwnCarMarker}{text}") : _theme.Section(text);
        }

        string ShortHeading(OwnCarView car)
        {
            string position = Position(car).Replace("GRID ", "P");
            // Room for the marker, the car number and a space each side of the name.
            int name = cell - 1 - _theme.OwnCarMarker.Length - 3 - position.Length;
            return Heading(car, $"{car.CarNumber} {Shorten(LastName(car.DriverName).ToUpperInvariant(), Math.Max(1, name))} {position}");
        }

        string LastLap(OwnCarView car) =>
            view.TimingRows?.FirstOrDefault(item => item.DriverName == car.DriverName)?.LastLap ?? "--";
        string[] Tyres(OwnCarView car)
        {
            if (car.TyreCompound is null)
            {
                return new[] { "--" };
            }

            string tyre = _theme.Tyre(car.TyreCompound);
            if (view.OnGrid)
            {
                return new[] { $"{tyre} new" };
            }

            string age = $"{FormatNumber(car.TyreAgeLaps)}L";
            if (car.TyreWearPercent is not double wear)
            {
                return new[] { $"{tyre} {age}" };
            }

            string worn = $"{wear.ToString("0", CultureInfo.InvariantCulture)}%";
            string coloured = wear >= 85 ? _theme.Bad(worn) : wear >= 60 ? _theme.Warning(worn) : _theme.Good(worn);
            return new[] { $"{tyre} {age} {coloured} worn", $"{tyre} {age} {coloured}" };
        }

        string[] Fuel(OwnCarView car)
        {
            string kg = FormatDouble(car.FuelMassKg, " kg");
            string laps = FormatDouble(car.FuelLapsRemaining, " laps");
            string mix = car.FuelMix is null or "Standard" ? string.Empty : $"{Dot}{car.FuelMix.ToLowerInvariant()}";
            if (view.OnGrid || car.FuelSpareKg is not double spare)
            {
                return new[] { $"{kg}{Dot}{laps}{mix}", kg };
            }

            string signed = spare.ToString("+0.0;-0.0;0.0", CultureInfo.InvariantCulture);
            string margin = spare < 0 ? _theme.Bad(signed) : _theme.Good(signed);
            return new[] { $"{kg}{Dot}{margin} spare{mix}", $"{kg} {margin}", kg };
        }

        string[] Battery(OwnCarView car)
        {
            string percent = car.BatteryChargePercent is int charge ? $"{charge}%" : "--";
            string mode = car.BatteryDeploymentMode ?? "--";
            return new[] { $"{_theme.Cool(_theme.PercentBar(car.BatteryChargePercent))} {percent} {mode}", $"{percent} {mode}", percent };
        }

        string[] Pace(OwnCarView car)
        {
            string pace = PlainPace(car.PaceMode);
            string styled = pace == "PUSH" ? _theme.Good(pace) : Markup.Escape(pace);
            return view.OnGrid ? new[] { styled } : new[] { $"{styled}{Dot}last {LastLap(car)}", $"{styled} {LastLap(car)}", styled };
        }

        return WallPanel(
            title,
            new[]
            {
                new WallLine(0, Line(string.Empty, car => new[]
                {
                    Heading(car, $"CAR {car.CarNumber}{Dot}{LastName(car.DriverName).ToUpperInvariant()}  {Position(car)}"),
                    Heading(car, $"{car.CarNumber} {LastName(car.DriverName).ToUpperInvariant()} {Position(car)}"),
                    ShortHeading(car),
                    Heading(car, $"CAR {car.CarNumber}")
                })),
                new WallLine(1, Line("TYRES", Tyres)),
                new WallLine(3, Line("FUEL", Fuel)),
                new WallLine(4, Line("ERS", Battery)),
                new WallLine(2, Line("PACE", Pace)),
                new WallLine(5, Line("ORDERS", car =>
                {
                    string orders = string.IsNullOrEmpty(car.Orders) ? "none" : car.Orders;
                    return new[] { Markup.Escape(orders), Markup.Escape(Fit(orders, Math.Max(3, cell - 1))) };
                }))
            },
            height);
    }

    private static string LastName(string name) => name[(name.LastIndexOf(' ') + 1)..];

    // ---- Strategy --------------------------------------------------------------

    /// <param name="summary">The race view's version: the next decision and the plans, without the numbers behind them.</param>
    private Panel WallStrategy(RaceView view, int inner, int height, bool summary = false)
    {
        string title = view.SelectedCar > 0 ? $"STRATEGY{Dot}PLANS FOR CAR {view.SelectedCar}" : "STRATEGY";
        RaceStrategyView? strategy = view.Strategy;
        if (strategy is null)
        {
            return BuildPanel(title, "No projection.");
        }

        var lines = new List<WallLine>();
        int nextLap = view.CurrentLap + 1;
        string window = $"L{strategy.WindowStartLap}" +
            (strategy.WindowEndLap == strategy.WindowStartLap ? string.Empty : $"-{strategy.WindowEndLap}");
        bool open = strategy.WindowStartLap <= nextLap && strategy.WindowEndLap >= nextLap;
        string traffic = strategy.TrafficLevel is null or "Clear" ? string.Empty : ", traffic";
        lines.Add(new WallLine(0, summary ? NextDecision(view, strategy, inner) : OneLine(
            inner,
            _theme.Muted("WINDOW ") + (strategy.WindowStartLap is null
                ? Markup.Escape(strategy.PitWindow?.Value ?? "--")
                : open ? _theme.Good($"OPEN {window}") : window),
            _theme.Muted("PIT LOSS ") + FormatDouble(strategy.PitLossSeconds, "s"),
            view.OnGrid
                ? string.Empty
                : _theme.Muted("REJOIN ") + Markup.Escape((strategy.RejoinPosition?.Value ?? "--") + traffic))));
        if (view.Flag is RaceFlagState.SafetyCar or RaceFlagState.VirtualSafetyCar)
        {
            lines.Add(new WallLine(1, _theme.Warning(Fit(
                $"SAFETY CAR: a stop now saves {strategy.SafetyCarPitTimeSaved?.Value ?? "--"}",
                inner))));
        }

        if (!summary && strategy.Tyres is { Count: > 0 } tyres)
        {
            lines.Add(new WallLine(6, OneLine(inner, tyres
                .Select((tyre, index) => (index == 0 ? _theme.Muted("DEG ") : string.Empty) + _theme.Tyre(tyre.Tyre) +
                    " " + tyre.SecondsPerLap.ToString("+0.00", CultureInfo.InvariantCulture) + "s/lap" +
                    (tyre.CliffLap is int cliff ? $", cliff ~L{cliff}" : string.Empty))
                .ToArray())));
        }

        IReadOnlyList<RacePlan> plans = strategy.Plans ?? Array.Empty<RacePlan>();
        if (plans.Count > 0)
        {
            lines.Add(new WallLine(9, string.Empty));
            const int NameWidth = 21;
            // Letter, name, places, seconds and tag round the bar; the tag goes first when there is no room.
            int fixedWidth = 2 + NameWidth + 1 + 6 + 1 + 6;
            int bar = Math.Min(view.TotalLaps, inner - fixedWidth - 9);
            bool roomForBar = bar >= 10;
            if (roomForBar)
            {
                lines.Add(new WallLine(7, _theme.Muted("  " + "PLAN".PadRight(NameWidth)) + LapScale(view, bar) + _theme.Muted(" FINISH")));
            }

            for (int index = 0; index < plans.Count; index++)
            {
                RacePlan plan = plans[index];
                string finish = FinishOf(plan);
                string delta = plan.DeltaSeconds.ToString("+0.0;-0.0;+0.0", CultureInfo.InvariantCulture) + "s";
                string tag = plan.Kind switch
                {
                    RacePlanKind.Pick => _theme.Good(_theme.Ascii ? "* pick" : "★ pick"),
                    RacePlanKind.IfRain => _theme.Cool("if rain"),
                    RacePlanKind.TwoStop => _theme.Muted("risky"),
                    RacePlanKind.StopNow when traffic.Length > 0 => _theme.Muted("traffic"),
                    _ => string.Empty
                };
                string start = _theme.Header($"{(char)('A' + index)} ") +
                    Markup.Escape(Fit(PlanName(plan), NameWidth).PadRight(roomForBar ? NameWidth : 0)) +
                    (roomForBar ? PlanBar(view, plan, bar) : string.Empty);
                // On a narrow wall the pick's star says more than its zero seconds.
                string[] rest = plan.Kind == RacePlanKind.Pick && !roomForBar
                    ? new[] { start, _theme.Header(finish), tag }
                    : roomForBar
                        ? new[] { start + " " + _theme.Header(finish.PadRight(6)) + $" {delta,6} {tag}" }
                        : new[] { start, _theme.Header(finish), delta, tag };
                lines.Add(new WallLine(index switch { 0 => 0, 1 => 3, _ => 4 }, OneLine(inner, rest)));
            }

            lines.Add(new WallLine(9, string.Empty));
        }

        if (!summary && !view.OnGrid && strategy.RivalProjections is { Count: > 0 } rivals)
        {
            lines.Add(new WallLine(5, OneLine(inner, rivals
                .Select((rival, index) => (index == 0 ? _theme.Muted("UNDERCUT ") : string.Empty) +
                    Markup.Escape(LastName(rival.DriverName)) + " " + Signed(rival.Undercut?.Value))
                .ToArray())));
        }

        if (view.OnGrid)
        {
            lines.Add(new WallLine(5, _theme.Muted(Fit("Before the start, places are ranges and times estimates.", inner))));
        }

        if (!string.IsNullOrWhiteSpace(strategy.Recommendation))
        {
            const string Label = "ENGINEER";
            string[] wrapped = Wrap($"{Label} {strategy.Recommendation}", inner).ToArray();
            string Styled(string line, int index) =>
                index == 0 ? _theme.Muted(Label) + Markup.Escape(line[Label.Length..]) : Markup.Escape(line);
            lines.AddRange(wrapped.Select((line, index) => new WallLine(
                index == 0 ? 1 : 2,
                Styled(line, index),
                index + 1 < wrapped.Length ? Styled(Shorten($"{line} {wrapped[index + 1]}", inner), index) : null)));
        }

        return WallPanel(title, lines, height);
    }

    /// <summary>Green for time gained, red for time lost.</summary>
    private string Signed(string? value) =>
        value is null ? "--" : value.StartsWith('-') ? _theme.Bad(value) : _theme.Good(value);

    private static string PlanName(RacePlan plan)
    {
        if (plan.Stints.Count == 1)
        {
            return "no stop, stay out";
        }

        string tyre = plan.Stints[1].Tyre switch
        {
            TyreCompound.Intermediate => "inters",
            TyreCompound other => other.ToString().ToLowerInvariant() + "s"
        };
        int lap = plan.Stints[0].ToLap;
        return plan.Kind == RacePlanKind.StopNow ? $"stop now, {tyre}"
            : plan.Stints.Count > 2 ? $"{plan.Stints.Count - 1} stops L{lap}, L{plan.Stints[1].ToLap}"
            : $"1 stop L{lap}, {tyre}";
    }

    /// <summary>The lap a column of a bar <paramref name="width"/> wide stands for.</summary>
    private static int LapAt(int column, int width, int laps) => column * laps / width + 1;

    /// <summary>Lap numbers over the plan bars, with a marker at the lap being run.</summary>
    private string LapScale(RaceView view, int width)
    {
        char[] scale = new string(' ', width).ToCharArray();
        foreach (int lap in Enumerable.Range(1, view.TotalLaps).Where(lap => lap == 1 || lap % 5 == 0))
        {
            string text = lap.ToString(CultureInfo.InvariantCulture);
            int column = (lap - 1) * width / view.TotalLaps;
            if (column + text.Length <= width &&
                Enumerable.Range(Math.Max(0, column - 1), text.Length + (column > 0 ? 1 : 0)).All(at => scale[at] == ' '))
            {
                text.CopyTo(0, scale, column, text.Length);
            }
        }

        int now = Math.Min(width - 1, Math.Min(view.CurrentLap, view.TotalLaps - 1) * width / view.TotalLaps);
        // A number the marker lands on would be left in pieces.
        for (int at = now; at >= 0 && scale[at] != ' '; at--)
        {
            scale[at] = ' ';
        }

        for (int at = now + 1; at < width && scale[at] != ' '; at++)
        {
            scale[at] = ' ';
        }

        string line = new(scale);
        return _theme.Muted(line[..now]) + _theme.Good(_theme.Ascii ? "v" : "▼") + _theme.Muted(line[(now + 1)..]);
    }

    private string PlanBar(RaceView view, RacePlan plan, int width)
    {
        var bar = new System.Text.StringBuilder();
        for (int column = 0; column < width; column++)
        {
            int from = LapAt(column, width, view.TotalLaps);
            int to = Math.Max(from, LapAt(column + 1, width, view.TotalLaps) - 1);
            if (to < plan.Stints[0].FromLap)
            {
                bar.Append(_theme.Muted(_theme.Ascii ? "." : "▁"));
            }
            else if (plan.Stints.SkipLast(1).Any(stint => stint.ToLap >= from && stint.ToLap <= to))
            {
                bar.Append(_theme.Header(_theme.Ascii ? "v" : "▼"));
            }
            else
            {
                RacePlanStint stint = plan.Stints.First(item => item.ToLap >= to);
                bar.Append(_theme.OnTyre(stint.Tyre, _theme.Ascii ? TyreLetter(stint.Tyre) : "▄"));
            }
        }

        return bar.ToString();
    }

    // ---- Battle ----------------------------------------------------------------

    private Panel WallBattle(RaceView view, int inner, int height)
    {
        IReadOnlyList<BattleView> battles = view.Battles ?? Array.Empty<BattleView>();
        string title = view.OnGrid ? $"BATTLE{Dot}THE START" : "BATTLE";
        if (battles.Count == 0)
        {
            return BuildPanel(title, "No car to fight.");
        }

        var lines = new List<WallLine>();
        foreach (BattleView own in battles.OrderBy(battle => battle.CarNumber))
        {
            BattleProjection battle = own.Battle;
            int rank = own.CarNumber == view.SelectedCar ? 0 : 1;
            bool threat = !battle.OpponentAhead && !battle.TeamMate;
            string Coloured(string text) => threat ? _theme.Bad(text) : _theme.Good(text);
            string arrow = battle.OpponentAhead ? _theme.Ascii ? "->" : "▶" : _theme.Ascii ? "<-" : "◀";
            bool roomy = inner >= 60;
            string me = roomy
                ? $"CAR {own.CarNumber} {LastName(own.DriverName).ToUpperInvariant()} P{battle.Position}"
                : $"{own.CarNumber} P{battle.Position}";
            string rival = $"{(roomy ? battle.OpponentName : LastName(battle.OpponentName))} P{battle.OpponentPosition}";
            string mate = battle.TeamMate ? _theme.Muted(roomy ? " (team-mate)" : " (mate)") : string.Empty;
            if (view.OnGrid)
            {
                lines.Add(new WallLine(rank, OneLine(
                    inner,
                    _theme.Header(me),
                    _theme.Muted(battle.OpponentAhead ? "ahead " : "behind ") + Markup.Escape(rival) + mate,
                    _theme.Muted("on ") + _theme.Tyre(battle.OpponentTyre))));
                continue;
            }

            string closing = battle.ClosingSecondsPerLap switch
            {
                null => _theme.Muted("rate from two clean laps"),
                double rate when Math.Abs(rate) < 0.05 => _theme.Muted("gap steady"),
                double rate when rate > 0 => _theme.Muted("closing ") + Coloured($"{rate.ToString("0.00", CultureInfo.InvariantCulture)}s/lap"),
                double rate => _theme.Muted("opening ") + $"{(-rate).ToString("0.00", CultureInfo.InvariantCulture)}s/lap"
            };
            string gap = $"{battle.GapSeconds.ToString("0.00", CultureInfo.InvariantCulture)}s";
            string chance = battle.ChancePercent is int percent ? $"{percent}%" : string.Empty;
            string trend = battle.GapTrend.Count < 2
                ? string.Empty
                : _theme.Sparkline(battle.GapTrend.Select(value => (double?)value).ToArray());
            lines.Add(new WallLine(rank, OneLine(
                inner,
                _theme.Header(me) + $" {arrow} " + (threat ? _theme.Bad(rival) : Markup.Escape(rival)) + mate,
                (roomy ? _theme.Muted("gap ") : string.Empty) + (battle.GapSeconds <= 1 ? Coloured(gap) : gap),
                !roomy && battle.ChancePercent > 0 ? _theme.Muted("pass ") + Coloured(chance) : string.Empty,
                trend.Length == 0 ? string.Empty : Coloured(trend),
                roomy ? closing : string.Empty)));

            string range = battle.GapSeconds <= 1 ? "in passing range"
                : battle.InRangeLap is int lap ? $"in passing range by L{lap}"
                : "not in passing range";
            lines.Add(new WallLine(4 + rank, OneLine(
                inner,
                "  " + (battle.GapSeconds <= 1 ? Coloured(range) : _theme.Muted(range)),
                _theme.Muted("tyres ") + $"{_theme.Tyre(own.Tyre)} {own.TyreAge}L " + _theme.Muted("vs") +
                    $" {_theme.Tyre(battle.OpponentTyre)} {battle.OpponentTyreAge}L")));
            string advice = battle.Call switch
            {
                BattleCall.Attack => "attack",
                BattleCall.Defend => "defend",
                _ => "hold pace"
            };
            string call = _theme.Good($"{(_theme.Ascii ? ">" : "▶")} {advice}");
            lines.Add(new WallLine(2 + rank, battle.ChancePercent is int odds
                ? OneLine(
                    inner,
                    "  " + _theme.Muted($"pass chance by L{battle.ChanceByLap} ") +
                        (odds >= 15 ? Coloured($"{_theme.PercentBar(odds, 10)} {odds}%") : _theme.Muted($"{_theme.PercentBar(odds, 10)} {odds}%")),
                    call)
                : "  " + _theme.Muted(inner >= 36 ? "no pass chance yet" : "no chance yet") + "  " + call));
            lines.Add(new WallLine(9, string.Empty));
        }

        if (view.OnGrid)
        {
            lines.Add(new WallLine(3, string.Empty));
            const string Gaps = "Gaps show from lap 1, closing rates and pass chances from lap 2.";
            string[] told = inner >= Gaps.Length ? new[] { Gaps } : new[] { "Gaps show from lap 1,", "pass chances from lap 2." };
            lines.AddRange(told.Select(line => new WallLine(2, _theme.Muted(Fit(line, inner)))));
        }

        return WallPanel(title, lines, height);
    }

    // ---- Weather ---------------------------------------------------------------

    /// <param name="summary">The race view's version: the surface and the rain, without temperatures, humidity and wind.</param>
    private Panel WallWeather(RaceView view, int inner, int height, bool summary = false)
    {
        WeatherView? weather = view.Weather;
        var lines = new List<WallLine>();
        string title = "WEATHER";
        if (weather is null)
        {
            lines.Add(new WallLine(0, _theme.Muted("No weather data.")));
        }
        else
        {
            WeatherForecastPoint[] forecast = (weather.Forecast ?? Array.Empty<WeatherForecastPoint>())
                .Take((inner - 7) / 4)
                .ToArray();
            if (forecast.Length > 0)
            {
                title += $"{Dot}RAIN FORECAST L{forecast[0].Lap}-L{forecast[^1].Lap}";
            }

            if (!summary)
            {
                lines.Add(new WallLine(3, OneLine(
                    inner,
                    _theme.Muted("NOW ") + $"AIR {FormatDouble(weather.AirTemperatureCelsius, TemperatureUnit)}",
                    $"TRACK {FormatDouble(weather.TrackTemperatureCelsius, TemperatureUnit)}",
                    weather.HumidityPercent is int humidity ? $"HUM {humidity}%" : string.Empty,
                    weather.WindSpeedKph is double wind ? $"WIND {FormatDouble(wind, " km/h")}" : string.Empty)));
            }

            string rain = weather.RainLikelyLap is int likely
                ? _theme.Cool(likely - view.CurrentLap <= 1 ? "rain next lap" : $"rain in {likely - view.CurrentLap} laps")
                : _theme.Muted("rain ") + (weather.RainProbabilityPercent is int now ? $"{now}%" : "--");
            lines.Add(new WallLine(0, OneLine(
                inner,
                _theme.Muted("SURFACE ") + _theme.Wetness(weather.Wetness).ToLowerInvariant() +
                    $"{Dot}grip {weather.GripIndex?.ToString("0.00", CultureInfo.InvariantCulture) ?? "--"}",
                rain)));
            if (forecast.Length > 0)
            {
                int chartRows = height >= 11 ? 3 : 1;
                lines.Add(new WallLine(9, string.Empty));
                lines.AddRange(RainChart(forecast, chartRows).Select(row => new WallLine(4, "       " + row)));
                string Cells(string label, Func<WeatherForecastPoint, string> text) =>
                    _theme.Muted(label.PadRight(7)) + string.Concat(forecast.Select(point =>
                        RainStyle(point.RainProbabilityPercent, text(point).PadRight(4)))).TrimEnd();
                lines.Add(new WallLine(5, Cells("RAIN %", point => point.RainProbabilityPercent?.ToString(CultureInfo.InvariantCulture) ?? "?")));
                lines.Add(new WallLine(4, Cells("LAP", point => point.Lap.ToString(CultureInfo.InvariantCulture))));
                lines.Add(new WallLine(9, string.Empty));
            }

            if (!string.IsNullOrWhiteSpace(weather.EngineerAdvice))
            {
                lines.Add(new WallLine(2, _theme.Muted("ADVICE ") + Markup.Escape(Shorten(weather.EngineerAdvice, inner - 7))));
            }

            if (!summary && weather.ForecastConfidence is EstimateConfidence confidence)
            {
                lines.Add(new WallLine(8, _theme.Muted("CONFIDENCE ") + confidence.ToString().ToLowerInvariant()));
            }
        }

        RaceControlMessageView[] control = (view.RaceControl?.Messages ?? Array.Empty<RaceControlMessageView>()).TakeLast(3).ToArray();
        if (control.Length == 0)
        {
            lines.Add(new WallLine(6, _theme.Section("RACE CONTROL ") + _theme.Muted(view.OnGrid ? "Cars on the grid." : "No incidents.")));
        }

        for (int index = 0; index < control.Length; index++)
        {
            RaceControlMessageView message = control[index];
            bool newest = index == control.Length - 1;
            string start = $"L{message.Lap ?? 0} {_theme.RaceControlTag(message.Type)} ";
            string label = inner >= 60 ? _theme.Section("RACE CONTROL ") : string.Empty;
            lines.Add(new WallLine(
                newest ? 1 : 7,
                label + start + Markup.Escape(Shorten(message.Description, inner - VisibleWidth(label + start)))));
        }

        return WallPanel(title, lines, height);
    }

    private string TemperatureUnit => _theme.Ascii ? "C" : "°C";

    private string RainStyle(int? percent, string text) =>
        percent >= 30 ? _theme.Cool(text) : _theme.Muted(text);

    /// <summary>The forecast as columns <paramref name="rows"/> characters high.</summary>
    private IEnumerable<string> RainChart(IReadOnlyList<WeatherForecastPoint> forecast, int rows)
    {
        string levels = _theme.Ascii ? " .:-=+*##" : " ▁▂▃▄▅▆▇█";
        for (int row = rows - 1; row >= 0; row--)
        {
            yield return string.Concat(forecast.Select(point =>
            {
                double filled = Math.Clamp(point.RainProbabilityPercent ?? 0, 0, 100) / 100d * rows * 8 - row * 8;
                return RainStyle(point.RainProbabilityPercent, $"{levels[(int)Math.Clamp(Math.Round(filled), 0, 8)]}   ");
            }));
        }
    }
}
