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
/// How fast a race uses up tyres, fuel and cars, against a 20-lap race.
/// Longer races wear them more slowly a lap, so a full distance is decided by
/// about two stops and three retirements instead of four and six.
/// </summary>
public sealed record RaceRates(double TyreWear, double Fuel, double Breakdowns, double Crashes)
{
    public static RaceRates Standard { get; } = new(1, 1, 1, 1);

    private static readonly RaceRates HalfDistance = new(1, 0.7, 0.75, 0.75);
    private static readonly RaceRates FullDistance = new(0.7, 0.34, 0.4, 0.4);

    public static RaceRates For(RaceLength length) => length switch
    {
        RaceLength.Half => HalfDistance,
        RaceLength.Full => FullDistance,
        _ => Standard
    };
}
