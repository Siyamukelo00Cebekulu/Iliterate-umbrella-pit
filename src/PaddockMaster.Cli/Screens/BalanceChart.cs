using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Core;
using Spectre.Console;
using static PaddockMaster.Cli.Screens.TextBlocks;

namespace PaddockMaster.Cli.Screens;

/// <summary>
/// The balance round by round (design boards 43 and 44): a solid line for
/// what happened, dotted lines for what may come, each named at its end.
/// </summary>
internal static class BalanceChart
{
    /// <summary>Text rows between two amounts on the scale.</summary>
    private const int RowsPerTick = 3;
    private const int ScaleWidth = 5;
    private const int NameWidth = 19;
    private const int LineStart = 4;

    /// <summary>A dotted line with the amount and the words at its end.</summary>
    public sealed record Line(FinanceForecastSnapshot Forecast, Func<string, string> Ink, string Amount, string Name);

    /// <summary>The chart and the rounds under it, in <paramref name="rows"/> + 1 lines of <paramref name="width"/>.</summary>
    public static IReadOnlyList<string> Render(Theme theme, FinanceOutlookSnapshot money, IReadOnlyList<Line> lines, int races, int width, int rows)
    {
        int plotWidth = width - ScaleWidth - 1 - (lines.Count > 0 ? NameWidth : 0);
        int ticks = Math.Max(1, (rows - 1) / RowsPerTick);
        int plotRows = ticks * RowsPerTick + 1;
        int run = money.BalanceByRound.Count - 1;
        int highest = lines.SelectMany(line => line.Forecast.Balances).Concat(money.BalanceByRound).Append(money.OpeningBalance).Max();
        double step = Step(highest, ticks);

        int dotsWide = plotWidth * 2;
        int baseline = plotRows * 4 - 2;
        // The last round stays clear of the names beside the chart.
        double X(double round) => LineStart + round * (dotsWide - 5 - LineStart) / races;
        // A balance below zero runs along the bottom.
        int Y(double balance) => (int)Math.Round(baseline - Math.Clamp(balance / (step * ticks), 0, 1) * (baseline - 2));

        var bits = new int[plotWidth, plotRows];
        var inks = new Func<string, string>?[plotWidth, plotRows];
        var marks = new char[plotWidth, plotRows];
        void Dot(int x, int y, Func<string, string> ink, char mark)
        {
            if (x < 0 || y < 0 || x >= dotsWide || y >= plotRows * 4)
            {
                return;
            }

            bits[x / 2, y / 4] |= TrackMaps.BrailleBit(x % 2, y % 4);
            inks[x / 2, y / 4] = ink;
            marks[x / 2, y / 4] = mark;
        }

        for (int tick = 1; tick <= ticks; tick++)
        {
            for (int x = 0; x < dotsWide - 3; x += 3)
            {
                Dot(x, Y(tick * step), theme.Shadow, '.');
            }
        }

        for (int x = 0; x < dotsWide; x++)
        {
            Dot(x, baseline, theme.Muted, '-');
        }

        int now = (int)Math.Round(X(run));
        if (run > 0)
        {
            for (int y = 2; y < baseline; y += 2)
            {
                Dot(now, y, theme.Muted, ':');
            }
        }

        foreach (Line line in lines.Reverse())
        {
            for (int x = now + 4; x <= (int)Math.Round(X(races)); x += 2)
            {
                double at = (x - X(run)) / (X(races) - X(run)) * (races - run);
                Dot(x, Y(Between(line.Forecast.Balances, at)), line.Ink, 'o');
            }
        }

        void Solid(int x, int from, int to)
        {
            for (int y = Math.Min(from, to) - 1; y <= Math.Max(from, to) + 1; y++)
            {
                Dot(x, y, theme.Header, '#');
            }
        }

        // What was spent before the first race shows as a drop at the start.
        for (int y = Y(money.OpeningBalance); y <= Y(money.BalanceByRound[0]); y++)
        {
            Dot(LineStart, y, theme.Header, '#');
        }

        int previous = Y(money.BalanceByRound[0]);
        for (int x = LineStart - 1; x <= Math.Max(now, LineStart + 2); x++)
        {
            double at = Math.Clamp((x - LineStart) / Math.Max(1, X(races) - LineStart) * races, 0, run);
            int y = Y(Between(money.BalanceByRound, at));
            Solid(x, previous, y);
            previous = y;
        }

        var result = new List<string>();
        IReadOnlyDictionary<int, string> names = Names(theme, lines, plotRows, balance => Y(balance) / 4);
        for (int row = 0; row < plotRows; row++)
        {
            int up = plotRows - 1 - row;
            string scale = up % RowsPerTick == 0
                ? (up / RowsPerTick * step / 1_000_000).ToString("0.##", System.Globalization.CultureInfo.CurrentCulture)
                : string.Empty;
            result.Add(PadMarkup(
                theme.Muted(scale.PadLeft(ScaleWidth - 1).PadRight(ScaleWidth)) +
                string.Concat(Enumerable.Range(0, plotWidth).Select(column => inks[column, row] is { } ink
                    ? ink(theme.Ascii ? marks[column, row].ToString() : ((char)(0x2800 + bits[column, row])).ToString())
                    : " ")) +
                " " + names.GetValueOrDefault(row, string.Empty),
                width));
        }

        result.Add(PadMarkup(new string(' ', ScaleWidth) + Rounds(theme, races, run, plotWidth, round => (int)(X(round) / 2)), width));
        return result;
    }

    /// <summary>The smallest round step that keeps <paramref name="highest"/> on a scale of <paramref name="ticks"/> steps.</summary>
    private static double Step(int highest, int ticks)
    {
        double size = 100_000;
        while (true)
        {
            foreach (double factor in new[] { 1d, 2d, 5d })
            {
                if (size * factor * ticks >= highest)
                {
                    return size * factor;
                }
            }

            size *= 10;
        }
    }

    private static double Between(IReadOnlyList<int> balances, double at)
    {
        int index = Math.Clamp((int)at, 0, balances.Count - 1);
        int next = Math.Min(index + 1, balances.Count - 1);
        return balances[index] + (balances[next] - (double)balances[index]) * (at - index);
    }

    /// <summary>Each line's amount and name, two rows level with its end; names that would meet move apart.</summary>
    private static IReadOnlyDictionary<int, string> Names(Theme theme, IReadOnlyList<Line> lines, int rows, Func<int, int> rowOf)
    {
        var placed = new Dictionary<int, string>();
        Line[] ordered = lines.OrderByDescending(line => line.Forecast.Balances[^1]).ToArray();
        int free = 0;
        for (int index = 0; index < ordered.Length; index++)
        {
            int room = rows - 2 * (ordered.Length - index);
            int row = Math.Max(free, Math.Min(room, rowOf(ordered[index].Forecast.Balances[^1])));
            if (row + 1 >= rows)
            {
                break;
            }

            placed[row] = ordered[index].Ink(Fit(theme, ordered[index].Amount, NameWidth));
            placed[row + 1] = ordered[index].Ink(Fit(theme, ordered[index].Name, NameWidth));
            free = row + 2;
        }

        return placed;
    }

    /// <summary>"start R1 R2 now R4": today's round stands out, and rounds without room are left out.</summary>
    private static string Rounds(Theme theme, int races, int run, int width, Func<int, int> columnOf)
    {
        var labels = new SortedDictionary<int, (string Text, bool Now)>();
        bool Free(int start, int length) => labels.All(item => start > item.Key + item.Value.Text.Length || start + length < item.Key);
        // Today's label is placed first, so it is always there; then both ends, then the rest.
        foreach (int round in new[] { run, 0, races }.Concat(Enumerable.Range(1, races)).Distinct())
        {
            string text = round == run ? "now" : round == 0 ? "start" : $"R{round}";
            int start = Math.Clamp(columnOf(round) - (text.Length - 1) / 2, 0, Math.Max(0, width - text.Length));
            if (Free(start, text.Length))
            {
                labels[start] = (text, round == run);
            }
        }

        string line = string.Empty;
        foreach ((int start, (string text, bool isNow)) in labels)
        {
            line = PadMarkup(line, start) + (isNow ? theme.Header(text) : theme.Muted(text));
        }

        return line;
    }
}
