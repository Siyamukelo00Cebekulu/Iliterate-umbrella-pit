using PaddockMaster.Core;

namespace PaddockMaster.Tests;

public sealed class DashboardSnapshotTests
{
    [Fact]
    public void SnapshotIncludesDashboardDataAndPotentialRanges()
    {
        NamePools pools = CreatePools();
        GameSession session = GameSession.Create(2026, pools);
        session.Execute(new CreateTeamCommand("Northstar"));

        GameSnapshot snapshot = session.GetSnapshot();

        Assert.Equal("Northstar", snapshot.Team?.Name);
        Assert.Equal(10_000_000, snapshot.Team?.Budget);
        Assert.Equal(2, snapshot.Team?.Drivers.Count);
        Assert.All(
            snapshot.Team!.Drivers,
            driver =>
            {
                Assert.True(driver.Potential.Minimum <= driver.Potential.Maximum);
                Assert.Equal(driver.Potential, driver.Potential);
            });
        Assert.Equal(StaffRules.Seats.Count, snapshot.Team.Staff.Count);
        Assert.Equal(2, snapshot.Team.Facilities.Count);
        Assert.True(snapshot.Team.Car.Power >= 0);
    }

    [Fact]
    public void SnapshotDoesNotExposeTeamBeforeCreation()
    {
        GameSession session = GameSession.Create(2026, CreatePools());

        GameSnapshot snapshot = session.GetSnapshot();

        Assert.Null(snapshot.Team);
        Assert.Equal(GamePhase.TeamCreation, snapshot.Phase);
    }

    [Fact]
    public void SnapshotIsAReadOnlyProjection()
    {
        GameSession session = GameSession.Create(2026, CreatePools());
        session.Execute(new CreateTeamCommand("Northstar"));
        GameSnapshot snapshot = session.GetSnapshot();

        Assert.IsAssignableFrom<IReadOnlyList<DriverSnapshot>>(snapshot.Team!.Drivers);
        Assert.IsAssignableFrom<IReadOnlyList<StaffSnapshot>>(snapshot.Team.Staff);
        Assert.IsAssignableFrom<IReadOnlyList<FacilitySnapshot>>(snapshot.Team.Facilities);
    }

    private static NamePools CreatePools()
    {
        return new NamePools(
            Enumerable.Range(1, 12).Select(index => $"Team {index}").ToArray(),
            Enumerable.Range(1, 20).Select(index => $"Driver {index}").ToArray(),
            Enumerable.Range(1, 4).Select(index => $"Staff {index}").ToArray());
    }
}
