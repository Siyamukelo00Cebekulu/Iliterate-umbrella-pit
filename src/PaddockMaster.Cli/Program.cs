using PaddockMaster.Core;

int seed = 2026;
string teamName = "Northstar Racing";
string savePath = "save.json";

for (int index = 0; index < args.Length - 1; index++)
{
    switch (args[index])
    {
        case "--seed" when int.TryParse(args[index + 1], out int parsedSeed):
            seed = parsedSeed;
            index++;
            break;
        case "--name":
            teamName = args[index + 1];
            index++;
            break;
        case "--save":
            savePath = args[index + 1];
            index++;
            break;
    }
}

string contentPath = Path.Combine(AppContext.BaseDirectory, "content", "name-pools.json");
NamePools pools = ContentLoader.LoadNamePools(contentPath);
GameSession session = GameSession.Create(seed, pools);
CommandResult result = session.Execute(new CreateTeamCommand(teamName));

if (!result.Succeeded)
{
    Console.Error.WriteLine(result.Error);
    return 1;
}

GameStore.Save(savePath, session.State);
GameSession restored = GameStore.Restore(savePath, pools);

Console.WriteLine($"Team: {restored.State.PlayerTeam?.Name}");
Console.WriteLine($"Phase: {restored.State.Phase}");
Console.WriteLine($"League teams: {restored.State.League?.Teams.Count}");
Console.WriteLine($"Saved to: {Path.GetFullPath(savePath)}");
return 0;
