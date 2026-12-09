namespace PaddockMaster.Core;

public sealed class RaceSimulation
{
    private const double PitLossSeconds = 20;

    private sealed record ForecastPlan(
        int PitOffset,
        TyreCompound Tyre,
        double ProjectedFinishTimeSeconds);

    private sealed class RuntimeEntry
    {
        public RuntimeEntry(RaceEntry entry, int index)
        {
            Entry = entry;
            Index = index;
        }

        public RaceEntry Entry { get; }
        public int Index { get; }
        public double TotalTime { get; set; }
        public int LapsCompleted { get; set; }
        public double Fuel { get; set; } = 100;
        public TyreCompound Tyre { get; set; }
        public int TyreAge { get; set; }
        public int PitStops { get; set; }
        public int StartingPosition { get; set; }
        public double? LastLapTime { get; set; }
        public double? BestLapTime { get; set; }
        public List<double> LapTimes { get; } = new();
        public List<RaceTelemetrySample> TelemetrySamples { get; } = new();
        public PaceMode PaceMode { get; set; } = PaceMode.Neutral;
        public bool Retired { get; set; }
        public bool FailedThisLap { get; set; }
    }

    private readonly IReadOnlyList<RaceEntry> _entries;
    private readonly int _lapCount;
    private readonly SeededRandom _random;
    private readonly RuntimeEntry[] _runtime;
    private readonly List<ScheduledRaceCommand> _commands = new();
    private readonly List<ScheduledRaceCommand> _commandHistory = new();
    private readonly List<RaceEvent> _events = new();
    private int _currentLap;
    private int _strategyProjectionCacheLap = -1;
    private string? _strategyProjectionCacheTeam;
    private IReadOnlyList<RaceStrategyProjectionSnapshot> _strategyProjectionCache =
        Array.Empty<RaceStrategyProjectionSnapshot>();

    public RaceStatus Status { get; private set; } = RaceStatus.Ready;
    public IReadOnlyList<QualifyingResult> Qualifying { get; private set; } = Array.Empty<QualifyingResult>();
    public IReadOnlyList<RaceEvent> Events => _events;
    public IReadOnlyList<ScheduledRaceCommand> CommandHistory => _commandHistory.ToArray();

    public RaceSimulation(IReadOnlyList<RaceEntry> entries, int lapCount, int seed)
    {
        if (entries.Count != 20)
        {
            throw new ArgumentException("A race requires exactly 20 entries.", nameof(entries));
        }

        if (lapCount < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(lapCount));
        }

        _entries = entries;
        _lapCount = lapCount;
        _random = new SeededRandom(seed);
        _runtime = entries.Select((entry, index) => new RuntimeEntry(entry, index)
        {
            Tyre = entry.StartingTyre
        }).ToArray();
    }

    public IReadOnlyList<QualifyingResult> RunQualifying()
    {
        var results = _runtime.Select(runtime =>
        {
            RaceEntry entry = runtime.Entry;
            double variation = _random.NextInt(0, 21) / 10d;
            double score =
                entry.DriverPace * 0.38 +
                entry.Power * 0.24 +
                entry.Aero * 0.24 +
                entry.Reliability * 0.08 +
                variation;
            return (Runtime: runtime, Result: new QualifyingResult(entry.TeamName, score));
        })
            .OrderByDescending(item => item.Result.Score)
            .ThenBy(item => item.Result.TeamName, StringComparer.Ordinal)
            .ToArray();
        for (int index = 0; index < results.Length; index++)
        {
            results[index].Runtime.StartingPosition = index + 1;
        }

        Qualifying = results.Select(item => item.Result).ToArray();
        Status = RaceStatus.QualifyingComplete;
        return Qualifying;
    }

    public void QueueCommand(RaceCommand command)
    {
        QueueCommand(command, _currentLap + 1);
    }

    public void QueueCommand(RaceCommand command, int applyAtTick)
    {
        if (Status == RaceStatus.Finished)
        {
            throw new InvalidOperationException("Commands cannot be queued after the race.");
        }

        ArgumentNullException.ThrowIfNull(command);
        if (applyAtTick <= _currentLap || applyAtTick > _lapCount)
        {
            throw new ArgumentOutOfRangeException(
                nameof(applyAtTick),
                "Commands must target an upcoming race tick.");
        }

        var scheduledCommand = new ScheduledRaceCommand(applyAtTick, command);
        _commands.Add(scheduledCommand);
        _commandHistory.Add(scheduledCommand);
    }

    public bool CancelQueuedCommand(ScheduledRaceCommand scheduledCommand)
    {
        if (Status == RaceStatus.Finished)
        {
            return false;
        }

        bool removed = _commands.Remove(scheduledCommand);
        if (removed)
        {
            _commandHistory.Remove(scheduledCommand);
        }

        return removed;
    }

    public void Start()
    {
        if (Status != RaceStatus.QualifyingComplete)
        {
            throw new InvalidOperationException("Qualifying must complete before the race starts.");
        }

        Status = RaceStatus.Racing;
        _events.Add(new RaceStartedEvent(_lapCount, _runtime.Length));
    }

    public bool Step()
    {
        if (Status == RaceStatus.Ready)
        {
            throw new InvalidOperationException("Run qualifying and start the race first.");
        }

        if (Status == RaceStatus.Finished)
        {
            return false;
        }

        if (Status == RaceStatus.QualifyingComplete)
        {
            Start();
        }

        ProcessCommands();
        _currentLap++;

        foreach (RuntimeEntry runtime in _runtime)
        {
            runtime.FailedThisLap = false;
            runtime.LastLapTime = null;
            if (runtime.Retired)
            {
                continue;
            }

            if (HasMechanicalFailure(runtime))
            {
                runtime.Retired = true;
                runtime.FailedThisLap = true;
                _events.Add(new MechanicalFailureEvent(runtime.Entry.TeamName, _currentLap));
                continue;
            }

            double lapTime = CalculateLapTime(runtime);
            runtime.TotalTime += lapTime;
            runtime.LapsCompleted++;
            runtime.LastLapTime = lapTime;
            runtime.BestLapTime = runtime.BestLapTime is double bestLapTime
                ? Math.Min(bestLapTime, lapTime)
                : lapTime;
            runtime.LapTimes.Add(Math.Round(lapTime, 3));
            runtime.Fuel = Math.Max(0, runtime.Fuel - FuelPerLap(runtime.PaceMode));
            runtime.TyreAge++;
            runtime.TelemetrySamples.AddRange(CreateTelemetrySamples(runtime, lapTime));
            if (runtime.TelemetrySamples.Count > 60)
            {
                runtime.TelemetrySamples.RemoveRange(
                    0,
                    runtime.TelemetrySamples.Count - 60);
            }
        }

        ApplyOvertakes();

        IReadOnlyList<string> order = OrderedRuntimes()
            .Select(runtime => runtime.Entry.TeamName)
            .ToArray();
        _events.Add(new LapCompletedEvent(_currentLap, order));

        if (_currentLap >= _lapCount)
        {
            Finish();
        }

        return Status != RaceStatus.Finished;
    }

    public void RunToEnd()
    {
        if (Status == RaceStatus.Ready)
        {
            RunQualifying();
            Start();
        }

        while (Status != RaceStatus.Finished)
        {
            Step();
        }
    }

    public RaceSimulationSnapshot GetSnapshot(string? playerTeamName = null)
    {
        RuntimeEntry[] startingOrder = _runtime
            .OrderBy(runtime => runtime.StartingPosition)
            .ToArray();
        return new RaceSimulationSnapshot(
            Status,
            _currentLap,
            startingOrder.Select(runtime => runtime.Index).ToArray(),
            GetResults(),
            CreateCarSnapshots(playerTeamName));
    }

    public IReadOnlyList<RaceStrategyProjectionSnapshot> GetStrategyProjections(
        string playerTeamName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(playerTeamName);
        if (_strategyProjectionCacheLap == _currentLap &&
            string.Equals(
                _strategyProjectionCacheTeam,
                playerTeamName,
                StringComparison.Ordinal))
        {
            return _strategyProjectionCache;
        }

        int remainingLaps = Math.Max(0, _lapCount - _currentLap);
        if (remainingLaps == 0)
        {
            _strategyProjectionCacheLap = _currentLap;
            _strategyProjectionCacheTeam = playerTeamName;
            _strategyProjectionCache = Array.Empty<RaceStrategyProjectionSnapshot>();
            return Array.Empty<RaceStrategyProjectionSnapshot>();
        }

        RuntimeEntry[] ordered = OrderedRuntimes()
            .Where(runtime => !runtime.Retired)
            .ToArray();
        var currentPositions = ordered
            .Select((runtime, index) => (runtime, Position: index + 1))
            .ToDictionary(item => item.runtime, item => item.Position);
        RuntimeEntry[] playerCars = ordered
            .Where(runtime => string.Equals(
                runtime.Entry.TeamName,
                playerTeamName,
                StringComparison.Ordinal))
            .ToArray();

        _strategyProjectionCache = playerCars.Select(playerCar =>
        {
            double noStopTime = ForecastTotalTime(
                playerCar,
                remainingLaps,
                pitOffset: null,
                pitTyre: null);
            ForecastPlan[] pitPlans = Enumerable.Range(1, remainingLaps)
                .SelectMany(offset => Enum.GetValues<TyreCompound>()
                    .Select(tyre => new ForecastPlan(
                        offset,
                        tyre,
                        ForecastTotalTime(playerCar, remainingLaps, offset, tyre))))
                .ToArray();
            ForecastPlan bestPitPlan = pitPlans
                .OrderBy(plan => plan.ProjectedFinishTimeSeconds)
                .ThenBy(plan => plan.PitOffset)
                .ThenBy(plan => CompoundPreference(plan.Tyre))
                .First();
            PaceMode recommendedPace = Enum.GetValues<PaceMode>()
                .Select(mode => (
                    Mode: mode,
                    Time: ForecastBestTimeForPace(
                        playerCar,
                        remainingLaps,
                        mode)))
                .OrderBy(item => item.Time)
                .ThenBy(item => item.Mode == playerCar.PaceMode ? 0 : 1)
                .First()
                .Mode;
            bool recommendPit = bestPitPlan.ProjectedFinishTimeSeconds < noStopTime - 1;
            ForecastPlan? selectedPlan = recommendPit ? bestPitPlan : null;

            ForecastPlan[] pitWindowPlans = recommendPit
                ? pitPlans.Where(plan =>
                    plan.ProjectedFinishTimeSeconds <=
                        bestPitPlan.ProjectedFinishTimeSeconds + 1 &&
                    plan.ProjectedFinishTimeSeconds < noStopTime - 1)
                    .ToArray()
                : Array.Empty<ForecastPlan>();
            int? pitWindowStart = pitWindowPlans.Length == 0
                ? null
                : _currentLap + pitWindowPlans.Min(plan => plan.PitOffset);
            int? pitWindowEnd = pitWindowPlans.Length == 0
                ? null
                : _currentLap + pitWindowPlans.Max(plan => plan.PitOffset);

            ForecastPlan immediatePlan = pitPlans
                .Where(plan => plan.PitOffset == 1)
                .OrderBy(plan => plan.ProjectedFinishTimeSeconds)
                .ThenBy(plan => CompoundPreference(plan.Tyre))
                .First();
            double timeDeltaPittingNow =
                immediatePlan.ProjectedFinishTimeSeconds - noStopTime;
            double playerTimeAtRejoin = ForecastTotalTime(
                playerCar,
                1,
                pitOffset: 1,
                immediatePlan.Tyre);
            var rejoinOrder = ordered
                .Select(runtime => new
                {
                    Runtime = runtime,
                    Time = ReferenceEquals(runtime, playerCar)
                        ? playerTimeAtRejoin
                        : ForecastTotalTime(runtime, 1, pitOffset: null, pitTyre: null)
                })
                .OrderBy(item => item.Time)
                .ThenBy(item => currentPositions[item.Runtime])
                .ToArray();
            int rejoinPosition = Array.FindIndex(
                rejoinOrder,
                item => ReferenceEquals(item.Runtime, playerCar)) + 1;
            double[] nearbyGaps = rejoinOrder
                .Where(item => !ReferenceEquals(item.Runtime, playerCar))
                .Select(item => Math.Abs(item.Time - playerTimeAtRejoin))
                .Where(gap => gap <= 2)
                .ToArray();

            RivalPitProjectionSnapshot[] rivalProjections = ordered
                .Where(runtime => !ReferenceEquals(runtime, playerCar))
                .OrderBy(runtime => Math.Abs(
                    currentPositions[runtime] - currentPositions[playerCar]))
                .ThenBy(runtime => currentPositions[runtime])
                .Take(3)
                .Select(rival => CreateRivalProjection(
                    playerCar,
                    rival,
                    remainingLaps))
                .ToArray();

            string recommendation = recommendPit
                ? $"Pit window L{pitWindowStart}-L{pitWindowEnd}; best lap " +
                  $"L{_currentLap + bestPitPlan.PitOffset} for {bestPitPlan.Tyre}. " +
                  $"Projected gain {noStopTime - bestPitPlan.ProjectedFinishTimeSeconds:0.0}s. " +
                  $"Best modeled pace: {recommendedPace}."
                : $"Stay out; the best one-stop plan is " +
                  $"{bestPitPlan.ProjectedFinishTimeSeconds - noStopTime:0.0}s slower. " +
                  $"Best modeled pace: {recommendedPace}.";

            return new RaceStrategyProjectionSnapshot(
                playerCar.Entry.DriverName ?? "Unknown driver",
                playerCar.PaceMode,
                recommendedPace,
                selectedPlan is null
                    ? null
                    : _currentLap + selectedPlan.PitOffset,
                pitWindowStart,
                pitWindowEnd,
                selectedPlan?.Tyre,
                selectedPlan is null ? 0 : 1,
                selectedPlan?.ProjectedFinishTimeSeconds ?? noStopTime,
                timeDeltaPittingNow,
                rejoinPosition,
                nearbyGaps.Length,
                rivalProjections,
                recommendation);
        }).ToArray();
        _strategyProjectionCacheLap = _currentLap;
        _strategyProjectionCacheTeam = playerTeamName;
        return _strategyProjectionCache;
    }

    public IReadOnlyList<RaceResult> GetResults()
    {
        RuntimeEntry[] ordered = OrderedRuntimes();
        var results = new List<RaceResult>(ordered.Length);
        for (int index = 0; index < ordered.Length; index++)
        {
            RuntimeEntry runtime = ordered[index];
            results.Add(new RaceResult(
                index + 1,
                runtime.Entry.TeamName,
                runtime.LapsCompleted,
                Math.Round(runtime.TotalTime, 3),
                runtime.Retired ? "Retired" : runtime.LapsCompleted == _lapCount ? "Finished" : "Racing",
                runtime.Entry.DriverName));
        }

        return results;
    }

    public IReadOnlyList<RaceResult> Replay(IReadOnlyList<RaceCommand> commands)
    {
        foreach (RaceCommand command in commands)
        {
            QueueCommand(command);
        }

        RunToEnd();
        return GetResults();
    }

    public IReadOnlyList<RaceResult> ReplayScheduled(
        IReadOnlyList<ScheduledRaceCommand> commands)
    {
        foreach (ScheduledRaceCommand command in commands)
        {
            QueueCommand(command.Command, command.ApplyAtTick);
        }

        RunToEnd();
        return GetResults();
    }

    private void ProcessCommands()
    {
        ScheduledRaceCommand[] dueCommands = _commands
            .Where(command => command.ApplyAtTick == _currentLap + 1)
            .ToArray();
        foreach (ScheduledRaceCommand scheduledCommand in dueCommands)
        {
            _commands.Remove(scheduledCommand);
            switch (scheduledCommand.Command)
            {
                case SetPaceModeCommand pace:
                    foreach (RuntimeEntry runtime in _runtime.Where(runtime =>
                        (pace.TeamName is null || runtime.Entry.TeamName == pace.TeamName) &&
                        (pace.DriverName is null || runtime.Entry.DriverName == pace.DriverName)))
                    {
                        runtime.PaceMode = pace.PaceMode;
                        _events.Add(new PaceChangedEvent(
                            runtime.Entry.TeamName,
                            pace.PaceMode,
                            runtime.Entry.DriverName));
                    }
                    break;

                case PitCommand pit:
                    foreach (RuntimeEntry runtime in _runtime.Where(runtime =>
                        !runtime.Retired &&
                        (pit.TeamName is null || runtime.Entry.TeamName == pit.TeamName) &&
                        (pit.DriverName is null || runtime.Entry.DriverName == pit.DriverName)))
                    {
                        if (pit.Tyre is TyreCompound tyre)
                        {
                            runtime.Tyre = tyre;
                        }

                        runtime.TyreAge = 0;
                        runtime.Fuel = 100;
                        runtime.TotalTime += PitLossSeconds;
                        runtime.PitStops++;
                        _events.Add(new PitCompletedEvent(
                            runtime.Entry.TeamName,
                            runtime.Tyre,
                            runtime.Entry.DriverName));
                    }
                    break;
            }
        }
    }

    private IReadOnlyList<RaceCarSnapshot> CreateCarSnapshots(string? playerTeamName)
    {
        RuntimeEntry[] ordered = OrderedRuntimes();
        RuntimeEntry? leader = ordered.FirstOrDefault(runtime => !runtime.Retired);
        var snapshots = new RaceCarSnapshot[ordered.Length];
        for (int index = 0; index < ordered.Length; index++)
        {
            RuntimeEntry runtime = ordered[index];
            RuntimeEntry? ahead = index > 0 ? ordered[index - 1] : null;
            bool isPlayerCar = playerTeamName is not null &&
                string.Equals(
                    runtime.Entry.TeamName,
                    playerTeamName,
                    StringComparison.Ordinal);
            double? gapToLeader = leader is not null &&
                runtime.LapsCompleted == leader.LapsCompleted &&
                !runtime.Retired
                    ? Math.Round(runtime.TotalTime - leader.TotalTime, 3)
                    : null;
            double? intervalToAhead = ahead is not null &&
                runtime.LapsCompleted == ahead.LapsCompleted &&
                !runtime.Retired &&
                !ahead.Retired
                    ? Math.Round(runtime.TotalTime - ahead.TotalTime, 3)
                    : null;
            double fuelBurn = FuelPerLap(runtime.PaceMode);

            snapshots[index] = new RaceCarSnapshot(
                index + 1,
                runtime.Entry.TeamName,
                runtime.Entry.DriverName,
                runtime.LapsCompleted,
                Math.Round(runtime.TotalTime, 3),
                gapToLeader,
                intervalToAhead,
                runtime.LastLapTime is double lastLapTime
                    ? Math.Round(lastLapTime, 3)
                    : null,
                runtime.BestLapTime is double bestLapTime
                    ? Math.Round(bestLapTime, 3)
                    : null,
                runtime.Tyre,
                runtime.TyreAge,
                runtime.PitStops,
                runtime.StartingPosition - index - 1,
                runtime.Retired,
                isPlayerCar ? runtime.PaceMode : null,
                isPlayerCar ? Math.Round(runtime.Fuel, 2) : null,
                isPlayerCar ? Math.Round(runtime.Fuel / fuelBurn, 2) : null,
                isPlayerCar ? fuelBurn : null,
                isPlayerCar ? runtime.LapTimes.TakeLast(20).ToArray() : null,
                isPlayerCar ? runtime.TelemetrySamples.ToArray() : null);
        }

        return snapshots;
    }

    private double CalculateLapTime(RuntimeEntry runtime)
    {
        double expectedLapTime = CalculateExpectedLapTime(
            runtime.Entry,
            runtime.Tyre,
            runtime.TyreAge,
            runtime.Fuel,
            runtime.PaceMode);
        double randomVariation = _random.NextInt(-30, 31) / 10d;
        return Math.Max(58, expectedLapTime + randomVariation);
    }

    private static IReadOnlyList<RaceTelemetrySample> CreateTelemetrySamples(
        RuntimeEntry runtime,
        double lapTime)
    {
        double[] sectorDistancesKm = { 1.5, 2.0, 1.5 };
        double[] sectorTimeFractions = { 0.30, 0.42, 0.28 };
        int paceThrottle = runtime.PaceMode switch
        {
            PaceMode.Conserve => 72,
            PaceMode.Neutral => 84,
            PaceMode.Push => 96,
            _ => throw new ArgumentOutOfRangeException(nameof(runtime.PaceMode))
        };
        double paceTemperature = runtime.PaceMode switch
        {
            PaceMode.Conserve => 0,
            PaceMode.Neutral => 5,
            PaceMode.Push => 12,
            _ => throw new ArgumentOutOfRangeException(nameof(runtime.PaceMode))
        };
        double compoundTemperature = runtime.Tyre switch
        {
            TyreCompound.Soft => 4,
            TyreCompound.Medium => 0,
            TyreCompound.Hard => -3,
            _ => throw new ArgumentOutOfRangeException(nameof(runtime.Tyre))
        };

        return Enumerable.Range(0, sectorDistancesKm.Length)
            .Select(index =>
            {
                double sectorSeconds = lapTime * sectorTimeFractions[index];
                double speed = sectorDistancesKm[index] / sectorSeconds * 3600;
                int gear = Math.Clamp(
                    (int)Math.Round(speed / 34, MidpointRounding.AwayFromZero),
                    1,
                    8);
                int brake = index == 1
                    ? runtime.PaceMode == PaceMode.Push ? 35 : 28
                    : 4;
                int throttle = Math.Clamp(
                    paceThrottle - (index == 1 ? 18 : 0),
                    0,
                    100);
                double tyreTemperature = Math.Clamp(
                    84 + compoundTemperature + runtime.TyreAge * 0.45,
                    65,
                    125);

                return new RaceTelemetrySample(
                    runtime.LapsCompleted,
                    index + 1,
                    Math.Round(speed, 1),
                    gear,
                    Math.Round(5.5 + speed / (gear * 35), 1),
                    throttle,
                    brake,
                    Math.Round(88 + paceTemperature, 1),
                    Math.Round(118 + brake * 1.6 + index * 3, 1),
                    Math.Round(tyreTemperature, 1),
                    index == sectorDistancesKm.Length - 1
                        ? Math.Round(lapTime, 3)
                        : null);
            })
            .ToArray();
    }

    private double ForecastTotalTime(
        RuntimeEntry runtime,
        int lapsToProject,
        int? pitOffset,
        TyreCompound? pitTyre,
        PaceMode? paceOverride = null)
    {
        PaceMode paceMode = paceOverride ?? runtime.PaceMode;
        double totalTime = runtime.TotalTime;
        double fuel = runtime.Fuel;
        TyreCompound tyre = runtime.Tyre;
        int tyreAge = runtime.TyreAge;

        for (int offset = 1; offset <= lapsToProject; offset++)
        {
            if (pitOffset == offset)
            {
                totalTime += PitLossSeconds;
                fuel = 100;
                tyreAge = 0;
                if (pitTyre is TyreCompound newTyre)
                {
                    tyre = newTyre;
                }
            }

            totalTime += CalculateExpectedLapTime(
                runtime.Entry,
                tyre,
                tyreAge,
                fuel,
                paceMode);
            fuel = Math.Max(0, fuel - FuelPerLap(paceMode));
            tyreAge++;
        }

        return totalTime;
    }

    private double ForecastBestTimeForPace(
        RuntimeEntry runtime,
        int remainingLaps,
        PaceMode paceMode)
    {
        double bestTime = ForecastTotalTime(
            runtime,
            remainingLaps,
            pitOffset: null,
            pitTyre: null,
            paceOverride: paceMode);
        for (int offset = 1; offset <= remainingLaps; offset++)
        {
            foreach (TyreCompound tyre in Enum.GetValues<TyreCompound>())
            {
                bestTime = Math.Min(
                    bestTime,
                    ForecastTotalTime(
                        runtime,
                        remainingLaps,
                        offset,
                        tyre,
                        paceMode));
            }
        }

        return bestTime;
    }

    private RivalPitProjectionSnapshot CreateRivalProjection(
        RuntimeEntry player,
        RuntimeEntry rival,
        int remainingLaps)
    {
        double playerUndercut = Enum.GetValues<TyreCompound>()
            .Min(tyre => ForecastTotalTime(player, remainingLaps, 1, tyre));
        if (remainingLaps < 2)
        {
            return new RivalPitProjectionSnapshot(
                rival.Entry.DriverName ?? rival.Entry.TeamName,
                0,
                0);
        }

        double playerOvercut = Enum.GetValues<TyreCompound>()
            .Min(tyre => ForecastTotalTime(player, remainingLaps, 2, tyre));
        double rivalUndercut = Enum.GetValues<TyreCompound>()
            .Min(tyre => ForecastTotalTime(rival, remainingLaps, 1, tyre));
        double rivalOvercut = Enum.GetValues<TyreCompound>()
            .Min(tyre => ForecastTotalTime(rival, remainingLaps, 2, tyre));
        return new RivalPitProjectionSnapshot(
            rival.Entry.DriverName ?? rival.Entry.TeamName,
            rivalOvercut - playerUndercut,
            rivalUndercut - playerOvercut);
    }

    private static double CalculateExpectedLapTime(
        RaceEntry entry,
        TyreCompound tyre,
        int tyreAge,
        double fuel,
        PaceMode paceMode)
    {
        double pace =
            entry.DriverPace * 0.45 +
            entry.Power * 0.25 +
            entry.Aero * 0.20;
        double degradation = TyreDegradation(tyre, tyreAge);
        double fuelEfficiencyFactor = Math.Clamp(
            1.5 - entry.StrategyRating / 100d,
            0.5,
            1.5);
        double fuelPenalty = (100 - fuel) * 0.015 * fuelEfficiencyFactor;
        double paceAdjustment = paceMode switch
        {
            PaceMode.Push => -4,
            PaceMode.Conserve => 3,
            _ => 0
        };
        return Math.Max(
            58,
            118 - pace / 2.2 + degradation + fuelPenalty + paceAdjustment);
    }

    private static int CompoundPreference(TyreCompound tyre)
    {
        return tyre switch
        {
            TyreCompound.Hard => 0,
            TyreCompound.Medium => 1,
            TyreCompound.Soft => 2,
            _ => throw new ArgumentOutOfRangeException(nameof(tyre), tyre, null)
        };
    }

    private bool HasMechanicalFailure(RuntimeEntry runtime)
    {
        double chance = (100 - runtime.Entry.Reliability) * 0.0008;
        return runtime.PaceMode == PaceMode.Push
            ? _random.NextInt(0, 10000) < chance * 100 * 1.25
            : _random.NextInt(0, 10000) < chance * 100;
    }

    private static double TyreDegradation(TyreCompound tyre, int age)
    {
        double rate = tyre switch
        {
            TyreCompound.Soft => 0.34,
            TyreCompound.Hard => 0.10,
            _ => 0.20
        };
        return age * rate;
    }

    private static double FuelPerLap(PaceMode paceMode)
    {
        return paceMode switch
        {
            PaceMode.Push => 3.6,
            PaceMode.Conserve => 2.4,
            _ => 3.0
        };
    }

    private void ApplyOvertakes()
    {
        RuntimeEntry[] active = OrderedRuntimes();
        for (int index = 1; index < active.Length; index++)
        {
            RuntimeEntry challenger = active[index];
            RuntimeEntry ahead = active[index - 1];
            if (challenger.Retired || ahead.Retired)
            {
                continue;
            }

            int paceDifference = challenger.Entry.DriverPace - ahead.Entry.DriverPace;
            int chance = 18 + Math.Max(-8, Math.Min(12, paceDifference));
            if (_random.NextInt(0, 100) < chance)
            {
                (active[index - 1], active[index]) = (challenger, ahead);
                challenger.TotalTime -= 0.25;
                ahead.TotalTime += 0.25;
                _events.Add(new OvertakeEvent(
                    challenger.Entry.TeamName,
                    ahead.Entry.TeamName,
                    _currentLap));
            }
        }

        _ = active;
    }

    private RuntimeEntry[] OrderedRuntimes()
    {
        return _runtime
            .OrderBy(runtime => runtime.Retired)
            .ThenBy(runtime => runtime.Retired ? double.MaxValue : runtime.TotalTime)
            .ThenByDescending(runtime => runtime.Entry.DriverPace)
            .ToArray();
    }

    private void Finish()
    {
        Status = RaceStatus.Finished;
        _events.Add(new RaceFinishedEvent(GetResults()));
    }
}
