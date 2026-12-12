namespace PaddockMaster.Core;

public sealed record PartSnapshot(
    CarPart Part,
    string Name,
    string Spec,
    int Condition,
    int RacesLeft,
    string Risk,
    int ReplaceCost,
    bool Building);

public sealed record PartProjectSnapshot(
    CarPart Part,
    string PartName,
    string Spec,
    string SpecName,
    string Changes,
    int RacesRemaining,
    int TotalRaces,
    int SuccessChance);

/// <summary>The car's parts and development work, with the next circuit's key attributes.</summary>
public sealed record CarDevelopmentSnapshot(
    IReadOnlyList<PartSnapshot> Parts,
    IReadOnlyList<PartProjectSnapshot> Projects,
    int Slots,
    string? NextCircuit,
    string? NextCircuitCode,
    IReadOnlyList<CarAttribute> KeyAttributes);

public enum SpecStatus
{
    /// <summary>On the car now.</summary>
    Fitted,

    /// <summary>An earlier step of the fitted design.</summary>
    Built,

    /// <summary>Can be started now.</summary>
    Available,

    /// <summary>A project is building it.</summary>
    Building,

    /// <summary>Needs its parent built first.</summary>
    Locked,

    /// <summary>The fitted design went another way.</summary>
    Closed
}

public sealed record CircuitLapEffect(string Code, double Seconds);

public sealed record SpecNodeSnapshot(
    string Id,
    string Name,
    string? Parent,
    int Tier,
    SpecStatus Status,
    string Changes,
    string Summary,
    int Cost,
    int BuildRaces,
    int SuccessChance,
    string? BlockReason,
    IReadOnlyList<CircuitLapEffect> LapEffects);

/// <summary>One part's upgrade tree, seen from the spec fitted now.</summary>
public sealed record PartTreeSnapshot(
    CarPart Part,
    string Name,
    string FittedSpec,
    string FittedName,
    int Condition,
    string FittedChanges,
    IReadOnlyList<SpecNodeSnapshot> Specs,
    string Facility,
    int FacilityLevel,
    bool CanStart);

public static class CarDevelopmentView
{
    public static string ShortName(CarAttribute attribute) => attribute switch
    {
        CarAttribute.EnginePower => "power",
        CarAttribute.Downforce => "downforce",
        CarAttribute.DragEfficiency => "drag eff",
        CarAttribute.MechanicalGrip => "grip",
        CarAttribute.LowSpeedHandling => "low-speed",
        CarAttribute.HighSpeedHandling => "high-speed",
        CarAttribute.Braking => "braking",
        CarAttribute.TyreManagement => "tyre mgmt",
        CarAttribute.FuelEfficiency => "fuel eff",
        CarAttribute.EnergyRecovery => "ERS",
        CarAttribute.Cooling => "cooling",
        CarAttribute.Reliability => "reliability",
        _ => attribute.ToString()
    };

    /// <summary>"downforce +5 drag eff -2": the change from one spec to another, biggest first.</summary>
    public static string Changes(PartSpec from, PartSpec to)
    {
        string text = string.Join(" ", CarAttributes.All
            .Select(attribute => (Attribute: attribute,
                Delta: to.Deltas.GetValueOrDefault(attribute) - from.Deltas.GetValueOrDefault(attribute)))
            .Where(item => item.Delta != 0)
            .OrderByDescending(item => item.Delta)
            .ThenBy(item => item.Attribute)
            .Select(item => $"{ShortName(item.Attribute)} {item.Delta:+0;-0}"));
        if (to.WearFactor < from.WearFactor)
        {
            text += (text.Length > 0 ? " " : string.Empty) + "life +" +
                (int)Math.Round((from.WearFactor / to.WearFactor - 1) * 100) + "%";
        }

        return text.Length == 0 ? "no change" : text;
    }

    public static CarDevelopmentSnapshot Build(Team team, Circuit? nextCircuit)
    {
        IReadOnlyList<PartProject> projects = CarDevelopment.ProjectsOf(team);
        PartSnapshot[] parts = CarDevelopment.PartsOf(team)
            .Select(part => new PartSnapshot(
                part.Part,
                CarDevelopment.PartName(part.Part),
                part.Spec,
                part.Condition,
                CarDevelopment.RacesLeft(part),
                CarDevelopment.Risk(part.Condition),
                CarDevelopment.ReplaceCost(part.Part),
                projects.Any(project => project.Part == part.Part)))
            .ToArray();
        PartProjectSnapshot[] projectViews = projects
            .Select(project =>
            {
                PartSpec spec = CarDevelopment.Spec(project.Part, project.Spec);
                PartSpec fitted = CarDevelopment.Spec(
                    project.Part,
                    parts.First(part => part.Part == project.Part).Spec);
                return new PartProjectSnapshot(
                    project.Part,
                    CarDevelopment.PartName(project.Part),
                    spec.Id,
                    spec.Name,
                    Changes(fitted, spec),
                    project.RacesRemaining,
                    project.TotalRaces,
                    project.SuccessChance);
            })
            .ToArray();
        return new CarDevelopmentSnapshot(
            parts,
            projectViews,
            CarDevelopment.Slots(team),
            nextCircuit?.Name,
            nextCircuit?.Code,
            (nextCircuit?.Character ?? CircuitProfile.Neutral).KeyAttributes());
    }

    public static PartTreeSnapshot BuildTree(Team team, CarAttributes car, CarPart part)
    {
        FittedPart fitted = CarDevelopment.PartsOf(team).First(item => item.Part == part);
        PartSpec fittedSpec = CarDevelopment.Spec(part, fitted.Spec);
        PartSpec baseSpec = CarDevelopment.Spec(part, CarDevelopment.BaseSpec);
        PartProject? building = CarDevelopment.ProjectsOf(team).FirstOrDefault(project => project.Part == part);
        SpecNodeSnapshot[] specs = CarDevelopment.SpecsFor(part)
            .Where(spec => spec.Parent is not null)
            .Select(spec =>
            {
                string? reason = CarDevelopment.BlockReason(team, spec);
                SpecStatus status = spec.Id == fitted.Spec ? SpecStatus.Fitted
                    : building?.Spec == spec.Id ? SpecStatus.Building
                    : reason is null ? SpecStatus.Available
                    : reason.StartsWith("Already", StringComparison.Ordinal) ? SpecStatus.Built
                    : reason.StartsWith("Locked", StringComparison.Ordinal) ? SpecStatus.Locked
                    : reason.StartsWith("Closed", StringComparison.Ordinal) ? SpecStatus.Closed
                    : spec.Parent == fitted.Spec ? SpecStatus.Available
                    : SpecStatus.Locked;
                return new SpecNodeSnapshot(
                    spec.Id,
                    spec.Name,
                    spec.Parent,
                    spec.Tier,
                    status,
                    Changes(fittedSpec, spec),
                    spec.Summary,
                    spec.Cost,
                    CarDevelopment.BuildRaces(team, spec),
                    CarDevelopment.SuccessChance(team, spec),
                    reason,
                    SeasonCalendar.Circuits
                        .Select(circuit => new CircuitLapEffect(
                            circuit.Code,
                            CarDevelopment.LapTimeEffect(car, fittedSpec, spec, circuit.Character)))
                        .ToArray());
            })
            .ToArray();
        string facility = CarDevelopment.Facility(part);
        return new PartTreeSnapshot(
            part,
            CarDevelopment.PartName(part),
            fitted.Spec,
            fittedSpec.Name,
            fitted.Condition,
            Changes(baseSpec, fittedSpec),
            specs,
            facility,
            team.Facilities.FirstOrDefault(item => item.Name == facility)?.Level ?? 1,
            building is null);
    }
}
