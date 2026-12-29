using PaddockMaster.Core;

namespace PaddockMaster.Tests.RaceImpact;

/// <summary>One question: what is <paramref name="Change"/> worth against <paramref name="Control"/>?</summary>
internal sealed record Factor(string Group, string Name, Scenario Control, Scenario Change);

/// <summary>Everything a player can improve or decide, one at a time, in steps they can really take.</summary>
internal static class ImpactFactors
{
    public static Scenario Baseline { get; } = new();

    public static Scenario Pace(int pace, double? rain = null) => new(Team: team => team with
    {
        Drivers = team.Drivers.Select(driver => driver with { Pace = pace }).ToArray()
    }, Rain: rain);

    public static Scenario Attribute(CarAttribute attribute, int step) => new(Team: team => team with
    {
        Car = new Car(team.Car.Attributes.With(attribute, team.Car.Attributes[attribute] + step))
    });

    public static Scenario WholeCar(int step) => new(Team: team => team with
    {
        Car = new Car(CarAttributes.Uniform(ImpactLab.BaseRating + step))
    });

    /// <summary>A role on another rating; a race engineer role changes both cars' engineers.</summary>
    public static Scenario Staff(string role, int rating, int condition = 100) => new(Team: team =>
        Worn(team, condition) with
        {
            Staff = team.Staff.Select(member => member.Role == role ? member with { Rating = rating } : member).ToArray()
        });

    public static Scenario Part(CarPart part, string spec) => new(Team: team => team with
    {
        Parts = CarDevelopment.PartsOf(team).Select(item => item.Part == part ? item with { Spec = spec } : item).ToArray()
    });

    /// <summary>The same upgrade path taken on every part.</summary>
    public static Scenario AllParts(string spec) => new(Team: team => team with
    {
        Parts = CarDevelopment.PartsOf(team).Select(item => item with { Spec = spec }).ToArray()
    });

    public static Scenario Condition(int condition) => new(Team: team => Worn(team, condition));

    private static Team Worn(Team team, int condition) => team with
    {
        Parts = CarDevelopment.PartsOf(team).Select(item => item with { Condition = condition }).ToArray()
    };

    public static Scenario Facility(string name, int level) => new(Team: team => team with
    {
        Facilities = team.Facilities.Select(item => item.Name == name ? item with { Level = level } : item).ToArray()
    });

    /// <summary>Practice results given by hand: the pace bonus and the setup knowledge can be told apart.</summary>
    public static Scenario Learned(int setup, double knowledge) => new(Weekend: (weekend, _) => weekend with
    {
        Cars = weekend.Cars.Select(car => car with
        {
            Setup = setup,
            Areas = Enumerable.Repeat(knowledge, SetupRules.Areas.Count).ToArray()
        }).ToArray()
    });

    public static Scenario TyreKnowledge { get; } = new(Weekend: (weekend, _) => weekend with
    {
        Readings = new[]
        {
            new TyreReading(TyreCompound.Soft, -0.8, 14),
            new TyreReading(TyreCompound.Medium, 0, 22),
            new TyreReading(TyreCompound.Hard, 0.7, 32)
        }
    });

    public static Scenario TyresUsedUp { get; } = new(Weekend: (weekend, _) => weekend with
    {
        Cars = weekend.Cars.Select(car => car with { Tyres = car.Tyres.Select(set => set with { Laps = 10 }).ToArray() }).ToArray()
    });

    /// <summary>A setup counted in clicks from the driver's best.</summary>
    public static Scenario Setup(Func<SetupSetting, int> clicks, double? rain = null) => new(Weekend: (weekend, circuit) => weekend with
    {
        Cars = weekend.Cars.Select(car =>
        {
            CarSetup best = CarSetupRules.Best(circuit, car.DriverName);
            return car with { Dialled = CarSetup.Create(setting => Away(best[setting], clicks(setting))) };
        }).ToArray()
    }, Rain: rain);

    /// <summary>Goes the other way when the scale runs out, so a car is always as far out as asked.</summary>
    private static int Away(int best, int clicks) =>
        best + clicks is >= CarSetup.Minimum and <= CarSetup.Maximum ? best + clicks : best - clicks;

    public static Scenario BestSetup { get; } = Setup(_ => 0);

    /// <summary>The engineer's plan with something changed, held to the laps a stop can be planned for.</summary>
    public static Scenario Plan(Func<CarStrategy, CarStrategy> change) => new(Plan: (car, laps) =>
    {
        CarStrategy plan = change(car.Ready[0].Plan);
        return plan.StopLap is int stop
            ? plan with { StopLap = Math.Clamp(stop, StrategyRules.FirstStopLap, StrategyRules.LastStopLap(laps)) }
            : plan;
    });

    /// <summary>One of the four ready plans, from the engineer's pick (0) down.</summary>
    public static Scenario ReadyPlan(int index) => new(Plan: (car, _) => car.Ready[index].Plan);

    /// <summary>The quickest one-stop plan from this tyre, stopping on the lap the screen marks as best.</summary>
    public static Scenario StartOn(TyreCompound tyre, TyreCompound next) => new(Plan: (car, laps) => car.Ready[0].Plan with
    {
        StartTyre = tyre,
        NextTyre = next,
        StopLap = Math.Clamp((int)Math.Round(laps * Life(tyre) / (Life(tyre) + Life(next))), StrategyRules.FirstStopLap, StrategyRules.LastStopLap(laps))
    });

    private static double Life(TyreCompound tyre) => RaceSimulation.TyreLife(tyre);

    /// <summary>No plan: the car starts on mediums and boxes when its tyres are worn or wrong for the track.</summary>
    public static Scenario NoPlan { get; } = new(Plan: (_, _) => null);

    /// <summary>No plan and no crew: the tyres it starts on go to the flag.</summary>
    public static Scenario NeverPit { get; } = NoPlan with { Orders = new PitWallOrders(Stops: false) };

    public static Scenario Orders(PitWallOrders orders) => new(Orders: orders);

    public static Scenario LatePush { get; } = Orders(new PitWallOrders(Pace: PaceMode.Push, LastLaps: 5));

    /// <summary>Attack empties the battery in a few laps, so it is a call for the end of a race.</summary>
    public static Scenario LateBattery { get; } = Orders(new PitWallOrders(Battery: BatteryMode.Attack, LastLaps: 5));

    public static Scenario LateFlatOut { get; } = Orders(new PitWallOrders(PaceMode.Push, BatteryMode.Attack, FuelMix.Rich, LastLaps: 5));

    /// <summary>The most fuel a car can use: how near the tank comes to empty.</summary>
    public static Scenario ThirstiestRace { get; } = NoPlan with { Orders = new PitWallOrders(Pace: PaceMode.Push, Mix: FuelMix.Rich, Stops: false) };

    /// <summary>Puts the player's cars at a place on the grid, the rest in the order they qualified.</summary>
    public static Scenario StartAt(int position) => new(Grid: (grid, team) =>
    {
        List<GridSlot> order = grid.Where(slot => slot.TeamName != team).ToList();
        order.InsertRange(position - 1, grid.Where(slot => slot.TeamName == team));
        return order.Select((slot, index) => slot with { Position = index + 1 }).ToArray();
    });

    public static IReadOnlyList<Factor> All { get; } = Build().ToArray();

    /// <summary>What matters most, one or two from every group, to race at every distance.</summary>
    public static IReadOnlyList<Factor> ByLength { get; } = new[]
    {
        "Driver pace +10", "All twelve stats +10", "Reliability +20", "Tyre management +20", "Fuel efficiency +20",
        "Factory level 5", "Wind Tunnel level 5", "Head of Race Strategy", "Race Engineer", "Tyre Performance Engineer", "Pit Crew Chief",
        "All twelve roles together", "Practice complete (100% setup)", "Start P1-P2 instead of P19-P20", "Every setting 2 clicks out",
        "Push all race", "Push the last 5 laps", "Conserve all race", "Tyre save all race", "Rich fuel mix all race", "Lean fuel mix all race",
        "Battery attack, last 5 laps", "No plan: mediums, box when worn", "Never pit, whatever happens"
    }.Select(name => All.Single(factor => factor.Name == name)).ToArray();

    private static IEnumerable<Factor> Build()
    {
        Factor Against(Scenario control, string group, string name, Scenario change) => new(group, name, control, change);
        Factor Base(string group, string name, Scenario change) => Against(Baseline, group, name, change);

        const string driver = "Driver";
        yield return Base(driver, "Driver pace +5", Pace(ImpactLab.BaseDriverPace + 5));
        yield return Base(driver, "Driver pace +10", Pace(ImpactLab.BaseDriverPace + 10));
        yield return Base(driver, "Driver pace +20", Pace(ImpactLab.BaseDriverPace + 20));
        yield return Against(Pace(ImpactLab.BaseDriverPace, rain: 0.5), driver, "Driver pace +10, wet race", Pace(ImpactLab.BaseDriverPace + 10, rain: 0.5));

        const string stats = "Car stats";
        yield return Base(stats, "All twelve stats +5", WholeCar(5));
        yield return Base(stats, "All twelve stats +10", WholeCar(10));
        foreach (CarAttribute attribute in CarAttributes.All)
        {
            yield return Base(stats, $"{CarAttributes.DisplayName(attribute)} +20", Attribute(attribute, 20));
        }

        const string parts = "Car parts";
        foreach (CarPart part in CarDevelopment.AllParts)
        {
            foreach (string spec in new[] { "v3a", "v3b", "v2c" })
            {
                yield return Base(parts, $"{CarDevelopment.PartName(part)} {CarDevelopment.Spec(part, spec).Label}", Part(part, spec));
            }
        }

        yield return Base(parts, "Every part on its v3a spec", AllParts("v3a"));
        yield return Base(parts, "Every part on its v3b spec", AllParts("v3b"));
        yield return Base(parts, "Every part worn to 30%", Condition(30));
        yield return Base(parts, "Every part worn to 20%", Condition(20));
        yield return Base(parts, "Every part worn to 10%", Condition(10));

        const string facilities = "Facilities (from level 1)";
        foreach (string name in new[] { FacilityRules.Factory, FacilityRules.WindTunnel })
        {
            foreach (int level in Enumerable.Range(2, FacilityRules.TopLevel - 1))
            {
                yield return Base(facilities, $"{name} level {level}", Facility(name, level));
            }
        }

        yield return Base(facilities, $"Both at level {FacilityRules.TopLevel}", new Scenario(Team: team => team with
        {
            Facilities = team.Facilities.Select(item => item with { Level = FacilityRules.TopLevel }).ToArray()
        }));

        const string staff = "Staff (60 to 90)";
        foreach (StaffRoleInfo role in StaffRules.Roles)
        {
            yield return Base(staff, role.Name, Staff(role.Name, 90));
        }

        yield return Against(Condition(15), staff, "Chief Mechanic, parts at 15%", Staff(StaffRules.ChiefMechanic, 90, condition: 15));
        yield return Base(staff, "All twelve roles together", new Scenario(Team: team => team with
        {
            Staff = team.Staff.Select(member => member with { Rating = 90 }).ToArray()
        }));

        const string practice = "Practice and qualifying";
        var practised = new Scenario(Practice: true);
        yield return Base(practice, "Practice run by the crew", practised);
        yield return Against(practised, practice, "Race engineers 60 to 90, with practice", practised with { Team = Staff(StaffRules.RaceEngineer, 90).Team });
        yield return Base(practice, "Practice complete (100% setup)", Learned(100, 100));
        yield return Base(practice, "Only the setup knowledge", Learned(0, 100));
        yield return Base(practice, "Only the pace bonus", Learned(100, 0));
        yield return Base(practice, "Tyre readings", TyreKnowledge);
        yield return Base(practice, "Every tyre set used before the race", TyresUsedUp);
        yield return Against(StartAt(19), practice, "Start P1-P2 instead of P19-P20", StartAt(1));

        const string setup = "Car setup";
        yield return Against(BestSetup, setup, "Crew's own setup, no practice", Baseline);
        yield return Against(BestSetup, setup, "Every setting 1 click out", Setup(_ => 1));
        yield return Against(BestSetup, setup, "Every setting 2 clicks out", Setup(_ => 2));
        yield return Against(BestSetup, setup, "Every setting 4 clicks out", Setup(_ => 4));
        foreach (SetupSetting setting in CarSetup.Settings)
        {
            yield return Against(BestSetup, setup, $"{CarSetupRules.NameOf(setting)} 4 clicks out", Setup(item => item == setting ? 4 : 0));
        }

        yield return Against(BestSetup, setup, "Speed trim: wings -1, gearing +1", Setup(SpeedTrim));
        yield return Against(Setup(_ => 0, rain: 0.5), setup, "Wings +1, wet race", Setup(item => IsWing(item) ? 1 : 0, rain: 0.5));

        const string strategy = "Race strategy";
        yield return Base(strategy, "Second ready plan", ReadyPlan(1));
        yield return Base(strategy, "Third ready plan", ReadyPlan(2));
        yield return Base(strategy, "Fourth ready plan", ReadyPlan(3));
        yield return Base(strategy, "Start on softs, then hards", StartOn(TyreCompound.Soft, TyreCompound.Hard));
        yield return Base(strategy, "Start on mediums, then hards", StartOn(TyreCompound.Medium, TyreCompound.Hard));
        yield return Base(strategy, "Start on hards, then mediums", StartOn(TyreCompound.Hard, TyreCompound.Medium));
        yield return Base(strategy, "Push the first 5 laps", Plan(plan => plan with { OpeningPace = PaceMode.Push }));
        yield return Base(strategy, "Conserve the first 5 laps", Plan(plan => plan with { OpeningPace = PaceMode.Conserve }));
        yield return Base(strategy, "Planned stop 4 laps early", Plan(plan => plan with { StopLap = plan.StopLap - 4 }));
        yield return Base(strategy, "Planned stop 4 laps late", Plan(plan => plan with { StopLap = plan.StopLap + 4 }));
        yield return Base(strategy, "No plan: mediums, box when worn", NoPlan);
        yield return Base(strategy, "An extra stop for softs with a quarter left", Orders(new PitWallOrders(ExtraStop: TyreCompound.Soft)));
        yield return Base(strategy, "Never pit, whatever happens", NeverPit);

        const string orders = "Race commands";
        yield return Base(orders, "Push all race", Orders(new PitWallOrders(Pace: PaceMode.Push)));
        yield return Base(orders, "Push the last 5 laps", LatePush);
        yield return Base(orders, "Push the last 10 laps", Orders(new PitWallOrders(Pace: PaceMode.Push, LastLaps: 10)));
        yield return Base(orders, "Conserve all race", Orders(new PitWallOrders(Pace: PaceMode.Conserve)));
        yield return Base(orders, "Tyre save all race", Orders(new PitWallOrders(Pace: PaceMode.TyreSave)));
        yield return Base(orders, "Fuel save all race", Orders(new PitWallOrders(Pace: PaceMode.FuelSave)));
        yield return Base(orders, "Rich fuel mix all race", Orders(new PitWallOrders(Mix: FuelMix.Rich)));
        yield return Base(orders, "Rich fuel mix, last 5 laps", Orders(new PitWallOrders(Mix: FuelMix.Rich, LastLaps: 5)));
        yield return Base(orders, "Lean fuel mix all race", Orders(new PitWallOrders(Mix: FuelMix.Lean)));
        yield return Base(orders, "Battery attack all race", Orders(new PitWallOrders(Battery: BatteryMode.Attack)));
        yield return Base(orders, "Battery attack, last 5 laps", LateBattery);
        yield return Base(orders, "Battery defend all race", Orders(new PitWallOrders(Battery: BatteryMode.Defend)));
        yield return Base(orders, "Battery harvest all race", Orders(new PitWallOrders(Battery: BatteryMode.Harvest)));
        yield return Base(orders, "Attack stance all race", Orders(new PitWallOrders(Stance: BattleStance.Attack)));
        yield return Base(orders, "Attack stance, last 5 laps", Orders(new PitWallOrders(Stance: BattleStance.Attack, LastLaps: 5)));
        yield return Base(orders, "Defend stance all race", Orders(new PitWallOrders(Stance: BattleStance.Defend)));
        yield return Base(orders, "Push, rich mix, battery attack", Orders(new PitWallOrders(PaceMode.Push, BatteryMode.Attack, FuelMix.Rich)));
        yield return Base(orders, "Push, rich mix, battery attack, last 5 laps", LateFlatOut);
        yield return Base(orders, "Team order: hold position", Orders(new PitWallOrders(TeamOrder: TeamOrderKind.Hold)));
        yield return Base(orders, "Team order: let faster cars through on lap 1", Orders(new PitWallOrders(TeamOrder: TeamOrderKind.LetThrough)));
    }

    private static bool IsWing(SetupSetting setting) => setting is SetupSetting.FrontWing or SetupSetting.RearWing;

    private static int SpeedTrim(SetupSetting setting) => IsWing(setting) ? -1 : setting == SetupSetting.Gearing ? 1 : 0;
}
