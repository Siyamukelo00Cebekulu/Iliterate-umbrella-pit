using System.Text.Json;
using PaddockMaster.Core;

namespace PaddockMaster.Tests;

public sealed class StaffNameTests
{
    [Fact]
    public void NobodyInANewCareerIsNamedAfterATeam()
    {
        for (int seed = 1; seed <= 20; seed++)
        {
            (GameSession session, NamePools pools) = NewCareer(seed);
            AssertPeople(session.State, pools);
            Assert.All(session.State.AiTeams!, team =>
                Assert.NotEqual(team.Staff[0].Name, team.Staff.First(member => member.Role == StaffRules.HeadOfStrategy).Name));
        }
    }

    [Fact]
    public void AnOlderSaveGetsPeoplesNamesAndKeepsEverythingElse()
    {
        (GameSession session, NamePools pools) = NewCareer(7);
        GameState now = session.State;
        Staff Old(Team team, Staff member) => member.Role switch
        {
            StaffRules.TechnicalDirector => member with { Name = $"{team.Name} Chief Engineer" },
            StaffRules.HeadOfStrategy => member with { Name = $"{team.Name} Race Strategist" },
            _ => member
        };
        GameState older = now with
        {
            PlayerTeam = now.PlayerTeam! with
            {
                Staff = now.PlayerTeam.Staff.Select((member, index) => index == 3 ? member with { Name = "Mei Haas" } : member).ToArray()
            },
            AiTeams = now.AiTeams!.Select(team => team with { Staff = team.Staff.Select(member => Old(team, member)).ToArray() }).ToArray(),
            StaffMarket = now.StaffMarket!.Select((member, index) => index == 0 ? member with { Name = "Ion Racing Chief Engineer" } : member).ToArray()
        };
        string path = Path.Combine(Path.GetTempPath(), $"paddock-names-{Guid.NewGuid():N}.json");
        try
        {
            GameStore.Save(path, older);
            GameState loaded = GameStore.Restore(path, pools).State;
            AssertPeople(loaded, pools);
            Assert.Equal("Mei Vogel", loaded.PlayerTeam!.Staff[3].Name);
            // An old career ends up with the names a new one gets.
            Assert.Equal(JsonSerializer.Serialize(now.AiTeams), JsonSerializer.Serialize(loaded.AiTeams));
            Assert.Equal(now.StaffMarket![0] with { Name = loaded.StaffMarket![0].Name }, loaded.StaffMarket[0]);
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static void AssertPeople(GameState state, NamePools pools)
    {
        IEnumerable<Staff> everyone = state.AiTeams!.Append(state.PlayerTeam!).SelectMany(team => team.Staff).Concat(state.StaffMarket!);
        string[] teamNames = pools.Teams.Append("Haas").ToArray();
        Assert.All(everyone, member =>
        {
            Assert.Equal(2, member.Name.Split(' ').Length);
            Assert.DoesNotContain(teamNames, team => member.Name.Contains(team, StringComparison.OrdinalIgnoreCase));
        });
    }

    private static (GameSession Session, NamePools Pools) NewCareer(int seed)
    {
        NamePools pools = JsonSerializer.Deserialize<NamePools>(
            File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "content", "name-pools.json")))!;
        GameSession session = GameSession.Create(seed, pools);
        Assert.True(session.Execute(new CreateTeamCommand("Northstar")).Succeeded);
        Assert.True(session.Execute(new AdvancePhaseCommand(GamePhase.Management)).Succeeded);
        Assert.True(session.Execute(new StartSeasonCommand(12, 20)).Succeeded);
        return (session, pools);
    }
}
