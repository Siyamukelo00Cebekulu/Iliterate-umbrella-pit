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
    private readonly List<RadioHistoryEntry> _radioHistory = new();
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
                RaceStrategyAdvisor.GetFuelAdvice(snapshot, _playerTeamName, _totalLaps);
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
                Weather: conditions is null ? null : BuildWeatherView(conditions, selectedCar),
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
        RaceCarSnapshot[] ownCars = snapshot.Cars?
            .Where(car => string.Equals(car.TeamName, _playerTeamName, StringComparison.Ordinal))
            .ToArray() ?? Array.Empty<RaceCarSnapshot>();
        if (snapshot.Conditions is RaceConditionsSnapshot conditions)
        {
            EnsureConditionsAdvice(snapshot.CurrentLap, conditions, ownCars);
        }

        EnsureRadioAdvice(
            snapshot.CurrentLap,
            ownCars,
            _simulation.GetStrategyProjections(_playerTeamName),
            RaceStrategyAdvisor.GetFuelAdvice(snapshot, _playerTeamName, _totalLaps));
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
        int? boxLap = _pendingPitCalls
            .Where(call => call.Command is PitCommand pit && (pit.DriverName ?? car.DriverName) == car.DriverName)
            .Select(call => (int?)LapOfTick(call.ApplyAtTick))
            .FirstOrDefault();
        string? stance = car.Stance is BattleStance.Attack or BattleStance.Defend
            ? car.Stance.Value.ToString().ToLowerInvariant()
            : null;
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
                : string.Join(", ", new[] { stance, boxLap is int lap ? $"box L{lap}" : null }.Where(order => order is not null)),
            CarNumber: CarNumberOrNull(car.DriverName),
            GridPosition: car.StartingPosition);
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
            if (_radioHistory.Any(entry =>
                entry.CarNumber == carNumber && entry.Message.NeedsReply))
            {
                continue;
            }

            bool pitWindowOpensNextLap = projection is not null &&
                projection.PlannedStops > 0 &&
                projection.PitWindowStartLap <= currentLap + 1 &&
                projection.PitWindowEndLap >= currentLap + 1;
            bool paceChangeRecommended = projection is not null &&
                projection.CurrentPaceMode != projection.RecommendedPaceMode;
            if (fuel is null && !pitWindowOpensNextLap && !paceChangeRecommended)
            {
                continue;
            }

            string key = fuel is not null
                ? $"fuel-{carNumber}-{currentLap}"
                : $"strategy-{carNumber}-{projection!.PitWindowStartLap}-" +
                  $"{projection.PitWindowEndLap}-{projection.RecommendedPaceMode}";
            if (_radioHistory.Any(message =>
                message.CarNumber == carNumber &&
                string.Equals(message.StrategyKey, key, StringComparison.Ordinal)))
            {
                continue;
            }

            var options = new List<(string Label, PitWallCommand? Action)>();
            if (fuel is not null || pitWindowOpensNextLap)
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
                    $"Set {recommendedMode} pace",
                    new SetPaceCommand(carNumber, pace)));
            }

            options.Add(("Stay out", null));
            string advice = fuel?.Message ?? projection!.Recommendation;
            string text = advice;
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

    private RadioPanelView BuildRadioPanel(int currentTick)
    {
        RadioMessageView[] messages = _radioHistory
            .Select(entry => entry.Message with
            {
                // Answered calls are stored as read; others stay new for a lap.
                IsUnread = entry.Message.IsUnread &&
                    currentTick - entry.ReceivedAtTick < RadioNewForTicks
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
                quickOptions),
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

        MarkRadioRequestsHandled(command.CarNumber);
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
            AppliesOnLap: lap);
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
            AppliesOnLap: lap);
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
            AppliesOnLap: boxLap);
    }

    private void MarkRadioRequestsHandled(int? carNumber)
    {
        for (int index = 0; index < _radioHistory.Count; index++)
        {
            RadioHistoryEntry entry = _radioHistory[index];
            if (entry.Message.NeedsReply &&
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

        foreach (ScheduledRaceCommand scheduled in matching)
        {
            _simulation.CancelQueuedCommand(scheduled);
            _pendingPitCalls.Remove(scheduled);
        }

        return new RaceCommandSubmission(RaceCommandSubmissionStatus.Accepted);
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
            // The question is the other car's: say which car to pick.
            RadioHistoryEntry? waiting = _radioHistory.LastOrDefault(entry =>
                entry.CarNumber != car && entry.Message.NeedsReply);
            return Reject(waiting is { CarNumber: int other }
                ? $"Car {car} has no question waiting. Car {other} does: press {other}, then `radio {command.OptionNumber}`."
                : "There is no active radio recommendation for that car.");
        }

        RadioHistoryEntry entry = _radioHistory[historyIndex];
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
        string replyText = action switch
        {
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
        return result;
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
    /// </summary>
    private void EnsureConditionsAdvice(
        int currentLap,
        RaceConditionsSnapshot conditions,
        IReadOnlyList<RaceCarSnapshot> ownCars)
    {
        if (currentLap >= _totalLaps)
        {
            return;
        }

        foreach (RaceCarSnapshot car in ownCars.Where(car => !car.Retired))
        {
            int carNumber = CarNumberOrNull(car.DriverName) ?? 0;
            if (carNumber < 1 ||
                _pendingPitCalls.Any(call =>
                    call.Command is PitCommand pit && pit.DriverName == car.DriverName))
            {
                continue;
            }

            TyreCompound ideal = conditions.IdealTyreFamily;
            string key;
            string text;
            TyreCompound boxTyre;
            if (!RaceWeather.SuitsTrack(car.Tyre, conditions.Wetness))
            {
                boxTyre = RaceWeather.IsSlick(ideal) ? TyreCompound.Medium : ideal;
                key = $"weather-{carNumber}-{boxTyre}-{car.PitStops}";
                text = RaceWeather.IsSlick(ideal)
                    ? "The track is drying: slicks are faster now. Box for mediums?"
                    : ideal == TyreCompound.Wet
                        ? "Standing water out there. Box for full wets?"
                        : RaceWeather.IsSlick(car.Tyre)
                            ? "It's too wet for slicks, we're losing seconds and could crash. Box for inters?"
                            : "Rain is easing: inters are faster now. Box for inters?";
            }
            else if (conditions.Flag is TrackFlag.SafetyCar or TrackFlag.VirtualSafetyCar &&
                car.TyreAgeLaps >= 4)
            {
                boxTyre = RaceWeather.IsSlick(car.Tyre) ? car.Tyre : ideal;
                bool safetyCar = conditions.Flag == TrackFlag.SafetyCar;
                key = $"neutralised-{carNumber}-{_flagChanges}";
                text = $"{(safetyCar ? "Safety car" : "Virtual safety car")}: a stop costs " +
                    $"{(safetyCar ? 9 : 12)}s instead of 20s. Box this lap?";
            }
            else
            {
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

    private static RaceFlagState ToFlagState(TrackFlag flag) => flag switch
    {
        TrackFlag.Yellow => RaceFlagState.Yellow,
        TrackFlag.VirtualSafetyCar => RaceFlagState.VirtualSafetyCar,
        TrackFlag.SafetyCar => RaceFlagState.SafetyCar,
        _ => RaceFlagState.Green
    };

    private static WeatherView BuildWeatherView(
        RaceConditionsSnapshot conditions,
        RaceCarSnapshot? selectedCar)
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
            WeatherAdvice(conditions, selectedCar, forecast),
            raining
                ? null
                : forecast.FirstOrDefault(point => point.RainProbabilityPercent >= RaceSimulation.RainLikelyPercent)?.Lap);
    }

    private static string WeatherAdvice(
        RaceConditionsSnapshot conditions,
        RaceCarSnapshot? car,
        IReadOnlyList<WeatherForecastPoint> forecast)
    {
        TyreCompound ideal = conditions.IdealTyreFamily;
        if (car is not null && !car.Retired && !RaceWeather.SuitsTrack(car.Tyre, conditions.Wetness))
        {
            return RaceWeather.IsSlick(ideal)
                ? "Dry enough for slicks: box."
                : ideal == TyreCompound.Wet
                    ? "Standing water: box for wets."
                    : "Wrong tyres for a damp track: box for inters.";
        }

        if (RaceWeather.IsRaining(conditions.RainIntensity))
        {
            return $"Raining; the track is {RaceWeather.Describe(conditions.Wetness)}.";
        }

        WeatherForecastPoint? rain = forecast.FirstOrDefault(point =>
            point.RainProbabilityPercent >= 60);
        return rain is null
            ? conditions.Wetness > 0.05 ? "Dry now; the track is drying." : "Dry. No rain expected."
            : $"Rain likely around L{rain.Lap}.";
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
