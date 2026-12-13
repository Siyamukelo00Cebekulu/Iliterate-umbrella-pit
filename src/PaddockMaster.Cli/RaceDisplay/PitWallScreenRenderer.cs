using System.Globalization;
using PaddockMaster.Cli.RaceDisplay.Commands;
using PaddockMaster.Cli.RaceDisplay.Layouts;
using Spectre.Console;
using Spectre.Console.Rendering;

namespace PaddockMaster.Cli.RaceDisplay;

public sealed partial class PitWallScreenRenderer
{
    private const string Placeholder = "Panel will populate as race data becomes available.";
    private readonly Theme _theme;

    public PitWallScreenRenderer(Theme theme)
    {
        _theme = theme;
    }

    public IRenderable Build(
        RaceView view,
        int width,
        int height,
        int speedMultiplier = 1,
        PitWallScreenFocus focus = PitWallScreenFocus.PitWall)
    {
        PitWallLayoutMode mode = PitWallLayoutSelector.Select(width, height);
        if (mode == PitWallLayoutMode.TooSmall)
        {
            return new Panel(new Markup(
                    _theme.Header("Terminal too small") + Environment.NewLine +
                    _theme.Muted("Resize to at least 80 columns by 24 rows to view the pit wall.")))
                .Border(_theme.Border)
            .BorderColor(_theme.BorderColor);
        }

        if (view.Phase == RaceSessionPhase.Finished)
        {
            return BuildClassificationScreen(view);
        }

        if (mode == PitWallLayoutMode.Compact)
        {
            return focus switch
            {
                PitWallScreenFocus.PitWall => BuildCompactLayout(view, width, height, speedMultiplier),
                PitWallScreenFocus.Map => BuildMapScreen(view, width, height, speedMultiplier),
                _ => BuildCompactFocusScreen(view, width, height, speedMultiplier, focus)
            };
        }

        if (focus == PitWallScreenFocus.Map)
        {
            return BuildMapScreen(view, width, height, speedMultiplier);
        }

        if (focus != PitWallScreenFocus.PitWall)
        {
            return BuildFocusScreen(view, width, height, speedMultiplier, focus);
        }

        Layout root = mode == PitWallLayoutMode.Wide
            ? BuildWideLayout()
            : BuildStandardLayout();
        root["Header"].Update(BuildHeader(view, speedMultiplier));
        UpdatePanels(root, view, mode);
        root["CommandLine"].Update(BuildCommandLine(view));
        return root;
    }

    private IRenderable BuildFocusScreen(
        RaceView view,
        int width,
        int height,
        int speedMultiplier,
        PitWallScreenFocus focus)
    {
        PitWallLayoutMode mode = PitWallLayoutSelector.Select(width, height);
        var root = new Layout("Root").SplitRows(
            new Layout("Header").Size(4),
            new Layout("Content"),
            new Layout("Footer").Size(3));
        root["Header"].Update(BuildHeader(view, speedMultiplier));
        root["Footer"].Update(BuildFocusFooter());

        switch (focus)
        {
            case PitWallScreenFocus.Timing:
                root["Content"].Update(BuildTimingPanel(
                    view.TimingRows ?? Array.Empty<RaceTimingRow>(),
                    mode));
                break;
            case PitWallScreenFocus.Telemetry:
                root["Content"].Update(BuildTelemetryPanel(view.Telemetry));
                break;
            case PitWallScreenFocus.Strategy:
                Layout strategyContent = new Layout("StrategyContent");
                strategyContent.SplitColumns(
                    new Layout("Strategy"),
                    new Layout("Battle"));
                strategyContent["Strategy"].Update(
                    BuildStrategyPanel(view.Strategy, view.Flag));
                strategyContent["Battle"].Update(BuildBattlePanel(view.Battles));
                root["Content"].Update(strategyContent);
                break;
            case PitWallScreenFocus.Weather:
                root["Content"].Update(BuildWeatherPanel(view.Weather, view.RaceControl));
                break;
            case PitWallScreenFocus.PitWall:
                return Build(view, width, height, speedMultiplier);
            case PitWallScreenFocus.Map:
                return BuildMapScreen(view, width, height, speedMultiplier);
            default:
                throw new ArgumentOutOfRangeException(nameof(focus), focus, null);
        }

        return root;
    }

    private Panel BuildClassificationScreen(RaceView view)
    {
        if (view.Classification is not { Count: > 0 } classification)
        {
            return BuildPanel(
                "CHEQUERED FLAG - CLASSIFICATION",
                "Race finished. Classification data is unavailable.");
        }

        var table = new Table()
            .Border(TableBorder.None)
            .AddColumn(new TableColumn("POS").RightAligned())
            .AddColumn("DRIVER")
            .AddColumn("TEAM")
            .AddColumn(new TableColumn("LAPS").RightAligned())
            .AddColumn(new TableColumn("TOTAL").RightAligned())
            .AddColumn("STATUS");
        foreach (RaceClassificationRow row in classification.OrderBy(row => row.Position))
        {
            table.AddRow(
                row.Position.ToString(CultureInfo.InvariantCulture),
                Markup.Escape(row.DriverName),
                Markup.Escape(row.TeamName),
                row.LapsCompleted.ToString(CultureInfo.InvariantCulture),
                FormatDouble(row.TotalTimeSeconds, "s"),
                Markup.Escape(row.Status));
        }

        return new Panel(table)
            .Header(_theme.Header("CHEQUERED FLAG - CLASSIFICATION"))
            .Border(_theme.Border)
            .BorderColor(_theme.BorderColor);
    }

    private Panel BuildFocusFooter()
    {
        string shortcuts = string.Join(
            "  ",
            "F1 WALL",
            "F2 TIMING",
            "F3 TELEM",
            "F4 STRAT",
            "F5 WEATHER",
            "F7 MAP",
            "TAB",
            "? HELP");
        return new Panel(new Markup(_theme.Muted(shortcuts)))
            .Border(_theme.Border)
            .BorderColor(_theme.BorderColor);
    }

    private Layout BuildWideLayout()
    {
        var root = new Layout("Root").SplitRows(
            new Layout("Header").Size(4),
            new Layout("Main"),
            new Layout("Footer").Size(8),
            new Layout("CommandLine").Size(3));
        root["Main"].SplitColumns(
            new Layout("Timing").Ratio(3),
            new Layout("Right").Ratio(2));
        root["Right"].SplitRows(
            new Layout("Car"),
            new Layout("Strategy"),
            new Layout("Battle"),
            new Layout("Weather"));
        root["Footer"].SplitColumns(
            new Layout("Telemetry"),
            new Layout("Commentary"),
            new Layout("Radio"));
        return root;
    }

    private Layout BuildStandardLayout()
    {
        var root = new Layout("Root").SplitRows(
            new Layout("Header").Size(4),
            new Layout("Main"),
            new Layout("Footer").Size(8),
            new Layout("CommandLine").Size(3));
        root["Main"].SplitRows(
            new Layout("Timing").Ratio(2),
            new Layout("Details").Ratio(1));
        root["Details"].SplitRows(
            new Layout("Car"),
            new Layout("Strategy"),
            new Layout("Weather"));
        root["Footer"].SplitColumns(
            new Layout("Telemetry"),
            new Layout("CommentaryRadio"));
        root["CommentaryRadio"].SplitRows(
            new Layout("Commentary"),
            new Layout("Radio"));
        return root;
    }

    private Panel BuildHeader(RaceView view, int speedMultiplier)
    {
        string time = view.RaceTime?.ToString(
            @"hh\:mm\:ss",
            CultureInfo.InvariantCulture) ?? "--:--:--";
        string progress = BuildProgressBar(view.CurrentLap, view.TotalLaps);
        string lap = view.CurrentSector > 0
            ? $"LAP {Math.Min(view.CurrentLap + 1, view.TotalLaps)}/{view.TotalLaps} S{view.CurrentSector}"
            : $"LAP {view.CurrentLap}/{view.TotalLaps}";
        string status = string.Join(
            "  ",
            _theme.Header($"{lap} {progress}"),
            _theme.Header(time),
            _theme.Flag(view.Flag),
            _theme.Header(FormatHeaderWeather(view.Weather)),
            _theme.Header(view.Phase.ToString().ToUpperInvariant()),
            _theme.Header($"PIT LANE {(view.PitLaneOpen ? "OPEN" : "CLOSED")}"),
            _theme.Header(view.IsPaused ? "PAUSED" : $"SPEED {speedMultiplier}x"));

        return new Panel(new Markup(status))
            .Header(_theme.Header("PADDOCK MASTER - PIT WALL"))
            .Border(BoxBorder.Double);
    }

    private void UpdatePanels(Layout root, RaceView view, PitWallLayoutMode mode)
    {
        root["Timing"].Update(BuildTimingPanel(
            view.TimingRows ?? Array.Empty<RaceTimingRow>(),
            mode));
        root["Car"].Update(BuildCarPanel(view.OwnCars, view.SelectedCar));
        root["Strategy"].Update(BuildStrategyPanel(view.Strategy, view.Flag));
        root["Weather"].Update(BuildWeatherPanel(view.Weather, view.RaceControl));
        root["Telemetry"].Update(BuildTelemetryPanel(view.Telemetry));
        root["Commentary"].Update(BuildCommentaryPanel(view.Commentary));
        root["Radio"].Update(BuildRadioPanel(view.Radio));

        if (mode == PitWallLayoutMode.Wide)
        {
            root["Battle"].Update(BuildBattlePanel(view.Battles));
        }
    }

    private Panel BuildTimingPanel(
        IReadOnlyList<RaceTimingRow> rows,
        PitWallLayoutMode mode)
    {
        if (rows.Count == 0)
        {
            return BuildPanel("TIMING", Placeholder);
        }

        var table = new Table()
            .Border(TableBorder.None);
        if (mode == PitWallLayoutMode.Wide)
        {
            table.AddColumn(new TableColumn("P").RightAligned());
            table.AddColumn(new TableColumn("#").RightAligned());
            table.AddColumn("DRV");
            table.AddColumn("TM");
            table.AddColumn(new TableColumn("TIME").RightAligned());
            table.AddColumn(new TableColumn("GAP").RightAligned());
            table.AddColumn(new TableColumn("INT").RightAligned());
            table.AddColumn(new TableColumn("L").RightAligned());
            table.AddColumn(new TableColumn("B").RightAligned());
            table.AddColumn("1");
            table.AddColumn("2");
            table.AddColumn("3");
            table.AddColumn("T");
            table.AddColumn(new TableColumn("A").RightAligned());
            table.AddColumn(new TableColumn("ST").RightAligned());
            table.AddColumn("IN");
            table.AddColumn(new TableColumn(_theme.Ascii ? "DELTA" : "Δ").RightAligned());
            table.AddColumn(new TableColumn("BAT").RightAligned());
            table.AddColumn("PC");
        }
        else
        {
            table.AddColumn(new TableColumn("P").RightAligned());
            table.AddColumn("DRIVER");
            table.AddColumn("TEAM");
            table.AddColumn(new TableColumn("TIME").RightAligned());
            table.AddColumn(new TableColumn("GAP").RightAligned());
            table.AddColumn(new TableColumn("LAST").RightAligned());
            table.AddColumn(new TableColumn("BEST").RightAligned());
            table.AddColumn("T");
            table.AddColumn(new TableColumn("AGE").RightAligned());
            table.AddColumn(new TableColumn("ST").RightAligned());
        }

        foreach (RaceTimingRow row in rows)
        {
            string position = row.IsPlayerCar
                ? $"{_theme.OwnCarMarker}{row.Position}"
                : row.Position.ToString(CultureInfo.InvariantCulture);
            string driver = Markup.Escape(row.DriverCode ?? row.DriverName);
            string team = Markup.Escape(row.TeamCode ?? row.TeamName);
            string tyre = Markup.Escape(row.Tyre ?? "--");
            string age = FormatNumber(row.TyreAge);
            string stops = FormatNumber(row.PitStops);
            string pitStatus = FormatPitStatus(row.PitStatus);
            string paceMode = FormatPaceMode(row.PaceMode);

            if (mode == PitWallLayoutMode.Wide)
            {
                table.AddRow(
                    Markup.Escape(position),
                    FormatNumber(row.CarNumber),
                    driver,
                    team,
                    FormatValue(row.TotalTime),
                    FormatValue(row.GapToLeader),
                    FormatValue(row.IntervalToAhead),
                    FormatValue(row.LastLap),
                    FormatValue(row.BestLap),
                    _theme.Sector(row.Sector1),
                    _theme.Sector(row.Sector2),
                    _theme.Sector(row.Sector3),
                    tyre,
                    age,
                    stops,
                    pitStatus,
                    FormatSigned(row.PositionDelta),
                    FormatPercent(row.BatteryPercent),
                    paceMode);
            }
            else
            {
                table.AddRow(
                    Markup.Escape(position),
                    Markup.Escape(row.DriverName),
                    Markup.Escape(row.TeamName),
                    FormatValue(row.TotalTime),
                    FormatValue(row.GapToLeader),
                    FormatValue(row.LastLap),
                    FormatValue(row.BestLap),
                    tyre,
                    age,
                    stops);
            }
        }

        return new Panel(table)
            .Header(_theme.Section("TIMING"))
            .Border(_theme.Border)
            .BorderColor(_theme.BorderColor);
    }

    private static string BuildProgressBar(int currentLap, int totalLaps)
    {
        if (totalLaps <= 0)
        {
            return string.Empty;
        }

        int filled = (int)Math.Round(
            Math.Clamp(currentLap / (double)totalLaps, 0, 1) * 10,
            MidpointRounding.AwayFromZero);
        return $"[{new string('#', filled)}{new string('-', 10 - filled)}]";
    }

    private static string FormatValue(string? value)
    {
        return Markup.Escape(string.IsNullOrWhiteSpace(value) ? "--" : value);
    }

    private static string FormatNumber(int? value)
    {
        return value?.ToString(CultureInfo.InvariantCulture) ?? "--";
    }

    private static string FormatNumberWithSuffix(int? value, string suffix)
    {
        return value is null
            ? "--"
            : $"{value.Value.ToString(CultureInfo.InvariantCulture)}{suffix}";
    }

    private static string FormatPercent(int? value)
    {
        return value is null
            ? "--"
            : $"{value.Value.ToString(CultureInfo.InvariantCulture)}%";
    }

    private static string FormatSigned(int? value)
    {
        return value is null
            ? "--"
            : value.Value.ToString("+0;-0;0", CultureInfo.InvariantCulture);
    }

    private static string FormatPitStatus(string? value)
    {
        return value switch
        {
            "OnTrack" => "TRACK",
            "PitIn" => "PIT IN",
            "InPit" => "IN PIT",
            "PitOut" => "PIT OUT",
            _ => FormatValue(value)
        };
    }

    private static string FormatPaceMode(string? value)
    {
        return value switch
        {
            "Neutral" => "STD",
            "Conserve" => "SAVE",
            "Push" => "PUSH",
            _ => FormatValue(value)
        };
    }

    private Panel BuildCarPanel(IReadOnlyList<OwnCarView>? cars, int selectedCar = 0)
    {
        if (cars is null || cars.Count == 0)
        {
            return BuildPanel("CAR", Placeholder);
        }

        var lines = new List<string>();
        foreach (OwnCarView car in cars)
        {
            bool selected = selectedCar > 0 && car.CarNumber == selectedCar;
            string carLabel = car.CarNumber is int number
                ? $"CAR {number} · {car.DriverName}"
                : car.DriverName;
            if (_theme.Ascii)
            {
                carLabel = carLabel.Replace('·', '-');
            }

            lines.Add(
                (selected ? $"{_theme.Header(_theme.OwnCarMarker)} " : "  ") +
                _theme.Section(Markup.Escape(carLabel)));
            lines.Add(
                $"TYRE {_theme.Tyre(car.TyreCompound)} {FormatNumberWithSuffix(car.TyreAgeLaps, "L")}  " +
                $"WEAR {FormatCorners(car.TyreWearPercent, "%")}  " +
                $"TEMP {FormatCorners(car.TyreTemperatureCelsius, TemperatureUnit)}");
            lines.Add(
                $"FUEL {FormatDouble(car.FuelMassKg, " kg")} / " +
                $"{FormatDouble(car.FuelLapsRemaining, " laps")}  " +
                $"BURN {FormatDouble(car.FuelBurnKgPerLap, " kg/lap")}  " +
                $"MIX {FormatValue(car.FuelMix)}");
            lines.Add(
                $"BATTERY {FormatBatteryCharge(car.BatteryChargePercent)} " +
                $"{FormatValue(car.BatteryDeploymentMode)}  " +
                $"CLIFF {_theme.Estimate(car.TyreCliffWindow)}  " +
                $"FUEL MARGIN {_theme.Estimate(car.FuelMarginToFinish)}");
            lines.Add(
                $"PACE {FormatPaceMode(car.PaceMode)}  " +
                $"ENG {FormatPercent(car.EngineHealthPercent)}  " +
                $"BRK {FormatPercent(car.BrakeHealthPercent)}  " +
                $"GBX {FormatPercent(car.GearboxHealthPercent)}  " +
                $"DAMAGE {FormatDouble(car.DamagePercent, "%")}");
            lines.Add(
                $"TEMP ENG {FormatDouble(car.EngineTemperatureCelsius, TemperatureUnit)}  " +
                $"BRK {FormatDouble(car.BrakeTemperatureCelsius, TemperatureUnit)}  " +
                $"GBX {FormatDouble(car.GearboxTemperatureCelsius, TemperatureUnit)}");
            lines.Add(
                $"STINT {FormatValue(car.CurrentStintPlan)}  " +
                $"ORDERS {FormatValue(car.ObedienceHint)}  " +
                $"MOOD {FormatValue(car.MoodHint)}");
        }

        return BuildMarkupPanel("CAR", string.Join(Environment.NewLine, lines));
    }

    private Panel BuildStrategyPanel(
        RaceStrategyView? strategy,
        RaceFlagState flag)
    {
        if (strategy is null)
        {
            return BuildPanel("STRATEGY", Placeholder);
        }

        var lines = new List<string>
        {
            $"WINDOW {_theme.Estimate(strategy.PitWindow)}  " +
            $"NEXT {_theme.Tyre(strategy.NextTyre)}  STOPS {FormatNumber(strategy.PlannedStops)}",
            $"REJOIN {_theme.Estimate(strategy.RejoinPosition)}  " +
            $"TRAFFIC {FormatValue(strategy.TrafficLevel)}  " +
            $"PIT DELTA {_theme.Estimate(strategy.TimeLostIfPittingNow)}"
        };

        if (!string.IsNullOrWhiteSpace(strategy.Recommendation))
        {
            lines.Add($"ENGINEER {Markup.Escape(strategy.Recommendation)}");
        }
        lines.Add("DETERMINISTIC MODEL | positive rival deltas favor your car");

        if (strategy.RivalProjections is { Count: > 0 })
        {
            lines.AddRange(strategy.RivalProjections.Select(projection =>
                $"{Markup.Escape(projection.DriverName)}  " +
                $"UNDERCUT {_theme.Estimate(projection.Undercut)}  " +
                $"OVERCUT {_theme.Estimate(projection.Overcut)}"));
        }
        else
        {
            lines.Add("UNDERCUT --  OVERCUT --");
        }

        if (flag is RaceFlagState.SafetyCar or RaceFlagState.VirtualSafetyCar)
        {
            lines.Add(
                $"SC PIT TIME SAVED {_theme.Estimate(strategy.SafetyCarPitTimeSaved)}");
        }

        return BuildMarkupPanel("STRATEGY", string.Join(Environment.NewLine, lines));
    }

    private Panel BuildBattlePanel(IReadOnlyList<BattleTargetView>? battles)
    {
        if (battles is null || battles.Count == 0)
        {
            return BuildPanel("BATTLE", Placeholder);
        }

        string[] lines = battles.Select(battle =>
        {
            string relation = battle.Relation == BattleTargetRelation.Ahead
                ? "AHEAD"
                : "BEHIND";
            return $"{relation} {Markup.Escape(battle.DriverName)}  " +
                $"INT {FormatDoubleStringWithUnit(battle.IntervalSeconds, "s")}  " +
                $"CLOSING {FormatDoubleStringWithUnit(battle.ClosingRateSecondsPerLap, "s/lap")}  " +
                $"CATCH {_theme.Estimate(battle.LapsToCatch)}  " +
                $"CHANCE {_theme.Estimate(battle.Probability)}";
        }).ToArray();

        return BuildMarkupPanel("BATTLE", string.Join(Environment.NewLine, lines));
    }

    private Panel BuildCommentaryPanel(IReadOnlyList<Commentary.CommentaryLine>? commentary)
    {
        if (commentary is null)
        {
            return BuildPanel("COMMENTARY", Placeholder);
        }

        if (commentary.Count == 0)
        {
            return BuildPanel("COMMENTARY", "No commentary yet.");
        }

        string[] lines = commentary
            .TakeLast(5)
            .Select(line =>
            {
                string lap = line.Lap is int value
                    ? $"L{value}"
                    : "--";
                return $"{lap} {Markup.Escape(line.Text)}";
            })
            .ToArray();

        return BuildMarkupPanel("COMMENTARY", string.Join(Environment.NewLine, lines));
    }

    private Panel BuildRadioPanel(RadioPanelView? radio)
    {
        if (radio is null)
        {
            return BuildPanel("RADIO", Placeholder);
        }

        string separator = _theme.Ascii ? " | " : " · ";
        string title = $"RADIO{separator}{radio.UnreadCount} UNREAD";
        if (radio.Messages.Count == 0)
        {
            return BuildPanel(title, "No radio messages.");
        }

        var lines = new List<string>();
        RadioMessageView[] recentMessages = radio.Messages.TakeLast(4).ToArray();
        foreach (RadioMessageView message in recentMessages)
        {
            string lap = message.Lap is int value ? $"L{value}" : "--";
            string time = string.IsNullOrWhiteSpace(message.Time)
                ? "--:--"
                : Markup.Escape(message.Time);
            string unread = message.IsUnread ? "*" : string.Empty;
            string reply = message.NeedsReply
                ? $" {Markup.Escape("[reply]")}"
                : string.Empty;
            lines.Add(
                $"{lap} {time} {unread}{_theme.RadioTag(message.Type)} " +
                $"{Markup.Escape(message.Sender)} > {Markup.Escape(message.Recipient)}{reply}");
            lines.Add(Markup.Escape(message.Text));
            if (message.NeedsReply && message.QuickOptions is { Count: > 0 })
            {
                lines.AddRange(message.QuickOptions.Select((option, index) =>
                    $"{index + 1} {Markup.Escape(option)}"));
            }
        }

        return BuildMarkupPanel(title, string.Join(Environment.NewLine, lines));
    }

    private Panel BuildWeatherPanel(
        WeatherView? weather,
        RaceControlLogView? raceControl)
    {
        if (weather is null && raceControl is null)
        {
            return BuildPanel("WEATHER", Placeholder);
        }

        var lines = new List<string>();
        if (weather is null)
        {
            lines.Add("AIR --  TRACK --  WIND --  HUM --");
            lines.Add("WET --  GRIP --  RAIN --");
            lines.Add("FORECAST --  CONFIDENCE --");
            lines.Add("ADVICE --");
        }
        else
        {
            lines.Add(
                $"AIR {FormatDouble(weather.AirTemperatureCelsius, TemperatureUnit)}  " +
                $"TRACK {FormatDouble(weather.TrackTemperatureCelsius, TemperatureUnit)}  " +
                $"WIND {FormatDouble(weather.WindSpeedKph, " km/h")} " +
                $"{FormatMarkupValue(weather.WindDirection)}  " +
                $"HUM {FormatPercent(weather.HumidityPercent)}");
            lines.Add(
                $"WET {_theme.Wetness(weather.Wetness)}  " +
                $"GRIP {FormatDouble(weather.GripIndex, string.Empty)}  " +
                $"RAIN {FormatPercent(weather.RainProbabilityPercent)}");

            IReadOnlyList<WeatherForecastPoint> forecast =
                weather.Forecast ?? Array.Empty<WeatherForecastPoint>();
            string forecastBar = _theme.RainForecastBar(
                forecast.Take(20)
                    .Select(point => point.RainProbabilityPercent)
                    .ToArray());
            string forecastLaps = forecast.Count == 0
                ? string.Empty
                : $" L{forecast[0].Lap}-L{forecast[Math.Min(19, forecast.Count - 1)].Lap}";
            lines.Add(
                $"FORECAST{forecastLaps} {forecastBar}  " +
                $"CONFIDENCE {FormatConfidence(weather.ForecastConfidence)}");
            lines.Add($"ADVICE {FormatMarkupValue(weather.EngineerAdvice)}");
        }

        if (raceControl is not null)
        {
            lines.Add(_theme.Section("RACE CONTROL"));
            if (raceControl.Messages.Count == 0)
            {
                lines.Add("No race control events.");
            }
            else
            {
                lines.AddRange(raceControl.Messages
                    .TakeLast(3)
                    .Select(FormatRaceControlMessage));
            }
        }

        return BuildMarkupPanel("WEATHER", string.Join(Environment.NewLine, lines));
    }

    private string FormatRaceControlMessage(RaceControlMessageView message)
    {
        string position = message.Lap is int lap
            ? $"L{lap}"
            : "--";
        if (message.Sector is int sector)
        {
            position += $" S{sector}";
        }

        string involvedCars = message.InvolvedCars is { Count: > 0 }
            ? $" - {string.Join(", ", message.InvolvedCars.Select(Markup.Escape))}"
            : string.Empty;
        return $"{position} {_theme.RaceControlTag(message.Type)} " +
            $"{Markup.Escape(message.Description)}{involvedCars}";
    }

    private Panel BuildTelemetryPanel(TelemetryView? telemetry)
    {
        if (telemetry is null)
        {
            return BuildPanel(
                "TELEMETRY",
                "Vehicle telemetry samples are not generated by the current race simulation.");
        }

        TelemetrySampleView? sample = telemetry.LatestSample;
        var lines = new List<string>
        {
            $"SPD {FormatDouble(sample?.SpeedKph, " km/h")}  " +
            $"GEAR {FormatNumber(sample?.Gear)}  " +
            $"RPM {FormatDouble(sample?.RpmThousands, "k")}  " +
            $"THR {_theme.PercentBar(sample?.ThrottlePercent)} " +
            $"{FormatPercent(sample?.ThrottlePercent)}  " +
            $"BRK {_theme.PercentBar(sample?.BrakePercent)} " +
            $"{FormatPercent(sample?.BrakePercent)}",
            $"TEMP ENG {FormatDouble(sample?.EngineTemperatureCelsius, TemperatureUnit)}  " +
            $"BRK {FormatDouble(sample?.BrakeTemperatureCelsius, TemperatureUnit)}  " +
            $"TYRE {FormatDouble(sample?.TyreTemperatureCelsius, TemperatureUnit)}"
        };
        if (sample?.LapTimeSeconds is double lapTime)
        {
            lines.Insert(0, $"LAST LAP {FormatLapTime(lapTime)}");
        }

        TelemetrySampleView[] samples = telemetry.LastLapSamples?.ToArray() ??
            Array.Empty<TelemetrySampleView>();
        if (samples.Any(item => item.SpeedKph.HasValue))
        {
            lines.Add(
                $"SPEED TRACE {_theme.Sparkline(samples.Select(item => item.SpeedKph).ToArray())}");
        }
        else if (telemetry.LastLapSectors is not null)
        {
            lines.Add(FormatSectorSpeedAggregate("S1", telemetry.LastLapSectors.Sector1));
            lines.Add(FormatSectorSpeedAggregate("S2", telemetry.LastLapSectors.Sector2));
            lines.Add(FormatSectorSpeedAggregate("S3", telemetry.LastLapSectors.Sector3));
        }
        else if (samples.Any(item => item.LapTimeSeconds.HasValue))
        {
            lines.Add(
                $"LAP TIME TRACE {_theme.Sparkline(samples.Select(item => item.LapTimeSeconds).ToArray())}");
        }
        else
        {
            lines.Add("SPEED TRACE --");
            lines.Add("No vehicle telemetry samples are available from the current simulation.");
        }
        if (telemetry.LastLapSectors is not null)
        {
            lines.Add(FormatSectorSpeedAggregate("S1", telemetry.LastLapSectors.Sector1));
            lines.Add(FormatSectorSpeedAggregate("S2", telemetry.LastLapSectors.Sector2));
            lines.Add(FormatSectorSpeedAggregate("S3", telemetry.LastLapSectors.Sector3));
        }

        lines.Add("DETERMINISTIC MODEL | sector estimates, not track sensor data");

        return BuildMarkupPanel("TELEMETRY", string.Join(Environment.NewLine, lines));
    }

    private static string FormatSectorSpeedAggregate(
        string sector,
        SectorSpeedAggregate? aggregate)
    {
        return aggregate is null
            ? $"{sector} AVG -- TOP -- MIN --"
            : $"{sector} AVG {FormatDouble(aggregate.AverageSpeedKph, " km/h")}  " +
              $"TOP {FormatDouble(aggregate.TopSpeedKph, " km/h")}  " +
              $"MIN {FormatDouble(aggregate.MinimumSpeedKph, " km/h")}";
    }

    private string FormatHeaderWeather(WeatherView? weather)
    {
        string temperatureUnit = _theme.Ascii ? "C" : "°";
        return weather is null
            ? "AIR -- TRK -- RAIN --"
            : $"AIR {FormatDouble(weather.AirTemperatureCelsius, temperatureUnit)} " +
              $"TRK {FormatDouble(weather.TrackTemperatureCelsius, temperatureUnit)} " +
              $"RAIN {FormatPercent(weather.RainProbabilityPercent)}";
    }

    private string TemperatureUnit => _theme.Ascii ? " C" : "°C";

    private static string FormatConfidence(EstimateConfidence? confidence)
    {
        return confidence?.ToString().ToUpperInvariant() ?? "--";
    }

    private static string FormatMarkupValue(string? value)
    {
        return string.IsNullOrWhiteSpace(value)
            ? "--"
            : Markup.Escape(value);
    }

    private string FormatCorners(CornerValues? values, string suffix)
    {
        if (values is null)
        {
            return $"FL -- FR -- RL -- RR --";
        }

        return $"FL {FormatDouble(values.FrontLeft, suffix)} " +
            $"FR {FormatDouble(values.FrontRight, suffix)} " +
            $"RL {FormatDouble(values.RearLeft, suffix)} " +
            $"RR {FormatDouble(values.RearRight, suffix)}";
    }

    private string FormatBatteryCharge(int? charge)
    {
        if (charge is not (>= 0 and <= 100))
        {
            return "--";
        }

        int filled = (int)Math.Round(charge.Value / 10d, MidpointRounding.AwayFromZero);
        string bar = _theme.Ascii
            ? $"{new string('#', filled)}{new string('-', 10 - filled)}"
            : $"{new string('█', filled)}{new string('░', 10 - filled)}";
        return $"{bar} {charge.Value.ToString(CultureInfo.InvariantCulture)}%";
    }

    private static string FormatDouble(double? value, string suffix)
    {
        return value is null
            ? "--"
            : $"{value.Value.ToString("0.0", CultureInfo.InvariantCulture)}{suffix}";
    }

    private static string FormatLapTime(double seconds)
    {
        return TimeSpan.FromSeconds(seconds).ToString(
            @"m\:ss\.fff",
            CultureInfo.InvariantCulture);
    }

    private static string FormatDoubleStringWithUnit(string? value, string suffix)
    {
        return string.IsNullOrWhiteSpace(value)
            ? "--"
            : $"{Markup.Escape(value)}{suffix}";
    }

    private Panel BuildPanel(string title, string body)
    {
        return new Panel(new Markup(_theme.Muted(body)))
            .Header(_theme.Section(title))
            .Border(_theme.Border)
            .BorderColor(_theme.BorderColor);
    }

    private Panel BuildMarkupPanel(string title, string body)
    {
        return new Panel(new Markup(body))
            .Header(_theme.Section(title))
            .Border(_theme.Border)
            .BorderColor(_theme.BorderColor);
    }

    private Panel BuildCommandLine(RaceView view)
    {
        string status = string.IsNullOrWhiteSpace(view.CommandStatus)
            ? "1/2 select car | +/- pace | Space pause | pit now hard | pace push | radio 1 1 | speed 8"
            : view.CommandStatus;
        if (_theme.Ascii)
        {
            status = status.Replace('·', '-').Replace('±', '+');
        }
        string commandInput = Markup.Escape(view.CommandInput ?? string.Empty);
        string pendingPit = string.IsNullOrWhiteSpace(view.PendingPitCall)
            ? string.Empty
            : $"  {_theme.Header(Markup.Escape(_theme.Ascii
                ? view.PendingPitCall.Replace('·', '-')
                : view.PendingPitCall))}";
        string prompt = view.SelectedCar > 0 ? $"CAR {view.SelectedCar} >" : ">";
        string body = $"{_theme.Header(prompt)} {commandInput}  " +
            $"{Markup.Escape(status)}{pendingPit}";
        return new Panel(new Markup(body))
            .Border(_theme.Border)
            .BorderColor(_theme.BorderColor);
    }
}
