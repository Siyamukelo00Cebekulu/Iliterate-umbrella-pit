namespace PaddockMaster.Core;

/// <summary>
/// Keeps the record the race summary is built from. It only watches: nothing
/// here draws a random number or changes a car's race.
/// </summary>
public sealed partial class RaceSimulation
{
    private sealed class CarLog
    {
        public List<CarLap> Laps { get; } = new();
        public List<CarOrder> Orders { get; } = new();
        public PaceMode Pace { get; set; } = PaceMode.Neutral;
        public FuelMix Mix { get; set; } = FuelMix.Standard;
        public BatteryMode Battery { get; set; } = BatteryMode.Balanced;
        public BattleStance Stance { get; set; } = BattleStance.None;
        public TyreCompound StartingTyre { get; set; }
        public double TopSectorKph { get; set; }
        public int? RetiredLap { get; set; }
        public string? RetiredReason { get; set; }

        // The lap just driven, read before a stop refuels and refits the car.
        public TyreCompound LapTyre { get; set; }
        public int LapTyreAge { get; set; }
        public int LapWearPercent { get; set; }
        public double LapFuel { get; set; }
    }

    private readonly List<LapConditions> _lapConditions = new();
    private TrackFlag _worstFlagThisLap = TrackFlag.Green;

    /// <summary>Notes the instructions a car runs the coming sector on, when they changed.</summary>
    private void LogOrders(int lap, int sectorIndex)
    {
        foreach (RuntimeEntry runtime in _runtime.Where(runtime => !runtime.Retired))
        {
            CarLog log = runtime.Log;
            void Note(CarOrderKind kind, Enum value) =>
                log.Orders.Add(new CarOrder(lap, sectorIndex + 1, kind, value.ToString()));

            if (runtime.PaceMode != log.Pace)
            {
                Note(CarOrderKind.Pace, log.Pace = runtime.PaceMode);
            }

            if (runtime.FuelMix != log.Mix)
            {
                Note(CarOrderKind.Mix, log.Mix = runtime.FuelMix);
            }

            if (runtime.BatteryMode != log.Battery)
            {
                Note(CarOrderKind.Battery, log.Battery = runtime.BatteryMode);
            }

            // A call that has run its laps has ended, though the car still carries it.
            BattleStance stance = _currentTick < runtime.StanceUntilTick ? runtime.Stance : BattleStance.None;
            if (stance != log.Stance)
            {
                Note(CarOrderKind.Stance, log.Stance = stance);
            }
        }
    }

    private void LogSector(TrackFlag flag)
    {
        if (flag > _worstFlagThisLap)
        {
            _worstFlagThisLap = flag;
        }
    }

    private static void LogRetirement(RuntimeEntry runtime, int lap, string reason)
    {
        runtime.Log.RetiredLap = lap;
        runtime.Log.RetiredReason = reason;
    }

    private static void LogBeforeStop(RuntimeEntry runtime)
    {
        CarLog log = runtime.Log;
        log.LapTyre = runtime.Tyre;
        log.LapTyreAge = runtime.TyreAge;
        log.LapWearPercent = (int)Math.Round(
            runtime.TyreWear / TyreLife(runtime.Tyre) * 100, MidpointRounding.AwayFromZero);
        log.LapFuel = runtime.Fuel;
    }

    /// <summary>Once every car has crossed the line and stops are served.</summary>
    private void LogLap()
    {
        _lapConditions.Add(new LapConditions(_worstFlagThisLap, Math.Round(_wetness, 2), Math.Round(_rain, 2)));
        _worstFlagThisLap = TrackFlag.Green;
        RuntimeEntry[] running = OrderedRuntimes().Where(runtime => !runtime.Retired).ToArray();
        for (int index = 0; index < running.Length; index++)
        {
            RuntimeEntry runtime = running[index];
            CarLog log = runtime.Log;
            log.Laps.Add(new CarLap(
                index + 1,
                Math.Round(runtime.TotalTime - running[0].TotalTime, 1),
                Math.Round(runtime.LastLapTime ?? 0, 2),
                log.LapTyre,
                log.LapTyreAge,
                log.LapWearPercent,
                Math.Round(log.LapFuel, 1),
                log.Pace,
                log.Mix,
                log.Battery,
                (int)Math.Round(runtime.Battery, MidpointRounding.AwayFromZero),
                log.Stance,
                runtime.LastPitLap == runtime.LapsCompleted ? runtime.Tyre : null));
        }
    }

    /// <summary>The finished race, for the race summary.</summary>
    /// <param name="weekend">The player's weekend, for the setups their cars raced with.</param>
    public RaceReport GetReport(WeekendState? weekend = null)
    {
        if (Status != RaceStatus.Finished)
        {
            throw new InvalidOperationException("The race report is written when the race is finished.");
        }

        CarReport[] cars = OrderedRuntimes()
            .Select((runtime, index) =>
            {
                CarLog log = runtime.Log;
                string driver = runtime.Entry.DriverName ?? runtime.Entry.TeamName;
                (double _, double slow, double fast, double braking) = _circuit.LapMix();
                double corners = Math.Max(0.0001, slow + fast + braking);
                bool player = _settings.IsPlayerTeam(runtime.Entry.TeamName) && runtime.Entry.Setup is not null;
                CarWeekend? own = _settings.IsPlayerTeam(runtime.Entry.TeamName)
                    ? weekend?.Cars.FirstOrDefault(car => car.DriverName == driver)
                    : null;
                return new CarReport(
                    index + 1,
                    runtime.Entry.TeamName,
                    driver,
                    runtime.StartingPosition,
                    Math.Round(runtime.TotalTime, 3),
                    log.StartingTyre,
                    log.Laps.ToArray(),
                    log.Orders.ToArray(),
                    (int)Math.Round(runtime.StraightScore),
                    (int)Math.Round((CarPerformance.SlowScore(runtime.Car) * slow +
                        CarPerformance.FastScore(runtime.Car) * fast +
                        CarPerformance.BrakingScore(runtime.Car) * braking) / corners),
                    runtime.Car.TyreManagement,
                    Math.Round(log.TopSectorKph, 1),
                    log.RetiredLap,
                    log.RetiredReason,
                    own?.Setup,
                    own?.Areas?.Select(area => (int)Math.Round(area)).ToArray(),
                    runtime.Entry.Setup,
                    player ? CarSetupRules.Range(_circuit, driver, own?.Areas) : null,
                    player ? CarSetupRules.Best(_circuit, driver) : null);
            })
            .ToArray();
        return new RaceReport(_lapCount, _lapConditions.ToArray(), cars, Notes().ToArray());
    }

    private IEnumerable<RaceNote> Notes()
    {
        foreach (RaceEvent raceEvent in _events)
        {
            RaceNote? note = raceEvent switch
            {
                FlagChangedEvent { Ending: false } flag => new RaceNote(flag.Lap, RaceNoteKind.Flag, flag.Description),
                WeatherChangedEvent weather => new RaceNote(weather.Lap, RaceNoteKind.Weather, weather.Description),
                IncidentEvent incident => new RaceNote(
                    incident.Lap, RaceNoteKind.Incident, incident.Description, incident.TeamName, incident.DriverName),
                PitStopIssueEvent issue => new RaceNote(
                    issue.Lap, RaceNoteKind.PitProblem, issue.Description, issue.TeamName, issue.DriverName),
                TeamOrderEvent { Applied: true } order => new RaceNote(
                    order.Lap, RaceNoteKind.TeamOrder, order.Detail, order.TeamName),
                _ => null
            };
            if (note is not null)
            {
                yield return note;
            }
        }
    }
}
