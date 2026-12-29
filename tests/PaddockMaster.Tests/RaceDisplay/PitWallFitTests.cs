using System.Globalization;
using System.Text.RegularExpressions;
using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Cli.RaceDisplay.Layouts;
using PaddockMaster.Cli.RaceDisplay.Session;
using PaddockMaster.Core;
using Spectre.Console.Testing;

namespace PaddockMaster.Tests.RaceDisplay;

/// <summary>
/// Every race screen fills the terminal exactly: no line wider than the
/// terminal, no extra rows, and every box that opens also closes.
/// </summary>
public sealed class PitWallFitTests
{
    public static TheoryData<int, int, PitWallScreenFocus> Screens()
    {
        var data = new TheoryData<int, int, PitWallScreenFocus>();
        foreach ((int width, int height) in new[] { (80, 24), (120, 30), (120, 40), (160, 45), (173, 51), (220, 60) })
        {
            foreach (PitWallScreenFocus focus in Enum.GetValues<PitWallScreenFocus>())
            {
                data.Add(width, height, focus);
            }
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Screens))]
    public void EveryScreenFitsTheTerminal(int width, int height, PitWallScreenFocus focus)
    {
        AssertFits(Render(LiveView(), width, height, focus), width, height);
        AssertFits(Render(LiveView(steps: 0), width, height, focus), width, height);
    }

    private static void AssertFits(string[] lines, int width, int height)
    {
        Assert.Equal(height, lines.Length);
        Assert.All(lines, line => Assert.True(line.Length <= width, $"{line.Length} > {width}: {line}"));
        string all = string.Join('\n', lines);
        Assert.Equal(all.Count(c => c == '╭'), all.Count(c => c == '╰'));
        Assert.Equal(all.Count(c => c == '╮'), all.Count(c => c == '╯'));
    }

    [Theory]
    [InlineData(PitWallScreenFocus.Map)]
    [InlineData(PitWallScreenFocus.PitWall)]
    public void EveryScreenFitsAboveTheTutorialCard(PitWallScreenFocus focus)
    {
        var console = new TestConsole().Width(80).Height(24);
        console.Write(new PitWallScreenRenderer(new Theme()).Build(
            LiveView(), 80, 24, 1, focus, PaddockMaster.Cli.RaceDisplay.Tutorial.TutorialCard.Height));
        string[] lines = console.Output.TrimEnd('\n').Replace("\r", string.Empty).Split('\n');

        Assert.Equal(24 - PaddockMaster.Cli.RaceDisplay.Tutorial.TutorialCard.Height, lines.Length);
        Assert.All(lines, line => Assert.True(line.Length <= 80, line));
        string all = string.Join('\n', lines);
        Assert.Equal(all.Count(c => c == '╭'), all.Count(c => c == '╰'));
    }

    [Theory]
    [InlineData(120, 40)]
    [InlineData(160, 45)]
    [InlineData(173, 51)]
    public void LargePitWallShowsTheWholeFieldOnOneLineEach(int width, int height)
    {
        RaceView view = LiveView();
        string output = string.Join('\n', Render(view, width, height, PitWallScreenFocus.PitWall));

        Assert.DoesNotContain(" OF 20", output);
        foreach (RaceTimingRow row in view.TimingRows!)
        {
            Assert.Matches(new Regex($@"│\s+\S?{row.Position} "), output);
        }
    }

    [Fact]
    public void CompactTimingSaysHowManyCarsItShows()
    {
        string output = string.Join('\n', Render(LiveView(), 80, 24, PitWallScreenFocus.PitWall));

        Assert.Matches(new Regex(@"TIMING · \d+ OF 20"), output);
    }

    [Fact]
    public void WideLayoutShowsBattleAndUnreadRadio()
    {
        string output = string.Join('\n', Render(LiveView(), 160, 45, PitWallScreenFocus.PitWall));

        Assert.Contains("BATTLE", output);
        Assert.Contains("UNREAD", output);
        Assert.Contains("TELEMETRY", output);
    }

    [Fact]
    public void DecimalsUseAPointWhateverTheCulture()
    {
        CultureInfo before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            foreach ((int width, int height) in new[] { (80, 24), (160, 45) })
            {
                string output = string.Join('\n', Render(LiveView(), width, height, PitWallScreenFocus.PitWall));
                Assert.DoesNotMatch(new Regex(@"\d,\d+s"), output);
                Assert.DoesNotMatch(new Regex(@"\dss"), output);
            }
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    [Fact]
    public void ALongRadioCallEndsInAnEllipsisInsteadOfStoppingMidSentence()
    {
        string longText = string.Join(' ', Enumerable.Repeat("Box now for the softs and push hard on the out lap.", 4));
        var view = new RaceView(
            12,
            24,
            TimeSpan.FromMinutes(35),
            RaceSessionPhase.Racing,
            RaceFlagState.Green,
            true,
            Radio: new RadioPanelView(
                1,
                new[]
                {
                    new RadioMessageView(
                        12,
                        "23:08",
                        RadioMessageType.Engineer,
                        "ENGINEER",
                        "HALE",
                        longText,
                        IsUnread: true,
                        NeedsReply: true,
                        QuickOptions: new[] { "Box this lap", "Stay out" })
                }));

        string output = string.Join('\n', Render(view, 80, 24, PitWallScreenFocus.PitWall));

        Assert.Contains("…", output);
        Assert.Contains("Y Box this lap", output);
        Assert.Contains("N Stay out", output);
    }

    [Theory]
    [InlineData(80, 24)]
    [InlineData(120, 30)]
    [InlineData(120, 40)]
    [InlineData(125, 44)]
    public void TheMapHasStrategyAndRadioBelowTheTimingAndYourCarsBelowTheMap(int width, int height)
    {
        string[] lines = Render(LiveView(), width, height, PitWallScreenFocus.Map);

        (int Row, int Column) map = PanelAt(lines, "MAP ·");
        (int Row, int Column) cars = PanelAt(lines, "YOUR CARS");
        (int Row, int Column) timing = PanelAt(lines, "TIMING");
        (int Row, int Column) strategy = PanelAt(lines, "STRATEGY");
        (int Row, int Column) radio = PanelAt(lines, "RADIO");
        Assert.Equal(0, map.Column);
        Assert.Equal(0, cars.Column);
        Assert.True(cars.Row > map.Row);
        Assert.True(timing.Column > 0);
        Assert.Equal(timing.Column, strategy.Column);
        Assert.Equal(timing.Column, radio.Column);
        Assert.True(timing.Row < strategy.Row && strategy.Row < radio.Row, $"{timing} {strategy} {radio}");
        // Both of your cars keep their tyres, fuel and pace on one line, even under a narrow map.
        Assert.Equal(2, lines.Skip(cars.Row + 1).Take(2).Count(line => line.Contains("kg") && line.Contains("L ")));
    }

    [Theory]
    [InlineData(126, 44)]
    [InlineData(150, 50)]
    [InlineData(220, 60)]
    public void ALargeRaceViewHasEveryPanelOfTheDesignBoard(int width, int height)
    {
        RaceView view = LiveView();
        string[] lines = Render(view, width, height, PitWallScreenFocus.Map);

        AssertFits(lines, width, height);
        (int Row, int Column) map = PanelAt(lines, "MAP ·");
        (int Row, int Column) timing = PanelAt(lines, "TIMING");
        (int Row, int Column) strategy = PanelAt(lines, "STRATEGY");
        (int Row, int Column) weather = PanelAt(lines, "WEATHER");
        (int Row, int Column) cars = PanelAt(lines, "YOUR CARS");
        (int Row, int Column) radio = PanelAt(lines, "RADIO");
        (int Row, int Column) battle = PanelAt(lines, "BATTLE");
        Assert.Equal((0, 0, 0), (map.Column, cars.Column, radio.Column));
        Assert.True(map.Row < cars.Row && cars.Row < radio.Row);
        Assert.Equal(cars.Row, battle.Row);
        Assert.Equal(cars.Row, weather.Row);
        Assert.Equal((timing.Column, timing.Column), (strategy.Column, weather.Column));
        Assert.True(0 < battle.Column && battle.Column < timing.Column);
        // The whole field, each car with its team.
        string all = string.Join('\n', lines);
        Assert.Contains("TEAM", all);
        Assert.All(view.TimingRows!, row => Assert.Matches(new Regex($@"│\s+\S?{row.Position} \S"), all));
    }

    [Theory]
    [MemberData(nameof(Screens))]
    public void AQuestionLightsUpTheBarAndMovesNothing(int width, int height, PitWallScreenFocus focus)
    {
        RaceView view = LiveView();
        string[] quiet = Render(view, width, height, focus);
        string[] asked = Render(
            view with { Decision = new DecisionView("RACE", "QUIT? Both cars retire (DNF).", new[] { "Leave the race", "Stay" }) },
            width, height, focus);

        AssertFits(asked, width, height);
        int bar = height - 3;
        Assert.Contains("QUIT? Both cars retire (DNF).", asked[bar]);
        Assert.Contains("Y Leave the race  N Stay", asked[bar]);
        Assert.Equal(quiet.Where((_, row) => row != bar), asked.Where((_, row) => row != bar));
    }

    [Fact]
    public void AnEngineersQuestionIsInTheBarWithTheCarThatAsked()
    {
        RaceView view = LiveView();
        RaceView asking = view with
        {
            SelectedCar = 1,
            Radio = new RadioPanelView(1, new[]
            {
                new RadioMessageView(
                    8, null, RadioMessageType.Engineer, "Chief Engineer", view.OwnCars![1].DriverName,
                    "Box for softs? This is the best lap to stop: about 7s quicker to the flag.",
                    IsUnread: true, NeedsReply: true, QuickOptions: new[] { "Box this lap (Soft)", "Stay out" })
            })
        };

        // A narrow bar keeps the question and the keys; the radio has the reason.
        string[] small = Render(asking, 80, 24, PitWallScreenFocus.Map);
        Assert.Matches(new Regex(@"^╭ CAR 2  Box for softs\? +Y Box this lap \(Soft\)  N Stay out  ╮$"), small[21]);
        Assert.Contains("quicker to the flag.", string.Join('\n', small));
        Assert.Contains("about 7s quicker to the flag.", Render(asking, 126, 44, PitWallScreenFocus.Map)[41]);
        Assert.Contains("CAR 2  Box for softs?", Render(asking, 80, 24, PitWallScreenFocus.PitWall)[21]);
        // The question before quitting comes first, as Y answers it first.
        var quit = new DecisionView("RACE", "QUIT?", new[] { "Leave", "Stay" });
        Assert.Same(quit, PitWallScreenRenderer.OpenDecision(asking with { Decision = quit }));
    }

    [Theory]
    [InlineData(80, 24)]
    [InlineData(126, 44)]
    [InlineData(173, 51)]
    public void TheRaceViewKeepsThePlanAndTheNextDecisionAndLeavesTheDetailToThePitWall(int width, int height)
    {
        string race = string.Join('\n', Render(LiveView(), width, height, PitWallScreenFocus.Map));
        Assert.Contains("NEXT ", race);
        Assert.Contains(width < 126 ? "PLAN " : "★ pick", race);
        foreach (string detail in new[] { "AIR ", "HUM ", "WIND ", "UNDERCUT", "DEG ", "s/lap,", "PIT LOSS" })
        {
            Assert.DoesNotContain(detail, race);
        }

        string wall = string.Join('\n', Render(LiveView(), 173, 51, PitWallScreenFocus.PitWall));
        Assert.All(new[] { "AIR ", "HUM ", "UNDERCUT", "DEG " }, detail => Assert.Contains(detail, wall));
    }

    [Theory]
    [InlineData(20, 20, 4, 7, 9)]
    [InlineData(28, 20, 5, 9, 14)]
    [InlineData(38, 20, 5, 10, 23)]
    // A small field: the radio takes the rows timing does not need.
    [InlineData(38, 10, 5, 20, 13)]
    // Under the tutorial card the radio gives way, then strategy.
    [InlineData(14, 20, 4, 4, 6)]
    [InlineData(10, 20, 0, 4, 6)]
    public void TheMapSharesItsSideColumn(int height, int cars, int strategy, int radio, int timing)
    {
        Assert.Equal((timing, strategy, radio), PitWallScreenRenderer.MapSideHeights(height, cars));
    }

    [Theory]
    [InlineData(80, 24)]
    [InlineData(120, 30)]
    [InlineData(173, 51)]
    public void ThePitWallHasTimingTelemetryAndRadioBesideCarsStrategyBattleAndWeather(int width, int height)
    {
        string[] lines = Render(LiveView(), width, height, PitWallScreenFocus.PitWall);

        int[] left = new[] { "TIMING", "TELEMETRY", "RADIO" }.Select(title => PanelAt(lines, title).Row).ToArray();
        int[] right = new[] { "CARS", "STRATEGY", "BATTLE", "WEATHER" }.Select(title => PanelAt(lines, title).Row).ToArray();
        Assert.Equal(left.Order(), left);
        Assert.Equal(right.Order(), right);
        Assert.Equal(0, PanelAt(lines, "RADIO").Column);
        Assert.Equal(PanelAt(lines, "CARS").Column, PanelAt(lines, "WEATHER").Column);
        Assert.Contains("▸F2 WALL", lines[0]);
    }

    [Fact]
    public void ThePitWallShowsTheRaceDataOfTheDesign()
    {
        string output = string.Join('\n', Render(LiveView(), 173, 51, PitWallScreenFocus.PitWall));

        foreach (string text in new[]
        {
            "LAP 9/26 S2", "INT TYR", "TREND", "SPD ", "DELTA ", "T/B ", "this lap", "modelled",
            "FUEL ", "ERS ", "ORDERS", "PIT LOSS ", "REJOIN ", "DEG ", "★ pick", "UNDERCUT ", "ENGINEER ",
            "gap ", "tyres ", "SURFACE ", "RAIN % ", "RACE CONTROL "
        })
        {
            Assert.Contains(text, output);
        }

        // Each reading has one home: no panel repeats another's.
        Assert.Single(Regex.Matches(output, "PIT LOSS"));
        Assert.Single(Regex.Matches(output, "FUEL "));
        Assert.Single(Regex.Matches(output, @"│ ERS  "));
    }

    [Fact]
    public void BeforeTheStartThePitWallShowsTheGridInsteadOfBlanks()
    {
        RaceView view = LiveView(steps: 0);
        string[] lines = Render(view, 173, 51, PitWallScreenFocus.PitWall);
        string output = string.Join('\n', lines);

        foreach (string text in new[]
        {
            "LAP 0/26 GRID", "STARTING GRID", "ON THE GRID", "GEAR N", "live from lap 1",
            "DELTA starts once a lap is complete", "THE START", "Gaps show from lap 1", "Cars on the grid."
        })
        {
            Assert.Contains(text, output);
        }

        Assert.DoesNotContain("INT TYR", output);
        Assert.DoesNotContain("REJOIN", output);
        Assert.DoesNotContain("QUALI", output);
        // The grid and the cars agree on where your cars start.
        Assert.Equal(Enumerable.Range(1, 20), view.TimingRows!.Select(row => row.Position));
        foreach (OwnCarView car in view.OwnCars!)
        {
            Assert.Equal(car.GridPosition, view.TimingRows!.Single(row => row.DriverName == car.DriverName).Position);
            Assert.Contains($"GRID {car.GridPosition}", output);
        }
    }

    [Fact]
    public void AQualifiedGridShowsTimesAndGapsToPole()
    {
        RaceEntry[] entries = HarnessRaceEntryBuilder.CreateBalancedGrid(78)
            .Select((entry, index) => entry with { DriverName = $"Driver Number{index}" })
            .ToArray();
        var race = new RaceSimulation(entries, 20, 78, settings: RaceSettings.Full(entries[0].TeamName));
        // Backwards, so the grid is not the order of pace the cars are listed in.
        race.SetGrid(entries.Reverse()
            .Select((entry, index) => new GridSlot(index + 1, entry.TeamName, entry.DriverName, 88 + index * 0.125, SessionPart.Q3))
            .ToArray());
        race.Start();
        Guid team = Guid.NewGuid();
        var session = new RaceSimulationSession(race, team, entries[0].TeamName, new[] { entries[0].DriverName! });

        string output = string.Join('\n', Render(session.GetView(team, 1), 173, 51, PitWallScreenFocus.PitWall));

        Assert.Matches(new Regex(@" 1 Driver Number19 +1:28\.000 +POLE"), output);
        Assert.Matches(new Regex(@" 5 Driver Number15 +1:28\.500 +\+0\.500"), output);
        Assert.Matches(new Regex(@"20 Driver Number0 "), output);
    }

    [Fact]
    public void ShortPanelsKeepTheirMostImportantLines()
    {
        RaceView view = LiveView();
        string small = string.Join('\n', Render(view, 80, 24, PitWallScreenFocus.PitWall));

        Assert.Contains("★ pick", small);
        Assert.Contains("ENGINEER ", small);
        Assert.Contains("TYRES ", small);
        Assert.Contains("SURFACE ", small);
        Assert.DoesNotContain("CONFIDENCE", small);
    }

    [Theory]
    // Minimums first, in order; then comfortable, then wanted; the rest to the second claim.
    [InlineData(5, 5, 0, 0)]
    [InlineData(10, 4, 3, 3)]
    [InlineData(14, 6, 5, 3)]
    [InlineData(30, 10, 12, 8)]
    public void PanelRowsAreSharedByPriority(int rows, int first, int second, int third)
    {
        int[] given = PitWallScreenRenderer.ShareRows(
            rows,
            new PitWallScreenRenderer.PanelClaim(4, 6, 10),
            new PitWallScreenRenderer.PanelClaim(3, 5, 6),
            new PitWallScreenRenderer.PanelClaim(3, 4, 8));

        Assert.Equal(rows, given.Sum());
        Assert.Equal(new[] { first, second, third }, given);
    }

    /// <summary>Where a panel's top border carrying <paramref name="title"/> starts.</summary>
    private static (int Row, int Column) PanelAt(string[] lines, string title)
    {
        for (int row = 0; row < lines.Length; row++)
        {
            int column = lines[row].IndexOf($"╭─{title}", StringComparison.Ordinal);
            if (column >= 0)
            {
                return (row, column);
            }
        }

        throw new Xunit.Sdk.XunitException($"No {title} panel in:\n{string.Join('\n', lines)}");
    }

    private static string[] Render(RaceView view, int width, int height, PitWallScreenFocus focus)
    {
        var console = new TestConsole().Width(width).Height(height);
        console.Write(new PitWallScreenRenderer(new Theme()).Build(view, width, height, 1, focus));
        return console.Output.TrimEnd('\n').Replace("\r", string.Empty).Split('\n');
    }

    private static RaceView LiveView(int steps = 25)
    {
        GameSession session = GameSession.Create(
            2026,
            new NamePools(
                Enumerable.Range(1, 12).Select(index => $"Team {index}").ToArray(),
                Enumerable.Range(1, 20).Select(index => $"Driver Number{index}").ToArray(),
                Enumerable.Range(1, 4).Select(index => $"Staff {index}").ToArray()));
        session.Execute(new CreateTeamCommand("Northstar Racing"));
        session.Execute(new AdvancePhaseCommand(GamePhase.Management));
        session.Execute(new StartSeasonCommand(12, 20));
        Team team = session.State.PlayerTeam!;
        var race = new RaceSimulationSession(
            session.CreateCurrentSeasonRaceSimulation(),
            team.Id,
            team.Name,
            team.Drivers.Take(2).Select(driver => driver.Name).ToArray(),
            null,
            "SIL");
        for (int step = 0; step < steps; step++)
        {
            race.Step();
        }

        return race.GetView(team.Id, 1) with { CommandInput = "pit now soft" };
    }
}
