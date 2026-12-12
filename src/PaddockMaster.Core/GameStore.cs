using System.Text.Json;
using System.Text.Json.Nodes;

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

        JsonObject save = JsonNode.Parse(File.ReadAllText(path)) as JsonObject
            ?? throw new InvalidDataException("Saved game is empty or invalid.");
        SaveMigrations.Upgrade(save);
        return save.Deserialize<GameState>(Options)
            ?? throw new InvalidDataException("Saved game is empty or invalid.");
    }

    public static GameSession Restore(string path, NamePools namePools)
    {
        return GameSession.Restore(Load(path), namePools);
    }
}
