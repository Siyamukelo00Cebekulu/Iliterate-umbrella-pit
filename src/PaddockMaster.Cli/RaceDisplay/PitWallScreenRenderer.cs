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
        PitWallScreenFocus focus = PitWallScreenFocus.PitWall,
        int reservedRows = 0)
    {
        // The layout is chosen for the whole terminal, then drawn in the rows
        // left once a caller (the tutorial card) has kept some for itself.
        PitWallLayoutMode mode = PitWallLayoutSelector.Select(width, height);
        height -= reservedRows;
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

        return BuildLargeLayout(view, width, height, speedMultiplier, mode);
    }

    private IRenderable BuildFocusScreen(
        RaceView view,
        int width,
        int height,
        int speedMultiplier,
        PitWallScreenFocus focus)
    {
        PitWallLayoutMode mode = PitWallLayoutSelector.Select(width, height);
        int contentHeight = Math.Max(6, height - 4 - 3);
        var root = new Layout("Root").SplitRows(
            new Layout("Header").Size(4),
            new Layout("Content").Size(contentHeight),
            new Layout("Footer").Size(3));
        Panel header = BuildHeader(view, speedMultiplier);
        header.Expand = true;
        root["Header"].Update(header);
        root["Footer"].Update(Fill(BuildFocusFooter(), 3));

        switch (focus)
        {
            case PitWallScreenFocus.Timing:
                root["Content"].Update(Fill(BuildSizedTimingPanel(
                    view.TimingRows ?? Array.Empty<RaceTimingRow>(),
                    width,
                    contentHeight), contentHeight));
                break;
            case PitWallScreenFocus.Telemetry:
                root["Content"].Update(Fill(BuildTelemetryPanel(view.Telemetry), contentHeight));
                break;
            case PitWallScreenFocus.Strategy:
                Layout strategyContent = new Layout("StrategyContent");
                strategyContent.SplitColumns(
                    new Layout("Strategy"),
                    new Layout("Battle"));
                strategyContent["Strategy"].Update(
                    Fill(BuildStrategyPanel(view.Strategy, view.Flag), contentHeight));
                strategyContent["Battle"].Update(Fill(BuildBattlePanel(view.Battles), contentHeight));
                root["Content"].Update(strategyContent);
                break;
            case PitWallScreenFocus.Weather:
                root["Content"].Update(Fill(BuildWeatherPanel(view.Weather, view.RaceControl), contentHeight));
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

        lines.Add("Model estimates, not sensor data.");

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
            : value.EndsWith(suffix, StringComparison.Ordinal)
                ? Markup.Escape(value)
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
