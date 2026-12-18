using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace PaddockMaster.Core;

public static class GameStore
{
    /// <summary>Added to a save's path for the save it replaced.</summary>
    public const string BackupSuffix = ".bak";

    /// <summary>Added to a save's path while the new save is being written.</summary>
    public const string TemporarySuffix = ".tmp";

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true
    };

    /// <summary>
    /// Writes the save in full to a file beside it, flushes that to disk, and
    /// only then swaps it in, so a crash or power cut part-way through leaves
    /// the old save whole. The save it replaces is kept with
    /// <see cref="BackupSuffix"/>.
    /// </summary>
    public static void Save(string path, GameState state)
    {
        string? directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        byte[] bytes = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(Serialize(state));
        string temporary = path + TemporarySuffix;
        using (var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            stream.Write(bytes);
            stream.Flush(flushToDisk: true);
        }

        if (File.Exists(path))
        {
            File.Replace(temporary, path, path + BackupSuffix, ignoreMetadataErrors: true);
        }
        else
        {
            File.Move(temporary, path);
        }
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
