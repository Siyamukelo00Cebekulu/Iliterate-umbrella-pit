using System.Globalization;
using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Core;
using Spectre.Console;
using static PaddockMaster.Cli.Screens.TextBlocks;

namespace PaddockMaster.Cli.Screens;

/// <summary>
/// The Finances tab. A large window follows design boards 43 and 44: what a
/// race brings in and costs, the recent money, the balance by round, what it
/// buys and what is still to come. Smaller windows show the averages and the
/// recent money.
/// </summary>
public sealed class FinancesView
{
    private const int LeftWidth = 57;
    private const int LeastRightWidth = 45;
    private const int LeastHeight = 24;
    private const int LeastPairWidth = 36;
    private const int AmountWidth = 12;

    private readonly Theme _theme;

    public FinancesView(Theme theme) => _theme = theme;

    public IReadOnlyList<string> Body(GameSnapshot snapshot, FinanceOutlookSnapshot? money, int width, int height)
    {
        FinanceSeasonSnapshot? season = snapshot.Team?.Finances?.Season;
        return money is not null && season is not null && width >= LeftWidth + 2 + LeastRightWidth && height >= LeastHeight
            ? Wide(snapshot, season, money, width, Math.Min(height, 43))
            : Compact(snapshot, season, width, height);
    }

    // ---- The large window ------------------------------------------------

    private IReadOnlyList<string> Wide(GameSnapshot snapshot, FinanceSeasonSnapshot season, FinanceOutlookSnapshot money, int width, int height)
    {
        var lines = new List<string> { Strip(snapshot, season, money, width), string.Empty };
        int room = height - lines.Count;
        int rightWidth = width - LeftWidth - 2;

        IReadOnlyList<string>[] averages = { Averages(season, snapshot.SeasonNumber, true), Averages(season, snapshot.SeasonNumber, false) };
        IReadOnlyList<string> average = room - averages[0].Count >= 9 ? averages[0] : averages[1];
        string[] left = average.Concat(Recent(season, money, room - average.Count)).ToArray();

        IReadOnlyList<string> details = Details(snapshot, season, money, rightWidth, roomy: room >= 32);
        string[] right = Chart(season, money, rightWidth, room - details.Count).Concat(details).ToArray();
        lines.AddRange(Enumerable.Range(0, Math.Max(left.Length, right.Length))
            .Select(row => PadMarkup(row < left.Length ? left[row] : string.Empty, LeftWidth) + "  " +
                (row < right.Length ? right[row] : string.Empty)));
        return lines;
    }

    /// <summary>The figures that matter most, on one line; the last ones go first when the window is narrow.</summary>
    private string Strip(GameSnapshot snapshot, FinanceSeasonSnapshot season, FinanceOutlookSnapshot money, int width)
    {
        string Item(string label, string value) => _theme.Muted(label) + " " + value;
        bool raced = season.RacesRun > 0;
        SponsorIncomeSnapshot? open = money.ToCome.Sponsors.FirstOrDefault(sponsor => !sponsor.Paid);
        SponsorIncomeSnapshot? paid = money.ToCome.Sponsors.LastOrDefault(sponsor => sponsor.Paid);
        string lasts = TeamViewRenderer.Lasts(snapshot);
        bool over = season.RacesRun == season.Races;
        var items = new List<string>
        {
            Item("BALANCE", money.Balance > 0 ? _theme.Header(Amount(money.Balance)) : _theme.Bad(Amount(money.Balance))),
            Item("RACES RUN", _theme.Header($"{season.RacesRun} of {season.Races}")),
            Item("NET A RACE", !raced ? _theme.Muted("--") : season.Net < 0 ? _theme.Bad(Amount(season.Net)) : _theme.Good("+ " + Amount(season.Net))),
            Item("MONEY LASTS", !raced ? _theme.Muted("--") : HomeRenderer.MoneyTrouble(snapshot) is null ? _theme.Header(lasts) : _theme.Bad(lasts)),
            Item("SPONSOR", open is not null && over ? _theme.Muted("not met")
                : open is not null ? _theme.Header($"{Amount(open.Amount)} for a top {open.MinimumPosition}")
                : paid is not null ? _theme.Good($"{Amount(paid.Amount)} paid")
                : _theme.Muted("none")),
            Item("BOARD TARGET", _theme.Header($"P{money.ToCome.Target}"))
        };
        while (true)
        {
            int free = width - 2 - items.Sum(Visible);
            int gap = items.Count == 1 ? 0 : Math.Min(6, free / (items.Count - 1));
            if (gap >= 3 || items.Count == 1)
            {
                return "  " + string.Join(new string(' ', gap), items);
            }

            items.RemoveAt(items.Count - 1);
        }
    }

    private IReadOnlyList<string> Averages(FinanceSeasonSnapshot season, int seasonNumber, bool roomy)
    {
        const int labelWidth = 18;
        const int barWidth = 20;
        int inner = LeftWidth - 4;
        // Income has its two rows whatever happened; a cost with no usual place shows once there is one.
        FinanceCategorySnapshot[] income = season.Lines
            .Where(line => line.Income > 0 || (line.Expense == 0 && line.Category is FinanceRules.PrizeCategory or FinanceRules.SponsorCategory))
            .OrderByDescending(line => line.Income)
            .ToArray();
        FinanceCategorySnapshot[] costs = season.Lines
            .Where(line => line.Expense > 0 || (line.Income == 0 && line.Category is FinanceRules.ResearchCategory or FinanceRules.StaffCategory
                or FinanceRules.OperationsCategory or FinanceRules.SalaryCategory or FinanceRules.FacilityCategory && !income.Contains(line)))
            .OrderByDescending(line => line.Expense)
            .ToArray();
        int highest = Math.Max(1, season.Lines.Max(line => Math.Max(line.Income, line.Expense)));
        string Row(string category, int amount, bool earned)
        {
            string bar = _theme.PercentBar((int)Math.Round(amount * 100d / highest), barWidth);
            string value = amount == 0 ? "-" : Signed(earned ? amount : -amount);
            return Markup.Escape(Pad(CategoryName(category), labelWidth)) +
                (amount == 0 ? _theme.Muted(bar) : earned ? _theme.Good(bar) : _theme.Lit(bar)) +
                (amount == 0 ? _theme.Muted(value.PadLeft(inner - labelWidth - barWidth))
                    : earned ? _theme.Good(value.PadLeft(inner - labelWidth - barWidth))
                    : Markup.Escape(value.PadLeft(inner - labelWidth - barWidth)));
        }

        var body = new List<string> { _theme.Muted("INCOME") };
        body.AddRange(income.Select(line => Row(line.Category, line.Income, true)));
        if (roomy)
        {
            body.Add(string.Empty);
        }

        body.Add(_theme.Muted("COSTS"));
        body.AddRange(costs.Select(line => Row(line.Category, line.Expense, false)));
        body.Add(Rule(inner));
        body.Add(_theme.Header(Pad("NET", inner - AmountWidth)) + Ink(season.Net)(Signed(season.Net).PadLeft(AmountWidth)));
        if (roomy)
        {
            body.Add(string.Empty);
        }

        body.Add(_theme.Muted(season.CostsDueRound is int due
            ? $"With R{due}'s running costs, paid before the next race."
            : seasonNumber > 1 ? "The season's funding is left out." : "Your starting budget is left out."));
        string title = _theme.Header(season.RacesRun == 0 ? "SO FAR" : "PER RACE") + " " + _theme.Muted(season.RacesRun == 0 ? "totals" : "average");
        return Box(_theme, title, body, LeftWidth);
    }

    /// <summary>The recent money; before the first race also what every race will add.</summary>
    private IReadOnlyList<string> Recent(FinanceSeasonSnapshot season, FinanceOutlookSnapshot money, int rows)
    {
        int inner = LeftWidth - 4;
        int room = Math.Max(2, rows - 2);
        string Line(string what, string amount, bool? good) => Markup.Escape(Pad(Fit(_theme, what, inner - AmountWidth - 1), inner - AmountWidth)) +
            (good == true ? _theme.Good(amount.PadLeft(AmountWidth)) : Markup.Escape(amount.PadLeft(AmountWidth)));

        var coming = new List<string>();
        if (season.RacesRun == 0)
        {
            RaceMoneySnapshot race = money.Race;
            string[] adds =
            {
                Line("Prize money for each car: a win", Signed(race.PrizeForWin), true),
                Line("Prize money for each car: tenth", Signed(race.PrizeForTenth), true),
                Line("Staff costs", Signed(-race.Staff), false),
                Line("Race operations", Signed(-race.Operations), false),
                Line("Drivers' pay", Signed(-race.Drivers), false)
            };
            int tenths = 2 * race.PrizeForTenth;
            string[] verdict =
            {
                $"Two cars in tenth earn {Thousands(tenths)}; a race costs {Thousands(race.Total)}.",
                tenths < race.Total ? "Finish higher and the balance grows." : "Finish there or higher and the balance grows."
            };
            string[] Coming(bool roomy) => new[] { Rule(inner), _theme.Header("COMING UP") + "   " + _theme.Muted("what each race adds here") }
                .Concat(roomy ? new[] { string.Empty } : Array.Empty<string>())
                .Append(_theme.Muted(Spread("AFTER EVERY RACE", "ABOUT", inner)))
                .Concat(roomy ? adds.SelectMany(line => new[] { line, string.Empty }) : adds)
                .Concat(verdict.Select(_theme.Muted))
                .ToArray();
            coming.AddRange(new[] { Coming(true), Coming(false), Array.Empty<string>() }.First(option => option.Length + 4 <= room || option.Length == 0));
        }

        // "Suspension v2a MECHANICAL GRIP development" loses its last word before its name is cut.
        string What(FinanceEntrySnapshot entry)
        {
            const string last = " development";
            string text = entry.Race is null ? entry.Text : $"{entry.Race} {entry.Text}";
            return text.Length >= inner - AmountWidth && text.EndsWith(last, StringComparison.Ordinal) ? text[..^last.Length] : text;
        }

        int free = room - coming.Count - 1;
        string[] entries = money.Recent
            .Select(entry => Line(What(entry), Signed(entry.Amount), entry.Amount > 0))
            .ToArray();
        bool gaps = entries.Length * 2 - 1 <= free;
        var body = new List<string> { _theme.Muted(Spread("WHAT", "AMOUNT", inner)) };
        body.AddRange(gaps ? entries.SelectMany(line => new[] { line, string.Empty }).SkipLast(1) : entries.Take(free));
        while (body.Count < room - coming.Count)
        {
            body.Add(string.Empty);
        }

        body.AddRange(coming);
        return Box(_theme, _theme.Header("RECENT") + " " + _theme.Muted("newest first"), body, LeftWidth);
    }

    private IReadOnlyList<string> Chart(FinanceSeasonSnapshot season, FinanceOutlookSnapshot money, int width, int rows)
    {
        int inner = width - 4;
        BalanceChart.Line[] lines = money.Forecasts
            .Select((forecast, index) =>
            {
                Func<string, string> ink = forecast.Kind switch
                {
                    FinanceForecastKind.NoUpgrades => forecast.EmptyInRound is null ? _theme.Good : _theme.Bad,
                    FinanceForecastKind.AsSoFar => season.Net < 0 ? _theme.Bad : _theme.Lit,
                    _ => index == 0 ? _theme.Good : index == money.Forecasts.Count - 1 ? _theme.Bad : _theme.Lit
                };
                string name = forecast.Kind switch
                {
                    FinanceForecastKind.NoUpgrades => "no more upgrades",
                    FinanceForecastKind.AsSoFar => "as so far",
                    _ => $"P{forecast.FirstPosition} and P{forecast.SecondPosition}"
                };
                string amount = forecast.EmptyInRound is int round ? $"Nothing left by R{round}" : Amount(forecast.Balances[^1]);
                return new BalanceChart.Line(forecast, ink, amount, name);
            })
            .ToArray();
        string[] captions = season.RacesRun == 0
            ? new[]
            {
                $"Both cars finishing the same every round, racing costs of {Amount(money.Race.Total)} paid, no more upgrades.",
                "Both cars finishing the same every round.",
                "The same finishes every round."
            }
            : lines.Length == 0
                ? new[] { "The whole season, race by race." }
                : new[]
                {
                    "Solid is what happened. Dotted is the rest of the season if results stay the same.",
                    "Solid: so far. Dotted: if results stay."
                };
        // One line goes to the rounds, one to the caption, and the first stays clear when there is room.
        int plot = rows - 2 - 2;
        var body = new List<string>();
        if ((plot - 1) % 3 != 0)
        {
            body.Add(string.Empty);
        }

        body.AddRange(BalanceChart.Render(_theme, money, lines, season.Races, inner, plot - body.Count));
        body.Add(_theme.Muted(captions.FirstOrDefault(caption => caption.Length <= inner) ?? string.Empty));
        while (body.Count < rows - 2)
        {
            body.Insert(0, string.Empty);
        }

        return Box(_theme, _theme.Header("BALANCE BY ROUND") + " " + _theme.Muted($"{Symbol} million"), body, width);
    }

    /// <summary>What the balance buys beside the money still to come; a narrow window shows only the first.</summary>
    private IReadOnlyList<string> Details(GameSnapshot snapshot, FinanceSeasonSnapshot season, FinanceOutlookSnapshot money, int width, bool roomy)
    {
        if (width < LeastPairWidth * 2 + 1)
        {
            return Purchases(money, width, roomy);
        }

        int first = (width - 1) / 2;
        IReadOnlyList<string> buys = Purchases(money, first, roomy);
        IReadOnlyList<string> comes = ToCome(money, season, width - 1 - first, roomy);
        return buys.Zip(comes, (left, right) => left + " " + right).ToArray();
    }

    private IReadOnlyList<string> Purchases(FinanceOutlookSnapshot money, int width, bool roomy)
    {
        const int costWidth = 9;
        const int leavesWidth = 13;
        int nameWidth = width - 4 - costWidth - leavesWidth;
        string[] rows = money.Purchases
            .Select(item => Markup.Escape(Pad(Fit(_theme, item.Name, nameWidth - 1), nameWidth) + Amount(item.Cost).PadLeft(costWidth)) +
                (item.Leaves > 0
                    ? Markup.Escape(Amount(item.Leaves).PadLeft(leavesWidth))
                    : _theme.Bad("too much".PadLeft(leavesWidth))))
            .ToArray();
        string[] note =
        {
            $"Keep about {Amount(money.Race.Total * 2)} back: it pays for two",
            "races with no prize money."
        };
        return Listed(
            _theme.Header("WHAT THE BALANCE BUYS") + " " + _theme.Muted(Amount(money.Balance)),
            _theme.Muted(new string(' ', nameWidth) + "COST".PadLeft(costWidth) + "LEAVES YOU".PadLeft(leavesWidth)),
            rows, note, width, roomy);
    }

    private IReadOnlyList<string> ToCome(FinanceOutlookSnapshot money, FinanceSeasonSnapshot season, int width, bool roomy)
    {
        int inner = width - 4;
        IncomeToComeSnapshot come = money.ToCome;
        string Row(string what, string value, bool good = true) =>
            Spread(Markup.Escape(Fit(_theme, what, inner - value.Length - 1)), good ? _theme.Good(value) : _theme.Muted(value), inner);
        var rows = come.Sponsors
            .Take(1)
            .Select(sponsor => Row(
                $"{sponsor.Name}: a top {sponsor.MinimumPosition}",
                !sponsor.Paid ? season.RacesRun == season.Races ? "not met" : "+ " + Amount(sponsor.Amount)
                    : sponsor.PaidRound is int round ? $"paid in R{round}" : "paid",
                sponsor.Paid || season.RacesRun < season.Races))
            .ToList();
        rows.Add(Row(
            come.BonusPaid is null ? $"Season target met, P{come.Target}" : $"Season target, P{come.Target}",
            come.BonusPaid is null ? "+ " + Amount(come.TargetBonus) : come.BonusPaid > 0 ? $"{Amount(come.BonusPaid.Value)} paid" : "missed",
            come.BonusPaid is not 0));
        if (come.BonusPaid is null && come.Target > 1)
        {
            rows.Add(Row($"Each place above P{come.Target}", "+ " + Amount(come.BonusPerPlace)));
        }

        rows.Add(Row(come.BonusPaid is null ? $"Next season, if you are P{come.Position}" : $"Next season, for P{come.Position}", "+ " + Amount(come.NextFunding)));
        string[] note =
        {
            $"Champions get {Amount(come.ChampionFunding)} for next season; each",
            $"place lower gets {Amount(come.FundingStep)} less."
        };
        return Listed(_theme.Header("MONEY STILL TO COME"), _theme.Muted(Spread("WHEN", "YOU GET", inner)), rows, note, width, roomy);
    }

    /// <summary>Up to four rows under a heading with a two-line note: 14 lines, or 9 close together.</summary>
    private IReadOnlyList<string> Listed(string title, string heading, IReadOnlyList<string> rows, IReadOnlyList<string> note, int width, bool roomy)
    {
        const int most = 4;
        var body = new List<string> { heading };
        foreach (string row in rows.Concat(Enumerable.Repeat(string.Empty, most)).Take(most))
        {
            body.Add(row);
            if (roomy)
            {
                body.Add(string.Empty);
            }
        }

        if (roomy)
        {
            body.Add(string.Empty);
        }

        body.AddRange(note.Select(line => _theme.Muted(Fit(_theme, line, width - 4))));
        return Box(_theme, title, body, width);
    }

    // ---- The small window ------------------------------------------------

    private IReadOnlyList<string> Compact(GameSnapshot snapshot, FinanceSeasonSnapshot? season, int width, int height)
    {
        TeamSnapshot team = snapshot.Team!;
        int races = season?.RacesRun ?? 0;
        int net = season?.Net ?? 0;
        string netText = races == 0 ? "--" : (net < 0 ? "- " : "+ ") + CarPartsRenderer.Money(Math.Abs(net));
        string lasts = TeamViewRenderer.Lasts(snapshot);
        var lines = new List<string>
        {
            $" {_theme.Muted("BALANCE")} {_theme.Header(CarPartsRenderer.Money(team.Budget))}  " +
            $"{_theme.Muted("RACES RUN")} {races}  " +
            $"{_theme.Muted("NET/RACE")} {(net >= 0 || races == 0 ? _theme.Good(netText) : _theme.Bad(netText))}  " +
            $"{_theme.Muted("MONEY LASTS")} {(HomeRenderer.MoneyTrouble(snapshot) is null ? _theme.Header(lasts) : _theme.Bad(lasts))}",
            string.Empty
        };
        if (team.Finances?.Bankrupt == true)
        {
            lines.Add(" " + _theme.Bad("BANKRUPT: the balance is below zero."));
            lines.Add(string.Empty);
        }

        int leftWidth = Math.Min(31, (width - 2) / 2);
        int rightWidth = width - 2 - leftWidth;
        const int amountWidth = 11;
        string Entry(string category, int amount, bool income) =>
            Markup.Escape(Pad(Fit(_theme, category, leftWidth - 5 - amountWidth), leftWidth - 4 - amountWidth)) +
            (income ? _theme.Good(Signed(amount).PadLeft(amountWidth)) : Markup.Escape(Signed(-amount).PadLeft(amountWidth)));
        IReadOnlyList<FinanceCategorySnapshot> categories = season?.Lines ?? Array.Empty<FinanceCategorySnapshot>();
        var left = new List<string> { _theme.Muted("INCOME") };
        left.AddRange(categories.Where(category => category.Income > 0)
            .OrderByDescending(category => category.Income)
            .Select(category => Entry(category.Category, category.Income, true)));
        left.Add(_theme.Muted("COSTS"));
        left.AddRange(categories.Where(category => category.Expense > 0)
            .OrderByDescending(category => category.Expense)
            .Take(6)
            .Select(category => Entry(category.Category, category.Expense, false)));
        left.Add(_theme.Muted(Pad("NET", leftWidth - 4 - amountWidth)) + Ink(net)(Signed(net).PadLeft(amountWidth)));

        var right = new List<string>();
        foreach (FinancialTransactionSnapshot transaction in (team.Finances?.Transactions ?? Array.Empty<FinancialTransactionSnapshot>())
            .Take(Math.Max(left.Count, height - lines.Count - 2)))
        {
            bool income = transaction.Kind == nameof(TransactionKind.Income);
            string text = Signed(income ? transaction.Amount : -transaction.Amount).PadLeft(amountWidth);
            string description = System.Text.RegularExpressions.Regex.Replace(
                transaction.Description.Replace("Race weekend ", "R", StringComparison.Ordinal), @" \([^)]*\)$", string.Empty);
            right.Add(Markup.Escape(Pad(Fit(_theme, description, rightWidth - 5 - amountWidth), rightWidth - 4 - amountWidth)) +
                (income ? _theme.Good(text) : Markup.Escape(text)));
        }

        if (right.Count == 0)
        {
            right.Add(_theme.Muted("nothing yet"));
        }

        string leftTitle = _theme.Header(races == 0 ? "SO FAR" : "PER RACE") + " " + _theme.Muted(races == 0 ? "totals" : "average");
        lines.AddRange(Side(Box(_theme, leftTitle, left, leftWidth), Box(_theme, _theme.Header("RECENT"), right, rightWidth), leftWidth));
        return lines;
    }

    // ---- The status line -------------------------------------------------

    /// <summary>Whether the season pays for itself; the second sentence is left out in a narrow window.</summary>
    public static string? Advice(GameSnapshot snapshot)
    {
        if (snapshot.Team?.Finances?.Season is not FinanceSeasonSnapshot season)
        {
            return null;
        }

        if (snapshot.Team.Finances.Bankrupt)
        {
            return "The money is gone. End the season like this and the team closes.";
        }

        if (season.RacesRun == 0)
        {
            return "No races yet: averages start after the first one. The lines show the same finishes every round.";
        }

        bool over = season.RacesRun == season.Races;
        if (season.Net >= 0)
        {
            return over
                ? $"The season earned {CarPartsRenderer.Money(season.Net)} a race more than it cost."
                : $"You earn {CarPartsRenderer.Money(season.Net)} a race more than you spend.";
        }

        FinanceCategorySnapshot most = season.Lines.OrderByDescending(line => line.Expense).First();
        string on = most.Category switch
        {
            FinanceRules.ResearchCategory => "development",
            FinanceRules.SalaryCategory => "drivers' pay",
            FinanceRules.FacilityCategory => "facilities",
            FinanceRules.StaffCategory => "staff",
            _ => most.Category.ToLowerInvariant()
        };
        return over
            ? $"The season lost about {CarPartsRenderer.Money(-season.Net)} a race; the biggest cost was {on}."
            : $"You lose about {CarPartsRenderer.Money(-season.Net)} a race; the biggest cost is {on}. " +
            season.RacesCovered switch
            {
                0 => "The balance can't pay for the next one.",
                1 => "The balance covers one more at this rate.",
                int races => $"The balance covers {races} more at this rate.",
                null => string.Empty
            };
    }

    // ---- Words -----------------------------------------------------------

    private Func<string, string> Ink(int amount) => amount >= 0 ? _theme.Good : _theme.Bad;

    private string Rule(int width) => _theme.Shadow(new string(_theme.Ascii ? '-' : '─', width));

    private static string CategoryName(string category) => category == FinanceRules.SalaryCategory ? "Drivers' pay" : category;

    private static string Symbol => NumberFormatInfo.CurrentInfo.CurrencySymbol;

    private static string Amount(int amount) => (amount < 0 ? "- " : string.Empty) + CarPartsRenderer.Money(Math.Abs(amount));

    private static string Thousands(int amount) => $"{amount / 1_000}k";

    private static string Signed(int amount) =>
        (amount < 0 ? "- " : "+ ") + Math.Abs(amount).ToString("#,0", CultureInfo.InvariantCulture).Replace(',', ' ');
}
