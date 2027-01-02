using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Core;
using Spectre.Console;
using static PaddockMaster.Cli.Screens.PeopleLayout;
using static PaddockMaster.Cli.Screens.TextBlocks;

namespace PaddockMaster.Cli.Screens;

/// <summary>
/// Every deal on the team as a bar across this season's races and the next
/// one's (design board 67), with the chosen person and what can be done on
/// the right. Small windows list the races left instead.
/// </summary>
public sealed class ContractsRenderer
{
    public const string MenuLabel = "Contracts";
    public const string Hints = "UP/DOWN person  ENTER talk  A ask me / renew by itself  M market  ESC back";
    private const int ListWidth = 108;
    private const int CardWidth = 46;
    private const int NameWidth = 18;
    private const int JobWidth = 21;
    private readonly Theme _theme;

    public ContractsRenderer(Theme theme) => _theme = theme;

    public IReadOnlyList<string> Body(GameSnapshot snapshot, ContractBoardSnapshot board, int selected, int width, int height)
    {
        if (board.Deals.Count == 0)
        {
            return new[] { " " + _theme.Muted("Nobody works for you yet.") };
        }

        selected = Math.Clamp(selected, 0, board.Deals.Count - 1);
        return IsWide(width, height)
            ? Row(width - ListWidth - CardWidth, Timeline(board, selected), Card(snapshot, board, board.Deals[selected])).ToArray()
            : Compact(board, selected, width, height);
    }

    /// <summary>The status line: what the chosen deal needs.</summary>
    public static string Advice(ContractBoardSnapshot board, int index)
    {
        if (board.Deals.ElementAtOrDefault(index) is not DealSnapshot deal)
        {
            return "Nobody works for you yet.";
        }

        if (deal.Note is string note)
        {
            return $"{deal.Name}: {note}.";
        }

        string left = deal.RacesLeft == 0 ? "has no races left" : $"has {Races(deal.RacesLeft)} left";
        return deal.IsDriver
            ? deal.CanTalk ? $"{deal.Name} {left}. ENTER to talk about another season." : $"{deal.Name} {left}."
            : deal.AtTheEnd switch
            {
                DealEnd.Renews => $"{deal.Name} {left} and renews without asking. A makes them ask you first.",
                DealEnd.Leaves => $"{deal.Name} {left} and leaves after them. ENTER to change your mind.",
                _ when deal.CanTalk => $"{deal.Name} {left} and does not renew without you. ENTER to answer.",
                _ => $"{deal.Name} {left}, and asks you when {JobRules.RenewalRaces} are left."
            };
    }

    private static bool Soon(DealSnapshot deal) => deal.IsDriver
        ? deal.RacesLeft <= MailRules.ContractReminderRaces
        : deal.RacesLeft <= JobRules.RenewalRaces;

    private static string Job(DealSnapshot deal) =>
        deal.IsDriver ? $"Driver {deal.Seat}" : StaffRenderer.SeatLabel(deal.Role, deal.Seat);

    private Func<string, string> Ink(DealSnapshot deal) => deal.RacesLeft <= 1 ? _theme.Bad : Soon(deal) ? _theme.Header : _theme.Lit;

    private string End(DealSnapshot deal, int width)
    {
        if (deal.IsDriver && deal.Note is not null)
        {
            return _theme.Bad(Pad("leaves", width));
        }

        return deal.AtTheEnd switch
        {
            DealEnd.Renews => _theme.Muted(Pad("renews", width)),
            DealEnd.Leaves => _theme.Bad(Pad("leaves", width)),
            _ => _theme.Header(Pad("asks you", width))
        };
    }

    // ---- The large window ------------------------------------------------

    private IReadOnlyList<string> Timeline(ContractBoardSnapshot board, int selected)
    {
        const int inner = ListWidth - 4;
        int shown = board.RacesThisSeason + board.SeasonRaces;
        int step = shown <= 15 ? 3 : 2;
        int split = board.RacesThisSeason * step;
        int chart = inner - 1 - NameWidth - JobWidth - 18;
        string wall = _theme.Ascii ? "|" : "│";

        // A piece of text over the bars' columns, with the line between the seasons in it.
        string Columns(Func<int, string> text, Func<int, string, string> ink)
        {
            string line = string.Empty;
            for (int race = 0; race < shown; race++)
            {
                line += (race == board.RacesThisSeason && race > 0 ? _theme.Muted(wall) : string.Empty) + ink(race, Pad(text(race), step));
            }

            return PadMarkup(line, chart);
        }

        int Round(int race) => race < board.RacesThisSeason
            ? board.SeasonRaces - board.RacesThisSeason + race + 1
            : race - board.RacesThisSeason + 1;
        string heading = split >= 9 ? Pad($"SEASON {board.SeasonNumber}", split + 1) : new string(' ', split + (split > 0 ? 1 : 0));
        var body = new List<string>
        {
            " " + new string(' ', NameWidth + JobWidth) + _theme.Muted(heading + $"SEASON {board.SeasonNumber + 1}"),
            " " + _theme.Muted(Pad("NAME", NameWidth) + Pad("JOB", JobWidth)) +
                // Two-digit rounds leave no space at two columns each, so every other one is shown.
                Columns(
                    race => step == 3 || Round(race) % 2 == 1 || Round(race) < 10 ? $"{Round(race)}" : "10",
                    (race, text) => race == 0 && board.RacesThisSeason > 0 ? _theme.Header(text) : _theme.Muted(text)) +
                _theme.Muted(Pad("PAY", 8) + "AT THE END"),
        };
        for (int index = 0; index < board.Deals.Count; index++)
        {
            DealSnapshot deal = board.Deals[index];
            Func<string, string> ink = Ink(deal);
            string bar = Columns(
                race => race >= deal.RacesLeft ? string.Empty
                    : new string(_theme.Ascii ? '=' : '▄', race == deal.RacesLeft - 1 ? step - 1 : step),
                (_, text) => string.IsNullOrWhiteSpace(text) ? text : ink(text));
            string name = Pad(Fit(_theme, deal.Name, NameWidth - 1), NameWidth);
            body.Add(string.Empty);
            body.Add(Pick(
                _theme,
                (index == selected ? _theme.Header(name) : Markup.Escape(name)) + _theme.Muted(Pad(Job(deal), JobWidth)) + bar +
                    Markup.Escape(Pad(StaffRules.Short(deal.SalaryPerRace), 8)) + End(deal, 10),
                inner,
                index == selected));
        }

        string block = _theme.Ascii ? "=" : "■";
        body.Add(string.Empty);
        body.Add(Rule(_theme, inner));
        body.Add($"{_theme.Bad(block)} {_theme.Muted("last race")}   {_theme.Header(block)} " +
            _theme.Muted($"time to talk: staff with {JobRules.RenewalRaces} races left, drivers with {MailRules.ContractReminderRaces}") +
            $"   {_theme.Lit(block)} {_theme.Muted("no hurry")}");
        body.Add(string.Empty);
        body.Add(_theme.Section("RENEWS   ") + _theme.Muted($"{StaffRules.ContractRaces} more races at the going rate, without asking you."));
        body.Add(_theme.Header("ASKS YOU ") + _theme.Muted($"an email {JobRules.RenewalRaces} races before the end. No answer, and they leave. Press A to switch."));
        body.Add(_theme.Muted($"Drivers always ask, {MailRules.ContractReminderRaces} races before the end, and a rival may sign them after round {NextSeasonRules.YourDriversLeaveAfterRound}."));
        return Panel(_theme, "WHEN EVERY DEAL ENDS", "a bar is one person, a column is one race", body, ListWidth, WideRows);
    }

    private IReadOnlyList<string> Card(GameSnapshot snapshot, ContractBoardSnapshot board, DealSnapshot deal)
    {
        const int inner = CardWidth - 4;
        string Short(string text) => Fit(_theme, text, inner - 18);
        var facts = new List<string>
        {
            _theme.Header(Short(deal.Name.ToUpperInvariant())),
            string.Empty,
            Fact(_theme, deal.IsDriver ? "Pace" : "Rating", _theme.Header($"{deal.Rating}"), 8),
            Fact(_theme, "Pay", Markup.Escape(Money(deal.SalaryPerRace)), 8),
            Fact(_theme, "Left", Ink(deal)(Races(deal.RacesLeft)), 8),
            Fact(_theme, "Age", Markup.Escape(Age(deal.Age)), 8)
        };
        var body = new List<string>();
        body.AddRange(Portrait(_theme, deal.Name, deal.IsDriver ? 0 : deal.Age, deal.IsDriver ? Outfit.RaceSuit : Outfit.Shirt, facts));
        body.Add(string.Empty);
        body.Add(Rule(_theme, inner));
        body.Add(_theme.Header("WHAT YOU CAN DO"));
        foreach ((string what, string price, string words, bool bad) in Options(deal))
        {
            body.Add(string.Empty);
            body.Add(Spread(Markup.Escape(what), Markup.Escape(price), inner));
            body.AddRange(HelpLines(words, inner, bad));
        }

        body.Add(string.Empty);
        body.Add(Rule(_theme, inner));
        body.Add(_theme.Header("WHY IT MATTERS"));
        foreach (string line in Matters(snapshot, deal))
        {
            body.AddRange(Words(_theme, line, inner));
        }

        DealSnapshot[] next = board.Deals
            .Where(item => item.PersonId != deal.PersonId && Soon(item) && item.AtTheEnd == DealEnd.Asks && item.Note is null)
            .OrderBy(item => item.RacesLeft)
            .Take(3)
            .ToArray();
        if (next.Length > 0)
        {
            body.Add(string.Empty);
            body.AddRange(next.Select((item, index) =>
                _theme.Muted(Pad(index == 0 ? "Next to talk:" : string.Empty, 15)) +
                _theme.Header(Fit(_theme, $"{Last(item.Name)}, {Races(item.RacesLeft)}", inner - 15))));
        }

        return Panel(_theme, Job(deal).ToUpperInvariant(), string.Empty, body, CardWidth, WideRows);
    }

    private IEnumerable<string> HelpLines(string words, int width, bool bad) =>
        Help.HelpContent.Wrap(words, width).Select(line => bad ? _theme.Bad(line) : _theme.Muted(line));

    /// <summary>What ENTER, A and M do for this deal, with the price.</summary>
    private static IEnumerable<(string What, string Price, string Words, bool Bad)> Options(DealSnapshot deal)
    {
        if (deal.Note is string note)
        {
            yield return (deal.IsDriver ? "Nothing more to agree" : "Answer first", string.Empty, $"{deal.Name}: {note}.", true);
        }
        else if (deal.IsDriver)
        {
            if (deal.CanTalk)
            {
                yield return ("Another season", $"{Money(deal.Renewal)} a race", "Signs today", false);
            }

            yield return ("Let the deal end", "nothing", "The seat is open when the season ends", true);
        }
        else if (deal.CanTalk)
        {
            yield return ($"Renew for {StaffRules.ContractRaces} races", $"{Money(deal.Renewal)} a race", "Signs today", false);
            yield return ($"Renew for {JobRules.LongRenewal} races", $"{Money(deal.LongRenewal)} a race", "Safe for two seasons", false);
            yield return ("Let the deal end", "nothing", $"The empty seat works like a {StaffRules.VacantRating}", true);
        }
        else
        {
            yield return ("Too early to talk", string.Empty, $"They talk with {JobRules.RenewalRaces} races left", false);
            yield return ("A: at the end", deal.AtTheEnd == DealEnd.Renews ? "renews" : deal.AtTheEnd == DealEnd.Asks ? "asks you" : "leaves",
                "Switch between renewing and asking you", false);
        }

        yield return deal.IsDriver
            ? ("M: look at others", string.Empty, "Opens next season's drivers", false)
            : ("M: look at others", string.Empty, "Opens the staff market for this seat", false);
    }

    private static IEnumerable<string> Matters(GameSnapshot snapshot, DealSnapshot deal)
    {
        if (deal.IsDriver)
        {
            DriverSnapshot? driver = snapshot.Team?.Drivers.FirstOrDefault(item => item.Id == deal.PersonId);
            return driver is null ? Array.Empty<string>() : new[]
            {
                driver.Potential.Maximum > driver.Pace
                    ? $"Pace {driver.Pace} now, and the scouts think {Range(driver.Potential)} is possible."
                    : $"Pace {driver.Pace}, with no room to grow."
            };
        }

        return snapshot.Team?.Staff.FirstOrDefault(item => item.Id == deal.PersonId)?.Effects?.Take(3) ?? Array.Empty<string>();
    }

    // ---- The small window ------------------------------------------------

    private IReadOnlyList<string> Compact(ContractBoardSnapshot board, int selected, int width, int height)
    {
        int bar = width >= 84 ? Math.Min(20, width - 73) : 0;
        var lines = new List<string>
        {
            " " + _theme.Muted(Pad("NAME", 20) + Pad("JOB", 21) + Pad("LEFT", 10) + Pad("PAY", 8) + Pad("AT THE END", 11) + (bar > 0 ? " TO GO" : string.Empty))
        };
        string[] rows = board.Deals.Select((deal, index) =>
        {
            string name = Pad(Fit(_theme, deal.Name, 19), 20);
            return Pick(
                _theme,
                (index == selected ? _theme.Header(name) : Markup.Escape(name)) + _theme.Muted(Pad(Job(deal), 21)) +
                    Ink(deal)(Pad(Races(deal.RacesLeft), 10)) + Markup.Escape(Pad(StaffRules.Short(deal.SalaryPerRace), 8)) + End(deal, 11) +
                    (bar > 0 ? " " + Ink(deal)(new string(_theme.Ascii ? '=' : '▄', Math.Min(bar, deal.RacesLeft))) : string.Empty),
                width,
                index == selected);
        }).ToArray();
        DealSnapshot chosen = board.Deals[selected];
        string options = string.Join(". ", Options(chosen).Select(option => option.Price.Length > 0 ? $"{option.What}: {option.Price}" : option.What)) + ".";
        lines.AddRange(Scrolled(_theme, rows, selected, height - 4));
        lines.Add(Rule(_theme, width));
        lines.AddRange(Words(_theme, options, width - 1).Take(2).Select(line => " " + line));
        return lines;
    }
}
