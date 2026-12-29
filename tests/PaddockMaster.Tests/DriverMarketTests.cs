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
            new SignDriverCommand(candidate.Id, candidate.SuggestedSalaryPerRace, 2));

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
                contract.SeasonsRemaining == 2 &&
                contract.RacesLeft == 2 * SeasonEngine.EventCount);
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
            1));
        CommandResult overlong = session.Execute(new SignDriverCommand(
            candidate.Id,
            candidate.SuggestedSalaryPerRace,
            CareerRules.MaxContractSeasons + 1));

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
    public void SalariesAreChargedAtRaceCompletionAndDealsRunToTheSeasonEnd()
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
        // A one-season deal runs to the end of the season, not one race.
        Assert.DoesNotContain(completedRace.Events, gameEvent => gameEvent is DriverContractExpiredEvent);
        Assert.Contains(
            session.State.PlayerTeam.Drivers,
            driver => driver.Id == shortTermDriver.Id);
        Assert.Equal(
            SeasonEngine.EventCount - 1,
            session.GetSnapshot().Team!.DriverContracts!.Single(contract => contract.DriverId == shortTermDriver.Id).RacesLeft);
        Assert.Contains(
            session.State.Season!.DriverStandings,
            standing => standing.Name == shortTermDriver.Name);
        Assert.Contains(
            session.State.Season.Calendar[0].Results!,
            result => result.DriverName == shortTermDriver.Name);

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
            1)).Succeeded);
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

    [Fact]
    public void TeamWorkIsOpenDuringARaceWeekend()
    {
        GameSession session = CreateManagementSession();
        Assert.True(session.Execute(new StartSeasonCommand(12, 20)).Succeeded);
        Assert.True(session.Execute(new RunTrackSessionCommand(SessionKind.Practice, Simulate: true)).Succeeded);
        Assert.Equal(GamePhase.RaceWeekend, session.State.Phase);
        DriverMarketSnapshot candidate = session.GetSnapshot().DriverMarket!.First();

        Assert.True(session.Execute(new ReleaseDriverCommand(session.State.PlayerTeam!.Drivers[0].Id)).Succeeded);
        // One driver short, the weekend waits.
        Assert.False(session.Execute(new RunTrackSessionCommand(SessionKind.Qualifying, Simulate: true)).Succeeded);
        Assert.True(session.Execute(new SignDriverCommand(candidate.Id, candidate.SuggestedSalaryPerRace, 1)).Succeeded);
        Assert.True(session.Execute(new UpgradeFacilityCommand("Factory")).Succeeded);

        // The new driver takes the car over in the middle of the weekend.
        Assert.True(session.Execute(new RunTrackSessionCommand(SessionKind.Qualifying, Simulate: true)).Succeeded);
        Assert.True(session.Execute(new CompleteCurrentSeasonRaceCommand()).Succeeded);
        Assert.Contains(session.State.Season!.Calendar[0].Results!, result => result.DriverName == candidate.Name);
    }

    [Fact]
    public void ADriverSignedAfterQualifyingStillRaces()
    {
        GameSession session = CreateManagementSession();
        Assert.True(session.Execute(new StartSeasonCommand(12, 20)).Succeeded);
        Assert.True(session.Execute(new RunTrackSessionCommand(SessionKind.Practice, Simulate: true)).Succeeded);
        Assert.True(session.Execute(new RunTrackSessionCommand(SessionKind.Qualifying, Simulate: true)).Succeeded);
        DriverMarketSnapshot candidate = session.GetSnapshot().DriverMarket!.First();
        Assert.True(session.Execute(new ReleaseDriverCommand(session.State.PlayerTeam!.Drivers[0].Id)).Succeeded);
        Assert.True(session.Execute(new SignDriverCommand(candidate.Id, candidate.SuggestedSalaryPerRace, 1)).Succeeded);

        Assert.True(session.Execute(new CompleteCurrentSeasonRaceCommand()).Succeeded);

        Assert.Contains(session.State.Season!.Calendar[0].Results!, result => result.DriverName == candidate.Name);
    }

    [Fact]
    public void BeforeTheTeamIsSetUpTheRefusalNamesTheMenuItem()
    {
        GameSession session = GameSession.Create(7, CreateNamePools());
        Assert.True(session.Execute(new CreateTeamCommand("Northstar")).Succeeded);

        CommandResult release = session.Execute(new ReleaseDriverCommand(session.State.PlayerTeam!.Drivers[0].Id));

        Assert.False(release.Succeeded);
        Assert.Equal("Drivers are released once the team is set up: choose Set up your team first.", release.Error);
    }

    [Fact]
    public void AReleasedDriverWhoNeverScoredLeavesTheDriversTable()
    {
        GameSession session = CreateManagementSession();
        Assert.True(session.Execute(new StartSeasonCommand(12, 20)).Succeeded);
        Assert.True(session.Execute(new AdvancePhaseCommand(GamePhase.Management)).Succeeded);
        DriverContractSnapshot outgoing = session.GetSnapshot().Team!.DriverContracts!.First();
        string outgoingName = session.State.PlayerTeam!.Drivers.Single(driver => driver.Id == outgoing.DriverId).Name;

        Assert.True(session.Execute(new ReleaseDriverCommand(outgoing.DriverId)).Succeeded);

        IReadOnlyList<ChampionshipStandingSnapshot> table = session.GetSnapshot().Season!.DriverStandings;
        Assert.DoesNotContain(table, standing => standing.Name == outgoingName);
        Assert.Single(table, standing => standing.TeamName == "Northstar");

        DriverMarketSnapshot signing = session.GetSnapshot().DriverMarket!.First(driver => driver.CanTalk);
        Assert.True(session.Execute(new SignDriverCommand(signing.Id, signing.SuggestedSalaryPerRace, 1)).Succeeded);

        table = session.GetSnapshot().Season!.DriverStandings;
        Assert.Equal(2, table.Count(standing => standing.TeamName == "Northstar"));
        Assert.Contains(table, standing => standing.Name == signing.Name && standing.TeamName == "Northstar");
    }

    [Fact]
    public void AReleasedDriverWhoScoredKeepsThePointsAsAFreeAgentUntilSignedAgain()
    {
        GameSession started = CreateManagementSession();
        Assert.True(started.Execute(new StartSeasonCommand(12, 20)).Succeeded);
        Assert.True(started.Execute(new AdvancePhaseCommand(GamePhase.Management)).Succeeded);
        Driver outgoing = started.State.PlayerTeam!.Drivers[0];
        Driver free = started.State.AvailableDrivers![0];
        Season season = started.State.Season!;
        // Give the outgoing driver points, and a market driver points from an earlier seat.
        GameSession session = Restore(started.State with
        {
            Season = season with
            {
                DriverStandings = season.DriverStandings
                    .Select(standing => standing.Name == outgoing.Name
                        ? standing with { Points = 18, Wins = 0 }
                        : standing)
                    .Append(new ChampionshipStanding(free.Name, ChampionshipStanding.FreeAgent, 12, 0))
                    .ToArray()
            }
        });

        Assert.True(session.Execute(new ReleaseDriverCommand(outgoing.Id)).Succeeded);

        IReadOnlyList<ChampionshipStandingSnapshot> table = session.GetSnapshot().Season!.DriverStandings;
        ChampionshipStandingSnapshot released = table.Single(standing => standing.Name == outgoing.Name);
        Assert.Equal(ChampionshipStanding.FreeAgent, released.TeamName);
        Assert.Equal(18, released.Points);
        Assert.Single(table, standing => standing.TeamName == "Northstar");

        DriverMarketSnapshot signing = session.GetSnapshot().DriverMarket!.Single(driver => driver.Id == free.Id);
        Assert.True(session.Execute(new SignDriverCommand(signing.Id, signing.SuggestedSalaryPerRace, 1)).Succeeded);

        ChampionshipStandingSnapshot signed = session.GetSnapshot().Season!.DriverStandings
            .Single(standing => standing.Name == free.Name);
        Assert.Equal("Northstar", signed.TeamName);
        Assert.Equal(12, signed.Points);
    }

    private static GameSession Restore(GameState state)
    {
        string path = Path.Combine(Path.GetTempPath(), $"paddock-market-{Guid.NewGuid():N}.json");
        try
        {
            GameStore.Save(path, state);
            return GameStore.Restore(path, CreateNamePools());
        }
        finally
        {
            File.Delete(path);
        }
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
