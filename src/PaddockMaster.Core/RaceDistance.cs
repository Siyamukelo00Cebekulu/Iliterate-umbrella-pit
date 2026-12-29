namespace PaddockMaster.Core;

/// <summary>How much of a circuit's official distance the season's races run.</summary>
public enum RaceLength
{
    /// <summary>Twenty laps everywhere, as every race was before circuits had their own distance.</summary>
    Short,

    /// <summary>Half the official laps.</summary>
    Half,

    /// <summary>The official laps.</summary>
    Full
}

/// <summary>
/// How fast a race uses up tyres, fuel and cars a lap, against the classic
/// 20-lap race. A race of one length uses about the same tyres and fuel at
/// every circuit, however many laps that takes: a short race just lasts on a
/// tank, and half and full distance need a stop.
/// </summary>
public sealed record RaceRates(double TyreWear, double Fuel, double Breakdowns, double Crashes)
{
    public static RaceRates Standard { get; } = new(1, 1, 1, 1);

    /// <summary>The most a circuit's lap count moves its wear and fuel a lap from the usual circuit's.</summary>
    private const double LeastPerLap = 0.7;
    private const double MostPerLap = 1.4;

    /// <summary>What a race of <paramref name="length"/> over <paramref name="laps"/> laps uses up a lap.</summary>
    public static RaceRates For(RaceLength length, int laps)
    {
        // Tyres and fuel are for the usual number of laps, which a circuit's own count then scales.
        (int usual, RaceRates rates) = length switch
        {
            RaceLength.Half => (28, new RaceRates(1.25, 1.7, 0.75, 0.75)),
            RaceLength.Full => (56, new RaceRates(0.72, 0.95, 0.4, 0.4)),
            _ => (20, new RaceRates(1, 1.5, 1, 1))
        };
        double perLap = Math.Clamp(usual / (double)Math.Max(1, laps), LeastPerLap, MostPerLap);
        return rates with { TyreWear = rates.TyreWear * perLap, Fuel = rates.Fuel * perLap };
    }
}
