using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Cli.Screens;
using PaddockMaster.Cli.Title;
using PaddockMaster.Core;
using Spectre.Console;
using Spectre.Console.Testing;

namespace PaddockMaster.Tests;

/// <summary>The Finances tab in a large window (design boards 43 and 44) and the figures Core gives it.</summary>
public sealed class FinancesViewTests
{
    // ---- The season so far -----------------------------------------------

    [Fact]
    public void ARacesRunningCostsCountAsSoonAsItHasBeenRun()
    {
        GameSession session = CreateSeason();
        Assert.Equal((0, 0), (Season(session).RacesRun, Season(session).Net));

        Run(session, new CompleteCurrentSeasonRaceCommand());
        FinanceSeasonSnapshot before = Season(session);
        Assert.Equal(1, before.CostsDueRound);
        Run(session, new AdvanceToNextSeasonEventCommand());
        FinanceSeasonSnapshot after = Season(session);

        // The average doesn't look better just because the bill comes later.
        Assert.Null(after.CostsDueRound);
        Assert.Equal(after.Net, before.Net);
        Assert.Equal(after.RacesCovered, before.RacesCovered);
        Assert.Equal(after.Lines, before.Lines);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(4)]
    public void TheMoneyLastsAsManyRacesAsItReallyPaysFor(int races)
    {
        GameSession session = CreateSeason();
        Run(session, new StartPartProjectCommand(CarPart.PowerUnit, "v2a"));
        Race(session);
        Team team = session.State.PlayerTeam!;
        int loss = -Season(session).Net;
        Assert.True(loss > 0);

        FinanceSeasonSnapshot With(int balance) =>
            FinanceOutlook.Season(team with { Budget = balance, Finances = team.Finances! with { Balance = balance } }, session.State.Season);

        Assert.Equal(races, With(loss * races).RacesCovered);
        Assert.Equal(races, With(loss * (races + 1) - 1).RacesCovered);
    }

    [Fact]
    public void ANewSeasonStartsItsOwnAverages()
    {
        GameSession session = CreateSeason();
        FinishSeason(session);
        FinanceSeasonSnapshot first = Season(session);
        Assert.Equal(first.Races, first.RacesRun);
        int balance = session.State.PlayerTeam!.Budget;
        Run(session, new StartNextSeasonCommand());

        FinanceSeasonSnapshot winter = Season(session);
        FinanceOutlookSnapshot money = session.GetFinanceOutlook();
        Assert.Equal((0, 0), (winter.RacesRun, winter.Net));
        // The funding is what the season opens with, not something it earned.
        Assert.True(money.OpeningBalance > balance);
        Assert.Equal(money.Balance, money.OpeningBalance);
        Assert.Equal("Season 2 funding", Assert.Single(money.Recent).Text);

        SignMissingDrivers(session);
        Run(session, new StartSeasonCommand());
        int opened = session.State.PlayerTeam!.Budget;
        Race(session);
        Assert.Equal(1, Season(session).RacesRun);
        Assert.Equal(session.State.PlayerTeam!.Budget - session.GetFinanceOutlook().OpeningBalance, Season(session).Net);
        Assert.Equal(session.State.PlayerTeam!.Budget, session.GetFinanceOutlook().BalanceByRound[^1]);
        Assert.Equal(opened, session.GetFinanceOutlook().BalanceByRound[0]);
    }

    [Fact]
    public void ARefundLowersTheCostItCameFrom()
    {
        GameSession session = CreateSeason();
        Team team = Booked(
            session.State.PlayerTeam!,
            (TransactionKind.Expense, 500_000, FinanceRules.ResearchCategory, "Floor v2a development"),
            (TransactionKind.Income, 200_000, FinanceRules.ResearchCategory, "Refund: failed floor v2a"));

        FinanceCategorySnapshot line = FinanceOutlook.Season(team, session.State.Season).Lines
            .Single(item => item.Category == FinanceRules.ResearchCategory);

        Assert.Equal((0, 300_000), (line.Income, line.Expense));
    }

    [Fact]
    public void RecentMoneyNamesTheRaceAndPutsBothDriversOnOneLine()
    {
        GameSession session = CreateSeason();
        Race(session);
        Race(session);
        FinanceOutlookSnapshot money = session.GetFinanceOutlook();
        int pay = session.State.PlayerTeam!.DriverContracts!.Sum(contract => contract.SalaryPerRace);

        Assert.Equal(
            new[] { "R2 MNZ race operations", "R2 MNZ staff costs" },
            money.Recent.Take(2).Select(entry => $"{entry.Race} {entry.Text}"));
        Assert.Equal(-pay, money.Recent.Single(entry => entry is { Race: "R2 MNZ", Text: "drivers' pay" }).Amount);
        Assert.StartsWith("prize money, ", money.Recent.First(entry => entry.Race == "R1 SIL" && entry.Amount > 0 && entry.Text.StartsWith("prize", StringComparison.Ordinal)).Text);
        Assert.Equal(money.Balance, money.Recent.Sum(entry => entry.Amount));
        Assert.Equal("Initial team funding", money.Recent[^1].Text);
    }

    [Fact]
    public void TheBalanceIsKnownAfterEveryRound()
    {
        GameSession session = CreateSeason();
        Run(session, new StartPartProjectCommand(CarPart.Suspension, "v2a"));
        var seen = new List<int> { session.State.PlayerTeam!.Budget };
        for (int race = 0; race < 3; race++)
        {
            Race(session);
            seen.Add(session.State.PlayerTeam!.Budget);
        }

        FinanceOutlookSnapshot money = session.GetFinanceOutlook();
        Assert.Equal(10_000_000, money.OpeningBalance);
        Assert.Equal(seen, money.BalanceByRound);
    }

    // ---- Looking ahead ---------------------------------------------------

    [Fact]
    public void TheForecastBooksTheSameCostsAsTheGame()
    {
        GameSession session = CreateSeason();
        FinanceForecastSnapshot forecast = session.GetFinanceOutlook().Forecasts[0];
        Assert.Equal((FinanceForecastKind.SameFinishes, 1, 2), (forecast.Kind, forecast.FirstPosition, forecast.SecondPosition));
        int prize = FinanceRules.PrizeMoney(1) + FinanceRules.PrizeMoney(2);
        int start = session.State.PlayerTeam!.Budget;
        Race(session);
        Assert.Equal(CostsOf(session, 0), start + prize - forecast.Balances[1]);

        // Nothing follows the last race, so the game never books its running costs.
        while (Season(session).RacesRun < 9)
        {
            Race(session);
        }

        int booked = CostsOf(session, 0);
        int average = session.State.PlayerTeam!.Finances!.Transactions
            .Where(item => item.Category == FinanceRules.PrizeCategory)
            .Sum(item => item.Amount) / 9;
        IReadOnlyList<int> last = session.GetFinanceOutlook().Forecasts[0].Balances;
        Run(session, new CompleteCurrentSeasonRaceCommand());
        Assert.Equal(CostsOf(session, booked), last[0] + average - last[1]);
        Assert.Empty(session.GetFinanceOutlook().Forecasts);
    }

    [Fact]
    public void AfterARaceTheLinesFollowTheSeasonsOwnAverages()
    {
        GameSession session = CreateSeason();
        Race(session);
        Run(session, new CompleteCurrentSeasonRaceCommand());
        FinanceOutlookSnapshot due = session.GetFinanceOutlook();
        Run(session, new AdvanceToNextSeasonEventCommand());
        FinanceOutlookSnapshot paid = session.GetFinanceOutlook();

        Assert.Equal(new[] { FinanceForecastKind.NoUpgrades, FinanceForecastKind.AsSoFar }, paid.Forecasts.Select(line => line.Kind));
        Assert.All(paid.Forecasts, line => Assert.Equal(9, line.Balances.Count));
        Assert.Equal(paid.Balance + 8 * Season(session).Net, paid.Forecasts[1].Balances[^1]);
        // Costs still to be paid are in the forecast before they are booked.
        Assert.Equal(paid.Forecasts.Select(line => line.Balances[^1]), due.Forecasts.Select(line => line.Balances[^1]));
    }

    [Fact]
    public void AForecastSaysWhenTheMoneyIsGone()
    {
        GameSession session = CreateSeason();
        Team poor = Booked(session.State.PlayerTeam!, (TransactionKind.Expense, 9_000_000, FinanceRules.ResearchCategory, "Everything"));
        FinanceOutlookSnapshot money = Outlook(session, poor);

        Assert.Null(money.Forecasts[0].EmptyInRound);
        int round = Assert.IsType<int>(money.Forecasts[2].EmptyInRound);
        Assert.True(money.Forecasts[2].Balances[round] <= 0);
        Assert.True(money.Forecasts[2].Balances[round - 1] > 0);
    }

    [Fact]
    public void WhatTheBalanceBuysCostsAndLeavesExactlyThat()
    {
        GameSession session = CreateSeason();
        IReadOnlyList<PurchaseSnapshot> buys = session.GetFinanceOutlook().Purchases;
        Assert.Equal(new[] { "Factory level 2", "Wind Tunnel level 2" }, buys.Take(2).Select(item => item.Name));
        Assert.Equal(4, buys.Count);

        Run(session, new UpgradeFacilityCommand("Factory"));
        Assert.Equal(buys[0].Leaves, session.State.PlayerTeam!.Budget);
        Assert.Equal("Factory level 3", session.GetFinanceOutlook().Purchases[0].Name);

        PurchaseSnapshot part = session.GetFinanceOutlook().Purchases[2];
        CarPart kind = CarDevelopment.AllParts.Single(item => part.Name.StartsWith(CarDevelopment.PartName(item) + " ", StringComparison.Ordinal));
        Run(session, new StartPartProjectCommand(kind, part.Name.Split(' ')[^1]));
        Assert.Equal(part.Leaves, session.State.PlayerTeam!.Budget);
    }

    [Fact]
    public void MoneyStillToComeFollowsTheBoardAndTheSponsor()
    {
        GameSession session = CreateSeason();
        Race(session);
        Team team = session.State.PlayerTeam!;
        IncomeToComeSnapshot open = Outlook(session, team with { Sponsors = team.Sponsors!.Select(item => item with { Paid = false }).ToArray() }).ToCome;
        Assert.Equal((6, 1_000_000, 250_000), (open.Target, open.TargetBonus, open.BonusPerPlace));
        Assert.Equal((6, CareerRules.SeasonFunding(6)), (open.Position, open.NextFunding));
        Assert.Null(open.BonusPaid);
        Assert.False(open.Sponsors[0].Paid);

        SponsorAgreement sponsor = team.Sponsors![0];
        Team paid = Booked(
            team with { Sponsors = new[] { sponsor with { Paid = true } } },
            (TransactionKind.Income, sponsor.PaymentAmount, FinanceRules.SponsorCategory, $"{sponsor.Name} objective payment"));
        SponsorIncomeSnapshot done = Outlook(session, paid).ToCome.Sponsors[0];
        Assert.Equal((true, 1), (done.Paid, done.PaidRound));

        FinishSeason(session);
        SeasonReview review = session.State.Season!.Review!;
        IncomeToComeSnapshot over = session.GetFinanceOutlook().ToCome;
        Assert.Equal((review.SponsorBonus, review.ConstructorsPosition, review.NextSeasonFunding), (over.BonusPaid, over.Position, over.NextFunding));
    }

    // ---- The screen ------------------------------------------------------

    [Fact]
    public void BeforeTheFirstRaceTheWindowShowsWhatEachRaceWillAdd()
    {
        GameSession session = CreateSeason();
        Run(session, new StartPartProjectCommand(CarPart.PowerUnit, "v2a"));
        string text = string.Join('\n', Frame(session, 160, 51));

        Assert.All(
            new[]
            {
                "RACES RUN 0 of 10", "NET A RACE --", "for a top 6", "BOARD TARGET P6", "SO FAR totals", "- 900 000", "Drivers' pay",
                "Your starting budget is left out.", "RECENT newest first", "Initial team funding", "+ 10 000 000", "COMING UP",
                "Prize money for each car: a win", "+ 450 000", "Two cars in tenth earn 522k", "BALANCE BY ROUND", "P1 and P2", "P6 and P8",
                "P15 and P17", "Both cars finishing the same every round", "WHAT THE BALANCE BUYS", "Factory level 2", "LEAVES YOU",
                "MONEY STILL TO COME", "Season target met, P6", "Each place above P6", "No races yet"
            },
            expected => Assert.Contains(expected, text));
        Assert.Contains(Frame(session, 160, 51), line => line.Contains("now") && line.Contains("R1 ") && line.Contains("R10"));
        Assert.DoesNotContain("[/]", text);
    }

    [Fact]
    public void DuringTheSeasonTheWindowShowsAveragesAndWhereTheyLead()
    {
        GameSession session = CreateSeason();
        for (int race = 0; race < 4; race++)
        {
            Race(session);
        }

        string[] frame = Frame(session, 160, 51);
        string text = string.Join('\n', frame);

        Assert.All(
            new[]
            {
                "RACES RUN 4 of 10", "PER RACE average", "R4 SUZ race operations", "no more upgrades", "as so far",
                "Solid is what happened.", "races with no prize money."
            },
            expected => Assert.Contains(expected, text));
        Assert.DoesNotContain("COMING UP", text);
        Assert.Contains(frame, line => line[60..].Contains("start") && line[60..].Contains("R3") && line[60..].Contains("now") && !line[60..].Contains("R4"));

        Run(session, new CompleteCurrentSeasonRaceCommand());
        Assert.Contains("With R5's running costs, paid before the next race.", string.Join('\n', Frame(session, 160, 51)));
    }

    [Fact]
    public void AFinishedSeasonHasNoLinesAhead()
    {
        GameSession session = CreateSeason();
        FinishSeason(session);
        string text = string.Join('\n', Frame(session, 160, 51));

        Assert.Contains("RACES RUN 10 of 10", text);
        Assert.Contains("The whole season, race by race.", text);
        Assert.Contains($"Next season, for P{session.State.Season!.Review!.ConstructorsPosition}", text);
        Assert.DoesNotContain("as so far", text);
        Assert.DoesNotContain("Each place above", text);
    }

    [Fact]
    public void ATeamWithoutMoneyIsToldSo()
    {
        GameSession session = CreateSeason();
        Team poor = Booked(session.State.PlayerTeam!, (TransactionKind.Expense, 9_500_000, FinanceRules.ResearchCategory, "Everything"));
        string text = string.Join('\n', new FinancesView(new Theme())
            .Body(Snapshot(session, poor), Outlook(session, poor), 156, 43)
            .Select(Plain));

        Assert.Contains("too much", text);
        Assert.Contains("Nothing left by R", text);
    }

    public static TheoryData<int, int> Sizes => new()
    {
        { 80, 24 }, { 80, 50 }, { 107, 32 }, { 108, 28 }, { 108, 32 }, { 109, 34 }, { 126, 44 }, { 130, 36 }, { 159, 51 }, { 160, 30 }, { 160, 40 },
        { 160, 50 }, { 160, 51 }, { 160, 61 }, { 200, 60 }
    };

    [Theory]
    [MemberData(nameof(Sizes))]
    public void EveryStageOfTheSeasonFitsEveryWindow(int width, int height)
    {
        GameSession session = CreateSeason();
        void Check()
        {
            string[] frame = Frame(session, width, height);
            Assert.Equal(height - 1, frame.Length);
            Assert.All(frame, line => Assert.Equal(width, line.Length));
            Assert.EndsWith(".", frame[^3].Trim('║', ' '));
            // Nothing is cut off at the bottom: as many boxes are closed as opened.
            string text = string.Concat(frame);
            Assert.Equal(text.Count(character => character == '┌'), text.Count(character => character == '└'));
        }

        Check();
        Run(session, new StartPartProjectCommand(CarPart.Suspension, "v2a"));
        Check();
        Run(session, new CompleteCurrentSeasonRaceCommand());
        Check();
        Run(session, new AdvanceToNextSeasonEventCommand());
        Race(session);
        Check();
        FinishSeason(session);
        Check();
    }

    [Fact]
    public void WithoutUnicodeTheChartUsesPlainCharacters()
    {
        GameSession session = CreateSeason();
        Race(session);
        IReadOnlyList<string> lines = new FinancesView(new Theme(noColor: true, ascii: true))
            .Body(session.GetSnapshot(), session.GetFinanceOutlook(), 156, 43);
        string text = string.Join('\n', lines.Select(Plain));

        Assert.All(text, character => Assert.InRange(character, '\n', '~'));
        Assert.Contains("ooo", text);
        Assert.Contains("###", text);
    }

    // ---- Helpers ---------------------------------------------------------

    private static FinanceSeasonSnapshot Season(GameSession session) => session.GetSnapshot().Team!.Finances!.Season!;

    /// <summary>Salaries, staff costs and race operations paid so far, less what was <paramref name="counted"/> before.</summary>
    private static int CostsOf(GameSession session, int counted) =>
        session.State.PlayerTeam!.Finances!.Transactions
            .Where(item => item.Category is FinanceRules.SalaryCategory or FinanceRules.OperationsCategory ||
                item.Description.StartsWith("Staff costs", StringComparison.Ordinal))
            .Sum(item => item.Amount) - counted;

    private static FinanceOutlookSnapshot Outlook(GameSession session, Team team) => FinanceOutlook.Build(
        team,
        session.State.Season,
        SeasonCalendar.Build(session.State.Season, team.Name),
        session.GetCarProfile().Suggestions,
        session.State.Season!.ConstructorsTargetPosition);

    private static GameSnapshot Snapshot(GameSession session, Team team)
    {
        GameSnapshot snapshot = session.GetSnapshot();
        return snapshot with
        {
            Team = snapshot.Team! with
            {
                Budget = team.Budget,
                Finances = snapshot.Team.Finances! with { Balance = team.Budget, Season = FinanceOutlook.Season(team, session.State.Season) }
            }
        };
    }

    private static Team Booked(Team team, params (TransactionKind Kind, int Amount, string Category, string Description)[] items)
    {
        FinancialState finances = items.Aggregate(
            team.Finances!,
            (state, item) => FinanceRules.ApplyTransaction(state, item.Kind, item.Amount, item.Category, item.Description, Guid.Empty));
        return team with { Finances = finances, Budget = finances.Balance };
    }

    private static string[] Frame(GameSession session, int width, int height)
    {
        GameSnapshot snapshot = session.GetSnapshot();
        FinanceOutlookSnapshot money = session.GetFinanceOutlook();
        var console = new TestConsole().Width(width).Height(height);
        var screen = new ManagementScreen(console, new Escape(), new Theme(), () => snapshot, animate: false, sleep: _ => { });
        var view = new TeamViewRenderer(new Theme());
        screen.Browse(
            "Team view",
            0,
            0,
            (index, inner) => view.Body(snapshot, TeamTab.Finances, index, inner, screen.BodyRows, null, null, money),
            TeamViewRenderer.Hints(TeamTab.Finances),
            advice: index => TeamViewRenderer.Advice(snapshot, TeamTab.Finances, index));
        string output = console.Output.Replace("\r", string.Empty);
        int start = output.LastIndexOf('╔');
        return output[start..(output.IndexOf('╝', start) + 1)].Split('\n');
    }

    private static string Plain(string line) => string.IsNullOrWhiteSpace(line) ? line : Markup.Remove(line);

    private static void Race(GameSession session)
    {
        Run(session, new CompleteCurrentSeasonRaceCommand());
        Run(session, new AdvanceToNextSeasonEventCommand());
    }

    private static void FinishSeason(GameSession session)
    {
        while (session.State.Season!.Outcome == SeasonOutcome.InProgress)
        {
            Run(session, new CompleteCurrentSeasonRaceCommand());
            if (session.State.Season!.Outcome == SeasonOutcome.InProgress)
            {
                Run(session, new AdvanceToNextSeasonEventCommand());
            }
        }
    }

    private static void SignMissingDrivers(GameSession session)
    {
        while (session.State.PlayerTeam!.Drivers.Count < 2)
        {
            DriverMarketSnapshot driver = session.GetSnapshot().DriverMarket![^1];
            Run(session, new SignDriverCommand(driver.Id, driver.AskingSalaryPerRace, 1));
        }
    }

    private static void Run(GameSession session, GameCommand command)
    {
        CommandResult result = session.Execute(command);
        Assert.True(result.Succeeded, result.Error);
    }

    private static GameSession CreateSeason()
    {
        GameSession session = GameSession.Create(2026, new NamePools(
            Enumerable.Range(1, 12).Select(index => $"Team {index}").ToArray(),
            Enumerable.Range(1, 30).Select(index => $"Driver {index}").ToArray(),
            Enumerable.Range(1, 4).Select(index => $"Staff {index}").ToArray()));
        Run(session, new CreateTeamCommand("Northstar"));
        Run(session, new AdvancePhaseCommand(GamePhase.Management));
        Run(session, new StartSeasonCommand());
        return session;
    }

    private sealed class Escape : IKeyReader
    {
        private bool _read;

        public bool KeyAvailable => !_read;

        public ConsoleKeyInfo ReadKey()
        {
            _read = true;
            return new ConsoleKeyInfo('\0', ConsoleKey.Escape, false, false, false);
        }
    }
}
