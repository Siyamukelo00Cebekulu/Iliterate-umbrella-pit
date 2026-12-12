namespace PaddockMaster.Core;

public static class PlayerRaceEntryBuilder
{
    public static RaceEntry Build(Team team)
    {
        var resolver = new CarRatingResolver();
        ResolvedCarRatings ratings = resolver.Resolve(team);
        int driverPace = team.Drivers.Count == 0
            ? 50
            : team.Drivers.Max(driver => driver.Pace);
        int strategyRating = team.Staff
            .Where(staff => staff.Role == "Race Strategist")
            .Select(staff => staff.Strategy)
            .DefaultIfEmpty(50)
            .Max();

        return new RaceEntry(
            team.Name,
            ratings.Power.Value,
            ratings.Aero.Value,
            ratings.Reliability.Value,
            driverPace,
            StrategyRating: strategyRating,
            Attributes: ratings.Attributes,
            WornPartRisk: CarDevelopment.FailureRisk(team));
    }
}
