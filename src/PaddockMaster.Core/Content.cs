using System.Text.Json;

namespace PaddockMaster.Core;

public sealed record NamePools(
    IReadOnlyList<string> Teams,
    IReadOnlyList<string> Drivers,
    IReadOnlyList<string> Staff);

public static class ContentLoader
{
    public static NamePools LoadNamePools(string path)
    {
        if (!File.Exists(path))
        {
            throw new FileNotFoundException("Name pool content file was not found.", path);
        }

        NamePools? pools = JsonSerializer.Deserialize<NamePools>(
            File.ReadAllText(path),
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

        if (pools is null)
        {
            throw new InvalidDataException("Name pool content is invalid JSON or empty.");
        }

        ValidatePool("Teams", pools.Teams, 12);
        ValidatePool("Drivers", pools.Drivers, 20);
        ValidatePool("Staff", pools.Staff, 4);
        return pools;
    }

    private static void ValidatePool(string name, IReadOnlyList<string>? values, int minimumCount)
    {
        if (values is null || values.Count < minimumCount)
        {
            throw new InvalidDataException(
                $"{name} name pool must contain at least {minimumCount} entries.");
        }

        if (values.Any(value => string.IsNullOrWhiteSpace(value)))
        {
            throw new InvalidDataException($"{name} name pool contains a blank name.");
        }
    }
}
