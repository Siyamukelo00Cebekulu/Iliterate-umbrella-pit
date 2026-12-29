namespace PaddockMaster.Core;

/// <summary>A set of tyres and how many laps of wear it already has.</summary>
public sealed record TyreSet(TyreCompound Compound, double Laps)
{
    public bool Fresh => Laps <= 0;
}

/// <summary>
/// One of the player's cars over a race weekend: its setup and its tyre sets.
/// <paramref name="Areas"/> is the setup found for each part, in
/// <see cref="SetupRules.Areas"/> order; null before a session is run.
/// <paramref name="Dialled"/> is the setup the player chose; null leaves it to the crew.
/// <paramref name="Strategy"/> is the race plan chosen once the grid is set.
/// </summary>
public sealed record CarWeekend(
    string DriverName,
    int Setup,
    IReadOnlyList<TyreSet> Tyres,
    IReadOnlyList<double>? Areas = null,
    CarSetup? Dialled = null,
    CarStrategy? Strategy = null);

/// <summary>What practice taught the team about a compound at this circuit.</summary>
public sealed record TyreReading(TyreCompound Compound, double PaceDelta, int? LapsOfLife);

/// <summary>A place on the race grid decided by qualifying.</summary>
public sealed record GridSlot(int Position, string TeamName, string? DriverName, double? BestLap, SessionPart KnockedOutIn);

/// <summary>
/// The player's weekend so far: per-car setup and tyre sets, what practice
/// learned, and the grid once qualifying is done.
/// </summary>
public sealed record WeekendState(
    IReadOnlyList<CarWeekend> Cars,
    bool PracticeDone = false,
    IReadOnlyList<TyreReading>? Readings = null,
    IReadOnlyList<GridSlot>? Grid = null);

public static class WeekendRules
{
    /// <summary>Fresh sets each car gets for the weekend.</summary>
    public static IReadOnlyList<(TyreCompound Compound, int Sets)> Allocation { get; } = new[]
    {
        (TyreCompound.Soft, 4),
        (TyreCompound.Medium, 2),
        (TyreCompound.Hard, 2),
        (TyreCompound.Intermediate, 3),
        (TyreCompound.Wet, 2)
    };

    public const int MaximumSetup = 100;

    public static WeekendState NewWeekend(IEnumerable<string> driverNames) => new(
        driverNames.Select(name => new CarWeekend(name, 0, NewTyres())).ToArray());

    public static IReadOnlyList<TyreSet> NewTyres() => Allocation
        .SelectMany(item => Enumerable.Repeat(new TyreSet(item.Compound, 0), item.Sets))
        .ToArray();

    /// <summary>Race pace bonus from setup: 0 at 0%, 5 at 100%.</summary>
    public static int SetupBonus(int setup) =>
        (int)Math.Round(Math.Clamp(setup, 0, MaximumSetup) / 20d, MidpointRounding.AwayFromZero);

    /// <summary>
    /// Setup points one practice lap earns. The car's race engineer decides
    /// how much each lap teaches: 10 at an average 60, more for a good one.
    /// </summary>
    public static int SetupGain(Team team, int car)
    {
        int rating = StaffRules.RatingOf(team, StaffRules.RaceEngineer, car);
        return Math.Clamp(10 + (int)Math.Round((rating - 60) / 10d * 2, MidpointRounding.AwayFromZero), 3, 18);
    }

    public static int FreshSets(CarWeekend car, TyreCompound compound) =>
        car.Tyres.Count(set => set.Compound == compound && set.Fresh);

    /// <summary>The weekend for this event, started if the player has not run a session yet.</summary>
    public static WeekendState For(SeasonEvent seasonEvent, Team team) =>
        seasonEvent.Weekend ?? NewWeekend(team.Drivers.Take(2).Select(driver => driver.Name));
}
