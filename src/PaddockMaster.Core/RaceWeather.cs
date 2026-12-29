namespace PaddockMaster.Core;

/// <summary>
/// Which parts of the full race model are switched on. The plain constructor
/// keeps the classic dry race with no race control and no AI strategy, which
/// older tests and the balance harness rely on; season races use <see cref="Full"/>.
/// </summary>
/// <param name="RaceControl">Flags, safety cars, crashes and the full breakdown risk; off, cars almost never stop.</param>
/// <param name="GridStart">Each grid slot starts <see cref="RaceSimulation.GridSlotSeconds"/> behind the one ahead; off, every car starts level.</param>
/// <param name="RivalPlans">Every AI car picks a race plan on the grid, as the player does; off, it starts on its entry's tyre and stops when that wears out.</param>
public sealed record RaceSettings(
    bool Weather = true,
    bool RaceControl = true,
    bool AiStrategy = true,
    IReadOnlyCollection<string>? PlayerTeams = null,
    IReadOnlyList<double>? RainByLap = null,
    bool GridStart = true,
    RaceRates? Rates = null,
    bool HoldTrackPosition = true,
    bool RivalPlans = false)
{
    public static RaceSettings Classic { get; } = new(false, false, false, GridStart: false, HoldTrackPosition: false);

    /// <summary>Weather, race control, a grid start and AI strategy for every team but the player's.</summary>
    public static RaceSettings Full(params string[] playerTeams) => new(PlayerTeams: playerTeams);

    /// <summary>The same race at the wear, fuel and breakdown rates of <paramref name="length"/> over <paramref name="laps"/> laps.</summary>
    public RaceSettings At(RaceLength length, int laps) => this with { Rates = RaceRates.For(length, laps) };

    public bool IsPlayerTeam(string teamName) =>
        PlayerTeams?.Contains(teamName, StringComparer.Ordinal) == true;
}

/// <summary>
/// A race's rain, decided before the start from the circuit's rain chance (or
/// scripted per lap for tests), and the grip model that turns track wetness
/// into lap time for each tyre.
/// </summary>
public sealed class RaceWeather
{
    /// <summary>Below this wetness slicks are the fastest tyre.</summary>
    public const double DampThreshold = 0.2;

    /// <summary>At or above this wetness full wets beat intermediates.</summary>
    public const double WetThreshold = 0.65;

    private const double RainingThreshold = 0.05;
    private readonly double[] _rainByTick;
    private readonly int[] _forecastError;

    private RaceWeather(double[] rainByTick, int[] forecastError)
    {
        _rainByTick = rainByTick;
        _forecastError = forecastError;
    }

    public static RaceWeather Dry(int lapCount) =>
        new(new double[lapCount * RaceSimulation.SectorsPerLap], new int[lapCount + 1]);

    public static RaceWeather Generate(
        CircuitProfile circuit,
        int lapCount,
        int seed,
        IReadOnlyList<double>? rainByLap = null)
    {
        // A separate stream, so weather never shifts the race's own dice.
        var random = new SeededRandom(unchecked(seed * 7919 + 104729));
        int ticks = lapCount * RaceSimulation.SectorsPerLap;
        var rain = new double[ticks];
        if (rainByLap is not null)
        {
            for (int tick = 0; tick < ticks; tick++)
            {
                int lap = tick / RaceSimulation.SectorsPerLap;
                rain[tick] = lap < rainByLap.Count ? Math.Clamp(rainByLap[lap], 0, 1) : 0;
            }
        }
        else if (random.NextInt(0, 1000) < circuit.RainChance * 1000)
        {
            int showers = random.NextInt(0, 100) < 30 ? 2 : 1;
            for (int shower = 0; shower < showers; shower++)
            {
                AddShower(rain, random);
            }
        }

        int[] forecastError = Enumerable.Range(0, lapCount + 1)
            .Select(_ => random.NextInt(-35, 36))
            .ToArray();
        return new RaceWeather(rain, forecastError);
    }

    private static void AddShower(double[] rain, SeededRandom random)
    {
        int ticks = rain.Length;
        int start = random.NextInt(0, Math.Max(1, ticks * 4 / 5));
        int length = random.NextInt(Math.Max(3, ticks / 6), Math.Max(4, ticks * 3 / 5));
        double peak = random.NextInt(25, 101) / 100d;
        const int ramp = RaceSimulation.SectorsPerLap * 2;
        for (int offset = 0; offset < length && start + offset < ticks; offset++)
        {
            double edge = Math.Min(
                1,
                Math.Min(offset + 1, length - offset) / (double)ramp);
            rain[start + offset] = Math.Max(rain[start + offset], Math.Round(peak * edge, 3));
        }
    }

    /// <summary>Rain intensity (0 to 1) during the given tick.</summary>
    public double RainAt(int tick) =>
        _rainByTick.Length == 0 ? 0 : _rainByTick[Math.Clamp(tick, 0, _rainByTick.Length - 1)];

    public static bool IsRaining(double rain) => rain >= RainingThreshold;

    /// <summary>Heaviest rain on a lap (1-based).</summary>
    public double RainOnLap(int lap)
    {
        int first = (lap - 1) * RaceSimulation.SectorsPerLap;
        return Enumerable.Range(first, RaceSimulation.SectorsPerLap)
            .Max(tick => RainAt(tick));
    }

    /// <summary>
    /// The forecast chance of rain on a coming lap, as seen from
    /// <paramref name="currentLap"/>: honest close up, vaguer further out.
    /// </summary>
    public int ForecastPercent(int lap, int currentLap, double rainChance)
    {
        double truth = RainOnLap(lap);
        double basePercent = IsRaining(truth) ? 55 + 45 * truth : 3 + rainChance * 20;
        double spread = Math.Min(1, Math.Max(0, lap - currentLap - 1) / 6d);
        int error = _forecastError[Math.Clamp(lap, 0, _forecastError.Length - 1)];
        return (int)Math.Clamp(Math.Round(basePercent + error * spread), 0, 100);
    }

    /// <summary>The track gets wetter towards the rain's level and dries when it stops.</summary>
    public static double NextWetness(double wetness, double rain, double heat)
    {
        double target = Math.Min(1, rain * 1.1);
        if (target > wetness)
        {
            return Math.Min(1, wetness + (target - wetness) * 0.3);
        }

        double drying = 0.035 * (0.6 + 0.4 * heat);
        return Math.Max(target, wetness - drying);
    }

    public static double AirTemperature(double heat, double rain) => Math.Round(12 + 12 * heat - 6 * rain, 1);

    public static double TrackTemperature(double air, double heat, double wetness) =>
        Math.Round(air + 14 * heat * (1 - wetness), 1);

    public static TyreCompound IdealTyre(double wetness) => wetness switch
    {
        < DampThreshold => TyreCompound.Medium,
        < WetThreshold => TyreCompound.Intermediate,
        _ => TyreCompound.Wet
    };

    public static bool IsSlick(TyreCompound tyre) =>
        tyre is TyreCompound.Soft or TyreCompound.Medium or TyreCompound.Hard;

    /// <summary>Same family of tyre: slick, intermediate or wet.</summary>
    public static bool SuitsTrack(TyreCompound tyre, double wetness)
    {
        TyreCompound ideal = IdealTyre(wetness);
        return IsSlick(ideal) ? IsSlick(tyre) : tyre == ideal;
    }

    /// <summary>
    /// Lap-time cost in seconds of running <paramref name="tyre"/> on a track
    /// this wet, including the general slowdown everyone suffers in the wet.
    /// </summary>
    public static double GripPenalty(TyreCompound tyre, double wetness)
    {
        double w = Math.Clamp(wetness, 0, 1);
        double tyrePenalty = tyre switch
        {
            TyreCompound.Intermediate =>
                3 + 12 * Math.Max(0, DampThreshold - w) + 25 * Math.Max(0, w - 0.6),
            TyreCompound.Wet => 4.25 + 14 * Math.Max(0, WetThreshold - w),
            _ => 37.5 * Math.Max(0, w - 0.12)
        };
        return tyrePenalty + 5 * w;
    }

    /// <summary>Wet-weather tyres overheat and wear fast on a track too dry for them.</summary>
    public static double WearMultiplier(TyreCompound tyre, double wetness) => tyre switch
    {
        TyreCompound.Intermediate => 1 + Math.Max(0, 0.15 - wetness) * 12,
        TyreCompound.Wet => 1 + Math.Max(0, 0.5 - wetness) * 5,
        _ => 1
    };

    /// <summary>Chance per sector of a crash from too little grip.</summary>
    public static double GripCrashChance(TyreCompound tyre, double wetness)
    {
        double w = Math.Clamp(wetness, 0, 1);
        return tyre switch
        {
            TyreCompound.Intermediate => 0.05 * Math.Max(0, w - 0.7),
            TyreCompound.Wet => 0.02 * Math.Max(0, 0.1 - w),
            _ => 0.1 * Math.Max(0, w - 0.22)
        };
    }

    public static string Describe(double wetness) => wetness switch
    {
        < DampThreshold => "dry",
        < WetThreshold => "damp",
        _ => "wet"
    };
}
