namespace PaddockMaster.Core;

public sealed class LeagueGenerator
{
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
        while (teams.Count < 12)
        {
            int index = random.NextInt(0, availableNames.Count);
            string name = availableNames[index];
            availableNames.RemoveAt(index);

            teams.Add(new LeagueTeam(
                random.NextGuid(),
                name,
                random.NextInt(35, 86)));
        }

        return (new League(teams), random.State);
    }
}
