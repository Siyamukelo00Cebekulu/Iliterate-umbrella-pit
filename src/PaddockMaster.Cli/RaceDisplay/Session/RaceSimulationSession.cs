using System.Globalization;
using PaddockMaster.Cli.RaceDisplay.Commands;
using PaddockMaster.Core;

namespace PaddockMaster.Cli.RaceDisplay.Session;

public sealed class RaceSimulationSession : IRaceSession
{
    private readonly RaceSimulation _simulation;
    private readonly Guid _playerTeamId;
    private readonly string _playerTeamName;
    private readonly int _totalLaps;
    private int _drainedEventCount;

    public RaceSimulationSession(
        RaceSimulation simulation,
        Guid playerTeamId,
        string playerTeamName)
    {
        ArgumentNullException.ThrowIfNull(simulation);
        ArgumentException.ThrowIfNullOrWhiteSpace(playerTeamName);
        if (simulation.Status is not (RaceStatus.Racing or RaceStatus.Finished))
        {
            throw new ArgumentException(
                "The race must be started before it can be displayed.",
                nameof(simulation));
        }

        _simulation = simulation;
        _playerTeamId = playerTeamId;
        _playerTeamName = playerTeamName;
        _totalLaps = simulation.Events
            .OfType<RaceStartedEvent>()
            .Single()
            .LapCount;
    }

    public RaceSimulation Simulation => _simulation;

    public RaceView GetView(Guid teamId)
    {
        if (teamId != _playerTeamId)
        {
            throw new ArgumentException("The requested team is not the player team.", nameof(teamId));
        }

        RaceSimulationSnapshot snapshot = _simulation.GetSnapshot();
        IReadOnlyList<RaceResult> results = snapshot.Results;
        IReadOnlyList<RaceTimingRow> timingRows = results
            .Select(result => new RaceTimingRow(
                Position: result.Position,
                CarNumber: null,
                DriverCode: null,
                DriverName: result.DriverName ?? "Unknown driver",
                TeamName: result.TeamName,
                GapToLeader: null,
                IntervalToAhead: null,
                LastLap: null,
                BestLap: null,
                Sector1: null,
                Sector2: null,
                Sector3: null,
                Tyre: null,
                TyreAge: null,
                PitStops: null,
                PitStatus: null,
                PositionDelta: null,
                BatteryPercent: null,
                PaceMode: null,
                IsPlayerCar: result.TeamName == _playerTeamName,
                TotalTime: FormatTotalTime(result.TotalTime)))
            .ToArray();
        IReadOnlyList<RaceClassificationRow>? classification =
            snapshot.Status == RaceStatus.Finished
                ? results.Select(result => new RaceClassificationRow(
                    result.Position,
                    result.DriverName ?? "Unknown driver",
                    result.TeamName,
                    result.LapsCompleted,
                    result.TotalTime,
                    result.Status)).ToArray()
                : null;

        return new RaceView(
            snapshot.CurrentLap,
            _totalLaps,
            null,
            snapshot.Status == RaceStatus.Finished
                ? RaceSessionPhase.Finished
                : RaceSessionPhase.Racing,
            RaceFlagState.Green,
            false,
            TimingRows: timingRows,
            Classification: classification);
    }

    public IReadOnlyList<RaceEvent> DrainEvents()
    {
        IReadOnlyList<RaceEvent> events = _simulation.Events
            .Skip(_drainedEventCount)
            .ToArray();
        _drainedEventCount += events.Count;
        return events;
    }

    public RaceCommandSubmission Submit(PitWallCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        return new RaceCommandSubmission(
            RaceCommandSubmissionStatus.Rejected,
            Reason: "Race commands are unavailable in this display.");
    }

    public void Step()
    {
        if (!IsFinished)
        {
            _simulation.Step();
        }
    }

    public bool IsFinished => _simulation.Status == RaceStatus.Finished;

    private static string FormatTotalTime(double totalTime)
    {
        return $"{totalTime.ToString("F3", CultureInfo.InvariantCulture)}s";
    }
}
