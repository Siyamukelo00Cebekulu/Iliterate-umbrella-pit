using System.Text.Json.Serialization;

namespace PaddockMaster.Core;

/// <summary>The twelve measurable qualities of a car, each with one main race effect.</summary>
public enum CarAttribute
{
    EnginePower,
    Downforce,
    DragEfficiency,
    MechanicalGrip,
    LowSpeedHandling,
    HighSpeedHandling,
    Braking,
    TyreManagement,
    FuelEfficiency,
    EnergyRecovery,
    Cooling,
    Reliability
}

/// <summary>
/// Groups of attributes that today's levers (facilities, R&amp;D split, practice,
/// component upgrades) act on together.
/// </summary>
public enum CarFamily
{
    Power,
    Aero,
    Chassis,
    Reliability
}

/// <summary>A car's twelve attributes, each 0-100. Higher is always better.</summary>
public sealed record CarAttributes(
    int EnginePower,
    int Downforce,
    int DragEfficiency,
    int MechanicalGrip,
    int LowSpeedHandling,
    int HighSpeedHandling,
    int Braking,
    int TyreManagement,
    int FuelEfficiency,
    int EnergyRecovery,
    int Cooling,
    int Reliability)
{
    public static IReadOnlyList<CarAttribute> All { get; } = Enum.GetValues<CarAttribute>();

    public int this[CarAttribute attribute] => attribute switch
    {
        CarAttribute.EnginePower => EnginePower,
        CarAttribute.Downforce => Downforce,
        CarAttribute.DragEfficiency => DragEfficiency,
        CarAttribute.MechanicalGrip => MechanicalGrip,
        CarAttribute.LowSpeedHandling => LowSpeedHandling,
        CarAttribute.HighSpeedHandling => HighSpeedHandling,
        CarAttribute.Braking => Braking,
        CarAttribute.TyreManagement => TyreManagement,
        CarAttribute.FuelEfficiency => FuelEfficiency,
        CarAttribute.EnergyRecovery => EnergyRecovery,
        CarAttribute.Cooling => Cooling,
        CarAttribute.Reliability => Reliability,
        _ => throw new ArgumentOutOfRangeException(nameof(attribute), attribute, null)
    };

    public static CarAttributes Uniform(int value)
    {
        return FromValues(All.ToDictionary(attribute => attribute, _ => value));
    }

    public static CarAttributes FromValues(IReadOnlyDictionary<CarAttribute, int> values)
    {
        int Get(CarAttribute attribute) =>
            Math.Clamp(values.TryGetValue(attribute, out int value) ? value : 50, 0, 100);
        return new CarAttributes(
            Get(CarAttribute.EnginePower),
            Get(CarAttribute.Downforce),
            Get(CarAttribute.DragEfficiency),
            Get(CarAttribute.MechanicalGrip),
            Get(CarAttribute.LowSpeedHandling),
            Get(CarAttribute.HighSpeedHandling),
            Get(CarAttribute.Braking),
            Get(CarAttribute.TyreManagement),
            Get(CarAttribute.FuelEfficiency),
            Get(CarAttribute.EnergyRecovery),
            Get(CarAttribute.Cooling),
            Get(CarAttribute.Reliability));
    }

    public CarAttributes With(CarAttribute attribute, int value)
    {
        Dictionary<CarAttribute, int> values = ToDictionary();
        values[attribute] = value;
        return FromValues(values);
    }

    /// <summary>Adds <paramref name="delta"/> to every attribute in a family, clamped to 0-100.</summary>
    public CarAttributes AddToFamily(CarFamily family, int delta)
    {
        Dictionary<CarAttribute, int> values = ToDictionary();
        foreach (CarAttribute attribute in InFamily(family))
        {
            values[attribute] += delta;
        }

        return FromValues(values);
    }

    public int FamilyAverage(CarFamily family)
    {
        return (int)Math.Round(
            InFamily(family).Average(attribute => this[attribute]),
            MidpointRounding.AwayFromZero);
    }

    public Dictionary<CarAttribute, int> ToDictionary()
    {
        return All.ToDictionary(attribute => attribute, attribute => this[attribute]);
    }

    public static CarFamily FamilyOf(CarAttribute attribute) => attribute switch
    {
        CarAttribute.EnginePower or CarAttribute.FuelEfficiency or CarAttribute.EnergyRecovery
            => CarFamily.Power,
        CarAttribute.Downforce or CarAttribute.DragEfficiency or CarAttribute.HighSpeedHandling
            => CarFamily.Aero,
        CarAttribute.MechanicalGrip or CarAttribute.LowSpeedHandling or CarAttribute.Braking or
            CarAttribute.TyreManagement => CarFamily.Chassis,
        CarAttribute.Cooling or CarAttribute.Reliability => CarFamily.Reliability,
        _ => throw new ArgumentOutOfRangeException(nameof(attribute), attribute, null)
    };

    public static IEnumerable<CarAttribute> InFamily(CarFamily family)
    {
        return All.Where(attribute => FamilyOf(attribute) == family);
    }

    public static string DisplayName(CarAttribute attribute) => attribute switch
    {
        CarAttribute.EnginePower => "Engine power",
        CarAttribute.Downforce => "Downforce",
        CarAttribute.DragEfficiency => "Drag efficiency",
        CarAttribute.MechanicalGrip => "Mechanical grip",
        CarAttribute.LowSpeedHandling => "Low-speed handling",
        CarAttribute.HighSpeedHandling => "High-speed handling",
        CarAttribute.Braking => "Braking",
        CarAttribute.TyreManagement => "Tyre management",
        CarAttribute.FuelEfficiency => "Fuel efficiency",
        CarAttribute.EnergyRecovery => "Energy recovery",
        CarAttribute.Cooling => "Cooling",
        CarAttribute.Reliability => "Reliability",
        _ => throw new ArgumentOutOfRangeException(nameof(attribute), attribute, null)
    };

    public static string RaceEffect(CarAttribute attribute) => attribute switch
    {
        CarAttribute.EnginePower => "acceleration",
        CarAttribute.Downforce => "cornering grip",
        CarAttribute.DragEfficiency => "top speed",
        CarAttribute.MechanicalGrip => "traction",
        CarAttribute.LowSpeedHandling => "slow corners",
        CarAttribute.HighSpeedHandling => "fast corners",
        CarAttribute.Braking => "braking zones",
        CarAttribute.TyreManagement => "tyre wear",
        CarAttribute.FuelEfficiency => "fuel use",
        CarAttribute.EnergyRecovery => "battery harvesting",
        CarAttribute.Cooling => "heat and failures",
        CarAttribute.Reliability => "failure risk",
        _ => throw new ArgumentOutOfRangeException(nameof(attribute), attribute, null)
    };

    /// <summary>
    /// Builds twelve attributes from the old power/aero/reliability ratings.
    /// Each family starts from its old rating (chassis from the power/aero
    /// average). <paramref name="character"/> (a team name) adds a fixed spread
    /// of up to ±5 to the performance attributes that sums to zero, so cars
    /// differ in strengths without one team getting faster overall.
    /// </summary>
    public static CarAttributes FromLegacy(int power, int aero, int reliability, string? character = null)
    {
        int chassis = (int)Math.Round((power + aero) / 2d, MidpointRounding.AwayFromZero);
        var values = All.ToDictionary(attribute => attribute, attribute => FamilyOf(attribute) switch
        {
            CarFamily.Power => power,
            CarFamily.Aero => aero,
            CarFamily.Chassis => chassis,
            _ => reliability
        });

        if (!string.IsNullOrEmpty(character))
        {
            // Reliability and cooling keep the old rating exactly; only the
            // performance attributes get a character.
            CarAttribute[] performance = All
                .Where(attribute => FamilyOf(attribute) != CarFamily.Reliability)
                .ToArray();
            var random = new SeededRandom(StableHash(character));
            int[] offsets = performance.Select(_ => random.NextInt(-5, 6)).ToArray();
            // Re-centre so the spread never changes the car's overall level.
            int total = offsets.Sum();
            for (int index = 0; total != 0; index = (index + 1) % offsets.Length)
            {
                int step = Math.Sign(total);
                if (Math.Abs(offsets[index] - step) <= 5)
                {
                    offsets[index] -= step;
                    total -= step;
                }
            }

            foreach ((CarAttribute attribute, int offset) in performance.Zip(offsets))
            {
                values[attribute] += offset;
            }
        }

        return FromValues(values);
    }

    private static int StableHash(string text)
    {
        int hash = 17;
        foreach (char character in text)
        {
            hash = unchecked((hash * 31) + character);
        }

        return (hash & int.MaxValue) | 1;
    }
}

/// <summary>A team's car. The twelve attributes are the source of truth.</summary>
public sealed record Car(CarAttributes Attributes)
{
    /// <summary>Power family average (engine, fuel efficiency, energy recovery).</summary>
    [JsonIgnore]
    public int Power => Attributes.FamilyAverage(CarFamily.Power);

    /// <summary>Aero family average (downforce, drag efficiency, high-speed handling).</summary>
    [JsonIgnore]
    public int Aero => Attributes.FamilyAverage(CarFamily.Aero);

    [JsonIgnore]
    public int Chassis => Attributes.FamilyAverage(CarFamily.Chassis);

    [JsonIgnore]
    public int Reliability => Attributes.FamilyAverage(CarFamily.Reliability);

    public static Car FromLegacy(int power, int aero, int reliability, string? character = null)
    {
        return new Car(CarAttributes.FromLegacy(power, aero, reliability, character));
    }
}
