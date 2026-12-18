using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using PaddockMaster.Cli.Title;
using PaddockMaster.Core;
using Spectre.Console;
using Spectre.Console.Rendering;

namespace PaddockMaster.Cli;

/// <summary>What happened to the career when the game crashed.</summary>
public enum RecoveryKind
{
    /// <summary>No career was open (title screen, start-up).</summary>
    NoCareer,

    /// <summary>The career had nothing unsaved.</summary>
    UpToDate,

    /// <summary>Unsaved progress went into a slot of its own.</summary>
    Recovered,

    /// <summary>Unsaved progress could not be written.</summary>
    Failed
}

public sealed record CareerRecovery(RecoveryKind Kind, string? SavedSlot = null, string? RecoveredSlot = null);

/// <summary>
/// What the game does when an error it did not expect reaches the top: keep
/// the career's unsaved progress in a slot of its own, write the error to a
/// log file, and tell the player both in plain words. None of it throws, so
/// a second failure never hides the first.
/// </summary>
public static class CrashReport
{
    /// <summary>
    /// The longest part of a slot name kept in front of the recovered suffix,
    /// so the suffix is never cut off by the 64-character file-name limit.
    /// </summary>
    private const int MaxCareerNameLength = 40;

    private static readonly Regex RecoveredSuffix = new(
        @" \(recovered(?: \d+)?\)$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>Crash logs sit beside the saves folder, like tutorial progress.</summary>
    public static string LogDirectoryFor(string saveDirectory)
    {
        string root = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(saveDirectory))
            ?? saveDirectory;
        return Path.Combine(root, "logs");
    }

    /// <summary>
    /// Saves the career as it stood at the crash in a new slot, leaving the
    /// last save as it was: a command that failed part-way may have left the
    /// state half-changed, so the player chooses which one to carry on with.
    /// </summary>
    public static CareerRecovery SaveRecovery(SaveSlotStore slots, string slotName, GameState state)
    {
        try
        {
            string text = GameStore.Serialize(state);
            string savedPath = slots.PathFor(slotName);
            if (File.Exists(savedPath) && File.ReadAllText(savedPath) == text)
            {
                return new CareerRecovery(RecoveryKind.UpToDate, slotName);
            }

            string recovered = RecoveryName(slots, slotName);
            slots.Save(recovered, state);
            return new CareerRecovery(RecoveryKind.Recovered, slotName, recovered);
        }
        catch (Exception)
        {
            // The state that crashed may not even serialize; the last save is still there.
            return new CareerRecovery(RecoveryKind.Failed, slotName);
        }
    }

    /// <summary>
    /// "Team (recovered)", or "Team (recovered 2)" when the career being
    /// played is itself "Team (recovered)", so the recovery never lands on
    /// the slot in play.
    /// </summary>
    public static string RecoveryName(SaveSlotStore slots, string slotName)
    {
        string career = RecoveredSuffix.Replace(slotName.Trim(), string.Empty);
        career = career[..Math.Min(career.Length, MaxCareerNameLength)].TrimEnd();
        string first = $"{career} (recovered)";
        bool firstIsInPlay = string.Equals(
            Path.GetFullPath(slots.PathFor(first)),
            Path.GetFullPath(slots.PathFor(slotName)),
            StringComparison.OrdinalIgnoreCase);
        return firstIsInPlay ? $"{career} (recovered 2)" : first;
    }

    /// <summary>Writes the crash log and returns its path, or null when it could not be written.</summary>
    public static string? WriteLog(
        string directory,
        Exception exception,
        string version,
        DateTime now,
        CareerRecovery recovery)
    {
        try
        {
            Directory.CreateDirectory(directory);
            string path = Path.Combine(directory, $"crash-{now:yyyyMMdd-HHmmss}.txt");
            var text = new StringBuilder()
                .AppendLine($"Paddock Master {version} crash report")
                .AppendLine($"Time:    {now:yyyy-MM-dd HH:mm:ss}")
                .AppendLine($"OS:      {RuntimeInformation.OSDescription}")
                .AppendLine($"Runtime: {RuntimeInformation.FrameworkDescription}")
                .AppendLine($"Career:  {recovery.SavedSlot ?? "(none open)"}")
                .AppendLine($"Recovery: {recovery.Kind}{(recovery.RecoveredSlot is null ? string.Empty : $" -> {recovery.RecoveredSlot}")}")
                .AppendLine()
                .AppendLine(exception.ToString());
            File.WriteAllText(path, text.ToString());
            return path;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>The screen the player sees before the game closes.</summary>
    public static IRenderable Build(Exception exception, CareerRecovery recovery, string? logPath)
    {
        var lines = new List<string>
        {
            RetroPalette.Bright("PADDOCK MASTER HIT A PROBLEM AND HAS TO CLOSE"),
            string.Empty
        };

        switch (recovery.Kind)
        {
            case RecoveryKind.Recovered:
                lines.Add(RetroPalette.Normal($"Your unsaved progress is in a new save slot, \"{recovery.RecoveredSlot}\"."));
                lines.Add(RetroPalette.Normal($"Your last save, \"{recovery.SavedSlot}\", is untouched."));
                lines.Add(RetroPalette.Normal("Load either one from the title screen."));
                break;
            case RecoveryKind.UpToDate:
                lines.Add(RetroPalette.Normal($"Nothing was unsaved. Your career is in the save slot \"{recovery.SavedSlot}\"."));
                break;
            case RecoveryKind.Failed:
                lines.Add(RetroPalette.Normal("Your unsaved progress could not be kept."));
                lines.Add(RetroPalette.Normal($"Your last save, \"{recovery.SavedSlot}\", is untouched."));
                break;
            default:
                lines.Add(RetroPalette.Normal("Your saved careers are untouched."));
                break;
        }

        lines.Add(string.Empty);
        if (logPath is null)
        {
            lines.Add(RetroPalette.Normal("No error report could be written. The error was:"));
        }
        else
        {
            lines.Add(RetroPalette.Normal("A report of the error was written to:"));
            lines.Add(RetroPalette.Bright(logPath));
            lines.Add(RetroPalette.Normal("Sending it with a note of what you were doing helps get it fixed."));
            lines.Add(string.Empty);
        }

        lines.Add(RetroPalette.Dim($"{exception.GetType().Name}: {exception.Message}"));
        lines.Add(string.Empty);
        lines.Add(RetroPalette.Dim("Press any key to close."));
        // One markup block, so the empty lines between the parts are kept.
        return new Padder(new Markup(string.Join('\n', lines)), new Padding(1, 1, 1, 0));
    }
}
