using System.Text.Json;

namespace PaddockMaster.Core;

public static class GameStore
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true
    };

    public static void Save(string path, GameState state)
    {
        string? directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        File.WriteAllText(path, Serialize(state));
    }

    /// <summary>The exact text <see cref="Save"/> writes; used to detect unsaved changes.</summary>
    public static string Serialize(GameState state)
    {
        return JsonSerializer.Serialize(state, Options);
    }

    public static GameState Load(string path)
    {
        if (!File.Exists(path))
        {
            throw new FileNotFoundException("Saved game was not found.", path);
        }

        GameState state = JsonSerializer.Deserialize<GameState>(File.ReadAllText(path), Options)
            ?? throw new InvalidDataException("Saved game is empty or invalid.");
        return SaveMigrations.Upgrade(state);
    }

    public static GameSession Restore(string path, NamePools namePools)
    {
        return GameSession.Restore(Load(path), namePools);
    }
}
