namespace PaddockMaster.Core;

/// <summary>What a team does for the first time once in a career.</summary>
public enum CareerFirst
{
    Points,
    Podium,
    Win,
    BoardTarget,
    ConstructorsTitle,
    DriversTitle
}

/// <summary>
/// One of the career's firsts. <see cref="Season"/> is null until it has
/// happened; after that the race's <see cref="Circuit"/> and place, or for a
/// season's end the place and points, say how. <see cref="Name"/> is the
/// driver who did it, where it was one driver.
/// </summary>
public sealed record CareerFirstSnapshot(
    CareerFirst Kind,
    int? Season = null,
    string? Circuit = null,
    int? Position = null,
    int? Points = null,
    string? Name = null);

/// <summary>A circuit's trophy with the seasons it was won in, oldest first; none when it has yet to be won.</summary>
public sealed record CircuitTrophySnapshot(string Circuit, IReadOnlyList<int> Seasons);

/// <summary>A circuit still to be won, with how well it suits the car.</summary>
public sealed record NextTrophySnapshot(int Round, string Circuit, int Fit, CircuitSuit Suit);

/// <summary>
/// Everything a career has won and what it may win next.
/// <see cref="Next"/> has the circuits not won yet that this season still
/// goes to, the best for the car first; once the season is over, every
/// circuit not won yet. <see cref="Target"/> is the place the board wants
/// this season, and <see cref="LastChance"/> is set when missing it again
/// would end the career.
/// </summary>
public sealed record CareerOutlookSnapshot(
    IReadOnlyList<CareerFirstSnapshot> Firsts,
    IReadOnlyList<int> ConstructorsTitles,
    IReadOnlyList<int> DriversTitles,
    IReadOnlyList<CircuitTrophySnapshot> Circuits,
    IReadOnlyList<NextTrophySnapshot> Next,
    int Target,
    bool LastChance);

/// <summary>Reads a career's trophies and firsts out of its seasons.</summary>
public static class CareerOutlook
{
    /// <param name="past">Seasons already archived, oldest first.</param>
    /// <param name="current">The season in progress or just finished; null in the winter.</param>
    /// <param name="outlook">The season's circuits as they suit the car.</param>
    public static CareerOutlookSnapshot Build(
        string teamName,
        IReadOnlyList<PastSeasonSnapshot> past,
        PastSeasonSnapshot? current,
        IReadOnlyList<CircuitOutlookSnapshot> outlook,
        int target)
    {
        PastSeasonSnapshot[] seasons = current is null ? past.ToArray() : past.Append(current).ToArray();
        (int Season, CalendarRow Row)[] races = seasons
            .SelectMany(season => season.Calendar.Rows
                .Where(row => row.Status == CalendarStatus.Done)
                .Select(row => (season.Number, row)))
            .ToArray();
        SeasonReview[] reviews = seasons.Select(season => season.Review).OfType<SeasonReview>().ToArray();

        CareerFirstSnapshot Race(CareerFirst kind, Func<CalendarRow, bool> happened) =>
            races.Where(race => happened(race.Row))
                .Select(race => new CareerFirstSnapshot(
                    kind,
                    race.Season,
                    race.Row.Circuit,
                    race.Row.BestPlayerPosition,
                    race.Row.PlayerPoints,
                    kind == CareerFirst.Win ? race.Row.Winner : null))
                .FirstOrDefault() ?? new CareerFirstSnapshot(kind);
        CareerFirstSnapshot Season(CareerFirst kind, Func<SeasonReview, bool> happened) =>
            reviews.Where(happened)
                .Select(review => new CareerFirstSnapshot(
                    kind,
                    review.Season,
                    null,
                    review.ConstructorsPosition,
                    review.Points,
                    kind == CareerFirst.DriversTitle ? review.DriversChampion : null))
                .FirstOrDefault() ?? new CareerFirstSnapshot(kind);

        bool Won(CalendarRow row) => row.WinnerTeam == teamName;
        CircuitTrophySnapshot[] circuits = SeasonCalendar.Circuits
            .Select(circuit => new CircuitTrophySnapshot(
                circuit.Name,
                races.Where(race => race.Row.Circuit == circuit.Name && Won(race.Row)).Select(race => race.Season).Distinct().ToArray()))
            .ToArray();
        bool over = outlook.All(circuit => circuit.RacesBefore is null);
        return new CareerOutlookSnapshot(
            new[]
            {
                Race(CareerFirst.Points, row => row.PlayerPoints > 0),
                Race(CareerFirst.Podium, row => row.BestPlayerPosition <= 3),
                Race(CareerFirst.Win, Won),
                Season(CareerFirst.BoardTarget, review => review.TargetMet),
                Season(CareerFirst.ConstructorsTitle, review => review.ConstructorsPosition == 1),
                Season(CareerFirst.DriversTitle, DriversTitle)
            },
            reviews.Where(review => review.ConstructorsPosition == 1).Select(review => review.Season).ToArray(),
            reviews.Where(DriversTitle).Select(review => review.Season).ToArray(),
            circuits,
            outlook
                .Where(circuit => (over || circuit.RacesBefore is not null) &&
                    circuits.Single(trophy => trophy.Circuit == circuit.Name).Seasons.Count == 0)
                .OrderBy(circuit => circuit.FitRank)
                .Select(circuit => new NextTrophySnapshot(circuit.Round, circuit.Name, circuit.Fit, circuit.Suit))
                .ToArray(),
            target,
            past.LastOrDefault()?.Review is { TargetMet: false });

        static bool DriversTitle(SeasonReview review) => review.BestDriverPosition == 1;
    }
}
