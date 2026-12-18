using System.Text.Json;
using PaddockMaster.Core;

namespace PaddockMaster.Tests;

public sealed class AiTeamTests
{
    [Fact]
    public void TeamCreationCreatesPersistentAiRostersWithEquivalentOpeningFinances()
    {
        GameSession session = CreateSession(2026);
        Team[] aiTeams = session.State.AiTeams!.ToArray();

        Assert.Equal(LeagueGenerator.TeamCount - 1, aiTeams.Length);
        Assert.All(aiTeams, team =>
        {
            Assert.Equal(10_000_000, team.Budget);
            Assert.Equal(team.Budget, team.Finances!.Balance);
            Assert.Equal(2, team.Drivers.Count);
            Assert.Equal(2, team.DriverContracts!.Count);
            Assert.All(team.DriverContracts, contract =>
                Assert.Equal(
                    CareerRules.InitialContractSeasons(team.Drivers.Single(driver => driver.Id == contract.DriverId).Name),
                    contract.SeasonsRemaining));
        });
        Assert.Equal(LeagueGenerator.TeamCount - 1, session.Events.OfType<AiTeamCreatedEvent>().Count());
    }

    [Fact]
    public void PlayerNameFromContentPoolDoesNotDuplicateALeagueTeam()
    {
        GameSession session = GameSession.Create(2026, CreateNamePools());

        Assert.True(session.Execute(new CreateTeamCommand("Team 1")).Succeeded);

        Assert.Equal(
            session.State.League!.Teams.Count,
            session.State.League.Teams
                .Select(team => team.Name)
                .Distinct(StringComparer.Ordinal)
                .Count());
        Assert.Equal(LeagueGenerator.TeamCount - 1, session.State.AiTeams!.Count);
    }

    [Fact]
    public void AiManagementUsesValidatedCommandsAndRepeatsDeterministically()
    {
        GameSession first = CreateSeasonSession(2026);
        GameSession second = CreateSeasonSession(2026);
        AiCommandRecord[] firstHistory = first.State.AiCommandHistory!.ToArray();

        Assert.NotEmpty(firstHistory);
        Assert.Equal(firstHistory, second.State.AiCommandHistory);
        Assert.All(firstHistory, record => Assert.True(record.Succeeded, record.Error));
        Assert.Contains(firstHistory, record => record.CommandType == nameof(StartPartProjectCommand));
        Assert.DoesNotContain(firstHistory, record => record.CommandType == nameof(AllocateRdCommand));
        Assert.Contains(
            first.Events.OfType<PartProjectStartedEvent>(),
            gameEvent => first.State.AiTeams!.Any(team => team.Id == gameEvent.TeamId));
        Assert.Contains(
            first.Events.OfType<AiCommandExecutedEvent>(),
            gameEvent => gameEvent.Succeeded);
    }

    [Fact]
    public void AiTeamsUseTheirNamedDriversAndEveryTeamRacesEveryRound()
    {
        GameSession session = CreateSeasonSession(2026);
        Team playerTeam = session.State.PlayerTeam!;
        League league = session.State.League!;
        Team[] aiTeams = session.State.AiTeams!.ToArray();

        IReadOnlyList<RaceEntry> firstGrid = SeasonEngine.BuildGrid(
            playerTeam,
            league,
            new SeededRandom(17),
            aiTeams: aiTeams,
            eventIndex: 0);
        IReadOnlyList<RaceEntry> secondGrid = SeasonEngine.BuildGrid(
            playerTeam,
            league,
            new SeededRandom(17),
            aiTeams: aiTeams,
            eventIndex: 1);

        Assert.Equal(20, firstGrid.Count);
        Assert.Equal(20, secondGrid.Count);
        Assert.DoesNotContain(firstGrid, entry => entry.TeamName.StartsWith("Reserve Team"));
        // Ten teams fill the 20-car grid, so nobody sits a round out.
        Assert.Equal(aiTeams.Length, firstGrid.Skip(2).Select(entry => entry.TeamName).Distinct().Count());
        Assert.Equal(
            string.Join(
                "|",
                firstGrid.Skip(2).Select(entry => entry.TeamName)
                    .Distinct().OrderBy(name => name)),
            string.Join(
                "|",
                secondGrid.Skip(2).Select(entry => entry.TeamName)
                    .Distinct().OrderBy(name => name)));
        foreach (RaceEntry entry in firstGrid.Skip(2))
        {
            Team team = aiTeams.Single(candidate => candidate.Name == entry.TeamName);
            Assert.Contains(team.Drivers, driver => driver.Name == entry.DriverName);
        }

        Assert.Contains(
            session.State.Season!.DriverStandings,
            standing => aiTeams.SelectMany(team => team.Drivers)
                .Any(driver => driver.Name == standing.Name));
    }

    [Fact]
    public void AiDriverNamesAppearInRaceResultsInsteadOfGenericNumberedLabels()
    {
        GameSession session = CreateSession(2026);
        Team[] initiallyCreatedAiTeams = session.State.AiTeams!.ToArray();

        foreach (Team team in initiallyCreatedAiTeams)
        {
            Assert.Equal(
                Enumerable.Range(1, 2)
                    .Select(index => SeasonEngine.GetOpponentDriverName(team.Name, index)),
                team.Drivers.Select(driver => driver.Name));
        }

        Assert.True(session.Execute(new StartSeasonCommand(12, 20)).Succeeded);
        Team[] aiTeams = session.State.AiTeams!.ToArray();
        CommandResult completed = session.Execute(
            new CompleteCurrentSeasonRaceCommand());

        Assert.True(completed.Succeeded, completed.Error);
        SeasonRaceCompletedEvent race = Assert.Single(
            completed.Events.OfType<SeasonRaceCompletedEvent>());
        foreach (RaceResult result in race.Results)
        {
            if (result.TeamName == session.State.PlayerTeam!.Name)
            {
                Assert.Contains(
                    session.State.PlayerTeam.Drivers,
                    driver => driver.Name == result.DriverName);
                continue;
            }

            Team team = Assert.Single(
                aiTeams.Where(candidate => candidate.Name == result.TeamName));
            Assert.Contains(team.Drivers, driver => driver.Name == result.DriverName);
            Assert.NotNull(result.DriverName);
            Assert.NotEqual($"{result.TeamName} Driver 1", result.DriverName);
            Assert.NotEqual($"{result.TeamName} Driver 2", result.DriverName);
        }
    }

    [Fact]
    public void LowBudgetAiDoesNotMakeUnaffordableCommitmentsOrInvestments()
    {
        GameSession session = CreateSession(2026);
        Team aiTeam = session.State.AiTeams!.First();
        Team lowBudgetTeam = aiTeam with
        {
            Budget = 1_000_000,
            Finances = aiTeam.Finances! with { Balance = 1_000_000 }
        };

        IReadOnlyList<GameCommand> commands = AiDecisionEngine.Decide(
            lowBudgetTeam,
            session.State.AvailableDrivers!,
            CareerRules.MaxContractSeasons,
            SeasonEngine.EventCount);

        Assert.Empty(commands);
    }

    [Fact]
    public void AiTeamFillsAnOpenSeatThroughTheSharedDriverMarketCommand()
    {
        GameSession session = CreateSession(2026);
        Team[] aiTeams = session.State.AiTeams!.ToArray();
        Team targetTeam = aiTeams[0];
        Driver retainedDriver = targetTeam.Drivers[0];
        Team openSeatTeam = targetTeam with
        {
            Drivers = new[] { retainedDriver },
            DriverContracts = targetTeam.DriverContracts!
                .Where(contract => contract.DriverId == retainedDriver.Id)
                .ToArray()
        };
        GameState state = session.State with
        {
            AiTeams = new[] { openSeatTeam }
                .Concat(aiTeams.Skip(1))
                .ToArray()
        };
        string path = Path.Combine(
            Path.GetTempPath(),
            $"paddock-ai-market-{Guid.NewGuid():N}.json");

        try
        {
            GameStore.Save(path, state);
            GameSession restored = GameStore.Restore(path, CreateNamePools());

            Assert.True(restored.Execute(new StartSeasonCommand(12, 20)).Succeeded);

            Assert.Contains(
                restored.State.AiCommandHistory!,
                record => record.TeamId == targetTeam.Id &&
                    record.CommandType == nameof(SignDriverCommand) &&
                    record.Succeeded);
            Assert.Equal(2, restored.State.AiTeams!
                .Single(team => team.Id == targetTeam.Id)
                .Drivers.Count);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void AiReplacesAWeakDriverThroughNormalReleaseAndSignCommands()
    {
        GameSession session = CreateSession(2026);
        Team[] aiTeams = session.State.AiTeams!.ToArray();
        Team targetTeam = aiTeams[0];
        Driver weakDriver = targetTeam.Drivers[0] with
        {
            Pace = 40,
            Potential = new PotentialRange(40, 52)
        };
        Driver retainedDriver = targetTeam.Drivers[1] with
        {
            Pace = 70,
            Potential = new PotentialRange(66, 82)
        };
        Driver replacement = new(
            new Guid("00000000-0000-0000-0000-000000000001"),
            "Market Leader",
            95,
            new PotentialRange(90, 95));
        Driver[] drivers = { weakDriver, retainedDriver };
        DriverContract[] contracts = drivers
            .Select(driver => new DriverContract(
                driver.Id,
                DriverContractRules.SuggestedSalaryPerRace(driver.Pace),
                SeasonEngine.EventCount))
            .ToArray();
        Team updatedTarget = targetTeam with
        {
            Drivers = drivers,
            DriverContracts = contracts
        };
        GameState state = session.State with
        {
            AiTeams = new[] { updatedTarget }
                .Concat(aiTeams.Skip(1))
                .ToArray(),
            AvailableDrivers = session.State.AvailableDrivers!
                .Append(replacement)
                .ToArray()
        };
        string path = Path.Combine(
            Path.GetTempPath(),
            $"paddock-ai-recruit-{Guid.NewGuid():N}.json");

        try
        {
            GameStore.Save(path, state);
            GameSession restored = GameStore.Restore(path, CreateNamePools());

            Assert.True(restored.Execute(new StartSeasonCommand(12, 20)).Succeeded);

            AiCommandRecord[] recruitingActions = restored.State.AiCommandHistory!
                .Where(record => record.TeamId == targetTeam.Id &&
                    (record.CommandType == nameof(ReleaseDriverCommand) ||
                     record.CommandType == nameof(SignDriverCommand)))
                .ToArray();
            Assert.Collection(
                recruitingActions,
                release =>
                {
                    Assert.Equal(nameof(ReleaseDriverCommand), release.CommandType);
                    Assert.True(release.Succeeded, release.Error);
                },
                sign =>
                {
                    Assert.Equal(nameof(SignDriverCommand), sign.CommandType);
                    Assert.True(sign.Succeeded, sign.Error);
                });
            Assert.Contains(
                restored.State.AiTeams!.Single(team => team.Id == targetTeam.Id).Drivers,
                driver => driver.Id == replacement.Id);
            Assert.Contains(
                restored.State.AvailableDrivers!,
                driver => driver.Id == weakDriver.Id);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void SavingAndLoadingPreservesAiTeamsAndCommandHistory()
    {
        GameSession session = CreateSeasonSession(2026);
        string path = Path.Combine(
            Path.GetTempPath(),
            $"paddock-ai-{Guid.NewGuid():N}.json");

        try
        {
            GameStore.Save(path, session.State);
            GameSession restored = GameStore.Restore(path, CreateNamePools());

            Assert.Equal(
                JsonSerializer.Serialize(session.State.AiTeams),
                JsonSerializer.Serialize(restored.State.AiTeams));
            Assert.Equal(
                session.State.AiCommandHistory,
                restored.State.AiCommandHistory);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void FullSeasonRunsWithAiTeamsAndSuccessfulValidatedDecisions()
    {
        GameSession session = CreateSeasonSession(2026);
        GameSession replay = CreateSeasonSession(2026);

        for (int eventIndex = 0; eventIndex < SeasonEngine.EventCount; eventIndex++)
        {
            Assert.Equal(
                session.Execute(new CompleteCurrentSeasonRaceCommand()).Succeeded,
                replay.Execute(new CompleteCurrentSeasonRaceCommand()).Succeeded);
            if (eventIndex < SeasonEngine.EventCount - 1)
            {
                Assert.Equal(
                    session.Execute(new AdvanceToNextSeasonEventCommand()).Succeeded,
                    replay.Execute(new AdvanceToNextSeasonEventCommand()).Succeeded);
            }
        }

        Assert.All(
            session.State.AiCommandHistory!,
            record => Assert.True(record.Succeeded, record.Error));
        Assert.Contains(
            session.State.Season!.DriverStandings,
            standing => standing.Points > 0 &&
                session.State.AiTeams!.Any(team => team.Name == standing.TeamName));
        Assert.Contains(
            session.State.Season.ConstructorStandings,
            standing => standing.Points > 0 &&
                session.State.AiTeams!.Any(team => team.Name == standing.TeamName));
        Assert.Contains(
            session.Events.OfType<SponsorPaidEvent>(),
            gameEvent => session.State.AiTeams!.Any(team => team.Id == gameEvent.TeamId));
        // AI teams develop and fit new specs over a season.
        Assert.Contains(
            session.State.AiTeams!,
            team => CarDevelopment.PartsOf(team).Any(part => part.Spec != CarDevelopment.BaseSpec));
        Assert.Contains(
            session.State.AiCommandHistory!,
            record => record.CommandType == nameof(ReplacePartCommand));
        Assert.Equal(
            session.State.AiCommandHistory,
            replay.State.AiCommandHistory);
        Assert.Equal(
            JsonSerializer.Serialize(session.State.AiTeams),
            JsonSerializer.Serialize(replay.State.AiTeams));
        Assert.Equal(
            JsonSerializer.Serialize(session.State.Season),
            JsonSerializer.Serialize(replay.State.Season));
    }

    [Fact]
    public void LeagueHasTenTeamsWithAiTeamsSpreadAcrossTheStrengthTiers()
    {
        GameSession session = CreateSession(2026);
        LeagueTeam[] aiTeams = session.State.League!.Teams.Skip(1).ToArray();

        Assert.Equal(LeagueGenerator.TeamCount, session.State.League.Teams.Count);
        for (int index = 0; index < aiTeams.Length; index++)
        {
            (int minimum, int maximum) = LeagueGenerator.Tiers[index % LeagueGenerator.Tiers.Count];
            Assert.InRange(aiTeams[index].Strength, minimum, maximum);
        }
    }

    [Fact]
    public void EveryTeamEarnsPrizeMoneyForItsFinishingPositions()
    {
        GameSession session = CreateSeasonSession(2026);

        Assert.True(session.Execute(new CompleteCurrentSeasonRaceCommand()).Succeeded);

        IReadOnlyList<RaceResult> results = session.State.Season!.Calendar[0].Results!;
        Team[] teams = session.State.AiTeams!.Prepend(session.State.PlayerTeam!).ToArray();
        Assert.All(teams, team =>
        {
            int expected = results
                .Where(result => result.TeamName == team.Name)
                .Sum(result => FinanceRules.PrizeMoney(result.Position));
            FinancialTransaction prize = Assert.Single(
                team.Finances!.Transactions,
                transaction => transaction.Category == FinanceRules.PrizeCategory);
            Assert.Equal(TransactionKind.Income, prize.Kind);
            Assert.Equal(expected, prize.Amount);
        });
        Assert.Contains(
            session.Events.OfType<FinancialTransactionEvent>(),
            gameEvent => gameEvent.TeamId == session.State.PlayerTeam!.Id &&
                gameEvent.Category == FinanceRules.PrizeCategory);
    }

    [Fact]
    public void WeekendFormIsBoundedAndTheSameEveryTimeTheGridIsBuilt()
    {
        GameSession session = CreateSeasonSession(2026);
        SeasonEvent raceEvent = session.State.Season!.Calendar[0];

        IReadOnlyList<RaceEntry> first = BuildGrid(session, raceEvent.Seed);
        IReadOnlyList<RaceEntry> second = BuildGrid(session, raceEvent.Seed);
        IReadOnlyList<RaceEntry> otherEvent = BuildGrid(session, session.State.Season.Calendar[1].Seed);

        Assert.Equal(first, second);
        Assert.All(first, entry => Assert.InRange(entry.Form, -RaceEntry.MaximumForm, RaceEntry.MaximumForm));
        Assert.True(first.Select(entry => entry.Form).Distinct().Count() > 1);
        Assert.NotEqual(first.Select(entry => entry.Form), otherEvent.Select(entry => entry.Form));
    }

    private static IReadOnlyList<RaceEntry> BuildGrid(GameSession session, int seed) =>
        SeasonEngine.BuildGrid(
            session.State.PlayerTeam!,
            session.State.League!,
            new SeededRandom(seed),
            aiTeams: session.State.AiTeams);

    private static GameSession CreateSession(int seed)
    {
        GameSession session = GameSession.Create(seed, CreateNamePools());
        Assert.True(session.Execute(new CreateTeamCommand("Northstar")).Succeeded);
        Assert.True(session.Execute(
            new AdvancePhaseCommand(GamePhase.Management)).Succeeded);
        return session;
    }

    private static GameSession CreateSeasonSession(int seed)
    {
        GameSession session = CreateSession(seed);
        Assert.True(session.Execute(new StartSeasonCommand(12, 20)).Succeeded);
        return session;
    }

    private static NamePools CreateNamePools()
    {
        return new NamePools(
            Enumerable.Range(1, 12).Select(index => $"Team {index}").ToArray(),
            new[]
            {
                "Alex Mercer", "Amara Okafor", "Ben Ito", "Carla Reyes",
                "Daniel Costa", "Elena Sato", "Felix Becker", "Gabriel Silva",
                "Hana Kim", "Idris Hassan", "Jade Laurent", "Kai Nakamura",
                "Leila Novak", "Mateo Rossi", "Nia Mensah", "Oscar Berg",
                "Priya Shah", "Quinn Foster", "Rafael Torres", "Sara Kovacs"
            },
            Enumerable.Range(1, 4).Select(index => $"Staff {index}").ToArray());
    }
}
