namespace PaddockMaster.Core;

public sealed partial class RaceSimulation
{
    public const int SectorsPerLap = 3;
    private const double PitLossSeconds = 20;
    internal const double MinimumLapTimeSeconds = 58;
    private const double OvertakeWindowSeconds = 1.0;
    private const double OvertakeTimeLossSeconds = 0.25;

    /// <summary>How close a car follows one it cannot pass.</summary>
    private const double FollowGapSeconds = 0.3;

    /// <summary>Percent chance of a pass a lap for each second a lap the car behind is quicker.</summary>
    private const double PassChancePerSecond = 35;
    internal const double BaseLapSeconds = 98;

    /// <summary>
    /// Lap seconds one point of combined driver and car pace is worth. At 0.15
    /// the whole field spans a few seconds a lap, so strategy, tyres and
    /// racecraft can beat a faster car; it was 1/2.2 (0.45), which spread the
    /// field over 20 seconds and let the fastest car win almost every race.
    /// </summary>
    public const double SecondsPerPacePoint = 0.11;
    private const double FuelWeightSecondsPerKg = 0.02;
    private const double BatteryNeutralDeploy = 5;
    private const double SwapMaxGapSeconds = 3.0;

    /// <summary>
    /// Race time each grid slot starts behind the one ahead: the distance to
    /// the line and the queue into the first corners. The back row of a full
    /// grid gives away about nine seconds, so qualifying counts but a quick
    /// car can still come through.
    /// </summary>
    public const double GridSlotSeconds = 0.5;

    /// <summary>
    /// Tyre wear on a push lap. A worn tyre is slower on every lap left in the
    /// stint, so a push early in one costs more than it gains; late, it pays.
    /// </summary>
    private const double PushWear = 1.8;

    /// <summary>
    /// Breakdown chance, in 1/10000 a lap, for each point a car's reliability
    /// and cooling are short of 100. Overheating also grows with the
    /// circuit's heat, so a hot race finds out a poorly cooled car.
    /// </summary>
    private const double BreakdownPerReliabilityPoint = 1.0;
    private const double OverheatPerCoolingPoint = 0.7;

    /// <summary>
    /// Breakdown chance, in 1/10000 a lap, that pushing and a rich mix each add
    /// at a reliability of 50. Heat, poor cooling and poor reliability raise it.
    /// </summary>
    private const double PushStrain = 25;
    private const double RichStrain = 45;

    /// <summary>How long an attack or defend call lasts.</summary>
    public const int BattleStanceLaps = 3;

    /// <summary>
    /// What a plan is charged for each lap it would run on an empty tank. Such a
    /// car stops dead, so this only has to be worse than any number of stops.
    /// </summary>
    private const double DryLapSeconds = 200;

    /// <summary>The fuel efficiency at which fuel weighs what it says, and the points either way that would double it or do away with it.</summary>
    private const int OrdinaryFuelEfficiency = 75;
    private const double FuelWeightPoints = 125;

    private sealed record ForecastPlan(
        int PitOffset,
        TyreCompound Tyre,
        double ProjectedFinishTimeSeconds,
        int Stops);

    private sealed class RuntimeEntry
    {
        public RuntimeEntry(RaceEntry entry, int index, CircuitProfile circuit, bool breakdowns, RaceRates? lengthRates)
        {
            RaceRates rates = lengthRates ?? RaceRates.Standard;
            Entry = entry;
            Index = index;
            Car = entry.ResolveCar();
            SetupTrim? trim = CarSetupRules.TrimOf(entry, circuit);
            SectorPace = circuit.Sectors
                .Select((sector, sectorIndex) => entry.DriverPace * 0.45 + CarPerformance.SectorScore(Car, sector) * 0.45 +
                    entry.Form + (trim?.SectorPace[sectorIndex] ?? 0))
                .ToArray();
            WetSetupSeconds = trim?.WetSeconds ?? 0;
            StraightScore = CarPerformance.StraightScore(Car) + (trim?.StraightSpeed ?? 0);
            TyreWearFactor = circuit.TyreStress * (1.25 - Car.TyreManagement / 200d) * entry.TyreWearScale * (trim?.WearScale ?? 1) * rates.TyreWear;
            FuelBurnFactor = circuit.FuelDemand * (1.2 - Car.FuelEfficiency / 250d) * (trim?.FuelScale ?? 1) * rates.Fuel;
            // At a race length's own rates a thrifty car needs less fuel on board for the same laps. Every stop fills
            // the tank, so the saving counts for more than the burn alone, or lasting longer would only make it heavier.
            FuelWeightFactor = lengthRates is null ? 1
                : (1 + (OrdinaryFuelEfficiency - Car.FuelEfficiency) / FuelWeightPoints) * (trim?.FuelScale ?? 1);
            double heat = Math.Max(0.5, 1 + (circuit.Heat - 1) * 2 * (1.5 - Car.Cooling / 100d));
            // Worn parts add their own risk on top of the car's reliability.
            FailureChance = rates.Breakdowns * (entry.WornPartRisk + (breakdowns
                ? (100 - Car.Reliability) * BreakdownPerReliabilityPoint +
                    (100 - Car.Cooling) * OverheatPerCoolingPoint * Math.Clamp(1 + (circuit.Heat - 1) * 4, 0.5, 2)
                : (100 - Car.Reliability) * 0.08 * heat));
            StrainFactor = heat * (1.5 - Car.Reliability / 100d) * rates.Breakdowns;
            HarvestPerSector = BatteryNeutralDeploy * (0.5 + Car.EnergyRecovery / 100d);
        }

        public RaceEntry Entry { get; }
        public CarLog Log { get; } = new();
        public CarAttributes Car { get; }

        /// <summary>The race plan an AI car picked on the grid. The player's plans are queued as orders instead.</summary>
        public CarStrategy? Plan { get; set; }

        /// <summary>Combined driver and car pace (0-90) through each sector of this circuit.</summary>
        public double[] SectorPace { get; }
        public double StraightScore { get; }
        public double TyreWearFactor { get; }

        /// <summary>Seconds a lap the setup costs (or saves) on a soaked track.</summary>
        public double WetSetupSeconds { get; }
        public double FuelBurnFactor { get; }

        /// <summary>What the fuel on board costs in lap time, against a car of ordinary fuel efficiency.</summary>
        public double FuelWeightFactor { get; }

        /// <summary>Breakdown chance a lap at normal pace, in 1/10000.</summary>
        public double FailureChance { get; }

        /// <summary>
        /// The car's own breakdown dice in a race with race control, so an
        /// order or a pass elsewhere never changes who breaks down.
        /// </summary>
        public SeededRandom? BreakdownRandom { get; init; }

        /// <summary>How hard flat-out running is on this car: 1 at a reliability of 50 in mild weather, less for a sturdier car.</summary>
        public double StrainFactor { get; }
        public double HarvestPerSector { get; }

        /// <summary>Tyre wear in "average laps"; pace, stance and the circuit scale it.</summary>
        public double TyreWear { get; set; }
        public double Battery { get; set; } = 100;
        public BatteryMode BatteryMode { get; set; } = BatteryMode.Balanced;
        public double LastDeploy { get; set; } = BatteryNeutralDeploy;
        public FuelMix FuelMix { get; set; } = FuelMix.Standard;
        public BattleStance Stance { get; set; } = BattleStance.None;
        public int StanceUntilTick { get; set; }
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
        public int WrongTyreLaps { get; set; }
        public int SlowSectorsThisLap { get; set; }
        public bool Retired { get; set; }
        public bool FailedThisLap { get; set; }
        public int SectorsCompleted { get; set; }
        public double CurrentLapTime { get; set; }
        public double LapStartTotalTime { get; set; }
        public double LapStartFuel { get; set; } = 100;
        public bool PitRequested { get; set; }
        public TyreCompound? PitRequestedTyre { get; set; }

        /// <summary>Race time at the end of each completed lap, stops included. Read by the pit wall only.</summary>
        public List<double> LapEndTimes { get; } = new();
        public int LastPitLap { get; set; }

        /// <summary>Sector times of the lap being driven, or of the last lap at the line.</summary>
        public List<double> LapSectors { get; set; } = new();
        public IReadOnlyList<double>? BestLapSectors { get; set; }

        /// <summary>The best lap when the current lap began: what its sectors are compared with.</summary>
        public IReadOnlyList<double>? ReferenceSectors { get; set; }
    }

    private readonly IReadOnlyList<RaceEntry> _entries;
    private readonly CircuitProfile _circuit;
    private readonly int _lapCount;
    private readonly int _seed;
    private readonly SeededRandom _random;
    private readonly RuntimeEntry[] _runtime;
    private readonly List<ScheduledRaceCommand> _commands = new();
    private readonly List<ScheduledRaceCommand> _commandHistory = new();
    private readonly List<RaceEvent> _events = new();
    private readonly HashSet<string> _holdingTeams = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _letThroughUntilTick = new(StringComparer.Ordinal);
    private int _currentTick;
    private int _strategyProjectionCacheTick = -1;
    private string? _strategyProjectionCacheTeam;
    private IReadOnlyList<RaceStrategyProjectionSnapshot> _strategyProjectionCache =
        Array.Empty<RaceStrategyProjectionSnapshot>();

    public RaceStatus Status { get; private set; } = RaceStatus.Ready;
    public IReadOnlyList<QualifyingResult> Qualifying { get; private set; } = Array.Empty<QualifyingResult>();
    public IReadOnlyList<RaceEvent> Events => _events;
    public IReadOnlyList<ScheduledRaceCommand> CommandHistory => _commandHistory.ToArray();

    /// <summary>Number of completed sector ticks. One lap is <see cref="SectorsPerLap"/> ticks.</summary>
    public int CurrentTick => _currentTick;

    public int TotalTicks => _lapCount * SectorsPerLap;

    public int LapCount => _lapCount;

    public CircuitProfile Circuit => _circuit;

    private int CompletedLaps => _currentTick / SectorsPerLap;

    public RaceSimulation(
        IReadOnlyList<RaceEntry> entries,
        int lapCount,
        int seed,
        CircuitProfile? circuit = null,
        RaceSettings? settings = null)
    {
        if (entries.Count != 20)
        {
            throw new ArgumentException("A race requires exactly 20 entries.", nameof(entries));
        }

        if (lapCount < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(lapCount));
        }

        _circuit = circuit ?? CircuitProfile.Neutral;
        if (_circuit.Sectors.Count != SectorsPerLap)
        {
            throw new ArgumentException(
                $"A circuit needs exactly {SectorsPerLap} sectors.",
                nameof(circuit));
        }

        _entries = entries;
        _lapCount = lapCount;
        _seed = seed;
        _random = new SeededRandom(seed);
        _runtime = entries.Select((entry, index) => new RuntimeEntry(entry, index, _circuit, (settings ?? RaceSettings.Classic).RaceControl, settings?.Rates)
        {
            Tyre = entry.StartingTyre,
            BreakdownRandom = settings?.RaceControl == true
                ? new SeededRandom(unchecked((seed * 31 + index) * 7919 + 12289))
                : null
        }).ToArray();
        InitialiseConditions(settings ?? RaceSettings.Classic, seed);
    }

    public IReadOnlyList<QualifyingResult> RunQualifying()
    {
        var results = _runtime.Select(runtime =>
        {
            RaceEntry entry = runtime.Entry;
            double variation = _random.NextInt(0, 21) / 10d;
            double score =
                entry.DriverPace * 0.38 +
                CarPerformance.LapScore(runtime.Car, _circuit) * 0.48 +
                runtime.Car.Reliability * 0.08 +
                entry.Form +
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

    /// <summary>
    /// Sets the starting order from a qualifying session instead of the quick
    /// qualifying score. Cars the grid does not name start behind, in entry order.
    /// </summary>
    public IReadOnlyList<QualifyingResult> SetGrid(IReadOnlyList<GridSlot> grid)
    {
        var unplaced = _runtime.ToList();
        var ordered = new List<RuntimeEntry>();
        foreach (GridSlot slot in grid.OrderBy(slot => slot.Position))
        {
            RuntimeEntry? match = unplaced.FirstOrDefault(runtime =>
                runtime.Entry.TeamName == slot.TeamName && runtime.Entry.DriverName == slot.DriverName);
            if (match is not null)
            {
                unplaced.Remove(match);
                ordered.Add(match);
            }
        }

        ordered.AddRange(unplaced);
        for (int index = 0; index < ordered.Count; index++)
        {
            ordered[index].StartingPosition = index + 1;
        }

        _gridLaps = grid
            .Where(slot => slot.DriverName is not null && slot.BestLap is not null)
            .GroupBy(slot => slot.DriverName!, StringComparer.Ordinal)
            .ToDictionary(slots => slots.Key, slots => slots.First().BestLap!.Value, StringComparer.Ordinal);
        Qualifying = ordered
            .Select((runtime, index) => new QualifyingResult(runtime.Entry.TeamName, ordered.Count - index))
            .ToArray();
        Status = RaceStatus.QualifyingComplete;
        return Qualifying;
    }

    public void QueueCommand(RaceCommand command)
    {
        QueueCommand(command, _currentTick + 1);
    }

    public void QueueCommand(RaceCommand command, int applyAtTick)
    {
        if (Status == RaceStatus.Finished)
        {
            throw new InvalidOperationException("Commands cannot be queued after the race.");
        }

        ArgumentNullException.ThrowIfNull(command);
        if (applyAtTick <= _currentTick || applyAtTick > TotalTicks)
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
        ApplyWetStart();
        PlanRivals();
        foreach (RuntimeEntry runtime in _runtime)
        {
            if (_settings.GridStart)
            {
                runtime.TotalTime = (runtime.StartingPosition - 1) * GridSlotSeconds;
                runtime.LapStartTotalTime = runtime.TotalTime;
            }

            runtime.Log.StartingTyre = runtime.Tyre;
        }
    }

    /// <summary>
    /// Advances the race by one sector. Commands scheduled for the next tick are
    /// applied first; pit requests are served when the car completes the lap.
    /// </summary>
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

        int lap = _currentTick / SectorsPerLap + 1;
        int sectorIndex = _currentTick % SectorsPerLap;
        ProcessCommands();
        UpdateConditions(lap, sectorIndex);
        bool lapComplete = sectorIndex == SectorsPerLap - 1;
        TrackFlag flag = _flag;
        LogOrders(lap, sectorIndex);
        LogSector(flag);
        HashSet<RuntimeEntry> threatened = CarsUnderThreat();
        var sectorTimes = new Dictionary<RuntimeEntry, double>();

        foreach (RuntimeEntry runtime in _runtime)
        {
            if (sectorIndex == 0)
            {
                runtime.FailedThisLap = false;
            }

            if (runtime.Retired)
            {
                continue;
            }

            if (runtime.Stance != BattleStance.None && _currentTick >= runtime.StanceUntilTick)
            {
                runtime.Stance = BattleStance.None;
            }

            if (sectorIndex == 0 && HasMechanicalFailure(runtime))
            {
                RetireOnTrack(runtime);
                LogRetirement(runtime, lap, "mechanical failure");
                _events.Add(new MechanicalFailureEvent(runtime.Entry.TeamName, lap));
                OnCarStopped(runtime, lap, sectorIndex, crash: false);
                continue;
            }

            if (runtime.Fuel <= 0)
            {
                RetireOnTrack(runtime);
                LogRetirement(runtime, lap, "out of fuel");
                _events.Add(new OutOfFuelEvent(runtime.Entry.TeamName, lap, runtime.Entry.DriverName));
                OnCarStopped(runtime, lap, sectorIndex, crash: false);
                continue;
            }

            if (HasCrash(runtime, flag))
            {
                RetireOnTrack(runtime);
                LogRetirement(runtime, lap, "crash");
                _events.Add(new IncidentEvent(
                    runtime.Entry.TeamName,
                    runtime.Entry.DriverName,
                    lap,
                    sectorIndex + 1,
                    CrashDescription(runtime)));
                OnCarStopped(runtime, lap, sectorIndex, crash: true);
                continue;
            }

            UseBattery(runtime, threatened.Contains(runtime));
            double sectorTime = CalculateSectorTime(runtime, sectorIndex);
            sectorTimes[runtime] = flag == TrackFlag.VirtualSafetyCar
                ? VirtualSafetyCarSector(sectorIndex)
                : sectorTime;
        }

        if (flag == TrackFlag.SafetyCar)
        {
            ApplySafetyCarTrain(sectorIndex, sectorTimes);
        }

        bool neutralised = flag is TrackFlag.SafetyCar or TrackFlag.VirtualSafetyCar;
        if (_settings.HoldTrackPosition && !neutralised)
        {
            HoldTrackPositions(sectorTimes);
        }

        foreach (RuntimeEntry runtime in _runtime)
        {
            if (!sectorTimes.TryGetValue(runtime, out double sectorTime))
            {
                continue;
            }

            runtime.TotalTime += sectorTime;
            runtime.CurrentLapTime += sectorTime;
            runtime.SectorsCompleted++;
            if (sectorIndex == 0)
            {
                runtime.LapSectors = new List<double>();
                runtime.ReferenceSectors = runtime.BestLapSectors;
            }

            runtime.LapSectors.Add(sectorTime);
            if (neutralised)
            {
                runtime.SlowSectorsThisLap++;
            }

            double burn = FuelPerLap(runtime, runtime.PaceMode, runtime.FuelMix) / SectorsPerLap;
            runtime.Fuel = Math.Max(0, runtime.Fuel - (neutralised ? burn * 0.5 : burn));
            runtime.TelemetrySamples.Add(CreateTelemetrySample(
                runtime,
                lap,
                sectorIndex,
                sectorTime,
                lapTime: null));
            runtime.Log.TopSectorKph = Math.Max(runtime.Log.TopSectorKph, runtime.TelemetrySamples[^1].SpeedKph);
            if (runtime.TelemetrySamples.Count > 60)
            {
                runtime.TelemetrySamples.RemoveRange(
                    0,
                    runtime.TelemetrySamples.Count - 60);
            }
        }

        // Passes happen on track, so resolve them before lap times are banked
        // and before pit stops drop cars back at the line.
        ApplyOvertakes(lap);
        if (lapComplete)
        {
            if (_runtime.Any(runtime => !runtime.Retired && runtime.SlowSectorsThisLap > 0))
            {
                _lastNeutralisedLap = lap;
            }

            foreach (RuntimeEntry runtime in _runtime.Where(runtime => !runtime.Retired))
            {
                CompleteLap(runtime);
            }

            LogLap();
            RunAiLevers();
        }

        _currentTick++;

        if (lapComplete)
        {
            IReadOnlyList<string> order = OrderedRuntimes()
                .Select(runtime => runtime.Entry.TeamName)
                .ToArray();
            _events.Add(new LapCompletedEvent(lap, order));

            if (lap >= _lapCount)
            {
                Finish();
            }
        }

        return Status != RaceStatus.Finished;
    }

    private static void RetireOnTrack(RuntimeEntry runtime)
    {
        runtime.Retired = true;
        runtime.FailedThisLap = true;
        runtime.PitRequested = false;
    }

    /// <summary>Advances the race to the end of the lap in progress.</summary>
    public bool StepLap()
    {
        do
        {
            Step();
        }
        while (Status != RaceStatus.Finished && _currentTick % SectorsPerLap != 0);

        return Status != RaceStatus.Finished;
    }

    private void CompleteLap(RuntimeEntry runtime)
    {
        double lapTime = runtime.CurrentLapTime;
        runtime.LapsCompleted++;
        runtime.LastLapTime = lapTime;
        if (runtime.BestLapTime is not double previousBest || lapTime < previousBest)
        {
            runtime.BestLapSectors = runtime.LapSectors.ToArray();
        }

        runtime.BestLapTime = runtime.BestLapTime is double bestLapTime
            ? Math.Min(bestLapTime, lapTime)
            : lapTime;
        runtime.LapTimes.Add(Math.Round(lapTime, 3));
        if (runtime.TelemetrySamples.Count > 0)
        {
            runtime.TelemetrySamples[^1] = runtime.TelemetrySamples[^1] with
            {
                LapTimeSeconds = Math.Round(lapTime, 3)
            };
        }

        runtime.TyreAge++;
        runtime.TyreWear += LapWear(runtime);
        runtime.SlowSectorsThisLap = 0;
        runtime.CurrentLapTime = 0;
        LogBeforeStop(runtime);
        RunAiStrategy(runtime);
        ComeInOnFumes(runtime);

        if (runtime.PitRequested)
        {
            if (runtime.PitRequestedTyre is TyreCompound tyre)
            {
                runtime.Tyre = tyre;
            }

            runtime.TyreAge = 0;
            runtime.TyreWear = 0;
            runtime.Fuel = 100;
            runtime.TotalTime += PitLoss() + runtime.Entry.PitStopDelta + PitMishaps(runtime);
            runtime.PitStops++;
            runtime.LastPitLap = runtime.LapsCompleted;
            runtime.PitRequested = false;
            runtime.PitRequestedTyre = null;
            _events.Add(new PitCompletedEvent(
                runtime.Entry.TeamName,
                runtime.Tyre,
                runtime.Entry.DriverName));
        }

        runtime.LapStartTotalTime = runtime.TotalTime;
        runtime.LapStartFuel = runtime.Fuel;
        runtime.LapEndTimes.Add(runtime.TotalTime);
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
            CompletedLaps,
            startingOrder.Select(runtime => runtime.Index).ToArray(),
            GetResults(),
            CreateCarSnapshots(playerTeamName),
            _currentTick,
            SectorsPerLap,
            CreateConditionsSnapshot());
    }

    public IReadOnlyList<RaceStrategyProjectionSnapshot> GetStrategyProjections(
        string playerTeamName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(playerTeamName);
        if (_strategyProjectionCacheTick == _currentTick &&
            string.Equals(
                _strategyProjectionCacheTeam,
                playerTeamName,
                StringComparison.Ordinal))
        {
            return _strategyProjectionCache;
        }

        int remainingLaps = Math.Max(0, _lapCount - CompletedLaps);
        if (remainingLaps == 0)
        {
            _strategyProjectionCacheTick = _currentTick;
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
            ForecastTable forecast = BuildForecast(playerCar, remainingLaps, playerCar.PaceMode);
            double noStopTime = forecast.NoStop;
            // Running on may empty the tank; its time without that charge is what the figures compare with.
            double burn = FuelPerLap(playerCar, playerCar.PaceMode, playerCar.FuelMix);
            int fuelled = (int)Math.Floor(playerCar.LapStartFuel / burn);
            double runOnTime = noStopTime - Math.Max(0, remainingLaps - fuelled) * DryLapSeconds;
            ForecastPlan[] pitPlans = Enumerable.Range(1, remainingLaps)
                .SelectMany(offset => forecast.AfterStop.Keys
                    .Select(tyre => new ForecastPlan(
                        offset,
                        tyre,
                        forecast.Stop(offset, tyre),
                        forecast.StopsFrom(offset, tyre))))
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
            // Pushing wears the tyres for every lap after it: on the stops the
            // engineer advises, call it only once it beats saving it for later.
            if (recommendedPace == PaceMode.Push && LapsBeforePushing(playerCar, remainingLaps, selectedPlan) > 0)
            {
                recommendedPace = PaceMode.Neutral;
            }


            ForecastPlan[] pitWindowPlans = recommendPit
                ? pitPlans.Where(plan =>
                    plan.ProjectedFinishTimeSeconds <=
                        bestPitPlan.ProjectedFinishTimeSeconds + 1 &&
                    plan.ProjectedFinishTimeSeconds < noStopTime - 1)
                    .ToArray()
                : Array.Empty<ForecastPlan>();
            int? pitWindowStart = pitWindowPlans.Length == 0
                ? null
                : CompletedLaps + pitWindowPlans.Min(plan => plan.PitOffset);
            int? pitWindowEnd = pitWindowPlans.Length == 0
                ? null
                : CompletedLaps + pitWindowPlans.Max(plan => plan.PitOffset);

            ForecastPlan immediatePlan = pitPlans
                .Where(plan => plan.PitOffset == 1)
                .OrderBy(plan => plan.ProjectedFinishTimeSeconds)
                .ThenBy(plan => CompoundPreference(plan.Tyre))
                .First();
            double timeDeltaPittingNow =
                immediatePlan.ProjectedFinishTimeSeconds - runOnTime;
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

            double stopGain = runOnTime - bestPitPlan.ProjectedFinishTimeSeconds;
            bool stopForFuel = recommendPit && fuelled < remainingLaps;
            string recommendation = stopForFuel
                ? FormattableString.Invariant(
                    $"Pit window L{pitWindowStart}-L{pitWindowEnd}; best lap L{CompletedLaps + bestPitPlan.PitOffset} for {bestPitPlan.Tyre}. The fuel will not last without a stop. Best modeled pace: {recommendedPace}.")
                : recommendPit
                ? FormattableString.Invariant(
                    $"Pit window L{pitWindowStart}-L{pitWindowEnd}; best lap L{CompletedLaps + bestPitPlan.PitOffset} for {bestPitPlan.Tyre}. Projected gain {stopGain:0.0}s. Best modeled pace: {recommendedPace}.")
                : FormattableString.Invariant(
                    $"Stay out: a stop {(stopGain > 0 ? "gains only" : "costs")} {Math.Abs(stopGain):0.0}s. Best modeled pace: {recommendedPace}.");

            return new RaceStrategyProjectionSnapshot(
                playerCar.Entry.DriverName ?? "Unknown driver",
                playerCar.PaceMode,
                recommendedPace,
                selectedPlan is null
                    ? null
                    : CompletedLaps + selectedPlan.PitOffset,
                pitWindowStart,
                pitWindowEnd,
                selectedPlan?.Tyre,
                selectedPlan?.Stops ?? 0,
                selectedPlan?.ProjectedFinishTimeSeconds ?? noStopTime,
                timeDeltaPittingNow,
                rejoinPosition,
                nearbyGaps.Length,
                rivalProjections,
                recommendation)
            {
                StopGainSeconds = stopGain,
                StopForFuel = stopForFuel,
                FuelLapsAtRecommendedPace = playerCar.Fuel / FuelPerLap(playerCar, recommendedPace, playerCar.FuelMix)
            };
        }).ToArray();
        _strategyProjectionCacheTick = _currentTick;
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
            .Where(command => command.ApplyAtTick == _currentTick + 1)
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
                        if (pit.Plan != StopPlan.Order)
                        {
                            ApplyPlannedStop(runtime, pit);
                            continue;
                        }

                        runtime.PitRequested = true;
                        runtime.PitRequestedTyre = pit.Tyre;
                    }
                    break;

                case SetBatteryModeCommand battery:
                    foreach (RuntimeEntry runtime in Targets(battery.TeamName, battery.DriverName))
                    {
                        runtime.BatteryMode = battery.Mode;
                    }
                    break;

                case ChangeFuelMixCommand fuel:
                    foreach (RuntimeEntry runtime in Targets(fuel.TeamName, fuel.DriverName))
                    {
                        runtime.FuelMix = fuel.Mix;
                    }
                    break;

                case SetBattleStanceCommand battle:
                    foreach (RuntimeEntry runtime in Targets(battle.TeamName, battle.DriverName))
                    {
                        runtime.Stance = battle.Stance;
                        runtime.StanceUntilTick = _currentTick + BattleStanceLaps * SectorsPerLap;
                    }
                    break;

                case TeamOrderCommand order:
                    ApplyTeamOrder(order);
                    break;

                case RetireCarCommand retire:
                    int retireLap = _currentTick / SectorsPerLap + 1;
                    foreach (RuntimeEntry runtime in Targets(retire.TeamName, retire.DriverName).ToArray())
                    {
                        RetireOnTrack(runtime);
                        LogRetirement(runtime, retireLap, "retired by the team");
                        _events.Add(new CarRetiredEvent(
                            runtime.Entry.TeamName,
                            runtime.Entry.DriverName,
                            retireLap));
                        OnCarStopped(runtime, retireLap, _currentTick % SectorsPerLap, crash: false);
                    }
                    break;
            }
        }
    }

    private IEnumerable<RuntimeEntry> Targets(string? teamName, string? driverName)
    {
        return _runtime.Where(runtime =>
            !runtime.Retired &&
            (teamName is null || runtime.Entry.TeamName == teamName) &&
            (driverName is null || runtime.Entry.DriverName == driverName));
    }

    private void ApplyTeamOrder(TeamOrderCommand order)
    {
        int lap = _currentTick / SectorsPerLap + 1;
        switch (order.Order)
        {
            case TeamOrderKind.Hold:
                _holdingTeams.Add(order.TeamName);
                _events.Add(new TeamOrderEvent(
                    order.TeamName, order.Order, true, "Hold position: no racing between team-mates.", lap));
                return;
            case TeamOrderKind.LetThrough:
                _holdingTeams.Remove(order.TeamName);
                _letThroughUntilTick[order.TeamName] = _currentTick + SectorsPerLap;
                _events.Add(new TeamOrderEvent(
                    order.TeamName, order.Order, true, "Do not fight faster cars this lap.", lap));
                return;
            case TeamOrderKind.Swap:
                _holdingTeams.Remove(order.TeamName);
                RuntimeEntry[] mates = OrderedRuntimes()
                    .Where(runtime => !runtime.Retired && runtime.Entry.TeamName == order.TeamName)
                    .ToArray();
                if (mates.Length < 2)
                {
                    _events.Add(new TeamOrderEvent(
                        order.TeamName, order.Order, false, "Both cars must be running to swap.", lap));
                    return;
                }

                RuntimeEntry leader = mates[0];
                RuntimeEntry follower = mates[1];
                double gap = follower.TotalTime - leader.TotalTime;
                if (gap > SwapMaxGapSeconds)
                {
                    _events.Add(new TeamOrderEvent(
                        order.TeamName,
                        order.Order,
                        false,
                        FormattableString.Invariant($"Cars are {gap:0.0}s apart; a swap needs {SwapMaxGapSeconds:0}s or less."),
                        lap));
                    return;
                }

                // The leader backs off: the follower takes its time and the
                // leader drops in just behind, losing a little.
                double leaderTime = leader.TotalTime;
                AdjustRaceTime(leader, follower.TotalTime + OvertakeTimeLossSeconds - leader.TotalTime);
                AdjustRaceTime(follower, leaderTime - follower.TotalTime);
                _events.Add(new TeamOrderEvent(
                    order.TeamName,
                    order.Order,
                    true,
                    $"{follower.Entry.DriverName ?? "Car 2"} let through by {leader.Entry.DriverName ?? "car 1"}.",
                    lap));
                _events.Add(new OvertakeEvent(
                    follower.Entry.TeamName,
                    leader.Entry.TeamName,
                    lap,
                    follower.Entry.DriverName,
                    leader.Entry.DriverName));
                return;
        }
    }

    /// <summary>Cars with another car within a second behind them.</summary>
    private HashSet<RuntimeEntry> CarsUnderThreat()
    {
        RuntimeEntry[] running = OrderedRuntimes().Where(runtime => !runtime.Retired).ToArray();
        var threatened = new HashSet<RuntimeEntry>();
        for (int index = 0; index + 1 < running.Length; index++)
        {
            if (running[index + 1].TotalTime - running[index].TotalTime <= OvertakeWindowSeconds)
            {
                threatened.Add(running[index]);
            }
        }

        return threatened;
    }

    /// <summary>Harvests and deploys battery energy for one sector.</summary>
    private static void UseBattery(RuntimeEntry runtime, bool threatened)
    {
        (double harvestFactor, double target) = runtime.BatteryMode switch
        {
            BatteryMode.Harvest => (1.8, 0d),
            BatteryMode.Attack => (0.8, 12d),
            BatteryMode.Defend => (1.2, threatened ? 10d : 2d),
            _ => (1.0, BatteryNeutralDeploy)
        };
        double available = runtime.Battery + runtime.HarvestPerSector * harvestFactor;
        double deploy = Math.Min(target, available);
        runtime.LastDeploy = deploy;
        runtime.Battery = Math.Clamp(available - deploy, 0, 100);
    }

    /// <summary>
    /// A pit crew can fumble a stop and a sporting director can let an unsafe
    /// release through. Only entries with staff risk roll, so grids without
    /// staff race exactly as before.
    /// </summary>
    private double PitMishaps(RuntimeEntry runtime)
    {
        RaceEntry entry = runtime.Entry;
        double lost = 0;
        if (entry.PitErrorPerMille > 0 && _incidentRandom.NextInt(0, 1000) < entry.PitErrorPerMille)
        {
            double slow = 2 + _incidentRandom.NextInt(0, 31) / 10d;
            lost += slow;
            _events.Add(new PitStopIssueEvent(
                entry.TeamName, entry.DriverName, runtime.LapsCompleted, $"Slow stop: {slow.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)}s lost on a wheel", slow));
        }

        if (entry.PenaltyPerMille > 0 && _incidentRandom.NextInt(0, 1000) < entry.PenaltyPerMille)
        {
            lost += 5;
            _events.Add(new PitStopIssueEvent(
                entry.TeamName, entry.DriverName, runtime.LapsCompleted, "5s time penalty: unsafe release", 5));
        }

        return lost;
    }

    private double LapWear(RuntimeEntry runtime)
    {
        double stance = runtime.Stance == BattleStance.Attack ? 1.15 : 1.0;
        // Laps behind a safety car barely load the tyres.
        double neutralised = 1 - 0.5 * runtime.SlowSectorsThisLap / SectorsPerLap;
        return PaceWear(runtime.PaceMode) * stance * runtime.TyreWearFactor * neutralised *
            RaceWeather.WearMultiplier(runtime.Tyre, _wetness);
    }

    internal static double PaceWear(PaceMode paceMode)
    {
        return paceMode switch
        {
            PaceMode.Push => PushWear,
            PaceMode.Conserve => 0.85,
            PaceMode.TyreSave => 0.6,
            PaceMode.FuelSave => 0.9,
            _ => 1.0
        };
    }

    /// <summary>Laps of average wear a compound lasts before it falls off the cliff.</summary>
    public static double TyreLife(TyreCompound tyre)
    {
        return tyre switch
        {
            TyreCompound.Soft => 14,
            TyreCompound.Hard => 32,
            TyreCompound.Intermediate => 18,
            TyreCompound.Wet => 24,
            _ => 22
        };
    }

    private IReadOnlyList<RaceCarSnapshot> CreateCarSnapshots(string? playerTeamName)
    {
        RuntimeEntry[] ordered = ShownOrder();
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
                runtime.SectorsCompleted == leader.SectorsCompleted &&
                !runtime.Retired
                    ? Math.Round(runtime.TotalTime - leader.TotalTime, 3)
                    : null;
            double? intervalToAhead = ahead is not null &&
                runtime.SectorsCompleted == ahead.SectorsCompleted &&
                !runtime.Retired &&
                !ahead.Retired
                    ? Math.Round(runtime.TotalTime - ahead.TotalTime, 3)
                    : null;
            double fuelBurn = FuelPerLap(runtime, runtime.PaceMode, runtime.FuelMix);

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
                isPlayerCar ? runtime.TelemetrySamples.ToArray() : null,
                isPlayerCar ? Math.Round(Math.Min(100, runtime.TyreWear / TyreLife(runtime.Tyre) * 100), 1) : null,
                isPlayerCar ? Math.Round(runtime.Battery, 1) : null,
                isPlayerCar ? runtime.BatteryMode : null,
                isPlayerCar ? runtime.FuelMix : null,
                isPlayerCar ? runtime.Stance : null,
                runtime.StartingPosition,
                runtime.Entry.DriverName is string name && _gridLaps.TryGetValue(name, out double gridLap)
                    ? gridLap
                    : null,
                runtime.Retired ? null : IntervalTrend(runtime, ahead ?? ordered.ElementAtOrDefault(1)),
                isPlayerCar ? runtime.LapSectors.ToArray() : null,
                isPlayerCar ? runtime.ReferenceSectors : null);
        }

        return snapshots;
    }

    private double CalculateSectorTime(RuntimeEntry runtime, int sectorIndex)
    {
        double fraction = SectorFraction(sectorIndex);
        double expectedSectorTime = CalculateExpectedSectorTime(
            runtime,
            sectorIndex,
            runtime.Tyre,
            runtime.TyreWear,
            runtime.Fuel,
            runtime.PaceMode,
            runtime.FuelMix);
        // Battery deployment above the neutral rate gains time, most on straights.
        CircuitSector sector = _circuit.Sectors[sectorIndex];
        expectedSectorTime -= (runtime.LastDeploy - BatteryNeutralDeploy) * 0.05 *
            (0.5 + sector.StraightWeight);
        if (runtime.Stance == BattleStance.Defend)
        {
            expectedSectorTime += 0.1;
        }
        // Three independent +/-0.8s sector draws: about 0.8s of lap-to-lap
        // spread, enough to mix a close field without swamping car pace.
        double randomVariation = _random.NextInt(-8, 9) / 10d;
        return Math.Max(
            MinimumLapTimeSeconds * fraction,
            expectedSectorTime + randomVariation);
    }

    private double SectorFraction(int sectorIndex)
    {
        return _circuit.Sectors[sectorIndex].Share /
            _circuit.Sectors.Sum(sector => sector.Share);
    }

    private RaceTelemetrySample CreateTelemetrySample(
        RuntimeEntry runtime,
        int lap,
        int sectorIndex,
        double sectorSeconds,
        double? lapTime)
    {
        int paceThrottle = runtime.PaceMode switch
        {
            PaceMode.Conserve => 72,
            PaceMode.Neutral => 84,
            PaceMode.Push => 96,
            PaceMode.TyreSave => 78,
            PaceMode.FuelSave => 74,
            _ => throw new ArgumentOutOfRangeException(nameof(runtime.PaceMode))
        };
        double paceTemperature = runtime.PaceMode switch
        {
            PaceMode.Conserve => 0,
            PaceMode.Neutral => 5,
            PaceMode.Push => 12,
            PaceMode.TyreSave or PaceMode.FuelSave => 2,
            _ => throw new ArgumentOutOfRangeException(nameof(runtime.PaceMode))
        };
        double compoundTemperature = runtime.Tyre switch
        {
            TyreCompound.Soft => 4,
            TyreCompound.Medium => 0,
            TyreCompound.Hard => -3,
            TyreCompound.Intermediate => -6,
            TyreCompound.Wet => -10,
            _ => throw new ArgumentOutOfRangeException(nameof(runtime.Tyre))
        };

        double speed = _circuit.SectorDistanceKm(sectorIndex) / sectorSeconds * 3600;
        int gear = Math.Clamp(
            (int)Math.Round(speed / 34, MidpointRounding.AwayFromZero),
            1,
            8);
        int brake = sectorIndex == 1
            ? runtime.PaceMode == PaceMode.Push ? 35 : 28
            : 4;
        int throttle = Math.Clamp(
            paceThrottle - (sectorIndex == 1 ? 18 : 0),
            0,
            100);
        double tyreTemperature = Math.Clamp(
            84 + compoundTemperature + runtime.TyreWear * 0.45,
            65,
            125);

        return new RaceTelemetrySample(
            lap,
            sectorIndex + 1,
            Math.Round(speed, 1),
            gear,
            Math.Round(5.5 + speed / (gear * 35), 1),
            throttle,
            brake,
            Math.Round(88 + paceTemperature, 1),
            Math.Round(118 + brake * 1.6 + sectorIndex * 3, 1),
            Math.Round(tyreTemperature, 1),
            lapTime is double value ? Math.Round(value, 3) : null);
    }

    private double ForecastTotalTime(
        RuntimeEntry runtime,
        int lapsToProject,
        int? pitOffset,
        TyreCompound? pitTyre,
        PaceMode? paceOverride = null,
        int neutralLaps = 0,
        double dryLapCost = 0)
    {
        double totalTime = runtime.LapStartTotalTime;
        double fuel = runtime.LapStartFuel;
        TyreCompound tyre = runtime.Tyre;
        double tyreWear = runtime.TyreWear;

        for (int offset = 1; offset <= lapsToProject; offset++)
        {
            PaceMode paceMode = offset <= neutralLaps ? PaceMode.Neutral : paceOverride ?? runtime.PaceMode;
            totalTime += CalculateExpectedLapTime(
                runtime,
                tyre,
                tyreWear,
                fuel,
                paceMode,
                runtime.FuelMix);
            double burn = FuelPerLap(runtime, paceMode, runtime.FuelMix);
            totalTime += fuel < burn ? dryLapCost : 0;
            fuel = Math.Max(0, fuel - burn);
            tyreWear += PaceWear(paceMode) * runtime.TyreWearFactor *
                RaceWeather.WearMultiplier(tyre, _wetness);

            // Pit stops are served as the car completes the lap.
            if (pitOffset == offset)
            {
                totalTime += PitLoss() + runtime.Entry.PitStopDelta;
                fuel = 100;
                tyreWear = 0;
                if (pitTyre is TyreCompound newTyre)
                {
                    tyre = newTyre;
                }
            }
        }

        return totalTime;
    }

    /// <summary>
    /// Forecast finishes for a car at one pace: running to the flag, or
    /// stopping on any lap for any tyre and then making the best of what is
    /// left, with up to two more stops. Each stint is worked out once.
    /// </summary>
    private sealed record ForecastTable(
        double NoStop,
        double[] ToStop,
        IReadOnlyDictionary<TyreCompound, (double Time, int Stops)[]> AfterStop)
    {
        public double Stop(int offset, TyreCompound tyre) =>
            ToStop[offset] + AfterStop[tyre][ToStop.Length - 1 - offset].Time;

        public int StopsFrom(int offset, TyreCompound tyre) =>
            1 + AfterStop[tyre][ToStop.Length - 1 - offset].Stops;

        public double Best => Enumerable.Range(1, ToStop.Length - 1)
            .SelectMany(offset => AfterStop.Keys.Select(tyre => Stop(offset, tyre)))
            .Append(NoStop)
            .Min();
    }

    private ForecastTable BuildForecast(RuntimeEntry runtime, int remainingLaps, PaceMode pace)
    {
        double stopLater = PitLossSeconds + runtime.Entry.PitStopDelta;
        double[] current = StintTimes(runtime, runtime.Tyre, runtime.TyreWear, runtime.LapStartFuel, remainingLaps, pace, DryLapSeconds);
        var after = PlanCompounds(runtime, remainingLaps).ToDictionary(
            tyre => tyre,
            tyre => StintTimes(runtime, tyre, 0, 100, remainingLaps, pace, DryLapSeconds).Select(time => (Time: time, Stops: 0)).ToArray());
        double[][] stints = after.Values.Select(times => times.Select(item => item.Time).ToArray()).ToArray();
        for (int more = 1; more < MaxPlannedStops; more++)
        {
            (double Time, int Stops)[] best = Enumerable.Range(0, remainingLaps + 1)
                .Select(laps => after.Values.Select(times => times[laps]).MinBy(item => item.Time))
                .ToArray();
            int index = 0;
            foreach (TyreCompound tyre in after.Keys.ToArray())
            {
                double[] stint = stints[index++];
                var times = ((double Time, int Stops)[])after[tyre].Clone();
                for (int laps = 2; laps <= remainingLaps; laps++)
                {
                    for (int first = 1; first < laps; first++)
                    {
                        double total = stint[first] + stopLater + best[laps - first].Time;
                        if (total < times[laps].Time)
                        {
                            times[laps] = (total, best[laps - first].Stops + 1);
                        }
                    }
                }

                after[tyre] = times;
            }
        }

        double[] toStop = current
            .Select((time, offset) => runtime.LapStartTotalTime + time + PitLoss() + runtime.Entry.PitStopDelta)
            .ToArray();
        return new ForecastTable(runtime.LapStartTotalTime + current[remainingLaps], toStop, after);
    }

    private double ForecastBestTimeForPace(RuntimeEntry runtime, int remainingLaps, PaceMode paceMode) =>
        BuildForecast(runtime, remainingLaps, paceMode).Best;

    /// <summary>How many laps to run at neutral before pushing to the flag for the quickest finish.</summary>
    private int LapsBeforePushing(RuntimeEntry runtime, int remainingLaps, ForecastPlan? stop) => Enumerable
        .Range(0, remainingLaps + 1)
        .MinBy(laps => ForecastTotalTime(runtime, remainingLaps, stop?.PitOffset, stop?.Tyre, PaceMode.Push, laps, DryLapSeconds));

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

    private double CalculateExpectedLapTime(
        RuntimeEntry runtime,
        TyreCompound tyre,
        double tyreWear,
        double fuel,
        PaceMode paceMode,
        FuelMix fuelMix,
        double? wetness = null)
    {
        double total = 0;
        for (int sectorIndex = 0; sectorIndex < SectorsPerLap; sectorIndex++)
        {
            total += CalculateExpectedSectorTime(
                runtime,
                sectorIndex,
                tyre,
                tyreWear,
                fuel,
                paceMode,
                fuelMix,
                wetness);
        }

        return Math.Max(MinimumLapTimeSeconds, total);
    }

    /// <summary>
    /// A sector's expected time: the circuit's demands set how much each car
    /// attribute matters, then tyre wear, fuel and pace mode add their share.
    /// The track is as wet as it is now unless <paramref name="wetness"/> says otherwise.
    /// </summary>
    private double CalculateExpectedSectorTime(
        RuntimeEntry runtime,
        int sectorIndex,
        TyreCompound tyre,
        double tyreWear,
        double fuel,
        PaceMode paceMode,
        FuelMix fuelMix,
        double? wetness = null)
    {
        double wet = wetness ?? _wetness;
        RaceEntry entry = runtime.Entry;
        double fraction = SectorFraction(sectorIndex);
        double degradation = TyreDegradation(tyre, tyreWear);
        // A heavier car is slower; a good strategist trims the fuel load.
        double fuelEfficiencyFactor = Math.Clamp(
            1.5 - entry.StrategyRating / 100d,
            0.5,
            1.5);
        double fuelPenalty = fuel * FuelWeightSecondsPerKg * fuelEfficiencyFactor * runtime.FuelWeightFactor;
        double paceAdjustment = paceMode switch
        {
            PaceMode.Push => -1.2,
            PaceMode.Conserve => 0.9,
            PaceMode.TyreSave => 0.65,
            PaceMode.FuelSave => 0.6,
            _ => 0
        } + fuelMix switch
        {
            FuelMix.Lean => 0.3,
            FuelMix.Rich => -0.27,
            _ => 0
        };
        // A wet track costs grip (most on the wrong tyre) and rewards driver skill.
        double weather = RaceWeather.GripPenalty(tyre, wet) -
            (entry.DriverPace - 70) * 0.04 * wet + runtime.WetSetupSeconds * wet;
        double lapEquivalent = BaseLapSeconds - runtime.SectorPace[sectorIndex] * SecondsPerPacePoint +
            CompoundPace(tyre) + degradation + fuelPenalty + paceAdjustment + weather;
        return Math.Max(MinimumLapTimeSeconds, lapEquivalent) * fraction;
    }

    private static int CompoundPreference(TyreCompound tyre)
    {
        return tyre switch
        {
            TyreCompound.Hard => 0,
            TyreCompound.Medium => 1,
            TyreCompound.Soft => 2,
            TyreCompound.Intermediate => 3,
            TyreCompound.Wet => 4,
            _ => throw new ArgumentOutOfRangeException(nameof(tyre), tyre, null)
        };
    }

    private bool HasMechanicalFailure(RuntimeEntry runtime)
    {
        double chance = runtime.FailureChance * (runtime.PaceMode switch
        {
            PaceMode.Push => 1.25,
            PaceMode.Conserve or PaceMode.TyreSave or PaceMode.FuelSave => 0.8,
            _ => 1.0
        }) * (runtime.FuelMix switch
        {
            FuelMix.Rich => 1.15,
            FuelMix.Lean => 0.9,
            _ => 1.0
        }) * (runtime.Stance == BattleStance.Attack ? 1.1 : 1.0);
        double strain = (runtime.PaceMode == PaceMode.Push ? PushStrain : 0) +
            (runtime.FuelMix == FuelMix.Rich ? RichStrain : 0);
        chance += strain * runtime.StrainFactor;
        return (runtime.BreakdownRandom ?? _random).NextInt(0, 10000) < chance;
    }

    /// <summary>
    /// Seconds a lap each fresh compound gains or loses against the medium:
    /// softs are quicker but wear fastest, hards are slower but last.
    /// </summary>
    public static double CompoundPace(TyreCompound tyre) => tyre switch
    {
        TyreCompound.Soft => -0.8,
        TyreCompound.Hard => 0.7,
        _ => 0
    };

    /// <summary>Seconds a lap lost to <paramref name="wear"/> laps of use, including the cliff.</summary>
    internal static double TyreDegradation(TyreCompound tyre, double wear)
    {
        double rate = tyre switch
        {
            TyreCompound.Soft => 0.34,
            TyreCompound.Hard => 0.10,
            TyreCompound.Intermediate => 0.22,
            TyreCompound.Wet => 0.18,
            _ => 0.20
        };
        // Past its life a tyre falls off a cliff and loses time fast.
        double overLife = Math.Max(0, wear - TyreLife(tyre));
        return wear * rate + overLife * overLife * 0.08;
    }

    /// <summary>Kilograms a lap at an average circuit, before the car and the mix.</summary>
    internal static double BaseFuelBurn(PaceMode paceMode) => paceMode switch
    {
        PaceMode.Push => 3.6,
        PaceMode.Conserve => 2.4,
        PaceMode.TyreSave => 2.9,
        PaceMode.FuelSave => 2.2,
        _ => 3.0
    };

    private static double FuelPerLap(RuntimeEntry runtime, PaceMode paceMode, FuelMix fuelMix)
    {
        double baseBurn = BaseFuelBurn(paceMode);
        double mix = fuelMix switch
        {
            FuelMix.Lean => 0.88,
            FuelMix.Rich => 1.12,
            _ => 1.0
        };
        return Math.Round(baseBurn * mix * runtime.FuelBurnFactor, 3);
    }

    /// <summary>
    /// A car that catches the one ahead runs in its wheel tracks until a pass
    /// comes off. Without this the sector dice alone carried cars past each
    /// other, and close cars traded places several times a lap.
    /// </summary>
    private void HoldTrackPositions(Dictionary<RuntimeEntry, double> sectorTimes)
    {
        double ahead = double.NegativeInfinity;
        foreach (RuntimeEntry runtime in OrderedRuntimes().Where(sectorTimes.ContainsKey))
        {
            double total = Math.Max(runtime.TotalTime + sectorTimes[runtime], ahead + FollowGapSeconds);
            sectorTimes[runtime] = total - runtime.TotalTime;
            ahead = total;
        }
    }

    /// <summary>
    /// Lets each car attack the car directly ahead when it is within
    /// <see cref="OvertakeWindowSeconds"/>. A successful pass always changes the
    /// running order: the challenger takes the defender's race time and the
    /// defender drops behind it, losing <see cref="OvertakeTimeLossSeconds"/>.
    /// An event is only recorded for a pass that actually happened.
    /// </summary>
    private void ApplyOvertakes(int lap)
    {
        if (_flag != TrackFlag.Green)
        {
            return;
        }

        RuntimeEntry[] running = OrderedRuntimes()
            .Where(runtime => !runtime.Retired)
            .ToArray();
        for (int index = 1; index < running.Length; index++)
        {
            RuntimeEntry challenger = running[index];
            RuntimeEntry defender = running[index - 1];
            double gap = challenger.TotalTime - defender.TotalTime;
            if (gap > OvertakeWindowSeconds)
            {
                continue;
            }

            bool teamMates = challenger.Entry.TeamName == defender.Entry.TeamName;
            if (teamMates && _holdingTeams.Contains(challenger.Entry.TeamName))
            {
                continue;
            }

            bool yielding = _letThroughUntilTick.TryGetValue(defender.Entry.TeamName, out int until) &&
                _currentTick < until && !teamMates;

            int chance = OvertakeChancePerLap(challenger, defender, yielding);
            // The per-lap chance is spread across the lap's sectors.
            if (_random.NextInt(0, 100 * SectorsPerLap) >= chance)
            {
                continue;
            }

            double challengerTime = defender.TotalTime;
            double defenderTime = challenger.TotalTime + (yielding ? 0.1 : OvertakeTimeLossSeconds);
            AdjustRaceTime(challenger, challengerTime - challenger.TotalTime);
            AdjustRaceTime(defender, defenderTime - defender.TotalTime);
            running[index - 1] = challenger;
            running[index] = defender;
            _events.Add(new OvertakeEvent(
                challenger.Entry.TeamName,
                defender.Entry.TeamName,
                lap,
                challenger.Entry.DriverName,
                defender.Entry.DriverName));
        }
    }

    /// <summary>
    /// Percent chance a lap that a car within range gets past. Driver skill and
    /// straight-line speed both help; the circuit decides how easy passing is
    /// at all. Battle calls and battery use tip the odds either way.
    /// </summary>
    private int OvertakeChancePerLap(RuntimeEntry challenger, RuntimeEntry defender, bool yielding)
    {
        double paceDifference = challenger.Entry.DriverPace - defender.Entry.DriverPace +
            (challenger.StraightScore - defender.StraightScore) / 2;
        double battle =
            (challenger.Stance == BattleStance.Attack ? 10 : 0) -
            (defender.Stance == BattleStance.Defend ? 10 : 0) +
            (challenger.LastDeploy > BatteryNeutralDeploy + 2 ? 5 : 0) -
            (defender.LastDeploy > BatteryNeutralDeploy + 2 ? 5 : 0) +
            (yielding ? 25 : 0);
        double chance = 18 + Math.Clamp(paceDifference, -8, 12);
        if (_settings.HoldTrackPosition)
        {
            // Nobody drives past on lap time alone here, so what a car has in
            // hand (tyres, fuel, pace) has to show in the pass itself.
            double quicker = ExpectedLap(defender) - ExpectedLap(challenger);
            chance = 9 + Math.Clamp(paceDifference, -8, 12) / 3 + quicker * PassChancePerSecond;
        }

        return (int)Math.Round(
            Math.Max(1, chance * _circuit.OvertakingEase + battle),
            MidpointRounding.AwayFromZero);
    }

    private double ExpectedLap(RuntimeEntry runtime) => CalculateExpectedLapTime(
        runtime, runtime.Tyre, runtime.TyreWear, runtime.Fuel, runtime.PaceMode, runtime.FuelMix);

    private static void AdjustRaceTime(RuntimeEntry runtime, double delta)
    {
        runtime.TotalTime += delta;
        runtime.CurrentLapTime += delta;
    }

    /// <summary>The order to show: the grid until the first sector is run, as a race without a grid start has every car level.</summary>
    private RuntimeEntry[] ShownOrder() => _currentTick == 0
        ? OrderedRuntimes().OrderBy(runtime => runtime.StartingPosition).ToArray()
        : OrderedRuntimes();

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
