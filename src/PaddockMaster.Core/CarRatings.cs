namespace PaddockMaster.Core;

public sealed record RatingModifier(string Source, int Value);

public sealed record CarRatingBreakdown(
    int Value,
    IReadOnlyList<RatingModifier> Modifiers);

public sealed record ResolvedCarRatings(
    CarRatingBreakdown Power,
    CarRatingBreakdown Aero,
    CarRatingBreakdown Reliability);

public sealed class CarRatingResolver
{
    public ResolvedCarRatings Resolve(Team team)
    {
        var powerModifiers = new List<RatingModifier>
        {
            new("Base car", team.Car.Power)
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
            facility => facility.Name == "Factory");
        Facility? windTunnel = team.Facilities.FirstOrDefault(
            facility => facility.Name == "Wind Tunnel");

        if (factory is not null)
        {
            int modifier = (factory.Level - 1) * 2;
            reliabilityModifiers.Add(new RatingModifier("Factory", modifier));
        }

        if (windTunnel is not null)
        {
            int modifier = (windTunnel.Level - 1) * 2;
            aeroModifiers.Add(new RatingModifier("Wind tunnel", modifier));
        }

        Staff? chiefEngineer = team.Staff.FirstOrDefault(
            staff => staff.Role == "Chief Engineer");
        if (chiefEngineer is not null)
        {
            powerModifiers.Add(new RatingModifier(
                "Chief engineer",
                (chiefEngineer.Engineering - 50) / 10));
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

        return new ResolvedCarRatings(
            Resolve(powerModifiers),
            Resolve(aeroModifiers),
            Resolve(reliabilityModifiers));
    }

    private static CarRatingBreakdown Resolve(IReadOnlyList<RatingModifier> modifiers)
    {
        int value = modifiers.Sum(modifier => modifier.Value);
        return new CarRatingBreakdown(
            Math.Clamp(value, 0, 100),
            modifiers);
    }
}
