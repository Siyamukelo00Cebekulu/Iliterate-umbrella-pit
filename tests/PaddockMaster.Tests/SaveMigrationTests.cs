using System.Text.Json.Nodes;
using PaddockMaster.Core;

namespace PaddockMaster.Tests;

public sealed class SaveMigrationTests : IDisposable
{
    private readonly string _directory = Path.Combine(
        Path.GetTempPath(),
        "paddock-migration-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public void NewGamesCarryTheCurrentVersion()
    {
        GameSession session = GameSession.Create(7, Pools());

        Assert.Equal(SaveMigrations.CurrentVersion, session.State.SaveVersion);
    }

    [Fact]
    public void SavesFromBeforeVersioningLoadAndAreUpgraded()
    {
        var store = new SaveSlotStore(_directory);
        GameSession session = GameSession.Create(7, Pools());
        Assert.True(session.Execute(new CreateTeamCommand("Northstar")).Succeeded);
        store.Save("Northstar", session.State);
        RewriteVersion(store.PathFor("Northstar"), version: null);

        GameSession loaded = store.Load("Northstar", Pools());

        Assert.Equal(SaveMigrations.CurrentVersion, loaded.State.SaveVersion);
        Assert.Equal("Northstar", loaded.State.PlayerTeam!.Name);
    }

    [Fact]
    public void SavesFromANewerVersionAreRefusedWithAClearReason()
    {
        var store = new SaveSlotStore(_directory);
        GameSession session = GameSession.Create(7, Pools());
        Assert.True(session.Execute(new CreateTeamCommand("Northstar")).Succeeded);
        store.Save("Northstar", session.State);
        RewriteVersion(store.PathFor("Northstar"), SaveMigrations.CurrentVersion + 1);

        InvalidDataException error = Assert.Throws<InvalidDataException>(
            () => store.Load("Northstar", Pools()));
        Assert.Contains("newer version", error.Message);
        SaveSlotInfo listed = Assert.Single(store.List());
        Assert.False(listed.IsReadable);
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public void AVersionFourSaveDropsReleasedDriversFromTheirOldTeamInTheDriversTable()
    {
        var store = new SaveSlotStore(_directory);
        GameSession session = GameSession.Create(7, Pools());
        Assert.True(session.Execute(new CreateTeamCommand("Northstar")).Succeeded);
        Assert.True(session.Execute(new AdvancePhaseCommand(GamePhase.Management)).Succeeded);
        Assert.True(session.Execute(new StartSeasonCommand()).Succeeded);
        store.Save("Northstar", session.State);
        string path = store.PathFor("Northstar");
        // What the old release left behind: two drivers who no longer race for
        // Northstar, one without points and one with.
        JsonObject json = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
        JsonArray table = json["Season"]!["DriverStandings"]!.AsArray();
        table.Add(new JsonObject { ["Name"] = "Gone Pointless", ["TeamName"] = "Northstar", ["Points"] = 0, ["Wins"] = 0 });
        table.Add(new JsonObject { ["Name"] = "Gone Scorer", ["TeamName"] = "Northstar", ["Points"] = 25, ["Wins"] = 1 });
        json["SaveVersion"] = 4;
        File.WriteAllText(path, json.ToJsonString());

        GameSession loaded = store.Load("Northstar", Pools());

        IReadOnlyList<ChampionshipStanding> standings = loaded.State.Season!.DriverStandings;
        Assert.Equal(SaveMigrations.CurrentVersion, loaded.State.SaveVersion);
        Assert.DoesNotContain(standings, standing => standing.Name == "Gone Pointless");
        ChampionshipStanding scorer = Assert.Single(standings, standing => standing.Name == "Gone Scorer");
        Assert.Equal(ChampionshipStanding.FreeAgent, scorer.TeamName);
        Assert.Equal(25, scorer.Points);
        Assert.Equal(
            loaded.State.PlayerTeam!.Drivers.Select(driver => driver.Name).Order(),
            standings.Where(standing => standing.TeamName == "Northstar").Select(standing => standing.Name).Order());
    }

    [Fact]
    public void AVersionFiveSaveKeepsItsResultsWithoutARaceSummary()
    {
        var store = new SaveSlotStore(_directory);
        store.Save("Northstar", RaceSummaryTests.RacedSession().State);
        string path = store.PathFor("Northstar");
        JsonObject json = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
        JsonObject raced = json["Season"]!["Calendar"]!.AsArray()[0]!.AsObject();
        Assert.True(raced.Remove("Report"));
        json["SaveVersion"] = 5;
        File.WriteAllText(path, json.ToJsonString());

        GameSession loaded = store.Load("Northstar", Pools());

        Assert.Equal(SaveMigrations.CurrentVersion, loaded.State.SaveVersion);
        SeasonEvent race = loaded.State.Season!.Calendar[0];
        Assert.Equal(20, race.Results!.Count);
        Assert.Null(race.Report);
    }

    [Fact]
    public void AVersionSixSaveLeavesTheSetupsToTheCrew()
    {
        var store = new SaveSlotStore(_directory);
        store.Save("Northstar", RaceSummaryTests.RacedSession().State);
        string path = store.PathFor("Northstar");
        JsonObject json = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
        foreach (JsonNode? car in json["Season"]!["Calendar"]!.AsArray()[0]!["Report"]!["Cars"]!.AsArray())
        {
            Assert.True(car!.AsObject().Remove("Dialled"));
            car.AsObject().Remove("Range");
            car.AsObject().Remove("Best");
        }

        json.Remove("SavedSetups");
        json["SaveVersion"] = 6;
        File.WriteAllText(path, json.ToJsonString());

        GameSession loaded = store.Load("Northstar", Pools());

        Assert.Equal(SaveMigrations.CurrentVersion, loaded.State.SaveVersion);
        Assert.Null(loaded.State.SavedSetups);
        RaceReport report = loaded.State.Season!.Calendar[0].Report!;
        Assert.All(report.Cars, car => Assert.Null(car.Dialled));
        // Its summary still opens, on the page it had before.
        Assert.Null(SetupDebrief.Build(RaceDebrief.Build(report, "Northstar")));
    }

    private static void RewriteVersion(string path, int? version)
    {
        JsonObject json = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
        json.Remove("SaveVersion");
        if (version is int value)
        {
            json["SaveVersion"] = value;
        }

        File.WriteAllText(path, json.ToJsonString());
    }

    private static NamePools Pools()
    {
        return new NamePools(
            Enumerable.Range(1, 12).Select(index => $"Team {index}").ToArray(),
            Enumerable.Range(1, 20).Select(index => $"Driver {index}").ToArray(),
            Enumerable.Range(1, 4).Select(index => $"Staff {index}").ToArray());
    }
}
