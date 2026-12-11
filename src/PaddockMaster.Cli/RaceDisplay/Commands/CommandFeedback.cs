using PaddockMaster.Cli.RaceDisplay.Session;

namespace PaddockMaster.Cli.RaceDisplay.Commands;

public static class CommandFeedback
{
    public static string Format(CommandParseResult result)
    {
        if (!result.Succeeded)
        {
            string error = result.Error ?? "Invalid command.";
            return string.IsNullOrWhiteSpace(result.Hint)
                ? $"INVALID: {error}"
                : $"INVALID: {error} Hint: {result.Hint}";
        }

        return "READY TO SUBMIT";
    }

    public static string Format(RaceCommandSubmission submission)
    {
        return submission.Status switch
        {
            RaceCommandSubmissionStatus.Accepted => "ACCEPTED",
            RaceCommandSubmissionStatus.Queued when
                (submission.AppliesOnLap ?? submission.AppliesAtTick) is int lap =>
                $"QUEUED · applies on lap {lap}",
            RaceCommandSubmissionStatus.Queued => "QUEUED",
            RaceCommandSubmissionStatus.Rejected =>
                $"REJECTED: {submission.Reason ?? "Command rejected."}",
            _ => throw new ArgumentOutOfRangeException(
                nameof(submission),
                submission.Status,
                "Unknown command submission status.")
        };
    }

    public static string PendingPit(PitCallCommand? command)
    {
        if (command is null)
        {
            return string.Empty;
        }

        string timing = command.LapsFromNow == 0
            ? "BOX THIS LAP"
            : $"BOX IN {command.LapsFromNow}";
        string? tyre = command.Tyre switch
        {
            PitWallTyre.Soft => "SOFT",
            PitWallTyre.Medium => "MEDIUM",
            PitWallTyre.Hard => "HARD",
            PitWallTyre.Intermediate => "INTER",
            PitWallTyre.Wet => "WET",
            null => null,
            _ => throw new ArgumentOutOfRangeException(nameof(command), command.Tyre, null)
        };
        return tyre is null ? timing : $"{timing} · {tyre}";
    }
}
