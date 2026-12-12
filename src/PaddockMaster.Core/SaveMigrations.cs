namespace PaddockMaster.Core;

/// <summary>
/// Brings saved games up to the current format when they load, one version at
/// a time, so careers survive changes to the game model.
/// </summary>
public static class SaveMigrations
{
    /// <summary>
    /// Version history:
    /// 0 - saves written before versioning (power/aero/reliability car).
    /// 1 - same model, stamped with a version.
    /// </summary>
    public const int CurrentVersion = 1;

    public static GameState Upgrade(GameState state)
    {
        if (state.SaveVersion > CurrentVersion)
        {
            throw new InvalidDataException(
                $"This save was made by a newer version of Paddock Master (save version {state.SaveVersion}).");
        }

        GameState upgraded = state;
        while (upgraded.SaveVersion < CurrentVersion)
        {
            upgraded = upgraded.SaveVersion switch
            {
                0 => upgraded with { SaveVersion = 1 },
                _ => throw new InvalidDataException(
                    $"No upgrade exists from save version {upgraded.SaveVersion}.")
            };
        }

        return upgraded;
    }
}
