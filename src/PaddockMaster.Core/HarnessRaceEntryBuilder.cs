namespace PaddockMaster.Core;

public static class HarnessRaceEntryBuilder
{
    public static IReadOnlyList<RaceEntry> CreateBalancedGrid(int seed)
    {
        var random = new SeededRandom(seed);
        var entries = new List<RaceEntry>(20);
        for (int index = 0; index < 20; index++)
        {
            int rating = index == 0
                ? 90
                : random.NextInt(55, 82);
            entries.Add(new RaceEntry(
                $"Team {index + 1}",
                rating,
                rating,
                random.NextInt(65, 96),
                index == 0 ? 90 : random.NextInt(55, 82)));
        }

        return entries;
    }
}
