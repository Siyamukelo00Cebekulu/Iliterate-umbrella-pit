namespace PaddockMaster.Core;

public sealed class LeagueGenerator
{
    /// <summary>Ten teams fill the 20-car grid, so every team races every round.</summary>
    public const int TeamCount = 10;

    /// <summary>
    /// AI strength tiers, strongest first, one team in turn from each: a front
    /// group close enough to share wins, a midfield around the player and a
    /// back group that can still score on a good day.
    /// </summary>
    public static IReadOnlyList<(int Minimum, int Maximum)> Tiers { get; } = new[]
    {
        (75, 82),
        (65, 74),
        (56, 64)
    };

    private readonly NamePools _pools;

    public LeagueGenerator(NamePools pools)
    {
        _pools = pools;
    }

    public (League League, ulong RandomState) Generate(
        SeededRandom random,
        string playerTeamName)
    {
        var teams = new List<LeagueTeam>
        {
            new(random.NextGuid(), playerTeamName, 50)
        };

        var availableNames = _pools.Teams
            .Where(name => !string.Equals(
                name,
                playerTeamName,
                StringComparison.Ordinal))
            .ToList();
        while (teams.Count < TeamCount)
        {
            int index = random.NextInt(0, availableNames.Count);
            string name = availableNames[index];
            availableNames.RemoveAt(index);

            // Strength sets a team's car, drivers and staff together. Names
            // are drawn at random, so which team lands in which tier is too.
            (int minimum, int maximum) = Tiers[(teams.Count - 1) % Tiers.Count];
            teams.Add(new LeagueTeam(
                random.NextGuid(),
                name,
                random.NextInt(minimum, maximum + 1)));
        }

        return (new League(teams), random.State);
    }
}
