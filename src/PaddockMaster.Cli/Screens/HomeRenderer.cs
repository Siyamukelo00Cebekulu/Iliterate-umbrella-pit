using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Core;
using Spectre.Console;

namespace PaddockMaster.Cli.Screens;

/// <summary>
/// The top of Team HQ: the next event and budget boxes, the race strip and
/// the championship line. Each line fits <c>width</c> visible columns.
/// </summary>
public sealed class HomeRenderer
{
    private const int BudgetWidth = 31;
    private readonly Theme _theme;

    public HomeRenderer(Theme theme)
    {
        _theme = theme;
    }

    public IReadOnlyList<string> Dashboard(GameSnapshot snapshot, int width)
    {
        var lines = new List<string> { Divider(width) };
        TeamSnapshot? team = snapshot.Team;
        if (team is null)
        {
            lines.Add(_theme.Warning(" No team has been created yet."));
            lines.Add(Divider(width));
            return lines;
        }

        if (width >= 60)
        {
            // When the money is about to run out, its box takes the heavy frame and says so.
            int eventWidth = width - BudgetWidth - 2;
            string? trouble = MoneyTrouble(snapshot);
            lines.AddRange(TextBlocks.Side(
                TextBlocks.Box(_theme, _theme.Header("NEXT EVENT"), NextEvent(snapshot, eventWidth - 4), eventWidth, heavy: trouble is null),
                TextBlocks.Box(
                    _theme,
                    trouble is null ? _theme.Section("BUDGET") : _theme.Bad(trouble),
                    Budget(snapshot, BudgetWidth - 4),
                    BudgetWidth,
                    heavy: trouble is not null),
                eventWidth));
        }
        else
        {
            lines.AddRange(TextBlocks.Box(_theme, _theme.Header("NEXT EVENT"), NextEvent(snapshot, width - 5), width - 1, heavy: true)
                .Select(line => " " + line));
            lines.Add(" " + Budget(snapshot, width - 2)[0]);
        }

        if (snapshot.Calendar is CalendarSnapshot calendar)
        {
            lines.Add(Races(calendar, width));
        }

        lines.Add(Championship(snapshot, width));
        lines.Add(Divider(width));
        return lines;
    }

    /// <summary>What to look at when nothing else is on the status line, or null.</summary>
    public static string? Advice(GameSnapshot snapshot)
    {
        TeamSnapshot? team = snapshot.Team;
        if (team is null)
        {
            return null;
        }

        if (snapshot.CareerOver)
        {
            return "Your career is over. Start a new one from the title screen.";
        }

        if (snapshot.Season?.Review is SeasonReview review)
        {
            return $"Season {review.Season} is over: read the Season review, then choose Next season.";
        }

        if (team.Drivers.Count < 2 && (snapshot.Season is not null || snapshot.SeasonNumber > 1))
        {
            return "You need two drivers to race: sign one in Driver market.";
        }

        if (MoneyTrouble(snapshot) is not null)
        {
            (int perRace, _) = TeamViewRenderer.NetPerRace(snapshot);
            string loss = $"You lose {CarPartsRenderer.Money(-perRace)} a race";
            return TeamViewRenderer.Runway(team.Budget, perRace) switch
            {
                0 => $"{loss}: can't pay for the next. Cut costs: V, FINANCES.",
                int left => $"{loss}: money for {left} more. Cut costs: V, FINANCES."
            };
        }

        if (snapshot.StaffOffer is StaffOfferSnapshot offer)
        {
            return $"{offer.RivalTeam} want {offer.StaffName}: answer in Staff before the next race.";
        }

        string where = NextCircuit(snapshot) is Circuit circuit ? $" before {circuit.Name}" : string.Empty;
        PartSnapshot? worn = team.Development?.Parts
            .Where(part => part.Risk == "HIGH")
            .OrderBy(part => part.Condition)
            .FirstOrDefault();
        if (worn is not null)
        {
            return $"Chief mechanic: {worn.Name.ToLowerInvariant()} at {worn.Condition}% life. Replace it{where}.";
        }

        DriverContractSnapshot? ending = team.DriverContracts?
            .Where(contract => contract.RacesLeft == 1)
            .FirstOrDefault();
        return ending is null
            ? null
            : $"{ending.DriverName}'s contract ends after the next race: extend it in Team view.";
    }

    /// <summary>A short warning once the money covers three races or fewer at the season's rate; null before that.</summary>
    internal static string? MoneyTrouble(GameSnapshot snapshot)
    {
        (int perRace, int races) = TeamViewRenderer.NetPerRace(snapshot);
        if (snapshot.Team is not TeamSnapshot team || races == 0 || perRace >= 0 || snapshot.Season?.Review is not null)
        {
            return null;
        }

        return TeamViewRenderer.Runway(team.Budget, perRace) switch
        {
            0 => "CAN'T PAY FOR NEXT RACE",
            1 => "MONEY FOR 1 MORE RACE",
            <= 3 and int left => $"MONEY FOR {left} MORE RACES",
            _ => null
        };
    }

    private IReadOnlyList<string> NextEvent(GameSnapshot snapshot, int inner)
    {
        SeasonSnapshot? season = snapshot.Season;
        CalendarSnapshot? calendar = snapshot.Calendar;
        if (season is null)
        {
            CalendarRow? first = calendar?.Rows.FirstOrDefault();
            return new[]
            {
                _theme.Header(snapshot.SeasonNumber > 1 ? $"SEASON {snapshot.SeasonNumber} NOT STARTED" : "SEASON NOT STARTED"),
                Markup.Escape(Fit(first is null
                    ? "The calendar is set when the season starts."
                    : $"{calendar!.Rows.Count} rounds, from {first.Circuit} to {calendar.Rows[^1].Circuit}.", inner)),
                Markup.Escape(Fit("Start season to begin round 1.", inner)),
                first is null ? string.Empty : CarNeeds(SeasonCalendar.Find(first.Circuit), inner)
            };
        }

        if (season.Review is SeasonReview review)
        {
            return Review(review, inner);
        }

        if (season.CurrentEventIndex >= season.Calendar.Count)
        {
            string outcome = season.Outcome switch
            {
                SeasonOutcome.Won => _theme.Good("SEASON WON"),
                SeasonOutcome.Lost => _theme.Bad("SEASON LOST"),
                _ => _theme.Header("SEASON OVER")
            };
            string explanation = season.OutcomeExplanation ?? string.Empty;
            return new[]
            {
                outcome,
                Markup.Escape(Fit(explanation, inner)),
                Markup.Escape(Fit(explanation.Length > inner ? explanation[(inner - 1)..].Trim() : string.Empty, inner)),
                _theme.Muted("points ") + _theme.Header((calendar?.PlayerPointsTotal ?? 0).ToString())
            };
        }

        // Once a race has been run the next round is the next event.
        int index = season.CurrentEventIndex;
        SeasonEventSnapshot? finished = null;
        if (season.Calendar[index].RaceCompleted && index + 1 < season.Calendar.Count)
        {
            finished = season.Calendar[index++];
        }

        SeasonEventSnapshot current = season.Calendar[index];
        Circuit circuit = SeasonCalendar.Find(current.Name);
        string laps = $"{current.LapCount} LAPS";
        string title = $"ROUND {index + 1} OF {season.Calendar.Count} · {circuit.Name.ToUpperInvariant()}";
        string country = $" · {circuit.Country.ToUpperInvariant()}";
        title += title.Length + country.Length < inner - laps.Length ? country : string.Empty;
        // This race's forecast, the same figure as the circuit guide and the car setup.
        string rain = current.RaceForecast is not SessionForecast forecast ? "Rain --"
            : forecast.PeakRain < 0.1 ? "Dry race"
            : $"Rain {(int)Math.Round(forecast.PeakRain * 100)}%";
        string done = _theme.Ascii ? "[x]" : "■";
        string open = _theme.Ascii ? "[ ]" : "□";
        bool weekendOpen = snapshot.Phase == GamePhase.RaceWeekend && !current.RaceCompleted;
        string Step(bool finished, string name, bool next) => finished
            ? _theme.Good($"{done} {name}")
            : next && weekendOpen ? _theme.Header($"{open} {name}") : _theme.Muted($"{open} {name}");
        WeekendState? weekend = current.Weekend;
        string? grid = weekend?.Grid is { } slots && snapshot.Team is not null
            ? string.Join("/", slots.Where(slot => slot.TeamName == snapshot.Team.Name).Select(slot => $"P{slot.Position}"))
            : null;
        bool practiced = weekend?.PracticeDone == true || current.Practice is not null;
        string practice = Step(practiced || current.RaceCompleted, "PRACTICE", !practiced);
        string qualifying = Step(grid is not null || current.RaceCompleted,
            string.IsNullOrEmpty(grid) ? "QUALI" : $"QUALI {grid}", practiced && grid is null);
        string race = Step(current.RaceCompleted, "RACE", grid is not null);
        return new[]
        {
            TextBlocks.Spread(_theme.Section(Fit(title, inner - laps.Length - 1)), _theme.Section(laps), inner),
            TextBlocks.Spread(Markup.Escape(Fit(circuit.Character.Traits, inner - rain.Length - 1)), _theme.Header(rain), inner),
            finished is null
                ? $"{practice}  {qualifying}  {race}"
                : _theme.Good(Fit($"{done} {finished.Name.ToUpperInvariant()} DONE", inner)),
            CarNeeds(circuit, inner)
        };
    }

    /// <summary>The finished season in four lines: the verdict, the result, the money and what comes next.</summary>
    private IReadOnlyList<string> Review(SeasonReview review, int inner)
    {
        string title = review.Verdict switch
        {
            BoardVerdict.Pleased => _theme.Good(Fit($"SEASON {review.Season} COMPLETE · BOARD PLEASED", inner)),
            BoardVerdict.Warning => _theme.Warning(Fit($"SEASON {review.Season} COMPLETE · TARGET MISSED", inner)),
            BoardVerdict.Sacked => _theme.Bad(Fit("SACKED · CAREER OVER", inner)),
            _ => _theme.Bad(Fit("BANKRUPT · CAREER OVER", inner))
        };
        string result = $"Constructors P{review.ConstructorsPosition}, target P{review.ConstructorsTarget} · {review.Points} pts";
        string money = review.Verdict switch
        {
            BoardVerdict.Pleased => $"Sponsor bonus {CarPartsRenderer.Money(review.SponsorBonus)}. Next target P{review.NextConstructorsTarget}.",
            BoardVerdict.Warning => $"No bonus. Miss P{review.NextConstructorsTarget} next season and you are out.",
            BoardVerdict.Sacked => "Two seasons short of the target: the board lets you go.",
            _ => "The money ran out: the team closes its doors."
        };
        string next = review.CareerOver
            ? "Start a new career from the title screen."
            : $"Season review, then Next season ({review.Season + 1}).";
        return new[]
        {
            title,
            Markup.Escape(Fit(result, inner)),
            Markup.Escape(Fit(money, inner)),
            _theme.Muted(Fit(next, inner))
        };
    }

    private string CarNeeds(Circuit circuit, int inner)
    {
        string needs = string.Join(" · ", circuit.Character.KeyAttributes()
            .Select(attribute => CarDevelopmentView.ShortName(attribute).ToUpperInvariant()));
        return _theme.Muted("Car needs ") + Markup.Escape(Fit(needs.Replace(" · ", "  ", StringComparison.Ordinal), inner - 10));
    }

    private IReadOnlyList<string> Budget(GameSnapshot snapshot, int inner)
    {
        TeamSnapshot team = snapshot.Team!;
        string balance = $"{team.Budget:C0}";
        var lines = new List<string>
        {
            team.Finances?.Bankrupt == true
                ? _theme.Bad(Fit($"{balance} BANKRUPT", inner))
                : _theme.Header(Fit(balance, inner))
        };
        (int perRace, int races) = TeamViewRenderer.NetPerRace(snapshot);
        string Label(string text) => _theme.Muted(TextBlocks.Pad(text, 12));
        string net = races == 0
            ? _theme.Muted("--")
            : perRace >= 0
                ? _theme.Good("+ " + CarPartsRenderer.Money(perRace))
                : _theme.Bad("- " + CarPartsRenderer.Money(-perRace));
        lines.Add(Label("Net/race") + net);
        string lasts = TeamViewRenderer.Lasts(snapshot);
        lines.Add(Label("Money lasts") + (MoneyTrouble(snapshot) is null ? Markup.Escape(lasts) : _theme.Bad(lasts)));
        SponsorSnapshot? sponsor = team.Sponsors?.FirstOrDefault(item => !item.Paid);
        string sponsors = team.Sponsors is not { Count: > 0 }
            ? _theme.Muted("none")
            : sponsor is null
                ? _theme.Good(_theme.Ascii ? "all paid" : "✓ all paid")
                // Nothing is at risk before a race has been run: name the target instead.
                : races == 0
                    ? Markup.Escape($"target top {sponsor.MinimumPosition}")
                    : sponsor.ObjectiveMet
                        ? _theme.Good($"{CarPartsRenderer.Money(sponsor.PaymentAmount)} due")
                        : _theme.Warning($"{CarPartsRenderer.Money(sponsor.PaymentAmount)} at risk");
        lines.Add(Label("Sponsors") + sponsors);
        return lines;
    }

    /// <summary>
    /// One line: every round's code, your best finish in the ones done, the
    /// next round in brackets. Older results drop out first when space is short.
    /// </summary>
    private string Races(CalendarSnapshot calendar, int width)
    {
        const string label = " RACES ";
        CalendarRow[] rows = calendar.Rows.ToArray();
        bool[] showResult = rows.Select(row => row.Status == CalendarStatus.Done).ToArray();
        string Text(int index) => rows[index].Status switch
        {
            CalendarStatus.Next => $"[{rows[index].Code}]",
            CalendarStatus.Done when showResult[index] =>
                $"{rows[index].Code} {(rows[index].BestPlayerPosition is int position ? $"P{position}" : "DNF")}",
            _ => rows[index].Code
        };
        int Width(int gap) => label.Length + rows.Select((_, index) => Text(index).Length).Sum() + gap * Math.Max(0, rows.Length - 1);
        for (int index = 0; index < rows.Length && Width(1) > width; index++)
        {
            showResult[index] = false;
        }

        int gap = Width(2) <= width ? 2 : 1;
        var line = new System.Text.StringBuilder(_theme.Muted(label));
        for (int index = 0; index < rows.Length; index++)
        {
            string text = Text(index);
            line.Append(rows[index].Status switch
            {
                CalendarStatus.Next => _theme.Header(text),
                CalendarStatus.Done when showResult[index] && rows[index].BestPlayerPosition is null => _theme.Bad(text),
                CalendarStatus.Done => Markup.Escape(text),
                _ => _theme.Muted(text)
            });
            if (index < rows.Length - 1)
            {
                line.Append(new string(' ', gap));
            }
        }

        return TextBlocks.Visible(line.ToString()) <= width
            ? line.ToString()
            : _theme.Muted(Fit(Markup.Remove(line.ToString()), width));
    }

    private string Championship(GameSnapshot snapshot, int width)
    {
        string label = _theme.Muted(" CHAMPIONSHIP  ");
        SeasonSnapshot? season = snapshot.Season;
        string team = snapshot.Team!.Name;
        if (season is null)
        {
            SeasonReview? last = snapshot.History?.LastOrDefault()?.Review;
            return label + _theme.Muted(last is null
                ? "starts with round 1"
                : Fit($"season {last.Season}: P{last.ConstructorsPosition} · season {snapshot.SeasonNumber} starts with round 1", width - 15));
        }

        if (!TeamViewRenderer.Raced(snapshot))
        {
            return label + _theme.Muted(Fit("places count from the first race", width - 15));
        }

        ChampionshipStandingSnapshot[] drivers = season.DriverStandings.ToArray();
        string driverText = string.Join(" · ", drivers
            .Select((standing, index) => (standing, index))
            .Where(item => item.standing.TeamName == team)
            .Select(item => $"{Surname(item.standing.Name)} P{item.index + 1} ({item.standing.Points})"));
        int place = Array.FindIndex(season.ConstructorStandings.ToArray(), standing => standing.Name == team);
        string constructors = place < 0
            ? string.Empty
            : $"constructors P{place + 1} ({season.ConstructorStandings[place].Points})";
        string text = $"drivers {driverText}   {constructors}";
        if (text.Length > width - 15)
        {
            text = $"{driverText}   {constructors}";
        }

        return label + Markup.Escape(Fit(text, width - 15));
    }

    // ---- Taller windows --------------------------------------------------

    /// <summary>The fewest rows worth a box: two edges and five lines.</summary>
    private const int SmallestBox = 7;

    /// <summary>
    /// Up to <paramref name="rows"/> lines for the space a taller window has
    /// over: the next track and the car, then the two championship tables.
    /// Nothing when there is too little room for a box.
    /// </summary>
    public IReadOnlyList<string> Extras(GameSnapshot snapshot, int width, int rows)
    {
        if (snapshot.Team?.Development is null || width < 76 || rows < SmallestBox)
        {
            return Array.Empty<string>();
        }

        CalendarRow? next = snapshot.Calendar?.Rows.FirstOrDefault(row => row.Status == CalendarStatus.Next);
        Draw? track = next is null ? null : (boxWidth, height) => TextBlocks.Box(
            _theme,
            _theme.Header($"NEXT TRACK · {next.Circuit.ToUpperInvariant()}"),
            TrackMaps.Render(_theme, TrackMaps.For(next.Code), boxWidth - 4, height - 2),
            boxWidth);
        Draw car = (boxWidth, height) => TextBlocks.Box(
            _theme, _theme.Header("YOUR CAR"), Filled(CarRows(snapshot.Team, boxWidth - 4, height - 2), height - 2), boxWidth);
        Draw? Standings(string title, IReadOnlyList<ChampionshipStandingSnapshot>? table) => table is null
            ? null
            : (boxWidth, height) => TextBlocks.Box(
                _theme, _theme.Header(title), Filled(Table(snapshot, table, boxWidth - 4, height - 2), height - 2), boxWidth);
        Draw? constructors = Standings("CONSTRUCTORS", snapshot.Season?.ConstructorStandings);
        Draw? drivers = Standings("DRIVERS", snapshot.Season?.DriverStandings);

        // A wide window has the tables in a column of their own; the others have them under the track and the car.
        Draw[][] columns = (width >= 110
                ? new[] { new[] { track }, new[] { car }, new[] { constructors, drivers } }
                : new[] { new[] { track, constructors }, new[] { car, drivers } })
            .Select(column => column.OfType<Draw>().ToArray())
            .Where(column => column.Length > 0)
            .ToArray();
        // A table needs no more than its ten teams.
        const int TableRows = 13;
        int height = Math.Min(rows, 24 + (width >= 110 ? 0 : TableRows));
        int lower = height >= 2 * (SmallestBox + 2) ? Math.Min(TableRows, height / 2) : 0;
        int columnWidth = (width - 1 - columns.Length) / columns.Length;
        IReadOnlyList<string>[] drawn = columns
            .Select((column, index) =>
            {
                int own = index == columns.Length - 1 ? width - 1 - (columnWidth + 1) * index : columnWidth;
                return column.Length < 2 || lower == 0
                    ? column[0](own, height)
                    : column[0](own, height - lower).Concat(column[1](own, lower)).ToArray();
            })
            .ToArray();
        return Enumerable.Range(0, height)
            .Select(line => " " + string.Join(" ", drawn.Select(column => column[line])))
            .ToArray();
    }

    /// <summary>Draws a box of the given width and height.</summary>
    private delegate IReadOnlyList<string> Draw(int width, int height);

    private static IReadOnlyList<string> Filled(IReadOnlyList<string> body, int rows) =>
        body.Concat(Enumerable.Repeat(string.Empty, rows)).Take(rows).ToArray();

    /// <summary>The most worn parts first, then the projects being built.</summary>
    private IReadOnlyList<string> CarRows(TeamSnapshot team, int inner, int rows)
    {
        CarDevelopmentSnapshot development = team.Development!;
        List<string> projects = development.Projects
            .Select(project => Markup.Escape(Fit(
                $"{project.PartName} {project.Spec} ready in {project.RacesRemaining} race{(project.RacesRemaining == 1 ? string.Empty : "s")}",
                inner)))
            .ToList();
        if (development.Projects.Count < development.Slots)
        {
            int free = development.Slots - development.Projects.Count;
            projects.Add(_theme.Good(Fit($"{free} upgrade slot{(free == 1 ? string.Empty : "s")} free: C, then D", inner)));
        }

        projects = projects.Take(Math.Max(1, rows - 3)).ToList();
        int bar = Math.Max(4, inner - 30);
        var lines = new List<string>
        {
            _theme.Muted(TextBlocks.Pad("PART", 11) + TextBlocks.Pad("CONDITION", bar + 6) + "RACES LEFT")
        };
        lines.AddRange(development.Parts
            .OrderBy(part => part.Condition)
            .Take(rows - 1 - projects.Count)
            .Select(part =>
            {
                string text = $"{_theme.PercentBar(part.Condition, bar)} {part.Condition,3}%";
                string styled = part.Risk switch
                {
                    "HIGH" => _theme.Bad(text),
                    "med" => _theme.Warning(text),
                    _ => _theme.Good(text)
                };
                return Markup.Escape(TextBlocks.Pad(part.Name, 11)) + styled + Markup.Escape($" {part.RacesLeft,10}");
            }));
        lines.AddRange(projects);
        return lines;
    }

    /// <summary>The top of a championship table, always with the player's own rows.</summary>
    private IReadOnlyList<string> Table(
        GameSnapshot snapshot,
        IReadOnlyList<ChampionshipStandingSnapshot> standings,
        int inner,
        int rows)
    {
        bool raced = TeamViewRenderer.Raced(snapshot);
        string team = snapshot.Team!.Name;
        bool Own(ChampionshipStandingSnapshot standing) => standing.TeamName == team || standing.Name == team;
        (ChampionshipStandingSnapshot Standing, int Place)[] all = standings.Select((standing, index) => (standing, index + 1)).ToArray();
        int own = all.Skip(rows - 1).Count(item => Own(item.Standing));
        var lines = new List<string>
        {
            _theme.Muted(TextBlocks.Pad("  #", 5) + TextBlocks.Pad("NAME", inner - 11) + "POINTS")
        };
        lines.AddRange(all
            .Where((item, index) => index < rows - 1 - own || Own(item.Standing))
            .Take(rows - 1)
            .Select(item =>
            {
                string place = raced ? item.Place.ToString() : "-";
                string row = $"{place,3}  {TextBlocks.Pad(Fit(item.Standing.Name, inner - 12), inner - 11)}{item.Standing.Points,6}";
                return Own(item.Standing) ? _theme.Good(row) : Markup.Escape(row);
            }));
        return lines;
    }

    private static Circuit? NextCircuit(GameSnapshot snapshot)
    {
        SeasonSnapshot? season = snapshot.Season;
        SeasonEventSnapshot? next = season?.Calendar.Skip(season.CurrentEventIndex).FirstOrDefault(item => !item.RaceCompleted);
        return next is null ? null : SeasonCalendar.Find(next.Name);
    }

    private string Divider(int width) => _theme.Muted(new string(_theme.Ascii ? '-' : '─', width));

    private static string Surname(string name) =>
        name.Split(' ', StringSplitOptions.RemoveEmptyEntries).LastOrDefault() ?? name;

    private string Fit(string text, int width) => TextBlocks.Fit(_theme, text, width);
}

/// <summary>
/// Where each home menu item sits: the primary action on its own bar, the
/// rest in columns by group. Arrow keys move around this grid.
/// </summary>
public sealed class HomeLayout
{
    private HomeLayout(int? primary, IReadOnlyList<(string Name, IReadOnlyList<int> Items)> columns)
    {
        Primary = primary;
        Columns = columns;
    }

    public int? Primary { get; }

    public IReadOnlyList<(string Name, IReadOnlyList<int> Items)> Columns { get; }

    public int Rows => Columns.Count == 0 ? 0 : Columns.Max(column => column.Items.Count);

    /// <summary>The Team HQ columns, left to right in every phase; any other group stands before them.</summary>
    private static readonly string[] Order = { "SEASON", "TEAM", "CAR", "OFFICE" };

    public static HomeLayout From(IReadOnlyList<MenuItem> items)
    {
        int primary = -1;
        for (int index = 0; index < items.Count; index++)
        {
            if (items[index].Kind == MenuKind.Race && items[index].Locked is null)
            {
                primary = index;
                break;
            }
        }

        var columns = new List<(string Name, List<int> Items)>();
        for (int index = 0; index < items.Count; index++)
        {
            if (index == primary)
            {
                continue;
            }

            string group = items[index].Group ?? items[index].Kind switch
            {
                MenuKind.Info => "VIEW",
                MenuKind.Race => "SEASON",
                MenuKind.System => "OFFICE",
                _ => "TEAM"
            };
            int column = columns.FindIndex(item => item.Name == group);
            if (column < 0)
            {
                columns.Add((group, new List<int>()));
                column = columns.Count - 1;
            }

            columns[column].Items.Add(index);
        }

        return new HomeLayout(
            primary < 0 ? null : primary,
            columns
                .OrderBy(column => Array.IndexOf(Order, column.Name))
                .Select(column => (column.Name, (IReadOnlyList<int>)column.Items))
                .ToArray());
    }

    public int Up(int selected)
    {
        if (Find(selected) is not var (column, row))
        {
            return selected;
        }

        return row > 0 ? Columns[column].Items[row - 1] : Primary ?? selected;
    }

    public int Down(int selected)
    {
        if (selected == Primary)
        {
            return Columns.Count > 0 ? Columns[0].Items[0] : selected;
        }

        if (Find(selected) is not var (column, row))
        {
            return selected;
        }

        return row + 1 < Columns[column].Items.Count ? Columns[column].Items[row + 1] : selected;
    }

    public int Side(int selected, int step)
    {
        if (Columns.Count == 0)
        {
            return selected;
        }

        if (selected == Primary || Find(selected) is not var (column, row))
        {
            return Columns[step > 0 ? 0 : Columns.Count - 1].Items[0];
        }

        int target = column + step;
        if (target < 0 || target >= Columns.Count)
        {
            return selected;
        }

        IReadOnlyList<int> items = Columns[target].Items;
        return items[Math.Min(row, items.Count - 1)];
    }

    private (int Column, int Row)? Find(int index)
    {
        for (int column = 0; column < Columns.Count; column++)
        {
            int row = Columns[column].Items.ToList().IndexOf(index);
            if (row >= 0)
            {
                return (column, row);
            }
        }

        return null;
    }
}
