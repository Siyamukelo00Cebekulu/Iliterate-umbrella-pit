using PaddockMaster.Core;
using PaddockMaster.Cli.RaceDisplay.Commands;

namespace PaddockMaster.Cli.RaceDisplay.Session;

public interface IRaceSession
{
    RaceView GetView(Guid teamId);

    /// <summary>
    /// Returns the view with car-specific panels (telemetry, strategy) for the
    /// selected car. Sessions without per-car panels can ignore the selection.
    /// </summary>
    RaceView GetView(Guid teamId, int selectedCarNumber) => GetView(teamId);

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
