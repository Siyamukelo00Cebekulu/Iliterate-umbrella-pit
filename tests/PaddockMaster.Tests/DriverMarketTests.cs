using PaddockMaster.Core;

namespace PaddockMaster.Tests;

public sealed class DriverMarketTests
{
    [Fact]
    public void SameSeedCreatesTheSameAvailableDriverMarket()
    {
        GameSession first = CreateManagementSession();
        GameSession second = CreateManagementSession();

        Assert.Equal(
            first.GetSnapshot().DriverMarket,
            second.GetSnapshot().DriverMarket);
    }

    [Fact]
    public void ReleasingAndSigningDriversUpdatesLineupMarketAndFinances()
    {
        GameSession session = CreateManagementSession();
        GameSnapshot before = session.GetSnapshot();
        DriverContractSnapshot released = before.Team!.DriverContracts!.First();
        DriverMarketSnapshot candidate = before.DriverMarket!.First();
        int expectedReleaseFee = released.ReleaseFee;
        int startingBalance = before.Team.Budget;

        CommandResult release = session.Execute(
            new ReleaseDriverCommand(released.DriverId));

        Assert.True(release.Succeeded);
        Assert.Contains(release.Events, gameEvent => gameEvent is DriverReleasedEvent);
        Assert.Single(session.GetSnapshot().Team!.Drivers);
        Assert.Equal(startingBalance - expectedReleaseFee, session.State.PlayerTeam!.Budget);
        Assert.Contains(
            session.GetSnapshot().DriverMarket!,
            driver => driver.Id == released.DriverId);

        CommandResult sign = session.Execute(
            new SignDriverCommand(candidate.Id, candidate.SuggestedSalaryPerRace, 4));

        Assert.True(sign.Succeeded);
        Assert.Contains(sign.Events, gameEvent => gameEvent is DriverSignedEvent);
        Assert.Contains(session.State.PlayerTeam!.Drivers, driver => driver.Id == candidate.Id);
        Assert.DoesNotContain(
            session.GetSnapshot().DriverMarket!,
            driver => driver.Id == candidate.Id);
        Assert.Contains(
            session.GetSnapshot().Team!.DriverContracts!,
            contract => contract.DriverId == candidate.Id &&
                contract.SalaryPerRace == candidate.SuggestedSalaryPerRace &&
                contract.RacesRemaining == 4);
    }

    [Fact]
    public void SigningRejectsUnaffordableAndOverlongContracts()
    {
        GameSession session = CreateManagementSession();
        DriverMarketSnapshot candidate = session.GetSnapshot().DriverMarket!.First();
        int originalDriverCount = session.State.PlayerTeam!.Drivers.Count;

        CommandResult unaffordable = session.Execute(new SignDriverCommand(
            candidate.Id,
            int.MaxValue,
            SeasonEngine.EventCount));
        CommandResult overlong = session.Execute(new SignDriverCommand(
            candidate.Id,
            candidate.SuggestedSalaryPerRace,
            SeasonEngine.EventCount + 1));

        Assert.False(unaffordable.Succeeded);
        Assert.False(overlong.Succeeded);
        Assert.Equal(originalDriverCount, session.State.PlayerTeam!.Drivers.Count);
        Assert.Contains(
            session.GetSnapshot().DriverMarket!,
            driver => driver.Id == candidate.Id);
    }

    [Fact]
    public void ContractAndMarketStatePersistThroughSaveAndLoad()
    {
        GameSession session = CreateManagementSession();
        DriverMarketSnapshot candidate = session.GetSnapshot().DriverMarket!.First();
        Assert.True(session.Execute(new ReleaseDriverCommand(
            session.GetSnapshot().Team!.DriverContracts!.First().DriverId)).Succeeded);
        Assert.True(session.Execute(new SignDriverCommand(
            candidate.Id,
            candidate.SuggestedSalaryPerRace,
            3)).Succeeded);

        string path = Path.Combine(
            Path.GetTempPath(),
            $"paddock-driver-market-{Guid.NewGuid():N}.json");
        try
        {
            GameStore.Save(path, session.State);
            GameSession restored = GameStore.Restore(path, CreateNamePools());

            Assert.Equal(
                session.GetSnapshot().Team!.DriverContracts,
                restored.GetSnapshot().Team!.DriverContracts);
            Assert.Equal(
                session.GetSnapshot().DriverMarket,
                restored.GetSnapshot().DriverMarket);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void SalariesAreChargedAtRaceCompletionAndExpiredDriversReturnToMarket()
    {
        GameSession session = CreateManagementSession();
        Assert.True(session.Execute(new StartSeasonCommand(12, 20)).Succeeded);
        Assert.True(session.Execute(
            new AdvancePhaseCommand(GamePhase.Management)).Succeeded);

        DriverContractSnapshot outgoing = session.GetSnapshot()
            .Team!.DriverContracts!.First();
        Assert.True(session.Execute(
            new ReleaseDriverCommand(outgoing.DriverId)).Succeeded);
        DriverMarketSnapshot shortTermDriver = session.GetSnapshot()
            .DriverMarket!.First(driver => driver.Id != outgoing.DriverId);
        Assert.True(session.Execute(new SignDriverCommand(
            shortTermDriver.Id,
            shortTermDriver.SuggestedSalaryPerRace,
            1)).Succeeded);
        Assert.True(session.Execute(
            new AdvancePhaseCommand(GamePhase.RaceWeekend)).Succeeded);

        CommandResult completedRace = session.Execute(
            new CompleteCurrentSeasonRaceCommand());

        Assert.True(completedRace.Succeeded);
        Assert.Contains(
            session.State.PlayerTeam!.Finances!.Transactions,
            transaction => transaction.Category == "Driver salary" &&
                transaction.Description.Contains(shortTermDriver.Name, StringComparison.Ordinal));
        Assert.Equal(
            2,
            session.State.PlayerTeam.Finances.Transactions.Count(
                transaction => transaction.Category == "Driver salary"));
        Assert.Contains(
            completedRace.Events,
            gameEvent => gameEvent is DriverContractExpiredEvent expired &&
                expired.DriverId == shortTermDriver.Id);
        Assert.DoesNotContain(
            session.State.PlayerTeam.Drivers,
            driver => driver.Id == shortTermDriver.Id);
        Assert.Contains(
            session.State.AvailableDrivers!,
            driver => driver.Id == shortTermDriver.Id);
        Assert.Contains(
            session.State.Season!.DriverStandings,
            standing => standing.Name == shortTermDriver.Name);
        Assert.Contains(
            session.State.Season.Calendar[0].Results!,
            result => result.DriverName == shortTermDriver.Name);

        Assert.False(session.Execute(
            new AdvanceToNextSeasonEventCommand()).Succeeded);
        Assert.True(session.Execute(
            new AdvancePhaseCommand(GamePhase.Management)).Succeeded);
        DriverMarketSnapshot replacement = session.GetSnapshot()
            .DriverMarket!.First(driver => driver.Id == shortTermDriver.Id);
        Assert.True(session.Execute(new SignDriverCommand(
            replacement.Id,
            replacement.SuggestedSalaryPerRace,
            9)).Succeeded);
        Assert.True(session.Execute(
            new AdvancePhaseCommand(GamePhase.BetweenRaces)).Succeeded);
        Assert.True(session.Execute(
            new AdvanceToNextSeasonEventCommand()).Succeeded);
    }

    [Fact]
    public void CannotStartOrEnterRaceWeekendWithAnInvalidLineup()
    {
        GameSession session = CreateManagementSession();
        DriverContractSnapshot released = session.GetSnapshot()
            .Team!.DriverContracts!.First();
        Assert.True(session.Execute(
            new ReleaseDriverCommand(released.DriverId)).Succeeded);

        Assert.False(session.Execute(new StartSeasonCommand()).Succeeded);

        DriverMarketSnapshot replacement = session.GetSnapshot()
            .DriverMarket!.First();
        Assert.True(session.Execute(new SignDriverCommand(
            replacement.Id,
            replacement.SuggestedSalaryPerRace,
            SeasonEngine.EventCount)).Succeeded);
        Assert.True(session.Execute(new StartSeasonCommand()).Succeeded);
        Assert.True(session.Execute(
            new AdvancePhaseCommand(GamePhase.Management)).Succeeded);
        DriverContractSnapshot remaining = session.GetSnapshot()
            .Team!.DriverContracts!.First();
        Assert.True(session.Execute(
            new ReleaseDriverCommand(remaining.DriverId)).Succeeded);

        CommandResult enterRace = session.Execute(
            new AdvancePhaseCommand(GamePhase.RaceWeekend));
        Assert.False(enterRace.Succeeded);
        CommandResult continueSeason = session.Execute(
            new AdvancePhaseCommand(GamePhase.BetweenRaces));
        Assert.False(continueSeason.Succeeded);
        Assert.False(session.Execute(
            new CompleteCurrentSeasonRaceCommand()).Succeeded);
    }

    private static GameSession CreateManagementSession()
    {
        GameSession session = GameSession.Create(2026, CreateNamePools());
        Assert.True(session.Execute(new CreateTeamCommand("Northstar")).Succeeded);
        Assert.True(session.Execute(
            new AdvancePhaseCommand(GamePhase.Management)).Succeeded);
        return session;
    }

    private static NamePools CreateNamePools()
    {
        return new NamePools(
            Enumerable.Range(1, 12).Select(index => $"Team {index}").ToArray(),
            Enumerable.Range(1, 20).Select(index => $"Driver {index}").ToArray(),
            Enumerable.Range(1, 4).Select(index => $"Staff {index}").ToArray());
    }
}
