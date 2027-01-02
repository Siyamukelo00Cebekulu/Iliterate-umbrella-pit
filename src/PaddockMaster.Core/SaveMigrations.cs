using System.Text.Json;
using System.Text.Json.Nodes;

namespace PaddockMaster.Core;

/// <summary>
/// Brings saved games up to the current format when they load, one version at
/// a time, so careers survive changes to the game model. Upgrades work on the
/// raw JSON, before it is read into the current types.
/// </summary>
public static class SaveMigrations
{
    /// <summary>
    /// Version history:
    /// 0 - saves written before versioning (power/aero/reliability car).
    /// 1 - same model, stamped with a version.
    /// 2 - cars have twelve attributes.
    /// 3 - careers run over several seasons: driver deals count seasons, not
    ///     races, and the game keeps a season number and past seasons.
    /// 4 - contract talks: offers turned down this season, and people who
    ///     refuse to talk to the player for a number of races.
    /// 5 - same shape; the drivers' table drops released drivers who never
    ///     scored and lists those who did as free agents.
    /// 6 - each race keeps a report for the race summary, and each car the
    ///     setup found per part; races run before this have neither.
    /// 7 - the player's own car setups: one per car at a race weekend, kept in
    ///     race reports, and saved by circuit. Older weekends run the crew's.
    /// 8 - circuits have their own race distance and the career a race length:
    ///     rounds not begun move to half distance, the rest keep their 20 laps.
    /// 9 - a race plan for each car at a race weekend; without one the car
    ///     starts on mediums with no orders, as every race did before.
    /// 10 - an inbox of emails; careers from before it start with an empty one.
    /// 11 - drivers have an age and a limit, and grow towards it; staff have a
    ///     job and a choice for the end of their deal; deals for next season,
    ///     interviews and a log of your drivers' pace.
    /// </summary>
    public const int CurrentVersion = 11;

    public static JsonObject Upgrade(JsonObject save)
    {
        int version = ReadVersion(save);
        if (version > CurrentVersion)
        {
            throw new InvalidDataException(
                $"This save was made by a newer version of Paddock Master (save version {version}).");
        }

        while (version < CurrentVersion)
        {
            switch (version)
            {
                case 0:
                    break;
                case 1:
                    ConvertCars(save);
                    break;
                case 2:
                    ConvertDriverContracts(save);
                    save["SeasonNumber"] = 1;
                    break;
                case 3:
                    // Nobody had talked to the player yet: open talks with everyone.
                    save.Remove("ContractTalks");
                    break;
                case 4:
                    RepairDriverStandings(save);
                    break;
                case 5:
                    // The laps of a race already run were never kept, so its
                    // summary stays missing and the screens show the result.
                    break;
                case 6:
                    // Nobody had chosen a setup: the crew sets every car, and
                    // races already run keep the summary they were saved with.
                    save.Remove("SavedSetups");
                    break;
                case 7:
                    SetHalfDistance(save);
                    break;
                case 8:
                    // Nobody had chosen a race plan, and a grid already set stays set.
                    break;
                case 9:
                    // Nobody had written yet. Loading opens the inbox.
                    save.Remove("Mail");
                    break;
                case 10:
                    GiveDriversAFuture(save);
                    break;
                default:
                    throw new InvalidDataException(
                        $"No upgrade exists from save version {version}.");
            }

            version++;
            save["SaveVersion"] = version;
        }

        return save;
    }

    /// <summary>
    /// Version 7 to 8: every race was 20 laps. Rounds whose weekend has not
    /// begun get half the circuit's official distance, the new default.
    /// </summary>
    private static void SetHalfDistance(JsonObject save)
    {
        save["RaceLength"] = (int)RaceLength.Half;
        if (save["Season"]?["Calendar"] is not JsonArray calendar)
        {
            return;
        }

        foreach (JsonObject round in calendar.OfType<JsonObject>())
        {
            bool begun = round["RaceCompleted"]?.GetValue<bool>() == true ||
                round["Practice"] is not null ||
                round["Weekend"]?["PracticeDone"]?.GetValue<bool>() == true ||
                round["Weekend"]?["Grid"] is not null;
            if (!begun && round["Name"]?.GetValue<string>() is string name)
            {
                round["LapCount"] = SeasonCalendar.Find(name).LapsFor(RaceLength.Half);
                round["Length"] = (int)RaceLength.Half;
            }
        }
    }

    /// <summary>
    /// Version 4 to 5: releasing a driver used to leave them in the drivers'
    /// table under their old team, so a team could show three drivers. Each
    /// line now names the team the driver races for; a driver with no seat
    /// leaves the table if they never scored and is a free agent if they did.
    /// </summary>
    private static void RepairDriverStandings(JsonObject save)
    {
        if (save["Season"] is not JsonObject season ||
            season["DriverStandings"] is not JsonArray standings)
        {
            return;
        }

        var seats = new Dictionary<string, string>(StringComparer.Ordinal);
        void AddTeam(JsonNode? team)
        {
            if (team?["Name"]?.GetValue<string>() is not string teamName ||
                team["Drivers"] is not JsonArray drivers)
            {
                return;
            }

            foreach (JsonNode? driver in drivers)
            {
                if (driver?["Name"]?.GetValue<string>() is string driverName)
                {
                    seats[driverName] = teamName;
                }
            }
        }

        AddTeam(save["PlayerTeam"]);
        if (save["AiTeams"] is JsonArray aiTeams)
        {
            foreach (JsonNode? team in aiTeams)
            {
                AddTeam(team);
            }
        }

        if (seats.Count == 0)
        {
            return;
        }

        for (int index = standings.Count - 1; index >= 0; index--)
        {
            if (standings[index] is not JsonObject standing ||
                standing["Name"]?.GetValue<string>() is not string name)
            {
                continue;
            }

            if (seats.TryGetValue(name, out string? team))
            {
                standing["TeamName"] = team;
            }
            else if ((standing["Points"]?.GetValue<int>() ?? 0) == 0 &&
                (standing["Wins"]?.GetValue<int>() ?? 0) == 0)
            {
                standings.RemoveAt(index);
            }
            else
            {
                standing["TeamName"] = ChampionshipStanding.FreeAgent;
            }
        }
    }

    /// <summary>
    /// Version 10 to 11: every driver gets the age, limit and scouts' range a
    /// new career would have given them. Nobody's pace changes.
    /// </summary>
    private static void GiveDriversAFuture(JsonObject save)
    {
        static void Each(JsonNode? drivers)
        {
            foreach (JsonObject json in (drivers as JsonArray)?.OfType<JsonObject>() ?? Enumerable.Empty<JsonObject>())
            {
                if (json["Id"]?.GetValue<Guid>() is not Guid id ||
                    json["Name"]?.GetValue<string>() is not string name ||
                    json["Pace"]?.GetValue<int>() is not int pace)
                {
                    continue;
                }

                Driver driver = DriverGrowthRules.WithFuture(new Driver(id, name, pace, new PotentialRange(pace, pace)));
                json["Age"] = driver.Age;
                json["Peak"] = driver.Peak;
                json["Potential"] = JsonSerializer.SerializeToNode(driver.Potential);
            }
        }

        Each(save["AvailableDrivers"]);
        Each(save["PlayerTeam"]?["Drivers"]);
        foreach (JsonObject team in (save["AiTeams"] as JsonArray)?.OfType<JsonObject>() ?? Enumerable.Empty<JsonObject>())
        {
            Each(team["Drivers"]);
        }
    }

    private static int ReadVersion(JsonObject save)
    {
        if (!save.TryGetPropertyValue("SaveVersion", out JsonNode? node) || node is null)
        {
            return 0;
        }

        return node.GetValue<int>();
    }

    /// <summary>
    /// Version 2 to 3: a driver's deal ran a number of races and ended with
    /// the season at the latest, so every deal now runs to the end of the
    /// current season. Staff contracts and part projects still count races
    /// and keep their RacesRemaining.
    /// </summary>
    private static void ConvertDriverContracts(JsonNode? node)
    {
        switch (node)
        {
            case JsonObject obj:
                foreach (KeyValuePair<string, JsonNode?> property in obj.ToArray())
                {
                    if (property.Key == "DriverContracts" && property.Value is JsonArray contracts)
                    {
                        foreach (JsonObject contract in contracts.OfType<JsonObject>())
                        {
                            contract.Remove("RacesRemaining");
                            contract["SeasonsRemaining"] = 1;
                        }
                    }
                    else
                    {
                        ConvertDriverContracts(property.Value);
                    }
                }

                break;
            case JsonArray array:
                foreach (JsonNode? item in array)
                {
                    ConvertDriverContracts(item);
                }

                break;
        }
    }

    /// <summary>
    /// Version 1 to 2: every three-rating car becomes a twelve-attribute car.
    /// The team's name seeds its car's character, exactly as for a new team.
    /// </summary>
    private static void ConvertCars(JsonNode? node)
    {
        switch (node)
        {
            case JsonObject obj:
                if (obj["Car"] is JsonObject car &&
                    car["Attributes"] is null &&
                    car["Power"] is JsonNode power &&
                    car["Aero"] is JsonNode aero &&
                    car["Reliability"] is JsonNode reliability)
                {
                    string? name = obj["Name"] is JsonValue value &&
                        value.TryGetValue(out string? text)
                            ? text
                            : null;
                    CarAttributes attributes = CarAttributes.FromLegacy(
                        power.GetValue<int>(),
                        aero.GetValue<int>(),
                        reliability.GetValue<int>(),
                        name);
                    obj["Car"] = new JsonObject
                    {
                        ["Attributes"] = JsonSerializer.SerializeToNode(attributes)
                    };
                }

                foreach (KeyValuePair<string, JsonNode?> property in obj.ToArray())
                {
                    ConvertCars(property.Value);
                }

                break;
            case JsonArray array:
                foreach (JsonNode? item in array)
                {
                    ConvertCars(item);
                }

                break;
        }
    }
}
