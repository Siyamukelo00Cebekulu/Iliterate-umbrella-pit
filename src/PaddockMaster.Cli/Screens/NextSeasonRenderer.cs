using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Core;
using Spectre.Console;
using static PaddockMaster.Cli.Screens.PeopleLayout;
using static PaddockMaster.Cli.Screens.TextBlocks;

namespace PaddockMaster.Cli.Screens;

/// <summary>The folders of the driver market, in the order LEFT/RIGHT moves through them.</summary>
public enum MarketTab
{
    NextSeason,
    FreeNow,
    Rookies
}

/// <summary>
/// Who could drive for you next season (design board 69): the drivers whose
/// deals end and the free ones, your seats, and what rivals make of your own
/// drivers. The Rookies folder is the same list with only the youngest in it.
/// </summary>
public sealed class NextSeasonRenderer
{
    public const string Hints = "LEFT/RIGHT list  UP/DOWN driver  ENTER offer  SPACE add to interviews  I interviews  S scout  ESC back";
    public const string ShortHints = "LEFT/RIGHT list  ENTER offer  SPACE pick  I interviews  S scout  ESC back";
    private const int ListWidth = 112;
    private const int CardWidth = 42;
    private const int SeatsWidth = 92;
    private const int TopRows = 29;
    private const int BottomRows = WideRows - TopRows - 1;
    private static readonly string[] Names = { "NEXT SEASON", "FREE NOW", "ROOKIES" };
    private readonly Theme _theme;

    public NextSeasonRenderer(Theme theme) => _theme = theme;

    public static MarketTab Step(MarketTab tab, int step) => (MarketTab)(((int)tab + step + Names.Length) % Names.Length);

    public static string TabStrip(Theme theme, MarketTab tab, int width) => Strip(theme, Names, (int)tab, width);

    public static IReadOnlyList<NextSeasonDriverSnapshot> Drivers(NextSeasonSnapshot market, MarketTab tab) => tab == MarketTab.Rookies
        ? market.Drivers.Where(driver => driver.TeamName is null && driver.Age is > 0 and <= DriverGrowthRules.RookieAge)
            .OrderByDescending(driver => driver.Potential.Minimum + driver.Potential.Maximum)
            .ThenBy(driver => driver.Name, StringComparer.Ordinal)
            .ToArray()
        : market.Drivers;

    public static string? Advice(NextSeasonSnapshot market, MarketTab tab, int index)
    {
        IReadOnlyList<NextSeasonDriverSnapshot> drivers = Drivers(market, tab);
        if (market.Closed is string closed)
        {
            return closed + (market.InterviewsClosed is null ? " SPACE and I: interviews can start now." : string.Empty);
        }

        if (market.Seats.All(seat => seat.DriverName is not null))
        {
            return "Both your seats are taken for next season.";
        }

        if (drivers.ElementAtOrDefault(index) is { SignedFor: string team } gone)
        {
            return $"{gone.Name} has signed for {team}.";
        }

        NextSeasonDriverSnapshot[] would = drivers.Where(driver => driver.CanSign).ToArray();
        if (would.Length == 0)
        {
            return null;
        }

        NextSeasonDriverSnapshot fastest = would.MaxBy(driver => driver.Pace)!;
        NextSeasonDriverSnapshot later = would.MaxBy(driver => driver.Forecast.ElementAtOrDefault(2))!;
        return $"{fastest.Name} is the fastest who would come." +
            (later.Id != fastest.Id && later.Forecast.ElementAtOrDefault(2) > fastest.Forecast.ElementAtOrDefault(2)
                ? $" {later.Name} should be faster in two seasons."
                : string.Empty);
    }

    /// <param name="deals">Your own deals, for what rivals make of your drivers.</param>
    /// <param name="picked">Drivers marked for an interview round that has not started.</param>
    public IReadOnlyList<string> Body(
        NextSeasonSnapshot market, ContractBoardSnapshot deals, MarketTab tab, int selected, IReadOnlySet<Guid> picked, int width, int height)
    {
        IReadOnlyList<NextSeasonDriverSnapshot> drivers = Drivers(market, tab);
        selected = Math.Clamp(selected, 0, Math.Max(0, drivers.Count - 1));
        var lines = new List<string> { TabStrip(_theme, tab, width), Rule(_theme, width) };
        if (!IsWide(width, height - lines.Count))
        {
            lines.AddRange(Compact(market, drivers, tab, selected, picked, width, height - lines.Count));
            return lines;
        }

        lines.AddRange(Row(
            width - ListWidth - CardWidth,
            List(market, drivers, tab, selected, picked),
            drivers.Count == 0 ? Panel(_theme, "NOBODY", string.Empty, Array.Empty<string>(), CardWidth, TopRows) : Card(market, drivers[selected], picked)));
        lines.Add(string.Empty);
        lines.AddRange(Row(2, Seats(market), Rivals(deals, width - SeatsWidth - 2)));
        return lines;
    }

    private bool Marked(NextSeasonDriverSnapshot driver, IReadOnlySet<Guid> picked) => driver.Interviewing || picked.Contains(driver.Id);

    private (string Text, Func<string, string> Ink) Joins(NextSeasonDriverSnapshot driver) =>
        driver.SignedFor is string team ? ($"signed: {team}", _theme.Muted)
        : driver.ClosedMessage is not null ? ("no talks now", _theme.Bad)
        : driver.WontJoin is string reason ? ($"no: {reason.Replace(" team", string.Empty, StringComparison.Ordinal)}", _theme.Bad)
        : driver.WantsFirstSeat == true ? ("yes, if car 1", _theme.Good)
        : ("yes", _theme.Good);

    private (string Text, Func<string, string> Ink) Going(NextSeasonDriverSnapshot driver) => driver.Direction switch
    {
        > 0 => ("rising", _theme.Good),
        < 0 => ("falling", _theme.Bad),
        _ => ("level", _theme.Muted)
    };

    // ---- The large window ------------------------------------------------

    private IReadOnlyList<string> List(
        NextSeasonSnapshot market, IReadOnlyList<NextSeasonDriverSnapshot> drivers, MarketTab tab, int selected, IReadOnlySet<Guid> picked)
    {
        const int inner = ListWidth - 4;
        const int foot = 5;
        string tick = _theme.Ascii ? "x" : "✓";
        var body = new List<string>
        {
            string.Empty,
            "   " + _theme.Muted(Pad("NAME", 20) + Pad("AGE", 5) + Pad("TEAM NOW", 23) + Pad("PACE", 6) + Pad("COULD BE", 11) +
                Pad("GOING", 9) + Pad("ASKS A RACE", 13) + "WOULD JOIN YOU?")
        };
        string[] rows = drivers.Select((driver, index) =>
        {
            (string joins, Func<string, string> ink) = Joins(driver);
            (string going, Func<string, string> way) = Going(driver);
            bool marked = Marked(driver, picked);
            string name = Pad(Fit(_theme, driver.Name, 19), 20);
            return Pick(
                _theme,
                _theme.Header(marked ? $"{tick} " : "  ") +
                    (index == selected || marked ? _theme.Header(name) : Markup.Escape(name)) +
                    Markup.Escape(Pad(Age(driver.Age), 5)) +
                    _theme.Muted(Pad(Fit(_theme, driver.TeamName ?? "no team", 22), 23)) +
                    _theme.Header(Pad($"{driver.Pace}", 6)) +
                    (driver.Direction > 0 ? _theme.Good(Pad(Range(driver.Potential), 11)) : Markup.Escape(Pad(Range(driver.Potential), 11))) +
                    way(Pad(going, 9)) + Markup.Escape(Pad(Money(driver.AskingSalary), 13)) + ink(Fit(_theme, joins, inner - 90)),
                inner,
                index == selected);
        }).ToArray();
        if (rows.Length == 0)
        {
            body.Add(" " + _theme.Muted("Nobody here now. New rookies appear between seasons."));
        }

        body.AddRange(Scrolled(_theme, rows, selected, TopRows - 2 - body.Count - foot));
        while (body.Count < TopRows - 2 - foot + 1)
        {
            body.Add(string.Empty);
        }

        body.Add($"{_theme.Header(tick)} " + _theme.Muted("is for the interviews: three at most. Everyone can see pace.   ") + _theme.Section("COULD BE") + _theme.Muted(" is your scouts' guess."));
        body.Add(_theme.Section("WOULD JOIN YOU?") + _theme.Muted(" depends on your place in the table. Some also want car 1, and say so only when asked."));
        return tab == MarketTab.Rookies
            ? Panel(_theme, "ROOKIES", "20 or younger and without a team; the best chance of becoming great is first", body, ListWidth, TopRows)
            : Panel(_theme, "FREE WHEN THIS SEASON ENDS", $"rivals' drivers can sign for next year from round {NextSeasonRules.OpensAfterRound}", body, ListWidth, TopRows);
    }

    private IReadOnlyList<string> Card(NextSeasonSnapshot market, NextSeasonDriverSnapshot driver, IReadOnlySet<Guid> picked)
    {
        const int inner = CardWidth - 4;
        const int label = 9;
        string Short(string text) => Fit(_theme, text, inner - 18 - label);
        var facts = new List<string>
        {
            Fact(_theme, "Pace", _theme.Header($"{driver.Pace}"), label),
            Fact(_theme, "Could be", _theme.Good(Short(Range(driver.Potential))), label),
            Fact(_theme, "Asks", Markup.Escape(Short(Money(driver.AskingSalary))), label),
            Fact(_theme, "Team", Markup.Escape(Short(driver.TeamName ?? "none")), label),
            Fact(_theme, "Contract", driver.TeamName is null ? _theme.Good("free") : _theme.Bad(Short($"ends R{SeasonEngine.EventCount}")), label)
        };
        if (driver.LowestPay is int lowest)
        {
            facts.Add(Fact(_theme, "Takes", _theme.Good(Short(Money(lowest))), label));
        }

        if (driver.LongestDeal > 0)
        {
            facts.Add(Fact(_theme, "Stays", Markup.Escape(Short(CareerRules.Seasons(driver.LongestDeal))), label));
        }

        string last = Last(driver.Name);
        var body = new List<string>();
        body.AddRange(Portrait(_theme, driver.Name, 0, Outfit.RaceSuit, facts));
        body.Add(string.Empty);
        body.Add(Rule(_theme, inner));
        body.Add(_theme.Header(Fit(_theme, $"IF {last.ToUpperInvariant()} TAKES CAR 1", inner)));
        body.AddRange(driver.Forecast.Select((pace, year) =>
            _theme.Muted(Pad($"Season {market.Season + year}", 11)) + _theme.Good(_theme.PercentBar(Math.Clamp(pace, 0, 100), 20)) +
            _theme.Header($"{pace,5}")));
        body.Add(string.Empty);
        body.AddRange(Words(_theme, "The middle of the range, at the start of each season.", inner));
        body.Add(string.Empty);
        body.Add(Key("ENTER", driver.CanSign && market.Closed is null ? "make an offer" : "why not now"));
        body.Add(Key("SPACE", driver.Interviewing ? "is in your interviews" : picked.Contains(driver.Id) ? "takes them off the list" : "adds to the interviews"));
        body.Add(Key("S", "sends HR to scout them"));
        return Panel(_theme, driver.Name.ToUpperInvariant(), Age(driver.Age), body, CardWidth, TopRows);
    }

    private string Key(string key, string what) => _theme.Good(Pad(key, 6)) + _theme.Muted(what);

    private IReadOnlyList<string> Seats(NextSeasonSnapshot market)
    {
        var body = new List<string> { string.Empty };
        foreach (NextSeatSnapshot seat in market.Seats)
        {
            string who = seat.DriverName ?? seat.Leaving ?? "nobody";
            body.Add(_theme.Muted(Pad($"CAR {seat.Car}", 8)) + _theme.Header(Pad(Fit(_theme, who, 19), 20)) +
                (seat.DriverName is null
                    ? _theme.Bad(seat.Leaving is null ? "free" : $"free: contract ends R{SeasonEngine.EventCount}")
                    : _theme.Good($"signed to the end of season {seat.EndsSeason}")));
            body.Add(string.Empty);
        }

        body.AddRange(Words(_theme, "Sign for next season while this one still runs. The driver arrives in the winter, so nobody has to be released and no fee is paid.", SeatsWidth - 4));
        body.Add(string.Empty);
        body.Add(market.RivalSeatsOpen == 0
            ? _theme.Muted("Every rival seat is taken.")
            : _theme.Section($"{market.RivalSeatsOpen} of the rivals' seats") + _theme.Muted(" are open. Each round a rival fills one, best team first."));
        return Panel(_theme, "SEATS FOR NEXT SEASON", string.Empty, body, SeatsWidth, BottomRows);
    }

    private IReadOnlyList<string> Rivals(ContractBoardSnapshot deals, int width)
    {
        int inner = width - 4;
        int until = deals.RacesThisSeason;
        var body = new List<string> { string.Empty };
        DealSnapshot[] yours = deals.Deals.Where(deal => deal.IsDriver).ToArray();
        foreach (DealSnapshot deal in yours)
        {
            string name = Pad(Fit(_theme, deal.Name, 17), 18);
            bool ends = deal.RacesLeft <= until;
            bool callable = deals.SeasonRaces - until >= NextSeasonRules.YourDriversLeaveAfterRound;
            string text = deal.Note ?? (!ends ? "Under contract: safe." : callable ? "Free to sign for a rival now." : $"Free to sign after R{NextSeasonRules.YourDriversLeaveAfterRound}.");
            body.Add(_theme.Header(name) + (ends ? _theme.Bad(Fit(_theme, text, inner - 18)) : _theme.Muted(Fit(_theme, text, inner - 18))));
        }

        body.Add(string.Empty);
        body.AddRange(Words(_theme, "A driver in the last season of a contract can leave you in the same way. Talk early.", inner));
        if (yours.FirstOrDefault(deal => deal.RacesLeft <= until && deal.CanTalk) is DealSnapshot ending)
        {
            body.Add(string.Empty);
            body.Add(Key("C", $"opens the contract with {Last(ending.Name)}"));
        }

        return Panel(_theme, "RIVALS LOOK AT YOURS TOO", string.Empty, body, width, BottomRows);
    }

    // ---- The small window ------------------------------------------------

    private IReadOnlyList<string> Compact(
        NextSeasonSnapshot market, IReadOnlyList<NextSeasonDriverSnapshot> drivers, MarketTab tab, int selected, IReadOnlySet<Guid> picked, int width, int height)
    {
        if (drivers.Count == 0)
        {
            return new[] { " " + _theme.Muted(tab == MarketTab.Rookies ? "No rookies now. New ones appear between seasons." : "Nobody is free next season.") };
        }

        string tick = _theme.Ascii ? "x" : "✓";
        int team = width >= 92 ? 18 : 0;
        int joinsWidth = width - 1 - 2 - 19 - 4 - team - 5 - 10 - 9;
        var lines = new List<string>
        {
            "   " + _theme.Muted(Pad("NAME", 19) + Pad("AGE", 4) + (team > 0 ? Pad("TEAM NOW", team) : string.Empty) + Pad("PACE", 5) + Pad("COULD BE", 10) + Pad("ASKS", 9) + "WOULD JOIN?")
        };
        string[] rows = drivers.Select((driver, index) =>
        {
            (string joins, Func<string, string> ink) = Joins(driver);
            bool marked = Marked(driver, picked);
            string name = Pad(Fit(_theme, driver.Name, 18), 19);
            return Pick(
                _theme,
                _theme.Header(marked ? $"{tick} " : "  ") + (index == selected || marked ? _theme.Header(name) : Markup.Escape(name)) +
                    Markup.Escape(Pad(Age(driver.Age), 4)) +
                    (team > 0 ? _theme.Muted(Pad(Fit(_theme, driver.TeamName ?? "no team", team - 1), team)) : string.Empty) +
                    _theme.Header(Pad($"{driver.Pace}", 5)) +
                    (driver.Direction > 0 ? _theme.Good(Pad(Range(driver.Potential), 10)) : Markup.Escape(Pad(Range(driver.Potential), 10))) +
                    Markup.Escape(Pad(Money(driver.AskingSalary), 9)) + ink(Fit(_theme, joins, joinsWidth)),
                width,
                index == selected);
        }).ToArray();
        NextSeasonDriverSnapshot chosen = drivers[selected];
        string ahead = string.Join(", ", chosen.Forecast.Select((pace, year) => $"S{market.Season + year} {pace}"));
        string seats = string.Join("   ", market.Seats.Select(seat => $"Car {seat.Car}: " +
            (seat.DriverName is string name ? $"{Last(name)} to S{seat.EndsSeason}" : "open")));
        lines.AddRange(Scrolled(_theme, rows, selected, height - 4));
        lines.Add(Rule(_theme, width));
        lines.Add(" " + _theme.Muted(Fit(_theme, $"{chosen.TeamName ?? "No team"}. In your car 1: {ahead}", width - 2)));
        lines.Add(" " + _theme.Muted(Fit(_theme, $"Next season: {seats}", width - 2)));
        return lines;
    }
}
