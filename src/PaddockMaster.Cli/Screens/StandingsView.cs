using System.Globalization;
using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Core;
using Spectre.Console;
using static PaddockMaster.Cli.Screens.TextBlocks;

namespace PaddockMaster.Cli.Screens;

/// <summary>
/// The Standings tab. A large window follows design boards 53 to 55: every
/// finish of every driver, the teams as cars on a track, the points by round
/// and your own fight. Before the first race it compares drivers by pace, or
/// shows last season's final table. Smaller windows list both tables.
/// </summary>
public sealed class StandingsView
{
    private const int LeastWidth = 126;
    private const int LeastHeight = 24;

    /// <summary>The upper boxes: twenty drivers with a heading and a key.</summary>
    private const int TableRows = 24;
    private const int LeastLowerRows = 12;

    /// <summary>From this width the drivers' teams are named too.</summary>
    private const int TeamsFrom = 130;
    private const int LeastRight = 39;
    private const int RoundWidth = 4;

    /// <summary>Dots from the front wing to the end of the car on the track.</summary>
    private const int CarDots = 25;

    /// <summary>Rows of each table in a small window, before your own drivers are added.</summary>
    private const int CompactRows = 10;

    private readonly Theme _theme;

    public StandingsView(Theme theme) => _theme = theme;

    public IReadOnlyList<string> Body(GameSnapshot snapshot, StandingsOutlookSnapshot? outlook, int width, int height) =>
        outlook?.Fight is { } fight && outlook.Teams.Count > 1 && width >= LeastWidth && height >= LeastHeight
            ? Wide(snapshot, outlook, fight, width, Math.Min(height, 43))
            : Compact(snapshot, width, height).ToArray();

    // ---- The large window ------------------------------------------------

    /// <summary>How wide the names are; 0 for the teams leaves them out.</summary>
    private sealed record Columns(int Driver, int Team, int Rounds)
    {
        public int Names => 4 + Driver + 1 + (Team > 0 ? Team + 1 : 0);

        public int Inner => Names + Rounds * RoundWidth + 9;
    }

    private IReadOnlyList<string> Wide(GameSnapshot snapshot, StandingsOutlookSnapshot outlook, FightSnapshot fight, int width, int height)
    {
        ChampionshipTableSnapshot? shown = outlook.Table ?? outlook.LastSeason;
        int Longest(IEnumerable<string> names, int least, int most) => Math.Clamp(names.Select(name => name.Length).DefaultIfEmpty(0).Max(), least, most);
        var columns = new Columns(
            Longest(shown?.Drivers.Select(row => row.Name) ?? outlook.Drivers.Select(row => row.Name), 14, 20),
            width < TeamsFrom ? 0 : Longest(shown?.Drivers.Select(row => row.TeamName) ?? outlook.Drivers.Select(row => row.TeamName), 18, 22),
            outlook.Races);
        while (columns.Inner + 4 > width - LeastRight && columns.Driver > 8)
        {
            columns = columns.Team > columns.Driver ? columns with { Team = columns.Team - 1 } : columns with { Driver = columns.Driver - 1 };
        }

        int left = columns.Inner + 4;
        int right = width - left;
        var lines = Beside(
            shown is null ? Paces(outlook, columns) : Drivers(shown, outlook, columns),
            shown is null ? TeamPaces(outlook, fight, right) : Constructors(shown, outlook, fight, right)).ToList();
        int lower = height - TableRows;
        if (lower >= LeastLowerRows)
        {
            lines.AddRange(Beside(
                outlook.Table is null ? Worth(snapshot, outlook, columns.Inner, lower) : PointsByRound(outlook.Table, outlook, columns.Inner, lower),
                Fight(snapshot, outlook, fight, right, lower)));
        }

        return lines;
    }

    private static IEnumerable<string> Beside(IReadOnlyList<string> left, IReadOnlyList<string> right) =>
        left.Zip(right, (a, b) => a + b);

    private string Titled(string title, string about) => _theme.Header(title) + " " + _theme.Muted(about);

    private string DriverHeading(Columns columns) => _theme.Muted(
        "  # " + Pad("DRIVER", columns.Driver + 1) + (columns.Team > 0 ? Pad("TEAM", columns.Team + 1) : string.Empty));

    private string DriverName(int place, string name, string team, bool own, Columns columns)
    {
        string who = $"{place,3} " + Pad(Fit(_theme, name, columns.Driver), columns.Driver + 1);
        string where = columns.Team > 0 ? Pad(Fit(_theme, team, columns.Team), columns.Team + 1) : string.Empty;
        return own ? _theme.Good(who + where) : Markup.Escape(who) + _theme.Muted(where);
    }

    /// <summary>Every driver with every finish: a podium on a bar, points bright, the rest dim.</summary>
    private IReadOnlyList<string> Drivers(ChampionshipTableSnapshot table, StandingsOutlookSnapshot outlook, Columns columns)
    {
        bool final = outlook.Table is null;
        string dot = _theme.Ascii ? "." : "·";
        var body = new List<string>
        {
            DriverHeading(columns) +
                string.Concat(table.Rounds.Select((code, round) =>
                    !final && round == table.RacesRun ? _theme.Header(Pad(code, RoundWidth)) : _theme.Muted(Pad(code, RoundWidth)))) +
                _theme.Muted("PTS".PadLeft(4) + "GAP".PadLeft(5))
        };
        string Cell(FinishSnapshot? finish, int round, bool own)
        {
            if (finish is null)
            {
                return round >= table.RacesRun ? _theme.Shadow($"  {dot} ") : _theme.Muted("  - ");
            }

            string text = finish.Position.ToString(CultureInfo.InvariantCulture);
            return finish.Retired ? _theme.Bad("DNF ")
                : finish.Position <= 3 ? " " + _theme.Podium(finish.Position, $" {text} ")
                : own ? _theme.Good(text.PadLeft(3) + " ")
                : finish.Points > 0 ? _theme.Header(text.PadLeft(3) + " ")
                : _theme.Muted(text.PadLeft(3) + " ");
        }

        body.AddRange(Shown(table.Drivers).Select(row =>
        {
            string points = row.Points.ToString(CultureInfo.InvariantCulture).PadLeft(4);
            string gap = Gap(row.Place, row.Gap).PadLeft(5);
            return DriverName(row.Place, row.Name, row.TeamName, row.Own, columns) +
                string.Concat(row.Finishes.Take(columns.Rounds).Select((finish, round) => Cell(finish, round, row.Own))) +
                (row.Own ? _theme.Good(points + gap) : _theme.Header(points) + _theme.Muted(gap));
        }));
        while (body.Count < TableRows - 3)
        {
            body.Add(string.Empty);
        }

        string[] key =
        {
            _theme.Podium(1, " 1 ") + _theme.Muted("  win"),
            _theme.Podium(2, " 2 ") + " " + _theme.Podium(3, " 3 ") + _theme.Muted("  podium"),
            _theme.Header("8") + _theme.Muted(" scored points"),
            _theme.Muted("14 no points"),
            _theme.Bad("DNF") + _theme.Muted(" did not finish")
        };
        int count = key.Length;
        while (key.Take(count).Sum(Visible) + 2 * (count - 1) > columns.Inner)
        {
            count--;
        }

        body.Add(string.Join("  ", key.Take(count)));
        return Box(
            _theme,
            final
                ? Titled("LAST SEASON", $"the final table of season {table.Season}")
                : Titled("DRIVERS", $"every finish, {table.RacesRun} of {outlook.Races} rounds run"),
            body,
            columns.Inner + 4);
    }

    /// <summary>
    /// The drivers there is room for. A driver who scored and lost the seat
    /// stays in the table, so it can be longer than the field: your own
    /// drivers then take the last rows.
    /// </summary>
    private static IEnumerable<DriverTableRow> Shown(IReadOnlyList<DriverTableRow> drivers)
    {
        const int room = TableRows - 4;
        DriverTableRow[] below = drivers.Skip(room).Where(row => row.Own).ToArray();
        while (below.Length > 0 && drivers.Skip(room - below.Length).Count(row => row.Own) > below.Length)
        {
            below = drivers.Skip(room - below.Length).Where(row => row.Own).ToArray();
        }

        return drivers.Take(room - below.Length).Concat(below);
    }

    /// <summary>Before anyone has a finish: all the drivers by pace, against your quickest.</summary>
    private IReadOnlyList<string> Paces(StandingsOutlookSnapshot outlook, Columns columns)
    {
        const int gapWidth = 13;
        int before = columns.Team > 0 ? 4 : 0;
        int barWidth = columns.Inner - columns.Names - before - 4 - gapWidth;
        // The bars run from pace 40 to 90, further when somebody is outside that.
        int low = Math.Min(40, outlook.Drivers[^1].Pace);
        int high = Math.Max(90, outlook.Drivers[0].Pace);
        string space = new(' ', before);
        var body = new List<string>
        {
            DriverHeading(columns) + _theme.Muted(space + "PACE" + new string(' ', barWidth) + "ON YOUR BEST".PadLeft(gapWidth))
        };
        body.AddRange(outlook.Drivers.Take(TableRows - 4).Select(row =>
        {
            string pace = Pad(row.Pace.ToString(CultureInfo.InvariantCulture), 4);
            string bar = _theme.PercentBar((int)Math.Round((row.Pace - low) * 100d / (high - low)), barWidth);
            string gap = (row.OnYourBest == 0 ? row.Own ? "-" : "=" : row.OnYourBest.ToString("+0;-0", CultureInfo.InvariantCulture)).PadLeft(gapWidth);
            return DriverName(row.Place, row.Name, row.TeamName, row.Own, columns) + space +
                (row.Own ? _theme.Good(pace + bar + gap) : _theme.Header(pace) + _theme.Lit(bar) + _theme.Muted(gap));
        }));
        while (body.Count < TableRows - 3)
        {
            body.Add(string.Empty);
        }

        const string note = "Driver pace only. The game does not show you how good a rival's car is.";
        body.Add(_theme.Muted(note.Length <= columns.Inner ? note : Fit(_theme, "Driver pace only: a rival's car stays a secret.", columns.Inner)));
        return Box(_theme, Titled("WHO YOU ARE RACING", "all the drivers, quickest first"), body, columns.Inner + 4);
    }

    private IReadOnlyList<string> Constructors(ChampionshipTableSnapshot table, StandingsOutlookSnapshot outlook, FightSnapshot fight, int width)
    {
        int most = Math.Max(1, table.Constructors.Max(row => row.Points));
        bool final = outlook.Table is null;
        return Track(
            final ? Titled("CONSTRUCTORS", $"how season {table.Season} ended") : Titled("CONSTRUCTORS", "the race for the title"),
            "PTS",
            "GAP",
            table.Constructors
                .Select(row => new TrackRow(row.Place, row.Name, row.Own, row.Points / (double)most, row.Points, Gap(row.Place, row.Gap)))
                .ToArray(),
            // Last season's table has nothing to do with this season's target.
            final ? null : fight.Team.Target,
            width);
    }

    private IReadOnlyList<string> TeamPaces(StandingsOutlookSnapshot outlook, FightSnapshot fight, int width)
    {
        int best = outlook.Teams[0].Pace;
        // The slowest team still has room behind it: the gaps are small, and a car at the start would look like no pace at all.
        int start = Math.Min(best - 1, outlook.Teams[^1].Pace - 4);
        return Track(
            Titled("THE ORDER ON PAPER", "both drivers averaged"),
            "PACE",
            string.Empty,
            outlook.Teams
                .Select(row => new TrackRow(row.Place, row.Name, row.Own, (row.Pace - start) / (double)(best - start), row.Pace, string.Empty))
                .ToArray(),
            fight.Team.Target,
            width);
    }

    /// <summary>A team on the track; <paramref name="Share"/> is how far along it stands, 0 to 1.</summary>
    private sealed record TrackRow(int Place, string Name, bool Own, double Share, int Value, string Gap);

    /// <summary>Each team on two lines: the name and figures, and its car as far along the track as it has got.</summary>
    private IReadOnlyList<string> Track(string title, string value, string gap, IReadOnlyList<TrackRow> rows, int? target, int width)
    {
        const int figures = 6;
        int inner = width - 4;
        int nameWidth = Math.Min(Math.Max(18, rows.Max(row => row.Name.Length)), inner - 4 - 2 * figures);
        int track = Math.Min(40, inner - 4 - nameWidth - 2 * figures);
        if (track < 16)
        {
            track = 0;
        }

        string figureHead = value.PadLeft(figures) + gap.PadLeft(figures);
        var body = new List<string> { _theme.Muted("  # " + Pad("CONSTRUCTOR", inner - 4 - 2 * figures) + figureHead) };
        foreach (TrackRow row in rows.Take((TableRows - 3) / 2))
        {
            IReadOnlyList<string> car = track == 0 ? new[] { string.Empty, string.Empty } : Car(row, track);
            string name = $"{row.Place,3} " + Pad(Fit(_theme, row.Name, nameWidth), nameWidth);
            string number = row.Value.ToString(CultureInfo.InvariantCulture).PadLeft(figures);
            string behind = row.Gap.PadLeft(figures);
            body.Add(PadMarkup((row.Own ? _theme.Good(name) : Markup.Escape(name)) + car[0], inner - 2 * figures) +
                (row.Own ? _theme.Good(number + behind) : _theme.Header(number) + _theme.Muted(behind)));
            string mark = row.Place == target ? $"{(_theme.Ascii ? "^" : "▲")} target P{target}" : string.Empty;
            body.Add(PadMarkup(new string(' ', 4) + _theme.Good(mark), 4 + nameWidth) + car[1]);
        }

        while (body.Count < TableRows - 2)
        {
            body.Add(string.Empty);
        }

        return Box(_theme, title, body, width);
    }

    /// <summary>The board's small car, a row of dots at a time: b bright, a lit.</summary>
    private static readonly string[] SmallCar =
    {
        "",
        "",
        "a.a",
        ".a...a.a.bbbbb",
        "bbbbb.b.a.a.a.a.abb",
        "bb.b.b.a.a.a.a.a.bbb.a",
        "..b...............b...a",
        "bbbbbbaaaaaaaaaaabbbaaa"
    };

    private IReadOnlyList<string> Car(TrackRow row, int columns)
    {
        var canvas = new DotCanvas(_theme, columns, 2);
        int at = (int)Math.Round(Math.Clamp(row.Share, 0, 1) * (canvas.DotsWide - CarDots));
        DotInk Ink(DotInk ink) => row.Own && ink != DotInk.Shadow ? DotInk.Good : ink;
        // The way it has come is dotted; the way still to go is plain ground.
        for (int x = 0; x < at; x++)
        {
            canvas.Dot(x, 7, x % 6 < 4 ? Ink(DotInk.Muted) : DotInk.Shadow, '-');
            if (x % 3 == 0)
            {
                canvas.Dot(x, 4, Ink(DotInk.Muted), '-');
            }
        }

        for (int x = at + SmallCar[^1].Length; x < canvas.DotsWide; x++)
        {
            canvas.Dot(x, 7, DotInk.Shadow, '.');
        }

        for (int y = 0; y < SmallCar.Length; y++)
        {
            for (int x = 0; x < SmallCar[y].Length; x++)
            {
                if (SmallCar[y][x] != '.')
                {
                    canvas.Dot(at + x, y, Ink(SmallCar[y][x] == 'b' ? DotInk.Header : DotInk.Lit));
                }
            }
        }

        return canvas.Lines();
    }

    // ---- What a finish is worth ------------------------------------------

    private IReadOnlyList<string> Worth(GameSnapshot snapshot, StandingsOutlookSnapshot outlook, int inner, int rows)
    {
        const int labelWidth = 7;
        int step = Math.Clamp((inner - labelWidth) / outlook.Finishes.Count, 2, 4);
        int bar = step * 2 - 3;
        // The bars share what the gap, the places and the caption leave.
        int plot = rows - 2 - 3;
        int pointRows = (int)Math.Round(plot * 8d / 14);
        IReadOnlyList<string> Bars(int high, Func<FinishWorthSnapshot, int> amount, Func<FinishWorthSnapshot, DotInk> ink)
        {
            var canvas = new DotCanvas(_theme, step * outlook.Finishes.Count, high);
            int most = Math.Max(1, outlook.Finishes.Max(amount));
            foreach (FinishWorthSnapshot finish in outlook.Finishes)
            {
                int dots = (int)Math.Ceiling(amount(finish) * (double)(canvas.DotsHigh - 3) / most);
                canvas.Bar((finish.Position - 1) * step * 2, canvas.DotsHigh - 1, bar, dots, ink(finish));
            }

            return canvas.Lines();
        }

        IEnumerable<string> Named(string name, IReadOnlyList<string> bars) =>
            bars.Select((line, index) => (index == 0 ? _theme.Header(Pad(name, labelWidth)) : new string(' ', labelWidth)) + line);

        var body = new List<string>();
        body.AddRange(Named("POINTS", Bars(pointRows, finish => finish.Points, finish => finish.Position <= 3 ? DotInk.Header : DotInk.Lit)));
        body.Add(string.Empty);
        body.AddRange(Named("MONEY", Bars(plot - pointRows, finish => finish.PrizeMoney, _ => DotInk.Good)));
        body.Add(new string(' ', labelWidth) + string.Concat(outlook.Finishes.Select(finish =>
        {
            string text = Pad(step >= 4 ? $"P{finish.Position}" : finish.Position.ToString(CultureInfo.InvariantCulture), step);
            return finish.Position <= 3 ? _theme.Header(text) : _theme.Muted(text);
        })));
        FinishWorthSnapshot win = outlook.Finishes[0];
        FinishWorthSnapshot tenth = outlook.Finishes[Math.Min(9, outlook.Finishes.Count - 1)];
        string worth = $"A win: {win.Points} points, {CarPartsRenderer.Money(win.PrizeMoney)}. " +
            $"Tenth: {TeamPoints(tenth.Points)}, {CarPartsRenderer.Money(tenth.PrizeMoney)}.";
        string cost = $" Running a race costs about {CarPartsRenderer.Money(snapshot.Team!.RacingCost)}.";
        body.Add(_theme.Muted(worth.Length + cost.Length <= inner ? worth + cost : Fit(_theme, worth, inner)));
        return Box(_theme, Titled("WHAT EACH FINISH IS WORTH", "points, and prize money for each car"), body, inner + 4);
    }

    // ---- Points by round -------------------------------------------------

    /// <summary>
    /// A line for each team: solid for what happened, dotted for the rest of
    /// the season at the same rate, with its name and total at the end.
    /// </summary>
    private IReadOnlyList<string> PointsByRound(ChampionshipTableSnapshot table, StandingsOutlookSnapshot outlook, int inner, int rows)
    {
        const int scaleWidth = 6;
        const int valueWidth = 4;
        ConstructorTableRow[] teams = table.Constructors.ToArray();
        int nameWidth = Math.Clamp(teams.Max(team => team.Name.Length), 12, 18);
        int plotRows = rows - 2 - 2;
        var canvas = new DotCanvas(_theme, inner - scaleWidth - nameWidth - valueWidth, plotRows);
        int run = table.RacesRun;
        int races = outlook.Races;
        bool over = run == races;
        int ticks = plotRows >= 12 ? 4 : 2;
        int highest = Math.Max(1, teams.Max(team => team.Projected));
        int step = new[] { 10, 20, 25, 50, 100, 150, 200, 250, 300, 500 }.First(size => size * ticks >= highest || size == 500);
        int ground = canvas.DotsHigh - 3;
        double X(double round) => 2 + round * (canvas.DotsWide - 6) / races;
        int Y(double points) => (int)Math.Round(ground - points * (ground - 3) / (step * ticks));
        int now = (int)Math.Round(X(run));
        int own = teams.FirstOrDefault(team => team.Own)?.Place ?? 0;
        DotInk Ink(ConstructorTableRow team) => team.Own ? DotInk.Good
            : own > 0 && Math.Abs(team.Place - own) == 1 ? DotInk.Header
            : DotInk.Muted;

        for (int tick = 1; tick <= ticks; tick++)
        {
            for (int x = 0; x <= X(races); x += 3)
            {
                canvas.Dot(x, Y(tick * step), DotInk.Shadow, '.');
            }
        }

        for (int x = 0; x < canvas.DotsWide; x++)
        {
            canvas.Dot(x, ground, DotInk.Muted, '-');
        }

        for (int y = 0; y < ground; y += 2)
        {
            canvas.Dot(now, y, DotInk.Muted, ':');
        }

        foreach (ConstructorTableRow team in teams.OrderBy(team => team.Own))
        {
            char mark = team.Own ? '#' : Ink(team) == DotInk.Header ? 'o' : '+';
            int thick = team.Own ? 1 : 0;
            int previous = Y(0);
            for (int x = (int)X(0); x <= now; x++)
            {
                double at = Math.Clamp((x - X(0)) / (X(races) - X(0)) * races, 0, run);
                int round = Math.Min((int)at, run - 1);
                int y = Y(team.PointsByRound[round] + (team.PointsByRound[round + 1] - team.PointsByRound[round]) * (at - round));
                for (int dot = Math.Min(previous, y) - thick; dot <= Math.Max(previous, y) + thick; dot++)
                {
                    canvas.Dot(x, dot, Ink(team), mark);
                }

                previous = y;
            }

            for (int x = now + 3; !over && x <= X(races); x += team.Own ? 2 : 3)
            {
                canvas.Dot(x, Y(team.Points + (team.Projected - team.Points) * (x - X(run)) / (X(races) - X(run))), Ink(team), team.Own ? '#' : '.');
            }
        }

        // The names stand level with the end of their line, and move apart where they would meet.
        var names = new Dictionary<int, ConstructorTableRow>();
        ConstructorTableRow[] named = teams
            .OrderByDescending(team => team.Own)
            .ThenByDescending(team => Ink(team) == DotInk.Header || team.Place == 1)
            .ThenBy(team => team.Place)
            .Take(plotRows)
            .OrderBy(team => team.Place)
            .ToArray();
        int free = 0;
        for (int index = 0; index < named.Length; index++)
        {
            int row = Math.Max(free, Math.Min(plotRows - (named.Length - index), Y(named[index].Projected) / 4));
            names[row] = named[index];
            free = row + 1;
        }

        IReadOnlyList<string> drawn = canvas.Lines();
        var body = new List<string>();
        for (int row = 0; row < plotRows; row++)
        {
            int? tick = Enumerable.Range(0, ticks + 1).Where(item => Y(item * step) / 4 == row).Select(item => (int?)item * step).FirstOrDefault();
            string name = string.Empty;
            if (names.TryGetValue(row, out ConstructorTableRow? team))
            {
                string text = Pad(Fit(_theme, team.Name, nameWidth), nameWidth) + team.Projected.ToString(CultureInfo.InvariantCulture).PadLeft(valueWidth);
                name = Ink(team) switch
                {
                    DotInk.Good => _theme.Good(text),
                    DotInk.Header => _theme.Header(text),
                    _ => _theme.Muted(text)
                };
            }

            body.Add(_theme.Muted($"{tick,4}".PadRight(scaleWidth)) + drawn[row] + name);
        }

        body.Add(new string(' ', scaleWidth) + Rounds(races, run, round => (int)(X(round) / 2)));
        string[] captions = over
            ? new[] { "The whole season, race by race." }
            : new[]
            {
                "Solid is what happened. Dotted is where each team ends if it keeps scoring like this.",
                "Solid: so far. Dotted: the rest at the same rate."
            };
        body.Add(_theme.Muted(captions.FirstOrDefault(caption => caption.Length <= inner) ?? string.Empty));
        return Box(
            _theme,
            Titled("POINTS BY ROUND", over ? "constructors, the whole season" : "constructors, with the season so far carried on"),
            body,
            inner + 4);
    }

    /// <summary>"0 R1 now R3 R10": today stands out, and rounds without room are left out.</summary>
    private string Rounds(int races, int run, Func<int, int> columnOf)
    {
        var labels = new SortedDictionary<int, (string Text, bool Now)>();
        foreach (int round in new[] { run, 0, races }.Concat(Enumerable.Range(1, races)).Distinct())
        {
            string text = round == run ? "now" : round == 0 ? "0" : $"R{round}";
            int start = Math.Max(0, columnOf(round) - text.Length / 2);
            if (labels.All(item => start > item.Key + item.Value.Text.Length || start + text.Length < item.Key))
            {
                labels[start] = (text, round == run);
            }
        }

        string line = string.Empty;
        foreach ((int start, (string text, bool today)) in labels)
        {
            line = PadMarkup(line, start) + (today ? _theme.Header(text) : _theme.Muted(text));
        }

        return line;
    }

    // ---- Your fight ------------------------------------------------------

    private IReadOnlyList<string> Fight(GameSnapshot snapshot, StandingsOutlookSnapshot outlook, FightSnapshot fight, int width, int rows)
    {
        int inner = width - 4;
        int room = rows - 2;
        bool raced = outlook.Table is not null;
        int left = outlook.Races - (outlook.Table?.RacesRun ?? 0);
        string about = !raced ? "before the first race"
            : left == 0 ? "the season is over"
            : $"{outlook.NextCircuit} next, {left} round{(left == 1 ? string.Empty : "s")} to go";
        string Beside(FightDriverSnapshot driver, string side) => !raced ? $"pace {driver.Value}"
            : $"P{driver.Place}, {(driver.Gap == 0 ? "level" : $"{driver.Gap} {side}")}";
        (string Label, FightDriverSnapshot? Driver, string About, bool You)[] drivers =
        {
            (raced ? "RIVAL AHEAD" : "JUST QUICKER", fight.Ahead, fight.Ahead is null ? raced ? "you lead" : "you are quickest" : Beside(fight.Ahead, "ahead"), false),
            ("YOU", fight.You, raced ? $"P{fight.You.Place}, {TeamPoints(fight.You.Value)}" : $"pace {fight.You.Value}", true),
            (raced ? "RIVAL BEHIND" : "JUST SLOWER", fight.Behind, fight.Behind is null ? "you are last" : Beside(fight.Behind, "behind"), false)
        };
        IReadOnlyList<string> words = Words(snapshot, outlook, fight, left, inner);
        var body = new List<string>();
        int step = Math.Min(21, (inner - Faces.Size) / 2);
        if (step > Faces.Size && room >= Faces.Rows + 3 + words.Count)
        {
            // Three faces side by side, a column in from the edge as on the board.
            string margin = inner > 2 * step + Faces.Size ? " " : string.Empty;
            IReadOnlyList<string>[] cards = drivers.Select((item, column) =>
            {
                Func<string, string> ink = item.You ? _theme.Good : _theme.Header;
                (IReadOnlyList<string> face, _) = item.Driver is null
                    ? (Enumerable.Repeat(string.Empty, Faces.Rows).ToArray(), 0)
                    : Faces.Block(_theme, item.Driver.Name, outfit: Outfit.RaceSuit);
                return (IReadOnlyList<string>)new[] { item.You ? _theme.Good(item.Label) : _theme.Muted(item.Label) }
                    .Concat(face.Take(Faces.Rows))
                    .Append(ink(Fit(_theme, item.Driver?.Name ?? "nobody", column < 2 ? step - 1 : Math.Min(step - 1, inner - margin.Length - 2 * step))))
                    .Append(item.You ? _theme.Good(item.About) : Markup.Escape(item.About))
                    .ToArray();
            }).ToArray();
            for (int row = 0; row < cards[0].Count; row++)
            {
                body.Add(margin + PadMarkup(cards[0][row], step) + PadMarkup(cards[1][row], step) + cards[2][row]);
            }
        }
        else
        {
            foreach ((string label, FightDriverSnapshot? driver, string where, bool you) in drivers)
            {
                string name = Pad(Fit(_theme, driver?.Name ?? "nobody", Math.Max(8, inner - 26)), Math.Max(8, Math.Min(18, inner - 26)) + 1);
                string line = Fit(_theme, Pad(label.Split(' ')[^1], 9) + name + where, inner);
                body.Add(you ? _theme.Good(line) : Markup.Escape(line));
            }
        }

        if (body.Count + 1 + words.Count <= room)
        {
            body.Add(string.Empty);
        }

        body.AddRange(words);
        while (body.Count < room)
        {
            body.Add(string.Empty);
        }

        return Box(_theme, Titled("YOUR FIGHT", inner >= 50 ? about : left == 0 ? "season over" : raced ? $"{left} to go" : "by pace"), body.Take(room).ToArray(), width);
    }

    /// <summary>Five lines on what the fight needs; each has a shorter form for a narrow box.</summary>
    private IReadOnlyList<string> Words(GameSnapshot snapshot, StandingsOutlookSnapshot outlook, FightSnapshot fight, int left, int inner)
    {
        string Line(string label, Func<string, string> ink, params string[] texts)
        {
            string head = Pad(label, Math.Max(10, label.Length)) + " ";
            int room = inner - head.Length;
            return _theme.Header(head) + ink(texts.FirstOrDefault(text => text.Length <= room) ?? Fit(_theme, texts[^1], room));
        }

        string Plain(string text) => Markup.Escape(text);
        string you = ShortName(fight, fight.You.Name);
        TargetFightSnapshot team = fight.Team;
        TargetFightSnapshot driver = fight.Driver;
        if (outlook.Table is null)
        {
            PastSeasonSnapshot? last = snapshot.History?.LastOrDefault();
            return new[]
            {
                team.Met
                    ? Line($"TEAM P{team.Target}", Plain, $"You are P{team.Place} on paper, so P{team.Target} is within reach.", $"P{team.Place} on paper.")
                    : Line($"TEAM P{team.Target}", Plain, $"You are P{team.Place} on paper: the board asks for more.", $"P{team.Place} on paper."),
                Line($"DRIVER P{driver.Target}", Plain, $"{you} is P{driver.Place} on pace.", $"P{driver.Place} on pace."),
                last?.Review is { TargetMet: false }
                    ? Line("LAST CHANCE", _theme.Bad, "You missed last year: miss again and you are out.", "Miss again and you are out.", "Don't miss again.")
                    : Line("MISS TWICE", Plain, "Two missed team targets in a row end the job.", "Two in a row end the job.", "You lose the job."),
                Line("LEVEL ON POINTS", _theme.Muted, "More wins goes first.", "More wins first."),
                outlook.LastSeason?.Constructors.FirstOrDefault(row => row.Own) is { } own
                    ? Line("LAST SEASON", _theme.Muted, $"You finished P{own.Place} with {TeamPoints(own.Points)}.", $"P{own.Place}, {TeamPoints(own.Points)}.")
                    : Line("FROM SEASON 2", _theme.Muted, "Last year's final table shows here instead.", "Last year's table.")
            };
        }

        string verb = left == 0 ? "finished" : "are";
        Func<string, string> Verdict(TargetFightSnapshot target) => target.Met ? _theme.Good : _theme.Bad;
        string teamPlace = $"You {verb} P{team.Place}";
        string[] teamWords = team.Rival is null ? new[] { $"{teamPlace}.", $"P{team.Place}." }
            : team.Margin == 0 ? new[] { $"{teamPlace}, level with {team.Rival}.", $"{teamPlace}, level.", $"P{team.Place}, level." }
            : team.Met ? new[] { $"{teamPlace}, {TeamPoints(team.Margin)} clear of {team.Rival}.", $"{teamPlace}, {TeamPoints(team.Margin)} clear.", $"P{team.Place}, {team.Margin} clear." }
            : new[] { $"{teamPlace}, {TeamPoints(team.Margin)} behind {team.Rival}.", $"{teamPlace}, {TeamPoints(team.Margin)} short.", $"P{team.Place}, {team.Margin} short." };
        string finished = left == 0 ? "finished" : "is";
        string[] driverWords = driver.Met
            ? new[] { $"{fight.You.Name} {finished} P{driver.Place}. On target.", $"{you} {finished} P{driver.Place}. On target.", $"P{driver.Place}, on target." }
            : new[]
            {
                $"{fight.You.Name} {finished} P{driver.Place}, {TeamPoints(driver.Margin)} behind {driver.Rival}.",
                $"{you} {finished} P{driver.Place}, {TeamPoints(driver.Margin)} short.",
                $"P{driver.Place}, {driver.Margin} short."
            };
        string mates = string.Join(", ", fight.TeamMates.Select(mate => $"{ShortName(fight, mate.Name)} {mate.Value}")) + ".";
        FightDriverSnapshot[] scorers = fight.TeamMates.Where(mate => mate.Value > 0).ToArray();
        string alone = scorers.Length == 1 && fight.TeamMates.Count > 1 ? $" {ShortName(fight, scorers[0].Name)} has all your points." : string.Empty;
        return new[]
        {
            NextRace(fight, left, you, (label, texts) => Line(label, Plain, texts)),
            Line($"TEAM P{team.Target}", Verdict(team), teamWords),
            Line($"DRIVER P{driver.Target}", Verdict(driver), driverWords),
            Line("TEAM MATES", Plain, mates + alone, mates),
            left == 0
                ? Line("STILL OPEN", Plain, "Nothing: every round has been run.", "Nothing.")
                : Line("STILL OPEN", Plain, $"{fight.DriverPointsLeft} points a driver, {fight.TeamPointsLeft} a team.", $"{fight.DriverPointsLeft} each.")
        };
    }

    private static string NextRace(FightSnapshot fight, int left, string you, Func<string, string[], string> line)
    {
        if (left == 0)
        {
            return line("SEASON", new[] { $"{fight.You.Name} ends it P{fight.You.Place} with {TeamPoints(fight.You.Value)}.", $"P{fight.You.Place}, {TeamPoints(fight.You.Value)}." });
        }

        if (fight.Overtake is not { } overtake)
        {
            return line("NEXT RACE", fight.Ahead is null && fight.Behind is { } chaser
                ? new[] { $"{you} leads {ShortName(fight, chaser.Name)} by {TeamPoints(chaser.Gap)}.", $"{you} leads." }
                : new[] { $"{you} needs points.", "Score points." });
        }

        string rival = ShortName(fight, overtake.Rival);
        string again = overtake.Last.Points == 0 ? $"If {rival} scores 0 again" : $"If {rival} finishes P{overtake.Last.Position} again";
        string repeat = overtake.Last.Points == 0 ? $"{rival} scores 0" : $"{rival} is P{overtake.Last.Position} again";
        return line("NEXT RACE", overtake.Needed is int needed
            ? new[] { $"{again}, P{needed} puts {you} ahead.", $"{again.Replace(" finishes ", " is ")}, P{needed} puts {you} ahead.", $"P{needed} is enough if {repeat}.", $"P{needed} may pass {rival}.", $"P{needed} may do it." }
            : new[] { $"{again}, even a win is not enough.", $"Even a win is not enough if {repeat}.", "A win is not enough." });
    }

    private static string TeamPoints(int points) => points == 1 ? "1 point" : $"{points} points";

    /// <summary>Points behind the leader: "-" for the leader, "0" for anyone level.</summary>
    private static string Gap(int place, int gap) => place == 1 ? "-" : gap == 0 ? "0" : $"-{gap}";

    /// <summary>A driver's surname, with the initial when someone else in the fight has the same one.</summary>
    private static string ShortName(FightSnapshot fight, string name)
    {
        string surname = TeamViewRenderer.Surname(name);
        bool shared = fight.TeamMates.Append(fight.Ahead).Append(fight.Behind).OfType<FightDriverSnapshot>()
            .Any(other => other.Name != name && TeamViewRenderer.Surname(other.Name) == surname);
        return shared && surname != name ? $"{name[0]}. {surname}" : surname;
    }

    // ---- The small window ------------------------------------------------

    private IEnumerable<string> Compact(GameSnapshot snapshot, int width, int height)
    {
        SeasonSnapshot? season = snapshot.Season;
        if (season is null)
        {
            return new[] { " " + _theme.Muted("The standings start with the season.") };
        }

        string team = snapshot.Team!.Name;
        bool raced = TeamViewRenderer.Raced(snapshot);
        ChampionshipStandingSnapshot[] drivers = season.DriverStandings.ToArray();
        ChampionshipStandingSnapshot[] constructors = season.ConstructorStandings.ToArray();
        // Each name column gets what its longest name needs; the longest give way when that is too much.
        int Longest(IEnumerable<string> names, int least) => Math.Max(least, names.Select(name => name.Length).DefaultIfEmpty(0).Max());
        int[] widths =
        {
            Longest(drivers.Select(standing => standing.Name), 11),
            Longest(drivers.Select(standing => standing.TeamName), 10),
            Longest(constructors.Select(standing => standing.Name), 12)
        };
        while (widths.Sum() > Math.Max(33, width - 33))
        {
            widths[Array.IndexOf(widths, widths.Max())]--;
        }

        (int driverWidth, int teamWidth, int constructorWidth) = (widths[0], widths[1], widths[2]);
        int leaderDrivers = drivers.FirstOrDefault()?.Points ?? 0;
        int leaderConstructors = constructors.FirstOrDefault()?.Points ?? 0;

        var left = new List<string>
        {
            _theme.Muted($"{"#",3} {Pad("DRIVER", driverWidth)} {Pad("TEAM", teamWidth)} {"PTS",3} {"GAP",4}")
        };
        // Nobody has a place before the first race.
        string Place(int index) => raced ? (index + 1).ToString() : "-";
        string DriverRow(int index)
        {
            ChampionshipStandingSnapshot standing = drivers[index];
            string gap = index == 0 || !raced ? "-" : $"-{leaderDrivers - standing.Points}";
            string row = $"{Place(index),3} {Pad(Fit(_theme, standing.Name, driverWidth), driverWidth)} " +
                $"{Pad(Fit(_theme, standing.TeamName, teamWidth), teamWidth)} {standing.Points,3} {gap,4}";
            return standing.TeamName == team ? _theme.Good(row) : Markup.Escape(row);
        }

        // Fill the rows the screen has (one is the header); when the field is
        // longer, keep room for "…" and your own drivers below the cut.
        int room = height > 1 ? Math.Max(CompactRows, height - 1) : CompactRows;
        int shown = Math.Min(room, drivers.Length);
        int[] OwnBelow(int cut) => Enumerable.Range(cut, Math.Max(0, drivers.Length - cut))
            .Where(index => drivers[index].TeamName == team)
            .ToArray();
        int[] ownBelow = OwnBelow(shown);
        while (ownBelow.Length > 0 && shown > 1 && shown + 1 + ownBelow.Length > room)
        {
            shown--;
            ownBelow = OwnBelow(shown);
        }

        for (int index = 0; index < shown; index++)
        {
            left.Add(DriverRow(index));
        }

        if (ownBelow.Length > 0)
        {
            left.Add(_theme.Muted(_theme.Ascii ? "  ..." : "  …"));
            left.AddRange(ownBelow.Select(DriverRow));
        }

        var right = new List<string>
        {
            _theme.Muted($"{"#",3} {Pad("CONSTRUCTOR", constructorWidth)} {"PTS",4} {"GAP",5}")
        };
        for (int index = 0; index < Math.Min(Math.Max(CompactRows + 2, room), constructors.Length); index++)
        {
            ChampionshipStandingSnapshot standing = constructors[index];
            string gap = index == 0 || !raced ? "-" : $"-{leaderConstructors - standing.Points}";
            string row = $"{Place(index),3} {Pad(Fit(_theme, standing.Name, constructorWidth), constructorWidth)} {standing.Points,4} {gap,5}";
            right.Add(standing.Name == team ? _theme.Good(row) : Markup.Escape(row));
        }

        int leftWidth = 3 + 1 + driverWidth + 1 + teamWidth + 1 + 3 + 1 + 4;
        string bar = _theme.Muted(_theme.Ascii ? " | " : " │ ");
        var lines = new List<string>();
        for (int row = 0; row < Math.Max(left.Count, right.Count); row++)
        {
            string a = row < left.Count ? left[row] : string.Empty;
            string b = row < right.Count ? right[row] : string.Empty;
            lines.Add(" " + PadMarkup(a, leftWidth) + bar + b);
        }

        return lines;
    }

    // ---- The status line -------------------------------------------------

    public static string? Advice(GameSnapshot snapshot, StandingsOutlookSnapshot? outlook)
    {
        if (outlook is { Table: null, Fight.Team: { Place: > 0 } paper } && outlook.Teams.Count > 1)
        {
            return $"On driver pace you start the year P{paper.Place} of {outlook.Teams.Count}. The board wants P{paper.Target} or better.";
        }

        ChampionshipStandingSnapshot[] drivers = snapshot.Season?.DriverStandings.ToArray() ??
            Array.Empty<ChampionshipStandingSnapshot>();
        int best = Array.FindIndex(drivers, standing => standing.TeamName == snapshot.Team?.Name);
        if (best < 0)
        {
            return null;
        }

        if (!TeamViewRenderer.Raced(snapshot))
        {
            return "Places count from the first race.";
        }

        if (best == 0)
        {
            return $"{drivers[0].Name} leads the drivers' championship.";
        }

        ChampionshipStandingSnapshot ahead = drivers[best - 1];
        int gap = ahead.Points - drivers[best].Points;
        return gap == 0
            ? $"{drivers[best].Name} is level on points with {ahead.Name} for P{best}."
            : $"{drivers[best].Name} is {gap} point{(gap == 1 ? string.Empty : "s")} behind {ahead.Name} for P{best}.";
    }
}
