using Microsoft.Data.Sqlite;
using PaddockMaster.Core;

const int iterations = 1000;
const int lapCount = 20;
int wins = 0;

using var connection = new SqliteConnection("Data Source=harness-results.db");
connection.Open();

using (SqliteCommand create = connection.CreateCommand())
{
    create.CommandText = """
        CREATE TABLE IF NOT EXISTS RaceRuns (
            Id INTEGER PRIMARY KEY AUTOINCREMENT,
            Seed INTEGER NOT NULL,
            LapCount INTEGER NOT NULL,
            Winner TEXT NOT NULL,
            BestCarWon INTEGER NOT NULL
        );
        """;
    create.ExecuteNonQuery();
}

for (int seed = 1; seed <= iterations; seed++)
{
    IReadOnlyList<RaceEntry> entries = HarnessRaceEntryBuilder.CreateBalancedGrid(seed);
    var race = new RaceSimulation(entries, lapCount, seed);
    race.RunToEnd();
    RaceResult winner = race.GetResults()[0];
    bool bestCarWon = winner.TeamName == entries[0].TeamName;
    if (bestCarWon)
    {
        wins++;
    }

    using SqliteCommand insert = connection.CreateCommand();
    insert.CommandText = """
        INSERT INTO RaceRuns (Seed, LapCount, Winner, BestCarWon)
        VALUES ($seed, $laps, $winner, $won);
        """;
    insert.Parameters.AddWithValue("$seed", seed);
    insert.Parameters.AddWithValue("$laps", lapCount);
    insert.Parameters.AddWithValue("$winner", winner.TeamName);
    insert.Parameters.AddWithValue("$won", bestCarWon ? 1 : 0);
    insert.ExecuteNonQuery();
}

Console.WriteLine($"Race harness v0: {iterations} races completed.");
Console.WriteLine($"Best car wins: {wins} ({wins / (double)iterations:P1})");
Console.WriteLine("Results persisted to harness-results.db");

var comparison = new RndHarnessComparison().Compare(1000);
Console.WriteLine(
    $"R&D power comparison: before {comparison.BeforeWinRate:P1}, " +
    $"after {comparison.AfterWinRate:P1} across {comparison.Races} races.");
return 0;
