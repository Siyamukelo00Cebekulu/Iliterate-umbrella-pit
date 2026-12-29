namespace PaddockMaster.Core;

/// <summary>What a circuit asks for, each 0-100.</summary>
public sealed record CircuitDemands(
    int Straights,
    int FastCorners,
    int SlowCorners,
    int Braking,
    int TyreStress,
    int FuelDemand,
    int Heat,
    int Overtaking);

/// <summary>Whether the car does better or worse at a circuit than at the rest of the calendar.</summary>
public enum CircuitSuit
{
    Good,
    Fair,
    Weak
}

/// <summary>
/// The part that would help most at a circuit and can be on the car in time:
/// one to start now, or with <see cref="Building"/> one already on its way.
/// </summary>
public sealed record PartInTimeSnapshot(string PartName, string Spec, int Cost, int BuildRaces, bool Building);

/// <summary>
/// The team's own record at a circuit over the whole career. The grid is known
/// only for the season in progress; a best finish is null when no car finished.
/// </summary>
public sealed record CircuitRecordSnapshot(int Races, int? BestFinish, int? BestGrid, int Points, string? LastWinner);

/// <summary>
/// One round of the season for the player's car: how well the track suits it
/// (<see cref="FitRank"/> 1 is the best of the calendar), what the track asks
/// for, and what the team has done and can still do there. Areas come with
/// the ones that count most here first; <see cref="RacesBefore"/> is null once
/// the race has been run.
/// </summary>
public sealed record CircuitOutlookSnapshot(
    int Round,
    string Code,
    string Name,
    int Fit,
    int FitRank,
    CircuitSuit Suit,
    CarArea? Demand,
    CircuitDemands Demands,
    IReadOnlyList<CarAreaSnapshot> Areas,
    int RainPercent,
    double DistanceKm,
    int? RacesBefore,
    PartInTimeSnapshot? PartInTime,
    CircuitRecordSnapshot Record);

/// <summary>The season as the team's own car sees it, one entry per round in calendar order.</summary>
public static class SeasonOutlook
{
    /// <summary>How many circuits at each end of the list count as good or weak for the car.</summary>
    private const int Ends = 3;

    /// <param name="calendar">The season in progress, or the preview before it.</param>
    /// <param name="past">Seasons already finished, oldest first.</param>
    public static IReadOnlyList<CircuitOutlookSnapshot> Build(
        Team team,
        CarProfileSnapshot profile,
        CalendarSnapshot calendar,
        Season? season,
        IReadOnlyList<CalendarSnapshot> past)
    {
        CarAttributes car = new CarRatingResolver().Resolve(team).Attributes;
        int next = calendar.Rows.TakeWhile(row => row.Status == CalendarStatus.Done).Count();
        int ends = Math.Min(Ends, profile.Circuits.Count / 3);
        return calendar.Rows.Select((row, index) =>
        {
            Circuit circuit = SeasonCalendar.Find(row.Circuit);
            // The profile lists the circuits from the best fit to the worst.
            int rank = 1 + profile.Circuits.TakeWhile(fit => fit.Round != row.Round).Count();
            CircuitFitSnapshot fit = profile.Circuits[rank - 1];
            int? racesBefore = row.Status == CalendarStatus.Done ? null : index - next;
            return new CircuitOutlookSnapshot(
                row.Round,
                row.Code,
                row.Circuit,
                fit.Fit,
                rank,
                rank <= ends ? CircuitSuit.Good : rank > profile.Circuits.Count - ends ? CircuitSuit.Weak : CircuitSuit.Fair,
                fit.Demand,
                circuit.Character.Demands(),
                AreasFor(profile.Areas, circuit.Character),
                (int)Math.Round(circuit.Character.RainChance * 100),
                circuit.Character.LengthKm * row.LapCount,
                racesBefore,
                racesBefore is int races ? PartInTime(team, car, circuit.Character, races) : null,
                RecordAt(team, row, season?.Calendar[index], past));
        }).ToArray();
    }

    /// <summary>The four lap-time areas by how much of the lap they are here, then tyres and reliability.</summary>
    private static IReadOnlyList<CarAreaSnapshot> AreasFor(IReadOnlyList<CarAreaSnapshot> areas, CircuitProfile circuit)
    {
        (double straight, double slow, double fast, double braking) = circuit.LapMix();
        return areas
            .OrderByDescending(area => area.Area switch
            {
                CarArea.Straights => straight,
                CarArea.SlowCorners => slow,
                CarArea.FastCorners => fast,
                CarArea.Braking => braking,
                _ => -1
            })
            .ThenBy(area => area.Area)
            .ToArray();
    }

    private static PartInTimeSnapshot? PartInTime(Team team, CarAttributes car, CircuitProfile circuit, int races)
    {
        IReadOnlyList<FittedPart> fitted = CarDevelopment.PartsOf(team);
        double Gain(CarPart part, PartSpec spec) => -CarDevelopment.LapTimeEffect(
            car,
            CarDevelopment.Spec(part, fitted.First(item => item.Part == part).Spec),
            spec,
            circuit);

        // What is on its way already matters more than what could be ordered.
        IEnumerable<(PartSpec Spec, int Cost, int Races, bool Building)> building = CarDevelopment.ProjectsOf(team)
            .Select(project => (CarDevelopment.Spec(project.Part, project.Spec), project.Cost, project.RacesRemaining, true));
        IEnumerable<(PartSpec Spec, int Cost, int Races, bool Building)> open = CarDevelopment.Catalog
            .Where(spec => spec.Cost <= (team.Finances?.Balance ?? team.Budget) && CarDevelopment.BlockReason(team, spec) is null)
            .Select(spec => (spec, spec.Cost, CarDevelopment.BuildRaces(team, spec), false));
        foreach (var options in new[] { building, open })
        {
            var best = options
                .Where(option => option.Races <= races && Gain(option.Spec.Part, option.Spec) > 0)
                .OrderByDescending(option => Gain(option.Spec.Part, option.Spec))
                .ThenBy(option => option.Cost)
                .ToArray();
            if (best.Length > 0)
            {
                return new PartInTimeSnapshot(
                    CarDevelopment.PartName(best[0].Spec.Part), best[0].Spec.Id, best[0].Cost, best[0].Races, best[0].Building);
            }
        }

        return null;
    }

    private static CircuitRecordSnapshot RecordAt(Team team, CalendarRow row, SeasonEvent? seasonEvent, IReadOnlyList<CalendarSnapshot> past)
    {
        CalendarRow[] raced = past
            .SelectMany(season => season.Rows)
            .Where(old => old.Circuit == row.Circuit)
            .Append(row)
            .Where(entry => entry.Status == CalendarStatus.Done)
            .ToArray();
        return new CircuitRecordSnapshot(
            raced.Length,
            raced.Min(entry => entry.BestPlayerPosition),
            seasonEvent?.Report?.Cars
                .Where(car => car.TeamName == team.Name)
                .Select(car => (int?)car.Grid)
                .Min(),
            raced.Sum(entry => entry.PlayerPoints ?? 0),
            raced.LastOrDefault()?.Winner);
    }
}
