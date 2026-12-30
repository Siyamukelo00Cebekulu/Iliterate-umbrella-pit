using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Core;
using Spectre.Console;

namespace PaddockMaster.Cli.Screens;

/// <summary>The tabs of the team view, in the order LEFT/RIGHT moves through them.</summary>
public enum TeamTab
{
    Drivers,
    Car,
    Facilities,
    Finances,
    Sponsors,
    Standings,
    Calendar,
    History
}

/// <summary>
/// Builds the body lines (Spectre markup) of the team view: a tab strip, then
/// one screen per tab. Each line fits <c>width</c> visible columns.
/// </summary>
public sealed class TeamViewRenderer
{
    private readonly Theme _theme;
    private readonly CarViewRenderer _car;
    private readonly CalendarView _calendar;
    private readonly FacilitiesView _facilities;
    private readonly FinancesView _finances;
    private readonly SponsorsView _sponsors;
    private readonly StandingsView _standings;
    private readonly CareerHistoryView _history;

    public TeamViewRenderer(Theme theme)
    {
        _theme = theme;
        _car = new CarViewRenderer(theme);
        _calendar = new CalendarView(theme);
        _facilities = new FacilitiesView(theme);
        _finances = new FinancesView(theme);
        _sponsors = new SponsorsView(theme);
        _standings = new StandingsView(theme);
        _history = new CareerHistoryView(theme);
    }

    public static IReadOnlyList<TeamTab> Tabs { get; } = Enum.GetValues<TeamTab>();

    public static TeamTab Step(TeamTab tab, int step) =>
        Tabs[((int)tab + step + Tabs.Count) % Tabs.Count];

    /// <summary>
    /// How many rows UP/DOWN moves between on a tab; 0 for none. The CAR tab
    /// moves through the suggested upgrades in <paramref name="car"/>.
    /// </summary>
    public static int Count(GameSnapshot snapshot, TeamTab tab, CarProfileSnapshot? car = null) => tab switch
    {
        TeamTab.Drivers => Math.Min(2, snapshot.Team?.Drivers.Count ?? 0),
        TeamTab.Car => car?.Suggestions.Count ?? 0,
        TeamTab.Facilities => snapshot.Team?.Facilities.Count ?? 0,
        TeamTab.Calendar => CalendarView.Count(CalendarView.Seasons(snapshot)),
        _ => 0
    };

    /// <summary>Where the cursor starts on a tab: the CALENDAR opens on the next race.</summary>
    public static int Initial(GameSnapshot snapshot, TeamTab tab) =>
        tab == TeamTab.Calendar ? CalendarView.Initial(CalendarView.Seasons(snapshot)) : 0;

    public static string Hints(TeamTab tab) =>
        TabHints(tab).Replace("LEFT/RIGHT tab", $"LEFT/RIGHT or 1-{Tabs.Count} tab", StringComparison.Ordinal);

    /// <summary>The tab a number key opens, counting from 1, or null.</summary>
    public static TeamTab? ForKey(char key) => key >= '1' && key < '1' + Tabs.Count ? Tabs[key - '1'] : null;

    private static string TabHints(TeamTab tab) => tab switch
    {
        TeamTab.Drivers => "LEFT/RIGHT tab  UP/DOWN driver  ENTER contract  M market  ESC back",
        TeamTab.Car => CarViewRenderer.Hints,
        TeamTab.Facilities => "LEFT/RIGHT tab  UP/DOWN facility  ENTER upgrade  ESC back",
        TeamTab.Calendar => CalendarView.Hints,
        _ => "LEFT/RIGHT tab  ESC back"
    };

    // ---- Body ------------------------------------------------------------

    public IReadOnlyList<string> Body(
        GameSnapshot snapshot,
        TeamTab tab,
        int selected,
        int width,
        int height = 0,
        CarProfileSnapshot? car = null,
        IReadOnlyList<CircuitOutlookSnapshot>? outlook = null,
        FinanceOutlookSnapshot? money = null,
        CareerOutlookSnapshot? career = null,
        SponsorOutlookSnapshot? sponsor = null,
        StandingsOutlookSnapshot? standings = null)
    {
        var lines = new List<string> { TabStrip(tab, width) };
        TeamSnapshot? team = snapshot.Team;
        if (team is null)
        {
            lines.Add(string.Empty);
            lines.Add(Markup.Escape(" Create a team first."));
            return lines;
        }

        lines.Add(_theme.Muted(new string(_theme.Ascii ? '-' : '─', width)));

        lines.AddRange(tab switch
        {
            TeamTab.Drivers => Drivers(snapshot, selected, width, height - lines.Count),
            TeamTab.Car => car is null
                ? new[] { Markup.Escape(" No car data yet.") }
                : _car.Body(car, team.Development?.NextCircuit, selected, width, height > 0 ? height - lines.Count : 0),
            TeamTab.Facilities => _facilities.Body(team, selected, width, height - lines.Count),
            TeamTab.Finances => _finances.Body(snapshot, money, width, height - lines.Count),
            TeamTab.Sponsors => _sponsors.Body(snapshot, sponsor, width, height - lines.Count),
            TeamTab.Standings => _standings.Body(snapshot, standings, width, height - lines.Count),
            TeamTab.History => _history.Body(snapshot, width, height > 0 ? height - lines.Count : 0, career),
            _ => _calendar.Body(CalendarView.Seasons(snapshot), selected, width, height > 0 ? height - lines.Count : 0, outlook)
        });
        return lines;
    }

    /// <summary>The status line: the one thing worth knowing on this tab.</summary>
    public static string? Advice(
        GameSnapshot snapshot,
        TeamTab tab,
        int selected,
        CarProfileSnapshot? car = null,
        IReadOnlyList<CircuitOutlookSnapshot>? outlook = null,
        SponsorOutlookSnapshot? sponsor = null,
        StandingsOutlookSnapshot? standings = null)
    {
        TeamSnapshot? team = snapshot.Team;
        if (team is null)
        {
            return null;
        }

        switch (tab)
        {
            case TeamTab.Drivers:
            {
                if (team.Drivers.Count == 0)
                {
                    return "You have no drivers. Press M to sign one.";
                }

                DriverSnapshot driver = team.Drivers[Math.Clamp(selected, 0, team.Drivers.Count - 1)];
                DriverContractSnapshot? contract = Contract(team, driver);
                if (team.Drivers.Count < 2)
                {
                    return "You need two drivers to race. Press M to sign one.";
                }

                return contract is { RacesLeft: <= 3 }
                    ? contract.RacesLeft == 0
                        ? $"{driver.Name}'s contract ends with this season. ENTER to extend it."
                        : $"{driver.Name}'s contract ends in {Races(contract.RacesLeft)}. ENTER to extend it."
                    : $"{driver.Name}: pace {driver.Pace}, could reach {driver.Potential.Maximum}. ENTER for contract options.";
            }
            case TeamTab.Car:
                return car is null ? null : CarViewRenderer.Advice(car, selected);
            case TeamTab.Facilities:
                return FacilitiesView.Advice(team, selected);
            case TeamTab.Calendar:
                return outlook is null ? null : CalendarView.Advice(CalendarView.Seasons(snapshot), selected, outlook);
            case TeamTab.Finances:
                return FinancesView.Advice(snapshot);
            case TeamTab.Sponsors:
                return SponsorsView.Advice(snapshot, sponsor);
            case TeamTab.Standings:
                return StandingsView.Advice(snapshot, standings);
            case TeamTab.History:
                return CareerHistoryView.Advice(snapshot);
            default:
                return null;
        }
    }

    private string TabStrip(TeamTab current, int width)
    {
        string left = _theme.Ascii ? "<" : "◀";
        string right = _theme.Ascii ? ">" : "▶";
        // Every tab with the arrows; then every tab without them; then just the neighbours.
        int names = Tabs.Sum(tab => tab.ToString().Length) + (Tabs.Count - 1) + 2;
        string tabs = string.Join(" ", Tabs.Select(tab => tab == current
            ? _theme.Selected($" {tab.ToString().ToUpperInvariant()} ")
            : _theme.Muted(tab.ToString().ToUpperInvariant())));
        if (1 + 2 + names + 2 <= width)
        {
            return $" {_theme.Muted(left)} {tabs} {_theme.Muted(right)}";
        }

        if (1 + names <= width)
        {
            return $" {tabs}";
        }

        string previous = Step(current, -1).ToString().ToUpperInvariant();
        string next = Step(current, 1).ToString().ToUpperInvariant();
        string compact = $" {_theme.Muted($"{left} {previous}")}  {_theme.Selected($" {current.ToString().ToUpperInvariant()} ")}  {_theme.Muted($"{next} {right}")}";
        return Visible(compact) <= width ? compact : _theme.Selected($" {current.ToString().ToUpperInvariant()} ");
    }

    // ---- Drivers ---------------------------------------------------------

    private IEnumerable<string> Drivers(GameSnapshot snapshot, int selected, int width, int height)
    {
        TeamSnapshot team = snapshot.Team!;
        var lines = new List<string>();
        DriverSnapshot[] drivers = team.Drivers.Take(2).ToArray();
        if (drivers.Length == 0)
        {
            lines.Add(Markup.Escape(" No drivers signed."));
        }
        else if (drivers.Length == 1 || width < 60)
        {
            int cardWidth = Math.Min(width - 1, 40);
            for (int index = 0; index < drivers.Length; index++)
            {
                lines.AddRange(DriverCard(snapshot, drivers[index], index, index == selected, cardWidth)
                    .Select(line => " " + line));
            }
        }
        else
        {
            int cardWidth = (width - 2) / 2;
            lines.AddRange(Side(
                DriverCard(snapshot, drivers[0], 0, selected == 0, cardWidth),
                DriverCard(snapshot, drivers[1], 1, selected == 1, cardWidth),
                cardWidth));
        }

        lines.Add(string.Empty);
        if (drivers.Length == 2 && HeadToHead(snapshot, drivers[0], drivers[1]) is string duel)
        {
            lines.Add($" {_theme.Muted(Pad("HEAD TO HEAD", 14))}{Markup.Escape(Fit(duel, width - 15))}");
            lines.Add(string.Empty);
        }

        DriverMarketSnapshot[] market = snapshot.DriverMarket?.ToArray() ?? Array.Empty<DriverMarketSnapshot>();
        DriverMarketSnapshot? best = market.OrderByDescending(driver => driver.Pace).FirstOrDefault();
        string marketText = best is null
            ? "no free agents"
            : $"{market.Length} free agent{(market.Length == 1 ? string.Empty : "s")} · best {best.Name}, " +
              $"pace {best.Pace}, {CarPartsRenderer.Money(best.SuggestedSalaryPerRace)}/race";
        lines.Add($" {_theme.Muted(Pad("MARKET", 14))}{Markup.Escape(Fit(marketText, width - 15))}");
        DriverContractSnapshot? ending = team.DriverContracts?
            .Where(contract => contract.RacesLeft <= 3)
            .OrderBy(contract => contract.RacesLeft)
            .FirstOrDefault();
        if (ending is not null)
        {
            string text = ending.RacesLeft == 0
                ? $"{ending.DriverName}'s deal ends with this season: extend or replace."
                : $"{ending.DriverName} has {Races(ending.RacesLeft)} left: extend or replace.";
            lines.Add($" {_theme.Muted(Pad("CONTRACTS", 14))}{_theme.Warning(Fit(text, width - 15))}");
        }

        // A taller window shows the season race by race, then the quickest free drivers.
        const int SmallestList = 7;
        if (drivers.Length > 0 && snapshot.Calendar is CalendarSnapshot calendar && height - lines.Count >= drivers.Length + 4)
        {
            lines.Add(string.Empty);
            lines.AddRange(Box(_theme.Header("SEASON RACE BY RACE"), SeasonGrid(snapshot, calendar, drivers, width - 5), width - 1)
                .Select(line => " " + line));
        }

        int spare = height - lines.Count - 1;
        if (market.Length > 0 && spare >= SmallestList)
        {
            var body = new List<string>
            {
                _theme.Muted(Pad("NAME", 22) + Pad("PACE", 7) + Pad("VS YOURS", 10) + Pad("POTENTIAL", 12) + "WANTS / RACE")
            };
            int slowest = drivers.Length == 0 ? 0 : drivers.Min(driver => driver.Pace);
            body.AddRange(DriverMarketRenderer.Drivers(snapshot).Take(spare - 3).Select(driver =>
            {
                string versus = Pad(drivers.Length == 0 ? "-" : (driver.Pace - slowest).ToString("+0;-0;="), 10);
                return Markup.Escape(Pad(Fit(driver.Name, 21), 22)) + _theme.Header(Pad(driver.Pace.ToString(), 7)) +
                    (driver.Pace > slowest ? _theme.Good(versus) : _theme.Muted(versus)) +
                    Markup.Escape(Pad($"{driver.Potential.Minimum}-{driver.Potential.Maximum}", 12) +
                        (driver.CanTalk ? CarPartsRenderer.Money(DriverMarketRenderer.Asking(driver)) : TalksText.NoTalks));
            }));
            lines.Add(string.Empty);
            lines.AddRange(Box(_theme.Header("QUICKEST FREE DRIVERS") + _theme.Muted("  M: market"), body, width - 1).Select(line => " " + line));
        }

        return lines;
    }

    /// <summary>One row a driver, one column a round: the finish, or a dot where the race is still to come.</summary>
    private IReadOnlyList<string> SeasonGrid(GameSnapshot snapshot, CalendarSnapshot calendar, IReadOnlyList<DriverSnapshot> drivers, int inner)
    {
        int column = Math.Clamp((inner - 12) / Math.Max(1, calendar.Rows.Count), 4, 8);
        string dot = _theme.Ascii ? "." : "·";
        var rows = new List<string>
        {
            _theme.Muted(Pad(string.Empty, 12)) + string.Concat(calendar.Rows.Select(row =>
                row.Status == CalendarStatus.Next ? _theme.Header(Pad(row.Code, column)) : _theme.Muted(Pad(row.Code, column))))
        };
        foreach (DriverSnapshot driver in drivers)
        {
            rows.Add(Markup.Escape(Pad(Fit(Surname(driver.Name), 11), 12)) + string.Concat(calendar.Rows.Select((_, index) =>
            {
                RaceResult? result = snapshot.Season?.Calendar.ElementAtOrDefault(index)?.Results?
                    .FirstOrDefault(item => item.DriverName == driver.Name);
                string text = Pad(result is null ? dot : Finish(result), column);
                return result is null ? _theme.Muted(text)
                    : Retired(result) ? _theme.Bad(text)
                    : SeasonEngine.GetPoints(result.Position) > 0 ? _theme.Good(text)
                    : Markup.Escape(text);
            })));
        }

        return rows;
    }

    /// <summary>
    /// A driver's card: the face on the left, eight short rows of numbers
    /// beside it (pace, potential, form, trend, points, contract, salary, release).
    /// </summary>
    private IReadOnlyList<string> DriverCard(GameSnapshot snapshot, DriverSnapshot driver, int index, bool selected, int width)
    {
        int inner = width - 4;
        TeamSnapshot team = snapshot.Team!;
        (IReadOnlyList<string> face, int faceWidth) = Faces.Block(_theme, driver.Name, outfit: Outfit.RaceSuit);
        int infoWidth = Math.Max(8, inner - faceWidth - 1);
        // With room for them, the labels are whole words.
        bool roomy = infoWidth >= 26;
        int labelWidth = roomy ? 13 : 6;
        string Label(string text, string? full = null) => _theme.Muted(Pad(roomy ? full ?? text : text, labelWidth));
        string Value(string text) => Markup.Escape(Fit(text, infoWidth - labelWidth));

        ChampionshipStandingSnapshot[] standings = snapshot.Season?.DriverStandings.ToArray() ??
            Array.Empty<ChampionshipStandingSnapshot>();
        int place = Array.FindIndex(standings, standing => standing.Name == driver.Name);
        DriverContractSnapshot? contract = Contract(team, driver);
        string range = $"{driver.Potential.Minimum}-{driver.Potential.Maximum}";
        string races = contract is null ? "no contract" : Deal(contract);
        var info = new List<string>
        {
            Label("PACE") + _theme.Header($"{driver.Pace,2}") + " " +
                _theme.Header(_theme.PercentBar(driver.Pace, Math.Max(1, infoWidth - labelWidth - 3))),
            Label("POT", "POTENTIAL") + _theme.Header(range) +
                (driver.Potential.Maximum - driver.Pace >= 5 ? _theme.Good(" grow") : _theme.Muted(" peak")),
            Label("FORM") + FormFinishes(snapshot, driver.Name, infoWidth - labelWidth),
            Label("TREND") + FormTrend(snapshot, driver.Name),
            Label("PTS", "POINTS") + Value(place < 0 ? "no season" : !Raced(snapshot) ? "0" : $"{standings[place].Points} · P{place + 1}"),
            Label("DEAL", "CONTRACT") + (contract is not null && contract.RacesLeft <= 3 ? _theme.Bad(Fit(races, infoWidth - labelWidth)) : Value(races)),
            Label("PAY", "SALARY") + Value(contract is null ? "-" : $"{CarPartsRenderer.Money(contract.SalaryPerRace)}/race"),
            Label("FEE", "RELEASE FEE") + Value(contract is null ? "-" : CarPartsRenderer.Money(contract.ReleaseFee))
        };

        var body = new List<string>();
        for (int row = 0; row < face.Count; row++)
        {
            body.Add(face[row] + " " + (row < info.Count ? info[row] : string.Empty));
        }

        string title = Fit($"#{index + 1} {driver.Name.ToUpperInvariant()}", inner - 2);
        return Box(selected ? _theme.Selected($" {title} ") : _theme.Header(title), body, width);
    }

    /// <summary>
    /// Up to the last three finishes that fit in <paramref name="width"/>,
    /// coloured: points in green, retirements in red.
    /// </summary>
    private string FormFinishes(GameSnapshot snapshot, string driverName, int width)
    {
        RaceResult[] results = DriverResults(snapshot, driverName);
        if (results.Length == 0)
        {
            return _theme.Muted("no races");
        }

        var shown = new List<RaceResult>();
        int used = 0;
        foreach (RaceResult result in results.Reverse().Take(3))
        {
            int length = Finish(result).Length + (shown.Count == 0 ? 0 : 1);
            if (used + length > width)
            {
                break;
            }

            shown.Insert(0, result);
            used += length;
        }

        return string.Join(" ", shown.Select(result =>
        {
            string text = Finish(result);
            return Retired(result) ? _theme.Bad(text)
                : SeasonEngine.GetPoints(result.Position) > 0 ? _theme.Good(text)
                : Markup.Escape(text);
        }));
    }

    /// <summary>Is the latest result better or worse than the ones before it.</summary>
    private string FormTrend(GameSnapshot snapshot, string driverName)
    {
        RaceResult[] results = DriverResults(snapshot, driverName);
        if (results.Length < 2)
        {
            return _theme.Muted("-");
        }

        double latest = Rank(results[^1]);
        double before = results[..^1].TakeLast(3).Average(Rank);
        return latest < before - 0.5 ? _theme.Good(_theme.Ascii ? "^ rising" : "▲ rising")
            : latest > before + 0.5 ? _theme.Bad(_theme.Ascii ? "v slipping" : "▼ slipping")
            : _theme.Muted("steady");
    }

    private static string? HeadToHead(GameSnapshot snapshot, DriverSnapshot first, DriverSnapshot second)
    {
        int firstAhead = 0;
        int secondAhead = 0;
        foreach (SeasonEventSnapshot seasonEvent in snapshot.Season?.Calendar ?? Array.Empty<SeasonEventSnapshot>())
        {
            RaceResult? a = seasonEvent.Results?.FirstOrDefault(result => result.DriverName == first.Name);
            RaceResult? b = seasonEvent.Results?.FirstOrDefault(result => result.DriverName == second.Name);
            if (a is null || b is null)
            {
                continue;
            }

            if (a.Position < b.Position)
            {
                firstAhead++;
            }
            else
            {
                secondAhead++;
            }
        }

        if (firstAhead + secondAhead == 0)
        {
            return null;
        }

        int Points(DriverSnapshot driver) => snapshot.Season?.DriverStandings
            .FirstOrDefault(standing => standing.Name == driver.Name)?.Points ?? 0;
        string leader = firstAhead == secondAhead
            ? "level"
            : Surname(firstAhead > secondAhead ? first.Name : second.Name);
        return $"races {Math.Max(firstAhead, secondAhead)}-{Math.Min(firstAhead, secondAhead)} {leader} · " +
            $"points {Points(first)}-{Points(second)}";
    }

    // ---- Finances --------------------------------------------------------

    /// <summary>What a race adds to the balance on average this season; the total before the first race.</summary>
    internal static (int PerRace, int Races) NetPerRace(GameSnapshot snapshot) =>
        snapshot.Team?.Finances?.Season is FinanceSeasonSnapshot season ? (season.Net, season.RacesRun) : (0, 0);

    /// <summary>True once a race of this season has been run: places and targets mean nothing before that.</summary>
    internal static bool Raced(GameSnapshot snapshot) =>
        snapshot.Season?.Calendar.Any(seasonEvent => seasonEvent.RaceCompleted) == true;

    /// <summary>How long the money lasts at the season's rate, in words.</summary>
    internal static string Lasts(GameSnapshot snapshot)
    {
        (int perRace, int races) = NetPerRace(snapshot);
        return races == 0 ? "--"
            : perRace >= 0 ? "and grows"
            : Races(RacesCovered(snapshot));
    }

    /// <summary>How many more races the balance pays for at the season's rate.</summary>
    internal static int RacesCovered(GameSnapshot snapshot) => snapshot.Team?.Finances?.Season?.RacesCovered ?? int.MaxValue;

    // ---- Places ----------------------------------------------------------

    internal static int ConstructorsPlace(GameSnapshot snapshot)
    {
        ChampionshipStandingSnapshot[] table = snapshot.Season is { } season && Raced(snapshot)
            ? season.ConstructorStandings.ToArray()
            : Array.Empty<ChampionshipStandingSnapshot>();
        int index = Array.FindIndex(table, standing => standing.Name == snapshot.Team?.Name || standing.TeamName == snapshot.Team?.Name);
        return index + 1;
    }

    internal static int BestDriverPlace(GameSnapshot snapshot)
    {
        ChampionshipStandingSnapshot[] table = snapshot.Season is { } season && Raced(snapshot)
            ? season.DriverStandings.ToArray()
            : Array.Empty<ChampionshipStandingSnapshot>();
        int index = Array.FindIndex(table, standing => standing.TeamName == snapshot.Team?.Name);
        return index + 1;
    }

    // ---- Helpers ---------------------------------------------------------

    private static RaceResult[] DriverResults(GameSnapshot snapshot, string driverName) =>
        (snapshot.Season?.Calendar ?? Array.Empty<SeasonEventSnapshot>())
            .Where(seasonEvent => seasonEvent.Results is not null)
            .SelectMany(seasonEvent => seasonEvent.Results!.Where(result => result.DriverName == driverName))
            .ToArray();

    private static bool Retired(RaceResult result) =>
        result.Status.Equals("Retired", StringComparison.OrdinalIgnoreCase);

    private static string Finish(RaceResult result) => Retired(result) ? "DNF" : $"P{result.Position}";

    /// <summary>A finish as a number for comparing form; a retirement counts as last.</summary>
    private static double Rank(RaceResult result) => Retired(result) ? 30 : result.Position;

    private static DriverContractSnapshot? Contract(TeamSnapshot team, DriverSnapshot driver) =>
        team.DriverContracts?.FirstOrDefault(contract =>
            (driver.Id != Guid.Empty && contract.DriverId == driver.Id) || contract.DriverName == driver.Name);

    private static string Races(int count) => count == 1 ? "1 race" : $"{count} races";

    /// <summary>How long a deal runs, counting this season: "1 season" ends with it.</summary>
    public static string Deal(DriverContractSnapshot contract) =>
        contract.SeasonsRemaining <= 1 ? "1 season" : $"{contract.SeasonsRemaining} seasons";

    internal static string Surname(string name) => name.Split(' ', StringSplitOptions.RemoveEmptyEntries).LastOrDefault() ?? name;

    internal static string LowerFirst(string text) =>
        text.Length == 0 ? text : char.ToLowerInvariant(text[0]) + text[1..];

    private IReadOnlyList<string> Box(string title, IReadOnlyList<string> body, int width) =>
        TextBlocks.Box(_theme, title, body, width);

    private static IEnumerable<string> Side(IReadOnlyList<string> left, IReadOnlyList<string> right, int leftWidth) =>
        TextBlocks.Side(left, right, leftWidth);

    private static int Visible(string markup) => TextBlocks.Visible(markup);

    private static string PadMarkup(string markup, int width) => TextBlocks.PadMarkup(markup, width);

    private static string Pad(string text, int width) =>
        text.Length >= width ? text[..width] : text.PadRight(width);

    private string Fit(string text, int width)
    {
        if (width <= 0)
        {
            return string.Empty;
        }

        return text.Length <= width ? text : text[..Math.Max(0, width - 1)] + (_theme.Ascii ? "." : "…");
    }
}
