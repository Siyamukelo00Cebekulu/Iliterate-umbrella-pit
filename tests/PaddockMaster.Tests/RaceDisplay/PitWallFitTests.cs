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
    [InlineData(PitWallScreenFocus.PitWall)]
    [InlineData(PitWallScreenFocus.Timing)]
    [InlineData(PitWallScreenFocus.Telemetry)]
    [InlineData(PitWallScreenFocus.Strategy)]
    [InlineData(PitWallScreenFocus.Weather)]
    [InlineData(PitWallScreenFocus.Map)]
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
