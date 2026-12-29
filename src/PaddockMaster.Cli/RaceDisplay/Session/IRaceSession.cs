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

/// <param name="DriverName">The driver the order went to, so the answer can name them.</param>
/// <param name="Order">What a radio reply ordered; null when it ordered nothing.</param>
/// <param name="KeepsPace">The reply turned down a change of pace rather than a stop.</param>
public sealed record RaceCommandSubmission(
    RaceCommandSubmissionStatus Status,
    int? AppliesAtTick = null,
    string? Reason = null,
    int? AppliesOnLap = null,
    string? DriverName = null,
    PitWallCommand? Order = null,
    bool KeepsPace = false);
