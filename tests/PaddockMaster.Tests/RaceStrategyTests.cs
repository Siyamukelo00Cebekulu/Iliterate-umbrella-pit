using System.Text.Json.Nodes;
using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Cli.RaceDisplay.Commands;
using PaddockMaster.Cli.RaceDisplay.Session;
using PaddockMaster.Cli.Screens;
using PaddockMaster.Cli.Title;
using PaddockMaster.Core;
using Spectre.Console;
using Spectre.Console.Testing;
using CorePaceMode = PaddockMaster.Core.PaceMode;

namespace PaddockMaster.Tests;

/// <summary>Race plans: the board they are chosen from, the orders they become, and the screen.</summary>
public sealed class RaceStrategyTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"paddock-strategy-{Guid.NewGuid():N}");

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    // ---- Choosing a plan -------------------------------------------------------

    [Fact]
    public void PlansAreChosenOnceTheGridIsSetAndOnlyForThisRace()
    {
        GameSession session = RaceSummaryTests.StartedSession();
        string driver = session.State.PlayerTeam!.Drivers[0].Name;
        Assert.Null(session.GetStrategyBoard());
        Assert.False(session.Execute(new SetRaceStrategyCommand(driver, Plan())).Succeeded);

        session.Execute(new RunTrackSessionCommand(SessionKind.Qualifying, Simulate: true));
        GameState before = session.State;
        StrategyBoard board = session.GetStrategyBoard()!;
        Assert.Same(before, session.State);
        Assert.All(board.Cars, car => Assert.False(car.Chosen));

        Assert.True(session.Execute(new SetRaceStrategyCommand(driver, Plan())).Succeeded);
        StrategyCar chosen = session.GetStrategyBoard()!.Cars[0];
        Assert.Equal((driver, Plan(), true), (chosen.DriverName, chosen.Plan, chosen.Chosen));
        Assert.False(session.GetStrategyBoard()!.Cars[1].Chosen);

        Assert.True(session.Execute(new SetRaceStrategyCommand(driver, null)).Succeeded);
        Assert.Equal(board.Cars[0].Plan, session.GetStrategyBoard()!.Cars[0].Plan);

        Assert.True(session.Execute(new CompleteCurrentSeasonRaceCommand()).Succeeded);
        Assert.Null(session.GetStrategyBoard());
        Assert.False(session.Execute(new SetRaceStrategyCommand(driver, Plan())).Succeeded);
    }

    [Fact]
    public void APlanThatCannotBeRunIsRefusedAndNothingChanges()
    {
        GameSession session = Qualified();
        string driver = session.State.PlayerTeam!.Drivers[0].Name;
        int laps = session.GetStrategyBoard()!.Laps;
        GameState before = session.State;
        foreach (CarStrategy wrong in new[]
        {
            Plan() with { StartTyre = TyreCompound.Wet },
            Plan() with { NextTyre = TyreCompound.Intermediate },
            Plan() with { OpeningPace = CorePaceMode.FuelSave },
            Plan() with { StopLap = 2 },
            Plan() with { StopLap = laps - 1 },
            Plan() with { RainStopLap = 0 },
            Plan() with { RainStopLap = laps }
        })
        {
            CommandResult result = session.Execute(new SetRaceStrategyCommand(driver, wrong));
            Assert.False(result.Succeeded);
            Assert.False(string.IsNullOrWhiteSpace(result.Error));
        }

        Assert.False(session.Execute(new SetRaceStrategyCommand("Nobody", Plan())).Succeeded);
        Assert.Same(before, session.State);
    }

    [Theory]
    [InlineData(3, false)]
    [InlineData(7, false)]
    [InlineData(8, true)]
    public void ARaceTooShortToPlanRunsWithoutPlans(int laps, bool planned)
    {
        GameSession session = Qualified();
        Season season = session.State.Season!;
        var store = new SaveSlotStore(_directory);
        store.Save("Northstar", session.State with
        {
            Season = season with { Calendar = season.Calendar.Select(round => round with { LapCount = laps }).ToArray() }
        });
        session = store.Load("Northstar", Pools());

        Assert.Equal(planned, session.GetStrategyBoard() is not null);
        Assert.Equal(planned, Play(session, ConsoleKey.Enter));
        Assert.True(session.Execute(new CompleteCurrentSeasonRaceCommand()).Succeeded);
    }

    // ---- The board ---------------------------------------------------------------

    [Theory]
    [InlineData(RaceLength.Short)]
    [InlineData(RaceLength.Half)]
    [InlineData(RaceLength.Full)]
    public void EveryRoundOffersFourDifferentPlansTimedAgainstTheQuickest(RaceLength length)
    {
        foreach (StrategyBoard board in Season(length))
        {
            Assert.Equal(board.Laps, board.Rain.ByLap.Count);
            Assert.InRange(board.Rain.Chance, 0, 100);
            Assert.Equal(board.Rain.LikelyFrom is not null, board.Rain.ByLap.Any(percent => percent >= 50));
            Assert.Equal(3, board.Rain.StopLaps.Count);
            Assert.Equal(4, board.Rivals.Count);
            Assert.True(board.SafetyCarStopSeconds < board.VirtualSafetyCarStopSeconds && board.VirtualSafetyCarStopSeconds < board.StopSeconds);
            foreach (StrategyCar car in board.Cars)
            {
                Assert.Equal(4, car.Ready.Select(ready => ready.Plan).Distinct().Count());
                Assert.Equal(car.Ready[0].Plan, car.Plan);
                Assert.Equal(0, car.Ready[0].Estimate.OnBalance);
                Assert.Equal(0, car.Ready.Min(ready => ready.Estimate.DryLoss));
                Assert.Equal(0, car.Ready.Min(ready => ready.Estimate.RainLoss));
                Assert.Equal(car.Ready.Select(ready => ready.Estimate.OnBalance).Order(), car.Ready.Select(ready => ready.Estimate.OnBalance));
                foreach (ReadyPlan ready in car.Ready)
                {
                    Assert.Null(StrategyRules.Check(ready.Plan, board.Laps));
                    Assert.Equal(ready.Plan.StopLap is null ? 1 : 2, ready.Estimate.Dry.Count);
                    // Only rain at the very end comes too late to box for.
                    Assert.True(
                        board.Rain.LikelyFrom > board.Laps - 5 || ready.Estimate.Rain.Any(stint => !RaceWeather.IsSlick(stint.Tyre)),
                        $"{board.Circuit}: {ready.Plan}");
                    foreach (IReadOnlyList<RacePlanStint> stints in new[] { ready.Estimate.Dry, ready.Estimate.Rain })
                    {
                        Assert.Equal((1, board.Laps), (stints[0].FromLap, stints[^1].ToLap));
                        Assert.All(stints.Zip(stints.Skip(1)), pair => Assert.Equal(pair.First.ToLap + 1, pair.Second.FromLap));
                    }

                    // Past its life only when a lap says so.
                    Assert.Equal(ready.Estimate.WornFromLap is not null, ready.Estimate.WornFromLap <= board.Laps);
                    Assert.True(ready.Estimate.WornFromLap is null || ready.Estimate.TyreLifePercent >= 100);
                }
            }
        }
    }

    [Theory]
    [InlineData(RaceLength.Short, false)]
    [InlineData(RaceLength.Half, true)]
    [InlineData(RaceLength.Full, true)]
    public void HalfAndFullDistanceNeedAStopEverywhereAndShortRacesUsuallyDoNot(RaceLength length, bool needed)
    {
        StrategyCar[] cars = Season(length).SelectMany(board => board.Cars).ToArray();
        StrategyEstimate[] picks = cars.Select(car => car.Ready[0].Estimate).ToArray();

        Assert.All(picks, pick => Assert.False(pick.RunsDry, $"{pick.FuelLeftKg}"));
        if (needed)
        {
            Assert.All(picks, pick => Assert.Equal(2, pick.Dry.Count));
        }
        else
        {
            Assert.True(picks.Count(pick => pick.Dry.Count == 1) > picks.Length / 2);
        }
    }

    [Fact]
    public void APlanThatRunsDrySaysSoAndNamesAStop()
    {
        GameSession session = Qualified();
        StrategyBoard board = session.GetStrategyBoard()!;
        Set(session, board, _ => Plan() with { StopLap = null });
        board = session.GetStrategyBoard()!;

        Assert.All(board.Cars, car => Assert.True(car.Estimate.RunsDry && car.Estimate.ExtraStop is not null));
        foreach ((int width, int height) in new[] { (80, 24), (160, 50) })
        {
            string text = Markup.Remove(string.Join('\n', RaceStrategyRenderer.Build(
                new Theme(false, false), board, new StrategyFocus(0, StrategyChoice.StartTyre), string.Empty, practised: true, width, height)));
            Assert.Contains("no fuel", text);
            Assert.Contains("runs dry before the end", text);
            Assert.Contains("Neither car has the fuel for its plan.", text);
            // Every line of a box ends where the box does.
            Assert.All(text.Split('\n'), line => Assert.True(line.TrimEnd().Length <= width, line));
            Assert.Single(text.Split('\n').Where(line => line.Contains("no fuel") && line.TrimEnd()[^1] is '│' or '┃' or '║').Select(line => line.TrimEnd().Length).Distinct());
            // The charge that keeps such plans off the list is not a time to show.
            Assert.DoesNotMatch(@"\+\d{3,}\.\ds", text);
        }
    }

    [Fact]
    public void APlanTheBoardCallsMuchSlowerIsSlowerInTheRace()
    {
        double predicted = 0;
        double actual = 0;
        int counted = 0;
        // Traffic and safety cars move one race by more than the plans differ, so it takes a few dozen.
        foreach (int seed in Enumerable.Range(1, 40))
        {
            GameSession session = Qualified(seed);
            StrategyBoard board = session.GetStrategyBoard()!;
            if (board.Rain.LikelyFrom is not null)
            {
                continue;
            }

            CarStrategy Quick(StrategyCar car) => car.Ready.MinBy(ready => ready.Estimate.DryLoss)!.Plan;
            CarStrategy Slow(StrategyCar car) => Quick(car) with
            {
                // Softs run far past their life, but not past the tank.
                StartTyre = TyreCompound.Soft, StopLap = board.Laps * 3 / 5, NextTyre = TyreCompound.Hard
            };
            RaceReport quick = Run(session, board, Quick);
            Set(session, board, Slow);
            StrategyBoard slowBoard = session.GetStrategyBoard()!;
            RaceReport slow = Run(session, board, Slow);
            foreach (StrategyCar car in slowBoard.Cars)
            {
                CarReport one = quick.Cars.Single(item => item.DriverName == car.DriverName);
                CarReport two = slow.Cars.Single(item => item.DriverName == car.DriverName);
                if (one.RetiredLap is null && two.RetiredLap is null)
                {
                    predicted += car.Estimate.DryLoss;
                    // Against the middle of the rivals: a safety car in only one of the races slows them all.
                    actual += two.TotalTime - Middle(slow) - (one.TotalTime - Middle(quick));
                    counted++;
                }
            }
        }

        Assert.True(counted >= 30);
        Assert.InRange(actual / predicted, 0.5, 1.5);

        static double Middle(RaceReport report)
        {
            double[] times = report.Cars.Where(car => car.TeamName != "Northstar" && car.RetiredLap is null).Select(car => car.TotalTime).Order().ToArray();
            return times[times.Length / 2];
        }
    }

    // ---- In the race ---------------------------------------------------------------

    [Fact]
    public void TheRaceStartsOnThePlanRunsItsOpeningPaceAndStopsWhenItSays()
    {
        (GameSession session, _) = DryRace();
        string driver = session.State.PlayerTeam!.Drivers[0].Name;
        var plan = new CarStrategy(TyreCompound.Soft, 9, TyreCompound.Hard, CorePaceMode.Push, 4);
        Assert.True(session.Execute(new SetRaceStrategyCommand(driver, plan)).Succeeded);

        Assert.True(session.Execute(new CompleteCurrentSeasonRaceCommand()).Succeeded);

        SeasonEvent raced = session.State.Season!.Calendar[0];
        CarReport car = raced.Report!.Cars.Single(item => item.DriverName == driver);
        Assert.Equal(TyreCompound.Soft, car.StartingTyre);
        Assert.All(car.Laps.Take(StrategyRules.OpeningLaps), lap => Assert.Equal(CorePaceMode.Push, lap.Pace));
        Assert.All(car.Laps.Skip(StrategyRules.OpeningLaps), lap => Assert.Equal(CorePaceMode.Neutral, lap.Pace));
        Assert.Equal(TyreCompound.Hard, car.Laps[8].NewTyre);
        Assert.Single(car.Laps, lap => lap.NewTyre is not null);

        // The other car had no plan: mediums and no orders, as before there were plans.
        CarReport other = raced.Report.Cars.Single(item => item.TeamName == "Northstar" && item.DriverName != driver);
        Assert.Equal(TyreCompound.Medium, other.StartingTyre);
        Assert.Empty(other.Orders);

        // The saved orders are the plan's, and survive being written down.
        ScheduledRaceCommand[] orders = SeasonEngine.FromScheduledRecords(raced.CommandHistory);
        Assert.Contains(orders, order => order.Command is PitCommand { Plan: StopPlan.Planned, Tyre: TyreCompound.Hard } && order.ApplyAtTick == 25);
        Assert.Contains(orders, order => order.Command is PitCommand { Plan: StopPlan.IfRain } && order.ApplyAtTick == 10);
        Assert.Equal(raced.CommandHistory, SeasonEngine.ToRecords(orders));
    }

    [Fact]
    public void ARacePlayedOnThePitWallIsRecordedAsItWasRunPlansIncluded()
    {
        (GameSession session, _) = DryRace();
        string driver = session.State.PlayerTeam!.Drivers[0].Name;
        session.Execute(new SetRaceStrategyCommand(driver, Plan() with { StopLap = 9 }));
        RaceSimulation race = session.CreateCurrentSeasonRaceSimulation();
        // The player calls the planned stop off, and it stays off in the record.
        Assert.True(race.CancelQueuedCommand(race.CommandHistory.Single(order => order.Command is PitCommand { Plan: StopPlan.Planned })));
        race.RunToEnd();

        CommandResult result = session.Execute(new CompleteCurrentSeasonRaceCommand(ScheduledCommands: race.CommandHistory));

        Assert.True(result.Succeeded);
        Assert.Equal(race.GetResults(), session.State.Season!.Calendar[0].Results);
        Assert.Null(session.State.Season.Calendar[0].Report!.Cars.Single(car => car.DriverName == driver).Laps[8].NewTyre);
    }

    [Theory]
    [InlineData(6, 0.6, 5, null, TyreCompound.Intermediate)] // Due on the next lap.
    [InlineData(6, 0.6, 7, null, TyreCompound.Intermediate)] // Already there.
    [InlineData(6, 0.6, 3, "there is no rain", null)]
    [InlineData(99, 0, 6, "there is no rain", null)]
    public void TheRainStopIsOnlyMadeWhenRainIsThereOrDue(int from, double rain, int box, string? off, TyreCompound? fitted)
    {
        RaceSimulation race = Race(from, rain);
        Order(race, new PitCommand(null, "Team 0", "Driver 0", StopPlan.IfRain), box);
        RunLaps(race, box);

        PlannedStopEvent planned = Assert.Single(race.Events.OfType<PlannedStopEvent>());
        Assert.Equal((box, true, off), (planned.Lap, planned.ForRain, planned.OffBecause));
        RaceCarSnapshot car = race.GetSnapshot().Cars!.Single(item => item.DriverName == "Driver 0");
        Assert.Equal(fitted ?? TyreCompound.Medium, car.Tyre);
        Assert.Equal(fitted is null ? 0 : 1, car.PitStops);
    }

    [Fact]
    public void AHeavyShowerIsAnsweredWithWets()
    {
        RaceSimulation race = Race(4, 1);
        Order(race, new PitCommand(null, "Team 0", "Driver 0", StopPlan.IfRain), 5);
        RunLaps(race, 5);

        Assert.Equal(TyreCompound.Wet, race.GetSnapshot().Cars!.Single(item => item.DriverName == "Driver 0").Tyre);
    }

    [Fact]
    public void ThePlannedStopIsDroppedOnceTheCarHasStoppedOrTheTrackIsWet()
    {
        RaceSimulation stopped = Race(99, 0);
        Order(stopped, new PitCommand(TyreCompound.Hard, "Team 0", "Driver 0"), 4);
        Order(stopped, new PitCommand(TyreCompound.Soft, "Team 0", "Driver 0", StopPlan.Planned), 8);
        RunLaps(stopped, 8);
        Assert.Equal("the car has already stopped", Assert.Single(stopped.Events.OfType<PlannedStopEvent>()).OffBecause);
        Assert.Equal(TyreCompound.Hard, stopped.GetSnapshot().Cars!.Single(item => item.DriverName == "Driver 0").Tyre);

        RaceSimulation wet = Race(5, 0.6);
        Order(wet, new PitCommand(TyreCompound.Soft, "Team 0", "Driver 0", StopPlan.Planned), 8);
        RunLaps(wet, 8);
        Assert.Equal("the track is not dry enough for slicks", Assert.Single(wet.Events.OfType<PlannedStopEvent>()).OffBecause);
        Assert.Equal(0, wet.GetSnapshot().Cars!.Single(item => item.DriverName == "Driver 0").PitStops);
    }

    // ---- The rivals' plans -----------------------------------------------------

    [Theory]
    [InlineData(RaceLength.Short)]
    [InlineData(RaceLength.Half)]
    [InlineData(RaceLength.Full)]
    public void RivalsChooseTheirOwnStartTyresAndStops(RaceLength length)
    {
        var tyres = new HashSet<TyreCompound>();
        var stops = new HashSet<(int, TyreCompound)>();
        foreach (int seed in Enumerable.Range(1, 4))
        {
            GameSession session = Qualified(seed, length);
            string own = session.State.PlayerTeam!.Name;
            RaceSimulation race = session.CreateCurrentSeasonRaceSimulation();
            RaceCarSnapshot[] rivals = race.GetSnapshot().Cars!.Where(car => car.TeamName != own).ToArray();
            Assert.All(rivals, car => Assert.Contains(car.Tyre, StrategyRules.Slicks));
            tyres.UnionWith(rivals.Select(car => car.Tyre));
            while (race.Status != RaceStatus.Finished)
            {
                int seen = race.Events.Count;
                race.StepLap();
                stops.UnionWith(race.Events.Skip(seen).OfType<PitCompletedEvent>()
                    .Where(stop => stop.TeamName != own)
                    .Select(stop => (race.CurrentTick / RaceSimulation.SectorsPerLap, stop.Tyre)));
            }
        }

        Assert.True(tyres.Count >= 2, string.Join(',', tyres));
        Assert.True(stops.Count >= 3, $"{stops.Count}");
    }

    [Fact]
    public void RivalsPlanTheSameWayEveryTimeWhateverThePlayerPlans()
    {
        TyreCompound[] Grid(GameSession session) => session.CreateCurrentSeasonRaceSimulation().GetSnapshot().Cars!
            .Where(car => car.TeamName != session.State.PlayerTeam!.Name)
            .OrderBy(car => car.DriverName)
            .Select(car => car.Tyre)
            .ToArray();
        GameSession session = Qualified();
        TyreCompound[] first = Grid(session);

        Assert.Equal(first, Grid(session));
        foreach (Driver driver in session.State.PlayerTeam!.Drivers.Take(2))
        {
            Assert.True(session.Execute(new SetRaceStrategyCommand(driver.Name, Plan())).Succeeded);
        }

        Assert.Equal(first, Grid(session));
    }

    [Fact]
    public void OnlySeasonRacesHaveRivalPlans()
    {
        Assert.False(RaceSettings.Classic.RivalPlans);
        Assert.False(RaceSettings.Full().RivalPlans);
        RaceSimulationSession tutorial = PaddockMaster.Cli.RaceViewer.CreateTutorialSession(26, 1);
        Assert.Single(tutorial.Simulation.GetSnapshot().Cars!.Select(car => car.Tyre).Distinct());
    }

    [Fact]
    public void AWetGridLeavesTheRivalsOnRainTyres()
    {
        IReadOnlyList<RaceEntry> entries = HarnessRaceEntryBuilder.CreateBalancedGrid(5);
        var race = new RaceSimulation(entries, 26, 5, settings: RaceSettings.Full() with
        {
            RivalPlans = true,
            RainByLap = Enumerable.Repeat(0.9, 26).ToArray()
        });
        race.RunQualifying();
        race.Start();
        race.RunToEnd();

        Assert.All(race.GetSnapshot().Cars!.Where(car => !car.Retired), car => Assert.False(RaceWeather.IsSlick(car.Tyre)));
    }

    // ---- On the pit wall ---------------------------------------------------------------

    [Fact]
    public void ThePitWallShowsThePlanSaysWhenItIsNearAndCanCallItOff()
    {
        (GameSession session, RaceSimulationSession race) = DryRace(Plan() with { StopLap = 9 });
        Guid team = session.State.PlayerTeam!.Id;
        OwnCarView car = race.GetView(team, 1).OwnCars![0];
        Assert.Equal("box L9, box L4 if rain", car.Orders);
        Assert.True(car.StopPending);

        while (race.Simulation.CurrentTick < 7 * RaceSimulation.SectorsPerLap)
        {
            race.Step();
        }

        Assert.Contains(Messages(race, team), text => text == "The stop for rain tyres is off: there is no rain.");
        Assert.Contains(Messages(race, team), text => text == "Planned stop at the end of lap 9 for hards. To stay out: Pit, Cancel stop.");

        Assert.Equal(RaceCommandSubmissionStatus.Accepted, race.Submit(new CancelPitCallCommand(1)).Status);
        Assert.Equal(string.Empty, race.GetView(team, 1).OwnCars![0].Orders);
        Assert.Equal(RaceCommandSubmissionStatus.Rejected, race.Submit(new CancelPitCallCommand(1)).Status);
        while (race.Simulation.CurrentTick < 10 * RaceSimulation.SectorsPerLap)
        {
            race.Step();
        }

        Assert.Equal(0, race.Simulation.GetSnapshot().Cars!.Single(item => item.DriverName == car.DriverName).PitStops);
    }

    [Fact]
    public void TheEngineerWatchesTheFuelToThePlannedStop()
    {
        CarStrategy plan = Plan() with { StopLap = 17 };
        string[] Calls(bool push)
        {
            (GameSession session, RaceSimulationSession race) = DryRace(plan);
            Guid team = session.State.PlayerTeam!.Id;
            race.Step();
            if (push)
            {
                race.Submit(new SetPaceCommand(1, PitWallPaceMode.Push));
            }

            while (race.Simulation.CurrentTick < 12 * RaceSimulation.SectorsPerLap)
            {
                race.Step();
            }

            return Messages(race, team);
        }

        // Half the flag's distance is no news when a stop is planned; missing the stop is.
        Assert.DoesNotContain(Calls(push: false), text => text.Contains("Fuel range"));
        Assert.Contains(Calls(push: true), text => text.StartsWith("Save fuel? Fuel range is", StringComparison.Ordinal) && text.EndsWith("away.", StringComparison.Ordinal));
    }

    [Fact]
    public void WithNothingCalledTheEngineerAsksForx()
    {
        (GameSession session, RaceSimulationSession race) = DryRace(Plan() with { StopLap = null });
        while (race.Simulation.Status != RaceStatus.Finished)
        {
            race.Step();
        }

        string[] calls = Messages(race, session.State.PlayerTeam!.Id);
        Assert.Contains(calls, text => text.StartsWith("Box for", StringComparison.Ordinal) && text.Contains("the fuel will not reach the flag"));
        Assert.Contains("The tank is empty: I'm coming in for fuel.", calls);
        Assert.DoesNotContain(race.Simulation.Events.OfType<OutOfFuelEvent>(), dry => dry.TeamName == "Northstar");
    }

    [Fact]
    public void ThePlayersOwnOrdersTakeThePlaceOfThePlans()
    {
        (GameSession session, RaceSimulationSession race) = DryRace(Plan() with { StopLap = 9, OpeningPace = CorePaceMode.Push });
        Guid team = session.State.PlayerTeam!.Id;
        race.Step();
        race.Submit(new SetPaceCommand(1, PitWallPaceMode.Conserve));
        race.Submit(new PitCallCommand(1, 10, PitWallTyre.Soft));

        Assert.Equal("box L11, box L4 if rain", race.GetView(team, 1).OwnCars![0].Orders);
        while (race.Simulation.CurrentTick < 11 * RaceSimulation.SectorsPerLap)
        {
            race.Step();
        }

        RaceCarSnapshot car = race.Simulation.GetSnapshot("Northstar").Cars!.Single(item => item.DriverName == race.GetView(team, 1).OwnCars![0].DriverName);
        Assert.Equal((1, TyreCompound.Soft, 0), (car.PitStops, car.Tyre, car.TyreAgeLaps));
        // Nothing put the pace back to standard on lap 6.
        Assert.Equal(CorePaceMode.Conserve, car.PaceMode);
    }

    // ---- The screen ----------------------------------------------------------------------

    [Theory]
    [InlineData(80, 23, false)]
    [InlineData(80, 23, true)]
    [InlineData(100, 29, false)]
    [InlineData(120, 39, false)]
    [InlineData(150, 46, false)]
    [InlineData(159, 45, true)]
    [InlineData(160, 50, false)]
    [InlineData(160, 50, true)]
    [InlineData(220, 60, false)]
    public void TheScreenFitsWithItsChoicesAndKeysInView(int width, int height, bool plain)
    {
        var theme = new Theme(plain, plain);
        foreach (StrategyBoard board in new[] { RaceLength.Short, RaceLength.Full }.SelectMany(length => Season(length).Take(5)))
        {
            foreach (StrategyFocus focus in new[] { new StrategyFocus(0, StrategyChoice.StartTyre), new StrategyFocus(1, StrategyChoice.RainStop) })
            {
                IReadOnlyList<string> lines = RaceStrategyRenderer.Build(theme, board, focus, string.Empty, practised: true, width, height);

                Assert.Equal(height, lines.Count);
                Assert.All(lines, line => Assert.True(Markup.Remove(line).Length <= width, Markup.Remove(line)));
                string text = Markup.Remove(string.Join('\n', lines));
                foreach (string part in new[]
                {
                    "ENTER Lock in and go to the grid", "READY PLANS", "START TYRE", "PLANNED STOP", "NEXT TYRE", "FIRST 5 LAPS", "IF RAIN, BOX",
                    "TYRE LIFE USED", "FUEL LEFT", "CHANCE OF RAIN BY LAP", $"CAR {focus.Car + 1}"
                })
                {
                    Assert.Contains(part, text);
                }

                Assert.All(board.Cars[focus.Car].Ready, ready => Assert.Contains(StrategyChoices.Tyres(ready.Plan.StartTyre), text, StringComparison.OrdinalIgnoreCase));
                if (width >= 150 && height >= 46)
                {
                    Assert.All(
                        new[] { "BOTH CARS TOGETHER", "HOW TO READ THIS", "TYRES AND STOPS", "WHAT RIVALS MAY DO", "Only the starting tyre is final." },
                        part => Assert.Contains(part, text));
                }

                if (plain)
                {
                    Assert.All(text, letter => Assert.True(letter < 128, text));
                }
            }
        }
    }

    [Fact]
    public void TheKeysChangeOneCarsPlanAndEnterLocksBothIn()
    {
        GameSession session = Qualified();
        StrategyBoard start = session.GetStrategyBoard()!;
        CarStrategy ready = start.Cars[0].Ready[1].Plan;

        // Going back keeps what was changed, and sets nothing for the other car.
        Assert.False(Play(session, ConsoleKey.B, ConsoleKey.Escape));
        Assert.Equal((ready, true), (session.GetStrategyBoard()!.Cars[0].Plan, session.GetStrategyBoard()!.Cars[0].Chosen));
        Assert.False(session.GetStrategyBoard()!.Cars[1].Chosen);

        // Car 2: hards as far right as they go, then a stop at its best lap, a lap later, pushing first.
        Assert.True(Play(session,
            ConsoleKey.D2, ConsoleKey.RightArrow, ConsoleKey.RightArrow, ConsoleKey.RightArrow,
            ConsoleKey.N, ConsoleKey.DownArrow, ConsoleKey.RightArrow, ConsoleKey.RightArrow,
            ConsoleKey.Tab, ConsoleKey.Tab, ConsoleKey.LeftArrow, ConsoleKey.LeftArrow, ConsoleKey.Enter));
        StrategyBoard done = session.GetStrategyBoard()!;
        CarStrategy second = done.Cars[1].Plan;
        Assert.All(done.Cars, car => Assert.True(car.Chosen));
        Assert.Equal(ready, done.Cars[0].Plan);
        Assert.Equal((TyreCompound.Hard, CorePaceMode.Push), (second.StartTyre, second.OpeningPace));
        Assert.InRange(second.StopLap!.Value, StrategyRules.FirstStopLap, StrategyRules.LastStopLap(done.Laps));

        Assert.False(Play(session, ConsoleKey.E, ConsoleKey.Escape));
        Assert.All(session.GetStrategyBoard()!.Cars, car => Assert.Equal(car.Ready[0].Plan, car.Plan));
    }

    [Fact]
    public void EnterRacesThePlansThatWereOnTheScreen()
    {
        GameSession session = Qualified();
        CarStrategy[] shown = session.GetStrategyBoard()!.Cars.Select(car => car.Plan).ToArray();

        Assert.True(Play(session, ConsoleKey.Enter));

        Assert.Equal(shown, session.CurrentWeekend()!.Cars.Select(car => car.Strategy));
        Assert.False(Play(RaceSummaryTests.StartedSession(), ConsoleKey.Enter)); // No grid, nothing to plan.
    }

    // ---- Saves -------------------------------------------------------------------------------

    [Fact]
    public void APlanIsSavedAndAVersionEightSaveHasNone()
    {
        GameSession session = Qualified();
        string driver = session.State.PlayerTeam!.Drivers[0].Name;
        session.Execute(new SetRaceStrategyCommand(driver, Plan()));
        var store = new SaveSlotStore(_directory);
        store.Save("Northstar", session.State);
        Assert.Equal(Plan(), store.Load("Northstar", Pools()).CurrentWeekend()!.Cars[0].Strategy);

        string path = store.PathFor("Northstar");
        JsonObject json = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
        foreach (JsonNode? car in json["Season"]!["Calendar"]![0]!["Weekend"]!["Cars"]!.AsArray())
        {
            Assert.True(car!.AsObject().Remove("Strategy"));
        }

        json["SaveVersion"] = 8;
        File.WriteAllText(path, json.ToJsonString());

        GameSession old = store.Load("Northstar", Pools());

        Assert.Equal(SaveMigrations.CurrentVersion, old.State.SaveVersion);
        Assert.All(old.CurrentWeekend()!.Cars, car => Assert.Null(car.Strategy));
        Assert.Equal(20, old.CurrentWeekend()!.Grid!.Count);
        Assert.NotNull(old.GetStrategyBoard());
        Assert.True(old.Execute(new CompleteCurrentSeasonRaceCommand()).Succeeded);
    }

    // ---- Helpers -------------------------------------------------------------------------------

    private static CarStrategy Plan() => new(TyreCompound.Medium, 9, TyreCompound.Hard, CorePaceMode.Neutral, 4);

    private static NamePools Pools() => new(
        Enumerable.Range(1, 12).Select(index => $"Team {index}").ToArray(),
        Enumerable.Range(1, 30).Select(index => $"Driver {index}").ToArray(),
        Enumerable.Range(1, 4).Select(index => $"Staff {index}").ToArray());

    private static GameSession Started(int seed, RaceLength length = RaceLength.Half)
    {
        GameSession session = GameSession.Create(seed, Pools());
        foreach (GameCommand command in new GameCommand[]
        {
            new CreateTeamCommand("Northstar"), new AdvancePhaseCommand(GamePhase.Management), new SetRaceLengthCommand(length), new StartSeasonCommand()
        })
        {
            Assert.True(session.Execute(command).Succeeded);
        }

        return session;
    }

    private static GameSession Qualified(int seed = 2026, RaceLength length = RaceLength.Half)
    {
        GameSession session = Started(seed, length);
        Assert.True(session.Execute(new RunTrackSessionCommand(SessionKind.Qualifying, Simulate: true)).Succeeded);
        return session;
    }

    /// <summary>The board at each round of a season.</summary>
    private static IEnumerable<StrategyBoard> Season(RaceLength length)
    {
        GameSession session = Started(2026, length);
        int rounds = session.State.Season!.Calendar.Count;
        for (int round = 0; round < rounds; round++)
        {
            Assert.True(session.Execute(new RunTrackSessionCommand(SessionKind.Qualifying, Simulate: true)).Succeeded);
            yield return session.GetStrategyBoard()!;
            Assert.True(session.Execute(new CompleteCurrentSeasonRaceCommand()).Succeeded);
            session.Execute(new AdvanceToNextSeasonEventCommand());
        }
    }

    private static void Set(GameSession session, StrategyBoard board, Func<StrategyCar, CarStrategy> plan)
    {
        foreach (StrategyCar car in board.Cars)
        {
            Assert.True(session.Execute(new SetRaceStrategyCommand(car.DriverName, plan(car))).Succeeded);
        }
    }

    private static RaceReport Run(GameSession session, StrategyBoard board, Func<StrategyCar, CarStrategy> plan)
    {
        Set(session, board, plan);
        RaceSimulation race = session.CreateCurrentSeasonRaceSimulation();
        race.RunToEnd();
        return race.GetReport();
    }

    /// <summary>
    /// The first seed whose opening race is dry and runs both the player's cars
    /// to the flag, with car 1 on <paramref name="plan"/>; its pit wall is on the grid.
    /// </summary>
    private static (GameSession Session, RaceSimulationSession Race) DryRace(CarStrategy? plan = null)
    {
        foreach (int seed in Enumerable.Range(1, 200))
        {
            GameSession session = Qualified(seed);
            Team team = session.State.PlayerTeam!;
            if (session.GetWeekendForecast()[2].PeakRain > 0)
            {
                continue;
            }

            session.Execute(new SetRaceStrategyCommand(team.Drivers[0].Name, plan));
            RaceSimulation trial = session.CreateCurrentSeasonRaceSimulation();
            trial.RunToEnd();
            if (trial.GetResults().Any(result => result.TeamName == team.Name && result.Status != "Finished"))
            {
                continue;
            }

            return (session, new RaceSimulationSession(
                session.CreateCurrentSeasonRaceSimulation(), team.Id, team.Name, team.Drivers.Take(2).Select(driver => driver.Name).ToArray(), null, "SIL"));
        }

        throw new InvalidOperationException("No dry race found.");
    }

    private static string[] Messages(RaceSimulationSession race, Guid team) =>
        race.GetView(team, 1).Radio!.Messages.Select(message => message.Text).ToArray();

    /// <summary>A 20-lap race with rain from a lap on, with the player as Team 0.</summary>
    private static RaceSimulation Race(int rainFrom, double rain)
    {
        RaceEntry[] entries = Enumerable.Range(0, 20)
            .Select(index => new RaceEntry($"Team {index / 2}", 70, 70, 95, 78 - index / 3, DriverName: $"Driver {index}"))
            .ToArray();
        var race = new RaceSimulation(entries, 20, 5, settings: new RaceSettings(
            RaceControl: false,
            PlayerTeams: new[] { "Team 0" },
            RainByLap: Enumerable.Range(1, 20).Select(lap => lap >= rainFrom ? rain : 0).ToArray()));
        race.RunQualifying();
        race.Start();
        return race;
    }

    private static void Order(RaceSimulation race, RaceCommand command, int lap) =>
        race.QueueCommand(command, (lap - 1) * RaceSimulation.SectorsPerLap + 1);

    private static void RunLaps(RaceSimulation race, int laps)
    {
        for (int lap = 0; lap < laps; lap++)
        {
            race.StepLap();
        }
    }

    private static bool Play(GameSession session, params ConsoleKey[] keys)
    {
        var console = new TestConsole().Width(160).Height(51);
        return RaceStrategyScreen.Run(console, new Keys(keys), new Theme(), session);
    }

    private sealed class Keys(IEnumerable<ConsoleKey> keys) : IKeyReader
    {
        private readonly Queue<ConsoleKey> _keys = new(keys);

        public bool KeyAvailable => _keys.Count > 0;

        public ConsoleKeyInfo ReadKey()
        {
            ConsoleKey key = _keys.Dequeue();
            char letter = key is >= ConsoleKey.D0 and <= ConsoleKey.D9 ? (char)('0' + (key - ConsoleKey.D0)) : '\0';
            return new ConsoleKeyInfo(letter, key, false, false, false);
        }
    }
}
