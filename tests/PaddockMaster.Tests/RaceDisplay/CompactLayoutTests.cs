using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Cli.RaceDisplay.Commands;
using PaddockMaster.Cli.RaceDisplay.Layouts;
using PaddockMaster.Cli.RaceDisplay.Session;
using PaddockMaster.Core;
using Spectre.Console;
using Spectre.Console.Testing;

namespace PaddockMaster.Tests.RaceDisplay;

public sealed class CompactLayoutTests
{
    [Theory]
    [InlineData(80, 24)]
    [InlineData(100, 30)]
    [InlineData(120, 30)]
    public void CompactPitWallFitsTheTerminalAndShowsItsPanels(int width, int height)
    {
        (RaceSimulationSession session, Guid teamId) = CreateTwoCarSession();
        RaceView view = session.GetView(teamId, 2) with
        {
            SelectedCar = 2,
            CommandInput = "pace pu"
        };
        var console = new TestConsole().Width(width).Height(height);

        console.Write(new PitWallScreenRenderer(new Theme(noColor: true)).Build(view, width, height, 4));

        string[] lines = console.Output.TrimEnd('\n').Split('\n');
        Assert.InRange(lines.Length, 1, height);
        Assert.All(lines, line => Assert.True(
            line.TrimEnd('\r').Length <= width,
            $"Line is wider than {width}: {line}"));
        string output = console.Output;
        Assert.Contains("LAP 11/40 S2", output);
        Assert.Contains("TIMING", output);
        foreach (string panel in new[] { "CARS", "BATTLE", "WEATHER", "TELEMETRY · CAR 2", "PLANS FOR CAR 2" })
        {
            Assert.Contains(panel, output);
        }

        Assert.Contains("STRATEGY", output);
        Assert.Contains("RADIO", output);
        Assert.Contains("CAR 2 > pace pu", output);
        Assert.DoesNotContain("Terminal too small", output);
    }

    [Fact]
    public void CompactFocusScreensFitAt80x24()
    {
        (RaceSimulationSession session, Guid teamId) = CreateTwoCarSession();
        RaceView view = session.GetView(teamId, 1);
        foreach (PitWallScreenFocus focus in Enum.GetValues<PitWallScreenFocus>())
        {
            var console = new TestConsole().Width(80).Height(24);

            console.Write(new PitWallScreenRenderer(new Theme(noColor: true))
                .Build(view, 80, 24, 1, focus));

            string[] lines = console.Output.TrimEnd('\n').Split('\n');
            Assert.InRange(lines.Length, 1, 24);
            Assert.All(lines, line => Assert.True(line.TrimEnd('\r').Length <= 80, line));
        }
    }

    [Fact]
    public void TimingWindowAlwaysKeepsTheLeaderAndThePlayerCars()
    {
        RaceTimingRow[] rows = Enumerable.Range(1, 20)
            .Select(position => Row(position, isPlayer: position is 9 or 19))
            .ToArray();

        IReadOnlyList<RaceTimingRow> visible =
            PitWallScreenRenderer.SelectVisibleTimingRows(rows, 7);

        Assert.Equal(
            new[] { 1, 8, 9, 10, 18, 19, 20 },
            visible.Select(row => row.Position));
    }

    [Fact]
    public void TimingWindowShowsEverythingWhenTheFieldFits()
    {
        RaceTimingRow[] rows = Enumerable.Range(1, 5)
            .Select(position => Row(position, isPlayer: position == 3))
            .Reverse()
            .ToArray();

        Assert.Equal(
            new[] { 1, 2, 3, 4, 5 },
            PitWallScreenRenderer.SelectVisibleTimingRows(rows, 17).Select(row => row.Position));
    }

    [Fact]
    public void StrategyNumbersUseADecimalPointWhateverTheMachineCulture()
    {
        System.Globalization.CultureInfo original = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("de-DE");
            (RaceSimulationSession session, Guid teamId) = CreateTwoCarSession();

            RaceView view = session.GetView(teamId, 1);

            Assert.Matches(@"^[+-]?\d+\.\ds$", view.Strategy!.TimeLostIfPittingNow!.Value);
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = original;
        }
    }

    private static (RaceSimulationSession Session, Guid TeamId) CreateTwoCarSession()
    {
        RaceEntry[] entries = HarnessRaceEntryBuilder.CreateBalancedGrid(78).ToArray();
        entries[9] = entries[9] with { TeamName = "Team 1", DriverName = "Second Driver With Long Name" };
        var race = new RaceSimulation(entries, 40, 78);
        race.RunQualifying();
        race.Start();
        Guid teamId = Guid.NewGuid();
        var session = new RaceSimulationSession(
            race,
            teamId,
            "Team 1",
            new[] { entries[0].DriverName!, "Second Driver With Long Name" });
        for (int tick = 0; tick < 31; tick++)
        {
            session.Step();
        }

        session.Submit(new PitCallCommand(2, 2, PitWallTyre.Hard));
        return (session, teamId);
    }

    private static RaceTimingRow Row(int position, bool isPlayer)
    {
        return new RaceTimingRow(
            Position: position,
            CarNumber: null,
            DriverCode: null,
            DriverName: $"Driver {position}",
            TeamName: "Team",
            GapToLeader: null,
            IntervalToAhead: null,
            LastLap: null,
            BestLap: null,
            Tyre: "M",
            TyreAge: 1,
            PitStops: 0,
            PitStatus: "OnTrack",
            PositionDelta: 0,
            BatteryPercent: null,
            PaceMode: null,
            IsPlayerCar: isPlayer);
    }
}
