namespace PaddockMaster.Cli.RaceDisplay.Iso;

/// <summary>
/// Cars between two updates of the race. The race moves a sector at a time,
/// so each car's gap to the leader changes in steps; here it closes or opens
/// smoothly over the sector, and a pass is seen happening instead of two cars
/// swapping places in one frame. Display only: it reads views, nothing else.
/// </summary>
public sealed class CarMotion
{
    private Dictionary<string, double> _from = new(StringComparer.Ordinal);
    private Dictionary<string, double> _to = new(StringComparer.Ordinal);
    private double _sector = double.NaN;

    /// <summary>Laps run by each car right now, by driver.</summary>
    public IReadOnlyDictionary<string, double> Update(IReadOnlyList<MapCarView> cars, double sectorFraction, double sectorLaps)
    {
        if (cars.Count == 0)
        {
            return new Dictionary<string, double>();
        }

        // The leader is placed by sectors run: when it moves on, a new sector has begun.
        double leader = cars.Max(car => car.Laps);
        if (leader != _sector)
        {
            bool follows = leader > _sector && leader - _sector < sectorLaps * 1.5;
            Dictionary<string, double> gaps = cars
                .GroupBy(car => car.DriverName, StringComparer.Ordinal)
                .ToDictionary(group => group.Key, group => leader - group.First().Laps, StringComparer.Ordinal);
            _from = follows ? _to : gaps;
            _to = gaps;
            _sector = leader;
        }

        double share = Math.Clamp(sectorFraction, 0, 1);
        double eased = share * share * (3 - 2 * share);
        return _to.ToDictionary(
            gap => gap.Key,
            gap => leader + share * sectorLaps - (_from.GetValueOrDefault(gap.Key, gap.Value) * (1 - eased) + gap.Value * eased),
            StringComparer.Ordinal);
    }
}
