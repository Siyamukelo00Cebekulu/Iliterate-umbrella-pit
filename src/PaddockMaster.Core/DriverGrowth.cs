namespace PaddockMaster.Core;

/// <summary>One of your drivers' pace after a race; round 0 is the start of the season or the day they joined.</summary>
public sealed record PacePoint(Guid DriverId, int Season, int Round, double Pace);

/// <summary>What one race adds to a driver's pace, and where it comes from. Negative for a driver past their best.</summary>
public sealed record GrowthStep(double Natural, double Engineer, double Coaching)
{
    public double Total => Natural + Engineer + Coaching;
}

/// <summary>
/// How drivers grow and fade. Everyone has an age and a hidden peak; scouts
/// only see a range around it. Up to 29 a driver closes a share of the gap to
/// the peak every season, quickest when young; from 34 pace is lost. A driver
/// with no age (0) never changes.
/// </summary>
public static class DriverGrowthRules
{
    /// <summary>What a driver without a seat still learns, as a share of what racing teaches.</summary>
    public const double WithoutSeat = 0.2;

    /// <summary>How much more a race teaches while the race engineer coaches.</summary>
    public const double Coaching = 0.25;

    /// <summary>The narrowest range scouts can give: the exact peak stays hidden.</summary>
    public const int NarrowestRange = 3;

    /// <summary>A driver racing for you shows the scouts a point more after this many races.</summary>
    public const int RacesPerPointSeen = 3;

    public const int MinimumPace = 35;

    /// <summary>The age from which pace is lost.</summary>
    public const int DeclineAge = 34;

    /// <summary>The oldest driver the market counts as a rookie.</summary>
    public const int RookieAge = 20;

    private const int MaximumPeak = 96;

    /// <summary>The share of the gap to the peak closed in a full season at an average engineer.</summary>
    public static double SeasonShare(int age) => age switch
    {
        <= 0 => 0,
        <= 21 => 0.40,
        <= 24 => 0.32,
        <= 27 => 0.22,
        <= 29 => 0.12,
        _ => 0
    };

    /// <summary>The pace lost in a full season.</summary>
    public static double SeasonLoss(int age) => age switch
    {
        < DeclineAge => 0,
        <= 35 => 0.7,
        <= 37 => 1.8,
        _ => 3.5
    };

    /// <summary>A driver's pace with the part of a point they have gained since it last went up.</summary>
    public static double Exact(Driver driver) => driver.Pace + driver.PaceFraction;

    /// <summary>
    /// What one race does to a driver. <paramref name="peak"/> is the real
    /// limit in the game's own sums, or the scouts' guess in a forecast.
    /// </summary>
    /// <param name="engineerRating">The race engineer's rating; null without a seat.</param>
    public static GrowthStep Step(int age, double pace, double peak, int? engineerRating, bool coached, int learning = 0)
    {
        double loss = SeasonLoss(age);
        if (loss > 0)
        {
            return new GrowthStep(-loss / SeasonEngine.EventCount, 0, 0);
        }

        double room = Math.Max(0, peak - pace);
        double race = room * (1 - Math.Pow(1 - SeasonShare(age), 1d / SeasonEngine.EventCount));
        if (engineerRating is not int rating)
        {
            return new GrowthStep(race * WithoutSeat, 0, 0);
        }

        double engineer = race * EngineerShare(rating, learning);
        return new GrowthStep(race, engineer, coached ? (race + engineer) * Coaching : 0);
    }

    /// <summary>What a race engineer adds to a driver's growth: a percent for each point over 60, and how well the driver learns.</summary>
    public static double EngineerShare(int rating, int learning = 0) => Math.Max(-0.5, (rating - 60 + learning) / 100d);

    /// <summary>The driver after one race.</summary>
    public static Driver AfterRace(Driver driver, int? engineerRating, bool coached)
    {
        if (driver.Age <= 0)
        {
            return driver;
        }

        GrowthStep step = Step(
            driver.Age, Exact(driver), driver.Peak, engineerRating, coached, DriverCharacter.Of(driver.Id).Learning);
        if (step.Total == 0)
        {
            return driver;
        }

        double exact = Math.Max(MinimumPace, Math.Round(Exact(driver) + step.Total, 4));
        if (step.Total > 0)
        {
            exact = Math.Min(driver.Peak, exact);
        }

        int pace = (int)Math.Floor(exact);
        Driver after = driver with { Pace = pace, PaceFraction = Math.Round(exact - pace, 4) };
        return SeasonLoss(driver.Age) > 0 ? AtPeak(after) : WithRange(after, driver.Potential);
    }

    /// <summary>A year older. At 30 whatever room was left is gone.</summary>
    public static Driver Older(Driver driver)
    {
        if (driver.Age <= 0)
        {
            return driver;
        }

        Driver older = driver with { Age = driver.Age + 1 };
        return SeasonShare(older.Age) == 0 ? AtPeak(older) : older;
    }

    /// <summary>The scouts' range closes in by <paramref name="points"/>, always with the real peak inside it.</summary>
    public static Driver Narrow(Driver driver, int points, int narrowest = NarrowestRange)
    {
        (int minimum, int maximum) = (driver.Potential.Minimum, driver.Potential.Maximum);
        while (driver.Peak > 0 && points-- > 0 && maximum - minimum > narrowest)
        {
            if (driver.Peak - minimum > maximum - driver.Peak)
            {
                minimum++;
            }
            else
            {
                maximum--;
            }
        }

        return driver with { Potential = new PotentialRange(minimum, maximum) };
    }

    /// <summary>
    /// Gives a new driver an age, a peak and the scouts' range, from a hash of
    /// who they are, so the career's random draws are not disturbed.
    /// </summary>
    public static Driver WithFuture(Driver driver)
    {
        var random = new SeededRandom(StaffRules.StableHash($"future:{driver.Id}:{driver.Name}"));
        int age = random.NextInt(19, 36);
        (int least, int most, int spread) = age switch
        {
            <= 21 => (5, 16, 14),
            <= 24 => (3, 11, 9),
            <= 27 => (1, 7, 5),
            <= 29 => (0, 3, 2),
            _ => (0, 0, 0)
        };
        return Future(driver, age, driver.Pace + random.NextInt(least, most + 1), spread, random);
    }

    /// <summary>A rookie for the market: 18 to 20, slow today, with a limit nobody can be sure of.</summary>
    public static Driver Rookie(SeededRandom random, string name)
    {
        int pace = random.NextInt(54, 67);
        var driver = new Driver(random.NextGuid(), name, pace, new PotentialRange(pace, pace));
        return Future(driver, random.NextInt(18, RookieAge + 1), pace + random.NextInt(8, 29), 16, random);
    }

    /// <summary>The chance in a hundred that a driver without a contract stops racing over the winter.</summary>
    public static int RetirementChance(int age) => age switch
    {
        < DeclineAge => 0,
        34 => 10,
        35 => 25,
        36 => 45,
        37 => 65,
        38 => 85,
        _ => 100
    };

    private static Driver Future(Driver driver, int age, int peak, int spread, SeededRandom random)
    {
        peak = Math.Clamp(peak, driver.Pace, Math.Max(driver.Pace, MaximumPeak));
        int under = random.NextInt(0, spread + 1);
        return WithRange(
            driver with { Age = age, Peak = peak },
            new PotentialRange(peak - under, Math.Min(99, peak + spread - under)));
    }

    private static Driver AtPeak(Driver driver) =>
        driver with { Peak = driver.Pace, Potential = new PotentialRange(driver.Pace, driver.Pace) };

    /// <summary>Nobody is thought to end up slower than they are now.</summary>
    private static Driver WithRange(Driver driver, PotentialRange range) => driver with
    {
        Potential = new PotentialRange(Math.Max(driver.Pace, range.Minimum), Math.Max(driver.Pace, range.Maximum))
    };
}

/// <summary>
/// What a driver is like to deal with, fixed for life by a hash of their id.
/// It is hidden until they are asked in an interview.
/// </summary>
/// <param name="WantsFirstSeat">Leaves after a season in the second car, whatever the contract says.</param>
/// <param name="Learning">How much better or worse than most they learn from an engineer, in percent.</param>
/// <param name="Loyal">Would not be tempted by a better team. Words only.</param>
public sealed record DriverCharacter(bool WantsFirstSeat, int Learning, bool Loyal, int LongestDeal)
{
    public static DriverCharacter Of(Guid driverId)
    {
        int hash = StaffRules.StableHash($"character:{driverId}");
        return new DriverCharacter(hash % 4 == 0, hash / 4 % 21 - 10, hash / 84 % 2 == 0, hash / 168 % 3 == 0 ? 2 : 3);
    }

    /// <summary>The longest deal a driver signs at this age.</summary>
    public int LongestDealAt(int age) => age >= 35 ? 1 : age >= 32 ? Math.Min(2, LongestDeal) : LongestDeal;
}
