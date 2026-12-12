using System.Text.Json.Nodes;
using PaddockMaster.Core;

namespace PaddockMaster.Tests;

public sealed class CarAttributeTests : IDisposable
{
    private readonly string _directory = Path.Combine(
        Path.GetTempPath(),
        "paddock-attributes-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public void LegacyRatingsKeepTheirLevelAndGainAStableCharacter()
    {
        CarAttributes first = CarAttributes.FromLegacy(70, 64, 80, "Northstar");
        CarAttributes again = CarAttributes.FromLegacy(70, 64, 80, "Northstar");
        CarAttributes other = CarAttributes.FromLegacy(70, 64, 80, "Redline");

        Assert.Equal(first, again);
        Assert.NotEqual(first, other);
        Assert.Equal(80, first.Reliability);
        Assert.Equal(80, first.Cooling);
        Assert.InRange(first.FamilyAverage(CarFamily.Power), 67, 73);
        Assert.InRange(first.FamilyAverage(CarFamily.Aero), 61, 67);
        // The spread sums to zero, so the overall level is unchanged.
        CarAttributes plain = CarAttributes.FromLegacy(70, 64, 80);
        Assert.Equal(
            plain.ToDictionary().Values.Sum(),
            first.ToDictionary().Values.Sum());
    }

    [Fact]
    public void EveryCalendarCircuitHasThreeSectorsAndItsOwnDemands()
    {
        foreach (Circuit circuit in SeasonCalendar.Circuits)
        {
            Assert.NotNull(circuit.Profile);
            Assert.Equal(RaceSimulation.SectorsPerLap, circuit.Character.Sectors.Count);
            Assert.False(string.IsNullOrWhiteSpace(circuit.Character.Traits));
        }

        IReadOnlyList<CarAttribute> monza = SeasonCalendar.Find("Monza").Character.KeyAttributes();
        IReadOnlyList<CarAttribute> suzuka = SeasonCalendar.Find("Suzuka").Character.KeyAttributes();
        Assert.Contains(CarAttribute.EnginePower, monza);
        Assert.Contains(CarAttribute.HighSpeedHandling, suzuka);
    }

    [Fact]
    public void LowDragCarsSuitMonzaAndHighSpeedCarsSuitSuzuka()
    {
        CarAttributes rocket = SpecialistCar(
            CarAttribute.EnginePower,
            CarAttribute.DragEfficiency,
            CarAttribute.EnergyRecovery);
        CarAttributes carver = SpecialistCar(
            CarAttribute.HighSpeedHandling,
            CarAttribute.Downforce,
            CarAttribute.LowSpeedHandling);

        double monzaGain = RaceTime(carver, "Monza") - RaceTime(rocket, "Monza");
        double suzukaGain = RaceTime(rocket, "Suzuka") - RaceTime(carver, "Suzuka");

        Assert.True(monzaGain > 0, $"Low-drag car should be faster at Monza (gain {monzaGain:0.00}s).");
        Assert.True(suzukaGain > 0, $"High-speed car should be faster at Suzuka (gain {suzukaGain:0.00}s).");
    }

    [Fact]
    public void BetterTyreManagementWearsTyresLessAtAHighStressTrack()
    {
        CarAttributes gentle = CarAttributes.Uniform(70).With(CarAttribute.TyreManagement, 95);
        CarAttributes harsh = CarAttributes.Uniform(70).With(CarAttribute.TyreManagement, 30);

        Assert.True(RaceTime(gentle, "Bahrain") < RaceTime(harsh, "Bahrain"));
    }

    [Fact]
    public void PracticeAndOverridesStillShiftAnAttributeCar()
    {
        RaceEntry entry = new(
            "Northstar",
            70,
            70,
            70,
            70,
            Attributes: CarAttributes.Uniform(70));

        CarAttributes boosted = (entry with { Power = 73 }).ResolveCar();
        CarAttributes bulletproof = (entry with { Reliability = 100 }).ResolveCar();

        Assert.Equal(73, boosted.EnginePower);
        Assert.Equal(70, boosted.Downforce);
        Assert.Equal(100, bulletproof.Reliability);
        Assert.Equal(100, bulletproof.Cooling);
    }

    [Fact]
    public void ThreeRatingSavesAreConvertedToTwelveAttributes()
    {
        var store = new SaveSlotStore(_directory);
        GameSession session = GameSession.Create(7, Pools());
        Assert.True(session.Execute(new CreateTeamCommand("Northstar")).Succeeded);
        store.Save("Northstar", session.State);
        WriteLegacyCars(store.PathFor("Northstar"), power: 72, aero: 66, reliability: 81);

        GameSession loaded = store.Load("Northstar", Pools());

        Assert.Equal(SaveMigrations.CurrentVersion, loaded.State.SaveVersion);
        Car car = loaded.State.PlayerTeam!.Car;
        Assert.Equal(CarAttributes.FromLegacy(72, 66, 81, "Northstar"), car.Attributes);
        Assert.Equal(81, car.Reliability);
        Assert.All(loaded.State.AiTeams ?? Array.Empty<Team>(), team =>
            Assert.Equal(CarAttributes.FromLegacy(72, 66, 81, team.Name), team.Car.Attributes));
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    private static CarAttributes SpecialistCar(params CarAttribute[] strengths)
    {
        CarAttributes car = CarAttributes.Uniform(70);
        foreach (CarAttribute attribute in strengths)
        {
            car = car.With(attribute, 85);
        }

        return car;
    }

    /// <summary>Total race time of a car on a grid of identical rivals, over several seeds.</summary>
    private static double RaceTime(CarAttributes car, string circuitName)
    {
        CircuitProfile circuit = SeasonCalendar.Find(circuitName).Character;
        double total = 0;
        for (int seed = 1; seed <= 5; seed++)
        {
            RaceEntry[] grid = Enumerable.Range(1, 20)
                .Select(index => new RaceEntry(
                    $"Team {index}",
                    70,
                    70,
                    100,
                    70,
                    Attributes: CarAttributes.Uniform(70).With(CarAttribute.Reliability, 100)
                        .With(CarAttribute.Cooling, 100)))
                .ToArray();
            grid[0] = grid[0] with
            {
                Attributes = car.With(CarAttribute.Reliability, 100).With(CarAttribute.Cooling, 100),
                Power = car.FamilyAverage(CarFamily.Power),
                Aero = car.FamilyAverage(CarFamily.Aero)
            };
            var race = new RaceSimulation(grid, 15, seed, circuit);
            race.RunToEnd();
            total += race.GetResults().Single(result => result.TeamName == "Team 1").TotalTime;
        }

        return total;
    }

    private static void WriteLegacyCars(string path, int power, int aero, int reliability)
    {
        JsonObject json = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
        json["SaveVersion"] = 1;
        ReplaceCars(json, power, aero, reliability);
        File.WriteAllText(path, json.ToJsonString());
    }

    private static void ReplaceCars(JsonNode? node, int power, int aero, int reliability)
    {
        if (node is JsonObject obj)
        {
            if (obj["Car"] is JsonObject)
            {
                obj["Car"] = new JsonObject
                {
                    ["Power"] = power,
                    ["Aero"] = aero,
                    ["Reliability"] = reliability
                };
            }

            foreach (KeyValuePair<string, JsonNode?> property in obj.ToArray())
            {
                ReplaceCars(property.Value, power, aero, reliability);
            }
        }
        else if (node is JsonArray array)
        {
            foreach (JsonNode? item in array)
            {
                ReplaceCars(item, power, aero, reliability);
            }
        }
    }

    private static NamePools Pools()
    {
        return new NamePools(
            Enumerable.Range(1, 12).Select(index => $"Team {index}").ToArray(),
            Enumerable.Range(1, 20).Select(index => $"Driver {index}").ToArray(),
            Enumerable.Range(1, 4).Select(index => $"Staff {index}").ToArray());
    }
}
