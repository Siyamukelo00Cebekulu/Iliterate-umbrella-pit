using System.Globalization;
using PaddockMaster.Cli.RaceDisplay.Commands;
using PaddockMaster.Cli.RaceDisplay.Commentary;
using PaddockMaster.Core;
using CorePaceMode = PaddockMaster.Core.PaceMode;

namespace PaddockMaster.Cli.RaceDisplay.Session;

public sealed class RaceSimulationSession : IRaceSession
{
    private readonly object _sync = new();
    private readonly RaceSimulation _simulation;
    private readonly Guid _playerTeamId;
    private readonly string _playerTeamName;
    private readonly string[] _playerDriverNames;
    private readonly int _totalLaps;
    private readonly CommentaryService? _commentaryService;
    private readonly CommentaryContext _commentaryContext;
    private readonly List<ScheduledRaceCommand> _pendingPitCalls = new();
    private int _drainedEventCount;

    public RaceSimulationSession(
        RaceSimulation simulation,
        Guid playerTeamId,
        string playerTeamName,
        IReadOnlyList<string>? playerDriverNames = null,
        CommentaryService? commentaryService = null)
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
        _playerDriverNames = playerDriverNames?.ToArray() ?? Array.Empty<string>();
        _totalLaps = simulation.Events
            .OfType<RaceStartedEvent>()
            .Single()
            .LapCount;
        _commentaryService = commentaryService;
        _commentaryContext = new CommentaryContext(
            new HashSet<string>(new[] { playerTeamName }, StringComparer.OrdinalIgnoreCase));
    }

    public RaceSimulation Simulation => _simulation;

    public IReadOnlyList<ScheduledRaceCommand> CommandHistory
    {
        get
        {
            lock (_sync)
            {
                return _simulation.CommandHistory.ToArray();
            }
        }
    }

    public RaceView GetView(Guid teamId)
    {
        if (teamId != _playerTeamId)
        {
            throw new ArgumentException("The requested team is not the player team.", nameof(teamId));
        }

        lock (_sync)
        {
            RaceSimulationSnapshot snapshot = _simulation.GetSnapshot(_playerTeamName);
            RaceCarSnapshot[] cars = snapshot.Cars?.ToArray() ?? Array.Empty<RaceCarSnapshot>();
            RaceCarSnapshot[] ownCars = cars
                .Where(car => string.Equals(
                    car.TeamName,
                    _playerTeamName,
                    StringComparison.Ordinal))
                .ToArray();
            IReadOnlyList<RaceFuelAdvice> fuelAdvice =
                RaceStrategyAdvisor.GetFuelAdvice(snapshot, _playerTeamName, _totalLaps);
            IReadOnlyList<RaceTimingRow> timingRows = cars
                .Select(ToTimingRow)
                .ToArray();
            IReadOnlyList<RaceClassificationRow>? classification =
                snapshot.Status == RaceStatus.Finished
                    ? snapshot.Results.Select(result => new RaceClassificationRow(
                        result.Position,
                        result.DriverName ?? "Unknown driver",
                        result.TeamName,
                        result.LapsCompleted,
                        result.TotalTime,
                        result.Status)).ToArray()
                    : null;
            double? elapsedSeconds = cars
                .Where(car => !car.Retired)
                .Select(car => (double?)car.TotalTimeSeconds)
                .FirstOrDefault();

            return new RaceView(
                snapshot.CurrentLap,
                _totalLaps,
                elapsedSeconds is double time
                    ? TimeSpan.FromSeconds(time)
                    : null,
                snapshot.Status == RaceStatus.Finished
                    ? RaceSessionPhase.Finished
                    : RaceSessionPhase.Racing,
                RaceFlagState.Green,
                false,
                TimingRows: timingRows,
                OwnCars: ownCars.Select(ToOwnCarView).ToArray(),
                Telemetry: CreateTelemetryView(ownCars),
                Strategy: new RaceStrategyView(
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    Recommendation: fuelAdvice.LastOrDefault()?.Message),
                Battles: BuildBattles(cars, ownCars),
                Commentary: _commentaryService?.History,
                Radio: new RadioPanelView(
                    fuelAdvice.Count,
                    fuelAdvice.Select(advice => new RadioMessageView(
                        snapshot.CurrentLap,
                        null,
                        RadioMessageType.Engineer,
                        "Chief Engineer",
                        advice.DriverName,
                        advice.Message,
                        IsUnread: true,
                        NeedsReply: true,
                        QuickOptions: new[] { "Box next lap", "Conserve pace" }))
                        .ToArray()),
                Classification: classification);
        }
    }

    public IReadOnlyList<RaceEvent> DrainEvents()
    {
        lock (_sync)
        {
            IReadOnlyList<RaceEvent> events = _simulation.Events
                .Skip(_drainedEventCount)
                .ToArray();
            _drainedEventCount += events.Count;
            ProcessCommentary(events);
            return events;
        }
    }

    public RaceCommandSubmission Submit(PitWallCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);

        lock (_sync)
        {
            if (IsFinished)
            {
                return Reject("The race is already finished.");
            }

            return command switch
            {
                SetPaceCommand pace => SubmitPace(pace),
                PitCallCommand pit => SubmitPitCall(pit),
                CancelPitCallCommand cancel => CancelPitCall(cancel),
                ReplyToRadioCommand reply => ReplyToRadio(reply),
                SkipToEndCommand => SkipToEnd(),
                _ => Reject(
                    "This command is not supported by the current race simulation.")
            };
        }
    }

    public void Step()
    {
        lock (_sync)
        {
            if (IsFinished)
            {
                return;
            }

            _simulation.Step();
            int currentLap = _simulation.GetSnapshot().CurrentLap;
            _pendingPitCalls.RemoveAll(command => command.ApplyAtTick <= currentLap);
        }
    }

    public bool IsFinished
    {
        get
        {
            lock (_sync)
            {
                return _simulation.Status == RaceStatus.Finished;
            }
        }
    }

    private static RaceTimingRow ToTimingRow(RaceCarSnapshot car)
    {
        return new RaceTimingRow(
            Position: car.Position,
            CarNumber: null,
            DriverCode: null,
            DriverName: car.DriverName ?? "Unknown driver",
            TeamName: car.TeamName,
            GapToLeader: FormatTimeDelta(car.GapToLeaderSeconds),
            IntervalToAhead: FormatTimeDelta(car.IntervalToAheadSeconds),
            LastLap: FormatLapTime(car.LastLapTimeSeconds),
            BestLap: FormatLapTime(car.BestLapTimeSeconds),
            Sector1: null,
            Sector2: null,
            Sector3: null,
            Tyre: TyreCode(car.Tyre),
            TyreAge: car.TyreAgeLaps,
            PitStops: car.PitStops,
            PitStatus: car.Retired ? "Retired" : "OnTrack",
            PositionDelta: car.PositionDelta,
            BatteryPercent: null,
            PaceMode: car.PaceMode?.ToString(),
            IsPlayerCar: car.PaceMode.HasValue,
            TotalTime: FormatLapTime(car.TotalTimeSeconds));
    }

    private static OwnCarView ToOwnCarView(RaceCarSnapshot car)
    {
        return new OwnCarView(
        DriverName: car.DriverName ?? "Unknown driver",
        TyreCompound: car.Tyre,
        TyreAgeLaps: car.TyreAgeLaps,
        TyreWearPercent: null,
        TyreTemperatureCelsius: null,
        FuelMassKg: car.FuelMassKg,
        FuelLapsRemaining: car.FuelLapsRemaining,
        FuelBurnKgPerLap: car.FuelBurnKgPerLap,
        FuelMix: null,
        BatteryChargePercent: null,
        BatteryDeploymentMode: null,
        PaceMode: car.PaceMode?.ToString(),
        EngineHealthPercent: null,
        BrakeHealthPercent: null,
        GearboxHealthPercent: null,
        EngineTemperatureCelsius: null,
        BrakeTemperatureCelsius: null,
        GearboxTemperatureCelsius: null,
        DamagePercent: null,
        CurrentStintPlan: null,
        ObedienceHint: null,
        MoodHint: null,
        TyreCliffWindow: null,
        FuelMarginToFinish: null);
    }

    private static TelemetryView CreateTelemetryView(
        IReadOnlyList<RaceCarSnapshot> ownCars)
    {
        RaceCarSnapshot? selectedCar = ownCars.FirstOrDefault();
        if (selectedCar?.LapTimes is not { Count: > 0 } lapTimes)
        {
            return new TelemetryView(null, Array.Empty<TelemetrySampleView>(), null);
        }

        TelemetrySampleView[] samples = lapTimes
            .Select(lapTime => new TelemetrySampleView(
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                lapTime))
            .ToArray();
        return new TelemetryView(samples[^1], samples, null);
    }

    private static IReadOnlyList<BattleTargetView> BuildBattles(
        IReadOnlyList<RaceCarSnapshot> cars,
        IReadOnlyList<RaceCarSnapshot> ownCars)
    {
        var battles = new List<BattleTargetView>();
        foreach (RaceCarSnapshot ownCar in ownCars)
        {
            RaceCarSnapshot? ahead = cars.FirstOrDefault(car =>
                car.Position == ownCar.Position - 1 &&
                car.TeamName != ownCar.TeamName);
            if (ahead is not null && ownCar.IntervalToAheadSeconds is double aheadGap)
            {
                battles.Add(new BattleTargetView(
                    BattleTargetRelation.Ahead,
                    ahead.DriverName ?? ahead.TeamName,
                    FormatTimeDelta(aheadGap),
                    null,
                    null,
                    null));
            }

            RaceCarSnapshot? behind = cars.FirstOrDefault(car =>
                car.Position == ownCar.Position + 1 &&
                car.TeamName != ownCar.TeamName);
            if (behind is not null && behind.IntervalToAheadSeconds is double behindGap)
            {
                battles.Add(new BattleTargetView(
                    BattleTargetRelation.Behind,
                    behind.DriverName ?? behind.TeamName,
                    FormatTimeDelta(behindGap),
                    null,
                    null,
                    null));
            }
        }

        return battles;
    }

    private RaceCommandSubmission SubmitPace(SetPaceCommand command)
    {
        if (!TryResolveDriver(command.CarNumber, out string? driverName, out string? error))
        {
            return Reject(error!);
        }

        CorePaceMode? mode = command.Mode switch
        {
            PitWallPaceMode.Push => CorePaceMode.Push,
            PitWallPaceMode.Standard => CorePaceMode.Neutral,
            PitWallPaceMode.Conserve => CorePaceMode.Conserve,
            _ => null
        };
        if (mode is null)
        {
            return Reject("Tyre-save and fuel-save pace modes are not modeled by Core.");
        }

        int tick = _simulation.GetSnapshot().CurrentLap + 1;
        if (!TryQueue(
            new SetPaceModeCommand(mode.Value, _playerTeamName, driverName),
            tick))
        {
            return Reject("There are no race ticks remaining for this command.");
        }

        return new RaceCommandSubmission(
            RaceCommandSubmissionStatus.Queued,
            tick);
    }

    private RaceCommandSubmission SubmitPitCall(PitCallCommand command)
    {
        if (!TryResolveDriver(command.CarNumber, out string? driverName, out string? error))
        {
            return Reject(error!);
        }

        TyreCompound? tyre = command.Tyre switch
        {
            null => null,
            PitWallTyre.Soft => TyreCompound.Soft,
            PitWallTyre.Medium => TyreCompound.Medium,
            PitWallTyre.Hard => TyreCompound.Hard,
            _ => null
        };
        if (command.Tyre is PitWallTyre.Intermediate or PitWallTyre.Wet)
        {
            return Reject("Intermediate and wet tyres are not modeled by Core.");
        }

        int currentLap = _simulation.GetSnapshot().CurrentLap;
        int tick = currentLap + command.LapsFromNow + 1;
        if (!TryQueue(
            new PitCommand(tyre, _playerTeamName, driverName),
            tick,
            out ScheduledRaceCommand? queued))
        {
            return Reject("The requested pit lap is after the end of the race.");
        }

        _pendingPitCalls.Add(queued!);
        return new RaceCommandSubmission(RaceCommandSubmissionStatus.Queued, tick);
    }

    private RaceCommandSubmission CancelPitCall(CancelPitCallCommand command)
    {
        if (!TryResolveDriver(command.CarNumber, out string? driverName, out string? error))
        {
            return Reject(error!);
        }

        ScheduledRaceCommand[] matching = _pendingPitCalls
            .Where(scheduled => scheduled.Command is PitCommand pit &&
                (driverName is null || pit.DriverName == driverName))
            .ToArray();
        if (matching.Length == 0)
        {
            return Reject("There is no matching pending pit call to cancel.");
        }

        foreach (ScheduledRaceCommand scheduled in matching)
        {
            _simulation.CancelQueuedCommand(scheduled);
            _pendingPitCalls.Remove(scheduled);
        }

        return new RaceCommandSubmission(RaceCommandSubmissionStatus.Accepted);
    }

    private RaceCommandSubmission ReplyToRadio(ReplyToRadioCommand command)
    {
        if (command.CarNumber is < 1 or > 2 ||
            command.CarNumber > _playerDriverNames.Length)
        {
            return Reject($"Car {command.CarNumber} is not available for the player team.");
        }

        RaceSimulationSnapshot snapshot = _simulation.GetSnapshot(_playerTeamName);
        string driverName = _playerDriverNames[command.CarNumber - 1];
        RaceFuelAdvice? advice = RaceStrategyAdvisor
            .GetFuelAdvice(snapshot, _playerTeamName, _totalLaps)
            .FirstOrDefault(candidate => candidate.DriverName == driverName);
        if (advice is null)
        {
            return Reject("There is no active radio recommendation for that car.");
        }

        return command.OptionNumber switch
        {
            1 => SubmitPitCall(new PitCallCommand(
                command.CarNumber,
                0,
                PitWallTyre.Medium)),
            2 => SubmitPace(new SetPaceCommand(
                command.CarNumber,
                PitWallPaceMode.Conserve)),
            _ => Reject("That radio reply option is not available.")
        };
    }

    private RaceCommandSubmission SkipToEnd()
    {
        _simulation.RunToEnd();
        _pendingPitCalls.Clear();
        return new RaceCommandSubmission(RaceCommandSubmissionStatus.Accepted);
    }

    private bool TryQueue(
        RaceCommand command,
        int tick,
        out ScheduledRaceCommand? scheduled)
    {
        scheduled = null;
        if (tick <= _simulation.GetSnapshot().CurrentLap || tick > _totalLaps)
        {
            return false;
        }

        _simulation.QueueCommand(command, tick);
        scheduled = _simulation.CommandHistory[^1];
        return true;
    }

    private bool TryQueue(RaceCommand command, int tick)
    {
        return TryQueue(command, tick, out _);
    }

    private bool TryResolveDriver(
        int? carNumber,
        out string? driverName,
        out string? error)
    {
        driverName = null;
        error = null;
        if (carNumber is null)
        {
            return true;
        }

        if (carNumber.Value is < 1 or > 2 ||
            carNumber.Value > _playerDriverNames.Length)
        {
            error = $"Car {carNumber.Value} is not available for the player team.";
            return false;
        }

        driverName = _playerDriverNames[carNumber.Value - 1];
        return true;
    }

    private void ProcessCommentary(IReadOnlyList<RaceEvent> events)
    {
        if (_commentaryService is null || events.Count == 0)
        {
            return;
        }

        var tickEvents = new List<RaceEvent>();
        foreach (RaceEvent raceEvent in events)
        {
            tickEvents.Add(raceEvent);
            if (raceEvent is LapCompletedEvent)
            {
                _commentaryService.ProcessTick(tickEvents, _commentaryContext);
                tickEvents.Clear();
            }
        }

        if (tickEvents.Count > 0)
        {
            _commentaryService.ProcessTick(tickEvents, _commentaryContext);
        }
    }

    private static RaceCommandSubmission Reject(string reason)
    {
        return new RaceCommandSubmission(
            RaceCommandSubmissionStatus.Rejected,
            Reason: reason);
    }

    private static string TyreCode(TyreCompound tyre)
    {
        return tyre switch
        {
            TyreCompound.Soft => "S",
            TyreCompound.Medium => "M",
            TyreCompound.Hard => "H",
            _ => throw new ArgumentOutOfRangeException(nameof(tyre), tyre, null)
        };
    }

    private static string? FormatLapTime(double? seconds)
    {
        return seconds is double value
            ? TimeSpan.FromSeconds(value).ToString(
                @"m\:ss\.fff",
                CultureInfo.InvariantCulture)
            : null;
    }

    private static string? FormatTimeDelta(double? seconds)
    {
        return seconds is double value
            ? $"{(value >= 0 ? "+" : string.Empty)}{value.ToString("0.000", CultureInfo.InvariantCulture)}s"
            : null;
    }
}
