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
    /// </summary>
    public const int CurrentVersion = 4;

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
                default:
                    throw new InvalidDataException(
                        $"No upgrade exists from save version {version}.");
            }

            version++;
            save["SaveVersion"] = version;
        }

        return save;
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
