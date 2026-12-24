using System.Globalization;
using PaddockMaster.Cli.Screens;
using PaddockMaster.Core;
using Spectre.Console;

namespace PaddockMaster.Cli.RaceDisplay;

/// <summary>
/// The pit wall's telemetry: the selected car's speed round the lap in braille
/// over the lap it is measured against, throttle and brake below, and the time
/// won or lost in each sector. Tyre wear, fuel and battery are in CARS.
/// </summary>
public sealed partial class PitWallScreenRenderer
{
    private const int TraceAxisWidth = 4;
    private const int MinimumTraceRows = 3;

    private Panel WallTelemetry(RaceView view, int inner, int height)
    {
        TelemetryView? telemetry = view.Telemetry;
        string title = "TELEMETRY" +
            (view.SelectedCar > 0 ? $"{Dot}CAR {view.SelectedCar}" : string.Empty) +
            (view.OnGrid ? $"{Dot}ON THE GRID" : string.Empty);
        if (telemetry?.Lap is not { Count: > 0 } lap)
        {
            return BuildPanel(title, "No telemetry from this car.");
        }

        // How far round the lap the car is: the sectors run, and part of the one being run.
        double at = view.OnGrid
            ? 0
            : Math.Clamp((Math.Max(1, view.CurrentSector) - 1 + Math.Clamp(view.SectorFraction, 0, 1)) / RaceSimulation.SectorsPerLap, 0, 1);
        SpeedPoint now = lap[Math.Min(lap.Count - 1, (int)(at * lap.Count))];
        string readings = view.OnGrid
            ? OneLine(inner, _theme.Good("ON THE GRID"), _theme.Muted("SPD ") + "0 km/h", _theme.Muted("GEAR ") + "N")
            : OneLine(
                inner,
                _theme.Muted("SPD ") + _theme.Header(now.SpeedKph.ToString("0", CultureInfo.InvariantCulture)) + " km/h",
                _theme.Muted("GEAR ") + _theme.Header(FormatNumber(now.Gear)),
                _theme.Muted("THR ") + (now.ThrottlePercent > 0 ? _theme.Good($"{now.ThrottlePercent}%") : "0%"),
                _theme.Muted("BRK ") + (now.BrakePercent > 0 ? _theme.Bad($"{now.BrakePercent}%") : "0%"),
                _theme.Muted("RPM ") + FormatDouble(now.RpmThousands, "k"));
        string delta = DeltaLine(view, telemetry, inner);
        TelemetrySampleView? sample = telemetry.LatestSample;
        string temperatures = sample is null
            ? _theme.Muted(Fit("Temperatures show once the car is running.", inner))
            : OneLine(
                inner,
                _theme.Muted("TYRES ") + Temperature(sample.TyreTemperatureCelsius, 80, 105),
                _theme.Muted("BRAKES ") + Temperature(sample.BrakeTemperatureCelsius, 0, 600),
                _theme.Muted("ENGINE ") + Temperature(sample.EngineTemperatureCelsius, 0, 105));

        // The trace appears once it can have three rows; the rest is added as rows allow.
        int spare = height - 2 - MinimumTraceRows;
        if (spare < 0)
        {
            return WallPanel(title, new[] { new WallLine(0, readings), new WallLine(1, delta), new WallLine(2, temperatures) }, height);
        }

        bool showTemperatures = spare >= 1;
        bool showPedals = spare >= 2;
        bool showCorners = spare >= 3;
        bool showLegend = spare >= 4;
        int extras = new[] { showTemperatures, showPedals, showCorners, showLegend }.Count(shown => shown);
        int width = inner - TraceAxisWidth;
        var lines = new List<string> { readings };
        lines.AddRange(TraceRows(view, telemetry, lap, width, height - 2 - extras, at));
        if (showCorners)
        {
            lines.Add(CornerRow(view, width));
        }

        if (showPedals)
        {
            lines.Add(PedalRow(lap, width, view.OnGrid ? 1 : at));
        }

        if (showLegend)
        {
            lines.Add(OneLine(
                inner,
                _theme.Lit(_theme.Ascii ? "*" : "━") + _theme.Muted(view.OnGrid ? " live from lap 1" : " this lap"),
                _theme.Shadow(_theme.Ascii ? "." : "┅") + _theme.Muted($" {telemetry.ReferenceName ?? "reference"}" +
                    (telemetry.ReferenceSeconds is double seconds ? $" {LapClock(seconds)}" : string.Empty)),
                _theme.Good(PedalGlyph) + _theme.Muted(" throttle ") + _theme.Bad(PedalGlyph) + _theme.Muted(" brake"),
                _theme.Muted("modelled")));
        }

        lines.Add(delta);
        if (showTemperatures)
        {
            lines.Add(temperatures);
        }

        return BuildMarkupPanel(title, string.Join('\n', lines));
    }

    private string PedalGlyph => _theme.Ascii ? "=" : "▮";

    private static string LapClock(double seconds) =>
        TimeSpan.FromSeconds(seconds).ToString(@"m\:ss\.fff", CultureInfo.InvariantCulture);

    private string Temperature(double? celsius, double cold, double hot)
    {
        string text = celsius is double value
            ? value.ToString("0", CultureInfo.InvariantCulture) + (_theme.Ascii ? "C" : "°C")
            : "--";
        return celsius < cold ? _theme.Cool(text) : celsius > hot ? _theme.Bad(text) : _theme.Good(text);
    }

    private string DeltaLine(RaceView view, TelemetryView telemetry, int inner)
    {
        if (telemetry.SectorDeltas is not { Count: > 0 } deltas)
        {
            return _theme.Muted("DELTA ") + _theme.Muted(Fit("starts once a lap is complete", inner - 6));
        }

        string Signed(double value, string format) => value.ToString($"+{format};-{format};{format}", CultureInfo.InvariantCulture);
        double total = deltas.Sum();
        var fields = new List<string>
        {
            _theme.Muted("DELTA ") + (total <= 0 ? _theme.Good(Signed(total, "0.000")) : _theme.Bad(Signed(total, "0.000"))) +
                $" to {telemetry.ReferenceName ?? "best lap"}"
        };
        for (int sector = 0; sector < RaceSimulation.SectorsPerLap; sector++)
        {
            string time = sector >= deltas.Count
                ? _theme.Muted("..")
                : deltas[sector] <= 0 ? _theme.Good(Signed(deltas[sector], "0.00")) : _theme.Bad(Signed(deltas[sector], "0.00"));
            fields.Add(_theme.Muted($"S{sector + 1} ") + time);
        }

        return OneLine(inner, fields.ToArray());
    }

    /// <summary>
    /// Speed against distance: the reference lap dim all the way round, this
    /// lap bright as far as the car has got, and a dotted line where it is.
    /// </summary>
    private IEnumerable<string> TraceRows(
        RaceView view,
        TelemetryView telemetry,
        IReadOnlyList<SpeedPoint> lap,
        int width,
        int rows,
        double at)
    {
        IReadOnlyList<SpeedPoint> reference = telemetry.Reference ?? lap;
        double top = Math.Ceiling(Math.Max(lap.Max(point => point.SpeedKph), reference.Max(point => point.SpeedKph)) / 50) * 50;
        const double Bottom = 50;
        int dotsWide = width * 2;
        int dotsHigh = rows * 4;
        int DotRow(double kph) => Math.Clamp(
            (int)Math.Round((top - kph) / (top - Bottom) * (dotsHigh - 1)), 0, dotsHigh - 1);

        int[,] Plot(IReadOnlyList<SpeedPoint> points, double until)
        {
            var cells = new int[width, rows];
            int? previous = null;
            for (int x = 0; x < dotsWide && x / (double)dotsWide < until; x++)
            {
                int y = DotRow(points[x * points.Count / dotsWide].SpeedKph);
                // Fill between neighbouring columns so braking zones stay one line.
                int from = previous is int last ? Math.Min(y, last < y ? last + 1 : last - 1) : y;
                int to = previous is int before ? Math.Max(y, before < y ? before + 1 : before - 1) : y;
                for (int dot = Math.Max(0, from); dot <= Math.Min(dotsHigh - 1, to); dot++)
                {
                    cells[x / 2, dot / 4] |= TrackMaps.BrailleBit(x % 2, dot % 4);
                }

                previous = y;
            }

            return cells;
        }

        int[,] dim = Plot(reference, 1);
        int[,] bright = Plot(lap, at);
        int marker = Math.Min(width - 1, (int)(at * width));
        // One axis number to a row, on the rows its speed falls in.
        Dictionary<int, int> axis = new[] { 300, 200, 100 }
            .Where(kph => kph <= top)
            .GroupBy(kph => DotRow(kph) / 4)
            .ToDictionary(group => group.Key, group => group.First());
        for (int row = 0; row < rows; row++)
        {
            string line = _theme.Muted((axis.TryGetValue(row, out int speed) ? $"{speed}" : string.Empty).PadRight(TraceAxisWidth));
            line += Runs(width, column =>
            {
                int bits = dim[column, row] | bright[column, row];
                return bits == 0
                    ? column == marker ? (3, _theme.Ascii ? ':' : '┊') : (0, ' ')
                    : (bright[column, row] != 0 ? 1 : 2,
                        _theme.Ascii ? bright[column, row] != 0 ? '*' : '.' : (char)(0x2800 + bits));
            }, (style, text) => style switch
            {
                1 => _theme.Lit(text),
                2 => _theme.Shadow(text),
                3 => _theme.Good(text),
                _ => text
            });
            yield return line;
        }
    }

    private string PedalRow(IReadOnlyList<SpeedPoint> lap, int width, double until) =>
        _theme.Muted("T/B".PadRight(TraceAxisWidth)) + Runs(width, column =>
        {
            SpeedPoint point = lap[column * lap.Count / width];
            return column / (double)width >= until
                ? (0, _theme.Ascii ? '.' : '·')
                : (point.BrakePercent > 0 ? 2 : point.ThrottlePercent == 100 ? 1 : 3, PedalGlyph[0]);
        }, (style, text) => style switch
        {
            1 => _theme.Good(text),
            2 => _theme.Bad(text),
            _ => _theme.Muted(text)
        });

    /// <summary>The first three letters of each corner under its place on the trace, where they do not touch.</summary>
    private string CornerRow(RaceView view, int width)
    {
        char[] row = new string(' ', width).ToCharArray();
        int free = 0;
        foreach (TrackCorner corner in TrackMaps.For(view.CircuitCode).Corners.OrderBy(corner => corner.At))
        {
            string name = corner.Name.Length <= 3 ? corner.Name : corner.Name[..3];
            int column = (int)(corner.At * width) - 1;
            if (column >= free && column + name.Length <= width)
            {
                name.CopyTo(0, row, column, name.Length);
                free = column + name.Length + 1;
            }
        }

        return new string(' ', TraceAxisWidth) + _theme.Muted(new string(row).TrimEnd());
    }

    /// <summary>Joins characters of one style into one piece of markup.</summary>
    private static string Runs(int width, Func<int, (int Style, char Glyph)> cell, Func<int, string, string> paint)
    {
        var line = new System.Text.StringBuilder();
        var run = new System.Text.StringBuilder();
        int style = -1;
        for (int column = 0; column <= width; column++)
        {
            (int next, char glyph) = column < width ? cell(column) : (-1, ' ');
            if (next != style && run.Length > 0)
            {
                line.Append(paint(style, run.ToString()));
                run.Clear();
            }

            style = next;
            run.Append(glyph);
        }

        return line.ToString();
    }
}
