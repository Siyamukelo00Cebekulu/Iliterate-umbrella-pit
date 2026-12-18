using System.Text.Json.Serialization;

namespace PaddockMaster.Core;

/// <summary>What the board makes of a season.</summary>
public enum BoardVerdict
{
    /// <summary>The constructors target was met.</summary>
    Pleased,

    /// <summary>The target was missed once: no sponsor bonus, and a second miss in a row ends the career.</summary>
    Warning,

    /// <summary>The target was missed two seasons in a row: the career is over.</summary>
    Sacked,

    /// <summary>The team ended the season with no money: the career is over.</summary>
    Bankrupt
}

/// <summary>
/// The board's review of a season, made after its last race. The sponsor
/// bonus is already paid by then; the funding is paid when the next season
/// starts.
/// </summary>
public sealed record SeasonReview(
    int Season,
    int ConstructorsPosition,
    int ConstructorsTarget,
    int Points,
    int Wins,
    int BestDriverPosition,
    string? BestDriverName,
    int DriverObjective,
    string ConstructorsChampion,
    string DriversChampion,
    string DriversChampionTeam,
    int SponsorBonus,
    int Balance,
    BoardVerdict Verdict,
    int NextConstructorsTarget,
    int NextSeasonFunding)
{
    [JsonIgnore]
    public bool TargetMet => ConstructorsPosition > 0 && ConstructorsPosition <= ConstructorsTarget;

    [JsonIgnore]
    public bool DriverObjectiveMet => BestDriverPosition > 0 && BestDriverPosition <= DriverObjective;

    [JsonIgnore]
    public bool CareerOver => Verdict is BoardVerdict.Sacked or BoardVerdict.Bankrupt;
}

/// <summary>
/// The rules that run a career across seasons: the board's targets, the money
/// between seasons, how much of a car's development carries over, contracts
/// and how rival teams rise and fall.
/// </summary>
public static class CareerRules
{
    /// <summary>The longest deal a driver signs, counting the current season.</summary>
    public const int MaxContractSeasons = 3;

    /// <summary>Share of a season's part development that goes into next year's car.</summary>
    public const double CarryOver = 0.5;

    /// <summary>The constructors target of a first season.</summary>
    public const int FirstSeasonTarget = 6;

    /// <summary>Sponsor bonus for meeting the board's target.</summary>
    public const int TargetBonus = 1_000_000;

    /// <summary>Extra sponsor bonus for each place better than the target.</summary>
    public const int BonusPerPlace = 250_000;

    /// <summary>Season funding for the champions; each place lower gets <see cref="FundingStep"/> less.</summary>
    public const int ChampionFunding = 5_000_000;

    public const int FundingStep = 250_000;

    public const int MinimumFunding = 2_000_000;

    /// <summary>Where rival teams' cars drift back towards over the years.</summary>
    public const int RivalCentre = 70;

    /// <summary>
    /// The seed for a season's calendar. The first season keeps the career's
    /// own seed, so a one-season career plays exactly as before.
    /// </summary>
    public static int SeasonSeed(int careerSeed, int season) =>
        season <= 1 ? careerSeed : unchecked(careerSeed + (season - 1) * 1_000_003);

    /// <summary>
    /// Next season's constructors target: one place better than this season,
    /// except that a top-three team is asked to hold its place.
    /// </summary>
    public static int NextTarget(int position, int teams)
    {
        int target = position > 3 ? position - 1 : position;
        return Math.Clamp(target, 1, Math.Max(1, teams - 1));
    }

    /// <summary>The best-driver objective that goes with a constructors target (P6 asks for a top-8 driver).</summary>
    public static int DriverObjective(int constructorsTarget) => constructorsTarget + 2;

    /// <summary>The sponsors' end-of-season bonus: nothing when the target is missed.</summary>
    public static int SponsorBonus(int position, int target)
    {
        if (position < 1 || position > target)
        {
            return 0;
        }

        return TargetBonus + (target - position) * BonusPerPlace;
    }

    /// <summary>Money from sponsors and commercial rights for the coming season, by last season's constructors place.</summary>
    public static int SeasonFunding(int position)
    {
        return Math.Max(MinimumFunding, ChampionFunding - (Math.Max(1, position) - 1) * FundingStep);
    }

    public static BoardVerdict Verdict(bool targetMet, bool missedLastSeason, bool bankrupt)
    {
        if (bankrupt)
        {
            return BoardVerdict.Bankrupt;
        }

        if (targetMet)
        {
            return BoardVerdict.Pleased;
        }

        return missedLastSeason ? BoardVerdict.Sacked : BoardVerdict.Warning;
    }

    /// <summary>
    /// How many seasons a driver's first deal runs: one to three, fixed by
    /// the name so a career's random draws are not disturbed.
    /// </summary>
    public static int InitialContractSeasons(string driverName) => 1 + StableHash(driverName) % MaxContractSeasons;

    /// <summary>
    /// The car the team starts next season with: the base car plus half of
    /// what this season's fitted parts added. Wear is not development, so it
    /// is left out.
    /// </summary>
    public static CarAttributes CarriedOver(Team team)
    {
        Dictionary<CarAttribute, int> gains = CarAttributes.All.ToDictionary(attribute => attribute, _ => 0);
        foreach (FittedPart part in CarDevelopment.PartsOf(team))
        {
            foreach ((CarAttribute attribute, int delta) in CarDevelopment.Spec(part.Part, part.Spec).Deltas)
            {
                gains[attribute] += delta;
            }
        }

        Dictionary<CarAttribute, int> values = team.Car.Attributes.ToDictionary();
        foreach ((CarAttribute attribute, int gain) in gains)
        {
            values[attribute] += (int)Math.Round(gain * CarryOver, MidpointRounding.ToEven);
        }

        return CarAttributes.FromValues(values);
    }

    /// <summary>
    /// How far a rival's car moves over the winter: a random step of up to
    /// three points either way, plus a fifth of the way back towards
    /// <see cref="RivalCentre"/>, so teams rise and fall but stay in range.
    /// </summary>
    public static int RivalDrift(CarAttributes car, SeededRandom random)
    {
        double average = CarAttributes.All.Average(attribute => car[attribute]);
        int pull = (int)Math.Round((RivalCentre - average) * 0.2, MidpointRounding.AwayFromZero);
        return random.NextInt(-3, 4) + pull;
    }

    /// <summary>Moves every attribute of a car by <paramref name="delta"/>.</summary>
    public static CarAttributes Shift(CarAttributes car, int delta)
    {
        return CarAttributes.FromValues(CarAttributes.All.ToDictionary(attribute => attribute, attribute => car[attribute] + delta));
    }

    /// <summary>"1 season", "2 seasons".</summary>
    public static string Seasons(int count) => count == 1 ? "1 season" : $"{count} seasons";

    /// <summary>The car's overall level: the average of its twelve attributes.</summary>
    public static int Average(CarAttributes car) =>
        (int)Math.Round(CarAttributes.All.Average(attribute => car[attribute]), MidpointRounding.AwayFromZero);

    private static int StableHash(string text)
    {
        int hash = 17;
        foreach (char character in text)
        {
            hash = unchecked((hash * 31) + character);
        }

        return hash & int.MaxValue;
    }
}
