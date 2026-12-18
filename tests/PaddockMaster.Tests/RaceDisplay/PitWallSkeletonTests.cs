using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Cli.RaceDisplay.Commands;
using PaddockMaster.Cli.RaceDisplay.Layouts;
using PaddockMaster.Cli.RaceDisplay.Session;
using PaddockMaster.Core;
using Spectre.Console.Testing;

namespace PaddockMaster.Tests.RaceDisplay;

public sealed class PitWallSkeletonTests
{
    [Theory]
    [InlineData(140, 42, PitWallLayoutMode.Wide)]
    [InlineData(110, 32, PitWallLayoutMode.Standard)]
    [InlineData(109, 42, PitWallLayoutMode.Compact)]
    [InlineData(140, 31, PitWallLayoutMode.Compact)]
    [InlineData(120, 30, PitWallLayoutMode.Compact)]
    [InlineData(80, 24, PitWallLayoutMode.Compact)]
    [InlineData(79, 24, PitWallLayoutMode.TooSmall)]
    [InlineData(80, 23, PitWallLayoutMode.TooSmall)]
    public void LayoutSelectorUsesTheSpecifiedTerminalBreakpoints(
        int width,
        int height,
        PitWallLayoutMode expected)
    {
        Assert.Equal(expected, PitWallLayoutSelector.Select(width, height));
    }

    [Fact]
    public void WideLayoutRendersHeaderAndEmptyPitWallPanelsFromTheSessionView()
    {
        var console = new TestConsole()
            .Width(150)
            .Height(50);
        Guid teamId = Guid.NewGuid();
        var session = new FakeRaceSession(CreateSampleView());
        var host = new PitWallScreenHost(console, session, teamId, new Theme(noColor: true));
        OpenPitWall(host);

        host.RenderOnce(speedMultiplier: 2);

        Assert.Equal(teamId, session.RequestedTeamId);
        Assert.Contains("LAP 12/24", console.Output);
        Assert.Contains("00:35:12", console.Output);
        Assert.Contains("SPEED 2x", console.Output);
        Assert.Contains("TIMING", console.Output);
        Assert.Contains("BATTLE", console.Output);
        Assert.Contains("WEATHER", console.Output);
    }

    [Fact]
    public void WideTimingPanelShowsRowsAndHighlightsPlayerCars()
    {
        var console = new TestConsole()
            .Width(220)
            .Height(50);
        var view = CreateSampleView() with
        {
            TimingRows = new[]
            {
                new RaceTimingRow(
                    1,
                    7,
                    "RAY",
                    "Raya Driver",
                    "Northstar Racing",
                    null,
                    null,
                    "1:31.482",
                    "1:30.998",
                    new SectorTiming("31.102", SectorTimingClass.OverallBest),
                    new SectorTiming("30.810", SectorTimingClass.PersonalBest),
                    new SectorTiming("29.500", SectorTimingClass.Slower),
                    "M",
                    14,
                    1,
                    "OnTrack",
                    2,
                    null,
                    "Neutral",
                    true,
                    "NST")
            }
        };
        var host = new PitWallScreenHost(
            console,
            new FakeRaceSession(view),
            Guid.NewGuid(),
            new Theme(noColor: true));
        OpenPitWall(host);

        host.RenderOnce();

        Assert.Contains("RAY", console.Output);
        Assert.Contains("NST", console.Output);
        Assert.Contains("1:31.482", console.Output);
        Assert.Contains("31.102", console.Output);
        Assert.Contains("►1", console.Output);
        Assert.Contains("--", console.Output);
    }

    [Fact]
    public async Task RunAsyncUpdatesLiveFrameAsFakeRaceSessionAdvances()
    {
        var console = new TestConsole()
            .Width(150)
            .Height(50);
        var session = new FakeRaceSession(CreateSampleView());
        var host = new PitWallScreenHost(
            console,
            session,
            Guid.NewGuid(),
            new Theme(noColor: true),
            new RacePacer((_, _) => Task.CompletedTask));

        await host.RunAsync(speedMultiplier: 8);

        Assert.Equal(1, session.StepCount);
        Assert.Equal(2, session.ViewRequestCount);
        Assert.Contains("SPEED 8x", console.Output);
    }

    [Fact]
    public void SubmittedPitCallAppearsOnTheStatusLine()
    {
        var console = new TestConsole()
            .Width(150)
            .Height(50);
        var host = new PitWallScreenHost(
            console,
            new FakeRaceSession(CreateSampleView() with { CurrentLap = 0 }),
            Guid.NewGuid(),
            new Theme(noColor: true));

        CommandProcessingResult submitted = host.SubmitCommand("pit 1 in 3 hard");
        host.RenderOnce();

        Assert.True(submitted.Succeeded);
        Assert.Contains("QUEUED", console.Output);
        Assert.Contains("BOX IN 3", console.Output);
        Assert.Contains("HARD", console.Output);
    }

    [Fact]
    public void StandardLayoutRendersWithCondensedPanels()
    {
        var console = new TestConsole()
            .Width(120)
            .Height(36);
        var host = new PitWallScreenHost(
            console,
            new FakeRaceSession(CreateSampleView()),
            Guid.NewGuid(),
            new Theme(noColor: true, ascii: true));
        OpenPitWall(host);

        host.RenderOnce();

        Assert.Contains("PADDOCK MASTER", console.Output);
        Assert.Contains("CAR", console.Output);
        Assert.Contains("WEATHER", console.Output);
        Assert.Contains("COMMENTARY", console.Output);
        Assert.DoesNotContain("BATTLE", console.Output);
    }

    [Fact]
    public void TooSmallTerminalShowsResizeMessageInsteadOfTheLayout()
    {
        var console = new TestConsole()
            .Width(79)
            .Height(24);
        var host = new PitWallScreenHost(
            console,
            new FakeRaceSession(CreateSampleView()),
            Guid.NewGuid(),
            new Theme(noColor: true));

        host.RenderOnce();

        Assert.Contains("Terminal too small", console.Output);
        Assert.Contains("80 columns by 24 rows", console.Output);
        Assert.DoesNotContain("LAP 12/24", console.Output);
    }

    private static RaceView CreateSampleView()
    {
        return new RaceView(
            12,
            24,
            new TimeSpan(0, 0, 35, 12),
            RaceSessionPhase.Racing,
            RaceFlagState.Green,
            true);
    }

    private sealed class FakeRaceSession : IRaceSession
    {
        private readonly RaceView _view;

        public FakeRaceSession(RaceView view)
        {
            _view = view;
        }

        public Guid? RequestedTeamId { get; private set; }

        public int StepCount { get; private set; }

        public int ViewRequestCount { get; private set; }

        public bool IsFinished { get; private set; }

        public RaceView GetView(Guid teamId)
        {
            RequestedTeamId = teamId;
            ViewRequestCount++;
            return _view;
        }

        public IReadOnlyList<RaceEvent> DrainEvents()
        {
            return Array.Empty<RaceEvent>();
        }

        public RaceCommandSubmission Submit(PitWallCommand command)
        {
            _ = command;
            return new RaceCommandSubmission(
                RaceCommandSubmissionStatus.Queued,
                AppliesAtTick: 1);
        }

        public void Step()
        {
            StepCount++;
            IsFinished = true;
        }
    }

    /// <summary>The race opens on the map; these tests are about the pit wall (F4).</summary>
    private static void OpenPitWall(PitWallScreenHost host) =>
        Assert.True(host.HandleFocusHotkey(new ConsoleKeyInfo('\0', ConsoleKey.F4, false, false, false)));
}
