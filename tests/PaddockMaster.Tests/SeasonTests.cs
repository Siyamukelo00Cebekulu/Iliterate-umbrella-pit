using PaddockMaster.Core;

namespace PaddockMaster.Tests;

public sealed class SeasonTests
{
    [Fact]
    public void RacePointsUseFormulaOneScale()
    {
        Assert.Equal(25, SeasonEngine.GetPoints(1));
        Assert.Equal(18, SeasonEngine.GetPoints(2));
        Assert.Equal(10, SeasonEngine.GetPoints(5));
        Assert.Equal(1, SeasonEngine.GetPoints(10));
        Assert.Equal(0, SeasonEngine.GetPoints(11));
    }

    [Fact]
    public void ApplyingRaceUpdatesDriverAndConstructorStandings()
    {
        var drivers = new[]
        {
            new ChampionshipStanding("Northstar Driver 1", "Northstar", 0, 0),
            new ChampionshipStanding("Apex Driver 1", "Apex", 0, 0)
        };
        var constructors = new[]
        {
            new ChampionshipStanding("Northstar", "Northstar", 0, 0),
            new ChampionshipStanding("Apex", "Apex", 0, 0)
        };
        var results = new[]
        {
            new RaceResult(1, "Northstar", 20, 100, "Finished", "Northstar Driver 1"),
            new RaceResult(2, "Apex", 20, 101, "Finished", "Apex Driver 1")
        };

        (IReadOnlyList<ChampionshipStanding> driverStandings,
            IReadOnlyList<ChampionshipStanding> constructorStandings) =
            SeasonEngine.ApplyRace(drivers, constructors, results);

        Assert.Equal(25, driverStandings[0].Points);
        Assert.Equal(18, constructorStandings[1].Points);
        Assert.Equal(1, driverStandings[0].Wins);
    }

    [Fact]
    public void SeasonStandingsUsePlayerDriverNamesAndNamedOpponentDrivers()
    {
        var player = new Team(
            Guid.NewGuid(),
            "Northstar",
            10_000_000,
            new[]
            {
                new Driver(Guid.NewGuid(), "Jade Laurent", 83, new PotentialRange(79, 95)),
                new Driver(Guid.NewGuid(), "Sara Kovacs", 83, new PotentialRange(79, 95))
            },
            Array.Empty<Staff>(),
            Car.FromLegacy(70, 68, 74),
            Array.Empty<Facility>());
        var league = new League(new[]
        {
            new LeagueTeam(Guid.NewGuid(), "Northstar", 70),
            new LeagueTeam(Guid.NewGuid(), "Apex", 65)
        });

        Season season = SeasonEngine.Create(
            league,
            2026,
            "Northstar objective",
            8,
            8,
            "Northstar",
            player);

        Assert.Contains(
            season.DriverStandings,
            standing => standing.Name == "Jade Laurent");
        Assert.Contains(
            season.DriverStandings,
            standing => standing.Name == "Sara Kovacs");
        Assert.DoesNotContain(
            season.DriverStandings,
            standing => standing.Name.Contains("Northstar Driver"));
        Assert.All(
            season.DriverStandings.Where(standing => standing.TeamName == "Apex"),
            standing => Assert.DoesNotContain("Driver ", standing.Name));
    }

    [Fact]
    public void TiesUseWinsThenTeamNameThenDriverName()
    {
        var drivers = new[]
        {
            new ChampionshipStanding("Zed Driver", "Zed", 18, 0),
            new ChampionshipStanding("Alpha Driver", "Alpha", 18, 1)
        };
        var constructors = new[]
        {
            new ChampionshipStanding("Zed", "Zed", 18, 0),
            new ChampionshipStanding("Alpha", "Alpha", 18, 1)
        };

        (IReadOnlyList<ChampionshipStanding> orderedDrivers,
            IReadOnlyList<ChampionshipStanding> orderedConstructors) =
            SeasonEngine.ApplyRace(drivers, constructors, Array.Empty<RaceResult>());

        Assert.Equal("Alpha Driver", orderedDrivers[0].Name);
        Assert.Equal("Alpha", orderedConstructors[0].Name);
    }

    [Fact]
    public void CompleteSeasonCanProgressToFinalEvent()
    {
        GameSession session = CreateSeasonSession();

        for (int eventIndex = 0; eventIndex < 10; eventIndex++)
        {
            Assert.True(session.Execute(
                new CompleteCurrentSeasonRaceCommand()).Succeeded);

            if (eventIndex < 9)
            {
                Assert.True(session.Execute(
                    new AdvanceToNextSeasonEventCommand()).Succeeded);
            }
        }

        Assert.NotEqual(SeasonOutcome.InProgress, session.State.Season!.Outcome);
        Assert.True(session.State.Season.Calendar.All(seasonEvent => seasonEvent.RaceCompleted));
        Assert.Equal(GamePhase.BetweenRaces, session.State.Phase);
    }

    [Fact]
    public void ManagementStartsRaceThenAdvancesToNextWeekend()
    {
        GameSession session = CreateSeasonSession();

        Assert.Equal(GamePhase.RaceWeekend, session.State.Phase);
        Assert.True(session.Execute(
            new CompleteCurrentSeasonRaceCommand()).Succeeded);
        Assert.Equal(GamePhase.BetweenRaces, session.State.Phase);

        Assert.True(session.Execute(
            new AdvanceToNextSeasonEventCommand()).Succeeded);
        Assert.Equal(GamePhase.RaceWeekend, session.State.Phase);
        Assert.Equal(1, session.State.Season!.CurrentEventIndex);

        Assert.True(session.Execute(
            new CompleteCurrentSeasonRaceCommand()).Succeeded);
    }

    [Fact]
    public void RaceCannotBeCountedTwice()
    {
        GameSession session = CreateSeasonSession();

        Assert.True(session.Execute(
            new CompleteCurrentSeasonRaceCommand()).Succeeded);
        CommandResult second = session.Execute(
            new CompleteCurrentSeasonRaceCommand());

        Assert.False(second.Succeeded);
        Assert.Contains(
            session.Events,
            gameEvent => gameEvent is SeasonRaceCompletedEvent);
    }

    [Fact]
    public void DisplayedSeasonRaceMatchesRecordedChampionshipResults()
    {
        GameSession session = CreateSeasonSession();
        int initialEventCount = session.Events.Count;
        RaceSimulation displayedRace = session.CreateCurrentSeasonRaceSimulation();

        Assert.Equal(initialEventCount, session.Events.Count);
        Assert.False(session.State.Season!.Calendar[0].RaceCompleted);
        displayedRace.RunToEnd();

        CommandResult completed = session.Execute(
            new CompleteCurrentSeasonRaceCommand());

        Assert.True(completed.Succeeded);
        SeasonRaceCompletedEvent recordedRace = Assert.Single(
            completed.Events.OfType<SeasonRaceCompletedEvent>());
        Assert.Equal(displayedRace.GetResults(), recordedRace.Results);
    }

    [Fact]
    public void CannotAdvancePastFinalEvent()
    {
        GameSession session = CreateSeasonSession();

        for (int eventIndex = 0; eventIndex < 10; eventIndex++)
        {
            Assert.True(session.Execute(
                new CompleteCurrentSeasonRaceCommand()).Succeeded);

            if (eventIndex < 9)
            {
                Assert.True(session.Execute(
                    new AdvanceToNextSeasonEventCommand()).Succeeded);
            }
        }

        CommandResult advanced = session.Execute(
            new AdvanceToNextSeasonEventCommand());
        Assert.False(advanced.Succeeded);
    }

    [Fact]
    public void IncompleteSeasonSaveAndLoadPreservesProgress()
    {
        GameSession session = CreateSeasonSession();
        Assert.True(session.Execute(
            new CompleteCurrentSeasonRaceCommand()).Succeeded);
        string path = Path.Combine(
            Path.GetTempPath(),
            $"paddock-season-{Guid.NewGuid():N}.json");

        try
        {
            GameStore.Save(path, session.State);
            NamePools pools = new(
                Enumerable.Range(1, 12).Select(index => $"Team {index}").ToArray(),
                Enumerable.Range(1, 20).Select(index => $"Driver {index}").ToArray(),
                Enumerable.Range(1, 4).Select(index => $"Staff {index}").ToArray());
            GameSession restored = GameStore.Restore(path, pools);

            Assert.NotNull(restored.State.Season);
            Assert.True(restored.State.Season.Calendar[0].RaceCompleted);
            Assert.Equal(0, restored.State.Season.CurrentEventIndex);
            Assert.Equal(GamePhase.BetweenRaces, restored.State.Phase);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void WinningTargetsAreExplicitAndBankruptcyLoses()
    {
        Season season = new(
            Guid.NewGuid(),
            "Northstar",
            Array.Empty<SeasonEvent>(),
            0,
            new[]
            {
                new ChampionshipStanding("Northstar Driver", "Northstar", 100, 1),
                new ChampionshipStanding("Apex Driver", "Apex", 90, 0)
            },
            new[]
            {
                new ChampionshipStanding("Northstar", "Northstar", 100, 1),
                new ChampionshipStanding("Apex", "Apex", 90, 0)
            },
            new Objective("Driver objective", 1, false),
            1,
            SeasonOutcome.InProgress,
            null);

        SeasonEvaluation won = SeasonEngine.Evaluate(
            season,
            season.DriverStandings,
            season.ConstructorStandings,
            false);
        SeasonEvaluation bankrupt = SeasonEngine.Evaluate(
            season,
            season.DriverStandings,
            season.ConstructorStandings,
            true);

        Assert.Equal(SeasonOutcome.Won, won.Outcome);
        Assert.Equal(SeasonOutcome.Lost, bankrupt.Outcome);
        Assert.True(bankrupt.Bankrupt);
    }

    [Fact]
    public void MissingObjectivesLosesIndependently()
    {
        Season season = new(
            Guid.NewGuid(),
            "Northstar",
            Array.Empty<SeasonEvent>(),
            0,
            new[]
            {
                new ChampionshipStanding("Northstar Driver", "Northstar", 50, 0),
                new ChampionshipStanding("Apex Driver", "Apex", 100, 2)
            },
            new[]
            {
                new ChampionshipStanding("Northstar", "Northstar", 50, 0),
                new ChampionshipStanding("Apex", "Apex", 100, 2)
            },
            new Objective("Driver objective", 1, false),
            1,
            SeasonOutcome.InProgress,
            null);

        SeasonEvaluation evaluation = SeasonEngine.Evaluate(
            season,
            season.DriverStandings,
            season.ConstructorStandings,
            false);

        Assert.Equal(SeasonOutcome.Lost, evaluation.Outcome);
        Assert.False(evaluation.ObjectivesMet);
        Assert.False(evaluation.ConstructorsTargetMet);
    }

    private static GameSession CreateSeasonSession()
    {
        var pools = new NamePools(
            Enumerable.Range(1, 12).Select(index => $"Team {index}").ToArray(),
            Enumerable.Range(1, 20).Select(index => $"Driver {index}").ToArray(),
            Enumerable.Range(1, 4).Select(index => $"Staff {index}").ToArray());
        GameSession session = GameSession.Create(2026, pools);
        Assert.True(session.Execute(new CreateTeamCommand("Northstar")).Succeeded);
        Assert.True(session.Execute(
            new AdvancePhaseCommand(GamePhase.Management)).Succeeded);
        Assert.True(session.Execute(
            new StartSeasonCommand(12, 20)).Succeeded);
        return session;
    }
}
