namespace PaddockMaster.Core;

/// <summary>The car at one point of the lap, as the speed model sees it.</summary>
public sealed record SpeedPoint(double SpeedKph, int Gear, double RpmThousands, int ThrottlePercent, int BrakePercent);

/// <summary>
/// A modelled speed trace: how fast each part of a circuit can be taken, from
/// the shape of its outline, scaled so the lap takes the time it really took.
/// It is worked out from the lap for display and never feeds back into it.
/// </summary>
public static class SpeedTrace
{
    private const double TopSpeed = 92;       // m/s, about 330 km/h
    private const double SlowestCorner = 19;  // m/s, about 70 km/h
    private const double CornerGrip = 32;     // m/s2 sideways
    private const double Braking = 42;        // m/s2
    private const double Traction = 13;       // m/s2 from low speed, fading to nothing at the top

    /// <summary>
    /// Relative speed at evenly spaced points round a closed outline given as
    /// x0,y0,x1,y1... in the same unit both ways. The mean lap speed is 1.
    /// </summary>
    public static IReadOnlyList<double> Profile(IReadOnlyList<double> outline, double lengthMetres, int points = 240)
    {
        ArgumentNullException.ThrowIfNull(outline);
        int corners = outline.Count / 2;
        if (corners < 3 || lengthMetres <= 0 || points < 3)
        {
            throw new ArgumentException("A speed profile needs a closed outline with a length.", nameof(outline));
        }

        double perimeter = 0;
        for (int index = 0; index < corners; index++)
        {
            perimeter += Distance(outline, index, (index + 1) % corners);
        }

        double metres = lengthMetres / perimeter;
        // The radius of the circle through each outline point and its neighbours limits the speed there.
        var limits = new double[corners];
        for (int index = 0; index < corners; index++)
        {
            int before = (index + corners - 1) % corners;
            int after = (index + 1) % corners;
            double a = Distance(outline, before, index) * metres;
            double b = Distance(outline, index, after) * metres;
            double c = Distance(outline, before, after) * metres;
            double cross = Math.Abs(
                (outline[index * 2] - outline[before * 2]) * (outline[after * 2 + 1] - outline[before * 2 + 1]) -
                (outline[after * 2] - outline[before * 2]) * (outline[index * 2 + 1] - outline[before * 2 + 1])) *
                metres * metres;
            double radius = cross < 1e-6 ? double.MaxValue : a * b * c / (2 * cross);
            limits[index] = Math.Clamp(Math.Sqrt(CornerGrip * Math.Min(radius, 1e6)), SlowestCorner, TopSpeed);
        }

        var speed = new double[points];
        for (int index = 0; index < points; index++)
        {
            double at = index * corners / (double)points;
            int corner = (int)at;
            double part = at - corner;
            speed[index] = limits[corner] * (1 - part) + limits[(corner + 1) % corners] * part;
        }

        double step = lengthMetres / points;
        // Twice round, so the lap joins up at the line.
        for (int count = 0; count < points * 2; count++)
        {
            int index = count % points;
            int next = (index + 1) % points;
            double push = Traction * Math.Max(0.05, 1 - Math.Pow(speed[index] / (TopSpeed * 1.04), 2));
            speed[next] = Math.Min(speed[next], Math.Sqrt(speed[index] * speed[index] + 2 * push * step));
        }

        for (int count = points * 2; count > 0; count--)
        {
            int index = count % points;
            int before = (index + points - 1) % points;
            speed[before] = Math.Min(speed[before], Math.Sqrt(speed[index] * speed[index] + 2 * Braking * step));
        }

        double mean = points / speed.Sum(value => 1 / value);
        return speed.Select(value => value / mean).ToArray();
    }

    /// <summary>
    /// The profile driven in these sector times. <paramref name="sectorShares"/>
    /// is each sector's part of the lap; a sector without a time takes the pace
    /// of <paramref name="referenceSeconds"/>, the lap being compared with.
    /// </summary>
    public static IReadOnlyList<SpeedPoint> Lap(
        IReadOnlyList<double> profile,
        double lengthMetres,
        double referenceSeconds,
        IReadOnlyList<double> sectorShares,
        IReadOnlyList<double>? sectorSeconds = null,
        IReadOnlyList<double>? referenceSectors = null)
    {
        ArgumentNullException.ThrowIfNull(profile);
        double average = lengthMetres / Math.Max(1, referenceSeconds);
        double[] ends = new double[sectorShares.Count];
        double total = sectorShares.Sum();
        double sum = 0;
        for (int sector = 0; sector < ends.Length; sector++)
        {
            sum += sectorShares[sector] / total;
            ends[sector] = sum;
        }

        double[] kph = profile.Select((relative, index) =>
        {
            double at = index / (double)profile.Count;
            int sector = Math.Max(0, Array.FindIndex(ends, end => at < end));
            double pace = sectorSeconds is not null && sector < sectorSeconds.Count && sectorSeconds[sector] > 0 &&
                referenceSectors is not null && sector < referenceSectors.Count
                    ? referenceSectors[sector] / sectorSeconds[sector]
                    : 1;
            return relative * average * pace * 3.6;
        }).ToArray();
        double top = kph.Max();
        return kph.Select((value, index) =>
        {
            double change = profile[(index + 1) % profile.Count] - profile[index];
            bool braking = change < -0.01;
            double inGear = value / 44;
            int gear = Math.Clamp((int)Math.Floor(inGear) + 1, 1, 8);
            return new SpeedPoint(
                Math.Round(value, 1),
                gear,
                Math.Round(8.5 + 3.3 * Math.Clamp(inGear - (gear - 1), 0, 1), 1),
                braking ? 0 : change > 0.002 || value > top * 0.95 ? 100 : 60,
                braking ? Math.Clamp((int)Math.Round(-change * 900), 20, 100) : 0);
        }).ToArray();
    }

    private static double Distance(IReadOnlyList<double> outline, int from, int to)
    {
        double x = outline[to * 2] - outline[from * 2];
        double y = outline[to * 2 + 1] - outline[from * 2 + 1];
        return Math.Sqrt(x * x + y * y);
    }
}
