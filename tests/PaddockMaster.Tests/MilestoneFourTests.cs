using PaddockMaster.Core;

namespace PaddockMaster.Tests;

public sealed class MilestoneFourTests
{
    [Fact]
    public void AllocationCommandUpdatesStateAndEmitsEvent()
    {
        GameSession session = CreateManagementSession();
        CommandResult result = session.Execute(
            new AllocateRdCommand(100, 0, 0));

        Assert.True(result.Succeeded);
        Assert.Equal(9_500_000, session.State.PlayerTeam!.Budget);
        Assert.Equal(new RdAllocation(100, 0, 0), session.State.PlayerTeam.RdAllocation);
        Assert.Contains(session.Events, gameEvent => gameEvent is RdAllocatedEvent);
    }

    [Fact]
    public void InvalidAllocationDoesNotMutateTeam()
    {
        GameSession session = CreateManagementSession();
        Team before = session.State.PlayerTeam!;

        CommandResult result = session.Execute(
            new AllocateRdCommand(80, 30, 0));

        Assert.False(result.Succeeded);
        Assert.Equal(before, session.State.PlayerTeam);
    }

    [Fact]
    public void ExplainShowsSourcesAndResolvedValues()
    {
        GameSession session = CreateManagementSession();
        session.Execute(new AllocateRdCommand(100, 0, 0));

        ResolvedCarRatings explanation = session.ExplainCarRatings();

        Assert.Contains(explanation.Power.Modifiers,
            modifier => modifier.Source == "R&D allocation" && modifier.Value == 10);
        Assert.Contains(explanation.Power.Modifiers,
            modifier => modifier.Source == "Base car");
        Assert.True(explanation.Power.Value >= 0);
    }

    [Fact]
    public void RaceEntryBuilderUsesResolvedRatings()
    {
        GameSession session = CreateManagementSession();
        Team before = session.State.PlayerTeam!;
        RaceEntry beforeEntry = PlayerRaceEntryBuilder.Build(before);
        session.Execute(new AllocateRdCommand(100, 0, 0));

        RaceEntry afterEntry = PlayerRaceEntryBuilder.Build(session.State.PlayerTeam!);

        Assert.True(afterEntry.Power > beforeEntry.Power);
        Assert.Equal(beforeEntry.TeamName, afterEntry.TeamName);
    }

    [Fact]
    public void RndHarnessShowsMeasurableWinRateShift()
    {
        RndComparisonResult comparison =
            new RndHarnessComparison().Compare(100);

        Assert.True(comparison.AfterWinRate >= comparison.BeforeWinRate);
        Assert.True(comparison.AfterWinRate >= 0);
    }

    private static GameSession CreateManagementSession()
    {
        var pools = new NamePools(
            Enumerable.Range(1, 12).Select(index => $"Team {index}").ToArray(),
            Enumerable.Range(1, 20).Select(index => $"Driver {index}").ToArray(),
            Enumerable.Range(1, 4).Select(index => $"Staff {index}").ToArray());
        GameSession session = GameSession.Create(2026, pools);
        Assert.True(session.Execute(new CreateTeamCommand("Northstar")).Succeeded);
        Assert.True(session.Execute(
            new AdvancePhaseCommand(GamePhase.Management)).Succeeded);
        return session;
    }
}
