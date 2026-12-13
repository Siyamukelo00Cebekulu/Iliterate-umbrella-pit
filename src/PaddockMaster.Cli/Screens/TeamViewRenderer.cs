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
    Staff,
    Calendar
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
    private readonly CarPartsRenderer _parts;

    public TeamViewRenderer(Theme theme)
    {
        _theme = theme;
        _parts = new CarPartsRenderer(theme);
    }

    public static IReadOnlyList<TeamTab> Tabs { get; } = Enum.GetValues<TeamTab>();

    public static TeamTab Step(TeamTab tab, int step) =>
        Tabs[((int)tab + step + Tabs.Count) % Tabs.Count];

    /// <summary>How many rows UP/DOWN moves between on a tab; 0 for none.</summary>
    public static int Count(GameSnapshot snapshot, TeamTab tab) => tab switch
    {
        TeamTab.Drivers => Math.Min(2, snapshot.Team?.Drivers.Count ?? 0),
        TeamTab.Car => snapshot.Team?.Development?.Parts.Count ?? 0,
        TeamTab.Facilities => snapshot.Team?.Facilities.Count ?? 0,
        _ => 0
    };

    public static string Hints(TeamTab tab) => tab switch
    {
        TeamTab.Drivers => "LEFT/RIGHT tab  UP/DOWN driver  ENTER contract  M market  ESC back",
        TeamTab.Car => "LEFT/RIGHT tab  UP/DOWN part  ENTER car & parts  ESC back",
        TeamTab.Facilities => "LEFT/RIGHT tab  UP/DOWN facility  ENTER upgrade  ESC back",
        TeamTab.Staff => "LEFT/RIGHT tab  ENTER staff  M staff market  ESC back",
        _ => "LEFT/RIGHT tab  ESC back"
    };

    // ---- Body ------------------------------------------------------------

    public IReadOnlyList<string> Body(GameSnapshot snapshot, TeamTab tab, int selected, int width, int height = 0)
    {
        var lines = new List<string> { TabStrip(tab, width) };
        TeamSnapshot? team = snapshot.Team;
        if (team is null)
        {
            lines.Add(string.Empty);
            lines.Add(Markup.Escape(" Create a team first."));
            return lines;
        }

        if (tab != TeamTab.Car)
        {
            lines.Add(_theme.Muted(new string(_theme.Ascii ? '-' : '─', width)));
        }

        lines.AddRange(tab switch
        {
            TeamTab.Drivers => Drivers(snapshot, selected, width),
            TeamTab.Car => team.Development is null
                ? new[] { Markup.Escape(" No car data yet.") }
                : _parts.CarParts(team, selected, width),
            TeamTab.Facilities => Facilities(team, selected, width),
            TeamTab.Finances => Finances(snapshot, width),
            TeamTab.Sponsors => Sponsors(snapshot, width),
            TeamTab.Standings => Standings(snapshot, width, height - 2),
            TeamTab.Staff => Staff(team, width),
            _ => Calendar(snapshot, width)
        });
        return lines;
    }

    /// <summary>The status line: the one thing worth knowing on this tab.</summary>
    public static string? Advice(GameSnapshot snapshot, TeamTab tab, int selected)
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

                return contract is { RacesRemaining: <= 3 }
                    ? $"{driver.Name}'s contract ends in {Races(contract.RacesRemaining)}. ENTER for options."
                    : $"{driver.Name}: pace {driver.Pace}, could reach {driver.Potential.Maximum}. ENTER for contract options.";
            }
            case TeamTab.Car:
            {
                IReadOnlyList<PartSnapshot>? parts = team.Development?.Parts;
                return parts is null || parts.Count == 0
                    ? null
                    : CarPartsRenderer.PartAdvice(parts[Math.Clamp(selected, 0, parts.Count - 1)]);
            }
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
                return open is null
                    ? "Every sponsor has paid."
                    : $"{open.Name} pays {CarPartsRenderer.Money(open.PaymentAmount)} once you {LowerFirst(open.ObjectiveDescription)}.";
            }
            case TeamTab.Standings:
                return StandingsAdvice(snapshot);
            default:
                return null;
        }
    }

    private string TabStrip(TeamTab current, int width)
    {
        string left = _theme.Ascii ? "<" : "◀";
        string right = _theme.Ascii ? ">" : "▶";
        int full = 1 + 2 + Tabs.Sum(tab => tab.ToString().Length) + (Tabs.Count - 1) + 2 + 2;
        if (full <= width)
        {
            string tabs = string.Join(" ", Tabs.Select(tab => tab == current
                ? _theme.Selected($" {tab.ToString().ToUpperInvariant()} ")
                : _theme.Muted(tab.ToString().ToUpperInvariant())));
            return $" {_theme.Muted(left)} {tabs} {_theme.Muted(right)}";
        }

        string previous = Step(current, -1).ToString().ToUpperInvariant();
        string next = Step(current, 1).ToString().ToUpperInvariant();
        string compact = $" {_theme.Muted($"{left} {previous}")}  {_theme.Selected($" {current.ToString().ToUpperInvariant()} ")}  {_theme.Muted($"{next} {right}")}";
        return Visible(compact) <= width ? compact : _theme.Selected($" {current.ToString().ToUpperInvariant()} ");
    }

    // ---- Drivers ---------------------------------------------------------

    private IEnumerable<string> Drivers(GameSnapshot snapshot, int selected, int width)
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
            .Where(contract => contract.RacesRemaining <= 3)
            .OrderBy(contract => contract.RacesRemaining)
            .FirstOrDefault();
        if (ending is not null)
        {
            string text = $"{ending.DriverName} has {Races(ending.RacesRemaining)} left: renew or replace.";
            lines.Add($" {_theme.Muted(Pad("CONTRACTS", 14))}{_theme.Warning(Fit(text, width - 15))}");
        }

        return lines;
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
        string Label(string text) => _theme.Muted(Pad(text, 6));
        string Value(string text, int used = 6) => Markup.Escape(Fit(text, infoWidth - used));

        ChampionshipStandingSnapshot[] standings = snapshot.Season?.DriverStandings.ToArray() ??
            Array.Empty<ChampionshipStandingSnapshot>();
        int place = Array.FindIndex(standings, standing => standing.Name == driver.Name);
        DriverContractSnapshot? contract = Contract(team, driver);
        string range = $"{driver.Potential.Minimum}-{driver.Potential.Maximum}";
        string races = contract is null ? "no contract" : Races(contract.RacesRemaining);
        var info = new List<string>
        {
            Label("PACE") + _theme.Header($"{driver.Pace,2}") + " " +
                _theme.Header(_theme.PercentBar(driver.Pace, Math.Max(1, infoWidth - 9))),
            Label("POT") + _theme.Header(range) +
                (driver.Potential.Maximum - driver.Pace >= 5 ? _theme.Good(" grow") : _theme.Muted(" peak")),
            Label("FORM") + FormFinishes(snapshot, driver.Name, infoWidth - 6),
            Label("TREND") + FormTrend(snapshot, driver.Name),
            Label("PTS") + Value(place < 0 ? "no season" : $"{standings[place].Points} · P{place + 1}"),
            Label("DEAL") + (contract is not null && contract.RacesRemaining <= 3 ? _theme.Bad(Fit(races, infoWidth - 6)) : Value(races)),
            Label("PAY") + Value(contract is null ? "-" : $"{CarPartsRenderer.Money(contract.SalaryPerRace)}/race"),
            Label("FEE") + Value(contract is null ? "-" : CarPartsRenderer.Money(contract.ReleaseFee))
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

    private IEnumerable<string> Finances(GameSnapshot snapshot, int width)
    {
        TeamSnapshot team = snapshot.Team!;
        FinanceSnapshot? finances = team.Finances;
        (int perRace, int races) = NetPerRace(snapshot);
        string netText = races == 0 ? "--" : (perRace < 0 ? "- " : "+ ") + CarPartsRenderer.Money(Math.Abs(perRace));
        string runway = races == 0 ? "--" : perRace >= 0 ? "growing" : $"{Runway(team.Budget, perRace)} races";
        var lines = new List<string>
        {
            $" {_theme.Muted("BALANCE")} {_theme.Header(CarPartsRenderer.Money(team.Budget))}   " +
            $"{_theme.Muted("RACES RUN")} {races}   " +
            $"{_theme.Muted("NET/RACE")} {(perRace >= 0 || races == 0 ? _theme.Good(netText) : _theme.Bad(netText))}   " +
            $"{_theme.Muted("RUNWAY")} {_theme.Header(runway)}",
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
        foreach (FinancialTransactionSnapshot transaction in (finances?.Transactions ?? Array.Empty<FinancialTransactionSnapshot>()).Take(left.Count))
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

    internal static int Runway(int balance, int perRace) =>
        perRace >= 0 ? int.MaxValue : Math.Max(0, balance / -perRace);

    private static string Signed(int amount) =>
        (amount < 0 ? "- " : "+ ") + Math.Abs(amount).ToString("#,0", System.Globalization.CultureInfo.InvariantCulture).Replace(',', ' ');

    // ---- Sponsors and objectives ----------------------------------------

    private IEnumerable<string> Sponsors(GameSnapshot snapshot, int width)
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
        return lines;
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
        ChampionshipStandingSnapshot[] table = snapshot.Season?.ConstructorStandings.ToArray() ??
            Array.Empty<ChampionshipStandingSnapshot>();
        int index = Array.FindIndex(table, standing => standing.Name == snapshot.Team?.Name || standing.TeamName == snapshot.Team?.Name);
        return index + 1;
    }

    private static int BestDriverPlace(GameSnapshot snapshot)
    {
        ChampionshipStandingSnapshot[] table = snapshot.Season?.DriverStandings.ToArray() ??
            Array.Empty<ChampionshipStandingSnapshot>();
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
        int extra = Math.Max(0, width - 66);
        int driverWidth = 11 + extra / 2;
        int teamWidth = 10;
        int constructorWidth = 12 + extra - extra / 2;
        ChampionshipStandingSnapshot[] drivers = season.DriverStandings.ToArray();
        ChampionshipStandingSnapshot[] constructors = season.ConstructorStandings.ToArray();
        int leaderDrivers = drivers.FirstOrDefault()?.Points ?? 0;
        int leaderConstructors = constructors.FirstOrDefault()?.Points ?? 0;

        var left = new List<string>
        {
            _theme.Muted($"{"#",3} {Pad("DRIVER", driverWidth)} {Pad("TEAM", teamWidth)} {"PTS",3} {"GAP",4}")
        };
        string DriverRow(int index)
        {
            ChampionshipStandingSnapshot standing = drivers[index];
            string gap = index == 0 ? "-" : $"-{leaderDrivers - standing.Points}";
            string row = $"{index + 1,3} {Pad(Fit(standing.Name, driverWidth), driverWidth)} " +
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
            string gap = index == 0 ? "-" : $"-{leaderConstructors - standing.Points}";
            string row = $"{index + 1,3} {Pad(Fit(standing.Name, constructorWidth), constructorWidth)} {standing.Points,4} {gap,5}";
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

    // ---- Staff -----------------------------------------------------------

    private IEnumerable<string> Staff(TeamSnapshot team, int width)
    {
        const int roleWidth = 20;
        const int ratingWidth = 8;
        const int contractWidth = 10;
        const int salaryWidth = 12;
        int nameWidth = Math.Max(12, width - 1 - roleWidth - ratingWidth - contractWidth - salaryWidth);
        var lines = new List<string>
        {
            " " + _theme.Muted(Pad("ROLE", roleWidth) + Pad("NAME", nameWidth) + Pad("RATING", ratingWidth) + Pad("CONTRACT", contractWidth) + "SALARY")
        };
        for (int index = 0; index < StaffRenderer.SeatCount; index++)
        {
            (string role, int seat) = StaffRules.Seats[index];
            string label = Pad(StaffRenderer.SeatLabel(role, seat), roleWidth);
            StaffSnapshot? member = StaffRenderer.Holder(team, index);
            if (member is null)
            {
                lines.Add(" " + Markup.Escape(label) + _theme.Warning("vacant"));
                continue;
            }

            lines.Add(" " + Markup.Escape(label + Pad(Fit(member.Name, nameWidth - 1), nameWidth)) +
                _theme.Header(Pad(member.Rating.ToString(), ratingWidth)) +
                Markup.Escape(Pad($"{member.RacesRemaining} races", contractWidth) + CarPartsRenderer.Money(member.SalaryPerRace)));
        }

        lines.Add(" " + _theme.Muted(Fit(
            $"Wages {CarPartsRenderer.Money(team.Staff.Sum(member => member.SalaryPerRace))} a race. ENTER for the staff screen, M for the market.",
            width - 1)));
        return lines;
    }

    // ---- Calendar --------------------------------------------------------

    private IEnumerable<string> Calendar(GameSnapshot snapshot, int width)
    {
        CalendarSnapshot? calendar = snapshot.Calendar;
        if (calendar is null || calendar.Rows.Count == 0)
        {
            return new[] { " " + _theme.Muted("No calendar yet.") };
        }

        int circuitWidth = 14;
        int finishWidth = 10;
        int pointsWidth = 4;
        int winnerWidth = Math.Max(8, width - 1 - 4 - 4 - circuitWidth - 5 - finishWidth - pointsWidth - 1);
        var lines = new List<string>
        {
            " " + _theme.Muted(Pad("RND", 4) + Pad("", 4) + Pad("CIRCUIT", circuitWidth) + Pad("LAPS", 5) +
                Pad("YOU", finishWidth) + Pad("WINNER", winnerWidth) + "PTS".PadLeft(pointsWidth))
        };
        foreach (CalendarRow row in calendar.Rows)
        {
            string finishes = row.PlayerFinishes.Count == 0 ? string.Empty : string.Join(" ", row.PlayerFinishes);
            string winner = row.Winner is null ? string.Empty : row.Winner;
            string points = row.PlayerPoints is int value && row.Status == CalendarStatus.Done ? value.ToString() : string.Empty;
            string text = Pad($"R{row.Round}", 4) + Pad(row.Code, 4) + Pad(Fit(row.Circuit, circuitWidth - 1), circuitWidth) +
                Pad(row.LapCount.ToString(), 5) + Pad(Fit(finishes, finishWidth - 1), finishWidth) +
                Pad(Fit(winner, winnerWidth - 1), winnerWidth) + points.PadLeft(pointsWidth);
            lines.Add(" " + row.Status switch
            {
                CalendarStatus.Next => _theme.Selected(text),
                CalendarStatus.Done => Markup.Escape(text),
                _ => _theme.Muted(text)
            });
        }

        lines.Add(string.Empty);
        lines.Add(" " + _theme.Muted("POINTS SO FAR ") + _theme.Header(calendar.PlayerPointsTotal.ToString()));
        return lines;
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
