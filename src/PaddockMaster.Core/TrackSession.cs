namespace PaddockMaster.Core;

public enum SessionKind
{
    Practice,
    Qualifying
}

public enum SessionPart
{
    Practice,
    Q1,
    Q2,
    Q3,
    Finished
}

public enum SessionCarState
{
    Garage,
    OutLap,
    Flying,
    InLap,
    KnockedOut
}

/// <summary>An instruction to one of the player's cars during practice or qualifying.</summary>
public abstract record SessionCommand(string DriverName);

/// <summary>Send a car out: an out lap, <c>Laps</c> timed laps, then back to the garage.</summary>
public sealed record SessionRunCommand(string DriverName, TyreCompound? Tyre = null, int Laps = 1) : SessionCommand(DriverName);

/// <summary>Bring a car in: the lap in progress is not timed.</summary>
public sealed record SessionAbortCommand(string DriverName) : SessionCommand(DriverName);

/// <summary>Let the team run this car's plan for the rest of the session.</summary>
public sealed record SessionAutoCommand(string DriverName) : SessionCommand(DriverName);

/// <summary>How hard the driver goes: push, neutral or conserve. It stays until changed.</summary>
public sealed record SessionPaceCommand(string DriverName, PaceMode Pace) : SessionCommand(DriverName);

/// <summary>Practice only: change the setup of the part the driver complains about.</summary>
public sealed record SessionSetupCommand(string DriverName) : SessionCommand(DriverName);

public sealed record ScheduledSessionCommand(int Tick, SessionCommand Command);

public abstract record SessionEvent(int Tick);

public sealed record SessionPartStartedEvent(int Tick, SessionPart Part) : SessionEvent(Tick);

public sealed record SessionLapEvent(
    int Tick,
    string TeamName,
    string DriverName,
    double LapTime,
    TyreCompound Tyre,
    bool PersonalBest,
    bool SessionBest) : SessionEvent(Tick);

public sealed record SessionKnockedOutEvent(int Tick, string TeamName, string DriverName, SessionPart Part, int Position) : SessionEvent(Tick);

/// <summary>A note for the timing screen: a mistake, a reading, a refused command.</summary>
public sealed record SessionMessageEvent(int Tick, string? TeamName, string? DriverName, string Text) : SessionEvent(Tick);

public sealed record SessionCarSnapshot(
    int Position,
    string TeamName,
    string DriverName,
    int? CarNumber,
    double? BestLap,
    double? Gap,
    TyreCompound? Tyre,
    bool FreshTyre,
    SessionCarState State,
    int Sector,
    IReadOnlyList<double> CurrentSectors,
    double? SectorDelta,
    double? LastLap,
    int Laps,
    SessionPart KnockedOutIn,
    TyreCompound? BestTyre,
    IReadOnlyList<SectorMark> SectorMarks);

public sealed record PlayerSessionCarSnapshot(
    int CarNumber,
    string DriverName,
    int Setup,
    IReadOnlyList<(TyreCompound Compound, int Fresh, int Used)> Tyres,
    bool Auto,
    double? TargetToProgress,
    PaceMode Pace,
    double? TyreLaps,
    int? TyreLeftPercent,
    double? FuelKg,
    int RunLaps,
    int RunLapsDone,
    double? ExpectedLap,
    IReadOnlyList<double> SectorDeltas,
    double? PredictedLap,
    int? PredictedPosition,
    IReadOnlyList<SetupAreaSnapshot> SetupAreas,
    SetupArea? Feedback,
    SetupArea? SetupWork,
    int SetupSecondsLeft,
    PracticeProgramme Programme);

public sealed record TrackSessionSnapshot(
    SessionKind Kind,
    SessionPart Part,
    int SecondsLeft,
    int TicksLeft,
    bool Finished,
    double Wetness,
    double Rain,
    double Evolution,
    int Cut,
    double? CutTime,
    IReadOnlyList<SessionCarSnapshot> Cars,
    IReadOnlyList<PlayerSessionCarSnapshot> PlayerCars,
    IReadOnlyList<TyreReading> Readings,
    int Tick,
    double TrackTemperature)
{
    /// <summary>
    /// Whether the lap a player's car is on beats its best and leaves it inside
    /// the cut; null while there is no lap to judge.
    /// </summary>
    public bool? LapWorthFinishing(int carNumber)
    {
        PlayerSessionCarSnapshot? own = PlayerCars.FirstOrDefault(car => car.CarNumber == carNumber);
        if (own?.PredictedLap is not double lap || own.PredictedPosition is not int place)
        {
            return null;
        }

        double? best = Cars.FirstOrDefault(car => car.CarNumber == carNumber)?.BestLap;
        return (best is null || lap < best) && (Cut <= 0 || place <= Cut);
    }
}

/// <summary>
/// Practice or qualifying, run in sector ticks like the race and just as
/// deterministic: the same entries, seed and commands always give the same
/// times. Practice is one session in which laps build the player's setup and
/// teach the team about each tyre. Qualifying is three knockout parts; the
/// slowest five go out after Q1 and Q2.
/// </summary>
public sealed class TrackSession
{
    /// <summary>Ticks in each part. One tick is a sector, ten seconds at 1x.</summary>
    public static IReadOnlyDictionary<SessionPart, int> PartTicks { get; } = new Dictionary<SessionPart, int>
    {
        [SessionPart.Practice] = 30,
        [SessionPart.Q1] = 15,
        [SessionPart.Q2] = 12,
        [SessionPart.Q3] = 9
    };

    /// <summary>The length shown on the session clock, in seconds.</summary>
    public static IReadOnlyDictionary<SessionPart, int> PartSeconds { get; } = new Dictionary<SessionPart, int>
    {
        [SessionPart.Practice] = 60 * 60,
        [SessionPart.Q1] = 18 * 60,
        [SessionPart.Q2] = 15 * 60,
        [SessionPart.Q3] = 12 * 60
    };

    public const int MaximumRunLaps = 8;
    public const int MaximumQualifyingLaps = 2;
    private const int KnockedOutPerPart = 5;
    // The clock steps the session on one thread while the screen reads and
    // orders on another.
    private readonly object _sync = new();
    private readonly List<Car> _cars;
    private readonly CircuitProfile _circuit;
    private readonly SeededRandom _random;
    private readonly RaceWeather _weather;
    private readonly string _playerTeam;
    private readonly Dictionary<int, List<SessionCommand>> _queue = new();
    private readonly List<ScheduledSessionCommand> _history = new();
    private readonly List<SessionEvent> _events = new();
    private readonly Dictionary<TyreCompound, (double Best, int Laps)> _learning = new();

    /// <summary>The most timed laps one run can have.</summary>
    public static int MaxRunLaps(SessionKind kind) => kind == SessionKind.Practice ? MaximumRunLaps : MaximumQualifyingLaps;
    private readonly List<TyreReading> _readings;
    private readonly IReadOnlyDictionary<string, int> _setupGain;
    private int _eventCursor;
    private double _wetness;
    private double _rain;
    private readonly double[] _setupWeights;

    /// <summary>Tyre wear a lap in the race this session prepares for: what a tyre's life is read against.</summary>
    private readonly double _raceWear;
    private readonly double?[] _bestSectors = new double?[RaceSimulation.SectorsPerLap];

    public TrackSession(
        SessionKind kind,
        IReadOnlyList<RaceEntry> entries,
        CircuitProfile circuit,
        int seed,
        string playerTeam,
        WeekendState weekend,
        IReadOnlyDictionary<string, int>? setupGain = null,
        bool autoPlayer = false,
        double raceWear = 1)
    {
        Kind = kind;
        _raceWear = raceWear;
        _circuit = circuit;
        _random = new SeededRandom(seed);
        _playerTeam = playerTeam;
        _setupGain = setupGain ?? new Dictionary<string, int>();
        _readings = (weekend.Readings ?? Array.Empty<TyreReading>()).ToList();
        _weather = WeatherFor(kind, circuit, seed);
        _rain = _weather.RainAt(0);
        _wetness = Math.Min(1, _rain * 1.1);
        _setupWeights = SetupRules.Weights(circuit);
        int playerCar = 0;
        _cars = entries.Select((entry, index) =>
        {
            bool player = entry.TeamName == playerTeam;
            CarWeekend? own = player ? weekend.Cars.FirstOrDefault(car => car.DriverName == entry.DriverName) : null;
            var car = new Car(entry, circuit, index)
            {
                CarNumber = player ? ++playerCar : null,
                Tyres = (own?.Tyres ?? WeekendRules.NewTyres()).ToList(),
                Auto = !player || autoPlayer
            };
            if (own?.Areas is { } found && found.Count == car.Areas.Length)
            {
                found.ToArray().CopyTo(car.Areas, 0);
            }
            else
            {
                SetupRules.Learn(car.Areas, _setupWeights, (own?.Setup ?? 0) * car.Areas.Length);
            }

            return car;
        }).ToList();
        Part = kind == SessionKind.Practice ? SessionPart.Practice : SessionPart.Q1;
        StartPart();
        PlanNextTick();
    }

    /// <summary>The session's rain, from its own stream so it never shifts the session's dice.</summary>
    internal static RaceWeather WeatherFor(SessionKind kind, CircuitProfile circuit, int seed) =>
        RaceWeather.Generate(circuit, TotalTicks(kind) / RaceSimulation.SectorsPerLap + 1, unchecked(seed * 13 + 5));

    /// <summary>Ticks the session can last, flags and last laps included.</summary>
    internal static int TotalTicks(SessionKind kind) => kind == SessionKind.Practice
        ? PartTicks[SessionPart.Practice] + 6
        : PartTicks[SessionPart.Q1] + PartTicks[SessionPart.Q2] + PartTicks[SessionPart.Q3] + 18;

    public SessionKind Kind { get; }

    public SessionPart Part { get; private set; }

    /// <summary>Ticks run so far in the whole session.</summary>
    public int Tick { get; private set; }

    /// <summary>Ticks run so far in the current part.</summary>
    public int PartTick { get; private set; }

    public bool IsFinished => Part == SessionPart.Finished;

    public IReadOnlyList<SessionEvent> Events => _events;

    public IReadOnlyList<ScheduledSessionCommand> CommandHistory => _history;

    private int PartLength => PartTicks.TryGetValue(Part, out int ticks) ? ticks : 0;

    private bool ClockRunning => PartTick < PartLength;

    private IEnumerable<Car> Running => _cars.Where(car => car.State != SessionCarState.KnockedOut);

    /// <summary>Events since the last call, for the screen's messages.</summary>
    public IReadOnlyList<SessionEvent> DrainEvents()
    {
        lock (_sync)
        {
            SessionEvent[] fresh = _events.Skip(_eventCursor).ToArray();
            _eventCursor = _events.Count;
            return fresh;
        }
    }

    /// <summary>
    /// Checks a command now and queues it for the next tick, where it is
    /// checked again. Returns why it was refused, or null.
    /// </summary>
    public string? Submit(SessionCommand command)
    {
        lock (_sync)
        {
            string? error = Validate(command);
            if (error is not null)
            {
                return error;
            }

            Queue(command, Tick + 1);
            return null;
        }
    }

    /// <summary>Replays a recorded command at its tick (used to rebuild a live session).</summary>
    public void Queue(SessionCommand command, int tick)
    {
        lock (_sync)
        {
            if (!_queue.TryGetValue(tick, out List<SessionCommand>? list))
            {
                list = new List<SessionCommand>();
                _queue[tick] = list;
            }

            list.Add(command);
            _history.Add(new ScheduledSessionCommand(tick, command));
        }
    }

    public void RunToEnd()
    {
        while (!IsFinished)
        {
            Step();
        }
    }

    /// <summary>One sector of session time for every car.</summary>
    public void Step()
    {
        lock (_sync)
        {
            Advance();
        }
    }

    private void Advance()
    {
        if (IsFinished)
        {
            return;
        }

        Tick++;
        if (_queue.Remove(Tick, out List<SessionCommand>? commands))
        {
            foreach (SessionCommand command in commands)
            {
                Apply(command);
            }
        }

        _rain = _weather.RainAt(Tick);
        _wetness = RaceWeather.NextWetness(_wetness, _rain, _circuit.Heat);
        foreach (Car car in Running.Where(car => car.Auto && car.State == SessionCarState.Garage))
        {
            PlanRun(car, _wetness);
        }

        foreach (Car car in Running)
        {
            Advance(car);
        }

        PartTick++;
        if (!ClockRunning && Running.All(car => car.State is SessionCarState.Garage))
        {
            EndPart();
        }

        PlanNextTick();
    }

    /// <summary>
    /// Sends out the team-run cars that leave in the next tick, so the screen
    /// shows them on their out lap while that tick runs. They would leave then
    /// anyway: the plan uses the next tick's track.
    /// </summary>
    private void PlanNextTick()
    {
        if (IsFinished)
        {
            return;
        }

        double wetness = RaceWeather.NextWetness(_wetness, _weather.RainAt(Tick + 1), _circuit.Heat);
        foreach (Car car in Running.Where(car => car.Auto && car.State == SessionCarState.Garage))
        {
            PlanRun(car, wetness);
        }
    }

    /// <summary>Orders waiting for the next tick, for the car's driver.</summary>
    private IEnumerable<SessionCommand> Waiting(Car car) =>
        _queue.TryGetValue(Tick + 1, out List<SessionCommand>? commands)
            ? commands.Where(command => command.DriverName == car.Entry.DriverName)
            : Enumerable.Empty<SessionCommand>();

    /// <summary>The run ordered for the next tick that nothing has called off, or null.</summary>
    private SessionRunCommand? WaitingRun(Car car) => Waiting(car)
        .LastOrDefault(command => command is SessionRunCommand or SessionAbortCommand) as SessionRunCommand;

    // ---- Commands --------------------------------------------------------

    private string? Validate(SessionCommand command)
    {
        if (IsFinished)
        {
            return "The session is over.";
        }

        Car? car = _cars.FirstOrDefault(item => item.CarNumber is not null && item.Entry.DriverName == command.DriverName);
        if (car is null)
        {
            return $"{command.DriverName} is not one of your drivers.";
        }

        if (car.State == SessionCarState.KnockedOut)
        {
            return $"{car.Entry.DriverName} is out of qualifying.";
        }

        switch (command)
        {
            case SessionRunCommand run:
                if (car.State != SessionCarState.Garage)
                {
                    return $"{car.Entry.DriverName} is already on track.";
                }

                int maxLaps = MaxRunLaps(Kind);
                if (run.Laps < 1 || run.Laps > maxLaps)
                {
                    return $"A run is 1 to {maxLaps} laps.";
                }

                if (WaitingRun(car) is not null)
                {
                    return $"{car.Entry.DriverName} is already on the way out.";
                }

                if (car.SetupTicksLeft > 0 || Waiting(car).Any(item => item is SessionSetupCommand))
                {
                    return $"{car.Entry.DriverName} is waiting for the setup change.";
                }

                if (!ClockRunning)
                {
                    return "The chequered flag is out.";
                }

                TyreCompound tyre = run.Tyre ?? DefaultTyre();
                return car.Tyres.Any(set => set.Compound == tyre)
                    ? null
                    : $"No {tyre.ToString().ToLowerInvariant()} sets left for {car.Entry.DriverName}.";
            case SessionAbortCommand:
                return car.State is SessionCarState.OutLap or SessionCarState.Flying || WaitingRun(car) is not null
                    ? null
                    : $"{car.Entry.DriverName} is not on a timed run.";
            case SessionPaceCommand pace:
                return pace.Pace is PaceMode.Push or PaceMode.Neutral or PaceMode.Conserve
                    ? null
                    : "Pace is push, neutral or conserve.";
            case SessionSetupCommand:
                return ValidateSetup(car);
            default:
                return null;
        }
    }

    private string? ValidateSetup(Car car)
    {
        if (Kind != SessionKind.Practice)
        {
            return "The setup is fixed for qualifying.";
        }

        if (car.State != SessionCarState.Garage || WaitingRun(car) is not null)
        {
            return $"{car.Entry.DriverName} must be in the garage for a setup change.";
        }

        if (car.SetupTicksLeft > 0 || Waiting(car).Any(item => item is SessionSetupCommand))
        {
            return "The setup change is already under way.";
        }

        if (car.LapsSinceChange == 0)
        {
            return $"{car.Entry.DriverName} needs a timed lap first, to say what to change.";
        }

        if (FeedbackFor(car) is null)
        {
            return $"{car.Entry.DriverName} is happy with the setup.";
        }

        return PartLength - PartTick < SetupRules.ChangeTicks
            ? "There is no time left for a setup change."
            : null;
    }

    /// <summary>The part the driver complains about: the least known one, once they have driven the setup.</summary>
    private SetupArea? FeedbackFor(Car car)
    {
        if (Kind != SessionKind.Practice || car.LapsSinceChange == 0)
        {
            return null;
        }

        int weakest = Array.IndexOf(car.Areas, car.Areas.Min());
        return SetupRules.Knowledge(car.Areas[weakest]) == SetupKnowledge.Known ? null : SetupRules.Areas[weakest];
    }

    private void Apply(SessionCommand command)
    {
        string? error = Validate(command);
        Car? car = _cars.FirstOrDefault(item => item.CarNumber is not null && item.Entry.DriverName == command.DriverName);
        if (error is not null || car is null)
        {
            Message(car, error ?? "Command refused.");
            return;
        }

        switch (command)
        {
            case SessionRunCommand run:
                SendOut(car, run.Tyre ?? DefaultTyre(), run.Laps);
                break;
            case SessionAbortCommand:
                car.State = SessionCarState.InLap;
                car.TicksLeft = 1;
                car.CurrentSectors.Clear();
                Message(car, "Abort the lap, box this lap.");
                break;
            case SessionAutoCommand:
                car.Auto = true;
                break;
            case SessionPaceCommand pace:
                car.Pace = pace.Pace;
                break;
            case SessionSetupCommand:
                car.SetupWork = FeedbackFor(car);
                car.SetupTicksLeft = SetupRules.ChangeTicks;
                break;
        }
    }

    private TyreCompound DefaultTyre() => _wetness >= RaceWeather.DampThreshold
        ? RaceWeather.IdealTyre(_wetness)
        : Kind == SessionKind.Qualifying ? TyreCompound.Soft : TyreCompound.Medium;

    private void SendOut(Car car, TyreCompound compound, int laps)
    {
        // A fresh set when there is one, otherwise the least used.
        int index = car.Tyres
            .Select((set, position) => (set, position))
            .Where(item => item.set.Compound == compound)
            .OrderBy(item => item.set.Laps)
            .Select(item => item.position)
            .First();
        car.TyreIndex = index;
        car.State = SessionCarState.OutLap;
        car.TicksLeft = 1;
        car.RunLapsLeft = laps;
        car.RunLaps = laps;
        car.CurrentSectors.Clear();
    }

    // ---- Team plans --------------------------------------------------------

    /// <summary>What the team does with a car in the garage: AI cars, and the player's on autopilot.</summary>
    private void PlanRun(Car car, double wetness)
    {
        int left = PartLength - PartTick;
        if (left < 3 || car.SetupTicksLeft > 0)
        {
            return;
        }

        TyreCompound wet = RaceWeather.IdealTyre(wetness);
        bool damp = wetness >= RaceWeather.DampThreshold;
        if (Kind == SessionKind.Practice)
        {
            // A long run on mediums, a quali simulation on softs, then hards.
            (TyreCompound Tyre, int Laps)[] plan =
            {
                (damp ? wet : TyreCompound.Medium, 4),
                (damp ? wet : TyreCompound.Soft, 1),
                (damp ? wet : TyreCompound.Hard, 3)
            };
            if (car.Runs >= plan.Length || PartTick < car.PlanDelay)
            {
                return;
            }

            (TyreCompound tyre, int laps) = plan[car.Runs];
            laps = Math.Min(laps, Math.Max(1, (left - 2) / RaceSimulation.SectorsPerLap));
            if (car.Tyres.Any(set => set.Compound == tyre))
            {
                SendOut(car, tyre, laps);
            }

            return;
        }

        // Qualifying: a banker lap early, then a final run timed for the end.
        int finalStart = PartLength - 5 - car.PlanDelay % 2;
        bool firstRun = car.Runs == 0 && PartTick >= car.PlanDelay % 4;
        bool finalRun = car.Runs < 2 && PartTick >= finalStart && !SafeEnough(car);
        if (!firstRun && !finalRun)
        {
            return;
        }

        TyreCompound choice = damp ? wet : TyreCompound.Soft;
        if (!car.Tyres.Any(set => set.Compound == choice))
        {
            choice = car.Tyres.Select(set => set.Compound).First();
        }

        SendOut(car, choice, 1);
    }

    /// <summary>Comfortably through to the next part, so the last run can be saved.</summary>
    private bool SafeEnough(Car car)
    {
        if (Part == SessionPart.Q3 || car.PartBest is null)
        {
            return false;
        }

        int position = Ranked().FindIndex(item => item == car) + 1;
        return position <= Cut() - 4;
    }

    // ---- Driving ---------------------------------------------------------

    private void Advance(Car car)
    {
        switch (car.State)
        {
            case SessionCarState.Garage when car.SetupTicksLeft > 0:
                if (--car.SetupTicksLeft == 0)
                {
                    FinishSetupChange(car);
                }

                break;
            case SessionCarState.OutLap:
                car.TicksLeft--;
                Wear(car, 0.25);
                if (car.TicksLeft <= 0)
                {
                    // A timed lap only starts if the clock is still running.
                    if (PartTick + 1 < PartLength)
                    {
                        car.State = SessionCarState.Flying;
                        car.Sector = 0;
                    }
                    else
                    {
                        car.State = SessionCarState.InLap;
                        car.TicksLeft = 1;
                    }
                }

                break;
            case SessionCarState.Flying:
                DriveSector(car);
                break;
            case SessionCarState.InLap:
                car.TicksLeft--;
                if (car.TicksLeft <= 0)
                {
                    Wear(car, 0.25);
                    car.State = SessionCarState.Garage;
                    car.Runs++;
                    car.TyreIndex = null;
                }

                break;
        }
    }

    private void FinishSetupChange(Car car)
    {
        if (car.SetupWork is SetupArea area)
        {
            car.Areas[(int)area] = Math.Min(100, car.Areas[(int)area] + SetupRules.ChangeGain);
        }

        car.SetupWork = null;
        car.LapsSinceChange = 0;
        Message(car, $"Setup change done: {car.Setup}% found.");
    }

    private void DriveSector(Car car)
    {
        if (car.Sector == 0)
        {
            Array.Clear(car.Marks);
        }

        double time = SectorTime(car, car.Sector);
        if (Kind == SessionKind.Qualifying || car.RunLapsLeft == 1 || car.Pace == PaceMode.Push)
        {
            // Pushing hard: now and then a lock-up or a trip wide.
            int chance = Math.Max(5, 40 - (car.Entry.DriverPace - 60));
            chance = car.Pace switch
            {
                PaceMode.Push => chance * 2,
                PaceMode.Conserve => chance / 2,
                _ => chance
            };
            if (_random.NextInt(0, 1000) < chance)
            {
                double lost = 0.6 + _random.NextInt(0, 15) / 10d;
                time += lost;
                string what = _random.NextInt(0, 2) == 0 ? "Lock-up" : "Runs wide";
                Message(car, FormattableString.Invariant($"{what} in sector {car.Sector + 1}: {lost:0.0}s gone."));
            }
        }

        MarkSector(car, time);
        car.CurrentSectors.Add(time);
        car.Sector++;
        if (car.Sector < RaceSimulation.SectorsPerLap)
        {
            return;
        }

        double[] sectors = car.CurrentSectors.ToArray();
        double lap = Math.Round(sectors.Sum(), 3);
        car.CurrentSectors.Clear();
        car.LastLap = lap;
        car.Laps++;
        car.LapsSinceChange++;
        car.RunLapsLeft--;
        Wear(car, LapWear(car));
        TyreCompound tyre = car.Tyres[car.TyreIndex!.Value].Compound;
        bool personal = car.PartBest is null || lap < car.PartBest;
        double? sessionBest = Running.Where(item => item.PartBest is not null).Select(item => item.PartBest!.Value).DefaultIfEmpty(double.MaxValue).Min();
        if (personal)
        {
            car.PartBest = lap;
            car.BestSectors = sectors;
            car.BestTyre = tyre;
        }

        if (car.CarNumber is not null)
        {
            Learn(car, tyre, lap);
            if (Kind == SessionKind.Practice)
            {
                int gain = _setupGain.GetValueOrDefault(car.Entry.DriverName ?? string.Empty, 10);
                SetupRules.Learn(car.Areas, _setupWeights, gain * car.Areas.Length);
                car.LogProgramme(tyre);
            }
        }

        _events.Add(new SessionLapEvent(Tick, car.Entry.TeamName, car.Entry.DriverName ?? car.Entry.TeamName, lap, tyre, personal, lap < sessionBest));
        bool another = car.RunLapsLeft > 0 && (Kind == SessionKind.Practice ? ClockRunning : PartTick + 1 < PartLength);
        if (another)
        {
            car.Sector = 0;
        }
        else
        {
            car.State = SessionCarState.InLap;
            car.TicksLeft = 1;
        }
    }

    /// <summary>Colours the sector against the best of the session part and the car's own best.</summary>
    private void MarkSector(Car car, double time)
    {
        int sector = car.Sector;
        car.Marks[sector] = _bestSectors[sector] is not double best || time <= best
            ? SectorMark.SessionBest
            : car.FastestSectors[sector] is not double own || time <= own ? SectorMark.PersonalBest : SectorMark.Slower;
        _bestSectors[sector] = Math.Min(time, _bestSectors[sector] ?? double.MaxValue);
        car.FastestSectors[sector] = Math.Min(time, car.FastestSectors[sector] ?? double.MaxValue);
    }

    /// <summary>
    /// A sector's time: the same lap model as the race (car, driver, tyre,
    /// wear, weather) with low fuel, the track rubbering in, and the driver
    /// pushing in qualifying.
    /// </summary>
    private double SectorTime(Car car, int sectorIndex)
    {
        double share = SectorShare(sectorIndex);
        double variation = _random.NextInt(-4, 5) / 10d * share * 3;
        return Math.Round(ExpectedSectorTime(car, sectorIndex) + variation, 3);
    }

    private double SectorShare(int sectorIndex) =>
        _circuit.Sectors[sectorIndex].Share / _circuit.Sectors.Sum(sector => sector.Share);

    /// <summary>The sector's time before the driver's luck on the day.</summary>
    private double ExpectedSectorTime(Car car, int sectorIndex)
    {
        TyreSet set = car.Tyres[car.TyreIndex!.Value];
        RaceEntry entry = car.Entry;
        double push = Kind == SessionKind.Qualifying || car.RunLapsLeft == 1 ? -1.2 : -0.3;
        double fuel = Kind == SessionKind.Qualifying ? 0.3 : 1.2;
        double weather = RaceWeather.GripPenalty(set.Compound, _wetness) - (entry.DriverPace - 70) * 0.04 * _wetness +
            car.WetSetupSeconds * _wetness;
        double lap = RaceSimulation.BaseLapSeconds - car.SectorPace[sectorIndex] * RaceSimulation.SecondsPerPacePoint +
            RaceSimulation.CompoundPace(set.Compound) +
            RaceSimulation.TyreDegradation(set.Compound, set.Laps) +
            fuel + push + weather + Evolution + PaceOffset(car.Pace);
        return Math.Max(RaceSimulation.MinimumLapTimeSeconds, lap) * SectorShare(sectorIndex);
    }

    /// <summary>Seconds a lap the ordered pace gains or costs. Neutral is the team's own plan.</summary>
    private static double PaceOffset(PaceMode pace) => pace switch
    {
        PaceMode.Push => -0.35,
        PaceMode.Conserve => 0.9,
        _ => 0
    };

    /// <summary>Rubber goes down as cars run: up to 1.2s quicker by the end.</summary>
    private double Evolution => -Math.Min(1.2, Tick * 0.025);

    private double LapWear(Car car)
    {
        TyreSet set = car.Tyres[car.TyreIndex!.Value];
        double push = Kind == SessionKind.Qualifying ? 1.3 : 1.0;
        return car.WearFactor * push * RaceSimulation.PaceWear(car.Pace) * RaceWeather.WearMultiplier(set.Compound, _wetness);
    }

    private static void Wear(Car car, double laps)
    {
        if (car.TyreIndex is int index)
        {
            TyreSet set = car.Tyres[index];
            car.Tyres[index] = set with { Laps = Math.Round(set.Laps + laps, 2) };
        }
    }

    /// <summary>Practice teaches the pace of a compound after one lap and its life after three.</summary>
    private void Learn(Car car, TyreCompound tyre, double lap)
    {
        if (Kind != SessionKind.Practice)
        {
            return;
        }

        (double best, int laps) = _learning.GetValueOrDefault(tyre, (double.MaxValue, 0));
        _learning[tyre] = (Math.Min(best, lap), laps + 1);
        TyreReading? known = _readings.FirstOrDefault(reading => reading.Compound == tyre);
        int? life = laps + 1 >= 3
            ? (int)Math.Round(RaceSimulation.TyreLife(tyre) / Math.Max(0.1, _raceWear * car.WearFactor * RaceWeather.WearMultiplier(tyre, _wetness)))
            : known?.LapsOfLife;
        var reading = new TyreReading(tyre, RaceSimulation.CompoundPace(tyre), life);
        if (known != reading)
        {
            _readings.RemoveAll(item => item.Compound == tyre);
            _readings.Add(reading);
            Message(car, life is null
                ? tyre == TyreCompound.Medium
                    ? "Medium pace logged: the baseline for the other compounds."
                    : $"{tyre} pace logged: {Signed(reading.PaceDelta)}s a lap against the medium."
                : $"{tyre} life logged: about {life} laps before the cliff.");
        }
    }

    private static string Signed(double value) =>
        (value > 0 ? "+" : string.Empty) + value.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);

    // ---- Parts and positions ---------------------------------------------

    private void StartPart()
    {
        PartTick = 0;
        Array.Clear(_bestSectors);
        foreach (Car car in Running)
        {
            car.PartBest = null;
            car.BestTyre = null;
            car.BestSectors = Array.Empty<double>();
            Array.Clear(car.Marks);
            Array.Clear(car.FastestSectors);
            car.LastLap = null;
            car.Runs = 0;
            car.PlanDelay = _random.NextInt(0, 6);
        }

        _events.Add(new SessionPartStartedEvent(Tick, Part));
    }

    private void EndPart()
    {
        if (Part is SessionPart.Q1 or SessionPart.Q2)
        {
            List<Car> ranked = Ranked();
            int keep = Math.Max(10, ranked.Count - KnockedOutPerPart);
            for (int index = keep; index < ranked.Count; index++)
            {
                Car car = ranked[index];
                car.State = SessionCarState.KnockedOut;
                car.KnockedOutIn = Part;
                car.FinalPosition = index + 1;
                _events.Add(new SessionKnockedOutEvent(Tick, car.Entry.TeamName, car.Entry.DriverName ?? car.Entry.TeamName, Part, index + 1));
            }

            Part = Part == SessionPart.Q1 ? SessionPart.Q2 : SessionPart.Q3;
            StartPart();
            return;
        }

        List<Car> final = Ranked();
        for (int index = 0; index < final.Count; index++)
        {
            final[index].FinalPosition = index + 1;
        }

        Part = SessionPart.Finished;
    }

    /// <summary>Cars still in the current part, fastest first; cars with no time keep their earlier order.</summary>
    private List<Car> Ranked() => Running
        .OrderBy(car => car.PartBest ?? double.MaxValue)
        .ThenBy(car => car.FinalPosition ?? car.Index + 100)
        .ThenBy(car => car.Index)
        .ToList();

    /// <summary>The last position that goes through to the next part (0 when nobody is knocked out).</summary>
    private int Cut() => Part is SessionPart.Q1 or SessionPart.Q2
        ? Math.Max(10, Running.Count() - KnockedOutPerPart)
        : 0;

    private void Message(Car? car, string text) =>
        _events.Add(new SessionMessageEvent(Tick, car?.Entry.TeamName, car?.Entry.DriverName, text));

    // ---- Results -----------------------------------------------------------

    /// <summary>The grid: Q3 order, then those out in Q2, then those out in Q1.</summary>
    public IReadOnlyList<GridSlot> Grid()
    {
        if (Kind != SessionKind.Qualifying || !IsFinished)
        {
            throw new InvalidOperationException("The grid is set when qualifying is finished.");
        }

        return _cars
            .OrderBy(car => car.KnockedOutIn == SessionPart.Finished ? 0 : car.KnockedOutIn == SessionPart.Q2 ? 1 : 2)
            .ThenBy(car => car.FinalPosition)
            .Select((car, index) => new GridSlot(index + 1, car.Entry.TeamName, car.Entry.DriverName, car.PartBest, car.KnockedOutIn))
            .ToArray();
    }

    /// <summary>The player's weekend after this session: setup, tyre sets, readings and (after qualifying) the grid.</summary>
    public WeekendState UpdateWeekend(WeekendState weekend)
    {
        CarWeekend[] cars = weekend.Cars.Select(own =>
        {
            Car? car = _cars.FirstOrDefault(item => item.CarNumber is not null && item.Entry.DriverName == own.DriverName);
            return car is null ? own : own with { Setup = car.Setup, Tyres = car.Tyres.ToArray(), Areas = car.Areas.ToArray() };
        }).ToArray();
        return weekend with
        {
            Cars = cars,
            PracticeDone = weekend.PracticeDone || Kind == SessionKind.Practice,
            Readings = _readings.OrderBy(reading => reading.Compound).ToArray(),
            Grid = Kind == SessionKind.Qualifying ? Grid() : weekend.Grid
        };
    }

    public TrackSessionSnapshot GetSnapshot()
    {
        lock (_sync)
        {
            return BuildSnapshot();
        }
    }

    private TrackSessionSnapshot BuildSnapshot()
    {
        List<Car> ranked = Ranked();
        var order = ranked.Concat(_cars.Where(car => car.State == SessionCarState.KnockedOut)
            .OrderBy(car => car.FinalPosition)).ToList();
        double? leader = ranked.FirstOrDefault()?.PartBest;
        int cut = Cut();
        double? cutTime = cut > 0 && cut <= ranked.Count ? ranked[cut - 1].PartBest : null;
        SessionCarSnapshot[] cars = order.Select((car, index) =>
        {
            double? delta = null;
            if (car.State == SessionCarState.Flying && car.BestSectors.Length == RaceSimulation.SectorsPerLap && car.CurrentSectors.Count > 0)
            {
                delta = Math.Round(car.CurrentSectors.Sum() - car.BestSectors.Take(car.CurrentSectors.Count).Sum(), 3);
            }

            // An order runs in the next tick, which starts with the out lap.
            SessionRunCommand? leaving = car.CarNumber is not null && car.State == SessionCarState.Garage ? WaitingRun(car) : null;
            TyreCompound? fitted = leaving is not null
                ? leaving.Tyre ?? DefaultTyre()
                : car.TyreIndex is int tyre ? car.Tyres[tyre].Compound : null;
            return new SessionCarSnapshot(
                car.State == SessionCarState.KnockedOut ? car.FinalPosition ?? index + 1 : index + 1,
                car.Entry.TeamName,
                car.Entry.DriverName ?? car.Entry.TeamName,
                car.CarNumber,
                car.PartBest,
                car.PartBest is double best && leader is double top ? Math.Round(best - top, 3) : null,
                fitted,
                leaving is not null
                    ? car.Tyres.Any(set => set.Compound == fitted && set.Fresh)
                    : car.TyreIndex is int fresh && car.Tyres[fresh].Laps <= 0.5,
                leaving is not null ? SessionCarState.OutLap : car.State,
                car.Sector,
                car.CurrentSectors.ToArray(),
                delta,
                car.LastLap,
                car.Laps,
                car.KnockedOutIn,
                car.BestTyre,
                car.Marks.ToArray());
        }).ToArray();
        PlayerSessionCarSnapshot[] own = _cars
            .Where(car => car.CarNumber is not null)
            .OrderBy(car => car.CarNumber)
            .Select(car =>
            {
                int position = ranked.IndexOf(car) + 1;
                SessionRunCommand? leaving = car.State == SessionCarState.Garage ? WaitingRun(car) : null;
                TyreSet? set = car.TyreIndex is int fitted
                    ? car.Tyres[fitted]
                    : leaving is null
                        ? null
                        : car.Tyres.Where(item => item.Compound == (leaving.Tyre ?? DefaultTyre())).MinBy(item => item.Laps);
                bool starting = car.SetupTicksLeft == 0 && Waiting(car).Any(command => command is SessionSetupCommand);
                (double? predicted, int? predictedPosition) = Predict(car);
                double? target = cut > 0 && position > cut && cutTime is double line ? Math.Round(line - 0.001, 3) : null;
                return new PlayerSessionCarSnapshot(
                    car.CarNumber!.Value,
                    car.Entry.DriverName ?? car.Entry.TeamName,
                    car.Setup,
                    WeekendRules.Allocation
                        .Select(item => (item.Compound,
                            car.Tyres.Count(set => set.Compound == item.Compound && set.Fresh),
                            car.Tyres.Count(set => set.Compound == item.Compound && !set.Fresh)))
                        .ToArray(),
                    car.Auto,
                    target,
                    Waiting(car).OfType<SessionPaceCommand>().LastOrDefault()?.Pace ?? car.Pace,
                    set?.Laps,
                    set is null ? null : (int)Math.Clamp(Math.Round(100 - 100 * set.Laps / RaceSimulation.TyreLife(set.Compound)), 0, 100),
                    FuelLoad(car, leaving),
                    leaving?.Laps ?? car.RunLaps,
                    leaving is null ? car.RunLaps - car.RunLapsLeft : 0,
                    car.TyreIndex is null
                        ? null
                        : Math.Round(Enumerable.Range(0, RaceSimulation.SectorsPerLap).Sum(sector => ExpectedSectorTime(car, sector)), 3),
                    car.BestSectors.Length == 0
                        ? Array.Empty<double>()
                        : car.CurrentSectors.Select((time, sector) => Math.Round(time - car.BestSectors[sector], 3)).ToArray(),
                    predicted,
                    predictedPosition,
                    SetupRules.Areas
                        .Select(area => new SetupAreaSnapshot(
                            area,
                            (int)Math.Round(car.Areas[(int)area]),
                            SetupRules.Knowledge(car.Areas[(int)area])))
                        .ToArray(),
                    FeedbackFor(car),
                    starting ? FeedbackFor(car) : car.SetupWork,
                    (starting ? SetupRules.ChangeTicks : car.SetupTicksLeft) * SecondsPerTick,
                    car.Programme);
            })
            .ToArray();
        int length = PartLength;
        int ticksLeft = Math.Max(0, length - PartTick);
        int secondsLeft = ticksLeft * SecondsPerTick;
        return new TrackSessionSnapshot(
            Kind,
            Part,
            secondsLeft,
            ticksLeft,
            IsFinished,
            Math.Round(_wetness, 3),
            Math.Round(_rain, 3),
            Math.Round(Evolution, 2),
            cut,
            cutTime,
            cars,
            own,
            _readings.OrderBy(reading => reading.Compound).ToArray(),
            Tick,
            RaceWeather.TrackTemperature(RaceWeather.AirTemperature(_circuit.Heat, _rain), _circuit.Heat, _wetness));
    }

    private int SecondsPerTick => PartLength == 0 ? 0 : PartSeconds[Part] / PartLength;

    /// <summary>The lap in progress at the line, and the place it would take.</summary>
    private (double? Lap, int? Position) Predict(Car car)
    {
        if (car.State != SessionCarState.Flying || car.CurrentSectors.Count == 0)
        {
            return (null, null);
        }

        double rest = Enumerable.Range(car.Sector, RaceSimulation.SectorsPerLap - car.Sector)
            .Sum(sector => ExpectedSectorTime(car, sector));
        double lap = Math.Round(car.CurrentSectors.Sum() + rest, 3);
        double best = Math.Min(lap, car.PartBest ?? double.MaxValue);
        return (lap, 1 + Running.Count(other => other != car && other.PartBest < best));
    }

    /// <summary>Fuel aboard: the laps left in the run and one in hand. Null in the garage.</summary>
    private double? FuelLoad(Car car, SessionRunCommand? leaving)
    {
        double? laps = leaving is not null
            ? leaving.Laps
            : car.State switch
            {
                SessionCarState.OutLap => car.RunLapsLeft,
                SessionCarState.Flying => car.RunLapsLeft - car.Sector / (double)RaceSimulation.SectorsPerLap,
                SessionCarState.InLap => 0,
                _ => null
            };
        return laps is double left
            ? Math.Round((left + 1) * RaceSimulation.BaseFuelBurn(PaceMode.Neutral) * _circuit.FuelDemand, 1)
            : null;
    }

    private sealed class Car
    {
        public Car(RaceEntry entry, CircuitProfile circuit, int index)
        {
            Entry = entry;
            Index = index;
            CarAttributes attributes = entry.ResolveCar();
            SetupTrim? trim = CarSetupRules.TrimOf(entry, circuit);
            SectorPace = circuit.Sectors
                .Select((sector, sectorIndex) => entry.DriverPace * 0.45 + CarPerformance.SectorScore(attributes, sector) * 0.45 +
                    entry.Form + (trim?.SectorPace[sectorIndex] ?? 0))
                .ToArray();
            WetSetupSeconds = trim?.WetSeconds ?? 0;
            WearFactor = circuit.TyreStress * (1.25 - attributes.TyreManagement / 200d) * entry.TyreWearScale * (trim?.WearScale ?? 1);
        }

        public RaceEntry Entry { get; }

        public int Index { get; }

        public double[] SectorPace { get; }

        public double WearFactor { get; }

        /// <summary>Seconds a lap the setup costs (or saves) on a soaked track.</summary>
        public double WetSetupSeconds { get; }

        public int? CarNumber { get; init; }

        /// <summary>Setup found per part, in <see cref="SetupRules.Areas"/> order.</summary>
        public double[] Areas { get; } = new double[SetupRules.Areas.Count];

        public int Setup => SetupRules.Overall(Areas);

        public int LapsSinceChange { get; set; }

        public SetupArea? SetupWork { get; set; }

        public int SetupTicksLeft { get; set; }

        public PaceMode Pace { get; set; } = PaceMode.Neutral;

        public PracticeProgramme Programme { get; private set; } = new(false, false, 0, 0);

        public SectorMark[] Marks { get; } = new SectorMark[RaceSimulation.SectorsPerLap];

        public double?[] FastestSectors { get; } = new double?[RaceSimulation.SectorsPerLap];

        public TyreCompound? BestTyre { get; set; }

        /// <summary>Laps ordered for the run on track, or the last one.</summary>
        public int RunLaps { get; set; }

        /// <summary>Ticks off the lap just timed. The long run counts within one run; hards add up.</summary>
        public void LogProgramme(TyreCompound tyre) => Programme = Programme with
        {
            InstallLap = true,
            QualifyingSimulation = Programme.QualifyingSimulation || tyre == TyreCompound.Soft,
            LongRunLaps = tyre == TyreCompound.Medium
                ? Math.Min(SetupRules.LongRunLaps, Math.Max(Programme.LongRunLaps, RunLaps - RunLapsLeft))
                : Programme.LongRunLaps,
            HardRunLaps = tyre == TyreCompound.Hard
                ? Math.Min(SetupRules.HardRunLaps, Programme.HardRunLaps + 1)
                : Programme.HardRunLaps
        };

        public List<TyreSet> Tyres { get; init; } = new();

        public bool Auto { get; set; }

        public SessionCarState State { get; set; }

        public int TicksLeft { get; set; }

        public int Sector { get; set; }

        public int RunLapsLeft { get; set; }

        public int? TyreIndex { get; set; }

        public List<double> CurrentSectors { get; } = new();

        public double[] BestSectors { get; set; } = Array.Empty<double>();

        public double? PartBest { get; set; }

        public double? LastLap { get; set; }

        public int Laps { get; set; }

        public int Runs { get; set; }

        public int PlanDelay { get; set; }

        public int? FinalPosition { get; set; }

        public SessionPart KnockedOutIn { get; set; } = SessionPart.Finished;
    }
}
