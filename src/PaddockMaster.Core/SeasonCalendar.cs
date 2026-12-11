namespace PaddockMaster.Core;

public sealed record Circuit(string Name, string Code, string Country);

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
    public const int DefaultLapCount = 20;

    public static IReadOnlyList<Circuit> Circuits { get; } = new[]
    {
        new Circuit("Silverstone", "SIL", "UK"),
        new Circuit("Monza", "MNZ", "Italy"),
        new Circuit("Spa", "SPA", "Belgium"),
        new Circuit("Suzuka", "SUZ", "Japan"),
        new Circuit("Austin", "AUS", "USA"),
        new Circuit("Interlagos", "INT", "Brazil"),
        new Circuit("Barcelona", "BCN", "Spain"),
        new Circuit("Montreal", "MTL", "Canada"),
        new Circuit("Melbourne", "MEL", "Australia"),
        new Circuit("Bahrain", "BHR", "Bahrain")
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
    public static CalendarSnapshot Build(Season? season, string? playerTeamName)
    {
        if (season is null)
        {
            CalendarRow[] preview = Circuits
                .Select((circuit, index) => new CalendarRow(
                    index + 1,
                    circuit.Name,
                    circuit.Code,
                    circuit.Country,
                    DefaultLapCount,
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
