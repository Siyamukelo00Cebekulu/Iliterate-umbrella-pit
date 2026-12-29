namespace PaddockMaster.Core;

/// <summary>
/// One timing sector. <see cref="Share"/> is its part of the lap time; the
/// four weights say how much of it is straights, slow corners, fast corners
/// and braking zones (they are normalised, so only their ratio matters).
/// </summary>
public sealed record CircuitSector(
    string Name,
    double Share,
    double Straight,
    double Slow,
    double Fast,
    double Braking)
{
    private double Total => Math.Max(0.0001, Straight + Slow + Fast + Braking);

    public double StraightWeight => Straight / Total;
    public double SlowWeight => Slow / Total;
    public double FastWeight => Fast / Total;
    public double BrakingWeight => Braking / Total;
}

/// <summary>
/// What a circuit asks of a car. Multipliers are 1.0 for an average track:
/// above 1 means harder on tyres, thirstier, hotter or easier to pass on.
/// </summary>
public sealed record CircuitProfile(
    IReadOnlyList<CircuitSector> Sectors,
    double LengthKm,
    double TyreStress,
    double FuelDemand,
    double Heat,
    double OvertakingEase,
    double RainChance,
    string Traits)
{
    /// <summary>A balanced track used for demo races and unknown circuits.</summary>
    public static CircuitProfile Neutral { get; } = new(
        new[]
        {
            new CircuitSector("Sector 1", 0.30, 1, 1, 1, 1),
            new CircuitSector("Sector 2", 0.42, 1, 1, 1, 1),
            new CircuitSector("Sector 3", 0.28, 1, 1, 1, 1)
        },
        5.0,
        1.0,
        1.0,
        1.0,
        1.0,
        0.2,
        "Balanced test track");

    public double SectorDistanceKm(int sectorIndex)
    {
        double totalShare = Sectors.Sum(sector => sector.Share);
        return LengthKm * Sectors[sectorIndex].Share / totalShare;
    }

    /// <summary>Lap-weighted share of each demand, used for summaries.</summary>
    public (double Straight, double Slow, double Fast, double Braking) LapMix()
    {
        double totalShare = Sectors.Sum(sector => sector.Share);
        return (
            Sectors.Sum(sector => sector.Share * sector.StraightWeight) / totalShare,
            Sectors.Sum(sector => sector.Share * sector.SlowWeight) / totalShare,
            Sectors.Sum(sector => sector.Share * sector.FastWeight) / totalShare,
            Sectors.Sum(sector => sector.Share * sector.BrakingWeight) / totalShare);
    }

    /// <summary>
    /// What the track asks for on a 0-100 scale. The four kinds of road share
    /// the lap, so the biggest of them is 90; the rest are 50 at an average track.
    /// </summary>
    public CircuitDemands Demands()
    {
        (double straight, double slow, double fast, double braking) = LapMix();
        double top = Math.Max(0.0001, Math.Max(Math.Max(straight, slow), Math.Max(fast, braking)));
        int Share(double value) => (int)Math.Round(value / top * 90);
        static int Multiplier(double value) => (int)Math.Round(Math.Clamp(value - 0.5, 0, 1) * 100);
        return new CircuitDemands(
            Share(straight),
            Share(fast),
            Share(slow),
            Share(braking),
            Multiplier(TyreStress),
            Multiplier(FuelDemand),
            Multiplier(Heat),
            Multiplier(OvertakingEase));
    }

    /// <summary>The car attributes that gain the most lap time here, best first.</summary>
    public IReadOnlyList<CarAttribute> KeyAttributes(int count = 3)
    {
        (double straight, double slow, double fast, double braking) = LapMix();
        var weights = new Dictionary<CarAttribute, double>();
        void Add(CarAttribute attribute, double weight) =>
            weights[attribute] = weights.GetValueOrDefault(attribute) + weight;

        foreach ((CarAttribute attribute, double weight) in CarPerformance.StraightWeights)
        {
            Add(attribute, straight * weight);
        }

        foreach ((CarAttribute attribute, double weight) in CarPerformance.SlowWeights)
        {
            Add(attribute, slow * weight);
        }

        foreach ((CarAttribute attribute, double weight) in CarPerformance.FastWeights)
        {
            Add(attribute, fast * weight);
        }

        foreach ((CarAttribute attribute, double weight) in CarPerformance.BrakingWeights)
        {
            Add(attribute, braking * weight);
        }

        Add(CarAttribute.TyreManagement, Math.Max(0, TyreStress - 1) * 0.6);
        Add(CarAttribute.FuelEfficiency, Math.Max(0, FuelDemand - 1) * 0.6);
        Add(CarAttribute.Cooling, Math.Max(0, Heat - 1) * 0.6);

        return weights
            .OrderByDescending(pair => pair.Value)
            .ThenBy(pair => pair.Key)
            .Take(count)
            .Select(pair => pair.Key)
            .ToArray();
    }
}

/// <summary>How the twelve attributes turn into speed in each kind of track section.</summary>
public static class CarPerformance
{
    public static IReadOnlyList<(CarAttribute Attribute, double Weight)> StraightWeights { get; } = new[]
    {
        (CarAttribute.EnginePower, 0.45),
        (CarAttribute.DragEfficiency, 0.35),
        (CarAttribute.EnergyRecovery, 0.20)
    };

    public static IReadOnlyList<(CarAttribute Attribute, double Weight)> SlowWeights { get; } = new[]
    {
        (CarAttribute.LowSpeedHandling, 0.50),
        (CarAttribute.MechanicalGrip, 0.50)
    };

    public static IReadOnlyList<(CarAttribute Attribute, double Weight)> FastWeights { get; } = new[]
    {
        (CarAttribute.HighSpeedHandling, 0.60),
        (CarAttribute.Downforce, 0.40)
    };

    public static IReadOnlyList<(CarAttribute Attribute, double Weight)> BrakingWeights { get; } = new[]
    {
        (CarAttribute.Braking, 0.70),
        (CarAttribute.MechanicalGrip, 0.30)
    };

    public static double StraightScore(CarAttributes car) => Score(car, StraightWeights);
    public static double SlowScore(CarAttributes car) => Score(car, SlowWeights);
    public static double FastScore(CarAttributes car) => Score(car, FastWeights);
    public static double BrakingScore(CarAttributes car) => Score(car, BrakingWeights);

    /// <summary>The car's 0-100 performance through one sector.</summary>
    public static double SectorScore(CarAttributes car, CircuitSector sector)
    {
        return sector.StraightWeight * StraightScore(car) +
            sector.SlowWeight * SlowScore(car) +
            sector.FastWeight * FastScore(car) +
            sector.BrakingWeight * BrakingScore(car);
    }

    /// <summary>The car's 0-100 performance over a whole lap of the circuit.</summary>
    public static double LapScore(CarAttributes car, CircuitProfile circuit)
    {
        double totalShare = circuit.Sectors.Sum(sector => sector.Share);
        return circuit.Sectors.Sum(sector => sector.Share * SectorScore(car, sector)) / totalShare;
    }

    private static double Score(
        CarAttributes car,
        IReadOnlyList<(CarAttribute Attribute, double Weight)> weights)
    {
        return weights.Sum(item => car[item.Attribute] * item.Weight);
    }
}
