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
        foreach ((int width, int height) in new[] { (80, 24), (120, 30), (120, 40), (160, 45) })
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
        string[] lines = Render(LiveView(), width, height, focus);

        Assert.Equal(height, lines.Length);
        Assert.All(lines, line => Assert.True(line.Length <= width, $"{line.Length} > {width}: {line}"));
        string all = string.Join('\n', lines);
        Assert.Equal(all.Count(c => c == '╭'), all.Count(c => c == '╰'));
        Assert.Equal(all.Count(c => c == '╮'), all.Count(c => c == '╯'));
    }

    [Theory]
    [InlineData(PitWallScreenFocus.Map)]
    [InlineData(PitWallScreenFocus.Timing)]
    [InlineData(PitWallScreenFocus.Data)]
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
    public void LargePitWallShowsTheWholeFieldOnOneLineEach(int width, int height)
    {
        RaceView view = LiveView();
        string output = string.Join('\n', Render(view, width, height, PitWallScreenFocus.PitWall));

        Assert.Contains("PADDOCK MASTER", output);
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
                Assert.DoesNotContain("ss ", output);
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
        Assert.Contains("1 Box this lap", output);
        Assert.Contains("2 Stay out", output);
    }

    [Theory]
    [InlineData(80, 24)]
    [InlineData(120, 30)]
    [InlineData(120, 40)]
    [InlineData(160, 45)]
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
    [InlineData(160, 45)]
    public void TheDataScreenBundlesStrategyBattleTelemetryAndWeather(int width, int height)
    {
        string output = string.Join('\n', Render(LiveView(), width, height, PitWallScreenFocus.Data));

        foreach (string panel in new[] { "STRATEGY", "BATTLE", "TELEMETRY", "WEATHER" })
        {
            Assert.Contains($"─{panel}", output);
        }

        Assert.Contains("F1 MAP  F2 TIMING  F3 DATA  F4 WALL", output);
        Assert.DoesNotContain("─RADIO", output);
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

    private static RaceView LiveView()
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
        for (int step = 0; step < 25; step++)
        {
            race.Step();
        }

        return race.GetView(team.Id, 1) with { CommandInput = "pit 1 now soft" };
    }
}
