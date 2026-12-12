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
    /// </summary>
    public const int CurrentVersion = 2;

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
