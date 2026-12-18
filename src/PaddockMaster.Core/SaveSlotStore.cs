using System.Text;

namespace PaddockMaster.Core;

/// <summary>A save slot as listed on the load screen.</summary>
public sealed record SaveSlotInfo(
    string Name,
    string FilePath,
    string? TeamName,
    GamePhase? Phase,
    int? Round,
    int? RoundCount,
    DateTime SavedAtUtc,
    string? Error = null)
{
    public bool IsReadable => Error is null;
}

/// <summary>
/// Named save slots, one JSON file per slot in a single directory. Slot names
/// are what the player sees; file names are a safe form of the slot name.
/// </summary>
public sealed class SaveSlotStore
{
    private const string Extension = ".json";

    public SaveSlotStore(string directory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        Directory = directory;
    }

    public string Directory { get; }

    public static string DefaultDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "PaddockMaster",
        "saves");

    /// <summary>Lists slots, most recently saved first. Unreadable files are listed with an error.</summary>
    public IReadOnlyList<SaveSlotInfo> List()
    {
        if (!System.IO.Directory.Exists(Directory))
        {
            return Array.Empty<SaveSlotInfo>();
        }

        return System.IO.Directory
            .EnumerateFiles(Directory, "*" + Extension)
            .Select(Describe)
            .OrderByDescending(slot => slot.SavedAtUtc)
            .ThenBy(slot => slot.Name, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    public bool Exists(string slotName)
    {
        return File.Exists(PathFor(slotName));
    }

    public void Save(string slotName, GameState state)
    {
        GameStore.Save(PathFor(slotName), state);
    }

    public GameSession Load(string slotName, NamePools namePools)
    {
        return GameStore.Restore(PathFor(slotName), namePools);
    }

    /// <summary>
    /// Deletes a slot with its backup and any file a broken-off save left
    /// behind. A slot that does not exist is not an error.
    /// </summary>
    public void Delete(string slotName)
    {
        string path = PathFor(slotName);
        File.Delete(path);
        File.Delete(path + GameStore.BackupSuffix);
        File.Delete(path + GameStore.TemporarySuffix);
    }

    public string PathFor(string slotName)
    {
        return Path.Combine(Directory, ToFileName(slotName) + Extension);
    }

    /// <summary>Turns a slot name into a file name that is safe on Windows and Linux.</summary>
    public static string ToFileName(string slotName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(slotName);
        char[] invalid = Path.GetInvalidFileNameChars()
            .Concat(new[] { '<', '>', ':', '"', '/', '\\', '|', '?', '*' })
            .ToArray();
        var builder = new StringBuilder(slotName.Length);
        foreach (char character in slotName.Trim())
        {
            builder.Append(invalid.Contains(character) || char.IsControl(character)
                ? '_'
                : character);
        }

        string name = builder.ToString().TrimEnd('.', ' ');
        return name.Length == 0 ? "save" : name[..Math.Min(name.Length, 64)];
    }

    private static SaveSlotInfo Describe(string path)
    {
        string name = Path.GetFileNameWithoutExtension(path);
        DateTime savedAt = File.GetLastWriteTimeUtc(path);
        try
        {
            GameState state = GameStore.Load(path);
            Season? season = state.Season;
            int? round = season is null
                ? null
                : Math.Min(season.CurrentEventIndex + 1, season.Calendar.Count);
            return new SaveSlotInfo(
                name,
                path,
                state.PlayerTeam?.Name,
                state.Phase,
                round,
                season?.Calendar.Count,
                savedAt);
        }
        catch (Exception exception) when (exception is IOException or
            InvalidDataException or System.Text.Json.JsonException or
            UnauthorizedAccessException)
        {
            return new SaveSlotInfo(name, path, null, null, null, null, savedAt, exception.Message);
        }
    }
}
