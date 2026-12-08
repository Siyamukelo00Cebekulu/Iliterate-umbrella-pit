using PaddockMaster.Core;

string contentPath = Path.Combine(AppContext.BaseDirectory, "content", "name-pools.json");
NamePools pools = ContentLoader.LoadNamePools(contentPath);
const int iterations = 100;

var createdNames = new HashSet<string>();
for (int seed = 1; seed <= iterations; seed++)
{
    GameSession session = GameSession.Create(seed, pools);
    CommandResult result = session.Execute(new CreateTeamCommand($"Team {seed}"));
    if (!result.Succeeded)
    {
        Console.Error.WriteLine($"Seed {seed}: {result.Error}");
        return 1;
    }

    createdNames.Add(session.State.PlayerTeam!.Name);
}

Console.WriteLine($"Foundation harness: {iterations} deterministic team creations completed.");
Console.WriteLine($"Unique requested team names: {createdNames.Count}");
return 0;
