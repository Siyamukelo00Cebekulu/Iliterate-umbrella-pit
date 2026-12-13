using System.Globalization;
using PaddockMaster.Cli.RaceDisplay.Layouts;
using Spectre.Console;
using Spectre.Console.Rendering;

namespace PaddockMaster.Cli.RaceDisplay;

/// <summary>
/// The pit wall on bigger terminals: timing beside your car, strategy, battle
/// (wide only) and radio, with timing gaining columns as the width allows, and a row of
/// weather, telemetry (wide only) and commentary below.
/// Every panel is given a fixed size its content fits, so nothing is cropped
/// or wrapped out of its box.
/// </summary>
public sealed partial class PitWallScreenRenderer
{
    private IRenderable BuildLargeLayout(RaceView view, int width, int height, int speedMultiplier, PitWallLayoutMode mode)
    {
        bool wide = mode == PitWallLayoutMode.Wide;
        int bottomHeight = wide ? 10 : 8;
        int mainHeight = Math.Max(10, height - StatusBarHeight - bottomHeight - CommandLineHeight);
        int sideWidth = Math.Clamp(width * 2 / 5, 48, 72);
        int sideInner = sideWidth - PanelChrome;

        // The side column: car, strategy and battle take the rows their content
        // needs, the radio keeps at least RadioMinimum, and anything that still
        // does not fit is cut at a whole line rather than wrapped out of its box.
        const int RadioMinimum = 6;
        int budget = Math.Max(6, mainHeight - RadioMinimum);
        List<string> strategyLines = LargeStrategyLines(view.Strategy, view.Flag, sideInner);
        int strategyWanted = strategyLines.Count + 2;
        List<string> carLines = LargeCarLines(view, sideInner, full: true);
        if (carLines.Count + 2 + Math.Min(strategyWanted, 6) > budget)
        {
            carLines = LargeCarLines(view, sideInner, full: false);
        }

        int carHeight = Math.Min(carLines.Count + 2, Math.Max(3, budget - 3));
        int strategyHeight = Math.Min(strategyWanted, budget - carHeight);
        List<string> battleLines = LargeBattleLines(view.Battles, sideInner);
        int battleHeight = wide ? Math.Min(battleLines.Count + 2, budget - carHeight - strategyHeight) : 0;
        if (battleHeight < 3)
        {
            battleHeight = 0;
        }

        int radioHeight = mainHeight - carHeight - strategyHeight - battleHeight;

        var side = new List<Layout> { new Layout("Car").Size(carHeight) };
        if (strategyHeight >= 3)
        {
            side.Add(new Layout("Strategy").Size(strategyHeight));
        }

        if (battleHeight > 0)
        {
            side.Add(new Layout("Battle").Size(battleHeight));
        }

        side.Add(new Layout("Radio"));

        var root = new Layout("Root").SplitRows(
            new Layout("Status").Size(StatusBarHeight),
            new Layout("Main").Size(mainHeight),
            new Layout("Bottom").Size(bottomHeight),
            new Layout("CommandLine").Size(CommandLineHeight));
        root["Main"].SplitColumns(
            new Layout("Timing"),
            new Layout("Side").Size(sideWidth));
        root["Side"].SplitRows(side.ToArray());
        root["Bottom"].SplitColumns(wide
            ? new[] { new Layout("Weather"), new Layout("Telemetry"), new Layout("Commentary") }
            : new[] { new Layout("Weather"), new Layout("Commentary") });

        root["Status"].Update(BuildLargeStatusLine(view, speedMultiplier, width));
        root["Timing"].Update(Fill(
            BuildSizedTimingPanel(view.TimingRows ?? Array.Empty<RaceTimingRow>(), width - sideWidth, mainHeight),
            mainHeight));
        root["Car"].Update(Fill(LinesPanel("CAR", carLines, carHeight), carHeight));
        if (strategyHeight >= 3)
        {
            root["Strategy"].Update(Fill(LinesPanel("STRATEGY", strategyLines, strategyHeight), strategyHeight));
        }

        if (battleHeight > 0)
        {
            root["Battle"].Update(Fill(LinesPanel("BATTLE", battleLines, battleHeight), battleHeight));
        }

        root["Radio"].Update(Fill(BuildCompactRadioPanel(view, sideInner, radioHeight - 2, countUnread: true), radioHeight));
        root["Weather"].Update(Fill(BuildWeatherPanel(view.Weather, view.RaceControl), bottomHeight));
        root["Commentary"].Update(Fill(BuildCommentaryPanel(view.Commentary), bottomHeight));
        if (wide)
        {
            root["Telemetry"].Update(Fill(BuildTelemetryPanel(view.Telemetry), bottomHeight));
        }

        root["CommandLine"].Update(Fill(BuildCompactCommandLine(view, width - PanelChrome), CommandLineHeight));
        return root;
    }

    /// <summary>One status line: the name, then lap, clock, speed and flag, then
    /// weather, phase and pit lane while they fit.</summary>
    private IRenderable BuildLargeStatusLine(RaceView view, int speedMultiplier, int width)
    {
        string lap = view.CurrentSector > 0
            ? $"LAP {Math.Min(view.CurrentLap + 1, view.TotalLaps)}/{view.TotalLaps} S{view.CurrentSector}"
            : $"LAP {view.CurrentLap}/{view.TotalLaps}";
        string time = view.RaceTime?.ToString(@"hh\:mm\:ss", CultureInfo.InvariantCulture) ?? "--:--:--";
        string speed = view.IsPaused ? "PAUSED" : $"SPEED {speedMultiplier}x";
        string name = _theme.Ascii ? "PADDOCK MASTER - PIT WALL" : "PADDOCK MASTER · PIT WALL";
        var parts = new List<string>
        {
            _theme.Section(name),
            _theme.Header($"{lap} {BuildProgressBar(view.CurrentLap, view.TotalLaps)}  {time}  {speed}"),
            _theme.Flag(view.Flag)
        };
        string[] extras =
        {
            _theme.Header(FormatHeaderWeather(view.Weather)),
            _theme.Header(view.Phase.ToString().ToUpperInvariant()),
            _theme.Header($"PIT LANE {(view.PitLaneOpen ? "OPEN" : "CLOSED")}")
        };
        int used = parts.Sum(VisibleWidth) + 2 * (parts.Count - 1);
        foreach (string extra in extras)
        {
            if (used + 2 + VisibleWidth(extra) > width - 1)
            {
                break;
            }

            parts.Add(extra);
            used += 2 + VisibleWidth(extra);
        }

        return new Markup(string.Join("  ", parts));
    }

    /// <summary>The selected car first. Full: every reading for each car,
    /// flowed into the width. Otherwise the selected car in full and the
    /// others on one line each.</summary>
    private List<string> LargeCarLines(RaceView view, int inner, bool full)
    {
        IReadOnlyList<OwnCarView>? cars = view.OwnCars;
        if (cars is null || cars.Count == 0)
        {
            return new List<string> { Markup.Escape("No car data.") };
        }

        OwnCarView selected = cars.FirstOrDefault(car => car.CarNumber == view.SelectedCar) ?? cars[0];
        string separator = _theme.Ascii ? "-" : "·";
        var lines = new List<string>();
        foreach (OwnCarView car in cars.OrderBy(car => ReferenceEquals(car, selected) ? 0 : 1))
        {
            bool isSelected = ReferenceEquals(car, selected);
            RaceTimingRow? row = view.TimingRows?.FirstOrDefault(timing =>
                timing.IsPlayerCar && timing.DriverName == car.DriverName);
            string position = row is null ? string.Empty : $" P{row.Position}";
            if (!full && !isSelected)
            {
                lines.Add(_theme.Muted(Fit(
                    $"  {CarLabel(car, separator)}{position} {PlainPace(car.PaceMode)} " +
                    $"{TyreLetter(car)}{FormatNumberWithSuffix(car.TyreAgeLaps, "L")}",
                    inner)));
                continue;
            }

            lines.Add(
                (isSelected ? $"{_theme.Header(_theme.OwnCarMarker)} " : "  ") +
                _theme.Section(Fit(CarLabel(car, separator) + position, inner - 2)));
            lines.AddRange(Flow(new[]
            {
                $"TYRE {_theme.Tyre(car.TyreCompound)} {FormatNumberWithSuffix(car.TyreAgeLaps, "L")}",
                $"PACE {FormatPaceMode(car.PaceMode)}",
                $"WEAR {FormatCorners(car.TyreWearPercent, "%")}",
                $"TEMP {FormatCorners(car.TyreTemperatureCelsius, TemperatureUnit)}",
                $"CLIFF {_theme.Estimate(car.TyreCliffWindow)}",
                $"FUEL {FormatDouble(car.FuelMassKg, " kg")} / {FormatDouble(car.FuelLapsRemaining, " laps")}",
                $"BURN {FormatDouble(car.FuelBurnKgPerLap, " kg/lap")}",
                $"MIX {FormatValue(car.FuelMix)}",
                $"FUEL MARGIN {_theme.Estimate(car.FuelMarginToFinish)}",
                $"BATTERY {FormatBatteryCharge(car.BatteryChargePercent)} {FormatValue(car.BatteryDeploymentMode)}",
                $"ENG {FormatPercent(car.EngineHealthPercent)}",
                $"BRK {FormatPercent(car.BrakeHealthPercent)}",
                $"GBX {FormatPercent(car.GearboxHealthPercent)}",
                $"DAMAGE {FormatDouble(car.DamagePercent, "%")}",
                $"TEMPS ENG {FormatDouble(car.EngineTemperatureCelsius, TemperatureUnit)} " +
                    $"BRK {FormatDouble(car.BrakeTemperatureCelsius, TemperatureUnit)} " +
                    $"GBX {FormatDouble(car.GearboxTemperatureCelsius, TemperatureUnit)}",
                $"STINT {FormatValue(car.CurrentStintPlan)}",
                $"ORDERS {FormatValue(car.ObedienceHint)}",
                $"MOOD {FormatValue(car.MoodHint)}"
            }, inner));
        }

        return lines;
    }

    private List<string> LargeStrategyLines(RaceStrategyView? strategy, RaceFlagState flag, int inner)
    {
        if (strategy is null)
        {
            return new List<string> { Markup.Escape("No projection.") };
        }

        var fields = new List<string>
        {
            $"WINDOW {_theme.Estimate(strategy.PitWindow)}",
            $"NEXT {_theme.Tyre(strategy.NextTyre)}",
            $"STOPS {FormatNumber(strategy.PlannedStops)}",
            $"PIT DELTA {_theme.Estimate(strategy.TimeLostIfPittingNow)}",
            $"REJOIN {_theme.Estimate(strategy.RejoinPosition)}",
            $"TRAFFIC {FormatValue(strategy.TrafficLevel)}"
        };
        if (flag is RaceFlagState.SafetyCar or RaceFlagState.VirtualSafetyCar)
        {
            fields.Add($"SC PIT TIME SAVED {_theme.Estimate(strategy.SafetyCarPitTimeSaved)}");
        }

        List<string> lines = Flow(fields, inner);
        if (!string.IsNullOrWhiteSpace(strategy.Recommendation))
        {
            lines.AddRange(Wrap("ENGINEER " + strategy.Recommendation, inner).Select(Markup.Escape));
        }

        if (strategy.RivalProjections is { Count: > 0 })
        {
            foreach (var projection in strategy.RivalProjections)
            {
                lines.AddRange(Flow(new[]
                {
                    Markup.Escape(Fit(projection.DriverName, 20)),
                    $"UNDERCUT {_theme.Estimate(projection.Undercut)}",
                    $"OVERCUT {_theme.Estimate(projection.Overcut)}"
                }, inner));
            }
        }
        else
        {
            lines.Add("UNDERCUT --  OVERCUT --");
        }

        return lines;
    }

    private List<string> LargeBattleLines(IReadOnlyList<BattleTargetView>? battles, int inner)
    {
        if (battles is null || battles.Count == 0)
        {
            return new List<string> { Markup.Escape("No car within range.") };
        }

        var lines = new List<string>();
        foreach (BattleTargetView battle in battles)
        {
            string relation = battle.Relation == BattleTargetRelation.Ahead ? "AHEAD" : "BEHIND";
            lines.AddRange(Flow(new[]
            {
                Markup.Escape(Fit($"{relation} {battle.DriverName}", inner)),
                $"INT {FormatDoubleStringWithUnit(battle.IntervalSeconds, "s")}",
                $"CLOSING {FormatDoubleStringWithUnit(battle.ClosingRateSecondsPerLap, "s/lap")}",
                $"CATCH {_theme.Estimate(battle.LapsToCatch)}",
                $"CHANCE {_theme.Estimate(battle.Probability)}"
            }, inner));
        }

        return lines;
    }

    /// <summary>Joins markup fields with two spaces, starting a new line
    /// whenever the next field would pass <paramref name="inner"/>.</summary>
    private static List<string> Flow(IEnumerable<string> fields, int inner)
    {
        var lines = new List<string>();
        string line = string.Empty;
        int used = 0;
        foreach (string field in fields)
        {
            int width = VisibleWidth(field);
            if (used > 0 && used + 2 + width > inner)
            {
                lines.Add(line);
                line = string.Empty;
                used = 0;
            }

            line += (used > 0 ? "  " : string.Empty) + field;
            used += (used > 0 ? 2 : 0) + width;
        }

        if (used > 0)
        {
            lines.Add(line);
        }

        return lines;
    }

    private Panel LinesPanel(string title, IReadOnlyList<string> lines, int height) =>
        BuildMarkupPanel(title, string.Join(Environment.NewLine, lines.Take(Math.Max(1, height - 2))));

    private static int VisibleWidth(string markup) => Markup.Remove(markup + "|").Length - 1;

    /// <summary>
    /// Timing as fixed-width lines: position, driver, gap and tyre always, then
    /// interval, last lap, best lap, stops and team as the width allows. The
    /// title says how many cars are shown when they do not all fit.
    /// </summary>
    private Panel BuildSizedTimingPanel(IReadOnlyList<RaceTimingRow> rows, int panelWidth, int panelHeight)
    {
        if (rows.Count == 0)
        {
            return BuildPanel("TIMING", "Waiting for timing.");
        }

        int inner = panelWidth - PanelChrome;
        int visibleRows = Math.Max(1, panelHeight - 3);
        int driverWidth = 14;
        int used = 3 + 1 + driverWidth + 1 + 8 + 1 + 4;
        bool Add(int columnWidth)
        {
            if (used + 1 + columnWidth > inner)
            {
                return false;
            }

            used += 1 + columnWidth;
            return true;
        }

        bool interval = Add(8);
        bool last = interval && Add(8);
        bool best = last && Add(8);
        bool stops = best && Add(3);
        // Codes and sectors only when the timing feed has them.
        bool code = stops && rows.Any(row => row.DriverCode is not null) && Add(4);
        bool sectors = stops && rows.Any(row => row.Sector1 is not null) && Add(7 * 3 + 2);
        bool team = Add(12);
        int spare = inner - used;
        int extraDriver = Math.Min(spare, 6);
        driverWidth += extraDriver;
        int teamWidth = team ? 12 + (spare - extraDriver) : 0;

        string Line(string position, string driver, string gap, string tyre, string intervalText, string lastText, string bestText, string stopsText, string codeText, string sectorText, string teamText)
        {
            string text = $"{position,3} {Pad(driver, driverWidth)} {gap,8} {Pad(tyre, 4)}";
            if (interval)
            {
                text += $" {intervalText,8}";
            }

            if (last)
            {
                text += $" {lastText,8}";
            }

            if (best)
            {
                text += $" {bestText,8}";
            }

            if (stops)
            {
                text += $" {stopsText,3}";
            }

            if (code)
            {
                text += $" {Pad(codeText, 4)}";
            }

            if (sectors)
            {
                text += $" {sectorText}";
            }

            if (team)
            {
                text += " " + Pad(teamText, teamWidth);
            }

            return text;
        }

        var lines = new List<string>
        {
            _theme.Muted(Line("P", "DRIVER", "GAP", "TYR", "INT", "LAST", "BEST", "PIT", "CODE", $"{"S1",7} {"S2",7} {"S3",7}", "TEAM"))
        };
        IReadOnlyList<RaceTimingRow> shown = SelectVisibleTimingRows(rows, visibleRows);
        foreach (RaceTimingRow row in shown)
        {
            bool retired = row.PitStatus == "Retired";
            string position = row.IsPlayerCar
                ? $"{_theme.OwnCarMarker}{row.Position}"
                : row.Position.ToString(CultureInfo.InvariantCulture);
            string line = Line(
                position,
                row.DriverName,
                retired ? "OUT" : row.Position == 1 ? "LEADER" : CompactGap(row.GapToLeader),
                $"{row.Tyre ?? "-"}{FormatNumber(row.TyreAge)}",
                row.Position == 1 || retired ? "--" : CompactGap(row.IntervalToAhead),
                row.LastLap ?? "--",
                row.BestLap ?? "--",
                row.PitStops?.ToString(CultureInfo.InvariantCulture) ?? "0",
                row.DriverCode ?? "--",
                $"{row.Sector1?.Time ?? "--",7} {row.Sector2?.Time ?? "--",7} {row.Sector3?.Time ?? "--",7}",
                row.TeamCode is null ? row.TeamName : $"{row.TeamCode} {row.TeamName}");
            lines.Add(row.IsPlayerCar ? _theme.Header(line) : retired ? _theme.Muted(line) : Markup.Escape(line));
        }

        string title = shown.Count < rows.Count ? $"TIMING · {shown.Count} OF {rows.Count}" : "TIMING";
        return new Panel(new Markup(string.Join(Environment.NewLine, lines)))
            .Header(_theme.Section(title))
            .Border(_theme.Border)
            .BorderColor(_theme.BorderColor);
    }

    private static string Pad(string text, int width) =>
        text.Length > width ? text[..Math.Max(0, width - 1)] + "…" : text.PadRight(width);
}
