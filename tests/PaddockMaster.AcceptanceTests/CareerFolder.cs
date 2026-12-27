using System.Text.Json;
using PaddockMaster.Core;

namespace PaddockMaster.AcceptanceTests;

/// <summary>A folder of careers for one test, deleted with it.</summary>
internal sealed class CareerFolder : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"paddock-acceptance-{Guid.NewGuid():N}");

    public string Saves => Path.Combine(_folder, "saves");

    public SaveSlotStore Slots => new(Saves);

    public static NamePools Pools => JsonSerializer.Deserialize<NamePools>(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "content", "name-pools.json")))!;

    /// <summary>What the game saved, read back as the game reads it.</summary>
    public GameState Load(string slot) => Slots.Load(slot, Pools).State;

    /// <summary>No crash was logged beside the saves.</summary>
    public void AssertNoCrash() => Assert.False(Directory.Exists(Path.Combine(_folder, "logs")), "The game wrote a crash log.");

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }
}
