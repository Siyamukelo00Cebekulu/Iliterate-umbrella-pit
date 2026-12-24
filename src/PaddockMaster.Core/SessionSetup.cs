namespace PaddockMaster.Core;

/// <summary>The parts of the car a team tunes in practice.</summary>
public enum SetupArea
{
    FrontWing,
    RearWing,
    Suspension,
    Gearing,
    BrakeBias
}

/// <summary>How well the team knows the right setting for one part.</summary>
public enum SetupKnowledge
{
    Guess,
    Close,
    Known
}

public sealed record SetupAreaSnapshot(SetupArea Area, int Percent, SetupKnowledge Knowledge);

/// <summary>What a car has ticked off the practice run plan.</summary>
public sealed record PracticeProgramme(bool InstallLap, bool QualifyingSimulation, int LongRunLaps, int HardRunLaps);

/// <summary>How a sector compared when it was driven.</summary>
public enum SectorMark
{
    None,
    Slower,
    PersonalBest,
    SessionBest
}

/// <summary>
/// The setup found in practice, part by part. The five parts average out to
/// the car's setup percentage, the only number the weekend keeps. A lap
/// teaches most about the parts the circuit works hardest; acting on the
/// driver's feedback lifts the part the team knows least.
/// </summary>
public static class SetupRules
{
    /// <summary>Points a setup change adds to the weakest part.</summary>
    public const int ChangeGain = 40;

    /// <summary>Ticks a setup change keeps the car in the garage.</summary>
    public const int ChangeTicks = 2;

    public const int KnownPercent = 80;
    public const int ClosePercent = 50;

    /// <summary>Laps of the programme's long run on mediums.</summary>
    public const int LongRunLaps = 6;

    /// <summary>Laps on hards that read the tyre's life.</summary>
    public const int HardRunLaps = 3;

    public static IReadOnlyList<SetupArea> Areas { get; } = Enum.GetValues<SetupArea>();

    public static SetupKnowledge Knowledge(double percent) => percent switch
    {
        >= KnownPercent => SetupKnowledge.Known,
        >= ClosePercent => SetupKnowledge.Close,
        _ => SetupKnowledge.Guess
    };

    /// <summary>How much of a lap's learning goes to each part at this circuit.</summary>
    public static double[] Weights(CircuitProfile circuit)
    {
        double total = circuit.Sectors.Sum(sector => sector.Share);
        double Demand(Func<CircuitSector, double> weight) =>
            circuit.Sectors.Sum(sector => weight(sector) * sector.Share) / total;
        double straight = Demand(sector => sector.StraightWeight);
        double fast = Demand(sector => sector.FastWeight);
        return new[]
        {
            0.5 + 2 * fast,
            0.5 + straight + fast,
            0.5 + 2 * Demand(sector => sector.SlowWeight),
            0.3 + 2 * straight,
            0.5 + 2 * Demand(sector => sector.BrakingWeight)
        };
    }

    /// <summary>
    /// Shares <paramref name="points"/> among the parts by weight. A full part
    /// passes its share on, so the average rises by exactly points / 5 until
    /// every part is full.
    /// </summary>
    public static void Learn(double[] areas, IReadOnlyList<double> weights, double points)
    {
        while (points > 1e-6)
        {
            int[] open = Enumerable.Range(0, areas.Length).Where(index => areas[index] < 100 - 1e-6).ToArray();
            if (open.Length == 0)
            {
                return;
            }

            double weight = open.Sum(index => weights[index]);
            double spent = 0;
            foreach (int index in open)
            {
                double gain = Math.Min(100 - areas[index], points * weights[index] / weight);
                areas[index] += gain;
                spent += gain;
            }

            points -= spent;
        }
    }

    public static int Overall(double[] areas) => Math.Clamp(
        (int)Math.Round(areas.Average(), MidpointRounding.AwayFromZero), 0, WeekendRules.MaximumSetup);
}
