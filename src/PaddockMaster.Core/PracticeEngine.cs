namespace PaddockMaster.Core;

public static class PracticeEngine
{
    public static PracticeResult Run(Team team, PracticeFocus focus)
    {
        int skill = focus switch
        {
            PracticeFocus.Power or PracticeFocus.Reliability => StaffRules.RatingOf(team, StaffRules.Powertrain),
            PracticeFocus.Aerodynamics => StaffRules.RatingOf(team, StaffRules.ChiefAerodynamicist),
            PracticeFocus.DriverPreparation => team.Drivers
                .Select(driver => driver.Pace)
                .DefaultIfEmpty(50)
                .Max(),
            PracticeFocus.RaceStrategy => StaffRules.RatingOf(team, StaffRules.HeadOfStrategy),
            _ => throw new ArgumentOutOfRangeException(nameof(focus), focus, null)
        };

        string? supportingFacility = focus switch
        {
            PracticeFocus.Power or PracticeFocus.Reliability => "Factory",
            PracticeFocus.Aerodynamics => "Wind Tunnel",
            _ => null
        };
        int facilityLevel = supportingFacility is null
            ? 1
            : team.Facilities
                .FirstOrDefault(facility => facility.Name == supportingFacility)?.Level ?? 1;
        int skillBonus = Math.Clamp((skill - 50) / 25, 0, 2);
        int ratingBonus = Math.Clamp(
            1 + skillBonus + Math.Max(0, facilityLevel - 1),
            1,
            5);

        return new PracticeResult(focus, ratingBonus);
    }

    public static RaceEntry ApplyTo(RaceEntry entry, PracticeResult practice)
    {
        return practice.Focus switch
        {
            PracticeFocus.Power => entry with { Power = entry.Power + practice.RatingBonus },
            PracticeFocus.Aerodynamics => entry with { Aero = entry.Aero + practice.RatingBonus },
            PracticeFocus.Reliability => entry with
            {
                Reliability = entry.Reliability + practice.RatingBonus
            },
            PracticeFocus.DriverPreparation => entry with
            {
                DriverPace = entry.DriverPace + practice.RatingBonus
            },
            PracticeFocus.RaceStrategy => entry with
            {
                StrategyRating = entry.StrategyRating + practice.RatingBonus
            },
            _ => throw new ArgumentOutOfRangeException(nameof(practice), practice.Focus, null)
        };
    }
}
