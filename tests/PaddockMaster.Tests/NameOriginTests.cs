using System.Text.Json;
using PaddockMaster.Cli.Screens;
using PaddockMaster.Core;

namespace PaddockMaster.Tests;

/// <summary>Portraits fit the names under them.</summary>
public sealed class NameOriginTests
{
    private static readonly string[] AfricanSurnames =
    {
        "Achebe", "Mahlangu", "Mensah", "Ncube", "Okafor", "Okoro", "Osei"
    };

    [Fact]
    public void AnAfricanSurnameAlwaysGetsABlackAvatar()
    {
        foreach (string surname in AfricanSurnames)
        {
            foreach (string first in GeneratedNames().Select(name => name.Split(' ')[0]).Distinct())
            {
                foreach (int age in new[] { 0, 35, 60 })
                {
                    Assert.Equal(2, Skin($"{first} {surname}", age));
                }
            }
        }
    }

    [Theory]
    [InlineData("Thabo Vogel", 2)]
    [InlineData("Zanele Rossi", 2)]
    [InlineData("Ingrid Lund", 4)]
    [InlineData("Hana Kim", 4)]
    [InlineData("Priya Shah", 3)]
    public void OtherNamesGetAFaceThatFitsToo(string name, int skin) => Assert.Equal(skin, Skin(name));

    [Fact]
    public void DarkSkinNeverComesWithFairHair()
    {
        foreach (string name in GeneratedNames().Where(name => Skin(name) == 2))
        {
            // Row 3 is the top of the head: skin, or hair, under 55 always the darkest tone.
            int[,] face = Faces.Pixels(name, 40);
            Assert.All(Enumerable.Range(0, Faces.Size), column => Assert.InRange(face[3, column], 0, 2));
        }
    }

    [Fact]
    public void EverySurnameTheGameHandsOutHasAnOrigin()
    {
        string[] unknown = GeneratedNames()
            .Select(name => name.Split(' ')[^1])
            .Distinct()
            .Where(surname => !NameOrigins.KnowsSurname(surname))
            .ToArray();

        Assert.Empty(unknown);
    }

    [Fact]
    public void WomenNeverGetABeardOrABaldHead()
    {
        string[] women = GeneratedNames().Where(name => !NameOrigins.CanHaveBeard(name)).ToArray();
        Assert.Contains(women, name => name.StartsWith("Zanele ", StringComparison.Ordinal));
        foreach (string name in women)
        {
            foreach (int age in new[] { 35, 60 })
            {
                int[,] face = Faces.Pixels(name, age);
                // A full beard covers the jaw; hair covers the top of the head unless it is receding or bald.
                Assert.Equal(face[7, 5], face[9, 5]);
                Assert.Equal(face[7, 5], face[10, 6]);
                Assert.NotEqual(face[7, 5], face[3, 7]);
            }

            Assert.DoesNotContain(Faces.Text(name), line => line.Contains('#'));
        }
    }

    [Fact]
    public void MenStillGetBeards() => Assert.Contains(
        GeneratedNames().Where(NameOrigins.CanHaveBeard),
        name => Faces.Pixels(name, 35)[9, 5] != Skin(name, 35));

    [Fact]
    public void EveryFirstNameTheGameHandsOutIsKnown() => Assert.Empty(GeneratedNames()
        .Select(name => name.Split(' ')[0])
        .Distinct()
        .Where(first => !NameOrigins.KnowsFirstName(first)));

    /// <summary>The left cheek: no hair style, beard or glasses reaches it.</summary>
    private static int Skin(string name, int age = 0) => Faces.Pixels(name, age)[7, 5];

    private static IReadOnlyList<string> GeneratedNames()
    {
        NamePools pools = JsonSerializer.Deserialize<NamePools>(
            File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "content", "name-pools.json")))!;
        var random = new SeededRandom(1);
        return pools.Drivers
            .Concat(pools.Staff)
            .Concat(Enumerable.Range(0, 1_000).Select(_ => StaffRules.Generate(random, StaffRules.PitCrewChief, 0, 60).Name))
            .Concat(Enumerable.Range(0, 1_000).Select(index => SeasonEngine.GetOpponentDriverName($"Team {index}", 1 + index % 2)))
            .Distinct()
            .ToArray();
    }
}
