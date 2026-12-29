namespace PaddockMaster.Core;

/// <summary>Weather, race control (flags and safety cars) and the AI strategist.</summary>
public sealed partial class RaceSimulation
{
    private const double SafetyCarGapSeconds = 0.7;
    private const double SafetyCarPaceFactor = 1.45;
    private const double VirtualSafetyCarPaceFactor = 1.35;
    private const double SafetyCarPitLossSeconds = 9;
    private const double VirtualSafetyCarPitLossSeconds = 12;
    private const double BaseCrashChancePerSector = 0.00015;
    private const int ForecastLaps = 10;

    private RaceSettings _settings = RaceSettings.Classic;
    private RaceWeather _weather = null!;
    private SeededRandom _incidentRandom = null!;
    private double _wetness;
    private double _rain;
    private TrackFlag _flag = TrackFlag.Green;
    private int _flagUntilTick;
    private bool _safetyCarEndingAnnounced;
    private bool _heavyRainSafetyCarUsed;
    private double _referenceLapSeconds;

    public RaceSettings Settings => _settings;

    public TrackFlag Flag => _flag;

    /// <summary>Standing water on track, from 0 (dry) to 1 (soaked).</summary>
    public double Wetness => _wetness;

    private void InitialiseConditions(RaceSettings settings, int seed)
    {
        _settings = settings;
        _weather = settings.Weather
            ? RaceWeather.Generate(_circuit, _lapCount, seed, settings.RainByLap)
            : RaceWeather.Dry(_lapCount);
        _incidentRandom = new SeededRandom(unchecked(seed * 31 + 977));
        _rain = _weather.RainAt(0);
        _wetness = Math.Min(1, _rain * 1.1);
        _referenceLapSeconds = BaseLapSeconds -
            _runtime.Average(runtime => runtime.SectorPace.Average()) * SecondsPerPacePoint;
    }

    /// <summary>On a wet grid every car starts on the tyre the track calls for.</summary>
    private void ApplyWetStart()
    {
        if (!_settings.Weather || _wetness < RaceWeather.DampThreshold)
        {
            return;
        }

        TyreCompound tyre = RaceWeather.IdealTyre(_wetness);
        foreach (RuntimeEntry runtime in _runtime)
        {
            runtime.Tyre = tyre;
        }

        _events.Add(new WeatherChangedEvent(
            1,
            _wetness,
            _rain,
            $"Wet start: every car on {TyreName(tyre)} tyres."));
    }

    /// <summary>Moves the weather and the flags on to the tick about to run.</summary>
    private void UpdateConditions(int lap, int sectorIndex)
    {
        if (_flag != TrackFlag.Green)
        {
            if (_currentTick >= _flagUntilTick)
            {
                string description = _flag == TrackFlag.SafetyCar
                    ? "Safety car in. Green flag: racing resumes."
                    : _flag == TrackFlag.VirtualSafetyCar
                        ? "VSC ending. Green flag."
                        : "Track clear. Green flag.";
                SetFlag(TrackFlag.Green, lap, sectorIndex, description, _currentTick);
            }
            else if (_flag == TrackFlag.SafetyCar &&
                !_safetyCarEndingAnnounced &&
                _currentTick >= _flagUntilTick - SectorsPerLap)
            {
                _safetyCarEndingAnnounced = true;
                _events.Add(new FlagChangedEvent(
                    TrackFlag.SafetyCar,
                    lap,
                    sectorIndex + 1,
                    "Safety car in this lap.",
                    Ending: true));
            }
        }

        if (!_settings.Weather)
        {
            return;
        }

        double rain = _weather.RainAt(_currentTick);
        double wetness = RaceWeather.NextWetness(_wetness, rain, _circuit.Heat);
        bool wasRaining = RaceWeather.IsRaining(_rain);
        bool raining = RaceWeather.IsRaining(rain);
        string before = RaceWeather.Describe(_wetness);
        string after = RaceWeather.Describe(wetness);
        _rain = rain;
        _wetness = wetness;
        if (raining != wasRaining)
        {
            _events.Add(new WeatherChangedEvent(
                lap,
                wetness,
                rain,
                raining
                    ? rain >= 0.6 ? "Heavy rain is falling." : "Rain is falling."
                    : "The rain has stopped."));
            if (!raining)
            {
                _heavyRainSafetyCarUsed = false;
            }
        }

        if (before != after)
        {
            _events.Add(new WeatherChangedEvent(
                lap,
                wetness,
                rain,
                after switch
                {
                    "dry" => "The track is dry: slick tyres.",
                    "damp" => "The track is damp: intermediate tyres.",
                    _ => "The track is wet: full wet tyres."
                }));
        }

        if (_settings.RaceControl &&
            rain >= 0.9 &&
            !_heavyRainSafetyCarUsed &&
            _flag is TrackFlag.Green or TrackFlag.Yellow &&
            _lapCount - lap >= 2)
        {
            _heavyRainSafetyCarUsed = true;
            DeploySafetyCar(lap, sectorIndex, 2, "Safety car: heavy rain.");
        }
    }

    /// <summary>Chance per sector that a car crashes out.</summary>
    private bool HasCrash(RuntimeEntry runtime, TrackFlag flag)
    {
        if (!_settings.RaceControl)
        {
            return false;
        }

        double chance = (BaseCrashChancePerSector + RaceWeather.GripCrashChance(runtime.Tyre, _wetness)) *
            (runtime.PaceMode == PaceMode.Push ? 1.5 : 1.0) *
            (runtime.Stance == BattleStance.Attack ? 1.3 : 1.0) *
            Math.Clamp(1.3 - runtime.Entry.DriverPace / 200d, 0.6, 1.3) *
            (_settings.Rates?.Crashes ?? 1) *
            (flag == TrackFlag.Green ? 1.0 : 0.2);
        return _incidentRandom.NextInt(0, 1_000_000) < chance * 1_000_000;
    }

    private string CrashDescription(RuntimeEntry runtime)
    {
        string who = runtime.Entry.DriverName ?? runtime.Entry.TeamName;
        if (RaceWeather.IsSlick(runtime.Tyre) && _wetness >= RaceWeather.DampThreshold)
        {
            return $"{who} aquaplanes off on slick tyres.";
        }

        return _wetness >= RaceWeather.DampThreshold
            ? $"{who} spins off in the wet."
            : $"{who} crashes out.";
    }

    /// <summary>A car stopped on track: race control may neutralise the race.</summary>
    private void OnCarStopped(RuntimeEntry runtime, int lap, int sectorIndex, bool crash)
    {
        if (!_settings.RaceControl || _flag is TrackFlag.SafetyCar or TrackFlag.VirtualSafetyCar)
        {
            return;
        }

        string who = runtime.Entry.DriverName ?? runtime.Entry.TeamName;
        int roll = _incidentRandom.NextInt(0, 100);
        int lapsLeft = _lapCount - lap;
        bool safetyCar = roll < (crash ? 45 : 15);
        bool virtualSafetyCar = !safetyCar && roll < (crash ? 80 : 50);
        if (safetyCar && lapsLeft < 3)
        {
            safetyCar = false;
            virtualSafetyCar = true;
        }

        if (virtualSafetyCar && lapsLeft < 1)
        {
            virtualSafetyCar = false;
        }

        if (safetyCar)
        {
            DeploySafetyCar(
                lap,
                sectorIndex,
                2 + _incidentRandom.NextInt(0, 3),
                $"Safety car: {who} stopped on track.");
        }
        else if (virtualSafetyCar)
        {
            SetFlag(
                TrackFlag.VirtualSafetyCar,
                lap,
                sectorIndex,
                $"Virtual safety car: recovering {who}'s car.",
                Math.Min(TotalTicks, _currentTick + 4 + _incidentRandom.NextInt(0, 3)));
        }
        else
        {
            SetFlag(
                TrackFlag.Yellow,
                lap,
                sectorIndex,
                $"Yellow flag in sector {sectorIndex + 1}: {who} stopped.",
                Math.Min(TotalTicks, _currentTick + 2));
        }
    }

    private void DeploySafetyCar(int lap, int sectorIndex, int laps, string description)
    {
        // The safety car always comes in at the end of a lap.
        int until = Math.Min(TotalTicks, (_currentTick / SectorsPerLap + laps) * SectorsPerLap);
        _safetyCarEndingAnnounced = false;
        SetFlag(TrackFlag.SafetyCar, lap, sectorIndex, description, until);
    }

    private void SetFlag(TrackFlag flag, int lap, int sectorIndex, string description, int untilTick)
    {
        _flag = flag;
        _flagUntilTick = untilTick;
        _events.Add(new FlagChangedEvent(flag, lap, sectorIndex + 1, description));
    }

    /// <summary>
    /// Under a safety car the leader runs at the safety car's pace and every
    /// car behind closes up to <see cref="SafetyCarGapSeconds"/> behind the
    /// car ahead. Lapped cars stay a lap down.
    /// </summary>
    private void ApplySafetyCarTrain(int sectorIndex, Dictionary<RuntimeEntry, double> sectorTimes)
    {
        RuntimeEntry[] running = OrderedRuntimes()
            .Where(runtime => !runtime.Retired && sectorTimes.ContainsKey(runtime))
            .ToArray();
        if (running.Length == 0)
        {
            return;
        }

        double leaderOld = running[0].TotalTime;
        double previousNew = 0;
        int previousLapsDown = 0;
        double safetyCarSector = _referenceLapSeconds * SafetyCarPaceFactor * SectorFraction(sectorIndex);
        for (int index = 0; index < running.Length; index++)
        {
            RuntimeEntry runtime = running[index];
            int lapsDown = (int)Math.Floor((runtime.TotalTime - leaderOld) / _referenceLapSeconds);
            double newTotal;
            if (index == 0)
            {
                newTotal = runtime.TotalTime + safetyCarSector;
            }
            else
            {
                double catching = runtime.TotalTime + sectorTimes[runtime];
                double queue = previousNew + SafetyCarGapSeconds +
                    Math.Max(0, lapsDown - previousLapsDown) * _referenceLapSeconds;
                newTotal = Math.Max(catching, queue);
            }

            sectorTimes[runtime] = newTotal - runtime.TotalTime;
            previousNew = newTotal;
            previousLapsDown = lapsDown;
        }
    }

    private double VirtualSafetyCarSector(int sectorIndex) =>
        _referenceLapSeconds * VirtualSafetyCarPaceFactor * SectorFraction(sectorIndex);

    private double PitLoss() => _flag switch
    {
        TrackFlag.SafetyCar => SafetyCarPitLossSeconds,
        TrackFlag.VirtualSafetyCar => VirtualSafetyCarPitLossSeconds,
        _ => PitLossSeconds
    };

    /// <summary>
    /// The race's own strategist for teams the player does not run: pit for
    /// the weather, for worn tyres, and for a cheap stop under a safety car.
    /// Called as a car completes a lap, before stops are served.
    /// </summary>
    private void RunAiStrategy(RuntimeEntry runtime)
    {
        if (!_settings.AiStrategy ||
            _settings.IsPlayerTeam(runtime.Entry.TeamName) ||
            runtime.PitRequested)
        {
            return;
        }

        int remaining = _lapCount - runtime.LapsCompleted;
        bool suits = RaceWeather.SuitsTrack(runtime.Tyre, _wetness);
        runtime.WrongTyreLaps = suits ? 0 : runtime.WrongTyreLaps + 1;
        if (remaining < 1)
        {
            return;
        }

        int rating = runtime.Entry.StrategyRating;
        int reactionLaps = rating >= 75 ? 1 : rating >= 45 ? 2 : 3;
        double life = TyreLife(runtime.Tyre);
        TyreCompound? call = null;
        bool pit = false;
        if (PlannedCall(runtime) is TyreCompound planned)
        {
            call = planned;
            pit = true;
        }
        else if (!suits && runtime.WrongTyreLaps >= reactionLaps)
        {
            TyreCompound ideal = RaceWeather.IdealTyre(_wetness);
            call = RaceWeather.IsSlick(ideal) ? ChooseSlick(runtime, remaining) : ideal;
            pit = true;
        }
        else if (suits && RaceWeather.IsSlick(runtime.Tyre) &&
            runtime.TyreWear >= life * 0.95 && remaining >= 3 && !KeepsToPlan(runtime) &&
            !CanStretchTyresToFinish(runtime, remaining))
        {
            call = ChooseSlick(runtime, remaining);
            pit = true;
        }
        else if (suits &&
            _flag is TrackFlag.SafetyCar or TrackFlag.VirtualSafetyCar &&
            remaining >= 3)
        {
            // A cheap stop is worth it when fresh tyres win back more than it costs.
            TyreCompound fresh = RaceWeather.IsSlick(runtime.Tyre)
                ? ChooseSlick(runtime, remaining)
                : runtime.Tyre;
            double gain =
                StintDegradation(runtime.Tyre, runtime.TyreWear, remaining, runtime.TyreWearFactor) -
                StintDegradation(fresh, 0, remaining, runtime.TyreWearFactor);
            if (gain > PitLoss() + 3 || SavesALaterStop(runtime, remaining))
            {
                call = fresh;
                pit = true;
            }
        }
        else if (remaining > 1 &&
            runtime.Fuel < FuelPerLap(runtime, runtime.PaceMode, runtime.FuelMix) * 1.5)
        {
            call = FuelStopTyre(runtime, remaining);
            pit = true;
        }

        if (pit)
        {
            runtime.PitRequested = true;
            runtime.PitRequestedTyre = call;
        }
    }

    /// <summary>
    /// A car that cannot finish another lap boxes without being told, so a pit
    /// wall that misses the calls loses the time of a badly timed stop and not
    /// the car. Classic races leave it to run dry.
    /// </summary>
    private void ComeInOnFumes(RuntimeEntry runtime)
    {
        int remaining = _lapCount - runtime.LapsCompleted;
        if (_settings.Rates is null || runtime.PitRequested || remaining < 1 ||
            runtime.Fuel >= FuelPerLap(runtime, runtime.PaceMode, runtime.FuelMix))
        {
            return;
        }

        runtime.PitRequested = true;
        runtime.PitRequestedTyre = FuelStopTyre(runtime, remaining);
        _events.Add(new LowFuelStopEvent(runtime.Entry.TeamName, runtime.Entry.DriverName, runtime.LapsCompleted));
    }

    /// <summary>What to fit at a stop made for fuel: the slick for the laps left, or the tyre the wet track wants.</summary>
    private TyreCompound FuelStopTyre(RuntimeEntry runtime, int remaining)
    {
        TyreCompound tyre = RaceWeather.SuitsTrack(runtime.Tyre, _wetness) ? runtime.Tyre : RaceWeather.IdealTyre(_wetness);
        return RaceWeather.IsSlick(tyre) ? ChooseSlick(runtime, remaining) : tyre;
    }

    /// <summary>
    /// Whether a stop at the safety car's price does away with one the car must
    /// still make for fuel: it is too far short of the flag to save, and a full
    /// tank is not.
    /// </summary>
    private static bool SavesALaterStop(RuntimeEntry runtime, int remaining)
    {
        double toFlag = remaining * FuelPerLap(runtime, PaceMode.Neutral, FuelMix.Standard);
        return runtime.Fuel < toFlag * 0.9 && toFlag <= 100;
    }

    /// <summary>The slick that loses the least time to wear over the laps left.</summary>
    private static TyreCompound ChooseSlick(RuntimeEntry runtime, int remainingLaps)
    {
        return new[] { TyreCompound.Soft, TyreCompound.Medium, TyreCompound.Hard }
            .OrderBy(tyre => StintDegradation(tyre, 0, remainingLaps, runtime.TyreWearFactor))
            .ThenBy(CompoundPreference)
            .First();
    }

    /// <summary>Seconds lost to tyre wear over a stint.</summary>
    private static double StintDegradation(TyreCompound tyre, double startWear, int laps, double wearPerLap)
    {
        double total = 0;
        for (int lap = 0; lap < laps; lap++)
        {
            total += TyreDegradation(tyre, startWear + lap * wearPerLap);
        }

        return total;
    }

    private RaceConditionsSnapshot CreateConditionsSnapshot()
    {
        int currentLap = CompletedLaps;
        RainForecastSnapshot[] forecast = Enumerable
            .Range(currentLap + 1, Math.Max(0, Math.Min(ForecastLaps, _lapCount - currentLap)))
            .Select(lap => new RainForecastSnapshot(
                lap,
                _settings.Weather
                    ? _weather.ForecastPercent(lap, currentLap, _circuit.RainChance)
                    : 0,
                lap - currentLap))
            .ToArray();
        int? flagLaps = _flag == TrackFlag.Green
            ? null
            : (int)Math.Ceiling(Math.Max(0, _flagUntilTick - _currentTick) / (double)SectorsPerLap);
        double air = RaceWeather.AirTemperature(_circuit.Heat, _rain);
        double track = RaceWeather.TrackTemperature(air, _circuit.Heat, _wetness);
        return new RaceConditionsSnapshot(
            _flag,
            flagLaps,
            Math.Round(_wetness, 3),
            Math.Round(_rain, 3),
            air,
            track,
            forecast);
    }

    private static string TyreName(TyreCompound tyre) => tyre switch
    {
        TyreCompound.Intermediate => "intermediate",
        TyreCompound.Wet => "full wet",
        _ => tyre.ToString().ToLowerInvariant()
    };
}
