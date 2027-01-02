namespace PaddockMaster.Core;

/// <summary>A role on the staff, its department and how many seats it has.</summary>
public sealed record StaffRoleInfo(string Name, string Short, string Department, int Seats);

/// <summary>A rival's offer for one of your staff, waiting for your answer.</summary>
public sealed record StaffOffer(
    Guid StaffId,
    Guid TeamId,
    string TeamName,
    int SalaryPerRace,
    int Round);

/// <summary>
/// What the whole staff does for the team. Every number here changes the
/// race or the factory; an empty seat counts as a weak stand-in.
/// </summary>
public sealed record StaffEffects(
    int ProjectOdds,
    int AeroOdds,
    int PowertrainOdds,
    int ChassisOdds,
    bool FasterBuilds,
    IReadOnlyDictionary<CarAttribute, int> AttributeDeltas,
    int Car1Pace,
    int Car2Pace,
    int Strategy,
    double PitStopDelta,
    int PitErrorPerMille,
    double TyreWearScale,
    int PenaltyPerMille,
    double PartWearScale,
    double FailureRiskScale,
    double OperationsCostScale,
    int Hr);

/// <summary>
/// The twelve staff roles (thirteen seats: a race engineer per car), how
/// staff are generated and paid, what each role does, and how staff move
/// between teams.
/// </summary>
public static class StaffRules
{
    public const string TechnicalDirector = "Technical Director";
    public const string ChiefAerodynamicist = "Chief Aerodynamicist";
    public const string VehicleDynamics = "Vehicle Dynamics Engineer";
    public const string Powertrain = "Powertrain Engineer";
    public const string RaceEngineer = "Race Engineer";
    public const string HeadOfStrategy = "Head of Race Strategy";
    public const string PitCrewChief = "Pit Crew Chief";
    public const string TyrePerformance = "Tyre Performance Engineer";
    public const string SportingDirector = "Sporting Director";
    public const string ChiefMechanic = "Chief Mechanic";
    public const string TeamOperations = "Team Operations Manager";
    public const string HrRecruitment = "HR & Recruitment Manager";

    /// <summary>The rating an empty seat counts as.</summary>
    public const int VacantRating = 30;

    /// <summary>Races in a new or renewed staff contract.</summary>
    public const int ContractRaces = 10;

    private static readonly System.Globalization.CultureInfo Invariant = System.Globalization.CultureInfo.InvariantCulture;

    /// <summary>Free agents the market keeps for each role.</summary>
    public const int CandidatesPerRole = 3;

    public static IReadOnlyList<StaffRoleInfo> Roles { get; } = new StaffRoleInfo[]
    {
        new(TechnicalDirector, "Technical Director", "TECHNICAL", 1),
        new(ChiefAerodynamicist, "Chief Aerodynamicist", "TECHNICAL", 1),
        new(VehicleDynamics, "Vehicle Dynamics", "TECHNICAL", 1),
        new(Powertrain, "Powertrain", "TECHNICAL", 1),
        new(RaceEngineer, "Race Engineer", "RACE OPERATIONS", 2),
        new(HeadOfStrategy, "Head of Strategy", "RACE OPERATIONS", 1),
        new(PitCrewChief, "Pit Crew Chief", "RACE OPERATIONS", 1),
        new(TyrePerformance, "Tyre Performance", "RACE OPERATIONS", 1),
        new(SportingDirector, "Sporting Director", "SPORTING", 1),
        new(ChiefMechanic, "Chief Mechanic", "SPORTING", 1),
        new(TeamOperations, "Team Operations", "MANAGEMENT", 1),
        new(HrRecruitment, "HR & Recruitment", "MANAGEMENT", 1)
    };

    /// <summary>Every seat in roster order. Seat is 1 or 2 for race engineers, 0 otherwise.</summary>
    public static IReadOnlyList<(string Role, int Seat)> Seats { get; } = Roles
        .SelectMany(role => role.Seats == 1
            ? new[] { (role.Name, 0) }
            : Enumerable.Range(1, role.Seats).Select(seat => (role.Name, seat)))
        .ToArray();

    public static StaffRoleInfo Role(string name) =>
        Roles.FirstOrDefault(role => role.Name == name) ?? new StaffRoleInfo(name, name, "OTHER", 1);

    public static Staff? Holder(Team team, string role, int seat = 0) =>
        team.Staff.FirstOrDefault(member => member.Role == role && member.Seat == seat);

    public static int RatingOf(Team team, string role, int seat = 0) =>
        Holder(team, role, seat)?.Rating ?? VacantRating;

    /// <summary>What a member of staff on <paramref name="rating"/> asks per race.</summary>
    public static int SalaryFor(int rating)
    {
        int above = Math.Max(0, rating - 30);
        return RoundTo(6_000 + above * above * 7, 1_000);
    }

    public static int Wages(Team team) => team.Staff.Sum(member => member.SalaryPerRace);

    /// <summary>Running the cars for one race; a good operations manager trims it.</summary>
    public static int RaceOperationsCost(Team team) =>
        (int)Math.Round(FinanceRules.RaceCost * EffectsOf(team).OperationsCostScale / 1_000d) * 1_000;

    /// <summary>What one race costs the team before any income: staff, race operations and the drivers' salaries.</summary>
    public static int RacingCost(Team team) =>
        Wages(team) + RaceOperationsCost(team) + DriverContractRules.GetContracts(team).Sum(contract => contract.SalaryPerRace);

    /// <summary>What a rival must pay to take staff still under contract.</summary>
    public static int ReleaseFee(Staff staff) =>
        RoundTo(staff.SalaryPerRace * Math.Clamp(staff.RacesRemaining, 2, 10) / 2, 10_000);

    /// <summary>Paid to staff let go before their contract ends: up to three races of salary.</summary>
    public static int Severance(Staff staff) => staff.SalaryPerRace * Math.Min(3, Math.Max(0, staff.RacesRemaining));

    // ---- Effects ---------------------------------------------------------

    public static StaffEffects EffectsOf(Team team)
    {
        int Rating(string role, int seat = 0) => RatingOf(team, role, seat);
        int Step(int rating) => (int)Math.Round((rating - 60) / 10d, MidpointRounding.AwayFromZero);

        var deltas = CarAttributes.All.ToDictionary(attribute => attribute, _ => 0);
        int aero = Step(Rating(ChiefAerodynamicist));
        deltas[CarAttribute.Downforce] += aero;
        deltas[CarAttribute.DragEfficiency] += aero;
        int dynamics = Step(Rating(VehicleDynamics));
        deltas[CarAttribute.MechanicalGrip] += dynamics;
        deltas[CarAttribute.LowSpeedHandling] += dynamics;
        deltas[CarAttribute.HighSpeedHandling] += dynamics;
        deltas[CarAttribute.TyreManagement] += dynamics;
        int power = Step(Rating(Powertrain));
        deltas[CarAttribute.EnginePower] += power;
        deltas[CarAttribute.EnergyRecovery] += power;
        deltas[CarAttribute.FuelEfficiency] += power;
        deltas[CarAttribute.Cooling] += power;

        int pit = Rating(PitCrewChief);
        int sporting = Rating(SportingDirector);
        int mechanic = Rating(ChiefMechanic);
        return new StaffEffects(
            ProjectOdds: Odds(Rating(TechnicalDirector), 4),
            AeroOdds: Odds(Rating(ChiefAerodynamicist), 5),
            PowertrainOdds: Odds(Rating(Powertrain), 5),
            ChassisOdds: Odds(Rating(VehicleDynamics), 5),
            FasterBuilds: Rating(TechnicalDirector) >= 85,
            AttributeDeltas: deltas,
            Car1Pace: Step(Rating(RaceEngineer, 1)),
            Car2Pace: Step(Rating(RaceEngineer, 2)),
            Strategy: Rating(HeadOfStrategy),
            PitStopDelta: Math.Round((60 - pit) * 0.04, 2),
            PitErrorPerMille: Math.Max(0, 75 - pit) * 4,
            TyreWearScale: 1 - (Rating(TyrePerformance) - 60) / 400d,
            PenaltyPerMille: Math.Max(0, 70 - sporting) * 2,
            PartWearScale: 1 - (mechanic - 60) / 300d,
            FailureRiskScale: Math.Max(0.3, 1 - (mechanic - 60) / 150d),
            OperationsCostScale: 1 - (Rating(TeamOperations) - 60) / 300d,
            Hr: Rating(HrRecruitment));
    }

    private static int Odds(int rating, int per) =>
        (int)Math.Round((rating - 60) / (double)per, MidpointRounding.AwayFromZero);

    /// <summary>The project success bonus a team's staff give a part.</summary>
    public static int ProjectOddsFor(Team team, CarPart part)
    {
        StaffEffects effects = EffectsOf(team);
        int department = part switch
        {
            CarPart.FrontWing or CarPart.RearWing or CarPart.Floor => effects.AeroOdds,
            CarPart.Suspension or CarPart.Brakes => effects.ChassisOdds,
            _ => effects.PowertrainOdds
        };
        return effects.ProjectOdds + department;
    }

    /// <summary>Driver pace added by the race engineer on car 1 or 2, working together included.</summary>
    public static int PaceBonus(Team team, int car) =>
        (car == 1 ? EffectsOf(team).Car1Pace : car == 2 ? EffectsOf(team).Car2Pace : 0) +
        JobRules.TogetherBonus(JobRules.RacesTogether(team, car));

    /// <summary>Plain words for what someone in <paramref name="role"/> on <paramref name="rating"/> does.</summary>
    public static IReadOnlyList<string> Describe(string role, int rating, int seat = 0)
    {
        int step = (int)Math.Round((rating - 60) / 10d, MidpointRounding.AwayFromZero);
        string Signed(int value) => value >= 0 ? $"+{value}" : value.ToString();
        string Percent(double value) => (value >= 0 ? "+" : string.Empty) + Math.Round(value * 100).ToString("0", Invariant) + "%";
        string Number(double value, string format) => value.ToString(format, Invariant);
        return role switch
        {
            TechnicalDirector => rating >= 85
                ? new[] { $"Project odds {Signed(Odds(rating, 4))}%", "Builds a race faster" }
                : new[] { $"Project odds {Signed(Odds(rating, 4))}%", "85+ builds a race faster" },
            ChiefAerodynamicist => new[] { $"Downforce, drag eff {Signed(step)}", $"Aero project odds {Signed(Odds(rating, 5))}%" },
            VehicleDynamics => new[] { $"Grip, handling, tyre mgmt {Signed(step)}", $"Suspension, brakes odds {Signed(Odds(rating, 5))}%" },
            Powertrain => new[] { $"Power, ERS, fuel, cooling {Signed(step)}", $"PU, gearbox, ERS odds {Signed(Odds(rating, 5))}%" },
            RaceEngineer => new[] { $"Car {(seat == 0 ? 1 : seat)} driver pace {Signed(step)}" },
            HeadOfStrategy => new[]
            {
                $"Weather calls in {(rating >= 75 ? 1 : rating >= 45 ? 2 : 3)} lap{(rating >= 75 ? string.Empty : "s")}",
                $"Fuel load {Percent(-(rating - 50) / 100d)}"
            },
            PitCrewChief => new[]
            {
                $"Pit stops {Number((60 - rating) * 0.04, "+0.0;-0.0;0.0")}s",
                $"Slow stop chance {Number(Math.Max(0, 75 - rating) * 0.4, "0.#")}%"
            },
            TyrePerformance => new[] { $"Tyre wear {Percent(-(rating - 60) / 400d)}" },
            SportingDirector => new[] { $"Penalty risk {Number(Math.Max(0, 70 - rating) * 0.2, "0.#")}% a stop" },
            ChiefMechanic => new[]
            {
                $"Part wear {Percent(-(rating - 60) / 300d)}",
                $"Worn-part breakdowns {Percent(Math.Max(0.3, 1 - (rating - 60) / 150d) - 1)}"
            },
            TeamOperations => new[] { $"Race running costs {Percent(-(rating - 60) / 300d)}" },
            HrRecruitment => new[]
            {
                ScoutSpread(rating) == 0 ? "Scouts see true ratings" : $"Scouting within ±{ScoutSpread(rating)}",
                $"Wage demands {Percent(-(rating - 60) / 400d)}",
                $"Rival offers {Percent(-(rating - 50) / 100d)}"
            },
            _ => Array.Empty<string>()
        };
    }

    // ---- Scouting --------------------------------------------------------

    /// <summary>How far off a scouted rating can be: 0 with an HR manager of 80 or more.</summary>
    public static int ScoutSpread(int hrRating) => Math.Max(0, (80 - hrRating) / 5);

    /// <summary>The rating your scouts report for someone not on your staff.</summary>
    public static int ScoutedRating(Staff staff, int hrRating)
    {
        int spread = ScoutSpread(hrRating);
        if (spread == 0)
        {
            return staff.Rating;
        }

        int error = StableHash(staff.Id.ToString()) % (spread * 2 + 1) - spread;
        return Math.Clamp(staff.Rating + error, 20, 99);
    }

    /// <summary>What someone asks to join you; rivals' staff want a fifth more.</summary>
    public static int AskingSalary(Staff staff, bool fromRival, int hrRating)
    {
        double factor = (fromRival ? 1.2 : 1.0) * (1 - (hrRating - 60) / 400d);
        return RoundTo((int)(SalaryFor(staff.Rating) * factor), 1_000);
    }

    // ---- Generation ------------------------------------------------------

    /// <summary>
    /// Brings a team's staff up to the full thirteen seats: old roles are
    /// renamed, empty seats filled around the team's level, and contracts,
    /// wages and ages given to anyone without them. Deterministic per team.
    /// </summary>
    public static Team EnsureRoster(Team team, int level)
    {
        var random = new SeededRandom(StableHash($"roster:{team.Id}"));
        var staff = team.Staff
            .Select(member => member.Role switch
            {
                "Chief Engineer" => member with { Role = TechnicalDirector },
                "Race Strategist" => member with { Role = HeadOfStrategy },
                _ => member
            })
            .ToList();
        foreach ((string role, int seat) in Seats)
        {
            if (staff.Any(member => member.Role == role && member.Seat == seat))
            {
                continue;
            }

            int rating = Math.Clamp(level + random.NextInt(-12, 9), 35, 92);
            staff.Add(Generate(random, role, seat, rating));
        }

        // Anyone in a role the game no longer has, or a second holder of a seat, leaves.
        staff = staff
            .Where(member => Seats.Contains((member.Role, member.Seat)))
            .GroupBy(member => (member.Role, member.Seat))
            .Select(group => group.First())
            .Select(member => Complete(member, random))
            .OrderBy(member => SeatIndex(member.Role, member.Seat))
            .ToList();
        return team with { Staff = staff };
    }

    private static Staff Complete(Staff member, SeededRandom random) => member with
    {
        SalaryPerRace = member.SalaryPerRace > 0 ? member.SalaryPerRace : SalaryFor(member.Rating),
        RacesRemaining = member.RacesRemaining > 0 ? member.RacesRemaining : random.NextInt(4, 13),
        Age = member.Age > 0 ? member.Age : random.NextInt(28, 61)
    };

    public static int SeatIndex(string role, int seat)
    {
        for (int index = 0; index < Seats.Count; index++)
        {
            if (Seats[index] == (role, seat))
            {
                return index;
            }
        }

        return Seats.Count;
    }

    /// <summary>A person's name that is always the same for the same key, without using the game's dice.</summary>
    internal static string PersonName(string key)
    {
        var random = new SeededRandom(StableHash($"name:{key}"));
        return $"{FirstNames[random.NextInt(0, FirstNames.Length)]} {LastNames[random.NextInt(0, LastNames.Length)]}";
    }

    /// <summary>
    /// Gives staff from older saves a person's name: rivals' senior staff were
    /// called after their team ("Ion Racing Chief Engineer"), and one surname
    /// was a real team's.
    /// </summary>
    internal static Staff WithPersonName(Staff member)
    {
        if (member.Name.EndsWith(" Chief Engineer", StringComparison.Ordinal) ||
            member.Name.EndsWith(" Race Strategist", StringComparison.Ordinal))
        {
            return member with { Name = PersonName(member.Name) };
        }

        return member.Name.EndsWith(" Haas", StringComparison.Ordinal)
            ? member with { Name = member.Name[..^"Haas".Length] + "Vogel" }
            : member;
    }

    /// <summary>
    /// <paramref name="name"/> if nobody has it, else the next free name after
    /// it in a fixed order. The name it returns is added to <paramref name="taken"/>.
    /// </summary>
    internal static string Unique(string name, ISet<string> taken)
    {
        int count = FirstNames.Length * LastNames.Length;
        int start = StableHash(name) % count;
        string free = name;
        // The step shares no factor with the 900 names, so it tries them all.
        for (int tries = 0; taken.Contains(free) && tries < count; tries++)
        {
            int index = (start + tries * 371) % count;
            free = $"{FirstNames[index / LastNames.Length]} {LastNames[index % LastNames.Length]}";
        }

        taken.Add(free);
        return free;
    }

    /// <summary>A new member of staff with a generated name, age and contract.</summary>
    /// <param name="taken">Names already in use: a clash gets the next free one, without more dice.</param>
    public static Staff Generate(SeededRandom random, string role, int seat, int rating, ISet<string>? taken = null)
    {
        string name = $"{FirstNames[random.NextInt(0, FirstNames.Length)]} {LastNames[random.NextInt(0, LastNames.Length)]}";
        if (taken is not null)
        {
            name = Unique(name, taken);
        }

        return new Staff(
            random.NextGuid(),
            name,
            role,
            rating,
            rating,
            rating,
            rating,
            seat,
            SalaryFor(rating),
            random.NextInt(4, 13),
            random.NextInt(28, 61));
    }

    /// <summary>
    /// Tops the market up to <see cref="CandidatesPerRole"/> free agents per
    /// role. A better HR manager finds better candidates. Nobody new shares a
    /// name with someone on the market or in <paramref name="employed"/>.
    /// </summary>
    public static IReadOnlyList<Staff> RefreshMarket(
        IReadOnlyList<Staff>? market,
        int seed,
        int round,
        int hrRating,
        IEnumerable<string>? employed = null)
    {
        var random = new SeededRandom(StableHash($"market:{seed}:{round}"));
        var pool = (market ?? Array.Empty<Staff>()).ToList();
        if (round > 0)
        {
            // Each round one free agent per role finds work elsewhere.
            foreach (StaffRoleInfo role in Roles)
            {
                Staff[] inRole = pool.Where(member => member.Role == role.Name).ToArray();
                if (inRole.Length > 0)
                {
                    pool.Remove(inRole[random.NextInt(0, inRole.Length)]);
                }
            }
        }

        var taken = new HashSet<string>(
            pool.Select(member => member.Name).Concat(employed ?? Array.Empty<string>()), StringComparer.Ordinal);
        int shift = (hrRating - 60) / 5;
        foreach (StaffRoleInfo role in Roles)
        {
            while (pool.Count(member => member.Role == role.Name) < CandidatesPerRole)
            {
                int rating = Math.Clamp(random.NextInt(42, 84) + shift, 35, 92);
                pool.Add(Generate(random, role.Name, 0, rating, taken) with { RacesRemaining = 0 });
            }
        }

        return pool
            .OrderBy(member => SeatIndex(member.Role, member.Role == RaceEngineer ? 1 : 0))
            .ThenByDescending(member => member.Rating)
            .ToArray();
    }

    /// <summary>
    /// After a race: contracts run down a race and renew when they end, a
    /// fifth dearer for staff worth more than they are paid.
    /// </summary>
    public static (Team Team, IReadOnlyList<Staff> Renewed) TickContracts(Team team)
    {
        var renewed = new List<Staff>();
        var staff = team.Staff.Select(member =>
        {
            int left = member.RacesRemaining - 1;
            if (left > 0)
            {
                return member with { RacesRemaining = left };
            }

            int salary = Math.Max(member.SalaryPerRace, SalaryFor(member.Rating));
            Staff updated = member with { RacesRemaining = ContractRaces, SalaryPerRace = salary };
            renewed.Add(updated);
            return updated;
        }).ToArray();
        return (team with { Staff = staff }, renewed);
    }

    /// <summary>
    /// The chance in a hundred that a rival makes an offer for one of your
    /// staff after a race; a good HR manager keeps people happier.
    /// </summary>
    /// <summary>Money for news lines, culture-neutral: 25k, 1.2M.</summary>
    public static string Short(int amount) => amount >= 1_000_000
        ? (amount / 1_000_000d).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + "M"
        : $"{amount / 1_000}k";

    public static int OfferChance(int hrRating) => Math.Clamp((int)Math.Round(20 * (1 - (hrRating - 50) / 100d)), 4, 30);

    /// <summary>A rival's offer for one of the team's best people, or null this round.</summary>
    public static StaffOffer? RollOffer(Team team, IReadOnlyList<Team> rivals, int seed, int round)
    {
        var random = new SeededRandom(StableHash($"offer:{seed}:{round}"));
        if (rivals.Count == 0 || random.NextInt(0, 100) >= OfferChance(RatingOf(team, HrRecruitment)))
        {
            return null;
        }

        // Staff already paid well over the going rate (a matched offer) stay put.
        Staff[] wanted = team.Staff
            .Where(member => member.Rating >= 65 && member.SalaryPerRace < SalaryFor(member.Rating) * 5 / 4)
            .ToArray();
        if (wanted.Length == 0)
        {
            return null;
        }

        int total = wanted.Sum(member => member.Rating - 60);
        int pick = random.NextInt(0, total);
        Staff target = wanted[^1];
        foreach (Staff member in wanted)
        {
            pick -= member.Rating - 60;
            if (pick < 0)
            {
                target = member;
                break;
            }
        }

        Team rival = rivals[random.NextInt(0, rivals.Count)];
        int salary = RoundTo(target.SalaryPerRace * random.NextInt(130, 161) / 100, 1_000);
        return new StaffOffer(target.Id, rival.Id, rival.Name, salary, round);
    }

    /// <summary>An AI team fills empty seats with the best free agents it can afford.</summary>
    public static (Team Team, IReadOnlyList<Staff> Market, IReadOnlyList<Staff> Hired) FillVacancies(Team team, IReadOnlyList<Staff> market)
    {
        var pool = market.ToList();
        var staff = team.Staff.ToList();
        var hired = new List<Staff>();
        foreach ((string role, int seat) in Seats)
        {
            if (staff.Any(member => member.Role == role && member.Seat == seat))
            {
                continue;
            }

            Staff? best = pool
                .Where(member => member.Role == role)
                .OrderByDescending(member => member.Rating)
                .FirstOrDefault(member => member.SalaryPerRace * 6 <= Math.Max(0, team.Budget));
            if (best is null)
            {
                continue;
            }

            pool.Remove(best);
            Staff signed = best with { Seat = seat, RacesRemaining = ContractRaces, SalaryPerRace = SalaryFor(best.Rating) };
            staff.Add(signed);
            hired.Add(signed);
        }

        return (team with { Staff = staff.OrderBy(member => SeatIndex(member.Role, member.Seat)).ToArray() }, pool, hired);
    }

    internal static int StableHash(string text)
    {
        int hash = 17;
        foreach (char character in text)
        {
            hash = unchecked((hash * 31) + character);
        }

        return hash & int.MaxValue;
    }

    private static int RoundTo(int value, int step) => (int)Math.Round(value / (double)step, MidpointRounding.AwayFromZero) * step;

    private static readonly string[] FirstNames =
    {
        "Amelie", "Bruno", "Kenji", "Lena", "Thabo", "Marta", "Ravi", "Sofia", "Diego", "Ingrid",
        "Kwame", "Yuki", "Pieter", "Nadia", "Omar", "Clara", "Mateo", "Aisha", "Lars", "Mei",
        "Sipho", "Elena", "Tomas", "Priya", "Jonas", "Fatima", "Hugo", "Zanele", "Arjun", "Greta"
    };

    private static readonly string[] LastNames =
    {
        "Moreau", "Vogel", "Sato", "Brandt", "Ncube", "Diaz", "Ivanova", "Okoro", "Lund", "Mensah",
        "Albers", "Ferreira", "Tanaka", "Osei", "Lindqvist", "Mahlangu", "Rossi", "Novak", "Kowalski", "Dubois",
        "Nakamura", "Petrov", "Silva", "Jansen", "Kruger", "Bianchi", "Holm", "Achebe", "Varga", "Castillo"
    };
}
