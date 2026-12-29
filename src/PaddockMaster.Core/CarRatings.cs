namespace PaddockMaster.Core;

public sealed record RatingModifier(string Source, int Value);

public sealed record CarRatingBreakdown(
    int Value,
    IReadOnlyList<RatingModifier> Modifiers);

/// <summary>
/// The car as it races: the twelve resolved attributes, plus a breakdown per
/// family showing where its average comes from.
/// </summary>
public sealed record ResolvedCarRatings(
    CarRatingBreakdown Power,
    CarRatingBreakdown Aero,
    CarRatingBreakdown Reliability,
    CarRatingBreakdown Chassis,
    CarAttributes Attributes);

public sealed class CarRatingResolver
{
    public ResolvedCarRatings Resolve(Team team)
    {
        var powerModifiers = new List<RatingModifier>
        {
            new("Base car", team.Car.Power)
        };
        var chassisModifiers = new List<RatingModifier>
        {
            new("Base car", team.Car.Chassis)
        };
        var aeroModifiers = new List<RatingModifier>
        {
            new("Base car", team.Car.Aero)
        };
        var reliabilityModifiers = new List<RatingModifier>
        {
            new("Base car", team.Car.Reliability)
        };

        Facility? factory = team.Facilities.FirstOrDefault(
            facility => facility.Name == FacilityRules.Factory);
        Facility? windTunnel = team.Facilities.FirstOrDefault(
            facility => facility.Name == FacilityRules.WindTunnel);

        if (factory is not null)
        {
            int modifier = FacilityRules.RatingBonus(factory.Level);
            reliabilityModifiers.Add(new RatingModifier("Factory", modifier));
        }

        if (windTunnel is not null)
        {
            int modifier = FacilityRules.RatingBonus(windTunnel.Level);
            aeroModifiers.Add(new RatingModifier("Wind tunnel", modifier));
        }

        RdAllocation allocation = team.RdAllocation ?? new RdAllocation(0, 0, 0);
        powerModifiers.Add(new RatingModifier("R&D allocation", allocation.Power / 10));
        aeroModifiers.Add(new RatingModifier("R&D allocation", allocation.Aero / 10));
        reliabilityModifiers.Add(new RatingModifier(
            "R&D allocation",
            allocation.Reliability / 10));

        foreach (ComponentUpgrade upgrade in team.ComponentUpgrades ??
                     Array.Empty<ComponentUpgrade>())
        {
            RatingModifier modifier = new(
                $"R&D: {upgrade.Component} development",
                upgrade.RatingBonus);
            switch (upgrade.Component)
            {
                case VehicleComponent.Engine:
                    powerModifiers.Add(modifier);
                    break;
                case VehicleComponent.Aerodynamics:
                    aeroModifiers.Add(modifier);
                    break;
                case VehicleComponent.Reliability:
                    reliabilityModifiers.Add(modifier);
                    break;
            }
        }

        // Chassis has no lever of its own until part development arrives; it
        // sits between power and aero, as it does for converted cars.
        int chassisBonus = (int)Math.Round(
            (Bonus(powerModifiers) + Bonus(aeroModifiers)) / 2d,
            MidpointRounding.AwayFromZero);
        if (chassisBonus != 0)
        {
            chassisModifiers.Add(new RatingModifier("Power and aero work", chassisBonus));
        }

        // Facilities, staff and the old R&D levers act on whole families:
        // every attribute in a family moves by the family's modifiers.
        CarAttributes familyLevel = team.Car.Attributes
            .AddToFamily(CarFamily.Power, Bonus(powerModifiers))
            .AddToFamily(CarFamily.Aero, Bonus(aeroModifiers))
            .AddToFamily(CarFamily.Chassis, Bonus(chassisModifiers))
            .AddToFamily(CarFamily.Reliability, Bonus(reliabilityModifiers));

        // Fitted part specs move single attributes; worn parts cost reliability.
        Dictionary<CarAttribute, int> values = familyLevel.ToDictionary();
        foreach ((CarAttribute attribute, int delta) in CarDevelopment.AttributeDeltas(team))
        {
            values[attribute] += delta;
        }

        CarAttributes withParts = CarAttributes.FromValues(values);

        // Engineering staff move the attributes their department works on.
        foreach ((CarAttribute attribute, int delta) in StaffRules.EffectsOf(team).AttributeDeltas)
        {
            values[attribute] += delta;
        }

        CarAttributes attributes = CarAttributes.FromValues(values);
        AddModifier(powerModifiers, CarFamily.Power);
        AddModifier(aeroModifiers, CarFamily.Aero);
        AddModifier(chassisModifiers, CarFamily.Chassis);
        AddModifier(reliabilityModifiers, CarFamily.Reliability);

        // Keeps each family's rating equal to the average of its attributes.
        void AddModifier(List<RatingModifier> modifiers, CarFamily family)
        {
            int parts = withParts.FamilyAverage(family) - familyLevel.FamilyAverage(family);
            if (parts != 0)
            {
                modifiers.Add(new RatingModifier("Parts", parts));
            }

            int staff = attributes.FamilyAverage(family) - withParts.FamilyAverage(family);
            if (staff != 0)
            {
                modifiers.Add(new RatingModifier("Staff", staff));
            }
        }

        return new ResolvedCarRatings(
            Resolve(powerModifiers),
            Resolve(aeroModifiers),
            Resolve(reliabilityModifiers),
            Resolve(chassisModifiers),
            attributes);
    }

    private static int Bonus(IReadOnlyList<RatingModifier> modifiers)
    {
        return modifiers.Skip(1).Sum(modifier => modifier.Value);
    }

    private static CarRatingBreakdown Resolve(IReadOnlyList<RatingModifier> modifiers)
    {
        int value = modifiers.Sum(modifier => modifier.Value);
        return new CarRatingBreakdown(
            Math.Clamp(value, 0, 100),
            modifiers);
    }
}
