using PaddockMaster.Core;

namespace PaddockMaster.Tests;

public sealed class SaveSlotStoreTests : IDisposable
{
    private readonly string _directory = Path.Combine(
        Path.GetTempPath(),
        "paddock-master-tests",
        Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public void SavedCareerLoadsBackIntoTheSameState()
    {
        var store = new SaveSlotStore(_directory);
        GameSession session = CreateCareer("Northstar Racing");

        store.Save("Northstar Racing", session.State);
        GameSession loaded = store.Load("Northstar Racing", CreatePools());

        Assert.Equal(GameStore.Serialize(session.State), GameStore.Serialize(loaded.State));
    }

    [Fact]
    public void ListShowsEachCareerNewestFirstWithItsProgress()
    {
        var store = new SaveSlotStore(_directory);
        store.Save("Older", CreateCareer("Older").State);
        File.SetLastWriteTimeUtc(store.PathFor("Older"), DateTime.UtcNow.AddHours(-1));
        GameSession seasonCareer = CreateCareer("Newer");
        Assert.True(seasonCareer.Execute(new AdvancePhaseCommand(GamePhase.Management)).Succeeded);
        Assert.True(seasonCareer.Execute(new StartSeasonCommand(8, 8)).Succeeded);
        store.Save("Newer", seasonCareer.State);

        IReadOnlyList<SaveSlotInfo> slots = store.List();

        Assert.Equal(new[] { "Newer", "Older" }, slots.Select(slot => slot.Name));
        Assert.Equal("Newer", slots[0].TeamName);
        Assert.Equal(1, slots[0].Round);
        Assert.Equal(10, slots[0].RoundCount);
        Assert.Null(slots[1].Round);
    }

    [Fact]
    public void DamagedSaveIsListedButMarkedUnreadable()
    {
        var store = new SaveSlotStore(_directory);
        Directory.CreateDirectory(_directory);
        File.WriteAllText(Path.Combine(_directory, "Broken.json"), "{ not json");

        SaveSlotInfo slot = Assert.Single(store.List());

        Assert.Equal("Broken", slot.Name);
        Assert.False(slot.IsReadable);
    }

    [Fact]
    public void MissingSaveDirectoryMeansNoSlots()
    {
        Assert.Empty(new SaveSlotStore(_directory).List());
    }

    [Theory]
    [InlineData("Northstar Racing", "Northstar Racing")]
    [InlineData("A/B:C*?", "A_B_C__")]
    [InlineData("  Trailing dots.. ", "Trailing dots")]
    public void SlotNamesBecomeSafeFileNames(string slotName, string expected)
    {
        Assert.Equal(expected, SaveSlotStore.ToFileName(slotName));
    }

    private static GameSession CreateCareer(string teamName)
    {
        GameSession session = GameSession.Create(42, CreatePools());
        Assert.True(session.Execute(new CreateTeamCommand(teamName)).Succeeded);
        return session;
    }

    private static NamePools CreatePools()
    {
        return ContentLoader.LoadNamePools(
            Path.Combine(AppContext.BaseDirectory, "content", "name-pools.json"));
    }
}
