using PaddockMaster.Core;

namespace PaddockMaster.Tests.RaceImpact;

/// <summary>
/// The lab races on every core, so it runs alone: beside it, the live-screen
/// tests would starve on a small machine and hit their time limits.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class RaceImpactCollection
{
    public const string Name = "Race impact";
}

/// <summary>
/// What reaches the race and what does not. Each test races the same days with
/// and without one change, so a failure means the balance moved: check that it
/// was meant to, then write the report again (docs/race-impact.md).
/// </summary>
[Collection(RaceImpactCollection.Name)]
public sealed class RaceImpactTests
{
    /// <summary>Set to a file path, writes the full report there. It takes several minutes on every core, so it is off by default.</summary>
    private const string ReportVariable = "PADDOCK_IMPACT_REPORT";

    private static readonly IReadOnlyList<RaceDay> Days = ImpactLab.Days(seasons: 20);
    private static readonly Lazy<IReadOnlyList<Outcome>> Baseline = new(() => ImpactLab.RaceAll(Days, ImpactFactors.Baseline));

    private static Effect Worth(Scenario change) => ImpactLab.Compare(Baseline.Value, ImpactLab.RaceAll(Days, change));

    private static void Helps(Effect effect) => Assert.True(effect.SecondsClear && effect.Seconds > 0, $"{effect}");

    private static void Hurts(Effect effect) => Assert.True(effect.SecondsClear && effect.Seconds < 0, $"{effect}");

    private static Scenario Orders(PitWallOrders orders) => ImpactFactors.Orders(orders);

    // ---- The measurement itself --------------------------------------------

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void TheLabRacesExactlyLikeTheGame(int career)
    {
        // A race at each distance, with the engineer's plans locked in as Enter does.
        RaceLength length = (RaceLength)(career - 1);
        GameSession session = ImpactLab.StartCareer(career, length);
        GameState state = session.State;
        var day = new RaceDay(state.PlayerTeam!, state.League!, state.AiTeams!, 0, state.Season!.Calendar[0]);
        var scenario = new Scenario(Orders: new PitWallOrders(Stops: false), Practice: true);

        Assert.True(session.Execute(new RunTrackSessionCommand(SessionKind.Practice, Simulate: true)).Succeeded);
        Assert.True(session.Execute(new RunTrackSessionCommand(SessionKind.Qualifying, Simulate: true)).Succeeded);
        foreach (StrategyCar car in session.GetStrategyBoard()!.Cars)
        {
            Assert.True(session.Execute(new SetRaceStrategyCommand(car.DriverName, car.Ready[0].Plan)).Succeeded);
        }

        RaceSimulation race = session.CreateCurrentSeasonRaceSimulation();
        race.RunToEnd();
        Assert.Equal(SeasonCalendar.Find(day.Event.Name).LapsFor(length), race.LapCount);

        IReadOnlyList<GridSlot> grid = ImpactLab.Qualify(day, scenario);
        Assert.Equal(session.CurrentWeekend()!.Grid, grid);
        Assert.Equal(
            ImpactLab.Read(race, state.PlayerTeam!.Name).Fingerprint,
            ImpactLab.Race(day, scenario, grid).Fingerprint);
    }

    [Fact]
    public void TheMeasuredTeamIsMidfieldAndChangingNothingMeasuresNothing()
    {
        Assert.InRange(Baseline.Value.Average(race => race.Position), 8, 13);
        Assert.True(Worth(new Scenario()).Identical);
    }

    // ---- What does not reach the race ----------------------------------------

    /// <summary>These work between races: projects, part wear, running costs and hiring.</summary>
    [Theory]
    [InlineData(StaffRules.TechnicalDirector)]
    [InlineData(StaffRules.TeamOperations)]
    [InlineData(StaffRules.HrRecruitment)]
    [InlineData(StaffRules.ChiefMechanic)]
    public void OfficeRolesDoNotChangeARaceOnFreshParts(string role) =>
        Assert.True(Worth(ImpactFactors.Staff(role, 90)).Identical);

    [Fact]
    public void TyreReadingsAndHalfWornPartsDoNotChangeTheRace()
    {
        Assert.True(Worth(ImpactFactors.TyreKnowledge).Identical);
        Assert.True(Worth(ImpactFactors.Condition(CarDevelopment.WornThreshold)).Identical);
    }

    // ---- Driver, car, parts and staff ------------------------------------------

    [Fact]
    public void MoreDriverPaceIsWorthMoreTime()
    {
        Effect five = Worth(ImpactFactors.Pace(ImpactLab.BaseDriverPace + 5));
        Effect ten = Worth(ImpactFactors.Pace(ImpactLab.BaseDriverPace + 10));
        Effect twenty = Worth(ImpactFactors.Pace(ImpactLab.BaseDriverPace + 20));

        Helps(five);
        Assert.True(five.Seconds < ten.Seconds && ten.Seconds < twenty.Seconds);
        Assert.True(five.Places < ten.Places && ten.Places < twenty.Places);
    }

    [Theory]
    [InlineData(CarAttribute.EnginePower)]
    [InlineData(CarAttribute.DragEfficiency)]
    [InlineData(CarAttribute.MechanicalGrip)]
    [InlineData(CarAttribute.HighSpeedHandling)]
    [InlineData(CarAttribute.TyreManagement)]
    [InlineData(CarAttribute.FuelEfficiency)]
    public void ABetterCarStatIsFaster(CarAttribute attribute) => Helps(Worth(ImpactFactors.Attribute(attribute, 25)));

    [Theory]
    [InlineData(CarAttribute.Reliability)]
    [InlineData(CarAttribute.Cooling)]
    public void ASturdierOrCoolerCarBreaksDownLessAtNormalPace(CarAttribute attribute)
    {
        Effect better = Worth(ImpactFactors.Attribute(attribute, 25));
        Effect worse = Worth(ImpactFactors.Attribute(attribute, -40));

        Assert.True(better.RetirementsPercent < -1, $"{better}");
        Assert.True(worse.RetirementsPercent > 2, $"{worse}");
    }

    [Fact]
    public void BreakdownsThinTheFieldWithoutDecidingEveryRace() => Assert.InRange(
        Baseline.Value.Average(race => race.Fingerprint.Split(":Retired").Length - 1), 1.5, 4);

    [Fact]
    public void UpgradedPartsAreFasterAndWornOutPartsBreak()
    {
        Helps(Worth(ImpactFactors.AllParts("v3a")));
        Helps(Worth(ImpactFactors.AllParts("v3b")));

        Effect worn = Worth(ImpactFactors.Condition(15));
        Assert.True(worn.RetirementsPercent > 30, $"{worn}");
        Effect mechanic = ImpactLab.Compare(
            Days, ImpactFactors.Condition(15), ImpactFactors.Staff(StaffRules.ChiefMechanic, 90, condition: 15));
        Assert.True(mechanic.RetirementsPercent < 0, $"{mechanic}");
    }

    [Theory]
    [InlineData(StaffRules.HeadOfStrategy)]
    [InlineData(StaffRules.RaceEngineer)]
    public void RaceStaffMakeTheCarsFaster(string role) => Helps(Worth(ImpactFactors.Staff(role, 90)));

    /// <summary>Everyone stops at half distance, so gentler wear is worth about a second and takes more races to see.</summary>
    [Fact]
    public void RaceStaffMakeTheTyresLast()
    {
        IReadOnlyList<RaceDay> days = ImpactLab.Days(seasons: 80);
        Helps(ImpactLab.Compare(days, ImpactFactors.Baseline, ImpactFactors.Staff(StaffRules.TyrePerformance, 90)));
    }

    // ---- Practice and setup ------------------------------------------------------

    [Fact]
    public void PracticeHelpsThroughItsPaceBonus()
    {
        Helps(Worth(new Scenario(Practice: true)));
        Helps(Worth(ImpactFactors.Learned(setup: 100, knowledge: 0)));
    }

    [Fact]
    public void ASetupIsFreeWithinAClickAndCostsMoreTheFurtherItIsOut()
    {
        IReadOnlyList<Outcome> best = ImpactLab.RaceAll(Days, ImpactFactors.BestSetup);
        Effect Out(int clicks) => ImpactLab.Compare(best, ImpactLab.RaceAll(Days, ImpactFactors.Setup(_ => clicks)));

        Assert.False(Out(1).SecondsClear);
        Effect two = Out(2);
        Effect four = Out(4);
        Hurts(two);
        Assert.True(four.Seconds < two.Seconds && four.Places < two.Places);
    }

    // ---- The grid ------------------------------------------------------------------

    /// <summary>The race starts on free tyres, so used sets only cost a slower qualifying lap.</summary>
    [Fact]
    public void UsedTyreSetsHurtThroughQualifying() => Hurts(Worth(ImpactFactors.TyresUsedUp));

    [Fact]
    public void StartingAtTheFrontHelpsButAQuickerDriverIsWorthMore()
    {
        Effect grid = ImpactLab.Compare(Days, ImpactFactors.StartAt(19), ImpactFactors.StartAt(1));

        Helps(grid);
        Assert.True(grid.PlacesClear && grid.Places > 1, $"{grid}");
        Assert.True(grid.Places < Worth(ImpactFactors.Pace(ImpactLab.BaseDriverPace + 20)).Places, $"{grid}");
    }

    [Fact]
    public void EachGridSlotStartsBehindTheOneAheadExceptInAClassicRace()
    {
        IReadOnlyList<RaceEntry> entries = HarnessRaceEntryBuilder.CreateBalancedGrid(5);
        RaceSimulationSnapshot Started(RaceSettings settings)
        {
            var race = new RaceSimulation(entries, 10, 5, settings: settings);
            race.RunQualifying();
            race.Start();
            return race.GetSnapshot();
        }

        Assert.All(Started(RaceSettings.Full()).Cars!, car =>
        {
            Assert.Equal(car.StartingPosition, car.Position);
            Assert.Equal((car.StartingPosition - 1) * RaceSimulation.GridSlotSeconds, car.TotalTimeSeconds, 3);
        });
        Assert.All(Started(RaceSettings.Classic).Cars!, car => Assert.Equal(0, car.TotalTimeSeconds));
    }

    // ---- Race commands -------------------------------------------------------------

    [Fact]
    public void PaceFuelAndBatteryOrdersMoveTheCarBothWays()
    {
        Hurts(Worth(Orders(new PitWallOrders(Pace: PaceMode.Conserve))));
        Helps(Worth(Orders(new PitWallOrders(Mix: FuelMix.Rich, LastLaps: 5))));
        Hurts(Worth(Orders(new PitWallOrders(Mix: FuelMix.Lean))));
        Helps(Worth(ImpactFactors.LateBattery));
        Hurts(Worth(Orders(new PitWallOrders(Battery: BatteryMode.Harvest))));
    }

    /// <summary>A push early in a stint wears the tyres for every lap after it, so flat out all race is no free win.</summary>
    [Fact]
    public void PushingPaysLateInTheRaceAndNotAllTheWay()
    {
        var flatOut = new PitWallOrders(PaceMode.Push, BatteryMode.Attack, FuelMix.Rich);
        Effect late = Worth(ImpactFactors.LatePush);
        Effect allRace = Worth(Orders(new PitWallOrders(Pace: PaceMode.Push)));
        Effect lateFlatOut = Worth(ImpactFactors.LateFlatOut);
        Effect allFlatOut = Worth(Orders(flatOut));

        Helps(late);
        Assert.True(late.PlacesClear && late.Places > allRace.Places, $"{late} {allRace}");
        Assert.True(lateFlatOut.Places > allFlatOut.Places, $"{lateFlatOut} {allFlatOut}");
        Assert.True(allFlatOut.RetirementsPercent > 5, $"{allFlatOut}");
    }

    /// <summary>A tank only reaches the flag with a stop at half distance, so burning more has to be paid for.</summary>
    [Fact]
    public void RunningRichAllRaceWinsNoPlacesAndAThirstyCarLosesSome()
    {
        Effect rich = Worth(Orders(new PitWallOrders(Mix: FuelMix.Rich)));
        Assert.True(rich.Places < rich.PlacesError, $"{rich}");
        Hurts(Worth(ImpactFactors.Attribute(CarAttribute.FuelEfficiency, -40)));
    }

    [Fact]
    public void TheEngineerSavesThePushForTheEnd()
    {
        // Four careers, as both cars may have stopped before the end of one race.
        int advised = 0;
        foreach (int career in Enumerable.Range(1, 4))
        {
            GameSession session = ImpactLab.StartCareer(career);
            RaceSimulation race = session.CreateCurrentSeasonRaceSimulation();
            PaceMode[] Advice() => race.GetStrategyProjections(session.State.PlayerTeam!.Name).Select(item => item.RecommendedPaceMode).ToArray();

            Assert.DoesNotContain(PaceMode.Push, Advice());
            while (race.CurrentTick < race.TotalTicks - 2 * RaceSimulation.SectorsPerLap)
            {
                race.Step();
            }

            Assert.All(Advice(), pace => Assert.Equal(PaceMode.Push, pace));
            advised += Advice().Length;
        }

        Assert.True(advised >= 4, $"{advised}");
    }

    // ---- The full report -------------------------------------------------------------

    [ReportFact]
    public void WriteTheImpactReport() =>
        File.WriteAllText(Environment.GetEnvironmentVariable(ReportVariable)!, ImpactReport.Build(seasons: 40, lengthSeasons: 20));

    private sealed class ReportFactAttribute : FactAttribute
    {
        public ReportFactAttribute()
        {
            if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable(ReportVariable)))
            {
                Skip = $"Set {ReportVariable} to a file path to write the report.";
            }
        }
    }
}
