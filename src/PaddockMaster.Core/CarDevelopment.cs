namespace PaddockMaster.Core;

/// <summary>The physical parts of a car. Each wears out, can be replaced, and has its own upgrade tree.</summary>
public enum CarPart
{
    PowerUnit,
    Gearbox,
    FrontWing,
    RearWing,
    Floor,
    Suspension,
    Brakes,
    Cooling,
    Ers
}

/// <summary>A part as it sits on the car: which spec is fitted and how worn it is (100 = new).</summary>
public sealed record FittedPart(CarPart Part, string Spec, int Condition);

/// <summary>A spec being designed and built. Paid for up front; resolves after the last race.</summary>
public sealed record PartProject(
    CarPart Part,
    string Spec,
    int RacesRemaining,
    int TotalRaces,
    int Cost,
    int SuccessChance);

/// <summary>
/// One version of a part. <see cref="Deltas"/> are the totals against the
/// original v1 part, so the fitted spec alone says what the part adds.
/// </summary>
public sealed record PartSpec(
    CarPart Part,
    string Id,
    string Name,
    string? Parent,
    IReadOnlyDictionary<CarAttribute, int> Deltas,
    int Cost,
    int BuildRaces,
    double WearFactor,
    string Summary)
{
    public string Label => Name.Length == 0 ? Id : $"{Id} {Name}";

    public int Tier => Id.Length > 1 && char.IsDigit(Id[1]) ? Id[1] - '0' : 1;
}

/// <summary>What happened to one part or project after a race.</summary>
public sealed record PartRaceReport(
    IReadOnlyList<FittedPart> Parts,
    IReadOnlyList<PartProject> Projects,
    IReadOnlyList<(PartProject Project, bool Succeeded, int Refund)> Finished);

/// <summary>
/// Rules for car parts: the spec catalogue, wear, replacement, development
/// projects and how all of it changes the attributes the race uses.
/// </summary>
public static class CarDevelopment
{
    public const string BaseSpec = "v1";

    /// <summary>Below this condition a part starts to cost reliability.</summary>
    public const int WornThreshold = 30;

    private sealed record PartInfo(
        string Name,
        int WearPerRace,
        int ReplaceCost,
        int TierCost,
        string Facility);

    private static readonly IReadOnlyDictionary<CarPart, PartInfo> Info = new Dictionary<CarPart, PartInfo>
    {
        [CarPart.PowerUnit] = new("Power unit", 13, 420_000, 900_000, "Factory"),
        [CarPart.Gearbox] = new("Gearbox", 15, 220_000, 500_000, "Factory"),
        [CarPart.FrontWing] = new("Front wing", 9, 140_000, 550_000, "Wind Tunnel"),
        [CarPart.RearWing] = new("Rear wing", 8, 150_000, 550_000, "Wind Tunnel"),
        [CarPart.Floor] = new("Floor", 7, 300_000, 800_000, "Wind Tunnel"),
        [CarPart.Suspension] = new("Suspension", 11, 180_000, 600_000, "Factory"),
        [CarPart.Brakes] = new("Brakes", 13, 120_000, 450_000, "Factory"),
        [CarPart.Cooling] = new("Cooling", 9, 100_000, 400_000, "Factory"),
        [CarPart.Ers] = new("ERS", 11, 260_000, 700_000, "Factory")
    };

    public static IReadOnlyList<CarPart> AllParts { get; } = Enum.GetValues<CarPart>();

    public static IReadOnlyList<PartSpec> Catalog { get; } = BuildCatalog();

    public static string PartName(CarPart part) => Info[part].Name;

    public static int ReplaceCost(CarPart part) => Info[part].ReplaceCost;

    /// <summary>The facility that speeds up and de-risks this part's development.</summary>
    public static string Facility(CarPart part) => Info[part].Facility;

    public static PartSpec Spec(CarPart part, string id)
    {
        return Catalog.FirstOrDefault(spec => spec.Part == part && spec.Id == id) ??
            Catalog.First(spec => spec.Part == part && spec.Id == BaseSpec);
    }

    public static IEnumerable<PartSpec> SpecsFor(CarPart part) => Catalog.Where(spec => spec.Part == part);

    /// <summary>The team's parts; teams from older saves start on new v1 parts.</summary>
    public static IReadOnlyList<FittedPart> PartsOf(Team team)
    {
        return AllParts
            .Select(part => team.Parts?.FirstOrDefault(fitted => fitted.Part == part) ??
                new FittedPart(part, BaseSpec, 100))
            .ToArray();
    }

    public static IReadOnlyList<PartProject> ProjectsOf(Team team) =>
        team.PartProjects ?? Array.Empty<PartProject>();

    /// <summary>Project slots: two, or three once the factory reaches level 3.</summary>
    public static int Slots(Team team) => FacilityRules.ProjectSlots(FacilityLevel(team, FacilityRules.Factory));

    /// <summary>Specs that can be started now: children of the fitted spec, not already being built.</summary>
    public static IReadOnlyList<PartSpec> Available(Team team, CarPart part)
    {
        FittedPart fitted = PartsOf(team).First(item => item.Part == part);
        bool building = ProjectsOf(team).Any(project => project.Part == part);
        return building
            ? Array.Empty<PartSpec>()
            : SpecsFor(part).Where(spec => spec.Parent == fitted.Spec).ToArray();
    }

    /// <summary>Why a spec cannot be started, or null when it can.</summary>
    public static string? BlockReason(Team team, PartSpec spec)
    {
        FittedPart fitted = PartsOf(team).First(item => item.Part == spec.Part);
        if (spec.Id == fitted.Spec)
        {
            return "This spec is already fitted.";
        }

        if (ProjectsOf(team).Any(project => project.Part == spec.Part))
        {
            return $"The {PartName(spec.Part).ToLowerInvariant()} already has a project running.";
        }

        if (spec.Parent != fitted.Spec)
        {
            if (IsOnPath(spec.Part, fitted.Spec, spec.Id))
            {
                return "Already part of the fitted design.";
            }

            // Fitted spec is an ancestor of the parent: the parent comes first.
            return spec.Parent is not null && IsOnPath(spec.Part, spec.Parent, fitted.Spec)
                ? $"Locked: build {spec.Parent} first."
                : "Closed: the fitted design went another way.";
        }

        if (SlotsFreeIn(team) is int races)
        {
            return $"Slots full: next free in {races} race{(races == 1 ? string.Empty : "s")}.";
        }

        return null;
    }

    /// <summary>Races until a project slot opens when all of them are taken; null when one is free now.</summary>
    public static int? SlotsFreeIn(Team team) =>
        ProjectsOf(team).Count < Slots(team) ? null : ProjectsOf(team).Min(project => project.RacesRemaining);

    /// <summary>Chance of success in percent, from the supporting facility and the staff.</summary>
    public static int SuccessChance(Team team, PartSpec spec)
    {
        int baseChance = spec.WearFactor < 1 ? 90 : spec.Tier >= 3 ? 65 : 75;
        int facility = FacilityRules.DevSuccess(FacilityLevel(team, Facility(spec.Part)));
        int staff = StaffRules.ProjectOddsFor(team, spec.Part);
        return Math.Clamp(baseChance + facility + staff, 35, 95);
    }

    /// <summary>Races to build; a level 4 supporting facility saves one.</summary>
    public static int BuildRaces(Team team, PartSpec spec)
    {
        int races = spec.BuildRaces - FacilityRules.RacesSaved(FacilityLevel(team, Facility(spec.Part))) -
            (StaffRules.EffectsOf(team).FasterBuilds ? 1 : 0);
        return Math.Max(1, races);
    }

    /// <summary>Condition lost per race at a circuit, before random variation.</summary>
    public static double WearPerRace(CarPart part, string spec, CircuitProfile circuit)
    {
        (double straight, double slow, double fast, double braking) = circuit.LapMix();
        double stress = part switch
        {
            CarPart.PowerUnit or CarPart.Ers or CarPart.RearWing => 0.6 + 1.6 * straight,
            CarPart.Gearbox => 0.6 + 1.6 * slow,
            CarPart.Brakes => 0.6 + 1.6 * braking,
            CarPart.FrontWing or CarPart.Floor => 0.6 + 1.6 * fast,
            CarPart.Suspension => circuit.TyreStress,
            CarPart.Cooling => circuit.Heat,
            _ => 1.0
        };
        if (part is CarPart.PowerUnit or CarPart.Cooling)
        {
            stress *= 0.5 + circuit.Heat / 2;
        }

        return Info[part].WearPerRace * Math.Clamp(stress, 0.75, 1.35) * Spec(part, spec).WearFactor;
    }

    /// <summary>Whole races the part should last at average wear.</summary>
    public static int RacesLeft(FittedPart part)
    {
        double wear = WearPerRace(part.Part, part.Spec, CircuitProfile.Neutral);
        return (int)Math.Floor(Math.Max(0, part.Condition - 5) / wear);
    }

    public static string Risk(int condition) => condition >= 50 ? "low" : condition >= 25 ? "med" : "HIGH";

    /// <summary>Reliability lost to worn parts: a point for every three below the threshold, at most 20.</summary>
    public static int WearPenalty(IEnumerable<FittedPart> parts)
    {
        return Math.Min(20, parts.Sum(part => Math.Max(0, WornThreshold - part.Condition) / 3));
    }

    /// <summary>
    /// Extra chance, in 1/10000 per lap, that a worn part breaks. It grows
    /// with the square of the wear below the threshold: a part at 20% fails
    /// about one race in fourteen, one at 10% about one in four, and one at
    /// 0% about every other race.
    /// </summary>
    public static int FailureRisk(Team team)
    {
        // A good chief mechanic keeps worn parts going longer.
        return (int)Math.Round(StaffRules.EffectsOf(team).FailureRiskScale * PartsOf(team).Sum(part =>
        {
            int worn = Math.Max(0, WornThreshold - part.Condition);
            return worn * worn * 0.35;
        }));
    }

    /// <summary>Attribute changes from fitted specs, plus the reliability lost to wear.</summary>
    public static Dictionary<CarAttribute, int> AttributeDeltas(Team team)
    {
        IReadOnlyList<FittedPart> parts = PartsOf(team);
        var deltas = CarAttributes.All.ToDictionary(attribute => attribute, _ => 0);
        foreach (FittedPart part in parts)
        {
            foreach ((CarAttribute attribute, int value) in Spec(part.Part, part.Spec).Deltas)
            {
                deltas[attribute] += value;
            }
        }

        deltas[CarAttribute.Reliability] -= WearPenalty(parts);
        return deltas;
    }

    /// <summary>
    /// Lap time change (seconds, negative is faster) from swapping the fitted
    /// spec for <paramref name="spec"/>, on a car with <paramref name="car"/> attributes.
    /// </summary>
    public static double LapTimeEffect(CarAttributes car, PartSpec fitted, PartSpec spec, CircuitProfile circuit)
    {
        Dictionary<CarAttribute, int> values = car.ToDictionary();
        foreach (CarAttribute attribute in CarAttributes.All)
        {
            values[attribute] += spec.Deltas.GetValueOrDefault(attribute) -
                fitted.Deltas.GetValueOrDefault(attribute);
        }

        double before = CarPerformance.LapScore(car, circuit);
        double after = CarPerformance.LapScore(CarAttributes.FromValues(values), circuit);
        // A point of lap score is worth 0.45 pace points on the race's reference lap.
        return -(after - before) * 0.45 * RaceSimulation.SecondsPerPacePoint;
    }

    /// <summary>Wears every part and moves projects on by one race.</summary>
    public static PartRaceReport AfterRace(Team team, CircuitProfile circuit, SeededRandom random)
    {
        double care = StaffRules.EffectsOf(team).PartWearScale;
        var parts = PartsOf(team)
            .Select(part =>
            {
                double wear = WearPerRace(part.Part, part.Spec, circuit) * care * (0.85 + random.NextInt(0, 31) / 100d);
                return part with { Condition = Math.Max(0, part.Condition - (int)Math.Round(wear)) };
            })
            .ToList();
        var running = new List<PartProject>();
        var finished = new List<(PartProject, bool, int)>();
        foreach (PartProject project in ProjectsOf(team))
        {
            PartProject next = project with { RacesRemaining = project.RacesRemaining - 1 };
            if (next.RacesRemaining > 0)
            {
                running.Add(next);
                continue;
            }

            bool succeeded = random.NextInt(0, 100) < project.SuccessChance;
            if (succeeded)
            {
                int index = parts.FindIndex(part => part.Part == project.Part);
                parts[index] = new FittedPart(project.Part, project.Spec, 100);
            }

            finished.Add((next, succeeded, succeeded ? 0 : project.Cost / 2));
        }

        return new PartRaceReport(parts, running, finished);
    }

    /// <summary>
    /// The project an AI team would start next, or null: the available spec
    /// with the best average lap time gain per rand, if it can pay for it.
    /// </summary>
    public static PartSpec? BestAiProject(Team team, CarAttributes car, long spendable)
    {
        if (ProjectsOf(team).Count >= Slots(team))
        {
            return null;
        }

        IReadOnlyList<FittedPart> parts = PartsOf(team);
        return AllParts
            .SelectMany(part => Available(team, part))
            .Where(spec => spec.Cost <= spendable)
            .Select(spec =>
            {
                PartSpec fitted = Spec(spec.Part, parts.First(part => part.Part == spec.Part).Spec);
                double gain = -SeasonCalendar.Circuits
                    .Average(circuit => LapTimeEffect(car, fitted, spec, circuit.Character));
                double reliability = (spec.Deltas.GetValueOrDefault(CarAttribute.Reliability) -
                    fitted.Deltas.GetValueOrDefault(CarAttribute.Reliability)) * 0.01;
                // Each team has its own taste in parts, so the field develops differently.
                double taste = 0.75 + StableHash(team.Name + spec.Part) % 50 / 100d;
                return (Spec: spec, Value: taste * (gain + reliability) / (spec.Cost / 1_000_000d));
            })
            .Where(item => item.Value > 0)
            .OrderByDescending(item => item.Value)
            .ThenBy(item => item.Spec.Part)
            .ThenBy(item => item.Spec.Id, StringComparer.Ordinal)
            .Select(item => item.Spec)
            .FirstOrDefault();
    }

    private static int StableHash(string text)
    {
        int hash = 17;
        foreach (char character in text)
        {
            hash = unchecked((hash * 31) + character);
        }

        return hash & int.MaxValue;
    }

    private static int FacilityLevel(Team team, string name) =>
        team.Facilities.FirstOrDefault(facility => facility.Name == name)?.Level ?? 1;

    private static bool IsOnPath(CarPart part, string from, string ancestor)
    {
        string? current = from;
        while (current is not null)
        {
            if (current == ancestor)
            {
                return true;
            }

            current = Spec(part, current).Parent;
        }

        return false;
    }

    private static IReadOnlyList<PartSpec> BuildCatalog()
    {
        var specs = new List<PartSpec>();

        void Tree(
            CarPart part,
            (string Name, string Summary, (CarAttribute, int)[] Deltas) a,
            (string Name, string Summary, (CarAttribute, int)[] Deltas) a3,
            (string Name, string Summary, (CarAttribute, int)[] Deltas) b,
            (string Name, string Summary, (CarAttribute, int)[] Deltas) b3,
            (string Summary, (CarAttribute, int)[] Deltas) durable)
        {
            int cost = Info[part].TierCost;
            static IReadOnlyDictionary<CarAttribute, int> D((CarAttribute, int)[] deltas) =>
                deltas.ToDictionary(item => item.Item1, item => item.Item2);

            specs.Add(new PartSpec(part, BaseSpec, string.Empty, null, D(Array.Empty<(CarAttribute, int)>()), 0, 0, 1.0, "The original part."));
            specs.Add(new PartSpec(part, "v2a", a.Name, BaseSpec, D(a.Deltas), cost, 3, 1.0, a.Summary));
            specs.Add(new PartSpec(part, "v3a", a3.Name, "v2a", D(a3.Deltas), cost * 8 / 5, 4, 1.05, a3.Summary));
            specs.Add(new PartSpec(part, "v2b", b.Name, BaseSpec, D(b.Deltas), cost, 3, 1.0, b.Summary));
            specs.Add(new PartSpec(part, "v3b", b3.Name, "v2b", D(b3.Deltas), cost * 8 / 5, 4, 1.05, b3.Summary));
            specs.Add(new PartSpec(part, "v2c", "DURABLE", BaseSpec, D(durable.Deltas), cost / 2, 2, 0.7, durable.Summary));
        }

        const CarAttribute Power = CarAttribute.EnginePower;
        const CarAttribute Downforce = CarAttribute.Downforce;
        const CarAttribute Drag = CarAttribute.DragEfficiency;
        const CarAttribute Grip = CarAttribute.MechanicalGrip;
        const CarAttribute Slow = CarAttribute.LowSpeedHandling;
        const CarAttribute Fast = CarAttribute.HighSpeedHandling;
        const CarAttribute Brakes = CarAttribute.Braking;
        const CarAttribute Tyres = CarAttribute.TyreManagement;
        const CarAttribute Fuel = CarAttribute.FuelEfficiency;
        const CarAttribute Ers = CarAttribute.EnergyRecovery;
        const CarAttribute Cooling = CarAttribute.Cooling;
        const CarAttribute Reliability = CarAttribute.Reliability;

        Tree(CarPart.PowerUnit,
            ("HIGH OUTPUT", "More power, thirstier on fuel.", new[] { (Power, 4), (Fuel, -2) }),
            ("QUALI MODE", "Big power gain; drinks fuel and runs hot.", new[] { (Power, 7), (Fuel, -3), (Reliability, -1) }),
            ("EFFICIENT", "Burns less fuel for the same power.", new[] { (Fuel, 4), (Power, 1) }),
            ("LEAN BURN", "Much lower fuel use, a little more power.", new[] { (Fuel, 7), (Power, 2) }),
            ("Lasts longer and fails less often.", new[] { (Reliability, 4) }));
        Tree(CarPart.Gearbox,
            ("QUICK SHIFT", "Faster shifts out of slow corners; more fragile.", new[] { (Power, 2), (Slow, 2), (Reliability, -1) }),
            ("SEAMLESS", "Seamless shifts; strong out of hairpins, fragile.", new[] { (Power, 3), (Slow, 4), (Reliability, -2) }),
            ("SMOOTH", "Gentle torque delivery for traction and tyres.", new[] { (Grip, 3), (Tyres, 1) }),
            ("TORQUE MAP", "Best traction and kindest on tyres.", new[] { (Grip, 5), (Tyres, 3) }),
            ("Lasts longer and fails less often.", new[] { (Reliability, 4) }));
        Tree(CarPart.FrontWing,
            ("HIGH LOAD", "More front grip in fast corners; a little drag.", new[] { (Downforce, 3), (Fast, 2), (Drag, -1) }),
            ("OUTWASH", "Strong in fast corners, slower on straights.", new[] { (Downforce, 5), (Fast, 4), (Drag, -2) }),
            ("SLIPPERY", "Less drag, sharper turn-in, less load.", new[] { (Drag, 3), (Slow, 1), (Downforce, -1) }),
            ("FLEXI", "Bends at speed: low drag, keeps slow-corner bite.", new[] { (Drag, 5), (Slow, 2), (Downforce, -1) }),
            ("Stiffer and tougher; a touch more stable.", new[] { (Reliability, 2), (Fast, 1) }));
        Tree(CarPart.RearWing,
            ("HIGH DOWNFORCE", "Grips harder in corners, slower on straights.", new[] { (Downforce, 4), (Drag, -2) }),
            ("BEAM WING", "Maximum rear load for twisty tracks.", new[] { (Downforce, 7), (Fast, 2), (Drag, -3) }),
            ("LOW DRAG", "Faster on straights, less grip in corners.", new[] { (Drag, 4), (Downforce, -2) }),
            ("SPOON", "Very low drag for power tracks.", new[] { (Drag, 7), (Ers, 1), (Downforce, -3) }),
            ("Lasts longer and fails less often.", new[] { (Reliability, 3) }));
        Tree(CarPart.Floor,
            ("HIGH DOWNFORCE", "Grips harder in fast corners, slower on the straights.", new[] { (Downforce, 5), (Drag, -2) }),
            ("GROUND EFFECT", "Huge load from the floor; best in fast sweepers.", new[] { (Downforce, 8), (Fast, 3), (Drag, -2) }),
            ("LOW DRAG", "A slippery floor for straights.", new[] { (Drag, 4), (Downforce, -2) }),
            ("SLIPSTREAM", "Very low drag; helps the battery on straights.", new[] { (Drag, 7), (Ers, 2), (Downforce, -2) }),
            ("Tougher floor edges; a little extra load.", new[] { (Reliability, 3), (Downforce, 1) }));
        Tree(CarPart.Suspension,
            ("MECHANICAL GRIP", "Soft and grippy in slow corners; works tyres harder.", new[] { (Grip, 3), (Slow, 2), (Tyres, -1) }),
            ("ACTIVE DAMPING", "Best traction and slow-corner speed.", new[] { (Grip, 5), (Slow, 4), (Tyres, -1) }),
            ("STABLE PLATFORM", "Holds the aero steady in fast corners.", new[] { (Fast, 3), (Downforce, 1), (Grip, -1) }),
            ("STIFF PLATFORM", "Rock-steady at speed, skittish in slow turns.", new[] { (Fast, 5), (Downforce, 3), (Grip, -2) }),
            ("Kinder on tyres and longer lasting.", new[] { (Tyres, 4), (Reliability, 2) }));
        Tree(CarPart.Brakes,
            ("BIG STOPPERS", "Brakes later; the bigger discs run hot.", new[] { (Brakes, 4), (Cooling, -2) }),
            ("CARBON PLUS", "The latest braking, hotter still.", new[] { (Brakes, 7), (Cooling, -2) }),
            ("LIGHTWEIGHT", "Lighter corners for slow turns.", new[] { (Brakes, 2), (Slow, 2) }),
            ("BRAKE-BY-WIRE", "Smarter braking that harvests more energy.", new[] { (Brakes, 3), (Slow, 2), (Ers, 3) }),
            ("Runs cooler and lasts longer.", new[] { (Reliability, 2), (Cooling, 2) }));
        Tree(CarPart.Cooling,
            ("TIGHT PACKAGE", "Slimmer sidepods: less drag, runs hotter.", new[] { (Drag, 3), (Downforce, 1), (Cooling, -3) }),
            ("SIZE ZERO", "Tiny sidepods; fast but hot in the heat.", new[] { (Drag, 5), (Downforce, 2), (Cooling, -5) }),
            ("BIG DUCTS", "Keeps the car cool; a little drag.", new[] { (Cooling, 5), (Drag, -1) }),
            ("HEAT EXCHANGER", "Cool and reliable in any heat.", new[] { (Cooling, 8), (Reliability, 2), (Drag, -1) }),
            ("Lasts longer and fails less often.", new[] { (Reliability, 4) }));
        Tree(CarPart.Ers,
            ("HIGH HARVEST", "Charges the battery faster; more fragile.", new[] { (Ers, 4), (Reliability, -1) }),
            ("DUAL MGU", "Much more harvest and some extra power.", new[] { (Ers, 7), (Power, 2), (Reliability, -2) }),
            ("LIGHTWEIGHT", "Lighter system: a bit of everything.", new[] { (Ers, 2), (Power, 1), (Fuel, 1) }),
            ("SMART DEPLOY", "Spends energy better and saves fuel.", new[] { (Ers, 4), (Fuel, 3), (Power, 1) }),
            ("Lasts longer and fails less often.", new[] { (Reliability, 4) }));
        return specs;
    }
}
