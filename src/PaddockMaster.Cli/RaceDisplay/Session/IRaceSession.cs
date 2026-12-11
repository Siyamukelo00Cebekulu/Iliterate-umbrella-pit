using PaddockMaster.Core;
using PaddockMaster.Cli.RaceDisplay.Commands;

namespace PaddockMaster.Cli.RaceDisplay.Session;

public interface IRaceSession
{
    RaceView GetView(Guid teamId);

    IReadOnlyList<RaceEvent> DrainEvents();

    RaceCommandSubmission Submit(PitWallCommand command);

    void Step();

    bool IsFinished { get; }
}

public enum RaceCommandSubmissionStatus
{
    Accepted,
    Queued,
    Rejected
}

public sealed record RaceCommandSubmission(
    RaceCommandSubmissionStatus Status,
    int? AppliesAtTick = null,
    string? Reason = null,
    int? AppliesOnLap = null);
