using PaddockMaster.Core;
using System.Text.Json;

namespace PaddockMaster.Tests;

public sealed class FoundationTests
{
    private static NamePools LoadPools()
    {
        string path = Path.Combine(
            AppContext.BaseDirectory,
            "..", "..", "..", "..", "..",
            "content", "name-pools.json");
        return ContentLoader.LoadNamePools(Path.GetFullPath(path));
    }

    [Fact]
    public void SameSeedCreatesSameLeague()
    {
        NamePools pools = LoadPools();
        GameSession first = CreateTeam(1234, "Northstar", pools);
        GameSession second = CreateTeam(1234, "Northstar", pools);

        Assert.Equal(
            first.State.League!.Teams.Select(team => (team.Name, team.Strength)),
            second.State.League!.Teams.Select(team => (team.Name, team.Strength)));
    }

    [Fact]
    public void SaveAndLoadPreserveCompleteState()
    {
        NamePools pools = LoadPools();
        GameSession session = CreateTeam(99, "Northstar", pools);
        string path = Path.Combine(Path.GetTempPath(), $"paddock-{Guid.NewGuid():N}.json");

        try
        {
            GameStore.Save(path, session.State);
            GameState loaded = GameStore.Load(path);

            Assert.Equal(
                JsonSerializer.Serialize(session.State),
                JsonSerializer.Serialize(loaded));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void SuccessfulMutationEmitsEvent()
    {
        GameSession session = GameSession.Create(1, LoadPools());
        CommandResult result = session.Execute(new CreateTeamCommand("Northstar"));

        Assert.True(result.Succeeded);
        Assert.Contains(session.Events, gameEvent => gameEvent is TeamCreatedEvent);
    }

    [Fact]
    public void InvalidMutationDoesNotEmitEvent()
    {
        GameSession session = GameSession.Create(1, LoadPools());
        CommandResult result = session.Execute(new CreateTeamCommand(" "));

        Assert.False(result.Succeeded);
        Assert.Empty(session.Events);
    }

    [Fact]
    public void PhaseAdvancesOnlyAfterTeamCreation()
    {
        GameSession session = GameSession.Create(1, LoadPools());

        CommandResult noTeam = session.Execute(new AdvancePhaseCommand(GamePhase.Management));
        Assert.False(noTeam.Succeeded);

        Assert.True(session.Execute(new CreateTeamCommand("Northstar")).Succeeded);
        Assert.True(session.Execute(new AdvancePhaseCommand(GamePhase.Management)).Succeeded);
        Assert.Equal(GamePhase.Management, session.State.Phase);
    }

    [Fact]
    public void SameSeedProducesSameTeamAndCar()
    {
        NamePools pools = LoadPools();
        GameSession first = CreateTeam(42, "Northstar", pools);
        GameSession second = CreateTeam(42, "Northstar", pools);

        Assert.Equal(first.State.PlayerTeam!.Id, second.State.PlayerTeam!.Id);
        Assert.Equal(first.State.PlayerTeam.Name, second.State.PlayerTeam.Name);
        Assert.Equal(first.State.PlayerTeam.Budget, second.State.PlayerTeam.Budget);
        Assert.Equal(first.State.PlayerTeam.Car, second.State.PlayerTeam.Car);
        Assert.Equal(
            first.State.PlayerTeam.Drivers.Select(driver => (driver.Name, driver.Pace, driver.Potential)),
            second.State.PlayerTeam.Drivers.Select(driver => (driver.Name, driver.Pace, driver.Potential)));
    }

    [Fact]
    public void ContentLoaderRejectsBlankPoolEntry()
    {
        string path = Path.Combine(Path.GetTempPath(), $"pools-{Guid.NewGuid():N}.json");
        File.WriteAllText(path, """
            {
              "Teams": ["", "Two", "Three", "Four", "Five", "Six", "Seven", "Eight", "Nine", "Ten", "Eleven", "Twelve"],
              "Drivers": ["1","2","3","4","5","6","7","8","9","10","11","12","13","14","15","16","17","18","19","20"],
              "Staff": ["1","2","3","4"]
            }
            """);

        try
        {
            Assert.Throws<InvalidDataException>(() => ContentLoader.LoadNamePools(path));
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static GameSession CreateTeam(int seed, string name, NamePools pools)
    {
        GameSession session = GameSession.Create(seed, pools);
        CommandResult result = session.Execute(new CreateTeamCommand(name));
        Assert.True(result.Succeeded);
        return session;
    }
}
