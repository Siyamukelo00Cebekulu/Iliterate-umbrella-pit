using System.Diagnostics.CodeAnalysis;
using PaddockMaster.Core;

namespace PaddockMaster.Cli;

/// <summary>
/// <c>--saves &lt;folder&gt;</c>: keeps careers in another folder than the
/// player's own. Tutorial progress and crash logs go beside that folder.
/// </summary>
public static class SaveFolderOption
{
    public const string Name = "--saves";

    /// <summary>
    /// The folder to use. Fails when the option has no folder after it: the
    /// game must not fall back to the player's own saves without saying so.
    /// </summary>
    public static bool TryParse(
        IReadOnlyList<string> arguments,
        out string folder,
        [NotNullWhen(false)] out string? error)
    {
        folder = SaveSlotStore.DefaultDirectory;
        error = null;
        for (int index = 0; index < arguments.Count; index++)
        {
            if (!arguments[index].Equals(Name, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            string? value = index + 1 < arguments.Count ? arguments[index + 1] : null;
            if (string.IsNullOrWhiteSpace(value) || value.StartsWith("--", StringComparison.Ordinal))
            {
                error = $"{Name} needs a folder, for example: {Name} my-careers";
                return false;
            }

            folder = Path.GetFullPath(value);
            return true;
        }

        return true;
    }
}
