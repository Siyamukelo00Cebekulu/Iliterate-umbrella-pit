namespace PaddockMaster.Core;

public sealed class RaceSimulation
{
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
                        _events.Add(new PaceChangedEvent(runtime.Entry.TeamName, pace.PaceMode));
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
                        runtime.TotalTime += 20;
                        runtime.PitStops++;
                        _events.Add(new PitCompletedEvent(runtime.Entry.TeamName, runtime.Tyre));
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
                isPlayerCar ? runtime.LapTimes.TakeLast(20).ToArray() : null);
        }

        return snapshots;
    }

    private double CalculateLapTime(RuntimeEntry runtime)
    {
        RaceEntry entry = runtime.Entry;
        double pace = entry.DriverPace * 0.45 + entry.Power * 0.25 + entry.Aero * 0.20;
        double degradation = TyreDegradation(runtime.Tyre, runtime.TyreAge);
        double fuelEfficiencyFactor = Math.Clamp(
            1.5 - runtime.Entry.StrategyRating / 100d,
            0.5,
            1.5);
        double fuelPenalty = (100 - runtime.Fuel) * 0.015 * fuelEfficiencyFactor;
        double paceAdjustment = runtime.PaceMode switch
        {
            PaceMode.Push => -4,
            PaceMode.Conserve => 3,
            _ => 0
        };
        double randomVariation = _random.NextInt(-30, 31) / 10d;
        return Math.Max(58, 118 - pace / 2.2 + degradation + fuelPenalty + paceAdjustment + randomVariation);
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
