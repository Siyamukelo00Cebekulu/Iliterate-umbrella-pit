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
    /// <summary>Rows of each standings table, before your own drivers are added.</summary>
    private const int StandingsRows = 10;

    private readonly Theme _theme;
    private readonly CarViewRenderer _car;
    private readonly CalendarView _calendar;
    private readonly CareerHistoryView _history;

    public TeamViewRenderer(Theme theme)
    {
        _theme = theme;
        _car = new CarViewRenderer(theme);
        _calendar = new CalendarView(theme);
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
        CarProfileSnapshot? car = null)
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
            TeamTab.Facilities => Facilities(team, selected, width),
            TeamTab.Finances => Finances(snapshot, width, height - lines.Count),
            TeamTab.Sponsors => Sponsors(snapshot, width, height - lines.Count),
            TeamTab.Standings => Standings(snapshot, width, height - 2),
            TeamTab.History => _history.Body(snapshot, width, height > 0 ? height - lines.Count : 0),
            _ => _calendar.Body(CalendarView.Seasons(snapshot), selected, width, height > 0 ? height - lines.Count : 0)
        });
        return lines;
    }

    /// <summary>The status line: the one thing worth knowing on this tab.</summary>
    public static string? Advice(GameSnapshot snapshot, TeamTab tab, int selected, CarProfileSnapshot? car = null)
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
            {
                if (team.Facilities.Count == 0)
                {
                    return null;
                }

                FacilitySnapshot facility = team.Facilities[Math.Clamp(selected, 0, team.Facilities.Count - 1)];
                if (facility.Level >= 5)
                {
                    return $"{facility.Name} is at the top level.";
                }

                string gain = NextLevelGain(facility.Name, facility.Level + 1);
                return team.Budget < facility.NextUpgradeCost
                    ? $"{facility.Name} level {facility.Level + 1} ({gain}) costs {CarPartsRenderer.Money(facility.NextUpgradeCost)}: more than you have."
                    : $"{facility.Name} level {facility.Level + 1}: {gain}. ENTER to upgrade for {CarPartsRenderer.Money(facility.NextUpgradeCost)}.";
            }
            case TeamTab.Finances:
            {
                (int perRace, int races) = NetPerRace(snapshot);
                if (races == 0)
                {
                    return "Averages per race start after the first race.";
                }

                return perRace >= 0
                    ? $"You earn {CarPartsRenderer.Money(perRace)} a race more than you spend."
                    : $"Costs beat income by {CarPartsRenderer.Money(-perRace)} a race: money for about {Runway(team.Budget, perRace)} more races.";
            }
            case TeamTab.Sponsors:
            {
                SponsorSnapshot? open = team.Sponsors?.FirstOrDefault(sponsor => !sponsor.Paid);
                if (snapshot.Season is not null && !Raced(snapshot))
                {
                    return "Nothing is won or lost yet: the targets count from the first race.";
                }

                return open is null
                    ? "Every sponsor has paid."
                    : $"{open.Name} pays {CarPartsRenderer.Money(open.PaymentAmount)} once you {LowerFirst(open.ObjectiveDescription)}.";
            }
            case TeamTab.Standings:
                return StandingsAdvice(snapshot);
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

    // ---- Facilities ------------------------------------------------------

    private IEnumerable<string> Facilities(TeamSnapshot team, int selected, int width)
    {
        const int nameWidth = 12;
        const int levelWidth = 9;
        const int nextWidth = 15;
        const int costWidth = 7;
        int nowWidth = Math.Max(10, width - 1 - nameWidth - levelWidth - nextWidth - costWidth);
        string Row(string name, string level, string now, string next, string cost) =>
            Pad(name, nameWidth) + Pad(level, levelWidth) + Pad(Fit(now, nowWidth - 1), nowWidth) +
            Pad(next, nextWidth) + cost.PadLeft(costWidth);

        var lines = new List<string>
        {
            " " + _theme.Muted(Row("FACILITY", "LEVEL", "DOES NOW", "NEXT LEVEL", "COST"))
        };
        for (int index = 0; index < team.Facilities.Count; index++)
        {
            FacilitySnapshot facility = team.Facilities[index];
            bool top = facility.Level >= 5;
            string row = Row(
                facility.Name,
                $"{LevelBar(facility.Level)} {facility.Level}",
                Effects(facility.Name, facility.Level),
                top ? "top level" : NextLevelGain(facility.Name, facility.Level + 1),
                top ? string.Empty : CarPartsRenderer.Money(facility.NextUpgradeCost));
            lines.Add(" " + (index == selected ? _theme.Selected(row) : Markup.Escape(row)));
        }

        lines.Add(string.Empty);
        if (team.Facilities.Count == 0)
        {
            return lines;
        }

        FacilitySnapshot chosen = team.Facilities[Math.Clamp(selected, 0, team.Facilities.Count - 1)];
        int boxWidth = width - 1;
        int inner = boxWidth - 4;
        string helps = string.Join(", ", CarDevelopment.AllParts
            .Where(part => CarDevelopment.Facility(part) == chosen.Name)
            .Select(part => CarDevelopment.PartName(part).ToLowerInvariant()));
        string title = _theme.Header(chosen.Name.ToUpperInvariant()) +
            (helps.Length == 0 ? string.Empty : "  " + _theme.Muted(Fit(helps, inner - 4 - chosen.Name.Length)));
        var body = new List<string>();
        for (int level = 1; level <= 5; level++)
        {
            string text = level == 1 ? $"base {chosen.Name.ToLowerInvariant()}" : LevelDetail(chosen.Name, level);
            string state = level < chosen.Level ? _theme.Good(_theme.Ascii ? "done" : "✓")
                : level == chosen.Level ? _theme.Good(_theme.Ascii ? "now" : "✓ now")
                : level == chosen.Level + 1 ? _theme.Header("next " + CarPartsRenderer.Money(GameSession.FacilityUpgradeCost(level - 1)))
                : _theme.Muted(CarPartsRenderer.Money(GameSession.FacilityUpgradeCost(level - 1)));
            int textWidth = inner - 12;
            string line = $"L{level}  {Fit(text, textWidth - 4)}";
            string styled = level <= chosen.Level ? Markup.Escape(line) : level == chosen.Level + 1 ? Markup.Escape(line) : _theme.Muted(line);
            body.Add(PadMarkup(styled, textWidth) + state);
        }

        lines.AddRange(Box(title, body, boxWidth).Select(line => " " + line));
        lines.Add(string.Empty);
        lines.Add(_theme.Muted(Fit(" Upgrades work at once and last the whole career. The wind tunnel helps", width)));
        lines.Add(_theme.Muted(Fit(" the wings and floor; the factory helps every other part.", width)));
        return lines;
    }

    private string LevelBar(int level)
    {
        char on = _theme.Ascii ? '#' : '■';
        char off = _theme.Ascii ? '-' : '□';
        int filled = Math.Clamp(level, 0, 5);
        return new string(on, filled) + new string(off, 5 - filled);
    }

    private static bool IsAero(string facility) => facility == "Wind Tunnel";

    /// <summary>What a facility gives at a level, in a few words.</summary>
    private static string Effects(string facility, int level)
    {
        int bonus = (level - 1) * 2;
        int success = (level - 1) * 4;
        return IsAero(facility)
            ? $"aero +{bonus}, aero dev success +{success}%"
            : $"reliability +{bonus}, dev success +{success}%";
    }

    /// <summary>The headline gain of reaching a level.</summary>
    private static string NextLevelGain(string facility, int level)
    {
        if (level == 4)
        {
            return "faster builds";
        }

        if (!IsAero(facility) && level == 3)
        {
            return "3rd dev slot";
        }

        return IsAero(facility) ? $"aero +{(level - 1) * 2}" : $"reliability +{(level - 1) * 2}";
    }

    private static string LevelDetail(string facility, int level)
    {
        string text = IsAero(facility)
            ? $"aero +{(level - 1) * 2}, dev success +{(level - 1) * 4}%"
            : $"reliability +{(level - 1) * 2}, dev success +{(level - 1) * 4}%";
        if (!IsAero(facility) && level == 3)
        {
            text += ", 3rd dev slot";
        }

        if (level == 4)
        {
            text += ", builds 1 race faster";
        }

        return text;
    }

    // ---- Finances --------------------------------------------------------

    private IEnumerable<string> Finances(GameSnapshot snapshot, int width, int height)
    {
        TeamSnapshot team = snapshot.Team!;
        FinanceSnapshot? finances = team.Finances;
        (int perRace, int races) = NetPerRace(snapshot);
        string netText = races == 0 ? "--" : (perRace < 0 ? "- " : "+ ") + CarPartsRenderer.Money(Math.Abs(perRace));
        string lasts = Lasts(snapshot);
        var lines = new List<string>
        {
            $" {_theme.Muted("BALANCE")} {_theme.Header(CarPartsRenderer.Money(team.Budget))}  " +
            $"{_theme.Muted("RACES RUN")} {races}  " +
            $"{_theme.Muted("NET/RACE")} {(perRace >= 0 || races == 0 ? _theme.Good(netText) : _theme.Bad(netText))}  " +
            $"{_theme.Muted("MONEY LASTS")} {(HomeRenderer.MoneyTrouble(snapshot) is null ? _theme.Header(lasts) : _theme.Bad(lasts))}",
            string.Empty
        };
        if (finances?.Bankrupt == true)
        {
            lines.Add(" " + _theme.Bad("BANKRUPT: the balance is below zero."));
            lines.Add(string.Empty);
        }

        int leftWidth = Math.Min(31, (width - 2) / 2);
        int rightWidth = width - 2 - leftWidth;
        FinanceCategorySnapshot[] categories = Running(snapshot);
        int divisor = Math.Max(1, races);
        int amountWidth = 11;
        string Entry(string label, int amount, bool income) =>
            Markup.Escape(Pad(Fit(label, leftWidth - 5 - amountWidth), leftWidth - 4 - amountWidth)) +
            (income ? _theme.Good(Signed(amount).PadLeft(amountWidth)) : Markup.Escape(Signed(-amount).PadLeft(amountWidth)));
        var left = new List<string> { _theme.Muted("INCOME") };
        left.AddRange(categories.Where(category => category.Income > 0)
            .OrderByDescending(category => category.Income)
            .Select(category => Entry(category.Category, category.Income / divisor, true)));
        left.Add(_theme.Muted("COSTS"));
        left.AddRange(categories.Where(category => category.Expense > 0)
            .OrderByDescending(category => category.Expense)
            .Take(6)
            .Select(category => Entry(category.Category, category.Expense / divisor, false)));
        int net = categories.Sum(category => category.Income - category.Expense) / divisor;
        left.Add(_theme.Muted(Pad("NET", leftWidth - 4 - amountWidth)) +
            (net >= 0 ? _theme.Good(Signed(net).PadLeft(amountWidth)) : _theme.Bad(Signed(net).PadLeft(amountWidth))));

        var right = new List<string>();
        foreach (FinancialTransactionSnapshot transaction in (finances?.Transactions ?? Array.Empty<FinancialTransactionSnapshot>())
            .Take(Math.Max(left.Count, height - lines.Count - 2)))
        {
            bool income = transaction.Kind == nameof(TransactionKind.Income);
            int amount = income ? transaction.Amount : -transaction.Amount;
            string text = Signed(amount).PadLeft(amountWidth);
            string description = System.Text.RegularExpressions.Regex.Replace(
                transaction.Description.Replace("Race weekend ", "R", StringComparison.Ordinal), @" \([^)]*\)$", string.Empty);
            right.Add(Markup.Escape(Pad(Fit(description, rightWidth - 5 - amountWidth), rightWidth - 4 - amountWidth)) +
                (income ? _theme.Good(text) : Markup.Escape(text)));
        }

        if (right.Count == 0)
        {
            right.Add(_theme.Muted("nothing yet"));
        }

        string leftTitle = _theme.Header(races == 0 ? "SO FAR" : "PER RACE") + " " + _theme.Muted(races == 0 ? "totals" : "average");
        lines.AddRange(Side(Box(leftTitle, left, leftWidth), Box(_theme.Header("RECENT"), right, rightWidth), leftWidth));
        return lines;
    }

    /// <summary>The money the team earns and spends, leaving out the budget it started with.</summary>
    private static FinanceCategorySnapshot[] Running(GameSnapshot snapshot) =>
        (snapshot.Team?.Finances?.Categories ?? Array.Empty<FinanceCategorySnapshot>())
            .Where(category => category.Category != "Starting budget")
            .ToArray();

    internal static (int PerRace, int Races) NetPerRace(GameSnapshot snapshot)
    {
        int races = snapshot.Season?.Calendar.Count(seasonEvent => seasonEvent.RaceCompleted) ?? 0;
        int net = Running(snapshot).Sum(category => category.Income - category.Expense);
        return (races == 0 ? net : net / races, races);
    }

    /// <summary>True once a race of this season has been run: places and targets mean nothing before that.</summary>
    internal static bool Raced(GameSnapshot snapshot) =>
        snapshot.Season?.Calendar.Any(seasonEvent => seasonEvent.RaceCompleted) == true;

    /// <summary>How long the money lasts at the season's rate, in words.</summary>
    internal static string Lasts(GameSnapshot snapshot)
    {
        (int perRace, int races) = NetPerRace(snapshot);
        return races == 0 ? "--"
            : perRace >= 0 ? "and grows"
            : Races(Runway(snapshot.Team!.Budget, perRace));
    }

    internal static int Runway(int balance, int perRace) =>
        perRace >= 0 ? int.MaxValue : Math.Max(0, balance / -perRace);

    private static string Signed(int amount) =>
        (amount < 0 ? "- " : "+ ") + Math.Abs(amount).ToString("#,0", System.Globalization.CultureInfo.InvariantCulture).Replace(',', ' ');

    // ---- Sponsors and objectives ----------------------------------------

    private IEnumerable<string> Sponsors(GameSnapshot snapshot, int width, int height)
    {
        TeamSnapshot team = snapshot.Team!;
        int constructors = ConstructorsPlace(snapshot);
        var lines = new List<string> { " " + _theme.Header("SPONSORS") };
        const int nameWidth = 20;
        const int paysWidth = 12;
        const int statusWidth = 16;
        int needsWidth = Math.Max(10, width - 1 - nameWidth - paysWidth - statusWidth);
        lines.Add(" " + _theme.Muted(Pad("NAME", nameWidth) + Pad("PAYS", paysWidth) + Pad("NEEDS", needsWidth) + "STATUS"));
        foreach (SponsorSnapshot sponsor in team.Sponsors ?? Array.Empty<SponsorSnapshot>())
        {
            string status = sponsor.Paid ? _theme.Good(_theme.Ascii ? "paid" : "✓ paid")
                : !Raced(snapshot) ? Markup.Escape($"target: top {sponsor.MinimumPosition}")
                : sponsor.ObjectiveMet ? _theme.Good(_theme.Ascii ? "met, will pay" : "✓ met, will pay")
                : _theme.Bad(_theme.Ascii ? "not met" : "✗ not met");
            lines.Add(" " + Markup.Escape(
                Pad(Fit(sponsor.Name, nameWidth - 1), nameWidth) +
                Pad(CarPartsRenderer.Money(sponsor.PaymentAmount), paysWidth) +
                Pad(Fit(sponsor.ObjectiveDescription, needsWidth - 1), needsWidth)) + status);
        }

        if (team.Sponsors is not { Count: > 0 })
        {
            lines.Add(" " + _theme.Muted("No sponsors signed."));
        }

        lines.Add(string.Empty);
        lines.Add(" " + _theme.Header("SEASON TARGETS"));
        SeasonSnapshot? season = snapshot.Season;
        if (season is null)
        {
            lines.Add(" " + _theme.Muted("Targets are set when the season starts."));
            return lines;
        }

        int bestDriver = BestDriverPlace(snapshot);
        lines.Add(Target("Constructors", season.ConstructorsTargetPosition, constructors, width));
        lines.Add(Target("Best driver", season.Objective.MaximumFinalPosition, bestDriver, width));
        lines.Add(string.Empty);
        string outcome = season.Outcome switch
        {
            SeasonOutcome.Won => "Season won. " + (season.OutcomeExplanation ?? string.Empty),
            SeasonOutcome.Lost => "Season lost. " + (season.OutcomeExplanation ?? string.Empty),
            _ => "Meet both targets by the final round to win the season."
        };
        lines.Add(" " + _theme.Muted(Fit(outcome.Trim(), width - 1)));
        lines.AddRange(TargetTable(snapshot, season, width, height - lines.Count - 1));
        return lines;
    }

    /// <summary>
    /// For a taller window: the constructors' table with a line under the
    /// place the board asks for, so the gap to the target can be seen.
    /// </summary>
    private IEnumerable<string> TargetTable(GameSnapshot snapshot, SeasonSnapshot season, int width, int rows)
    {
        ChampionshipStandingSnapshot[] table = season.ConstructorStandings.ToArray();
        int target = season.ConstructorsTargetPosition;
        // The box, its heading and the target line take four rows.
        if (rows < table.Length + 4)
        {
            yield break;
        }

        bool raced = Raced(snapshot);
        int inner = width - 5;
        var body = new List<string> { _theme.Muted($"{"#",3}  {Pad("CONSTRUCTOR", 26)}{"POINTS",6}") };
        for (int index = 0; index < table.Length; index++)
        {
            string row = $"{(raced ? (index + 1).ToString() : "-"),3}  {Pad(Fit(table[index].Name, 25), 26)}{table[index].Points,6}";
            body.Add(table[index].Name == snapshot.Team?.Name ? _theme.Good(row) : Markup.Escape(row));
            if (index + 1 == target)
            {
                string label = $" target P{target} ";
                char dash = _theme.Ascii ? '-' : '─';
                body.Add(_theme.Muted(new string(dash, 3)) + _theme.Header(label) + _theme.Muted(new string(dash, Math.Max(0, Math.Min(37, inner) - 3 - label.Length))));
            }
        }

        yield return string.Empty;
        foreach (string line in Box(_theme.Header("WHO STANDS BETWEEN YOU AND THE TARGET"), body, width - 1))
        {
            yield return " " + line;
        }
    }

    private string Target(string name, int target, int now, int width)
    {
        string nowText = now <= 0 ? "--" : $"P{now}";
        bool onTrack = now > 0 && now <= target;
        string state = now <= 0 ? _theme.Muted("no races yet")
            : onTrack ? _theme.Good("on track")
            : _theme.Bad($"{now - target} place{(now - target == 1 ? string.Empty : "s")} short");
        return " " + Markup.Escape(Pad(name, 15)) + _theme.Muted("target ") + _theme.Header(Pad($"P{target}", 5)) +
            _theme.Muted("now ") + (onTrack ? _theme.Good(Pad(nowText, 6)) : Markup.Escape(Pad(nowText, 6))) + state;
    }

    private static int ConstructorsPlace(GameSnapshot snapshot)
    {
        ChampionshipStandingSnapshot[] table = snapshot.Season is { } season && Raced(snapshot)
            ? season.ConstructorStandings.ToArray()
            : Array.Empty<ChampionshipStandingSnapshot>();
        int index = Array.FindIndex(table, standing => standing.Name == snapshot.Team?.Name || standing.TeamName == snapshot.Team?.Name);
        return index + 1;
    }

    private static int BestDriverPlace(GameSnapshot snapshot)
    {
        ChampionshipStandingSnapshot[] table = snapshot.Season is { } season && Raced(snapshot)
            ? season.DriverStandings.ToArray()
            : Array.Empty<ChampionshipStandingSnapshot>();
        int index = Array.FindIndex(table, standing => standing.TeamName == snapshot.Team?.Name);
        return index + 1;
    }

    // ---- Standings -------------------------------------------------------

    private IEnumerable<string> Standings(GameSnapshot snapshot, int width, int height = 0)
    {
        SeasonSnapshot? season = snapshot.Season;
        if (season is null)
        {
            return new[] { " " + _theme.Muted("The standings start with the season.") };
        }

        string team = snapshot.Team!.Name;
        bool raced = Raced(snapshot);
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
            string row = $"{Place(index),3} {Pad(Fit(standing.Name, driverWidth), driverWidth)} " +
                $"{Pad(Fit(standing.TeamName, teamWidth), teamWidth)} {standing.Points,3} {gap,4}";
            return standing.TeamName == team ? _theme.Good(row) : Markup.Escape(row);
        }

        // Fill the rows the screen has (one is the header); when the field is
        // longer, keep room for "…" and your own drivers below the cut.
        int room = height > 1 ? Math.Max(StandingsRows, height - 1) : StandingsRows;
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
        for (int index = 0; index < Math.Min(Math.Max(StandingsRows + 2, room), constructors.Length); index++)
        {
            ChampionshipStandingSnapshot standing = constructors[index];
            string gap = index == 0 || !raced ? "-" : $"-{leaderConstructors - standing.Points}";
            string row = $"{Place(index),3} {Pad(Fit(standing.Name, constructorWidth), constructorWidth)} {standing.Points,4} {gap,5}";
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

    private static string? StandingsAdvice(GameSnapshot snapshot)
    {
        ChampionshipStandingSnapshot[] drivers = snapshot.Season?.DriverStandings.ToArray() ??
            Array.Empty<ChampionshipStandingSnapshot>();
        int best = Array.FindIndex(drivers, standing => standing.TeamName == snapshot.Team?.Name);
        if (best < 0)
        {
            return null;
        }

        if (!Raced(snapshot))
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

    private static string Surname(string name) => name.Split(' ', StringSplitOptions.RemoveEmptyEntries).LastOrDefault() ?? name;

    private static string LowerFirst(string text) =>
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
