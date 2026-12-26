using PaddockMaster.Core;
using Spectre.Console;

namespace PaddockMaster.Cli.Screens;

/// <summary>The positions chart: a line for every car from the grid to the flag, drawn in braille dots.</summary>
public sealed partial class RaceSummaryRenderer
{
    private const int DotsAcross = 2;
    private const int DotsDown = 4;

    private sealed record ChartLine(DebriefCar Car, int Priority, Func<string, string> Style);

    private IReadOnlyList<string> PositionChart(int inner)
    {
        const int axis = 4;
        int rows = CarCount;
        int label = Math.Min(16, inner / 4);
        int columns = inner - axis - label;
        int laps = _report.LapCount;
        int X(int lap) => (int)Math.Round(lap / (double)laps * (columns * DotsAcross - 1));
        static int Y(int position) => (position - 1) * DotsDown + 1;

        ChartLine[] lines = ChartLines();
        var dots = new int[rows, columns];
        var owner = new ChartLine?[rows, columns];
        void Dot(int x, int y, ChartLine line)
        {
            int row = y / DotsDown, column = x / DotsAcross;
            // Unicode braille numbers its dots down the left column, then the right, with the last row added later.
            int[] bits = { 0x01, 0x08, 0x02, 0x10, 0x04, 0x20, 0x40, 0x80 };
            dots[row, column] |= bits[y % DotsDown * DotsAcross + x % DotsAcross];
            if (owner[row, column] is not ChartLine current || line.Priority >= current.Priority)
            {
                owner[row, column] = line;
            }
        }

        var stops = new Dictionary<(int Row, int Column), ChartLine>();
        foreach (ChartLine line in lines.OrderBy(line => line.Priority))
        {
            CarReport car = line.Car.Car;
            int position = car.Grid;
            for (int lap = 1; lap <= car.Laps.Count; lap++)
            {
                int next = car.Laps[lap - 1].Position;
                int x0 = X(lap - 1), x1 = X(lap), y0 = Y(position), y1 = Y(next);
                int steps = Math.Max(1, Math.Max(Math.Abs(x1 - x0), Math.Abs(y1 - y0)));
                for (int step = 0; step <= steps; step++)
                {
                    Dot(x0 + (x1 - x0) * step / steps, y0 + (y1 - y0) * step / steps, line);
                }

                if (line.Priority > 0 && car.Laps[lap - 1].NewTyre is not null)
                {
                    stops[(y1 / DotsDown, x1 / DotsAcross)] = line;
                }

                position = next;
            }
        }

        string[] conditions = new string[columns];
        for (int column = 0; column < columns; column++)
        {
            int lap = Math.Clamp((int)Math.Ceiling(column * DotsAcross / (double)(columns * DotsAcross - 1) * laps), 1, laps);
            conditions[column] = lap <= _report.Conditions.Count ? Condition(_report.Conditions[lap - 1]) : string.Empty;
        }

        var output = new List<string> { new string(' ', axis) + ChartHeadings(conditions) };
        for (int row = 0; row < rows; row++)
        {
            int place = row + 1;
            var text = new System.Text.StringBuilder(_theme.Muted(place == 1 || place % 5 == 0 ? $"{place,2}  " : "    "));
            for (int column = 0; column < columns; column++)
            {
                string cell = " ";
                if (stops.TryGetValue((row, column), out ChartLine? stop))
                {
                    cell = stop.Style(_theme.Ascii ? "o" : "●");
                }
                else if (owner[row, column] is ChartLine line)
                {
                    cell = line.Style(_theme.Ascii ? (line.Priority > 0 ? "*" : ".") : ((char)(0x2800 + dots[row, column])).ToString());
                }

                text.Append(OnCondition(conditions[column], cell));
            }

            ChartLine? finisher = lines.FirstOrDefault(line => line.Priority > 0 && !line.Car.Car.Retired && line.Car.Car.Position == place);
            text.Append(finisher is null
                ? new string(' ', label)
                : " " + finisher.Style(TextBlocks.Pad(TextBlocks.Fit(_theme, $"{place} {finisher.Car.ShortName}", label - 1), label - 1)));
            output.Add(text.ToString());
        }

        string first = "GRID";
        string last = $"L{laps}";
        string middle = $"L{laps / 2}";
        int half = X(laps / 2) / DotsAcross;
        output.Add(_theme.Muted(new string(' ', axis) + first.PadRight(Math.Max(first.Length + 1, half - middle.Length / 2)) + middle.PadRight(columns - half - last.Length + middle.Length / 2) + last));
        output.Add(_theme.Muted($"{(_theme.Ascii ? "o" : "●")} pit stop   faint lines: the other {lines.Count(line => line.Priority == 0)} cars"));
        return output;
    }

    /// <summary>The player's cars on top, then the best three rivals in colour, the rest faint.</summary>
    private ChartLine[] ChartLines()
    {
        var own = new Queue<Func<string, string>>(new Func<string, string>[] { _theme.Lit, _theme.Bad });
        var rivals = new Queue<Func<string, string>>(new Func<string, string>[] { _theme.Cool, _theme.Good, _theme.Best });
        return _debrief.Cars.Select(car =>
            car.Own && own.Count > 0 ? new ChartLine(car, 2, own.Dequeue())
            : !car.Own && !car.Car.Retired && rivals.Count > 0 ? new ChartLine(car, 1, rivals.Dequeue())
            : new ChartLine(car, 0, _theme.Shadow)).ToArray();
    }

    private string ChartHeadings(string[] conditions)
    {
        var line = new System.Text.StringBuilder();
        for (int column = 0; column < conditions.Length;)
        {
            int end = column;
            while (end < conditions.Length && conditions[end] == conditions[column])
            {
                end++;
            }

            string text = BandLabel(conditions[column], end - column);
            line.Append(conditions[column] switch
            {
                "" => text,
                "WET" => _theme.Cool(text),
                _ => _theme.Warning(text)
            });
            column = end;
        }

        return line.ToString();
    }

    private string OnCondition(string condition, string markup) => condition switch
    {
        "" => markup,
        "WET" => _theme.On(markup, 18, 48, 75),
        _ => _theme.On(markup, 59, 52, 16)
    };
}
