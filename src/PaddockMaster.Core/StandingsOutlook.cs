namespace PaddockMaster.Core;

/// <summary>Where a car finished a race. A retired car keeps the place it was given, which may still score.</summary>
public sealed record FinishSnapshot(int Position, bool Retired, int Points);

/// <summary>A driver in the championship; <see cref="Finishes"/> has one entry a round, null where they have not raced.</summary>
public sealed record DriverTableRow(
    int Place,
    string Name,
    string TeamName,
    bool Own,
    IReadOnlyList<FinishSnapshot?> Finishes,
    int Points,
    int Gap);

/// <summary>
/// A team in the championship. <see cref="PointsByRound"/> starts at 0 and has
/// one more entry per race run; <see cref="Projected"/> is the season's total
/// if the team keeps scoring at the same rate.
/// </summary>
public sealed record ConstructorTableRow(
    int Place,
    string Name,
    bool Own,
    int Points,
    int Gap,
    IReadOnlyList<int> PointsByRound,
    int Projected);

/// <summary>Both championship tables of a season, with the code of each round.</summary>
public sealed record ChampionshipTableSnapshot(
    int Season,
    IReadOnlyList<string> Rounds,
    int RacesRun,
    IReadOnlyList<DriverTableRow> Drivers,
    IReadOnlyList<ConstructorTableRow> Constructors);

/// <summary>A driver by pace; <see cref="OnYourBest"/> is how much quicker they are than your quickest driver.</summary>
public sealed record DriverPaceRow(int Place, string Name, string TeamName, bool Own, int Pace, int OnYourBest);

/// <summary>A team by the average pace of its drivers.</summary>
public sealed record TeamPaceRow(int Place, string Name, bool Own, int Pace);

/// <summary>What one car earns for a finish.</summary>
public sealed record FinishWorthSnapshot(int Position, int Points, int PrizeMoney);

/// <summary>
/// A driver in your fight. <see cref="Value"/> is points, or pace before the
/// first race; <see cref="Gap"/> is how far that is from your driver.
/// </summary>
public sealed record FightDriverSnapshot(string Name, int Place, int Value, int Gap);

/// <summary>
/// A target against the table. <see cref="Rival"/> is who <see cref="Margin"/>
/// is measured to: the first one outside the target when it is met, the one
/// holding the last place inside it when it is not.
/// </summary>
public sealed record TargetFightSnapshot(int Target, int Place, string? Rival, int Margin)
{
    public bool Met => Place > 0 && Place <= Target;
}

/// <summary>
/// The finish that takes your driver past the rival ahead if the rival
/// repeats their last one. <see cref="Needed"/> is null when even a win is
/// not enough.
/// </summary>
public sealed record OvertakeSnapshot(string Rival, FinishSnapshot Last, int? Needed);

/// <summary>Your best driver between the rivals just ahead and just behind, and what is still to be won.</summary>
public sealed record FightSnapshot(
    FightDriverSnapshot? Ahead,
    FightDriverSnapshot You,
    FightDriverSnapshot? Behind,
    TargetFightSnapshot Team,
    TargetFightSnapshot Driver,
    OvertakeSnapshot? Overtake,
    IReadOnlyList<FightDriverSnapshot> TeamMates,
    int DriverPointsLeft,
    int TeamPointsLeft);

/// <summary>
/// The Standings screen. Before the first race the tables hold no places, so
/// it compares drivers by pace; <see cref="LastSeason"/> is last year's final
/// table once there is one. <see cref="Fight"/> is null without a driver.
/// </summary>
public sealed record StandingsOutlookSnapshot(
    ChampionshipTableSnapshot? Table,
    ChampionshipTableSnapshot? LastSeason,
    IReadOnlyList<DriverPaceRow> Drivers,
    IReadOnlyList<TeamPaceRow> Teams,
    IReadOnlyList<FinishWorthSnapshot> Finishes,
    FightSnapshot? Fight,
    int Races,
    string? NextCircuit);

/// <summary>Reads the championship out of the season's results and looks at what the next race can change.</summary>
public static class StandingsOutlook
{
    /// <param name="calendar">The season in progress, or the preview before it.</param>
    /// <param name="target">The constructors' place the board wants.</param>
    /// <param name="driverTarget">The place the board wants for the best driver.</param>
    public static StandingsOutlookSnapshot Build(
        Team team,
        IReadOnlyList<Team> rivals,
        Season? season,
        Season? lastSeason,
        CalendarSnapshot calendar,
        int target,
        int driverTarget)
    {
        ChampionshipTableSnapshot? table = season?.Calendar.Any(item => item.RaceCompleted) == true ? Table(season, team.Name) : null;
        IReadOnlyList<DriverPaceRow> paces = DriverPaces(team, rivals);
        IReadOnlyList<TeamPaceRow> teams = TeamPaces(team, rivals);
        return new StandingsOutlookSnapshot(
            table,
            table is null && lastSeason is not null ? Table(lastSeason, team.Name) : null,
            paces,
            teams,
            // Two cars a team, also while a seat is empty.
            Enumerable.Range(1, (rivals.Count + 1) * 2)
                .Select(position => new FinishWorthSnapshot(position, SeasonEngine.GetPoints(position), FinanceRules.PrizeMoney(position)))
                .ToArray(),
            table is null ? PaceFight(paces, teams, target, driverTarget) : PointsFight(table, calendar.Rows.Count, target, driverTarget),
            calendar.Rows.Count,
            calendar.Rows.FirstOrDefault(row => row.Status == CalendarStatus.Next)?.Circuit);
    }

    // ---- The tables ------------------------------------------------------

    private static ChampionshipTableSnapshot Table(Season season, string ownTeam)
    {
        IReadOnlyList<RaceResult>[] races = season.Calendar
            .Where(item => item.RaceCompleted)
            .Select(item => item.Results ?? Array.Empty<RaceResult>())
            .ToArray();
        FinishSnapshot? Finish(int round, string driver) =>
            round < races.Length && races[round].FirstOrDefault(result => (result.DriverName ?? result.TeamName) == driver) is { } result
                ? new FinishSnapshot(
                    result.Position,
                    result.Status.Equals("Retired", StringComparison.OrdinalIgnoreCase),
                    SeasonEngine.GetPoints(result.Position))
                : null;
        int[] ByRound(string name)
        {
            var points = new List<int> { 0 };
            foreach (IReadOnlyList<RaceResult> race in races)
            {
                points.Add(points[^1] + race.Where(result => result.TeamName == name).Sum(result => SeasonEngine.GetPoints(result.Position)));
            }

            return points.ToArray();
        }

        int bestDriver = season.DriverStandings.FirstOrDefault()?.Points ?? 0;
        int bestTeam = season.ConstructorStandings.FirstOrDefault()?.Points ?? 0;
        return new ChampionshipTableSnapshot(
            season.Number,
            season.Calendar.Select(item => SeasonCalendar.Find(item.Name).Code).ToArray(),
            races.Length,
            season.DriverStandings
                .Select((standing, index) => new DriverTableRow(
                    index + 1,
                    standing.Name,
                    standing.TeamName,
                    standing.TeamName == ownTeam,
                    Enumerable.Range(0, season.Calendar.Count).Select(round => Finish(round, standing.Name)).ToArray(),
                    standing.Points,
                    bestDriver - standing.Points))
                .ToArray(),
            season.ConstructorStandings
                .Select((standing, index) => new ConstructorTableRow(
                    index + 1,
                    standing.Name,
                    standing.Name == ownTeam,
                    standing.Points,
                    bestTeam - standing.Points,
                    ByRound(standing.Name),
                    (int)Math.Round(standing.Points * (double)season.Calendar.Count / Math.Max(1, races.Length), MidpointRounding.AwayFromZero)))
                .ToArray());
    }

    // ---- By pace ---------------------------------------------------------

    private static IReadOnlyList<DriverPaceRow> DriverPaces(Team team, IReadOnlyList<Team> rivals)
    {
        int best = team.Drivers.Select(driver => driver.Pace).DefaultIfEmpty(0).Max();
        return rivals.Prepend(team)
            .SelectMany(item => item.Drivers.Take(2).Select(driver => (Driver: driver, Team: item.Name)))
            .OrderByDescending(item => item.Driver.Pace)
            .ThenBy(item => item.Driver.Name, StringComparer.Ordinal)
            .Select((item, index) => new DriverPaceRow(
                index + 1, item.Driver.Name, item.Team, item.Team == team.Name, item.Driver.Pace, item.Driver.Pace - best))
            .ToArray();
    }

    private static IReadOnlyList<TeamPaceRow> TeamPaces(Team team, IReadOnlyList<Team> rivals) =>
        rivals.Prepend(team)
            .Select(item => (item.Name, Paces: item.Drivers.Take(2).Select(driver => driver.Pace).DefaultIfEmpty(0).ToArray()))
            .OrderByDescending(item => item.Paces.Average())
            .ThenByDescending(item => item.Paces.Max())
            .ThenBy(item => item.Name, StringComparer.Ordinal)
            .Select((item, index) => new TeamPaceRow(
                index + 1, item.Name, item.Name == team.Name, (int)Math.Round(item.Paces.Average(), MidpointRounding.AwayFromZero)))
            .ToArray();

    // ---- Your fight ------------------------------------------------------

    private static FightSnapshot? PaceFight(
        IReadOnlyList<DriverPaceRow> drivers,
        IReadOnlyList<TeamPaceRow> teams,
        int target,
        int driverTarget)
    {
        if (drivers.FirstOrDefault(row => row.Own) is not { } you)
        {
            return null;
        }

        FightDriverSnapshot Driver(DriverPaceRow row) => new(row.Name, row.Place, row.Pace, Math.Abs(row.Pace - you.Pace));
        DriverPaceRow? ahead = drivers.LastOrDefault(row => row.Place < you.Place);
        DriverPaceRow? behind = drivers.FirstOrDefault(row => row.Place > you.Place && !row.Own);
        return new FightSnapshot(
            ahead is null ? null : Driver(ahead),
            Driver(you),
            behind is null ? null : Driver(behind),
            Target(target, teams.Select(row => (row.Name, row.Own, row.Pace)).ToArray()),
            Target(driverTarget, drivers.Select(row => (row.Name, row.Own, row.Pace)).ToArray()),
            null,
            drivers.Where(row => row.Own).Select(Driver).ToArray(),
            0,
            0);
    }

    private static FightSnapshot? PointsFight(ChampionshipTableSnapshot table, int races, int target, int driverTarget)
    {
        if (table.Drivers.FirstOrDefault(row => row.Own) is not { } you)
        {
            return null;
        }

        FightDriverSnapshot Driver(DriverTableRow row) => new(row.Name, row.Place, row.Points, Math.Abs(row.Points - you.Points));
        DriverTableRow? ahead = table.Drivers.LastOrDefault(row => row.Place < you.Place);
        DriverTableRow? behind = table.Drivers.FirstOrDefault(row => row.Place > you.Place && !row.Own);
        int left = Math.Max(0, races - table.RacesRun);
        return new FightSnapshot(
            ahead is null ? null : Driver(ahead),
            Driver(you),
            behind is null ? null : Driver(behind),
            Target(target, table.Constructors.Select(row => (row.Name, row.Own, row.Points)).ToArray()),
            Target(driverTarget, table.Drivers.Select(row => (row.Name, row.Own, row.Points)).ToArray()),
            left > 0 && ahead?.Finishes.Take(table.RacesRun).LastOrDefault() is { } last
                ? new OvertakeSnapshot(ahead.Name, last, FinishToPass(ahead.Points - you.Points + last.Points))
                : null,
            table.Drivers.Where(row => row.Own).Select(Driver).ToArray(),
            left * SeasonEngine.GetPoints(1),
            left * (SeasonEngine.GetPoints(1) + SeasonEngine.GetPoints(2)));
    }

    /// <summary>The lowest finish worth more than <paramref name="points"/>, or null when a win is not.</summary>
    private static int? FinishToPass(int points)
    {
        for (int position = 10; position >= 1; position--)
        {
            if (SeasonEngine.GetPoints(position) > points)
            {
                return position;
            }
        }

        return null;
    }

    private static TargetFightSnapshot Target(int target, IReadOnlyList<(string Name, bool Own, int Value)> table)
    {
        int index = table.ToList().FindIndex(row => row.Own);
        int place = index + 1;
        // The first place outside the target when it is met, the last one inside it when not.
        int rival = place <= target ? target : target - 1;
        return index < 0 || rival >= table.Count
            ? new TargetFightSnapshot(target, place, null, 0)
            : new TargetFightSnapshot(target, place, table[rival].Name, Math.Abs(table[index].Value - table[rival].Value));
    }
}
