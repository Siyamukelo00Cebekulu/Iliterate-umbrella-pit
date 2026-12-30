using System.Globalization;
using PaddockMaster.Cli.RaceDisplay.Commands;
using PaddockMaster.Cli.RaceDisplay.Commentary;
using PaddockMaster.Cli.Screens;
using PaddockMaster.Core;
using CorePaceMode = PaddockMaster.Core.PaceMode;

namespace PaddockMaster.Cli.RaceDisplay.Session;

public sealed class RaceSimulationSession : IRaceSession
{
    private sealed record RadioHistoryEntry(
        int CarNumber,
        RadioMessageView Message,
        IReadOnlyList<PitWallCommand?> Actions,
        string StrategyKey,
        int ReceivedAtTick);

    /// <summary>Laps before a weather call the player turned down is made again.</summary>
    private const int AskAgainLaps = 3;

    private const string NoQuestion = "The engineer has no question waiting.";

    /// <summary>The reply that turns down a change of pace.</summary>
    private const string KeepPace = "Keep this pace";

    /// <summary>Radio messages count as new for one lap after they arrive.</summary>
    private const int RadioNewForTicks = RaceSimulation.SectorsPerLap;
    private readonly string? _circuitCode;

    private readonly object _sync = new();
    private readonly RaceSimulation _simulation;
    private readonly Guid _playerTeamId;
    private readonly string _playerTeamName;
    private readonly string[] _playerDriverNames;
    private readonly int _totalLaps;
    private readonly CommentaryService? _commentaryService;
    private readonly CommentaryContext _commentaryContext;
    private readonly List<ScheduledRaceCommand> _pendingPitCalls = new();

    /// <summary>Pace changes from the race plan still to come; the player's own pace order takes their place.</summary>
    private readonly List<ScheduledRaceCommand> _plannedPace = new();
    private readonly List<RadioHistoryEntry> _radioHistory = new();

    /// <summary>The lap each car last turned down a stop, whatever the reason it was asked for.</summary>
    private readonly Dictionary<int, int> _stopDeclinedOnLap = new();
    private readonly HashSet<int> _fuelAdviceActiveCars = new();
    private readonly List<RaceControlMessageView> _raceControlMessages = new();
    private readonly IReadOnlyDictionary<string, (string Code, int Colour)> _teams;
    private readonly TrackShape _track;
    private IReadOnlyList<double>? _speedProfile;
    private int _flagChanges;
    private int _drainedEventCount;
    private int _processedEventCount;

    public RaceSimulationSession(
        RaceSimulation simulation,
        Guid playerTeamId,
        string playerTeamName,
        IReadOnlyList<string>? playerDriverNames = null,
        CommentaryService? commentaryService = null,
        string? circuitCode = null)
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
        _circuitCode = circuitCode;
        _track = TrackMaps.For(circuitCode);
        _teams = TeamCodes(
            simulation.GetSnapshot().Cars!.Select(car => car.TeamName),
            playerTeamName);
        _commentaryContext = new CommentaryContext(
            new HashSet<string>(new[] { playerTeamName }, StringComparer.OrdinalIgnoreCase));
        // The race plan's orders are already queued: they can be called off like the player's own.
        foreach (ScheduledRaceCommand planned in simulation.CommandHistory.Where(item => item.ApplyAtTick > simulation.CurrentTick))
        {
            if (planned.Command is PitCommand)
            {
                _pendingPitCalls.Add(planned);
            }
            else if (planned.Command is SetPaceModeCommand)
            {
                _plannedPace.Add(planned);
            }
        }

        ProcessRaceProgress();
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
        return GetView(teamId, 1);
    }

    public RaceView GetView(Guid teamId, int selectedCarNumber)
    {
        if (teamId != _playerTeamId)
        {
            throw new ArgumentException("The requested team is not the player team.", nameof(teamId));
        }

        lock (_sync)
        {
            RaceSimulationSnapshot snapshot = _simulation.GetSnapshot(_playerTeamName);
            RaceCarSnapshot[] cars = snapshot.Cars?.ToArray() ?? Array.Empty<RaceCarSnapshot>();
            // Own cars are listed in car-number order (driver 1, then driver 2).
            RaceCarSnapshot[] ownCars = cars
                .Where(car => string.Equals(
                    car.TeamName,
                    _playerTeamName,
                    StringComparison.Ordinal))
                .OrderBy(car => CarNumberOrLast(car.DriverName))
                .ToArray();
            RaceCarSnapshot? selectedCar = ownCars.FirstOrDefault(car =>
                    CarNumberOrLast(car.DriverName) == selectedCarNumber) ??
                ownCars.FirstOrDefault();
            IReadOnlyList<RaceFuelAdvice> fuelAdvice =
                RaceStrategyAdvisor.GetFuelAdvice(snapshot, _playerTeamName, _totalLaps, NextCertainStop);
            RaceStrategyProjectionSnapshot[] strategyProjections =
                _simulation.GetStrategyProjections(_playerTeamName).ToArray();
            RaceStrategyProjectionSnapshot? strategyProjection = selectedCar is null
                ? null
                : strategyProjections.FirstOrDefault(projection =>
                    string.Equals(
                        projection.DriverName,
                        selectedCar.DriverName,
                        StringComparison.Ordinal));
            IReadOnlyList<PitWallCarProjection> pitWall = _simulation.GetPitWallProjections(_playerTeamName);
            PitWallCarProjection? selectedProjection = pitWall.FirstOrDefault(item => item.DriverName == selectedCar?.DriverName);
            double? pole = cars.FirstOrDefault(car => car.StartingPosition == 1)?.QualifyingLapSeconds;
            IReadOnlyList<RaceTimingRow> timingRows = cars
                .Select(car => ToTimingRow(car, pole))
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
            RaceConditionsSnapshot? conditions = snapshot.Conditions;
            TrackFlag flag = snapshot.Status == RaceStatus.Finished
                ? TrackFlag.Green
                : conditions?.Flag ?? TrackFlag.Green;

            return new RaceView(
                snapshot.CurrentLap,
                _totalLaps,
                elapsedSeconds is double time
                    ? TimeSpan.FromSeconds(time)
                    : null,
                snapshot.Status == RaceStatus.Finished
                    ? RaceSessionPhase.Finished
                    : flag switch
                    {
                        TrackFlag.SafetyCar => RaceSessionPhase.SafetyCar,
                        TrackFlag.VirtualSafetyCar => RaceSessionPhase.VirtualSafetyCar,
                        _ => RaceSessionPhase.Racing
                    },
                ToFlagState(flag),
                snapshot.Status != RaceStatus.Finished,
                Weather: conditions is null
                    ? null
                    : BuildWeatherView(
                        conditions,
                        selectedCar,
                        _simulation.GetWeatherTyreCalls(_playerTeamName)
                            .FirstOrDefault(call => call.DriverName == selectedCar?.DriverName)),
                RaceControl: new RaceControlLogView(_raceControlMessages.ToArray()),
                TimingRows: timingRows,
                OwnCars: ownCars
                    .Select(car => ToOwnCarView(
                        car,
                        pitWall.FirstOrDefault(item => item.DriverName == car.DriverName)))
                    .ToArray(),
                Telemetry: CreateTelemetryView(selectedCar),
                Strategy: ToStrategyView(
                    strategyProjection,
                    strategyProjection is null
                        ? null
                        : fuelAdvice.FirstOrDefault(advice =>
                            string.Equals(
                                advice.DriverName,
                                strategyProjection.DriverName,
                                StringComparison.Ordinal))?.Message,
                    selectedProjection) with
                {
                    SafetyCarPitTimeSaved = flag switch
                    {
                        TrackFlag.SafetyCar => new EstimatedValueView("11s", null, null, IsExact: true),
                        TrackFlag.VirtualSafetyCar => new EstimatedValueView("8s", null, null, IsExact: true),
                        _ => null
                    }
                },
                Battles: BuildBattles(ownCars, pitWall),
                Commentary: _commentaryService?.History,
                Radio: BuildRadioPanel(_simulation.CurrentTick),
                Classification: classification,
                CurrentSector: snapshot.NextSector,
                CircuitCode: _circuitCode,
                MapCars: BuildMapCars(cars, snapshot.CurrentTick),
                OnGrid: snapshot.CurrentTick == 0);
        }
    }

    /// <summary>
    /// Where each running car is on the lap. Every car has run the same number
    /// of sectors after a tick, so the leader is placed by sectors run and the
    /// others behind it by their gap in time. On the grid they line up in order.
    /// </summary>
    private IReadOnlyList<MapCarView> BuildMapCars(IReadOnlyList<RaceCarSnapshot> cars, int tick)
    {
        RaceCarSnapshot[] running = cars.Where(car => !car.Retired).ToArray();
        RaceCarSnapshot? leader = running.OrderBy(car => car.Position).FirstOrDefault();
        double lapSeconds = leader?.LastLapTimeSeconds ?? leader?.BestLapTimeSeconds ?? 90;
        double leaderLaps = tick / (double)RaceSimulation.SectorsPerLap;
        return running
            .Select(car =>
            {
                double behind = tick == 0
                    ? car.Position * 0.004
                    : (car.GapToLeaderSeconds ?? 0) / Math.Max(30, lapSeconds);
                bool own = string.Equals(car.TeamName, _playerTeamName, StringComparison.Ordinal);
                return new MapCarView(
                    car.Position,
                    own ? CarNumberOrNull(car.DriverName) : null,
                    car.DriverName ?? car.TeamName,
                    own,
                    leaderLaps - behind);
            })
            .ToArray();
    }

    /// <summary>
    /// Returns race events not returned before. Commentary and radio are driven
    /// by the race itself, so draining is optional and changes nothing else.
    /// </summary>
    public IReadOnlyList<RaceEvent> DrainEvents()
    {
        lock (_sync)
        {
            IReadOnlyList<RaceEvent> events = _simulation.Events
                .Skip(_drainedEventCount)
                .ToArray();
            _drainedEventCount += events.Count;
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
                SetBatteryCommand battery => SubmitBattery(battery),
                SetFuelMixCommand fuel => SubmitFuelMix(fuel),
                BattleCommand battle => SubmitBattle(battle),
                SetTeamOrdersCommand orders => SubmitTeamOrders(orders),
                PitCallCommand pit => SubmitPitCall(pit),
                CancelPitCallCommand cancel => CancelPitCall(cancel),
                ReplyToRadioCommand reply => ReplyToRadio(reply),
                AnswerRadioCommand answer => AnswerRadio(answer),
                SkipToEndCommand => SkipToEnd(),
                _ => Reject(
                    "This command is not supported by the current race simulation.")
            };
        }
    }

    /// <summary>
    /// The player has left the race: both cars retire at once (a DNF, not a
    /// re-roll) and the rest of the race runs to the flag without the display.
    /// </summary>
    public void RetirePlayerCarsAndFinish()
    {
        lock (_sync)
        {
            if (IsFinished)
            {
                return;
            }

            int tick = _simulation.CurrentTick + 1;
            if (tick <= _simulation.TotalTicks)
            {
                _simulation.QueueCommand(new RetireCarCommand(_playerTeamName), tick);
            }

            _simulation.RunToEnd();
            _pendingPitCalls.Clear();
            ProcessRaceProgress();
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
            int currentTick = _simulation.CurrentTick;
            // Once Core has taken the call the box request is committed.
            _pendingPitCalls.RemoveAll(command => command.ApplyAtTick <= currentTick);
            _plannedPace.RemoveAll(command => command.ApplyAtTick <= currentTick);
            ProcessRaceProgress();
        }
    }

    /// <summary>
    /// Feeds new race events to commentary and radio, then raises any engineer
    /// advice the new race state calls for. Runs whenever the race advances.
    /// </summary>
    private void ProcessRaceProgress()
    {
        IReadOnlyList<RaceEvent> events = _simulation.Events
            .Skip(_processedEventCount)
            .ToArray();
        _processedEventCount += events.Count;
        ProcessCommentary(events);
        ProcessRadioEvents(events);
        if (_simulation.Status == RaceStatus.Finished)
        {
            return;
        }

        RaceSimulationSnapshot snapshot = _simulation.GetSnapshot(_playerTeamName);
        AnnouncePlannedStops(snapshot);
        RaceCarSnapshot[] ownCars = snapshot.Cars?
            .Where(car => string.Equals(car.TeamName, _playerTeamName, StringComparison.Ordinal))
            .ToArray() ?? Array.Empty<RaceCarSnapshot>();
        if (snapshot.Conditions is RaceConditionsSnapshot conditions)
        {
            EnsureConditionsAdvice(
                snapshot.CurrentLap,
                conditions,
                ownCars,
                _simulation.GetWeatherTyreCalls(_playerTeamName));
        }

        EnsureRadioAdvice(
            snapshot.CurrentLap,
            ownCars,
            _simulation.GetStrategyProjections(_playerTeamName),
            RaceStrategyAdvisor.GetFuelAdvice(snapshot, _playerTeamName, _totalLaps, NextCertainStop));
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

    private RaceTimingRow ToTimingRow(RaceCarSnapshot car, double? pole)
    {
        (string code, int colour) = _teams[car.TeamName];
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
            Tyre: TyreCode(car.Tyre),
            TyreAge: car.TyreAgeLaps,
            PitStops: car.PitStops,
            PitStatus: car.Retired ? "Retired" : "OnTrack",
            PositionDelta: car.PositionDelta,
            BatteryPercent: car.BatteryPercent is double battery
                ? (int)Math.Round(battery, MidpointRounding.AwayFromZero)
                : null,
            PaceMode: car.PaceMode?.ToString(),
            IsPlayerCar: car.PaceMode.HasValue,
            TeamCode: code,
            TotalTime: FormatLapTime(car.TotalTimeSeconds),
            TeamColour: colour,
            IntervalTrend: car.IntervalTrend,
            QualifyingLap: FormatLapTime(car.QualifyingLapSeconds),
            GapToPole: car.StartingPosition == 1 ? "POLE" : FormatTimeDelta(car.QualifyingLapSeconds - pole)?.TrimEnd('s'),
            GridNote: car.StartingPosition == 1
                ? "pole"
                : car.Tyre switch
                {
                    TyreCompound.Hard => "long first stint",
                    TyreCompound.Soft => "early stop",
                    _ => null
                });
    }

    private OwnCarView ToOwnCarView(RaceCarSnapshot car, PitWallCarProjection? projection)
    {
        ScheduledRaceCommand[] stops = PendingStops(car.DriverName).OrderBy(call => call.ApplyAtTick).ToArray();
        string? Box(bool ifRain) => stops.FirstOrDefault(call => IsRainStop(call) == ifRain) is ScheduledRaceCommand call
            ? $"box L{LapOfTick(call.ApplyAtTick)}{(ifRain ? " if rain" : string.Empty)}"
            : null;
        string? stance = car.Stance is BattleStance.Attack or BattleStance.Defend
            ? car.Stance.Value.ToString().ToLowerInvariant()
            : null;
        int? planned = car.Retired
            ? null
            : stops.Where(call => call.Command is PitCommand { Plan: StopPlan.Planned }).Select(call => (int?)call.ApplyAtTick).FirstOrDefault();
        return new OwnCarView(
            DriverName: car.DriverName ?? "Unknown driver",
            TyreCompound: car.Tyre,
            TyreAgeLaps: car.TyreAgeLaps,
            TyreWearPercent: car.TyreWearPercent,
            FuelMassKg: car.FuelMassKg,
            FuelLapsRemaining: car.FuelLapsRemaining,
            FuelSpareKg: projection?.FuelSpareKg,
            FuelMix: car.FuelMix?.ToString(),
            BatteryChargePercent: car.BatteryPercent is double charge
                ? (int)Math.Round(charge, MidpointRounding.AwayFromZero)
                : null,
            BatteryDeploymentMode: car.BatteryMode?.ToString(),
            PaceMode: car.PaceMode?.ToString(),
            Orders: car.Retired
                ? "out of the race"
                : string.Join(", ", new[] { stance, Box(ifRain: false), Box(ifRain: true) }.Where(order => order is not null)),
            CarNumber: CarNumberOrNull(car.DriverName),
            GridPosition: car.StartingPosition,
            StopPending: stops.Length > 0,
            PlannedStopLap: planned is int tick ? LapOfTick(tick) : null,
            PlannedStopNear: planned - _simulation.CurrentTick <= RaceSimulation.SectorsPerLap + 1);
    }

    /// <summary>Stops queued for a car: the player's calls and those of the race plan.</summary>
    private IEnumerable<ScheduledRaceCommand> PendingStops(string? driverName) => _pendingPitCalls
        .Where(call => call.Command is PitCommand pit && (pit.DriverName ?? driverName) == driverName);

    /// <summary>The lap a car's next stop is on, leaving out the plan's stop that waits for rain.</summary>
    private int? NextCertainStop(string? driverName) => PendingStops(driverName)
        .Where(call => !IsRainStop(call))
        .Select(call => (int?)LapOfTick(call.ApplyAtTick))
        .Min();

    private static bool IsRainStop(ScheduledRaceCommand call) => call.Command is PitCommand { Plan: StopPlan.IfRain };

    /// <summary>Takes queued orders back, in the race and on the pit wall.</summary>
    private void CallOff(List<ScheduledRaceCommand> pending, IEnumerable<ScheduledRaceCommand> orders)
    {
        foreach (ScheduledRaceCommand order in orders.ToArray())
        {
            _simulation.CancelQueuedCommand(order);
            pending.Remove(order);
        }
    }

    /// <summary>
    /// Says a planned stop is a lap away while it can still be called off. A
    /// stop for rain is only mentioned when the forecast has rain in it.
    /// </summary>
    private void AnnouncePlannedStops(RaceSimulationSnapshot snapshot)
    {
        foreach (ScheduledRaceCommand call in _pendingPitCalls)
        {
            if (call.Command is not PitCommand { Plan: not StopPlan.Order } stop ||
                call.ApplyAtTick - _simulation.CurrentTick != RaceSimulation.SectorsPerLap + 1)
            {
                continue;
            }

            int lap = LapOfTick(call.ApplyAtTick);
            bool forRain = stop.Plan == StopPlan.IfRain;
            if (forRain && snapshot.Conditions?.Forecast.Any(point => point.Lap <= lap + 1 && point.RainProbabilityPercent >= 50) != true)
            {
                continue;
            }

            int carNumber = FindCarNumber(stop.DriverName);
            AppendRadioMessage(
                carNumber,
                snapshot.CurrentLap,
                RadioMessageType.Engineer,
                "Chief Engineer",
                stop.DriverName ?? "Driver",
                forRain
                    ? $"Rain is close. The plan is to box at the end of lap {lap} if it comes. To stay out: Pit, Cancel stop."
                    : $"Planned stop at the end of lap {lap} for {TyrePlural(stop.Tyre ?? TyreCompound.Medium)}. To stay out: Pit, Cancel stop.",
                needsReply: false,
                quickOptions: null,
                actions: null,
                strategyKey: $"plan-ahead-{carNumber}-{lap}-{stop.Plan}");
        }
    }

    private TelemetryView CreateTelemetryView(RaceCarSnapshot? car)
    {
        if (car is null)
        {
            return new TelemetryView(null);
        }

        TelemetrySampleView? latest = car.TelemetrySamples?.LastOrDefault() is RaceTelemetrySample sample
            ? new TelemetrySampleView(
                sample.SpeedKph,
                sample.Gear,
                sample.RpmThousands,
                sample.ThrottlePercent,
                sample.BrakePercent,
                sample.EngineTemperatureCelsius,
                sample.BrakeTemperatureCelsius,
                sample.TyreTemperatureCelsius,
                sample.LapTimeSeconds,
                sample.Sector)
            : null;
        IReadOnlyList<double> sectors = car.LapSectorSeconds ?? Array.Empty<double>();
        IReadOnlyList<double>? best = car.ReferenceSectorSeconds;
        (string name, double seconds) = best is not null
            ? ("best lap", best.Sum())
            : car.QualifyingLapSeconds is double qualifying
                ? ("qualifying", qualifying)
                : ("expected lap", _simulation.ReferenceLapSeconds);
        double metres = _simulation.Circuit.LengthKm * 1000;
        _speedProfile ??= SpeedTrace.Profile(
            _track.Coordinates.Select((value, index) => index % 2 == 0 ? value * _track.Aspect : value).ToArray(),
            metres);
        double[] shares = _simulation.Circuit.Sectors.Select(sector => sector.Share).ToArray();
        return new TelemetryView(
            latest,
            SpeedTrace.Lap(_speedProfile, metres, seconds, shares, sectors, best),
            SpeedTrace.Lap(_speedProfile, metres, seconds, shares),
            best is null ? null : sectors.Select((time, index) => time - best[index]).ToArray(),
            name,
            seconds);
    }

    private static RaceStrategyView ToStrategyView(
        RaceStrategyProjectionSnapshot? projection,
        string? fuelAdvice,
        PitWallCarProjection? pitWall)
    {
        if (projection is null)
        {
            return new RaceStrategyView(
                null, null, null, null, null, null, null,
                Recommendation: fuelAdvice);
        }

        string pitWindow = (pitWall?.WindowStartLap ?? projection.PitWindowStartLap) is int start &&
            (pitWall?.WindowEndLap ?? projection.PitWindowEndLap) is int end
                ? start == end ? $"L{start}" : $"L{start}-L{end}"
                : "No stop";
        string timeDelta = SignedSeconds(projection.TimeDeltaPittingNextLapSeconds);
        string? rejoin = projection.RejoinPosition is int position
            ? $"P{position}"
            : null;
        string traffic = projection.CarsWithinTwoSecondsAtRejoin == 0
            ? "Clear"
            : $"{projection.CarsWithinTwoSecondsAtRejoin} cars within 2.0s";

        return new RaceStrategyView(
            new EstimatedValueView(pitWindow, null, null, IsExact: true),
            pitWall?.Plans[0].Stints.ElementAtOrDefault(1)?.Tyre ?? projection.RecommendedTyre,
            pitWall is null ? projection.PlannedStops : pitWall.Plans[0].Stints.Count - 1,
            rejoin is null
                ? null
                : new EstimatedValueView(rejoin, null, null, IsExact: true),
            traffic,
            new EstimatedValueView(timeDelta, null, null, IsExact: true),
            projection.RivalProjections
                .Select(rival => new RivalPitProjectionView(
                    rival.DriverName,
                    new EstimatedValueView(
                        SignedSeconds(rival.UndercutAdvantageSeconds),
                        null,
                        null,
                        IsExact: true),
                    new EstimatedValueView(
                        SignedSeconds(rival.OvercutAdvantageSeconds),
                        null,
                        null,
                        IsExact: true)))
                .ToArray(),
            Recommendation: pitWall?.EngineerCall ?? fuelAdvice ?? projection.Recommendation,
            Plans: pitWall?.Plans,
            Tyres: pitWall?.Tyres,
            PitLossSeconds: pitWall?.PitLossSeconds,
            WindowStartLap: pitWall?.WindowStartLap,
            WindowEndLap: pitWall?.WindowEndLap);
    }

    /// <summary>
    /// The engineer's strategy calls: fuel that will not last, a stop on the
    /// lap it is worth most (not when the window opens, which is laps too
    /// early on soft tyres), or a better pace. An unanswered stop call is
    /// made again every lap; one turned down waits <see cref="AskAgainLaps"/> laps.
    /// </summary>
    private void EnsureRadioAdvice(
        int currentLap,
        IReadOnlyList<RaceCarSnapshot> ownCars,
        IReadOnlyList<RaceStrategyProjectionSnapshot> projections,
        IReadOnlyList<RaceFuelAdvice> fuelAdvice)
    {
        var activeFuelAdviceCars = new HashSet<int>();
        foreach (RaceCarSnapshot car in ownCars)
        {
            int carNumber = Array.FindIndex(
                _playerDriverNames,
                name => string.Equals(name, car.DriverName, StringComparison.Ordinal)) + 1;
            if (carNumber < 1)
            {
                continue;
            }

            RaceStrategyProjectionSnapshot? projection = projections.FirstOrDefault(item =>
                string.Equals(item.DriverName, car.DriverName, StringComparison.Ordinal));
            RaceFuelAdvice? fuel = fuelAdvice.FirstOrDefault(item =>
                string.Equals(item.DriverName, car.DriverName, StringComparison.Ordinal));
            bool newFuelAdvice = fuel is not null &&
                !_fuelAdviceActiveCars.Contains(carNumber);
            if (fuel is not null)
            {
                activeFuelAdviceCars.Add(carNumber);
            }
            if (fuel is not null && !newFuelAdvice)
            {
                continue;
            }

            bool stopIsDue = projection is { PlannedStops: > 0, RecommendedTyre: not null } &&
                projection.RecommendedPitLap <= currentLap + 1 &&
                !(_stopDeclinedOnLap.TryGetValue(carNumber, out int declined) && currentLap - declined < AskAgainLaps) &&
                NextCertainStop(car.DriverName) is null;
            // The plan's opening pace is a choice already made: no advice until it ends.
            bool paceChangeRecommended = projection is not null &&
                !_plannedPace.Any(order => order.Command is SetPaceModeCommand pace && pace.DriverName == car.DriverName) &&
                projection.CurrentPaceMode != projection.RecommendedPaceMode &&
                // Nor advice that would leave the car short of the stop it is waiting for.
                !(NextCertainStop(car.DriverName) - currentLap > projection.FuelLapsAtRecommendedPace);
            string? key = fuel is not null
                ? $"fuel-{carNumber}-{currentLap}"
                : stopIsDue
                    ? $"strategy-{carNumber}-box-{car.PitStops}"
                    : paceChangeRecommended
                        ? $"strategy-{carNumber}-{projection!.RecommendedPaceMode}-{car.PitStops}"
                        : null;
            if (OpenQuestion(carNumber) is RadioHistoryEntry open)
            {
                bool strategyCall = open.StrategyKey.StartsWith("strategy-", StringComparison.Ordinal);
                bool fuelCall = open.StrategyKey.StartsWith("fuel-", StringComparison.Ordinal);
                bool outOfDate = strategyCall
                    ? (stopIsDue || open.StrategyKey != key) && open.Message.Lap != currentLap
                    : fuelCall && fuel is null;
                if (!outOfDate)
                {
                    continue;
                }

                // Its window has closed or moved on: advice for laps gone by must not look current.
                _radioHistory.Remove(open);
            }

            if (key is null)
            {
                continue;
            }

            RadioHistoryEntry? asked = _radioHistory.LastOrDefault(message =>
                message.CarNumber == carNumber &&
                string.Equals(message.StrategyKey, key, StringComparison.Ordinal));
            if (asked is not null && !(stopIsDue && currentLap - asked.Message.Lap >= AskAgainLaps))
            {
                continue;
            }

            var options = new List<(string Label, PitWallCommand? Action)>();
            if (fuel is not null || stopIsDue)
            {
                TyreCompound tyre = projection?.RecommendedTyre ?? TyreCompound.Medium;
                options.Add((
                    $"Box this lap ({tyre})",
                    new PitCallCommand(carNumber, 0, ToPitWallTyre(tyre))));
            }

            CorePaceMode? paceRecommendation = fuel is not null
                ? CorePaceMode.Conserve
                : projection?.RecommendedPaceMode;
            if (projection is not null &&
                paceRecommendation is CorePaceMode recommendedMode &&
                projection.CurrentPaceMode != recommendedMode)
            {
                PitWallPaceMode pace = ToPitWallPaceMode(recommendedMode);
                options.Add((
                    $"{recommendedMode switch { CorePaceMode.Neutral => "Standard", CorePaceMode.Conserve => "Save", _ => recommendedMode.ToString() }} pace",
                    new SetPaceCommand(carNumber, pace)));
            }

            options.Add((fuel is not null || stopIsDue ? "Stay out" : KeepPace, null));
            // The question comes first, so a small panel cuts the reason and not the question.
            string text = fuel?.Message ?? (stopIsDue
                ? projection!.StopForFuel
                    ? $"Box for {TyrePlural(projection.RecommendedTyre!.Value)}? This is the best lap to stop, and the fuel will not reach the flag without one."
                    : string.Create(
                    CultureInfo.InvariantCulture,
                    $"Box for {TyrePlural(projection!.RecommendedTyre!.Value)}? This is the best lap to stop: about {projection.StopGainSeconds:0}s quicker to the flag.")
                : projection!.RecommendedPaceMode switch
                {
                    CorePaceMode.Push => "Push? The tyres and fuel will take it, and it is the quickest way to the flag.",
                    CorePaceMode.Conserve => "Save the car? It is the quickest way to the flag.",
                    _ => "Back to standard pace? It is the quickest way to the flag."
                });
            AppendRadioMessage(
                carNumber,
                currentLap,
                RadioMessageType.Engineer,
                "Chief Engineer",
                car.DriverName ?? "Driver",
                text,
                needsReply: true,
                options.Select(option => option.Label).ToArray(),
                options.Select(option => option.Action).ToArray(),
                key);
        }

        _fuelAdviceActiveCars.RemoveWhere(carNumber =>
            !activeFuelAdviceCars.Contains(carNumber));
        foreach (int carNumber in activeFuelAdviceCars)
        {
            _fuelAdviceActiveCars.Add(carNumber);
        }
    }

    /// <summary>The question this car's engineer is still waiting on, if any.</summary>
    private RadioHistoryEntry? OpenQuestion(int carNumber) => _radioHistory.LastOrDefault(entry =>
        entry.CarNumber == carNumber && entry.Message.NeedsReply);

    private RadioPanelView BuildRadioPanel(int currentTick)
    {
        RadioMessageView[] messages = _radioHistory
            .Select(entry => entry.Message with
            {
                // A question is open until it is answered; other messages stay new for a lap.
                IsUnread = entry.Message.NeedsReply ||
                    (entry.Message.IsUnread &&
                        currentTick - entry.ReceivedAtTick < RadioNewForTicks)
            })
            .ToArray();
        return new RadioPanelView(
            messages.Count(message => message.IsUnread),
            messages);
    }

    private void AppendRadioMessage(
        int carNumber,
        int lap,
        RadioMessageType type,
        string sender,
        string recipient,
        string text,
        bool needsReply,
        IReadOnlyList<string>? quickOptions,
        IReadOnlyList<PitWallCommand?>? actions,
        string strategyKey)
    {
        _radioHistory.Add(new RadioHistoryEntry(
            carNumber,
            new RadioMessageView(
                lap,
                null,
                type,
                sender,
                recipient,
                text,
                IsUnread: true,
                NeedsReply: needsReply,
                quickOptions,
                AsksForStop: needsReply && actions?.FirstOrDefault() is PitCallCommand),
            actions ?? Array.Empty<PitWallCommand?>(),
            strategyKey,
            _simulation.CurrentTick));
        if (_radioHistory.Count > 40)
        {
            _radioHistory.RemoveRange(0, _radioHistory.Count - 40);
        }
    }

    private static PitWallTyre ToPitWallTyre(TyreCompound tyre)
    {
        return tyre switch
        {
            TyreCompound.Soft => PitWallTyre.Soft,
            TyreCompound.Medium => PitWallTyre.Medium,
            TyreCompound.Hard => PitWallTyre.Hard,
            TyreCompound.Intermediate => PitWallTyre.Intermediate,
            TyreCompound.Wet => PitWallTyre.Wet,
            _ => throw new ArgumentOutOfRangeException(nameof(tyre), tyre, null)
        };
    }

    private static PitWallPaceMode ToPitWallPaceMode(CorePaceMode paceMode)
    {
        return paceMode switch
        {
            CorePaceMode.Conserve => PitWallPaceMode.Conserve,
            CorePaceMode.Neutral => PitWallPaceMode.Standard,
            CorePaceMode.Push => PitWallPaceMode.Push,
            CorePaceMode.TyreSave => PitWallPaceMode.TyreSave,
            CorePaceMode.FuelSave => PitWallPaceMode.FuelSave,
            _ => throw new ArgumentOutOfRangeException(nameof(paceMode), paceMode, null)
        };
    }

    private IReadOnlyList<BattleView> BuildBattles(
        IReadOnlyList<RaceCarSnapshot> ownCars,
        IReadOnlyList<PitWallCarProjection> projections) => ownCars
        .Select(car => (Car: car, projections.FirstOrDefault(item => item.DriverName == car.DriverName)?.Battle))
        .Where(item => item.Battle is not null)
        .Select(item => new BattleView(
            CarNumberOrNull(item.Car.DriverName) ?? 0,
            item.Car.DriverName ?? item.Car.TeamName,
            item.Car.Tyre,
            item.Car.TyreAgeLaps,
            item.Battle!))
        .ToArray();

    /// <summary>
    /// A three-letter code for each team, unique in the race, and its place in
    /// the colour list: the player's team first, the others by name.
    /// </summary>
    public static IReadOnlyDictionary<string, (string Code, int Colour)> TeamCodes(
        IEnumerable<string> teamNames,
        string playerTeamName)
    {
        var codes = new Dictionary<string, (string Code, int Colour)>(StringComparer.Ordinal);
        foreach (string team in teamNames
            .Distinct(StringComparer.Ordinal)
            .OrderBy(name => name == playerTeamName ? 0 : 1)
            .ThenBy(name => name, StringComparer.Ordinal))
        {
            string letters = new string(team.Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant().PadRight(3, 'X');
            // "Apex" is APE; if that is taken, keep two letters and try the later ones, then numbers.
            string code = Enumerable.Range(2, letters.Length - 2)
                .Select(index => $"{letters[..2]}{letters[index]}")
                .Concat(Enumerable.Range(0, 100).Select(number => $"{letters[0]}{number:00}"))
                .First(candidate => codes.Values.All(used => used.Code != candidate));
            codes[team] = (code, codes.Count);
        }

        return codes;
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
            PitWallPaceMode.TyreSave => CorePaceMode.TyreSave,
            PitWallPaceMode.FuelSave => CorePaceMode.FuelSave,
            _ => null
        };
        if (mode is null)
        {
            return Reject("That pace mode is not available.");
        }

        int tick = _simulation.CurrentTick + 1;
        int lap = LapOfTick(tick);
        if (!TryQueue(
            new SetPaceModeCommand(mode.Value, _playerTeamName, driverName),
            tick))
        {
            return Reject("There are no race ticks remaining for this command.");
        }

        CallOff(_plannedPace, _plannedPace.Where(order =>
            order.Command is SetPaceModeCommand planned && (driverName is null || planned.DriverName == driverName)));
        MarkRadioRequestsHandled(command.CarNumber, aboutPace: true);
        AppendRadioMessage(
            command.CarNumber ?? 1,
            _simulation.GetSnapshot().CurrentLap,
            RadioMessageType.Engineer,
            "Chief Engineer",
            driverName ?? "Team",
            $"Pace call: {mode} from the next sector (lap {lap}).",
            needsReply: false,
            quickOptions: null,
            actions: null,
            strategyKey: $"pace-call-{tick}-{driverName}-{mode}");
        return new RaceCommandSubmission(
            RaceCommandSubmissionStatus.Queued,
            tick,
            AppliesOnLap: lap,
            DriverName: driverName);
    }

    private RaceCommandSubmission SubmitBattery(SetBatteryCommand command)
    {
        BatteryMode mode = command.Mode switch
        {
            BatteryDeploymentMode.Harvest => BatteryMode.Harvest,
            BatteryDeploymentMode.Attack => BatteryMode.Attack,
            BatteryDeploymentMode.Defend => BatteryMode.Defend,
            _ => BatteryMode.Balanced
        };
        return SubmitCarCall(
            command.CarNumber,
            driver => new SetBatteryModeCommand(mode, _playerTeamName, driver),
            $"Battery: {mode}",
            "battery");
    }

    private RaceCommandSubmission SubmitFuelMix(SetFuelMixCommand command)
    {
        FuelMix mix = command.Mode switch
        {
            FuelMixMode.Lean => FuelMix.Lean,
            FuelMixMode.Rich => FuelMix.Rich,
            _ => FuelMix.Standard
        };
        return SubmitCarCall(
            command.CarNumber,
            driver => new ChangeFuelMixCommand(mix, _playerTeamName, driver),
            $"Fuel mix: {mix}",
            "fuel-mix");
    }

    private RaceCommandSubmission SubmitBattle(BattleCommand command)
    {
        BattleStance stance = command.Attack ? BattleStance.Attack : BattleStance.Defend;
        return SubmitCarCall(
            command.CarNumber,
            driver => new SetBattleStanceCommand(stance, _playerTeamName, driver),
            $"{stance} for {RaceSimulation.BattleStanceLaps} laps",
            "battle");
    }

    private RaceCommandSubmission SubmitTeamOrders(SetTeamOrdersCommand command)
    {
        TeamOrderKind order = command.Order switch
        {
            TeamOrder.Swap => TeamOrderKind.Swap,
            TeamOrder.LetThrough => TeamOrderKind.LetThrough,
            _ => TeamOrderKind.Hold
        };
        int tick = _simulation.CurrentTick + 1;
        if (!TryQueue(new TeamOrderCommand(order, _playerTeamName), tick))
        {
            return Reject("There are no race ticks remaining for this command.");
        }

        return new RaceCommandSubmission(
            RaceCommandSubmissionStatus.Queued,
            tick,
            AppliesOnLap: LapOfTick(tick));
    }

    /// <summary>Queues a per-car call for the next sector and confirms it on the radio.</summary>
    private RaceCommandSubmission SubmitCarCall(
        int? carNumber,
        Func<string?, RaceCommand> create,
        string description,
        string key)
    {
        if (!TryResolveDriver(carNumber, out string? driverName, out string? error))
        {
            return Reject(error!);
        }

        int tick = _simulation.CurrentTick + 1;
        int lap = LapOfTick(tick);
        if (!TryQueue(create(driverName), tick))
        {
            return Reject("There are no race ticks remaining for this command.");
        }

        AppendRadioMessage(
            carNumber ?? 1,
            _simulation.GetSnapshot().CurrentLap,
            RadioMessageType.Engineer,
            "Chief Engineer",
            driverName ?? "Team",
            $"{description} from the next sector (lap {lap}).",
            needsReply: false,
            quickOptions: null,
            actions: null,
            strategyKey: $"{key}-{tick}-{driverName}-{description}");
        return new RaceCommandSubmission(
            RaceCommandSubmissionStatus.Queued,
            tick,
            AppliesOnLap: lap,
            DriverName: driverName);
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
            PitWallTyre.Intermediate => TyreCompound.Intermediate,
            PitWallTyre.Wet => TyreCompound.Wet,
            _ => null
        };

        int currentLap = _simulation.GetSnapshot().CurrentLap;
        int nextTick = _simulation.CurrentTick + 1;
        // The car boxes as it completes `boxLap`. "now" means the lap the next
        // sector belongs to; "in N" means N laps after that.
        int boxLap = LapOfTick(nextTick) + command.LapsFromNow;
        int tick = command.LapsFromNow == 0
            ? nextTick
            : (boxLap - 1) * RaceSimulation.SectorsPerLap + 1;
        if (boxLap > _totalLaps)
        {
            return Reject("The requested pit lap is after the end of the race.");
        }

        if (boxLap == _totalLaps)
        {
            // The stop would be served at the flag: the whole pit loss, nothing back.
            return Reject("No stop on the last lap: the car would lose the pit time at the flag.");
        }

        if (!TryQueue(
            new PitCommand(tyre, _playerTeamName, driverName),
            tick,
            out ScheduledRaceCommand? queued))
        {
            return Reject("The requested pit lap is after the end of the race.");
        }

        // The player's call takes the place of the stop in the plan.
        CallOff(_pendingPitCalls, _pendingPitCalls.Where(call =>
            call.Command is PitCommand { Plan: StopPlan.Planned } pit && (driverName is null || pit.DriverName == driverName)));
        _pendingPitCalls.Add(queued!);
        MarkRadioRequestsHandled(command.CarNumber);
        AppendRadioMessage(
            command.CarNumber ?? 1,
            currentLap,
            RadioMessageType.Engineer,
            "Chief Engineer",
            driverName ?? "Team",
            $"Pit call queued: box at the end of lap {boxLap}.",
            needsReply: false,
            quickOptions: null,
            actions: null,
            strategyKey: $"pit-call-{tick}-{driverName}");
        return new RaceCommandSubmission(
            RaceCommandSubmissionStatus.Queued,
            tick,
            AppliesOnLap: boxLap,
            DriverName: driverName);
    }

    /// <summary>
    /// Closes the car's open questions once an order settles them. A pace
    /// order settles strategy and fuel calls, never a call to change tyres.
    /// </summary>
    private void MarkRadioRequestsHandled(int? carNumber, bool aboutPace = false)
    {
        for (int index = 0; index < _radioHistory.Count; index++)
        {
            RadioHistoryEntry entry = _radioHistory[index];
            bool settled = !aboutPace ||
                entry.StrategyKey.StartsWith("strategy-", StringComparison.Ordinal) ||
                entry.StrategyKey.StartsWith("fuel-", StringComparison.Ordinal);
            if (entry.Message.NeedsReply && settled &&
                (carNumber is null || entry.CarNumber == carNumber.Value))
            {
                _radioHistory[index] = entry with
                {
                    Message = entry.Message with { IsUnread = false, NeedsReply = false }
                };
            }
        }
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

        // The stop for rain goes only once it is the one that is left.
        CallOff(_pendingPitCalls, matching.Any(call => !IsRainStop(call)) ? matching.Where(call => !IsRainStop(call)) : matching);

        return new RaceCommandSubmission(RaceCommandSubmissionStatus.Accepted, DriverName: driverName);
    }

    /// <summary>Yes is the first option, what the engineer asked for; no is the last.</summary>
    private RaceCommandSubmission AnswerRadio(AnswerRadioCommand command)
    {
        int car = command.CarNumber ?? 1;
        RadioHistoryEntry? entry = OpenQuestion(car) ?? _radioHistory.LastOrDefault(item => item.Message.NeedsReply);
        return entry is null
            ? Reject(NoQuestion)
            : ReplyToRadio(new ReplyToRadioCommand(entry.CarNumber, command.Yes ? 1 : entry.Actions.Count));
    }

    private RaceCommandSubmission ReplyToRadio(ReplyToRadioCommand command)
    {
        int car = command.CarNumber ?? 1;
        if (car is < 1 or > 2 ||
            car > _playerDriverNames.Length)
        {
            return Reject($"Car {car} is not available for the player team.");
        }

        int historyIndex = _radioHistory.FindLastIndex(entry =>
            entry.CarNumber == car && entry.Message.NeedsReply);
        if (historyIndex < 0)
        {
            // The question is the other car's: the answer goes there.
            historyIndex = _radioHistory.FindLastIndex(entry => entry.Message.NeedsReply);
            if (historyIndex < 0)
            {
                return Reject(NoQuestion);
            }
        }

        RadioHistoryEntry entry = _radioHistory[historyIndex];
        car = entry.CarNumber;
        if (command.OptionNumber < 1 ||
            command.OptionNumber > entry.Actions.Count)
        {
            return Reject("That radio reply option is not available.");
        }

        PitWallCommand? action = entry.Actions[command.OptionNumber - 1];
        RaceCommandSubmission result = action switch
        {
            null => new RaceCommandSubmission(RaceCommandSubmissionStatus.Accepted),
            PitCallCommand pit => SubmitPitCall(pit),
            SetPaceCommand pace => SubmitPace(pace),
            _ => Reject("That radio reply action is not supported.")
        };
        if (result.Status == RaceCommandSubmissionStatus.Rejected)
        {
            return result;
        }

        historyIndex = _radioHistory.FindLastIndex(item =>
            string.Equals(item.StrategyKey, entry.StrategyKey, StringComparison.Ordinal));
        if (historyIndex >= 0)
        {
            _radioHistory[historyIndex] = entry with
            {
                Message = entry.Message with { IsUnread = false, NeedsReply = false }
            };
        }
        if (action is null && entry.Message.AsksForStop)
        {
            _stopDeclinedOnLap[car] = _simulation.GetSnapshot().CurrentLap;
        }

        bool keepsPace = action is null && entry.Message.QuickOptions?[command.OptionNumber - 1] == KeepPace;
        string replyText = action switch
        {
            null when keepsPace => "Copy. Same pace.",
            null => "Copy. We will stay out.",
            PitCallCommand => "Copy. Box call received.",
            SetPaceCommand pace => $"Copy. Switching to {pace.Mode} pace.",
            _ => "Copy."
        };
        AppendRadioMessage(
            car,
            _simulation.GetSnapshot().CurrentLap,
            RadioMessageType.Driver,
            _playerDriverNames[car - 1],
            "Chief Engineer",
            replyText,
            needsReply: false,
            quickOptions: null,
            actions: null,
            strategyKey: $"radio-reply-{car}-{_radioHistory.Count}");
        return result with { DriverName = _playerDriverNames[car - 1], Order = action, KeepsPace = keepsPace };
    }

    private RaceCommandSubmission SkipToEnd()
    {
        _simulation.RunToEnd();
        _pendingPitCalls.Clear();
        ProcessRaceProgress();
        return new RaceCommandSubmission(RaceCommandSubmissionStatus.Accepted);
    }

    private bool TryQueue(
        RaceCommand command,
        int tick,
        out ScheduledRaceCommand? scheduled)
    {
        scheduled = null;
        if (tick <= _simulation.CurrentTick || tick > _simulation.TotalTicks)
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

    private void ProcessRadioEvents(IReadOnlyList<RaceEvent> events)
    {
        int lap = _simulation.GetSnapshot().CurrentLap;
        foreach (RaceEvent raceEvent in events)
        {
            switch (raceEvent)
            {
                case PitCompletedEvent pit when string.Equals(
                    pit.TeamName,
                    _playerTeamName,
                    StringComparison.Ordinal):
                {
                    int carNumber = FindCarNumber(pit.DriverName);
                    AppendRadioMessage(
                        carNumber,
                        lap,
                        RadioMessageType.Driver,
                        pit.DriverName ?? "Driver",
                        "Chief Engineer",
                        $"Box complete. Running {pit.Tyre} tyres.",
                        needsReply: false,
                        quickOptions: null,
                        actions: null,
                        strategyKey: $"pit-complete-{carNumber}-{lap}");
                    break;
                }
                case PlannedStopEvent stop when stop.TeamName == _playerTeamName:
                {
                    int carNumber = FindCarNumber(stop.DriverName);
                    AppendRadioMessage(
                        carNumber,
                        lap,
                        RadioMessageType.Engineer,
                        "Chief Engineer",
                        stop.DriverName ?? "Driver",
                        stop.OffBecause is string reason
                            ? $"{(stop.ForRain ? "The stop for rain tyres" : "The planned stop")} is off: {reason}."
                            : $"{(stop.ForRain ? "Rain" : "As planned")}: box this lap for {TyrePlural(stop.Tyre)}.",
                        needsReply: false,
                        quickOptions: null,
                        actions: null,
                        strategyKey: $"plan-{carNumber}-{stop.Lap}-{stop.ForRain}");
                    break;
                }
                case PaceChangedEvent pace when string.Equals(
                    pace.TeamName,
                    _playerTeamName,
                    StringComparison.Ordinal):
                {
                    int carNumber = FindCarNumber(pace.DriverName);
                    AppendRadioMessage(
                        carNumber,
                        lap,
                        RadioMessageType.Driver,
                        pace.DriverName ?? "Driver",
                        "Chief Engineer",
                        $"Copy. {pace.PaceMode} pace is active.",
                        needsReply: false,
                        quickOptions: null,
                        actions: null,
                        strategyKey: $"pace-applied-{carNumber}-{lap}-{pace.PaceMode}");
                    break;
                }
                case TeamOrderEvent order when string.Equals(
                    order.TeamName,
                    _playerTeamName,
                    StringComparison.Ordinal):
                    AppendRadioMessage(
                        1,
                        lap,
                        RadioMessageType.Engineer,
                        "Chief Engineer",
                        "Team",
                        order.Applied
                            ? $"Team order {order.Order}: {order.Detail}"
                            : $"Team order {order.Order} not possible: {order.Detail}",
                        needsReply: false,
                        quickOptions: null,
                        actions: null,
                        strategyKey: $"team-order-{order.Lap}-{order.Order}-{_radioHistory.Count}");
                    break;
                case FlagChangedEvent flagChange:
                    AddRaceControlMessage(flagChange);
                    break;
                case WeatherChangedEvent weather:
                    _raceControlMessages.Add(new RaceControlMessageView(
                        weather.Lap,
                        null,
                        3,
                        RaceControlMessageType.WeatherChanged,
                        weather.Description,
                        null));
                    break;
                case IncidentEvent incident:
                {
                    _raceControlMessages.Add(new RaceControlMessageView(
                        incident.Lap,
                        incident.Sector,
                        4,
                        RaceControlMessageType.Incident,
                        incident.Description,
                        new[] { incident.DriverName ?? incident.TeamName }));
                    if (string.Equals(incident.TeamName, _playerTeamName, StringComparison.Ordinal))
                    {
                        int carNumber = FindCarNumber(incident.DriverName);
                        AppendRadioMessage(
                            carNumber,
                            lap,
                            RadioMessageType.Driver,
                            incident.DriverName ?? "Driver",
                            "Chief Engineer",
                            "I'm off! The car is in the barrier. Sorry, guys.",
                            needsReply: false,
                            quickOptions: null,
                            actions: null,
                            strategyKey: $"incident-{carNumber}-{incident.Lap}");
                    }

                    break;
                }
                case MechanicalFailureEvent failure:
                    _raceControlMessages.Add(new RaceControlMessageView(
                        failure.Lap,
                        null,
                        3,
                        RaceControlMessageType.Incident,
                        $"{failure.TeamName} car stopped: mechanical failure.",
                        new[] { failure.TeamName }));
                    break;
                case PitStopIssueEvent issue:
                {
                    _raceControlMessages.Add(new RaceControlMessageView(
                        issue.Lap,
                        null,
                        2,
                        RaceControlMessageType.Incident,
                        $"{issue.DriverName ?? issue.TeamName}: {issue.Description}.",
                        new[] { issue.DriverName ?? issue.TeamName }));
                    if (string.Equals(issue.TeamName, _playerTeamName, StringComparison.Ordinal))
                    {
                        int carNumber = FindCarNumber(issue.DriverName);
                        AppendRadioMessage(
                            carNumber,
                            lap,
                            RadioMessageType.Engineer,
                            "Pit Crew Chief",
                            "Team",
                            $"{issue.Description}. Sorry, we'll tidy that up.",
                            needsReply: false,
                            quickOptions: null,
                            actions: null,
                            strategyKey: $"pit-issue-{carNumber}-{issue.Lap}-{_radioHistory.Count}");
                    }

                    break;
                }
                case CarRetiredEvent retired:
                    _raceControlMessages.Add(new RaceControlMessageView(
                        retired.Lap,
                        null,
                        2,
                        RaceControlMessageType.Incident,
                        $"{retired.DriverName ?? retired.TeamName} retired by the team.",
                        new[] { retired.DriverName ?? retired.TeamName }));
                    break;
                case LowFuelStopEvent low when low.TeamName == _playerTeamName:
                {
                    int carNumber = FindCarNumber(low.DriverName);
                    AppendRadioMessage(
                        carNumber,
                        lap,
                        RadioMessageType.Driver,
                        low.DriverName ?? "Driver",
                        "Chief Engineer",
                        "The tank is empty: I'm coming in for fuel.",
                        needsReply: false,
                        quickOptions: null,
                        actions: null,
                        strategyKey: $"low-fuel-{carNumber}-{low.Lap}");
                    break;
                }
                case OutOfFuelEvent dry when string.Equals(
                    dry.TeamName,
                    _playerTeamName,
                    StringComparison.Ordinal):
                {
                    int carNumber = FindCarNumber(dry.DriverName);
                    AppendRadioMessage(
                        carNumber,
                        lap,
                        RadioMessageType.Driver,
                        dry.DriverName ?? "Driver",
                        "Chief Engineer",
                        "No fuel, no fuel! The car has stopped.",
                        needsReply: false,
                        quickOptions: null,
                        actions: null,
                        strategyKey: $"out-of-fuel-{carNumber}-{dry.Lap}");
                    break;
                }
            }
        }
    }

    private void AddRaceControlMessage(FlagChangedEvent flagChange)
    {
        RaceControlMessageType type = flagChange switch
        {
            { Ending: true } => RaceControlMessageType.SafetyCarEnding,
            { Flag: TrackFlag.SafetyCar or TrackFlag.VirtualSafetyCar } =>
                RaceControlMessageType.SafetyCarDeployed,
            _ => RaceControlMessageType.FlagChanged
        };
        _raceControlMessages.Add(new RaceControlMessageView(
            flagChange.Lap,
            flagChange.Sector,
            flagChange.Flag is TrackFlag.SafetyCar or TrackFlag.VirtualSafetyCar ? 5 : 3,
            type,
            flagChange.Description,
            null));
        if (_raceControlMessages.Count > 30)
        {
            _raceControlMessages.RemoveRange(0, _raceControlMessages.Count - 30);
        }

        if (!flagChange.Ending)
        {
            _flagChanges++;
        }
    }

    /// <summary>
    /// Engineer calls driven by the conditions: a box call when the car is on
    /// the wrong tyre for the track, and a cheap-stop call under a safety car.
    /// These come before ordinary strategy calls and replace an unanswered one.
    /// An unanswered weather call is made again every lap with what it costs
    /// now; one the player turned down waits <see cref="AskAgainLaps"/> laps.
    /// A call whose reason has gone is taken down.
    /// </summary>
    private void EnsureConditionsAdvice(
        int currentLap,
        RaceConditionsSnapshot conditions,
        IReadOnlyList<RaceCarSnapshot> ownCars,
        IReadOnlyList<WeatherTyreCall> tyreCalls)
    {
        if (currentLap >= _totalLaps)
        {
            return;
        }

        bool neutralised = conditions.Flag is TrackFlag.SafetyCar or TrackFlag.VirtualSafetyCar;

        foreach (RaceCarSnapshot car in ownCars.Where(car => !car.Retired))
        {
            int carNumber = CarNumberOrNull(car.DriverName) ?? 0;
            if (carNumber < 1 ||
                PendingStops(car.DriverName).Any(call =>
                    call.Command is PitCommand { Plan: StopPlan.Order } ||
                    (IsRainStop(call) && LapOfTick(call.ApplyAtTick) == currentLap + 1)))
            {
                continue;
            }

            string key;
            string text;
            TyreCompound boxTyre;
            RadioHistoryEntry? open = OpenQuestion(carNumber);
            if (tyreCalls.FirstOrDefault(call => call.DriverName == car.DriverName) is WeatherTyreCall tyreCall)
            {
                boxTyre = tyreCall.Tyre;
                key = $"weather-{carNumber}-{boxTyre}-{car.PitStops}";
                text = WeatherCallText(tyreCall, conditions, car);
                RadioHistoryEntry? last = _radioHistory.LastOrDefault(entry =>
                    entry.CarNumber == carNumber && entry.StrategyKey == key);
                int asked = last?.Message.Lap ?? int.MinValue;
                if (last is not null && currentLap - asked < (last.Message.NeedsReply ? 1 : AskAgainLaps))
                {
                    continue;
                }

                // Asked again: the new call takes the old one's place.
                _radioHistory.RemoveAll(entry => entry.CarNumber == carNumber && entry.StrategyKey == key);
            }
            else if (neutralised && RaceWeather.SuitsTrack(car.Tyre, conditions.Wetness) && car.TyreAgeLaps >= 4)
            {
                boxTyre = car.Tyre;
                bool safetyCar = conditions.Flag == TrackFlag.SafetyCar;
                key = $"neutralised-{carNumber}-{_flagChanges}";
                text = $"Box this lap? {(safetyCar ? "Safety car" : "Virtual safety car")}: a stop costs " +
                    $"{(safetyCar ? 9 : 12)}s instead of 20s.";
            }
            else
            {
                if (open is not null &&
                    (open.StrategyKey.StartsWith("weather-", StringComparison.Ordinal) ||
                        (!neutralised && open.StrategyKey.StartsWith("neutralised-", StringComparison.Ordinal))))
                {
                    _radioHistory.Remove(open);
                }

                continue;
            }

            if (_radioHistory.Any(entry =>
                entry.CarNumber == carNumber &&
                string.Equals(entry.StrategyKey, key, StringComparison.Ordinal)))
            {
                continue;
            }

            // This call is urgent: it replaces any older unanswered question.
            MarkRadioRequestsHandled(carNumber);
            AppendRadioMessage(
                carNumber,
                currentLap,
                RadioMessageType.Engineer,
                "Chief Engineer",
                car.DriverName ?? "Driver",
                text,
                needsReply: true,
                new[] { $"Box this lap ({boxTyre})", "Stay out" },
                new PitWallCommand?[]
                {
                    new PitCallCommand(carNumber, 0, ToPitWallTyre(boxTyre)),
                    null
                },
                key);
        }
    }

    /// <summary>The question, why the car is on the wrong tyre, and what that costs.</summary>
    private static string WeatherCallText(
        WeatherTyreCall call,
        RaceConditionsSnapshot conditions,
        RaceCarSnapshot car)
    {
        string fitted = RaceWeather.IsSlick(call.Fitted) ? "slicks" : TyrePlural(call.Fitted);
        string cost = call.SecondsLostPerLap.ToString("0.0", CultureInfo.InvariantCulture);
        string reason = car.TyreWearPercent >= 100 ? $"Our {fitted} are finished"
            : RaceWeather.IsSlick(call.Tyre) ? "The track is drying"
            : call.Tyre == TyreCompound.Wet
                ? conditions.Wetness >= RaceWeather.WetThreshold ? "Standing water" : "The rain is setting in"
            : RaceWeather.IsSlick(call.Fitted) ? "Too wet for slicks"
            : "The rain is easing";
        // The question comes first, so a small panel cuts the reason and not the question.
        return $"Box for {TyrePlural(call.Tyre)}? {reason}: {fitted} lose {cost}s a lap.";
    }

    private static string TyrePlural(TyreCompound tyre) => tyre switch
    {
        TyreCompound.Intermediate => "inters",
        TyreCompound.Wet => "wets",
        _ => tyre.ToString().ToLowerInvariant() + "s"
    };

    private static RaceFlagState ToFlagState(TrackFlag flag) => flag switch
    {
        TrackFlag.Yellow => RaceFlagState.Yellow,
        TrackFlag.VirtualSafetyCar => RaceFlagState.VirtualSafetyCar,
        TrackFlag.SafetyCar => RaceFlagState.SafetyCar,
        _ => RaceFlagState.Green
    };

    private static WeatherView BuildWeatherView(
        RaceConditionsSnapshot conditions,
        RaceCarSnapshot? selectedCar,
        WeatherTyreCall? tyreCall)
    {
        double wetness = conditions.Wetness;
        bool raining = RaceWeather.IsRaining(conditions.RainIntensity);
        WeatherForecastPoint[] forecast = conditions.Forecast
            .Select(point => new WeatherForecastPoint(
                point.Lap,
                point.RainProbabilityPercent,
                point.LapsAhead <= 2
                    ? EstimateConfidence.High
                    : point.LapsAhead <= 5
                        ? EstimateConfidence.Medium
                        : EstimateConfidence.Low))
            .ToArray();
        int rainNow = raining
            ? (int)Math.Round(55 + 45 * conditions.RainIntensity)
            : forecast.FirstOrDefault()?.RainProbabilityPercent ?? 0;
        return new WeatherView(
            conditions.AirTemperatureCelsius,
            conditions.TrackTemperatureCelsius,
            null,
            null,
            (int)Math.Round(45 + 50 * conditions.RainIntensity),
            wetness < RaceWeather.DampThreshold
                ? TrackWetness.Dry
                : wetness < RaceWeather.WetThreshold
                    ? TrackWetness.Damp
                    : TrackWetness.Wet,
            Math.Round(1 - 0.45 * wetness, 2),
            rainNow,
            forecast,
            forecast.Length == 0 ? null : EstimateConfidence.Medium,
            WeatherAdvice(conditions, selectedCar, tyreCall, forecast),
            raining
                ? null
                : forecast.FirstOrDefault(point => point.RainProbabilityPercent >= RaceSimulation.RainLikelyPercent)?.Lap);
    }

    private static string WeatherAdvice(
        RaceConditionsSnapshot conditions,
        RaceCarSnapshot? car,
        WeatherTyreCall? tyreCall,
        IReadOnlyList<WeatherForecastPoint> forecast)
    {
        // The order comes first, so a narrow panel never cuts it off.
        if (tyreCall is not null)
        {
            return string.Create(
                CultureInfo.InvariantCulture,
                $"Box for {TyrePlural(tyreCall.Tyre)}: losing {tyreCall.SecondsLostPerLap:0.0}s a lap.");
        }

        if (car is not null && !car.Retired && !RaceWeather.SuitsTrack(car.Tyre, conditions.Wetness))
        {
            return "Stay out: a stop won't pay back.";
        }

        if (RaceWeather.IsRaining(conditions.RainIntensity))
        {
            return $"Raining; the track is {RaceWeather.Describe(conditions.Wetness)}.";
        }

        WeatherForecastPoint? rain = forecast.FirstOrDefault(point =>
            point.RainProbabilityPercent >= RaceSimulation.RainLikelyPercent);
        if (rain is not null)
        {
            return $"Rain likely around L{rain.Lap}.";
        }

        WeatherForecastPoint[] possible = forecast
            .SkipWhile(point => !(point.RainProbabilityPercent >= RaceSimulation.RainPossiblePercent))
            .TakeWhile(point => point.RainProbabilityPercent >= RaceSimulation.RainPossiblePercent)
            .ToArray();
        return possible.Length > 0
            ? possible.Length == 1
                ? $"Rain possible, L{possible[0].Lap}."
                : $"Rain possible, L{possible[0].Lap}-L{possible[^1].Lap}."
            : conditions.Wetness > 0.05 ? "Dry now; the track is drying." : "Dry. No rain expected.";
    }

    private int? CarNumberOrNull(string? driverName)
    {
        int index = Array.FindIndex(
            _playerDriverNames,
            name => string.Equals(name, driverName, StringComparison.Ordinal));
        return index < 0 ? null : index + 1;
    }

    private int CarNumberOrLast(string? driverName)
    {
        return CarNumberOrNull(driverName) ?? int.MaxValue;
    }

    private int FindCarNumber(string? driverName)
    {
        int index = Array.FindIndex(
            _playerDriverNames,
            name => string.Equals(name, driverName, StringComparison.Ordinal));
        return index < 0 ? 1 : index + 1;
    }

    private static string SignedSeconds(double seconds)
    {
        return seconds.ToString("+0.0;-0.0;0.0", CultureInfo.InvariantCulture) + "s";
    }

    private static int LapOfTick(int tick)
    {
        return (tick - 1) / RaceSimulation.SectorsPerLap + 1;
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
            TyreCompound.Intermediate => "I",
            TyreCompound.Wet => "W",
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
