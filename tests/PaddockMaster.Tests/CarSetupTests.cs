using System.Text.Json;
using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Cli.Screens;
using PaddockMaster.Cli.Title;
using PaddockMaster.Core;
using Spectre.Console;
using Spectre.Console.Testing;

namespace PaddockMaster.Tests;

public sealed class CarSetupTests
{
    private static readonly CircuitProfile Monza = SeasonCalendar.Find("Monza").Character;
    private static readonly CircuitProfile Barcelona = SeasonCalendar.Find("Barcelona").Character;

    // ---- The rules ---------------------------------------------------------

    [Fact]
    public void FastCircuitsWantLessWingAndLongerGears()
    {
        CarSetup fast = CarSetupRules.Best(Monza, "Ana Reyes");
        CarSetup twisty = CarSetupRules.Best(Barcelona, "Ana Reyes");

        Assert.True(fast.RearWing < twisty.RearWing);
        Assert.True(fast.Gearing > twisty.Gearing);
        Assert.Equal(fast, CarSetupRules.Best(Monza, "Ana Reyes"));
    }

    [Fact]
    public void TheRangeAlwaysHoldsTheBestAndTheCrewsSettingAndNarrowsWithPractice()
    {
        foreach (Circuit circuit in SeasonCalendar.Circuits)
        {
            foreach (string driver in Enumerable.Range(1, 40).Select(index => $"Driver {index}"))
            {
                CarSetup best = CarSetupRules.Best(circuit.Character, driver);
                int lastWidth = int.MaxValue;
                foreach (double found in new[] { 0d, 60, 90 })
                {
                    double[] areas = Enumerable.Repeat(found, SetupRules.Areas.Count).ToArray();
                    SetupRange range = CarSetupRules.Range(circuit.Character, driver, areas);
                    Assert.Equal(7, range.Count(best));
                    foreach (bool wet in new[] { false, true })
                    {
                        CarSetup crew = CarSetupRules.Crew(circuit.Character, driver, areas, wet);
                        Assert.Equal(7, range.Count(crew));
                        Assert.Equal(0, CarSetupRules.Misfit(crew, best));
                    }

                    int width = CarSetup.Settings.Sum(setting => range.High[setting] - range.Low[setting]);
                    Assert.True(width < lastWidth);
                    lastWidth = width;
                }

                Assert.True(best.Valid);
                foreach (bool wet in new[] { false, true })
                {
                    Assert.Equal(0, CarSetupRules.Misfit(CarSetupRules.Rival(circuit.Character, "Ion Racing", driver, wet), best));
                }
            }
        }
    }

    [Fact]
    public void ASetupTradesSpeedForGripAndEvensOutOverADryLap()
    {
        var level = new CarSetup(5, 5, 5, 5, 5, 5, 5);
        SetupEffect wing = CarSetupRules.Effect(level with { FrontWing = 6, RearWing = 6 }, level, Barcelona);
        Assert.True(wing.Straight < 0 && wing.Fast > 0 && wing.StraightSpeed < 0);
        Assert.True(wing.WearPercent < 0 && wing.WetSeconds < 0);

        SetupEffect firm = CarSetupRules.Effect(level with { Suspension = 7, TyrePressure = 7 }, level, Barcelona);
        Assert.True(firm.WearPercent > 0 && firm.WetSeconds > 0);

        foreach (SetupEffect effect in new[] { wing, firm })
        {
            (double straight, double slow, double fast, double braking) = Barcelona.LapMix();
            Assert.Equal(0, effect.Straight * straight + effect.Slow * slow + effect.Fast * fast + effect.Braking * braking, 6);
        }

        Assert.Equal(
            CornerBalance.RearSlides,
            CarSetupRules.Effect(level with { RearWing = 3 }, level, Barcelona).Balance);
    }

    [Fact]
    public void ABadSetupLosesTheRaceAndMoreWingHelpsInTheRain()
    {
        CarSetup best = CarSetupRules.Best(Monza, "Driver 0");
        double Time(CarSetup? setup, double rain) => Enumerable.Range(1, 6).Sum(seed =>
        {
            RaceEntry[] entries = Enumerable.Range(0, 20)
                .Select(index => new RaceEntry(
                    $"Team {index}", 70, 70, 100, 70, DriverName: $"Driver {index}", Setup: index == 0 ? setup : null,
                    StartingTyre: TyreCompound.Medium))
                .ToArray();
            var race = new RaceSimulation(
                entries, 12, seed, Monza, new RaceSettings(PlayerTeams: new[] { "Team 0" }, RainByLap: Enumerable.Repeat(rain, 12).ToArray()));
            race.RunQualifying();
            race.Start();
            race.RunToEnd();
            return race.GetReport().Cars.Single(car => car.DriverName == "Driver 0").Laps.Sum(lap => lap.LapTime);
        });

        CarSetup wrong = CarSetup.Create(setting => best[setting] > 5 ? best[setting] - 4 : best[setting] + 4);
        Assert.True(Time(wrong, 0) > Time(best, 0));
        CarSetup rain = best with { FrontWing = best.FrontWing + 1, RearWing = best.RearWing + 1, RideHeight = best.RideHeight + 1 };
        Assert.True(Time(rain, 0.8) < Time(best, 0.8));
    }

    [Fact]
    public void SetupsAreStoredAsAShortStringAndRefusedOffTheScale()
    {
        var setup = new CarSetup(4, 2, 8, 4, 8, 8, 8);
        string json = JsonSerializer.Serialize(setup);

        Assert.Equal("\"4 2 8 4 8 8 8\"", json);
        Assert.Equal(setup, JsonSerializer.Deserialize<CarSetup>(json));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<CarSetup>("\"4 2 8 4 8 8 11\""));
        Assert.Equal("firm 8", CarSetupRules.ValueOf(SetupSetting.Suspension, 8));
        Assert.Equal("56.5% F", CarSetupRules.ValueOf(SetupSetting.BrakeBias, 8));
        Assert.Equal("23.4 psi", CarSetupRules.ValueOf(SetupSetting.TyrePressure, 8));
        Assert.Equal("28 mm", CarSetupRules.ValueOf(SetupSetting.RideHeight, 4));
    }

    // ---- The weekend -------------------------------------------------------

    [Fact]
    public void AChosenSetupReachesTheCarAndTheSummaryUntilQualifyingFixesIt()
    {
        GameSession session = RaceSummaryTests.StartedSession();
        CarSetupSheet before = session.GetSetupBench()!.Cars[0];
        Assert.True(before.ByCrew);
        CarSetup chosen = before.Setup with { RearWing = before.Setup.RearWing == 1 ? 5 : 1, Gearing = 10 };

        Assert.True(session.Execute(new SetCarSetupCommand(before.DriverName, chosen)).Succeeded);
        Assert.False(session.Execute(new SetCarSetupCommand("Nobody", chosen)).Succeeded);
        Assert.False(session.Execute(new SetCarSetupCommand(before.DriverName, chosen with { Gearing = 11 })).Succeeded);
        SetupBench bench = session.GetSetupBench()!;
        Assert.Equal((chosen, false), (bench.Cars[0].Setup, bench.Cars[0].ByCrew));
        Assert.True(bench.Cars[1].ByCrew);

        // Practice keeps the choice and shows the crew more.
        Assert.True(session.Execute(new RunTrackSessionCommand(SessionKind.Practice, Simulate: true)).Succeeded);
        Assert.Equal(chosen, session.GetSetupBench()!.Cars[0].Setup);
        Assert.Null(session.GetSetupBench()!.Locked);

        Assert.True(session.Execute(new RunTrackSessionCommand(SessionKind.Qualifying, Simulate: true)).Succeeded);
        CommandResult late = session.Execute(new SetCarSetupCommand(before.DriverName, null));
        Assert.False(late.Succeeded);
        Assert.Contains("Parc ferme", late.Error);

        CarSetup crews = session.GetSetupBench()!.Cars[1].Setup;
        Assert.True(session.Execute(new CompleteCurrentSeasonRaceCommand()).Succeeded);
        RaceReport report = session.State.Season!.Calendar[0].Report!;
        Assert.Equal(chosen, report.Cars.Single(car => car.DriverName == before.DriverName).Dialled);
        Assert.Contains(report.Cars, car => car.TeamName == "Northstar" && car.Dialled == crews);
        Assert.All(report.Cars, car => Assert.NotNull(car.Dialled));
        Assert.All(report.Cars.Where(car => car.TeamName != "Northstar"), car => Assert.Null(car.Best));
    }

    [Fact]
    public void ASetupIsKeptForTheCircuitFromTheGarageOrFromARaceRun()
    {
        GameSession session = RaceSummaryTests.StartedSession();
        SetupBench bench = session.GetSetupBench()!;
        Assert.Null(bench.Saved);
        Assert.True(session.Execute(new SaveCarSetupCommand(bench.Cars[0].DriverName)).Succeeded);
        Assert.Equal(new SavedSetup(bench.Circuit, bench.Cars[0].DriverName, bench.Cars[0].Setup), session.GetSetupBench()!.Saved);

        Assert.False(session.Execute(new SaveCarSetupCommand(bench.Cars[1].DriverName, 0)).Succeeded);
        Assert.True(session.Execute(new CompleteCurrentSeasonRaceCommand()).Succeeded);
        string rival = session.State.Season!.Calendar[0].Report!.Cars.First(car => car.TeamName != "Northstar").DriverName;
        Assert.False(session.Execute(new SaveCarSetupCommand(rival, 0)).Succeeded);
        Assert.True(session.Execute(new SaveCarSetupCommand(bench.Cars[1].DriverName, 0)).Succeeded);

        // One for each circuit: the second replaced the first.
        SavedSetup kept = Assert.Single(session.State.SavedSetups!);
        Assert.Equal(bench.Cars[1].DriverName, kept.DriverName);
        GameState loaded = JsonSerializer.Deserialize<GameState>(JsonSerializer.Serialize(session.State))!;
        Assert.Equal(session.State.SavedSetups, loaded.SavedSetups);
    }

    // ---- The setup screen --------------------------------------------------

    [Theory]
    [InlineData(80, 23, false)]
    [InlineData(80, 23, true)]
    [InlineData(120, 29, false)]
    [InlineData(200, 55, true)]
    [InlineData(160, 50, false)]
    [InlineData(150, 45, false)]
    [InlineData(150, 45, true)]
    [InlineData(120, 39, false)]
    public void TheSetupScreenFitsWithItsKeysInView(int width, int height, bool plain)
    {
        GameSession session = RaceSummaryTests.StartedSession();
        var theme = new Theme(plain, plain);
        foreach (string stage in new[] { "crew", "wet", "dry", "far out", "fixed" })
        {
            foreach (CarSetupSheet sheet in session.GetSetupBench()!.Cars)
            {
                // The same readings at both ends of every scale, and both leans.
                CarSetup? chosen = stage switch
                {
                    "wet" => sheet.Leans[0].Setup,
                    "dry" => sheet.Leans[1].Setup,
                    "far out" => sheet.CarNumber == 1 ? new CarSetup(10, 10, 1, 10, 1, 10, 1) : new CarSetup(1, 1, 10, 1, 10, 1, 10),
                    _ => null
                };
                Assert.True(chosen is null || session.Execute(new SetCarSetupCommand(sheet.DriverName, chosen)).Succeeded);
            }

            if (stage == "fixed")
            {
                session.Execute(new RunTrackSessionCommand(SessionKind.Qualifying, Simulate: true));
            }

            SetupBench bench = session.GetSetupBench()!;
            Assert.Equal(stage == "fixed", bench.Locked is not null);
            foreach (int car in new[] { 0, 1 })
            {
                for (int row = 0; row < 7; row++)
                {
                    IReadOnlyList<string> lines = CarSetupRenderer.Build(theme, bench, new SetupView(car, row, Team: "Northstar - R9 100 000"), width, height);
                    Assert.Equal(height, lines.Count);
                    Assert.All(lines, line => Assert.True(Markup.Remove(line).Length <= width, Markup.Remove(line)));
                    string text = Markup.Remove(string.Join('\n', lines));
                    Assert.Contains("ENTER", text);
                    Assert.Contains("Tyre pressure", text);
                    Assert.DoesNotContain("…", text);
                    if (plain)
                    {
                        Assert.All(text, letter => Assert.True(letter < 128, text));
                    }
                }
            }
        }
    }

    [Fact]
    public void TheKeysMoveCopyKeepLoadAndHandBackASetup()
    {
        GameSession session = RaceSummaryTests.StartedSession();
        CarSetupSheet[] start = session.GetSetupBench()!.Cars.ToArray();
        int wing = start[0].Setup.FrontWing;

        Run(session, ConsoleKey.LeftArrow, ConsoleKey.DownArrow, ConsoleKey.RightArrow, ConsoleKey.S);
        CarSetup moved = start[0].Setup.With(SetupSetting.FrontWing, wing - 1).With(SetupSetting.RearWing, start[0].Setup.RearWing + 1);
        Assert.Equal(moved, session.GetSetupBench()!.Cars[0].Setup);
        Assert.Equal(moved, session.GetSetupBench()!.Saved!.Setup);

        Run(session, ConsoleKey.Tab, ConsoleKey.C);
        Assert.Equal(moved, session.GetSetupBench()!.Cars[1].Setup);

        Run(session, ConsoleKey.R, ConsoleKey.Tab, ConsoleKey.R);
        Assert.All(session.GetSetupBench()!.Cars, car => Assert.True(car.ByCrew));

        string shown = Run(session, ConsoleKey.L);
        Assert.Equal(moved, session.GetSetupBench()!.Cars[0].Setup);
        Assert.Contains("Loaded the setup", shown);
    }

    [Fact]
    public void ALeanStaysInTheRangeAndKeepsTheWingsInStep()
    {
        foreach (Circuit circuit in SeasonCalendar.Circuits)
        {
            for (int driver = 0; driver < 40; driver++)
            {
                string name = $"Driver {driver}";
                double[] areas = Enumerable.Repeat(driver % 3 * 45d, SetupRules.Areas.Count).ToArray();
                SetupRange range = CarSetupRules.Range(circuit.Character, name, areas);
                foreach (bool wetRace in new[] { false, true })
                {
                    CarSetup crew = CarSetupRules.Crew(circuit.Character, name, areas, wetRace);
                    CarSetup wet = CarSetupRules.Lean(SetupLeanKind.Wet, crew, range, wetRace);
                    CarSetup dry = CarSetupRules.Lean(SetupLeanKind.Dry, crew, range, wetRace);
                    foreach (CarSetup lean in new[] { wet, dry })
                    {
                        Assert.All(CarSetup.Settings, setting => Assert.True(
                            lean[setting] == crew[setting] || range.Contains(setting, lean[setting])));
                        // A click added for rain may come off the rear; otherwise the wings move together.
                        int step = lean.RearWing - crew.RearWing - (lean.FrontWing - crew.FrontWing);
                        Assert.True(step == 0 || (wetRace && step == -1), $"{circuit.Name} {name}: {step}");
                    }

                    // Each does what it is for, or stays as the crew's.
                    Assert.True(wet == crew || CarSetupRules.Effect(wet, crew, circuit.Character).WetSeconds < 0);
                    Assert.True(dry == crew || CarSetupRules.Effect(dry, crew, circuit.Character).StraightSpeed > 0);
                }
            }
        }
    }

    [Fact]
    public void OneClickFromHereIsWhatMovingTheSettingDoes()
    {
        GameSession session = RaceSummaryTests.StartedSession();
        CarSetupSheet before = session.GetSetupBench()!.Cars[0];
        SetupStep up = before.Up[(int)SetupSetting.Suspension]!;
        Assert.Equal(before.Setup.Suspension + 1, up.Click);
        Assert.Equal(before.Range.Contains(SetupSetting.Suspension, up.Click), up.InRange);

        // From the crew's setup, one click is all that has changed.
        session.Execute(new SetCarSetupCommand(before.DriverName, before.Setup with { Suspension = up.Click }));
        Assert.Equal(up.Effect, session.GetSetupBench()!.Cars[0].Change);

        session.Execute(new SetCarSetupCommand(before.DriverName, before.Setup with { Suspension = CarSetup.Maximum }));
        CarSetupSheet end = session.GetSetupBench()!.Cars[0];
        Assert.Null(end.Up[(int)SetupSetting.Suspension]);
        Assert.NotNull(end.Down[(int)SetupSetting.Suspension]);
    }

    [Fact]
    public void WAndDLeanTheCarAndTheBigScreenSaysWhichIsFitted()
    {
        GameSession session = RaceSummaryTests.StartedSession();
        CarSetupSheet start = session.GetSetupBench()!.Cars[0];
        string Screen(int row) => Markup.Remove(string.Join('\n', CarSetupRenderer.Build(
            new Theme(), session.GetSetupBench()!, new SetupView(0, row, Team: "Northstar"), 160, 50)));

        string crews = Screen(0);
        Assert.Contains("HOW READY IS THE SETUP", crews);
        Assert.Contains("This is the crew's setup, so nothing", crews);
        Assert.Contains("Set by the crew. Safe as it is", crews);
        Assert.DoesNotContain("is on the car now", crews);

        Assert.Contains("Wet lean fitted to", Run(session, ConsoleKey.W));
        Assert.Equal(start.Leans[0].Setup, session.GetSetupBench()!.Cars[0].Setup);
        Assert.True(session.GetSetupBench()!.Cars[0].Leans[0].Fitted);
        string wet = Screen(2);
        Assert.Contains("Wet lean is on the car now.", wet);
        Assert.Contains("SUSPENSION lit on the car", wet);
        // The crew's own setting stays marked on the slider.
        Assert.Contains(wet.Split('\n'), line => line.Contains('●') && line.Contains('○') && !line.Contains("best range"));

        Run(session, ConsoleKey.D);
        Assert.Equal(start.Leans[1].Setup, session.GetSetupBench()!.Cars[0].Setup);
        Run(session, ConsoleKey.R);
        Assert.True(session.GetSetupBench()!.Cars[0].ByCrew);

        session.Execute(new RunTrackSessionCommand(SessionKind.Qualifying, Simulate: true));
        Assert.Contains("Parc ferme", Run(session, ConsoleKey.W));
        Assert.True(session.GetSetupBench()!.Cars[0].ByCrew);
    }

    [Fact]
    public void EverySettingLightsItsOwnPartOfTheCar()
    {
        SetupBench bench = RaceSummaryTests.StartedSession().GetSetupBench()!;
        string[] cars = Enumerable.Range(0, CarSetup.Settings.Count).Select(row => string.Join('\n', CarSetupRenderer
            .Build(new Theme(noColor: true, ascii: true), bench, new SetupView(0, row), 160, 50).Where(line => line.Contains('#')))).ToArray();
        Assert.Equal(cars.Length, cars.Distinct().Count());
    }

    [Fact]
    public void TheMenuOffersTheSetupOnlyAtARaceWeekend()
    {
        Assert.Null(Assert.Single(HomeMenu.Build(RaceSummaryTests.StartedSession()), item => item.Label == CarSetupScreen.MenuLabel).Locked);
        Assert.Equal("Opens at the next race weekend.",
            Assert.Single(HomeMenu.Build(RaceSummaryTests.RacedSession()), item => item.Label == CarSetupScreen.MenuLabel).Locked);
    }

    // ---- The race summary --------------------------------------------------

    [Fact]
    public void TheSummaryExplainsAWrongSettingAndSavesTheBetterCar()
    {
        GameSession session = RaceSummaryTests.StartedSession();
        CarSetupSheet first = session.GetSetupBench()!.Cars[0];
        int wrong = first.Setup.RearWing > 5 ? 1 : 10;
        Assert.True(session.Execute(new SetCarSetupCommand(first.DriverName, first.Setup with { RearWing = wrong })).Succeeded);
        Assert.True(session.Execute(new CompleteCurrentSeasonRaceCommand()).Succeeded);
        RaceReport report = session.State.Season!.Calendar[0].Report!;
        SetupDebrief setups = SetupDebrief.Build(RaceDebrief.Build(report, "Northstar"))!;

        OwnSetup car = setups.Own.Single(item => item.Car.Car.DriverName == first.DriverName);
        Assert.True(car.Misfit > 0);
        Assert.StartsWith("Rear wing too", car.Findings[0].Text);
        Assert.StartsWith($"rear wing {wrong} to ", Assert.Single(car.Changes));
        Assert.NotEqual(first.DriverName, setups.ToSave.Car.Car.DriverName);
        Assert.Equal(18, setups.Rivals.Count);
        Assert.All(setups.Rivals.Where(rival => rival.Sureness == 3), rival =>
            Assert.Equal(SetupDebrief.Wing(rival.Car.Car.Dialled!), rival.Wing));

        var theme = new Theme();
        var console = new TestConsole().Width(120).Height(60);
        DebriefCar? saved = null;
        RaceSummaryScreen.Run(
            console,
            new Keys(new[] { ConsoleKey.S, ConsoleKey.RightArrow, ConsoleKey.S, ConsoleKey.Enter }),
            theme,
            new RaceSummaryRenderer(theme, report, "Northstar", "Silverstone"),
            saveSetup: item =>
            {
                Assert.Null(saved);
                saved = item;
                return "saved for Silverstone";
            });
        Assert.Equal(setups.ToSave.Car.Car.DriverName, saved!.Car.DriverName);
        Assert.Contains("THE OTHER 18 CARS", console.Output);
        Assert.Contains("NEXT TIME AT SILVERSTONE", console.Output);
        Assert.Contains("saved for Silverstone", console.Output);
    }

    private static string Run(GameSession session, params ConsoleKey[] keys)
    {
        var console = new TestConsole().Width(100).Height(30);
        CarSetupScreen.Run(console, new Keys(keys.Append(ConsoleKey.Enter)), new Theme(), session);
        return console.Output;
    }

    private sealed class Keys(IEnumerable<ConsoleKey> keys) : IKeyReader
    {
        private readonly Queue<ConsoleKey> _keys = new(keys);

        public bool KeyAvailable => _keys.Count > 0;

        public ConsoleKeyInfo ReadKey() => new('\0', _keys.Dequeue(), false, false, false);
    }
}
