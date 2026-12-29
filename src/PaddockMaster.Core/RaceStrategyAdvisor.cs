using System.Globalization;

namespace PaddockMaster.Core;

/// <param name="LapsToStop">Laps to the stop already called or planned; null when none is.</param>
public sealed record RaceFuelAdvice(
    string DriverName,
    double FuelLapsRemaining,
    int RaceLapsRemaining,
    int? LapsToStop = null)
{
    public string Message => LapsToStop is int stop
        ? string.Create(
            CultureInfo.InvariantCulture,
            $"Save fuel? Fuel range is {FuelLapsRemaining:0.0} laps and the stop is {stop} away.")
        : string.Create(
            CultureInfo.InvariantCulture,
            $"Box this lap? Fuel range is {FuelLapsRemaining:0.0} laps with {RaceLapsRemaining} to go, unless you save.");
}

public static class RaceStrategyAdvisor
{
    /// <summary>With no stop called, the engineer speaks up about fuel at this range.</summary>
    public const double LowFuelLaps = 3;

    /// <summary>
    /// The cars whose fuel will not do: it runs out before the stop that is
    /// called, or with none called it is nearly gone and the flag is too far.
    /// Most races need a stop for fuel, so being short of the flag early on is
    /// no warning in itself; the engineer's stop calls allow for it.
    /// </summary>
    /// <param name="calledStop">The lap a driver's next certain stop is on, or null.</param>
    public static IReadOnlyList<RaceFuelAdvice> GetFuelAdvice(
        RaceSimulationSnapshot snapshot,
        string playerTeamName,
        int totalLaps,
        Func<string, int?>? calledStop = null)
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

        double lapsDone = snapshot.CurrentTick / (double)Math.Max(1, snapshot.SectorsPerLap);
        var advice = new List<RaceFuelAdvice>();
        foreach (RaceCarSnapshot car in snapshot.Cars)
        {
            if (!string.Equals(car.TeamName, playerTeamName, StringComparison.Ordinal) ||
                car.Retired ||
                car.DriverName is null ||
                car.FuelLapsRemaining is not double range)
            {
                continue;
            }

            int? stop = calledStop?.Invoke(car.DriverName) is int lap && lap < totalLaps ? lap : null;
            // The range is rounded to a tenth of a lap.
            bool isShort = stop is int called
                ? range < called - lapsDone - 0.05
                : range <= LowFuelLaps && range < totalLaps - lapsDone - 0.05;
            if (isShort)
            {
                advice.Add(new RaceFuelAdvice(car.DriverName, range, raceLapsRemaining, stop - snapshot.CurrentLap));
            }
        }

        return advice;
    }
}
