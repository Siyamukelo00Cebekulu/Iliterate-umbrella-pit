using PaddockMaster.Core;

namespace PaddockMaster.Tests;

public sealed class PracticeTests
{
    [Fact]
    public void PracticeCanRunOnceAndImprovesPlayerRaceEntries()
    {
        GameSession session = CreateRaceWeekendSession();
        SeasonEvent raceEvent = session.State.Season!.Calendar[0];
        Team team = session.State.PlayerTeam!;
        League league = session.State.League!;
        IReadOnlyList<RaceEntry> baseline = SeasonEngine.BuildGrid(
            team,
            league,
            new SeededRandom(raceEvent.Seed));

        CommandResult result = session.Execute(
            new RunPracticeCommand(PracticeFocus.Aerodynamics));

        Assert.True(result.Succeeded);
        PracticeCompletedEvent completed = Assert.IsType<PracticeCompletedEvent>(
            Assert.Single(result.Events));
        Assert.Equal(PracticeFocus.Aerodynamics, completed.Focus);
        Assert.Contains(
            session.Events,
            gameEvent => gameEvent is PracticeCompletedEvent);

        PracticeResult practice = session.State.Season!.Calendar[0].Practice!;
        IReadOnlyList<RaceEntry> prepared = SeasonEngine.BuildGrid(
            team,
            league,
            new SeededRandom(raceEvent.Seed),
            practice);
        Assert.Equal(baseline[0].Aero + practice.RatingBonus, prepared[0].Aero);
        Assert.Equal(baseline[0].Power, prepared[0].Power);
        Assert.Equal(baseline[1].Aero + practice.RatingBonus, prepared[1].Aero);

        CommandResult repeated = session.Execute(
            new RunPracticeCommand(PracticeFocus.Power));
        Assert.False(repeated.Succeeded);
    }

    [Fact]
    public void PracticeIsSavedAndAppearsInSnapshot()
    {
        GameSession session = CreateRaceWeekendSession();
        Assert.True(session.Execute(
            new RunPracticeCommand(PracticeFocus.RaceStrategy)).Succeeded);

        string path = Path.Combine(
            Path.GetTempPath(),
            $"paddock-practice-{Guid.NewGuid():N}.json");
        try
        {
            GameStore.Save(path, session.State);
            GameSession restored = GameStore.Restore(path, CreateNamePools());

            PracticeResultSnapshot practice = restored.GetSnapshot()
                .Season!.Calendar[0].Practice!;
            Assert.Equal(PracticeFocus.RaceStrategy, practice.Focus);
            Assert.True(practice.RatingBonus > 0);
            Assert.True(restored.Execute(
                new CompleteCurrentSeasonRaceCommand()).Succeeded);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void SameSeedAndPracticeFocusProduceTheSameRace()
    {
        GameSession first = CreateRaceWeekendSession();
        GameSession second = CreateRaceWeekendSession();
        var practiceCommand = new RunPracticeCommand(PracticeFocus.DriverPreparation);

        Assert.True(first.Execute(practiceCommand).Succeeded);
        Assert.True(second.Execute(practiceCommand).Succeeded);
        Assert.True(first.Execute(new CompleteCurrentSeasonRaceCommand()).Succeeded);
        Assert.True(second.Execute(new CompleteCurrentSeasonRaceCommand()).Succeeded);

        Assert.Equal(
            first.State.Season!.Calendar[0].Results,
            second.State.Season!.Calendar[0].Results);
    }

    [Fact]
    public void PracticeCanOnlyRunDuringRaceWeekend()
    {
        GameSession session = CreateRaceWeekendSession();
        Assert.True(session.Execute(
            new AdvancePhaseCommand(GamePhase.Management)).Succeeded);

        CommandResult result = session.Execute(
            new RunPracticeCommand(PracticeFocus.Power));

        Assert.False(result.Succeeded);
    }

    private static GameSession CreateRaceWeekendSession()
    {
        GameSession session = GameSession.Create(2026, CreateNamePools());
        Assert.True(session.Execute(new CreateTeamCommand("Northstar")).Succeeded);
        Assert.True(session.Execute(
            new AdvancePhaseCommand(GamePhase.Management)).Succeeded);
        Assert.True(session.Execute(new StartSeasonCommand(12, 20)).Succeeded);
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
