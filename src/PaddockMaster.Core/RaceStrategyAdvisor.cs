using System.Globalization;

namespace PaddockMaster.Core;

public sealed record RaceFuelAdvice(
    string DriverName,
    double FuelLapsRemaining,
    int RaceLapsRemaining)
{
    public string Message => string.Format(
        CultureInfo.InvariantCulture,
        "Fuel range is {0:0.0} laps with {1} race laps remaining. Box this lap or conserve pace.",
        FuelLapsRemaining,
        RaceLapsRemaining);
}

public static class RaceStrategyAdvisor
{
    public static IReadOnlyList<RaceFuelAdvice> GetFuelAdvice(
        RaceSimulationSnapshot snapshot,
        string playerTeamName,
        int totalLaps)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentException.ThrowIfNullOrWhiteSpace(playerTeamName);
        if (totalLaps < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(totalLaps));
        }

        int raceLapsRemaining = Math.Max(0, totalLaps - snapshot.CurrentLap);
        if (raceLapsRemaining == 0 || snapshot.Cars is null)
        {
            return Array.Empty<RaceFuelAdvice>();
        }

        return snapshot.Cars
            .Where(car =>
                string.Equals(car.TeamName, playerTeamName, StringComparison.Ordinal) &&
                !car.Retired &&
                car.DriverName is not null &&
                car.FuelLapsRemaining is double fuelLapsRemaining &&
                fuelLapsRemaining < raceLapsRemaining)
            .Select(car => new RaceFuelAdvice(
                car.DriverName!,
                car.FuelLapsRemaining!.Value,
                raceLapsRemaining))
            .ToArray();
    }
}
