namespace PaddockMaster.Core;

public sealed record RndComparisonResult(
    int BeforeWins,
    int AfterWins,
    int Races,
    double BeforeWinRate,
    double AfterWinRate);

public sealed class RndHarnessComparison
{
    public RndComparisonResult Compare(int races)
    {
        int beforeWins = 0;
        int afterWins = 0;

        for (int seed = 1; seed <= races; seed++)
        {
            RaceEntry beforeEntry = CreateEntry(seed, new RdAllocation(0, 0, 0));
            RaceEntry afterEntry = CreateEntry(seed, new RdAllocation(100, 0, 0));

            var beforeRace = new RaceSimulation(
                CreateGrid(seed, beforeEntry),
                20,
                seed);
            beforeRace.RunToEnd();
            if (beforeRace.GetResults()[0].TeamName == beforeEntry.TeamName)
            {
                beforeWins++;
            }

            var afterRace = new RaceSimulation(
                CreateGrid(seed, afterEntry),
                20,
                seed);
            afterRace.RunToEnd();
            if (afterRace.GetResults()[0].TeamName == afterEntry.TeamName)
            {
                afterWins++;
            }
        }

        return new RndComparisonResult(
            beforeWins,
            afterWins,
            races,
            beforeWins / (double)races,
            afterWins / (double)races);
    }

    private static RaceEntry CreateEntry(int seed, RdAllocation allocation)
    {
        var team = new Team(
            Guid.Empty,
            "R&D Team",
            10_000_000,
            new[]
            {
                new Driver(Guid.Empty, "Test Driver", 75, new PotentialRange(75, 75))
            },
            Array.Empty<Staff>(),
            Car.FromLegacy(65, 65, 80),
            Array.Empty<Facility>(),
            allocation);
        return PlayerRaceEntryBuilder.Build(team);
    }

    private static IReadOnlyList<RaceEntry> CreateGrid(int seed, RaceEntry playerEntry)
    {
        IReadOnlyList<RaceEntry> grid = HarnessRaceEntryBuilder.CreateBalancedGrid(seed);
        var copy = grid.ToList();
        copy[0] = playerEntry;
        return copy;
    }
}
