using PaddockMaster.Core;

namespace PaddockMaster.Tests;

public sealed class RehearsalTests
{
    [Fact]
    public void ARehearsedWeekendLeavesTheCareerExactlyAsItWas()
    {
        GameSession career = CreateCareer();
        string before = GameStore.Serialize(career.State);

        GameSession rehearsal = career.CreateRehearsal();
        Assert.True(rehearsal.Execute(new RunTrackSessionCommand(SessionKind.Practice, Simulate: true)).Succeeded);
        Assert.True(rehearsal.Execute(new RunTrackSessionCommand(SessionKind.Qualifying, Simulate: true)).Succeeded);
        Assert.True(rehearsal.Execute(new CompleteCurrentSeasonRaceCommand()).Succeeded);

        Assert.Equal(before, GameStore.Serialize(career.State));
        Assert.Equal(GamePhase.TeamCreation, career.State.Phase);
        Assert.Null(career.State.Season);
    }

    [Fact]
    public void ANewTeamIsRehearsedAtTheFirstRoundOfASeason()
    {
        GameSession rehearsal = CreateCareer().CreateRehearsal();

        Assert.Equal(GamePhase.RaceWeekend, rehearsal.State.Phase);
        Assert.Equal(0, rehearsal.State.Season!.CurrentEventIndex);
        Assert.Null(rehearsal.GetTrackSessionValidationError(SessionKind.Practice));
        // Half distance, whatever the career runs: a dry stop pays there.
        SeasonEvent round = rehearsal.State.Season.Calendar[0];
        Assert.Equal((RaceLength.Half, SeasonCalendar.Find(round.Name).LapsFor(RaceLength.Half)), (round.Length, round.LapCount));
    }

    [Fact]
    public void TheRehearsalDrawsItsOwnWeekendSoItDoesNotPreviewTheRealOne()
    {
        GameSession career = CreateCareer();
        Assert.True(career.Execute(new AdvancePhaseCommand(GamePhase.Management)).Succeeded);
        Assert.True(career.Execute(new StartSeasonCommand(8, 6)).Succeeded);

        GameSession rehearsal = career.CreateRehearsal();

        SeasonEvent real = career.State.Season!.Calendar[0];
        SeasonEvent rehearsed = rehearsal.State.Season!.Calendar[0];
        Assert.Equal(real.Name, rehearsed.Name);
        Assert.NotEqual(real.Seed, rehearsed.Seed);
    }

    [Fact]
    public void AfterARaceTheRehearsalMovesToTheNextRound()
    {
        GameSession career = CreateCareer();
        Assert.True(career.Execute(new AdvancePhaseCommand(GamePhase.Management)).Succeeded);
        Assert.True(career.Execute(new StartSeasonCommand(8, 6)).Succeeded);
        Assert.True(career.Execute(new CompleteCurrentSeasonRaceCommand()).Succeeded);

        GameSession rehearsal = career.CreateRehearsal();

        Assert.Equal(1, rehearsal.State.Season!.CurrentEventIndex);
        Assert.False(rehearsal.State.Season.Calendar[1].RaceCompleted);
        Assert.True(career.State.Season!.Calendar[0].RaceCompleted);
    }

    private static GameSession CreateCareer()
    {
        GameSession session = GameSession.Create(2026, new NamePools(
            Enumerable.Range(1, 12).Select(index => $"Team {index}").ToArray(),
            Enumerable.Range(1, 30).Select(index => $"Driver {index}").ToArray(),
            Enumerable.Range(1, 4).Select(index => $"Staff {index}").ToArray()));
        Assert.True(session.Execute(new CreateTeamCommand("Northstar")).Succeeded);
        return session;
    }
}
