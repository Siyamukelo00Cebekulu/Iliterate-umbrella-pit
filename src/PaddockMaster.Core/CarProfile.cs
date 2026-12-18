namespace PaddockMaster.Core;

/// <summary>The six areas the car view rates a car on.</summary>
public enum CarArea
{
    Straights,
    FastCorners,
    SlowCorners,
    Braking,
    TyreCare,
    Reliability
}

/// <summary>One area of the car against the rest of the field.</summary>
public sealed record CarAreaSnapshot(CarArea Area, int Value, int VersusAverage, int Rank, int Teams);

/// <summary>
/// How well the car suits one circuit of the calendar (0-100). <see cref="Demand"/>
/// is what the track asks for most, or null for a mixed track.
/// </summary>
public sealed record CircuitFitSnapshot(
    string Code,
    string Name,
    int Round,
    int Fit,
    bool IsNext,
    int? BestFinish,
    CarArea? Demand);

/// <summary>
/// An upgrade someone in the team asks for: a member of staff (by role) or a
/// driver (by car number). <see cref="AreaGain"/> is what it adds to
/// <see cref="Area"/>; <see cref="LapGainSeconds"/> is the average lap time
/// it saves over the calendar.
/// </summary>
public sealed record UpgradeSuggestionSnapshot(
    string Person,
    string? StaffRole,
    int? DriverNumber,
    CarPart Part,
    string PartName,
    string SpecId,
    string SpecName,
    CarArea Area,
    int AreaGain,
    double LapGainSeconds,
    double AreaDeficitSeconds,
    int Cost,
    int BuildRaces,
    bool Building,
    int? ReadyInRaces,
    string? BlockReason);

/// <summary>The car view: the car's strengths, the tracks it suits and the upgrades the team wants.</summary>
public sealed record CarProfileSnapshot(
    string CarName,
    IReadOnlyList<CarAreaSnapshot> Areas,
    IReadOnlyList<CarArea> Strong,
    IReadOnlyList<CarArea> Weak,
    IReadOnlyList<PartSnapshot> UrgentParts,
    IReadOnlyList<CircuitFitSnapshot> Circuits,
    IReadOnlyList<UpgradeSuggestionSnapshot> Suggestions);

public static class CarProfile
{
    /// <summary>Points either side of the field average before an area counts as strong or weak.</summary>
    public const int Margin = 2;

    public static IReadOnlyList<CarArea> Areas { get; } = Enum.GetValues<CarArea>();

    /// <summary>
    /// "NS-01" for Northstar Racing: the team's initials and the car number,
    /// which goes up by one each season ("NS-02" in the second).
    /// </summary>
    public static string CarName(string teamName, int season = 1)
    {
        string[] words = teamName
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Where(word => char.IsLetter(word[0]))
            .ToArray();
        string initials = words.Length switch
        {
            0 => "PM",
            1 => words[0].Length > 1 ? words[0][..2] : words[0] + "X",
            _ => $"{words[0][0]}{words[1][0]}"
        };
        return $"{initials.ToUpperInvariant()}-{Math.Max(1, season):00}";
    }

    /// <summary>The car's 0-100 rating in one area.</summary>
    public static double Score(CarAttributes car, CarArea area) => area switch
    {
        CarArea.Straights => CarPerformance.StraightScore(car),
        CarArea.FastCorners => CarPerformance.FastScore(car),
        CarArea.SlowCorners => CarPerformance.SlowScore(car),
        CarArea.Braking => CarPerformance.BrakingScore(car),
        CarArea.TyreCare => car.TyreManagement,
        _ => (car.Reliability + car.Cooling) / 2d
    };

    /// <summary>What <paramref name="circuit"/> asks for most, or null when no demand stands out.</summary>
    public static CarArea? Demand(CircuitProfile circuit)
    {
        (double straight, double slow, double fast, double braking) = circuit.LapMix();
        var demands = new List<(CarArea Area, double Weight)>
        {
            (CarArea.Straights, straight),
            (CarArea.SlowCorners, slow),
            (CarArea.FastCorners, fast),
            (CarArea.Braking, braking),
            (CarArea.TyreCare, 0.25 + (circuit.TyreStress - 1) * 0.5),
            (CarArea.Reliability, 0.25 + (circuit.Heat - 1) * 0.5)
        };
        (CarArea Area, double Weight)[] ordered = demands.OrderByDescending(item => item.Weight).ToArray();
        return ordered[0].Weight - ordered[1].Weight < 0.02 ? null : ordered[0].Area;
    }

    public static CarProfileSnapshot Build(
        Team team,
        IReadOnlyList<Team> rivals,
        Season? season,
        IReadOnlyList<Driver> drivers,
        int seasonNumber = 1)
    {
        var resolver = new CarRatingResolver();
        CarAttributes car = resolver.Resolve(team).Attributes;
        CarAttributes[] field = rivals
            .Select(rival => resolver.Resolve(rival).Attributes)
            .Prepend(car)
            .ToArray();

        CarAreaSnapshot[] areas = Areas
            .Select(area =>
            {
                double own = Score(car, area);
                double[] all = field.Select(other => Score(other, area)).ToArray();
                int rank = 1 + all.Count(other => other > own + 0.0001);
                return new CarAreaSnapshot(
                    area,
                    (int)Math.Round(own),
                    (int)Math.Round(own - all.Average()),
                    rank,
                    all.Length);
            })
            .ToArray();
        CarArea[] strong = areas
            .Where(area => area.VersusAverage >= Margin)
            .OrderByDescending(area => area.VersusAverage)
            .ThenBy(area => area.Area)
            .Take(2)
            .Select(area => area.Area)
            .ToArray();
        CarArea[] weak = areas
            .Where(area => area.VersusAverage <= -Margin)
            .OrderBy(area => area.VersusAverage)
            .ThenBy(area => area.Area)
            .Take(2)
            .Select(area => area.Area)
            .ToArray();

        CarDevelopmentSnapshot development = CarDevelopmentView.Build(team, null);
        PartSnapshot[] urgent = development.Parts.Where(part => part.RacesLeft <= 1).ToArray();

        return new CarProfileSnapshot(
            CarName(team.Name, seasonNumber),
            areas,
            strong,
            weak,
            urgent,
            Circuits(car, field, season, team.Name),
            Suggestions(team, car, areas, weak, drivers));
    }

    private static IReadOnlyList<CircuitFitSnapshot> Circuits(
        CarAttributes car,
        IReadOnlyList<CarAttributes> field,
        Season? season,
        string teamName)
    {
        IReadOnlyList<(string Name, int Round, bool IsNext, int? BestFinish)> rounds = season is null
            ? SeasonCalendar.Circuits.Select((circuit, index) => (circuit.Name, index + 1, false, (int?)null)).ToArray()
            : season.Calendar
                .Select((seasonEvent, index) => (
                    seasonEvent.Name,
                    index + 1,
                    index == season.CurrentEventIndex && !seasonEvent.RaceCompleted,
                    seasonEvent.Results?
                        .Where(result => result.TeamName == teamName)
                        .Select(result => (int?)result.Position)
                        .Min()))
                .ToArray();

        var edges = rounds
            .Select(round =>
            {
                Circuit circuit = SeasonCalendar.Find(round.Name);
                return (Round: round, Circuit: circuit, Edge: Edge(car, field, circuit.Character));
            })
            .ToArray();
        double meanEdge = edges.Average(item => item.Edge);
        return edges
            .Select(item => new CircuitFitSnapshot(
                item.Circuit.Code,
                item.Circuit.Name,
                item.Round.Round,
                // The car's own spread between tracks, shifted by how it compares overall.
                Math.Clamp((int)Math.Round(72 + 2 * meanEdge + 6 * (item.Edge - meanEdge)), 0, 100),
                item.Round.IsNext,
                item.Round.BestFinish,
                Demand(item.Circuit.Character)))
            .OrderByDescending(fit => fit.Fit)
            .ThenBy(fit => fit.Round)
            .ToArray();
    }

    /// <summary>The car's lap score here against the field's, plus tyre, heat and fuel demands.</summary>
    private static double Edge(CarAttributes car, IReadOnlyList<CarAttributes> field, CircuitProfile circuit)
    {
        double Versus(Func<CarAttributes, double> value) => value(car) - field.Average(value);
        return Versus(other => CarPerformance.LapScore(other, circuit)) +
            Versus(other => other.TyreManagement) * Math.Max(0, circuit.TyreStress - 1) * 0.6 +
            Versus(other => other.Cooling) * Math.Max(0, circuit.Heat - 1) * 0.6 +
            Versus(other => other.FuelEfficiency) * Math.Max(0, circuit.FuelDemand - 1) * 0.6;
    }

    private static IReadOnlyList<UpgradeSuggestionSnapshot> Suggestions(
        Team team,
        CarAttributes car,
        IReadOnlyList<CarAreaSnapshot> areas,
        IReadOnlyList<CarArea> weak,
        IReadOnlyList<Driver> drivers)
    {
        IReadOnlyList<PartProject> projects = CarDevelopment.ProjectsOf(team);
        var options = new List<Option>();
        foreach (FittedPart fitted in CarDevelopment.PartsOf(team))
        {
            PartSpec fittedSpec = CarDevelopment.Spec(fitted.Part, fitted.Spec);
            PartProject? building = projects.FirstOrDefault(project => project.Part == fitted.Part);
            foreach (PartSpec spec in CarDevelopment.SpecsFor(fitted.Part).Where(spec => spec.Parent is not null))
            {
                bool isBuilding = building?.Spec == spec.Id;
                string? reason = CarDevelopment.BlockReason(team, spec);
                // Only specs the team could start now, or the one already being built.
                if (!isBuilding && (reason is not null || spec.Parent != fitted.Spec))
                {
                    continue;
                }

                CarAttributes upgraded = Apply(car, fittedSpec, spec);
                double lapGain = -SeasonCalendar.Circuits.Average(circuit =>
                    CarDevelopment.LapTimeEffect(car, fittedSpec, spec, circuit.Character));
                options.Add(new Option(
                    fitted.Part,
                    spec,
                    Areas.ToDictionary(area => area, area => Score(upgraded, area) - Score(car, area)),
                    lapGain,
                    isBuilding,
                    isBuilding ? building!.RacesRemaining : null,
                    reason));
            }
        }

        if (options.Count == 0)
        {
            return Array.Empty<UpgradeSuggestionSnapshot>();
        }

        CarArea worst = weak.Count > 0
            ? weak[0]
            : areas.OrderBy(area => area.VersusAverage).ThenBy(area => area.Area).First().Area;
        CarArea second = weak.Count > 1 ? weak[1] : worst;
        var suggestions = new List<UpgradeSuggestionSnapshot>();

        void Ask(string person, string? role, int? driverNumber, CarArea area, Func<Option, bool> fits)
        {
            Option? best = options
                .Where(fits)
                .Where(option => option.Gains[area] > 0.05)
                .OrderByDescending(option => option.Building)
                .ThenByDescending(option => option.Gains[area])
                .ThenByDescending(option => option.LapGain)
                .ThenBy(option => option.Spec.Cost)
                .FirstOrDefault();
            if (best is null)
            {
                return;
            }

            CarAreaSnapshot rated = areas.First(item => item.Area == area);
            suggestions.Add(new UpgradeSuggestionSnapshot(
                person,
                role,
                driverNumber,
                best.Part,
                CarDevelopment.PartName(best.Part),
                best.Spec.Id,
                best.Spec.Name,
                area,
                Math.Max(1, (int)Math.Round(best.Gains[area])),
                Math.Round(best.LapGain, 3),
                Math.Round(DeficitSeconds(area, rated.VersusAverage), 2),
                best.Spec.Cost,
                CarDevelopment.BuildRaces(team, best.Spec),
                best.Building,
                best.ReadyIn,
                best.BlockReason));
        }

        string? Name(string role) => StaffRules.Holder(team, role)?.Name;
        if (Name(StaffRules.TechnicalDirector) is string director)
        {
            Ask(director, StaffRules.TechnicalDirector, null, worst, _ => true);
        }

        if (Name(StaffRules.ChiefAerodynamicist) is string aero)
        {
            CarArea aeroArea = AeroBest(options);
            Ask(aero, StaffRules.ChiefAerodynamicist, null, aeroArea,
                option => option.Part is CarPart.FrontWing or CarPart.RearWing or CarPart.Floor);
        }

        for (int index = 0; index < Math.Min(2, drivers.Count); index++)
        {
            Ask(drivers[index].Name, null, index + 1, index == 0 ? worst : second, _ => true);
        }

        if (Name(StaffRules.VehicleDynamics) is string dynamics)
        {
            Ask(dynamics, StaffRules.VehicleDynamics, null,
                weak.FirstOrDefault(area => area is CarArea.SlowCorners or CarArea.TyreCare or CarArea.Braking, CarArea.SlowCorners),
                option => option.Part is CarPart.Suspension or CarPart.Brakes or CarPart.Floor);
        }

        if (Name(StaffRules.Powertrain) is string powertrain)
        {
            Ask(powertrain, StaffRules.Powertrain, null,
                weak.FirstOrDefault(area => area is CarArea.Straights or CarArea.Reliability, CarArea.Straights),
                option => option.Part is CarPart.PowerUnit or CarPart.Gearbox or CarPart.Ers or CarPart.Cooling);
        }

        return suggestions;
    }

    /// <summary>The area the best aero upgrade helps most, so the aero chief backs the part on the build if there is one.</summary>
    private static CarArea AeroBest(IReadOnlyList<Option> options)
    {
        Option? best = options
            .Where(option => option.Part is CarPart.FrontWing or CarPart.RearWing or CarPart.Floor)
            .OrderByDescending(option => option.Building)
            .ThenByDescending(option => option.LapGain)
            .FirstOrDefault();
        return best is null
            ? CarArea.FastCorners
            : best.Gains.OrderByDescending(pair => pair.Value).ThenBy(pair => pair.Key).First().Key;
    }

    /// <summary>Seconds a lap the car loses to the field average in a lap-time area (0 for tyre care and reliability).</summary>
    private static double DeficitSeconds(CarArea area, int versusAverage)
    {
        if (versusAverage >= 0 || area is CarArea.TyreCare or CarArea.Reliability)
        {
            return 0;
        }

        double share = SeasonCalendar.Circuits.Average(circuit =>
        {
            (double straight, double slow, double fast, double braking) = circuit.Character.LapMix();
            return area switch
            {
                CarArea.Straights => straight,
                CarArea.SlowCorners => slow,
                CarArea.FastCorners => fast,
                _ => braking
            };
        });
        // The car is 45% of sector pace; each pace point is SecondsPerPacePoint a lap.
        return -versusAverage * share * 0.45 * RaceSimulation.SecondsPerPacePoint;
    }

    private static CarAttributes Apply(CarAttributes car, PartSpec fitted, PartSpec spec)
    {
        Dictionary<CarAttribute, int> values = car.ToDictionary();
        foreach (CarAttribute attribute in CarAttributes.All)
        {
            values[attribute] += spec.Deltas.GetValueOrDefault(attribute) - fitted.Deltas.GetValueOrDefault(attribute);
        }

        return CarAttributes.FromValues(values);
    }

    private sealed record Option(
        CarPart Part,
        PartSpec Spec,
        IReadOnlyDictionary<CarArea, double> Gains,
        double LapGain,
        bool Building,
        int? ReadyIn,
        string? BlockReason);
}
