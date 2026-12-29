using System.Globalization;
using System.Text.Json.Serialization;

namespace PaddockMaster.Core;

/// <summary>The seven things a team sets on the car, in the order the screens list them.</summary>
public enum SetupSetting
{
    FrontWing,
    RearWing,
    Suspension,
    RideHeight,
    Gearing,
    BrakeBias,
    TyrePressure
}

/// <summary>
/// A car's setup: a click from <see cref="Minimum"/> to <see cref="Maximum"/>
/// for each setting. Higher is more wing, firmer, higher off the ground,
/// longer gears, more braking on the front and more pressure.
/// </summary>
[JsonConverter(typeof(CarSetupConverter))]
public sealed record CarSetup(
    int FrontWing,
    int RearWing,
    int Suspension,
    int RideHeight,
    int Gearing,
    int BrakeBias,
    int TyrePressure)
{
    public const int Minimum = 1;
    public const int Maximum = 10;

    public static IReadOnlyList<SetupSetting> Settings { get; } = Enum.GetValues<SetupSetting>();

    [JsonIgnore]
    public bool Valid => Settings.All(setting => this[setting] is >= Minimum and <= Maximum);

    public int this[SetupSetting setting] => setting switch
    {
        SetupSetting.FrontWing => FrontWing,
        SetupSetting.RearWing => RearWing,
        SetupSetting.Suspension => Suspension,
        SetupSetting.RideHeight => RideHeight,
        SetupSetting.Gearing => Gearing,
        SetupSetting.BrakeBias => BrakeBias,
        SetupSetting.TyrePressure => TyrePressure,
        _ => throw new ArgumentOutOfRangeException(nameof(setting), setting, null)
    };

    /// <summary>This setup with one setting moved to a click, kept on the scale.</summary>
    public CarSetup With(SetupSetting setting, int click) =>
        Create(item => item == setting ? click : this[item]);

    public static CarSetup Create(Func<SetupSetting, int> click)
    {
        int Click(SetupSetting setting) => Math.Clamp(click(setting), Minimum, Maximum);
        return new CarSetup(
            Click(SetupSetting.FrontWing),
            Click(SetupSetting.RearWing),
            Click(SetupSetting.Suspension),
            Click(SetupSetting.RideHeight),
            Click(SetupSetting.Gearing),
            Click(SetupSetting.BrakeBias),
            Click(SetupSetting.TyrePressure));
    }
}

public sealed class CarSetupConverter : PackedConverter<CarSetup>
{
    protected override string Pack(CarSetup setup) => string.Join(' ', CarSetup.Settings.Select(setting => setup[setting]));

    protected override CarSetup Unpack(string[] parts)
    {
        var setup = new CarSetup(
            Whole(parts[0]), Whole(parts[1]), Whole(parts[2]), Whole(parts[3]), Whole(parts[4]), Whole(parts[5]), Whole(parts[6]));
        return setup.Valid ? setup : throw new FormatException("A setting is off its scale.");
    }
}

/// <summary>The clicks the team believes hold the best setting, for every setting.</summary>
public sealed record SetupRange(CarSetup Low, CarSetup High)
{
    public bool Contains(SetupSetting setting, int click) => click >= Low[setting] && click <= High[setting];

    /// <summary>How many of the setup's settings are inside the range.</summary>
    public int Count(CarSetup setup) => CarSetup.Settings.Count(setting => Contains(setting, setup[setting]));
}

/// <summary>A setup the player kept for the next visit to a circuit.</summary>
public sealed record SavedSetup(string Circuit, string DriverName, CarSetup Setup);

public enum CornerBalance
{
    Neutral,
    RearSlides,
    FrontPushes
}

/// <summary>
/// What a setup does to a car, measured from another setup. Pace is in points
/// per kind of track, and evens out over a dry lap: what a car gains on the
/// straights it gives back in the corners.
/// </summary>
/// <param name="StraightSpeed">Points on the car's 0-100 straights rating, which decides passing.</param>
/// <param name="WearPercent">Percent more (or less) tyre wear.</param>
/// <param name="WetSeconds">Seconds a lap lost (or gained) on a soaked track.</param>
/// <param name="FuelPercent">Percent more (or less) fuel burnt.</param>
public sealed record SetupEffect(
    double Straight,
    double Slow,
    double Fast,
    double Braking,
    double StraightSpeed,
    double WearPercent,
    double WetSeconds,
    double FuelPercent,
    CornerBalance Balance);

/// <summary>One setting moved one click: where it lands and what that changes from the setup on the car.</summary>
/// <param name="InRange">Whether the new click is inside the range practice found.</param>
public sealed record SetupStep(int Click, SetupEffect Effect, bool InRange);

public enum SetupLeanKind
{
    Wet,
    Dry
}

/// <summary>The crew's setup leaned towards one kind of race.</summary>
/// <param name="Change">What it does compared with the crew's setup.</param>
/// <param name="Fitted">Whether it is on the car now.</param>
public sealed record SetupLean(SetupLeanKind Kind, CarSetup Setup, SetupEffect Change, bool Fitted);

/// <summary>
/// Dialled-in setups. Every driver has a best setting for each part of the car
/// at each circuit, the same every season. A setting within a click of it
/// costs nothing, so there is room to lean a car towards speed, tyre life or
/// rain; further out the car no longer suits the driver and loses pace
/// everywhere. Practice does not move the best setting: it shows where it is.
/// </summary>
public static class CarSetupRules
{
    /// <summary>Clicks either side of the best setting that cost no pace.</summary>
    public const int FreeClicks = 1;

    /// <summary>Pace points lost for each click a setting is beyond <see cref="FreeClicks"/>.</summary>
    public const double MisfitPerClick = 0.5;

    /// <summary>
    /// Pace points a percent of tyre wear is worth over a stint, given back so
    /// that a setup that is hard on its tyres is quick on fresh ones.
    /// </summary>
    private const double PacePerWearPercent = 0.15;

    /// <summary>The practice part that teaches the team about a setting.</summary>
    public static SetupArea AreaOf(SetupSetting setting) => setting switch
    {
        SetupSetting.FrontWing => SetupArea.FrontWing,
        SetupSetting.RearWing => SetupArea.RearWing,
        SetupSetting.Suspension or SetupSetting.RideHeight => SetupArea.Suspension,
        SetupSetting.Gearing => SetupArea.Gearing,
        _ => SetupArea.BrakeBias
    };

    /// <summary>The best setup for a driver at a circuit.</summary>
    public static CarSetup Best(CircuitProfile circuit, string driverName)
    {
        (double straight, double slow, double fast, double braking) = circuit.LapMix();
        double wing = 5 + 9 * (fast + 0.6 * slow - 0.9 * straight);
        double Base(SetupSetting setting) => setting switch
        {
            SetupSetting.FrontWing => wing + 0.5,
            SetupSetting.RearWing => wing,
            SetupSetting.Suspension => 4 + 9 * fast - 3 * slow,
            SetupSetting.RideHeight => 6.5 - 7 * fast + 2 * slow,
            SetupSetting.Gearing => 2 + 12 * straight - 3 * slow,
            SetupSetting.BrakeBias => 1.5 + 16 * braking,
            _ => 6 + 7 * (straight - 0.35) - 8 * (circuit.TyreStress - 1) - 6 * (circuit.Heat - 1)
        };
        // One click short of each end, so every setting can be wrong both ways.
        return CarSetup.Create(setting => Math.Clamp(
            (int)Math.Round(Base(setting), MidpointRounding.AwayFromZero) + Taste(driverName, "style", setting, 1),
            CarSetup.Minimum + 1,
            CarSetup.Maximum - 1));
    }

    /// <summary>Where the team thinks the best setup is, from what practice found for each part.</summary>
    public static SetupRange Range(CircuitProfile circuit, string driverName, IReadOnlyList<double>? areas)
    {
        CarSetup best = Best(circuit, driverName);
        int Width(SetupSetting setting) => Knowledge(setting, areas) switch
        {
            SetupKnowledge.Known => 1,
            SetupKnowledge.Close => 2,
            _ => 3
        };
        // Off centre by less than its width: the best setting is always inside.
        int Middle(SetupSetting setting) => best[setting] + Taste(driverName, circuit.Traits, setting, Width(setting) - 1);
        return new SetupRange(
            CarSetup.Create(setting => Middle(setting) - Width(setting)),
            CarSetup.Create(setting => Middle(setting) + Width(setting)));
    }

    public static SetupKnowledge Knowledge(SetupSetting setting, IReadOnlyList<double>? areas) =>
        SetupRules.Knowledge(areas is not null && areas.Count == SetupRules.Areas.Count ? areas[(int)AreaOf(setting)] : 0);

    /// <summary>
    /// The setup the crew puts on when the player does not choose one: never
    /// more than a click out, and spot on once practice has found the part.
    /// Like the rivals, they add a click of rear wing when the race looks wet.
    /// </summary>
    public static CarSetup Crew(CircuitProfile circuit, string driverName, IReadOnlyList<double>? areas, bool wetRace)
    {
        CarSetup best = Best(circuit, driverName);
        int Guess(SetupSetting setting) => Knowledge(setting, areas) == SetupKnowledge.Known
            ? 0
            : Taste(driverName, circuit.Traits + " crew", setting, 1);
        // The wings are guessed together, so the crew never unsettles the car.
        return CarSetup.Create(setting => best[setting] + setting switch
        {
            SetupSetting.RearWing => wetRace ? 1 : Guess(SetupSetting.FrontWing),
            SetupSetting.FrontWing when wetRace => Math.Max(0, Guess(setting)),
            _ => Guess(setting)
        });
    }

    /// <summary>
    /// A rival's setup: right for the driver, leaning the way the team likes
    /// its cars, with more rear wing when the race looks wet.
    /// </summary>
    public static CarSetup Rival(CircuitProfile circuit, string teamName, string driverName, bool wetRace)
    {
        CarSetup best = Best(circuit, driverName);
        int lean = Taste(teamName, "lean", SetupSetting.RearWing, 1);
        return CarSetup.Create(setting => best[setting] + setting switch
        {
            SetupSetting.RearWing => wetRace ? 1 : lean,
            SetupSetting.FrontWing => wetRace ? Math.Max(0, lean) : lean,
            SetupSetting.Gearing => -lean,
            _ => 0
        });
    }

    /// <summary>
    /// The crew's setup leaned towards rain or a dry race, never past the range
    /// practice found. The wings move as a pair, except that a click the crew
    /// added to the rear for rain is already there, or is the one taken off.
    /// </summary>
    public static CarSetup Lean(SetupLeanKind kind, CarSetup crew, SetupRange range, bool wetRace)
    {
        CarSetup setup = crew;
        void Move(int clicks, params SetupSetting[] settings)
        {
            if (settings.All(setting => range.Contains(setting, setup[setting] + clicks)))
            {
                setup = settings.Aggregate(setup, (moved, setting) => moved.With(setting, moved[setting] + clicks));
            }
        }

        SetupSetting[] wings = { SetupSetting.FrontWing, SetupSetting.RearWing };
        if (kind == SetupLeanKind.Wet)
        {
            Move(-1, SetupSetting.Suspension);
            Move(-1, SetupSetting.Suspension);
            Move(1, SetupSetting.RideHeight);
            if (!wetRace)
            {
                Move(1, wings);
            }
        }
        else
        {
            Move(-1, wetRace ? wings[1..] : wings);
            Move(1, SetupSetting.TyrePressure);
        }

        return setup;
    }

    /// <summary>One setting a click either way, or null at the end of its scale.</summary>
    public static SetupStep? Step(CarSetup setup, SetupSetting setting, int clicks, SetupRange range, CircuitProfile circuit)
    {
        int click = setup[setting] + clicks;
        return click is < CarSetup.Minimum or > CarSetup.Maximum
            ? null
            : new SetupStep(click, Effect(setup.With(setting, click), setup, circuit), range.Contains(setting, click));
    }

    /// <summary>What <paramref name="setup"/> does to the car compared with <paramref name="from"/>, fit to the driver aside.</summary>
    public static SetupEffect Effect(CarSetup setup, CarSetup from, CircuitProfile circuit)
    {
        int Clicks(SetupSetting setting) => setup[setting] - from[setting];
        double wing = 0.4 * Clicks(SetupSetting.FrontWing) + 0.6 * Clicks(SetupSetting.RearWing);
        int suspension = Clicks(SetupSetting.Suspension);
        int ride = Clicks(SetupSetting.RideHeight);
        int gearing = Clicks(SetupSetting.Gearing);
        int bias = Clicks(SetupSetting.BrakeBias);
        int pressure = Clicks(SetupSetting.TyrePressure);
        int balance = Clicks(SetupSetting.RearWing) - Clicks(SetupSetting.FrontWing);

        double straight = -wing + 0.6 * gearing + 0.3 * pressure;
        double slow = 0.3 * wing - 0.5 * suspension + 0.3 * ride - 0.6 * gearing - 0.4 * bias - 0.3 * pressure;
        double fast = wing + 0.4 * suspension - 0.5 * ride;
        double braking = 0.3 * wing + 0.2 * ride + 0.4 * bias;
        (double straightShare, double slowShare, double fastShare, double brakingShare) = circuit.LapMix();
        double lap = straight * straightShare + slow * slowShare + fast * fastShare + braking * brakingShare;
        return new SetupEffect(
            straight - lap,
            slow - lap,
            fast - lap,
            braking - lap,
            3 * straight,
            -2 * wing + 1.5 * suspension + 2 * pressure,
            -0.5 * wing + 0.15 * suspension - 0.15 * ride + 0.1 * pressure,
            -0.5 * gearing,
            balance <= -2 ? CornerBalance.RearSlides : balance >= 2 ? CornerBalance.FrontPushes : CornerBalance.Neutral);
    }

    /// <summary>Pace points the car loses everywhere because the setup does not suit the driver.</summary>
    public static double Misfit(CarSetup setup, CarSetup best) => MisfitPerClick * CarSetup.Settings.Sum(setting =>
        Math.Max(0, Math.Abs(setup[setting] - best[setting]) - FreeClicks));

    /// <summary>Percent more tyre wear from wings out of step with each other: the car slides, for nothing in return.</summary>
    public static int SlideWear(CarSetup setup, CarSetup best) =>
        Math.Abs(setup.RearWing - best.RearWing - (setup.FrontWing - best.FrontWing));

    public static string NameOf(SetupSetting setting) => setting switch
    {
        SetupSetting.FrontWing => "Front wing",
        SetupSetting.RearWing => "Rear wing",
        SetupSetting.RideHeight => "Ride height",
        SetupSetting.BrakeBias => "Brake bias",
        SetupSetting.TyrePressure => "Tyre pressure",
        _ => setting.ToString()
    };

    /// <summary>A setting the way the garage says it: "firm 8", "28 mm", "56.5% F".</summary>
    public static string ValueOf(SetupSetting setting, int click) => setting switch
    {
        SetupSetting.Suspension => $"{SuspensionBand(click)} {click}",
        SetupSetting.RideHeight => $"{24 + click} mm",
        SetupSetting.Gearing => $"{GearingBand(click)} {click}",
        SetupSetting.BrakeBias => string.Create(CultureInfo.InvariantCulture, $"{52.5 + click * 0.5:0.0}% F"),
        SetupSetting.TyrePressure => string.Create(CultureInfo.InvariantCulture, $"{21.8 + click * 0.2:0.0} psi"),
        _ => $"{click}"
    };

    public static string SuspensionBand(int click) => click <= 3 ? "soft" : click <= 6 ? "medium" : "firm";

    public static string GearingBand(int click) => click <= 3 ? "short" : click <= 6 ? "medium" : "long";

    /// <summary>A setup's effect on a car on track, or null for an entry without one.</summary>
    internal static SetupTrim? TrimOf(RaceEntry entry, CircuitProfile circuit)
    {
        if (entry.Setup is not CarSetup setup)
        {
            return null;
        }

        CarSetup best = Best(circuit, entry.DriverName ?? entry.TeamName);
        SetupEffect effect = Effect(setup, best, circuit);
        double everywhere = effect.WearPercent * PacePerWearPercent - Misfit(setup, best);
        return new SetupTrim(
            circuit.Sectors.Select(sector => everywhere +
                sector.StraightWeight * effect.Straight +
                sector.SlowWeight * effect.Slow +
                sector.FastWeight * effect.Fast +
                sector.BrakingWeight * effect.Braking).ToArray(),
            effect.StraightSpeed,
            Math.Max(0.5, 1 + (effect.WearPercent + SlideWear(setup, best)) / 100),
            effect.WetSeconds,
            1 + effect.FuelPercent / 100);
    }

    /// <summary>
    /// A fixed whole number from -<paramref name="reach"/> to <paramref name="reach"/>
    /// for a name: the same every time, with no dice of the career used.
    /// </summary>
    internal static int Taste(string name, string about, SetupSetting setting, int reach)
    {
        if (reach <= 0)
        {
            return 0;
        }

        ulong hash = 14695981039346656037UL;
        foreach (char letter in $"{name}|{about}|{(int)setting}")
        {
            hash = unchecked((hash ^ letter) * 1099511628211UL);
        }

        return new SeededRandom(hash).NextInt(-reach, reach + 1);
    }
}

/// <summary>A setup worked out for one circuit, ready for the lap model.</summary>
/// <param name="SectorPace">Pace points in each sector.</param>
internal sealed record SetupTrim(
    IReadOnlyList<double> SectorPace,
    double StraightSpeed,
    double WearScale,
    double WetSeconds,
    double FuelScale);
