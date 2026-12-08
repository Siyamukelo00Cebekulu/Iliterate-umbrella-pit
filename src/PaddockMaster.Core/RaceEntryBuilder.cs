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

        return new RaceEntry(
            team.Name,
            ratings.Power.Value,
            ratings.Aero.Value,
            ratings.Reliability.Value,
            driverPace);
    }
}
