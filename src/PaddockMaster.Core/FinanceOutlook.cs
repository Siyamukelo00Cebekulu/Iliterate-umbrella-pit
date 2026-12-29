using System.Globalization;
using System.Text.RegularExpressions;

namespace PaddockMaster.Core;

/// <summary>
/// The money of the season in progress, without the budget or funding it
/// started with. Before the first race <see cref="Lines"/> and
/// <see cref="Net"/> are totals; after it they are averages per race. Each
/// line is one category after refunds, so it is either income or a cost.
/// Running costs of a race are booked when the team moves on to the next one;
/// until then <see cref="CostsDueRound"/> names that race and its costs are
/// already counted here. <see cref="RacesCovered"/> is how many races the
/// balance lasts at this rate; null when it doesn't shrink.
/// </summary>
public sealed record FinanceSeasonSnapshot(
    int RacesRun,
    int Races,
    int Net,
    int? RacesCovered,
    IReadOnlyList<FinanceCategorySnapshot> Lines,
    int? CostsDueRound);

/// <summary>One line of the recent money; <see cref="Amount"/> is below zero for a cost. <see cref="Race"/> is like "R6 INT".</summary>
public sealed record FinanceEntrySnapshot(string? Race, string Text, int Amount);

public enum FinanceForecastKind
{
    /// <summary>Both cars finish in the same two places every round.</summary>
    SameFinishes,

    /// <summary>The season's average prize money, and nothing more spent on the car or the factory.</summary>
    NoUpgrades,

    /// <summary>Every race as the average one so far.</summary>
    AsSoFar
}

/// <summary>
/// Where the balance goes if the rest of the season runs one way.
/// <see cref="Balances"/> starts with today's and has one more per race left;
/// <see cref="EmptyInRound"/> is the round that would use up the money.
/// </summary>
public sealed record FinanceForecastSnapshot(
    FinanceForecastKind Kind,
    int? FirstPosition,
    int? SecondPosition,
    IReadOnlyList<int> Balances,
    int? EmptyInRound);

/// <summary>Something to spend on now; <see cref="Leaves"/> is below zero when the team can't pay for it.</summary>
public sealed record PurchaseSnapshot(string Name, int Cost, int Leaves);

/// <summary>A sponsor's payment; <see cref="PaidRound"/> is the race that earned it.</summary>
public sealed record SponsorIncomeSnapshot(string Name, int Amount, int MinimumPosition, bool Paid, int? PaidRound);

/// <summary>
/// What the season can still bring in. <see cref="BonusPaid"/> is null until
/// the board has reviewed the season; <see cref="Position"/> is the target
/// before that and the final place after it.
/// </summary>
public sealed record IncomeToComeSnapshot(
    IReadOnlyList<SponsorIncomeSnapshot> Sponsors,
    int Target,
    int TargetBonus,
    int BonusPerPlace,
    int? BonusPaid,
    int Position,
    int NextFunding,
    int ChampionFunding,
    int FundingStep);

/// <summary>What a race costs the team before any income, and what one car earns in prize money.</summary>
public sealed record RaceMoneySnapshot(int Staff, int Operations, int Drivers, int Total, int PrizeForWin, int PrizeForTenth);

/// <summary>
/// The Finances screen: recent money, the balance after each round so far
/// (<see cref="BalanceByRound"/> starts with the balance before the first
/// race and ends with today's) and what may happen to it.
/// </summary>
public sealed record FinanceOutlookSnapshot(
    int Balance,
    int OpeningBalance,
    IReadOnlyList<int> BalanceByRound,
    IReadOnlyList<FinanceForecastSnapshot> Forecasts,
    IReadOnlyList<FinanceEntrySnapshot> Recent,
    RaceMoneySnapshot Race,
    IReadOnlyList<PurchaseSnapshot> Purchases,
    IncomeToComeSnapshot ToCome);

/// <summary>Reads the season's money out of the team's transactions and looks ahead with the game's own prices.</summary>
public static class FinanceOutlook
{
    private const int RecentEntries = 10;
    private const int PurchaseRows = 4;

    /// <summary>The finishes the forecast shows before a race has been run: the best, the middle and the back.</summary>
    private static readonly (int First, int Second)[] ExampleFinishes = { (1, 2), (6, 8), (15, 17) };

    private static readonly Regex Weekend = new(@"race weekend (\d+)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>A transaction with the last race run before it (0 before the first) and the balance it left.</summary>
    private sealed record Entry(FinancialTransaction Transaction, int Round, int Balance)
    {
        public int Amount => Signed(Transaction);
    }

    public static FinanceSeasonSnapshot Season(Team team, Season? season)
    {
        (_, IReadOnlyList<Entry> entries) = Ledger(team, season);
        int races = season?.Calendar.Count ?? SeasonCalendar.Circuits.Count;
        int run = RacesRun(season);
        bool due = CostsDue(season);
        // Categories with a fixed place on the screen come first, used or not.
        var totals = new[]
            {
                FinanceRules.PrizeCategory, FinanceRules.SponsorCategory, FinanceRules.ResearchCategory, FinanceRules.StaffCategory,
                FinanceRules.OperationsCategory, FinanceRules.SalaryCategory, FinanceRules.FacilityCategory
            }
            .Concat(entries.Select(entry => entry.Transaction.Category))
            .Distinct()
            .Select(category => (Category: category, Net: entries.Where(entry => entry.Transaction.Category == category).Sum(entry => entry.Amount) -
                (!due ? 0
                    : category == FinanceRules.StaffCategory ? StaffRules.Wages(team)
                    : category == FinanceRules.OperationsCategory ? StaffRules.RaceOperationsCost(team)
                    : 0)))
            .ToArray();
        int divisor = Math.Max(1, run);
        int net = totals.Sum(item => item.Net) / divisor;
        int balance = (team.Finances?.Balance ?? team.Budget) - (due ? StaffRules.Wages(team) + StaffRules.RaceOperationsCost(team) : 0);
        return new FinanceSeasonSnapshot(
            run,
            races,
            net,
            run == 0 || net >= 0 ? null : Math.Max(0, balance / -net),
            totals
                .Select(item => new FinanceCategorySnapshot(item.Category, Math.Max(0, item.Net) / divisor, Math.Max(0, -item.Net) / divisor))
                .ToArray(),
            due ? run : null);
    }

    /// <param name="calendar">The season in progress, or the preview before it.</param>
    /// <param name="wanted">The upgrades the team asks for, the most wanted first.</param>
    /// <param name="target">The constructors' place the board wants.</param>
    public static FinanceOutlookSnapshot Build(
        Team team,
        Season? season,
        CalendarSnapshot calendar,
        IReadOnlyList<UpgradeSuggestionSnapshot> wanted,
        int target)
    {
        (FinancialTransaction? opening, IReadOnlyList<Entry> entries) = Ledger(team, season);
        int balance = team.Finances?.Balance ?? team.Budget;
        int openingBalance = balance - entries.Sum(entry => entry.Amount);
        int run = RacesRun(season);
        int[] byRound = Enumerable.Range(0, run + 1)
            .Select(round => entries.LastOrDefault(entry => entry.Round <= round)?.Balance ?? openingBalance)
            .ToArray();
        SeasonReview? review = season?.Review;
        int position = review?.ConstructorsPosition ?? target;
        return new FinanceOutlookSnapshot(
            balance,
            openingBalance,
            byRound,
            Forecasts(team, season, entries, balance, calendar.Rows.Count),
            Recent(opening, entries, calendar),
            new RaceMoneySnapshot(
                StaffRules.Wages(team),
                StaffRules.RaceOperationsCost(team),
                Salaries(team),
                StaffRules.RacingCost(team),
                FinanceRules.PrizeMoney(1),
                FinanceRules.PrizeMoney(10)),
            Purchases(team, balance, wanted),
            new IncomeToComeSnapshot(
                (team.Sponsors ?? Array.Empty<SponsorAgreement>())
                    .Select(sponsor => new SponsorIncomeSnapshot(
                        sponsor.Name,
                        sponsor.PaymentAmount,
                        sponsor.MinimumPosition,
                        sponsor.Paid,
                        entries.FirstOrDefault(entry =>
                            entry.Transaction.Category == FinanceRules.SponsorCategory &&
                            entry.Transaction.Description.StartsWith(sponsor.Name, StringComparison.Ordinal))?.Round))
                    .ToArray(),
                target,
                CareerRules.TargetBonus,
                CareerRules.BonusPerPlace,
                review?.SponsorBonus,
                position,
                CareerRules.SeasonFunding(position),
                CareerRules.ChampionFunding,
                CareerRules.FundingStep));
    }

    // ---- The past --------------------------------------------------------

    /// <summary>
    /// The season's transactions after the money it opened with. A race's own
    /// money starts with the drivers' salaries; its running costs are booked
    /// later and name their weekend.
    /// </summary>
    private static (FinancialTransaction? Opening, IReadOnlyList<Entry> Entries) Ledger(Team team, Season? season)
    {
        IReadOnlyList<FinancialTransaction> all = team.Finances?.Transactions ?? Array.Empty<FinancialTransaction>();
        int opening = -1;
        for (int index = 0; index < all.Count; index++)
        {
            if (all[index].Category is FinanceRules.StartingCategory or FinanceRules.FundingCategory)
            {
                opening = index;
            }
        }

        FinancialTransaction[] own = all.Skip(opening + 1).ToArray();
        int balance = (team.Finances?.Balance ?? team.Budget) - own.Sum(Signed);
        int round = 0;
        var entries = new List<Entry>();
        foreach (FinancialTransaction transaction in own)
        {
            if (transaction.Category == FinanceRules.SalaryCategory && season is not null)
            {
                int index = season.Calendar.TakeWhile(item => !transaction.Description.Contains(item.Id.ToString(), StringComparison.Ordinal)).Count();
                round = index < season.Calendar.Count ? index + 1 : round;
            }

            balance += Signed(transaction);
            entries.Add(new Entry(transaction, round, balance));
        }

        return (opening < 0 ? null : all[opening], entries);
    }

    private static int Signed(FinancialTransaction transaction) =>
        transaction.Kind == TransactionKind.Income ? transaction.Amount : -transaction.Amount;

    private static int RacesRun(Season? season) => season?.Calendar.Count(item => item.RaceCompleted) ?? 0;

    /// <summary>True between a race and the move to the next round. Nothing follows the last race, so its costs are never booked.</summary>
    private static bool CostsDue(Season? season) =>
        season is not null &&
        season.CurrentEventIndex < season.Calendar.Count - 1 &&
        season.Calendar[season.CurrentEventIndex].RaceCompleted;

    /// <summary>The newest money first, with both drivers' pay for a race on one line.</summary>
    private static IReadOnlyList<FinanceEntrySnapshot> Recent(
        FinancialTransaction? opening,
        IReadOnlyList<Entry> entries,
        CalendarSnapshot calendar)
    {
        CalendarRow? Row(int round) => round >= 1 && round <= calendar.Rows.Count ? calendar.Rows[round - 1] : null;
        var recent = new List<FinanceEntrySnapshot>();
        if (opening is not null)
        {
            recent.Add(new FinanceEntrySnapshot(null, opening.Description, Signed(opening)));
        }

        int paidRound = 0;
        foreach (Entry entry in entries)
        {
            FinancialTransaction transaction = entry.Transaction;
            Match weekend = Weekend.Match(transaction.Description);
            CalendarRow? row = weekend.Success
                ? Row(int.Parse(weekend.Groups[1].Value, CultureInfo.InvariantCulture))
                : Row(entry.Round);
            string? text = transaction.Category switch
            {
                FinanceRules.StaffCategory when weekend.Success => "staff costs",
                FinanceRules.OperationsCategory when weekend.Success => "race operations",
                FinanceRules.SalaryCategory => "drivers' pay",
                FinanceRules.PrizeCategory => "prize money" +
                    (row is { PlayerFinishes.Count: > 0 } ? ", " + string.Join(" and ", row.PlayerFinishes) : string.Empty),
                _ => null
            };
            if (text is null || row is null)
            {
                recent.Add(new FinanceEntrySnapshot(null, transaction.Description, entry.Amount));
            }
            else if (transaction.Category == FinanceRules.SalaryCategory && paidRound == row.Round)
            {
                recent[^1] = recent[^1] with { Amount = recent[^1].Amount + entry.Amount };
            }
            else
            {
                recent.Add(new FinanceEntrySnapshot($"R{row.Round} {row.Code}", text, entry.Amount));
                paidRound = transaction.Category == FinanceRules.SalaryCategory ? row.Round : paidRound;
            }
        }

        return recent.TakeLast(RecentEntries).Reverse().ToArray();
    }

    // ---- What may come ---------------------------------------------------

    private static IReadOnlyList<FinanceForecastSnapshot> Forecasts(
        Team team,
        Season? season,
        IReadOnlyList<Entry> entries,
        int balance,
        int races)
    {
        int run = RacesRun(season);
        if (run >= races)
        {
            return Array.Empty<FinanceForecastSnapshot>();
        }

        int running = StaffRules.Wages(team) + StaffRules.RaceOperationsCost(team);
        int due = CostsDue(season) ? running : 0;
        FinanceForecastSnapshot Forecast(FinanceForecastKind kind, int? first, int? second, Func<int, int> raceNet)
        {
            var balances = new List<int> { balance };
            int next = balance - due;
            for (int round = run + 1; round <= races; round++)
            {
                next += raceNet(round);
                balances.Add(next);
            }

            int empty = balances.FindIndex(1, value => value <= 0);
            return new FinanceForecastSnapshot(kind, first, second, balances, empty < 0 ? null : run + empty);
        }

        // As the game books it: nothing follows the last race, so it has no running costs.
        int Racing(int round) => Salaries(team) + (round < races ? running : 0);
        if (run == 0)
        {
            return ExampleFinishes
                .Select(pair => Forecast(
                    FinanceForecastKind.SameFinishes,
                    pair.First,
                    pair.Second,
                    round => FinanceRules.PrizeMoney(pair.First) + FinanceRules.PrizeMoney(pair.Second) - Racing(round)))
                .ToArray();
        }

        int prize = entries.Where(entry => entry.Transaction.Category == FinanceRules.PrizeCategory).Sum(entry => entry.Amount) / run;
        int net = Season(team, season).Net;
        return new[]
        {
            Forecast(FinanceForecastKind.NoUpgrades, null, null, round => prize - Racing(round)),
            Forecast(FinanceForecastKind.AsSoFar, null, null, _ => net)
        };
    }

    /// <summary>The next level of each facility, then the parts the team wants most.</summary>
    private static IReadOnlyList<PurchaseSnapshot> Purchases(Team team, int balance, IReadOnlyList<UpgradeSuggestionSnapshot> wanted) =>
        team.Facilities
            .Where(facility => FacilityRules.UpgradeCost(facility.Level) > 0)
            .Select(facility => (Name: $"{facility.Name} level {facility.Level + 1}", Cost: FacilityRules.UpgradeCost(facility.Level)))
            .Concat(wanted
                .Where(item => !item.Building && item.BlockReason is null)
                .Select(item => (Name: $"{item.PartName} {item.SpecId}", item.Cost))
                .Distinct())
            .Take(PurchaseRows)
            .Select(item => new PurchaseSnapshot(item.Name, item.Cost, balance - item.Cost))
            .ToArray();

    private static int Salaries(Team team) => DriverContractRules.GetContracts(team).Sum(contract => contract.SalaryPerRace);
}
