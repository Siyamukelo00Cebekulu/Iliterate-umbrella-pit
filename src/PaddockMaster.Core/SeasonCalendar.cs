namespace PaddockMaster.Core;

public sealed record Circuit(string Name, string Code, string Country, CircuitProfile? Profile = null, int OfficialLaps = SeasonCalendar.ShortLapCount)
{
    /// <summary>The laps a race here runs at <paramref name="length"/>.</summary>
    public int LapsFor(RaceLength length) => length switch
    {
        RaceLength.Full => OfficialLaps,
        RaceLength.Half => (int)Math.Round(OfficialLaps / 2d, MidpointRounding.AwayFromZero),
        _ => SeasonCalendar.ShortLapCount
    };

    /// <summary>What the track asks of a car; unknown tracks are balanced.</summary>
    public CircuitProfile Character => Profile ?? CircuitProfile.Neutral;
}

public enum CalendarStatus
{
    Done,
    Next,
    Upcoming
}

public sealed record CalendarRow(
    int Round,
    string Circuit,
    string Code,
    string Country,
    int LapCount,
    CalendarStatus Status,
    IReadOnlyList<string> PlayerFinishes,
    string? Winner,
    string? WinnerTeam,
    int? PlayerPoints)
{
    public int? BestPlayerPosition { get; init; }
}

public sealed record CalendarSnapshot(
    IReadOnlyList<CalendarRow> Rows,
    bool IsPreview,
    int PlayerPointsTotal);

public static class SeasonCalendar
{
    /// <summary>Laps of a <see cref="RaceLength.Short"/> race, at every circuit.</summary>
    public const int ShortLapCount = 20;

    public static IReadOnlyList<Circuit> Circuits { get; } = new[]
    {
        new Circuit("Silverstone", "SIL", "UK", new CircuitProfile(
            new[]
            {
            new CircuitSector("Copse-Becketts", 0.36, 3, 0, 6, 1),
            new CircuitSector("Wellington", 0.30, 4, 3, 0, 3),
            new CircuitSector("Stowe-Club", 0.34, 3, 1, 5, 1)
            },
            5.89, 1.15, 1.0, 0.9, 1.0, 0.3,
            "Fast sweeping corners; heavy tyre load"), 52),
        new Circuit("Monza", "MNZ", "Italy", new CircuitProfile(
            new[]
            {
            new CircuitSector("Rettifilo", 0.34, 6, 1, 0, 3),
            new CircuitSector("Lesmo", 0.33, 5, 0, 3, 2),
            new CircuitSector("Parabolica", 0.33, 6, 0, 3, 1)
            },
            5.79, 0.85, 1.15, 1.0, 1.35, 0.15,
            "Temple of speed; low drag and braking"), 53),
        new Circuit("Spa", "SPA", "Belgium", new CircuitProfile(
            new[]
            {
            new CircuitSector("Eau Rouge", 0.30, 5, 1, 4, 0),
            new CircuitSector("Pouhon", 0.42, 0, 4, 4, 2),
            new CircuitSector("Kemmel-Bus Stop", 0.28, 7, 0, 0, 3)
            },
            7.0, 1.05, 1.1, 0.9, 1.2, 0.4,
            "Long straights and Eau Rouge; changeable"), 44),
        new Circuit("Suzuka", "SUZ", "Japan", new CircuitProfile(
            new[]
            {
            new CircuitSector("Esses", 0.36, 1, 2, 7, 0),
            new CircuitSector("Degner-Spoon", 0.34, 2, 3, 3, 2),
            new CircuitSector("130R-Chicane", 0.30, 4, 0, 4, 2)
            },
            5.81, 1.2, 1.0, 1.0, 0.8, 0.3,
            "Esses and 130R; high-speed handling"), 53),
        new Circuit("Austin", "AUS", "USA", new CircuitProfile(
            new[]
            {
            new CircuitSector("Turn 1-Esses", 0.35, 2, 0, 5, 3),
            new CircuitSector("Back straight", 0.33, 4, 3, 0, 3),
            new CircuitSector("Stadium", 0.32, 0, 6, 2, 2)
            },
            5.51, 1.1, 1.0, 1.15, 1.1, 0.15,
            "Esses into a long back straight"), 56),
        new Circuit("Interlagos", "INT", "Brazil", new CircuitProfile(
            new[]
            {
            new CircuitSector("Senna S", 0.30, 3, 3, 0, 4),
            new CircuitSector("Infield", 0.40, 0, 5, 3, 2),
            new CircuitSector("Juncao-Pit", 0.30, 7, 0, 3, 0)
            },
            4.31, 1.0, 1.0, 1.1, 1.2, 0.35,
            "Short lap, traction and rain"), 71),
        new Circuit("Barcelona", "BCN", "Spain", new CircuitProfile(
            new[]
            {
            new CircuitSector("Turn 1-3", 0.34, 4, 0, 5, 1),
            new CircuitSector("Campsa", 0.33, 0, 2, 6, 2),
            new CircuitSector("Final chicane", 0.33, 1, 7, 0, 2)
            },
            4.66, 1.2, 0.95, 1.15, 0.75, 0.1,
            "Aero test bench; hard to pass"), 66),
        new Circuit("Montreal", "MTL", "Canada", new CircuitProfile(
            new[]
            {
            new CircuitSector("Senna", 0.33, 2, 4, 0, 4),
            new CircuitSector("Hairpin", 0.34, 5, 2, 0, 3),
            new CircuitSector("Wall of Champions", 0.33, 6, 0, 0, 4)
            },
            4.36, 0.9, 1.15, 1.05, 1.15, 0.25,
            "Stop-start; brakes and traction"), 70),
        new Circuit("Melbourne", "MEL", "Australia", new CircuitProfile(
            new[]
            {
            new CircuitSector("Turn 1-3", 0.33, 2, 3, 2, 3),
            new CircuitSector("Lakeside", 0.35, 3, 2, 5, 0),
            new CircuitSector("Final turns", 0.32, 3, 4, 0, 3)
            },
            5.28, 0.95, 1.0, 1.0, 0.95, 0.2,
            "Park circuit; all-rounder"), 58),
        new Circuit("Bahrain", "BHR", "Bahrain", new CircuitProfile(
            new[]
            {
            new CircuitSector("Turn 1-4", 0.33, 4, 2, 0, 4),
            new CircuitSector("Infield", 0.37, 3, 3, 4, 0),
            new CircuitSector("Final straights", 0.30, 5, 2, 0, 3)
            },
            5.41, 1.25, 1.05, 1.25, 1.25, 0.02,
            "Desert heat; tyres and brakes"), 57)
    };

    public static Circuit Find(string name)
    {
        Circuit? circuit = Circuits.FirstOrDefault(candidate =>
            candidate.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (circuit is not null)
        {
            return circuit;
        }

        string code = new string(name.Where(char.IsLetter).Take(3).ToArray())
            .ToUpperInvariant();
        return new Circuit(name, code.Length == 0 ? "???" : code, "-");
    }

    /// <summary>
    /// Builds the calendar for the current season, or a preview of the
    /// standard calendar when no season has started yet.
    /// </summary>
    public static CalendarSnapshot Build(Season? season, string? playerTeamName, RaceLength length = RaceLength.Half)
    {
        if (season is null)
        {
            CalendarRow[] preview = Circuits
                .Select((circuit, index) => new CalendarRow(
                    index + 1,
                    circuit.Name,
                    circuit.Code,
                    circuit.Country,
                    circuit.LapsFor(length),
                    index == 0 ? CalendarStatus.Next : CalendarStatus.Upcoming,
                    Array.Empty<string>(),
                    null,
                    null,
                    null))
                .ToArray();
            return new CalendarSnapshot(preview, true, 0);
        }

        int nextIndex = -1;
        for (int index = 0; index < season.Calendar.Count; index++)
        {
            if (!season.Calendar[index].RaceCompleted)
            {
                nextIndex = index;
                break;
            }
        }

        var rows = new List<CalendarRow>();
        int total = 0;
        for (int index = 0; index < season.Calendar.Count; index++)
        {
            SeasonEvent seasonEvent = season.Calendar[index];
            Circuit circuit = Find(seasonEvent.Name);
            CalendarStatus status = seasonEvent.RaceCompleted
                ? CalendarStatus.Done
                : index == nextIndex ? CalendarStatus.Next : CalendarStatus.Upcoming;

            if (!seasonEvent.RaceCompleted || seasonEvent.Results is null)
            {
                rows.Add(new CalendarRow(
                    index + 1,
                    circuit.Name,
                    circuit.Code,
                    circuit.Country,
                    seasonEvent.LapCount,
                    status,
                    Array.Empty<string>(),
                    null,
                    null,
                    seasonEvent.RaceCompleted ? 0 : null));
                continue;
            }

            RaceResult[] playerResults = seasonEvent.Results
                .Where(result => result.TeamName == playerTeamName)
                .OrderBy(result => result.Position)
                .ToArray();
            string[] finishes = playerResults
                .Select(FormatFinish)
                .ToArray();
            int points = playerResults.Sum(result => SeasonEngine.GetPoints(result.Position));
            total += points;
            RaceResult? winner = seasonEvent.Results.FirstOrDefault(result => result.Position == 1);
            int? best = playerResults
                .Where(result => !IsRetired(result))
                .Select(result => (int?)result.Position)
                .FirstOrDefault();

            rows.Add(new CalendarRow(
                index + 1,
                circuit.Name,
                circuit.Code,
                circuit.Country,
                seasonEvent.LapCount,
                status,
                finishes,
                winner is null ? null : winner.DriverName ?? winner.TeamName,
                winner?.TeamName,
                points)
            {
                BestPlayerPosition = best
            });
        }

        return new CalendarSnapshot(rows, false, total);
    }

    private static string FormatFinish(RaceResult result)
    {
        return IsRetired(result) ? "DNF" : $"P{result.Position}";
    }

    private static bool IsRetired(RaceResult result)
    {
        return result.Status.Equals("Retired", StringComparison.OrdinalIgnoreCase);
    }
}
