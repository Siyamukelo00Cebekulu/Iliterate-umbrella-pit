using PaddockMaster.Core;
using System.Text.Json;

namespace PaddockMaster.Tests;

public sealed class FinanceTests
{
    [Fact]
    public void PrizeMoneyFallsWithPositionAndPaysEveryFinisher()
    {
        Assert.Equal(0, FinanceRules.PrizeMoney(0));
        Assert.Equal(450_000, FinanceRules.PrizeMoney(1));
        Assert.Equal(429_000, FinanceRules.PrizeMoney(2));
        Assert.Equal(51_000, FinanceRules.PrizeMoney(20));
        Assert.All(Enumerable.Range(1, 19), position =>
            Assert.True(FinanceRules.PrizeMoney(position) > FinanceRules.PrizeMoney(position + 1)));
        Assert.Equal(50_000, FinanceRules.PrizeMoney(40));
    }

    [Fact]
    public void IncomeAndExpenseUpdateBalanceAndHistory()
    {
        var state = new FinancialState(
            1_000,
            Array.Empty<FinancialTransaction>());
        state = FinanceRules.ApplyTransaction(
            state,
            TransactionKind.Income,
            250,
            "Sponsor",
            "Sponsor payment",
            Guid.NewGuid());
        state = FinanceRules.ApplyTransaction(
            state,
            TransactionKind.Expense,
            400,
            "Operations",
            "Race operations",
            Guid.NewGuid());

        Assert.Equal(850, state.Balance);
        Assert.Equal(2, state.Transactions.Count);
    }

    [Fact]
    public void RecurringCostsCanBeAppliedOnlyOncePerPeriod()
    {
        GameSession session = CreateSession();

        CommandResult first = session.Execute(
            new ApplyRecurringCostsCommand());
        CommandResult second = session.Execute(
            new ApplyRecurringCostsCommand());

        Assert.True(first.Succeeded);
        Assert.False(second.Succeeded);
        Team team = session.State.PlayerTeam!;
        int raceCost = (int)Math.Round(FinanceRules.RaceCost * StaffRules.EffectsOf(team).OperationsCostScale / 1_000d) * 1_000;
        Assert.Equal(
            10_000_000 - StaffRules.Wages(team) - raceCost,
            team.Finances!.Balance);
    }

    [Fact]
    public void RdInvestmentUsesFinancialHistoryAndBankruptcy()
    {
        GameSession session = CreateSession();

        CommandResult result = session.Execute(
            new AllocateRdCommand(100, 0, 0));

        Assert.True(result.Succeeded);
        Assert.Equal(
            9_500_000,
            session.State.PlayerTeam!.Finances!.Balance);
        Assert.Contains(
            session.State.PlayerTeam.Finances.Transactions,
            transaction => transaction.Category == "R&D");
    }

    [Fact]
    public void SponsorPaysWhenObjectiveIsMet()
    {
        GameSession session = CreateSession();
        var sponsor = session.State.PlayerTeam!.Sponsors![0];
        var team = session.State.PlayerTeam with
        {
            Sponsors = new[]
            {
                sponsor with
                {
                    ObjectiveMet = true
                }
            }
        };
        session = RestoreSessionWithTeam(session, team);

        CommandResult result = session.Execute(
            new ProcessSponsorPaymentsCommand());

        Assert.True(result.Succeeded);
        Assert.True(session.State.PlayerTeam!.Sponsors![0].Paid);
        Assert.Equal(
            10_750_000,
            session.State.PlayerTeam.Finances!.Balance);
    }

    [Fact]
    public void BankruptcyIsDetectedWhenBalanceIsNotPositive()
    {
        var state = new FinancialState(
            -1,
            Array.Empty<FinancialTransaction>());

        Assert.True(FinanceRules.IsBankrupt(state));
    }

    [Fact]
    public void FinanceAndSponsorsPersistThroughSaveLoad()
    {
        GameSession session = CreateSession();
        session.Execute(new ApplyRecurringCostsCommand());
        string path = Path.Combine(
            Path.GetTempPath(),
            $"paddock-finance-{Guid.NewGuid():N}.json");

        try
        {
            GameStore.Save(path, session.State);
            NamePools pools = CreatePools();
            GameSession restored = GameStore.Restore(path, pools);

            Assert.Equal(
                session.State.PlayerTeam!.Finances!.Balance,
                restored.State.PlayerTeam!.Finances!.Balance);
            Assert.Equal(
                session.State.PlayerTeam.Finances.Transactions.Count,
                restored.State.PlayerTeam.Finances.Transactions.Count);
            Assert.Single(restored.State.PlayerTeam.Sponsors!);
            Assert.Single(restored.State.PlayerTeam.Objectives!);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void SponsorIsWithheldUntilObjectiveIsMet()
    {
        GameSession session = CreateSession();
        SponsorAgreement sponsor =
            session.State.PlayerTeam!.Sponsors![0] with
            {
                ObjectiveMet = false
            };
        var team = session.State.PlayerTeam with
        {
            Sponsors = new[] { sponsor }
        };
        session = RestoreSessionWithTeam(session, team);

        CommandResult result = session.Execute(
            new ProcessSponsorPaymentsCommand());

        Assert.True(result.Succeeded);
        Assert.False(session.State.PlayerTeam!.Sponsors![0].Paid);
        Assert.Contains(
            session.Events,
            gameEvent => gameEvent is SponsorWithheldEvent);
    }

    private static GameSession CreateSession()
    {
        GameSession session = GameSession.Create(2026, CreatePools());
        Assert.True(session.Execute(
            new CreateTeamCommand("Northstar")).Succeeded);
        Assert.True(session.Execute(
            new AdvancePhaseCommand(GamePhase.Management)).Succeeded);
        return session;
    }

    private static GameSession RestoreSessionWithTeam(
        GameSession session,
        Team team)
    {
        GameState state = session.State with
        {
            PlayerTeam = team
        };
        string path = Path.Combine(
            Path.GetTempPath(),
            $"paddock-team-{Guid.NewGuid():N}.json");
        try
        {
            GameStore.Save(path, state);
            return GameStore.Restore(path, CreatePools());
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static NamePools CreatePools()
    {
        return new NamePools(
            Enumerable.Range(1, 12).Select(index => $"Team {index}").ToArray(),
            Enumerable.Range(1, 20).Select(index => $"Driver {index}").ToArray(),
            Enumerable.Range(1, 4).Select(index => $"Staff {index}").ToArray());
    }
}
