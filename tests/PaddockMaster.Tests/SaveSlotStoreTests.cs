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

    [Fact]
    public void FirstSaveLeavesNoBackupOrTemporaryFile()
    {
        var store = new SaveSlotStore(_directory);

        store.Save("Northstar Racing", CreateCareer("Northstar Racing").State);

        string path = store.PathFor("Northstar Racing");
        Assert.True(File.Exists(path));
        Assert.False(File.Exists(path + GameStore.BackupSuffix));
        Assert.False(File.Exists(path + GameStore.TemporarySuffix));
    }

    [Fact]
    public void ResavingKeepsThePreviousSaveAsABackup()
    {
        var store = new SaveSlotStore(_directory);
        GameSession session = CreateCareer("Northstar Racing");
        store.Save("Northstar Racing", session.State);
        string first = GameStore.Serialize(session.State);
        Assert.True(session.Execute(new AdvancePhaseCommand(GamePhase.Management)).Succeeded);

        store.Save("Northstar Racing", session.State);

        string path = store.PathFor("Northstar Racing");
        Assert.Equal(GameStore.Serialize(session.State), File.ReadAllText(path));
        Assert.Equal(first, File.ReadAllText(path + GameStore.BackupSuffix));
        Assert.False(File.Exists(path + GameStore.TemporarySuffix));
    }

    [Fact]
    public void SaveThatFailsPartWayLeavesTheLastSaveWhole()
    {
        var store = new SaveSlotStore(_directory);
        GameSession session = CreateCareer("Northstar Racing");
        store.Save("Northstar Racing", session.State);
        string saved = File.ReadAllText(store.PathFor("Northstar Racing"));
        Assert.True(session.Execute(new AdvancePhaseCommand(GamePhase.Management)).Succeeded);
        // A folder where the new save would be written makes the write fail.
        Directory.CreateDirectory(store.PathFor("Northstar Racing") + GameStore.TemporarySuffix);

        Assert.NotNull(Record.Exception(() => store.Save("Northstar Racing", session.State)));

        Assert.Equal(saved, File.ReadAllText(store.PathFor("Northstar Racing")));
        Assert.Equal("Northstar Racing", Assert.Single(store.List()).TeamName);
    }

    [Fact]
    public void LeftoverFilesFromAnInterruptedSaveAreNotListedOrInTheWay()
    {
        var store = new SaveSlotStore(_directory);
        Directory.CreateDirectory(_directory);
        string path = store.PathFor("Northstar Racing");
        File.WriteAllText(path + GameStore.TemporarySuffix, "{ half a save");
        File.WriteAllText(path + GameStore.BackupSuffix, "{ an old save");
        GameSession session = CreateCareer("Northstar Racing");

        store.Save("Northstar Racing", session.State);

        SaveSlotInfo slot = Assert.Single(store.List());
        Assert.True(slot.IsReadable);
        Assert.Equal(
            GameStore.Serialize(session.State),
            GameStore.Serialize(store.Load("Northstar Racing", CreatePools()).State));
    }

    [Fact]
    public void ResavingMovesTheCareerToTheTopOfTheList()
    {
        var store = new SaveSlotStore(_directory);
        GameSession older = CreateCareer("Older");
        store.Save("Older", older.State);
        File.SetLastWriteTimeUtc(store.PathFor("Older"), DateTime.UtcNow.AddHours(-2));
        store.Save("Newer", CreateCareer("Newer").State);
        File.SetLastWriteTimeUtc(store.PathFor("Newer"), DateTime.UtcNow.AddHours(-1));

        store.Save("Older", older.State);

        Assert.Equal(new[] { "Older", "Newer" }, store.List().Select(slot => slot.Name));
    }

    [Fact]
    public void DeleteRemovesTheSaveWithItsBackupAndLeavesOtherSlots()
    {
        var store = new SaveSlotStore(_directory);
        GameSession session = CreateCareer("Northstar Racing");
        store.Save("Northstar Racing", session.State);
        store.Save("Northstar Racing", session.State);
        string path = store.PathFor("Northstar Racing");
        File.WriteAllText(path + GameStore.TemporarySuffix, "{ half a save");
        store.Save("Other", CreateCareer("Other").State);

        store.Delete("Northstar Racing");

        Assert.False(store.Exists("Northstar Racing"));
        Assert.False(File.Exists(path + GameStore.BackupSuffix));
        Assert.False(File.Exists(path + GameStore.TemporarySuffix));
        Assert.Equal("Other", Assert.Single(store.List()).Name);
    }

    [Fact]
    public void DamagedSaveCanBeDeleted()
    {
        var store = new SaveSlotStore(_directory);
        Directory.CreateDirectory(_directory);
        File.WriteAllText(Path.Combine(_directory, "Broken.json"), "{ not json");

        store.Delete(Assert.Single(store.List()).Name);

        Assert.Empty(store.List());
    }

    [Fact]
    public void DeletingASlotThatIsNotThereDoesNothing()
    {
        var store = new SaveSlotStore(_directory);
        store.Save("Kept", CreateCareer("Kept").State);

        store.Delete("Never Saved");

        Assert.Equal("Kept", Assert.Single(store.List()).Name);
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
