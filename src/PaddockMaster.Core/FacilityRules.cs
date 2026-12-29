namespace PaddockMaster.Core;

/// <summary>What the factory and the wind tunnel cost and give at each level.</summary>
public static class FacilityRules
{
    public const string Factory = "Factory";
    public const string WindTunnel = "Wind Tunnel";
    public const int TopLevel = 5;

    /// <summary>What it costs to go from <paramref name="currentLevel"/> to the next level; 0 at the top.</summary>
    public static int UpgradeCost(int currentLevel) =>
        currentLevel >= TopLevel ? 0 : (currentLevel + 1) * 500_000;

    /// <summary>What every level still to come costs together.</summary>
    public static int CostToTop(int currentLevel) =>
        Enumerable.Range(currentLevel, Math.Max(0, TopLevel - currentLevel)).Sum(UpgradeCost);

    /// <summary>Points on the car's rating: reliability from the factory, aero from the wind tunnel.</summary>
    public static int RatingBonus(int level) => (level - 1) * 2;

    /// <summary>Percent added to the chance that a new part for this facility works.</summary>
    public static int DevSuccess(int level) => (level - 1) * 4;

    /// <summary>Parts that can be in development at once, set by the factory.</summary>
    public static int ProjectSlots(int factoryLevel) => factoryLevel >= 3 ? 3 : 2;

    /// <summary>Races saved on building a part.</summary>
    public static int RacesSaved(int level) => level >= 4 ? 1 : 0;

    /// <summary>A facility with its levels, what they give and the parts it helps, ready to show.</summary>
    public static FacilitySnapshot View(Team team, Facility facility)
    {
        bool factory = facility.Name == Factory;
        int cost = UpgradeCost(facility.Level);
        int racing = StaffRules.RacingCost(team);
        return new FacilitySnapshot(
            facility.Name,
            facility.Level,
            cost,
            factory ? "reliability" : "aero",
            Enumerable.Range(1, TopLevel)
                .Select(level => new FacilityLevelSnapshot(
                    level,
                    level == 1 ? 0 : UpgradeCost(level - 1),
                    RatingBonus(level),
                    DevSuccess(level),
                    factory ? ProjectSlots(level) : null,
                    RacesSaved(level)))
                .ToArray(),
            CostToTop(facility.Level),
            cost == 0 || racing <= 0 ? 0 : Math.Max(1, (int)Math.Round(cost / (double)racing, MidpointRounding.AwayFromZero)),
            CarDevelopment.PartsOf(team)
                .Where(part => CarDevelopment.Facility(part.Part) == facility.Name)
                .Select(part =>
                {
                    PartProject? project = CarDevelopment.ProjectsOf(team)
                        .FirstOrDefault(item => item.Part == part.Part);
                    return new FacilityPartSnapshot(
                        CarDevelopment.PartName(part.Part),
                        part.Spec,
                        project?.Spec,
                        project?.RacesRemaining ?? 0,
                        CarDevelopment.SpecsFor(part.Part).FirstOrDefault(spec => spec.Parent == part.Spec)?.Cost);
                })
                .ToArray());
    }
}
