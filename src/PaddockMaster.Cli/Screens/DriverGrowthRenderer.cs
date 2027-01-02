using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Core;
using Spectre.Console;
using static PaddockMaster.Cli.Screens.PeopleLayout;
using static PaddockMaster.Cli.Screens.TextBlocks;

namespace PaddockMaster.Cli.Screens;

/// <summary>
/// How one of your drivers grows (design board 68): pace race by race with a
/// forecast, what each race adds and where it comes from, and the same for
/// the other car. Small windows keep the numbers and drop the chart.
/// </summary>
public sealed class DriverGrowthRenderer
{
    public const string MenuLabel = "Driver growth";
    public const string Hints = "LEFT/RIGHT driver  J give the engineer a job  C contract  ESC back";
    private const int ChartWidth = 106;
    private const int FactsWidth = 48;
    private const int CareerWidth = 80;
    private const int TopRows = 30;
    private const int BottomRows = WideRows - TopRows - 1;
    private readonly Theme _theme;

    public DriverGrowthRenderer(Theme theme) => _theme = theme;

    public IReadOnlyList<string> Body(IReadOnlyList<DriverGrowthSnapshot> drivers, int current, int seasonNumber, int width, int height)
    {
        if (drivers.Count == 0)
        {
            return new[] { " " + _theme.Muted("You have no drivers. Sign one on the Driver market.") };
        }

        DriverGrowthSnapshot driver = drivers[Math.Clamp(current, 0, drivers.Count - 1)];
        DriverGrowthSnapshot? other = drivers.FirstOrDefault(item => item.Id != driver.Id);
        var lines = new List<string>
        {
            Strip(_theme, drivers.Select(item => item.Name.ToUpperInvariant()).ToArray(), current, width),
            Rule(_theme, width)
        };
        if (!IsWide(width, height - lines.Count))
        {
            lines.AddRange(Compact(driver, seasonNumber, width, height - lines.Count));
            return lines;
        }

        lines.AddRange(Row(width - ChartWidth - FactsWidth, Chart(driver), Facts(driver, seasonNumber)));
        lines.Add(string.Empty);
        lines.AddRange(Row(2, Career(driver), Other(other, seasonNumber, width - CareerWidth - 2)));
        return lines;
    }

    public static string? Advice(IReadOnlyList<DriverGrowthSnapshot> drivers, int current)
    {
        if (drivers.ElementAtOrDefault(current) is not DriverGrowthSnapshot driver)
        {
            return null;
        }

        string name = Last(driver.Name);
        if (driver.PerRace.Total < 0)
        {
            return $"{name} loses about {-driver.PerRace.Total:0.00} of pace a race. Training does not bring it back: think about who comes next.";
        }

        if (driver.PerRace.Total < 0.005)
        {
            return $"{name} is at the top: no growth left" +
                (driver.Age is > 0 and < DriverGrowthRules.DeclineAge ? $", and none lost until {DriverGrowthRules.DeclineAge}." : ".");
        }

        return $"{name} gains about {driver.PerRace.Total:0.00} of pace every race. " +
            (driver.EngineerName is null ? "A race engineer would add to it: hire one on the Staff market."
                : driver.EngineerJob == StaffJob.Coach ? $"{driver.EngineerName} is coaching."
                : $"J: coaching would add {driver.CoachingWorth:0.00} more.");
    }

    // ---- The large window ------------------------------------------------

    private IReadOnlyList<string> Chart(DriverGrowthSnapshot driver)
    {
        const int inner = ChartWidth - 4;
        const int scale = 5;
        const int rows = 25;
        const int plot = inner - scale;
        PacePoint[] raced = driver.Raced.ToArray();
        PacePoint now = raced.LastOrDefault() ?? new PacePoint(driver.Id, driver.Forecast.FirstOrDefault()?.Season ?? 1, 0, driver.Pace);
        now = now with { Pace = driver.Pace };
        int first = raced.FirstOrDefault()?.Season ?? now.Season;
        int last = driver.Forecast.LastOrDefault()?.Season ?? now.Season;
        double At(PacePoint point) => (point.Season - first) * SeasonEngine.EventCount + point.Round;
        double span = Math.Max(1, (last - first + 1) * SeasonEngine.EventCount);

        IEnumerable<double> values = raced.Concat(driver.Forecast).Select(point => point.Pace)
            .Append(driver.Potential.Minimum).Append(driver.Potential.Maximum).Append(driver.Pace);
        int bottom = (int)Math.Floor((values.Min() - 1) / 10) * 10;
        int top = Math.Max(bottom + 20, (int)Math.Ceiling((values.Max() + 1) / 10) * 10);
        var canvas = new DotCanvas(_theme, plot, rows);
        int X(double at) => 4 + (int)Math.Round(at / span * (canvas.DotsWide - 12));
        int Y(double pace) => (int)Math.Round((top - pace) / (top - bottom) * (canvas.DotsHigh - 5)) + 2;

        void Line(IReadOnlyList<PacePoint> points, int step, int thick, DotInk ink, char mark)
        {
            for (int index = 1; index < points.Count; index++)
            {
                (int from, int to) = (X(At(points[index - 1])), X(At(points[index])));
                for (int x = from; x <= to; x++)
                {
                    if (x % step != 0)
                    {
                        continue;
                    }

                    double part = to == from ? 1 : (x - from) / (double)(to - from);
                    int y = Y(points[index - 1].Pace + (points[index].Pace - points[index - 1].Pace) * part);
                    for (int more = 0; more < thick; more++)
                    {
                        canvas.Dot(x, y + more, ink, mark);
                    }
                }
            }
        }

        for (int pace = bottom; pace <= top; pace += 10)
        {
            for (int x = 0; x < canvas.DotsWide; x += 5)
            {
                canvas.Dot(x, Y(pace), DotInk.Shadow, '.');
            }
        }

        int here = X(At(now));
        if (driver.Potential.Maximum > driver.Potential.Minimum || driver.Potential.Maximum > driver.Pace)
        {
            foreach (int edge in new[] { driver.Potential.Minimum, driver.Potential.Maximum }.Distinct())
            {
                for (int x = here; x < canvas.DotsWide; x += 3)
                {
                    canvas.Dot(x, Y(edge), DotInk.Muted, '-');
                }
            }

            canvas.Word(Math.Max(0, plot - 39), Math.Max(0, Y(driver.Potential.Maximum) / 4 - 1), _theme.Muted("what the scouts think is possible"));
        }

        Line(raced, 1, 2, DotInk.Lit, '#');
        Line(driver.Forecast.Prepend(now).ToArray(), 3, 1, DotInk.Good, 'o');
        for (int x = here - 2; x <= here + 2; x++)
        {
            for (int y = Y(driver.Pace) - 2; y <= Y(driver.Pace) + 3; y++)
            {
                canvas.Dot(x, y, DotInk.Header, '@');
            }
        }

        // The labels sit on the side of the line that is free: under a rising one, over a falling one.
        bool falling = driver.PerRace.Total < 0;
        int Beside(double pace) => Math.Clamp(Y(pace) / 4 + (falling ? -2 : 2), 0, rows - 1);
        canvas.Word(Math.Clamp(here / 2 - 2, 0, plot - 7), Beside(driver.Pace), _theme.Header($"{Math.Floor(driver.Pace):0} now"));
        if (driver.Forecast.LastOrDefault() is PacePoint end)
        {
            string text = $"{Math.Floor(end.Pace):0}";
            canvas.Word(Math.Min(plot - text.Length - 1, X(At(end)) / 2), Beside(end.Pace), falling ? _theme.Bad(text) : _theme.Good(text));
        }

        var scaleRows = new Dictionary<int, string>();
        for (int pace = bottom; pace <= top; pace += 10)
        {
            scaleRows[Y(pace) / 4] = $"{pace}";
        }

        var body = new List<string> { string.Empty };
        body.AddRange(canvas.Lines().Select((line, row) => _theme.Muted(Pad(scaleRows.GetValueOrDefault(row, string.Empty), scale)) + line));
        string seasons = string.Empty;
        for (int season = first; season <= last; season++)
        {
            seasons = Pad(seasons, Math.Max(seasons.Length, scale + X((season - first) * SeasonEngine.EventCount) / 2)) + $"season {season}";
        }

        body.Add(_theme.Muted(seasons));
        return Panel(_theme, "PACE RACE BY RACE", "solid is raced, dotted is the forecast", body, ChartWidth, TopRows);
    }

    private IReadOnlyList<string> Facts(DriverGrowthSnapshot driver, int seasonNumber)
    {
        const int inner = FactsWidth - 4;
        string Change(double? value) => value is not double points ? _theme.Muted("not here")
            : points > 0 ? _theme.Good(Signed(points, "0.0"))
            : points < 0 ? _theme.Bad(Signed(points, "0.0"))
            : _theme.Muted("no change");
        var facts = new List<string>
        {
            Fact(_theme, "Age", Markup.Escape(Age(driver.Age)), 10),
            Fact(_theme, "Pace", _theme.Header($"{Math.Floor(driver.Pace):0}"), 10),
            Fact(_theme, "Could be", _theme.Good(Range(driver.Potential)), 10),
            Fact(_theme, "This year", Change(driver.ThisYear), 10),
            Fact(_theme, "Last year", Change(driver.LastYear), 10),
            Fact(_theme, "Engineer", Markup.Escape(driver.EngineerName is string name ? Fit(_theme, Last(name), 10) + $", {driver.EngineerRating}" : "empty seat"), 10),
            Fact(_theme, "Contract", driver.ContractEndsSeason <= seasonNumber
                ? _theme.Bad("ends this year")
                : Markup.Escape($"season {driver.ContractEndsSeason}"), 10)
        };
        var body = new List<string>();
        body.AddRange(Portrait(_theme, driver.Name, 0, Outfit.RaceSuit, facts));
        body.Add(string.Empty);
        body.Add(Rule(_theme, inner));
        body.AddRange(EveryRace(driver, inner));
        body.Add(string.Empty);
        body.Add(_theme.Header("WHERE THIS ENDS"));
        body.AddRange(Words(_theme, WhereItEnds(driver, seasonNumber), inner));
        if (driver.Potential.Maximum > driver.Pace)
        {
            body.Add(string.Empty);
            body.AddRange(Words(_theme, "The range gets narrower the more your team sees of a driver. The real limit is inside it, and stays hidden.", inner));
        }

        return Panel(_theme, driver.Name.ToUpperInvariant(), $"car {driver.Car}", body, FactsWidth, TopRows);
    }

    private IEnumerable<string> EveryRace(DriverGrowthSnapshot driver, int width)
    {
        string Line(string label, double value) => Spread(
            _theme.Muted(label),
            value > 0.004 ? _theme.Good(Signed(value)) : value < -0.004 ? _theme.Bad(Signed(value)) : _theme.Muted("0.00"),
            Math.Min(width, 42));
        yield return _theme.Header("GROWTH EVERY RACE");
        if (driver.PerRace.Total < 0)
        {
            yield return Line($"Age {driver.Age}", driver.PerRace.Natural);
            yield break;
        }

        yield return Line("Age and room to grow", driver.PerRace.Natural);
        yield return Line(driver.EngineerName is null ? "No race engineer" : $"Engineer rated {driver.EngineerRating}", driver.PerRace.Engineer);
        yield return Line(driver.EngineerJob == StaffJob.Coach ? "Coaching, now" : "Coaching, if you give it", driver.CoachingWorth);
        yield return Line("If left without a seat, only", driver.WithoutSeat);
    }

    private static string WhereItEnds(DriverGrowthSnapshot driver, int seasonNumber)
    {
        int End(int season) => (int)Math.Floor(driver.Forecast.LastOrDefault(point => point.Season == season)?.Pace ?? driver.Pace);
        int last = driver.Forecast.LastOrDefault()?.Season ?? seasonNumber;
        bool running = driver.Forecast.Any(point => point.Season == seasonNumber);
        return (running ? $"About {End(seasonNumber)} at the end of this season and {End(last)}" : $"About {End(last)}") +
            $" at the end of season {last}, if {Last(driver.Name)} races every round.";
    }

    private IReadOnlyList<string> Career(DriverGrowthSnapshot driver)
    {
        string Share(int age) => $"{DriverGrowthRules.SeasonShare(age) * 100:0}%";
        (int From, int To, string Ages, string Word, Func<string, string> Ink, string What)[] ages =
        {
            (18, 21, "18 to 21", "fast", _theme.Good, $"{Share(21)} of the room left"),
            (22, 24, "22 to 24", "good", _theme.Good, Share(24)),
            (25, 27, "25 to 27", "steady", _theme.Section, Share(27)),
            (28, 29, "28 to 29", "last points", _theme.Section, Share(29)),
            (30, DriverGrowthRules.DeclineAge - 1, "30 to 33", "at the top", _theme.Header, "no change"),
            (34, 35, "34 to 35", "slowing", _theme.Bad, $"-{DriverGrowthRules.SeasonLoss(34):0.0} a season"),
            (36, 99, "36 and up", "going", _theme.Bad, $"-{DriverGrowthRules.SeasonLoss(36):0.0}, then -{DriverGrowthRules.SeasonLoss(38):0.0} from 38")
        };
        var body = new List<string> { " " + _theme.Muted(Pad("AGE", 14) + Pad("GROWTH", 16) + "IN A FULL SEASON, WITH AN AVERAGE ENGINEER") };
        body.AddRange(ages.Select(row => Pick(
            _theme,
            _theme.Section(Pad(row.Ages, 14)) + row.Ink(Pad(row.Word, 16)) + _theme.Muted(row.What),
            CareerWidth - 4,
            driver.Age >= row.From && driver.Age <= row.To)));
        return Panel(_theme, "HOW A CAREER GOES", string.Empty, body, CareerWidth, BottomRows);
    }

    private IReadOnlyList<string> Other(DriverGrowthSnapshot? other, int seasonNumber, int width)
    {
        int inner = width - 4;
        if (other is null)
        {
            return Panel(_theme, "THE OTHER CAR", "empty", Words(_theme, "Nobody drives it. Sign someone on the Driver market.", inner).ToArray(), width, BottomRows);
        }

        string name = Last(other.Name);
        string growth = other.PerRace.Total < 0 ? $"Losing {-other.PerRace.Total:0.00} a race."
            : other.PerRace.Total < 0.005 ? "No growth left" + (other.Age is > 0 and < DriverGrowthRules.DeclineAge ? $" and none lost until {DriverGrowthRules.DeclineAge}." : ".")
            : $"Gaining {other.PerRace.Total:0.00} a race, and could be {Range(other.Potential)}.";
        var body = new List<string>
        {
            string.Empty,
            _theme.Header($"Pace {Math.Floor(other.Pace):0}.") + " " + _theme.Muted(growth),
            _theme.Muted("Contract ") + (other.ContractEndsSeason <= seasonNumber
                ? _theme.Bad("ends this season")
                : Markup.Escape($"to the end of season {other.ContractEndsSeason}")) + _theme.Muted($", {Money(other.SalaryPerRace)} a race now."),
            string.Empty
        };
        if (other.Age >= 28 && other.PerRace.Total < 0.1)
        {
            body.Add(_theme.Section($"Keep {name}") + _theme.Muted(" and you have a car that scores now."));
            body.Add(_theme.Section("Sign someone younger") + _theme.Muted(" and you lose points now for more later."));
        }
        else
        {
            body.AddRange(Words(_theme, WhereItEnds(other, seasonNumber), inner));
        }

        return Panel(_theme, "THE OTHER CAR", $"{other.Name}, {Age(other.Age)}", body, width, BottomRows);
    }

    // ---- The small window ------------------------------------------------

    private IReadOnlyList<string> Compact(DriverGrowthSnapshot driver, int seasonNumber, int width, int height)
    {
        int right = Math.Min(44, width - 39);
        var growth = EveryRace(driver, right).ToList();
        var facts = new List<string>
        {
            Fact(_theme, "Age", Markup.Escape(Age(driver.Age)), 10),
            Fact(_theme, "Pace", _theme.Header($"{driver.Pace:0.0}"), 10),
            Fact(_theme, "Could be", _theme.Good(Range(driver.Potential)), 10),
            Fact(_theme, "This year", driver.ThisYear < 0 ? _theme.Bad(Signed(driver.ThisYear, "0.0")) : _theme.Good(Signed(driver.ThisYear, "0.0")), 10),
            Fact(_theme, "Contract", driver.ContractEndsSeason <= seasonNumber ? _theme.Bad("ends") : Markup.Escape($"S{driver.ContractEndsSeason}"), 10)
        };
        var lines = Side(Portrait(_theme, driver.Name, 0, Outfit.RaceSuit, facts).ToArray(), growth, width - right - 3).ToList();
        lines.Add(string.Empty);
        lines.AddRange(Words(_theme, WhereItEnds(driver, seasonNumber), width - 2).Select(line => " " + line));
        lines.Add(string.Empty);
        lines.Add(" " + _theme.Muted(Fit(_theme, "Quickest growth to 21, less to 29, level to 33, and pace is lost from 34.", width - 2)));
        return lines.Take(height).ToArray();
    }
}
