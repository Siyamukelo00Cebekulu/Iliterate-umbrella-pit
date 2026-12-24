using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Cli.RaceDisplay.Commands;
using PaddockMaster.Cli.RaceDisplay.Layouts;
using PaddockMaster.Cli.RaceDisplay.Session;
using PaddockMaster.Core;
using Spectre.Console.Testing;

namespace PaddockMaster.Tests.RaceDisplay;

public sealed class PitWallFocusAndClassificationTests
{
    [Theory]
    [InlineData(ConsoleKey.F2, PitWallScreenFocus.Timing, "SAM")]
    [InlineData(ConsoleKey.F3, PitWallScreenFocus.Data, "SPEED TRACE")]
    [InlineData(ConsoleKey.F3, PitWallScreenFocus.Data, "BATTLE")]
    [InlineData(ConsoleKey.F3, PitWallScreenFocus.Data, "FORECAST L33-L33")]
    [InlineData(ConsoleKey.F4, PitWallScreenFocus.PitWall, "COMMENTARY")]
    [InlineData(ConsoleKey.F1, PitWallScreenFocus.Map, "YOUR CARS")]
    public void FunctionKeysRenderTheirFocusedScreens(
        ConsoleKey key,
        PitWallScreenFocus expectedFocus,
        string expectedContent)
    {
        var console = new TestConsole()
            .Width(220)
            .Height(70);
        var session = new FakeRaceSession(CreateRaceView() with
        {
            Telemetry = new TelemetryView(
                new TelemetrySampleView(287, 7, 11.4, 100, 0, 102, 81, 99),
                new[] { new TelemetrySampleView(287, 7, 11.4, 100, 0, 102, 81, 99) },
                null),
            Strategy = new RaceStrategyView(
                null,
                null,
                null,
                null,
                null,
                null,
                null),
            Battles = Array.Empty<BattleTargetView>(),
            Weather = new WeatherView(
                21,
                34,
                12,
                "NW",
                48,
                TrackWetness.Dry,
                1,
                20,
                new[] { new WeatherForecastPoint(33, 20, EstimateConfidence.Medium) },
                EstimateConfidence.Medium,
                null)
        });
        var host = new PitWallScreenHost(
            console,
            session,
            Guid.NewGuid(),
            new Theme(noColor: true));

        Assert.True(host.HandleFocusHotkey(CreateFunctionKey(key)));
        host.RenderOnce();

        Assert.Equal(expectedFocus, host.Focus);
        Assert.Contains(expectedContent, console.Output);
    }

    [Fact]
    public void FocusHotkeysSwitchScreensAndTabCyclesThroughFocuses()
    {
        var console = new TestConsole()
            .Width(220)
            .Height(70);
        var session = new FakeRaceSession(CreateRaceView() with
        {
            Telemetry = new TelemetryView(
                new TelemetrySampleView(287, 7, 11.4, 100, 0, 102, 81, 99),
                new[]
                {
                    new TelemetrySampleView(200, 6, 10.1, 90, 10, 100, 80, 95),
                    new TelemetrySampleView(287, 7, 11.4, 100, 0, 102, 81, 99)
                },
                null)
        });
        var host = new PitWallScreenHost(
            console,
            session,
            Guid.NewGuid(),
            new Theme(noColor: true));

        Assert.Equal(PitWallScreenFocus.Map, host.Focus);
        Assert.True(host.HandleFocusHotkey(CreateFunctionKey(ConsoleKey.F3)));
        Assert.Equal(PitWallScreenFocus.Data, host.Focus);
        host.RenderOnce();
        Assert.Contains("SPEED TRACE", console.Output);
        Assert.Contains("BATTLE", console.Output);
        Assert.DoesNotContain("COMMENTARY", console.Output);

        // Tab steps map, timing, data, pit wall and back to the map.
        Assert.True(host.HandleFocusHotkey(CreateFunctionKey(ConsoleKey.F1)));
        Assert.Equal(PitWallScreenFocus.Map, host.Focus);
        var tab = new ConsoleKeyInfo('\t', ConsoleKey.Tab, false, false, false);
        PitWallScreenFocus[] order = Enumerable.Range(0, 4)
            .Select(_ =>
            {
                Assert.True(host.HandleFocusHotkey(tab));
                return host.Focus;
            })
            .ToArray();
        Assert.Equal(
            new[] { PitWallScreenFocus.Timing, PitWallScreenFocus.Data, PitWallScreenFocus.PitWall, PitWallScreenFocus.Map },
            order);
        Assert.False(host.HandleFocusHotkey(
            new ConsoleKeyInfo('x', ConsoleKey.X, false, false, false)));
    }

    [Fact]
    public void FinishedRaceShowsOrderedClassificationInsteadOfLivePanels()
    {
        var console = new TestConsole()
            .Width(220)
            .Height(70);
        RaceView view = CreateRaceView() with
        {
            Phase = RaceSessionPhase.Finished,
            Classification = new[]
            {
                new RaceClassificationRow(
                    2,
                    "Alex Driver",
                    "Apex Racing",
                    52,
                    5100.3,
                    "Finished"),
                new RaceClassificationRow(
                    1,
                    "Sam Racer",
                    "Northstar Racing",
                    52,
                    5088.1,
                    "Finished")
            }
        };
        var renderer = new PitWallScreenRenderer(new Theme(noColor: true));

        console.Write(renderer.Build(view, console.Profile.Width, console.Profile.Height));

        Assert.Contains("CHEQUERED FLAG - CLASSIFICATION", console.Output);
        Assert.Contains("5088.1s", console.Output);
        Assert.Contains("Northstar Racing", console.Output);
        Assert.DoesNotContain("BATTLE", console.Output);
        Assert.True(
            console.Output.IndexOf("Sam Racer", StringComparison.Ordinal) <
            console.Output.IndexOf("Alex Driver", StringComparison.Ordinal));
    }

    [Fact]
    public async Task RunAsyncShowsClassificationWhenSessionFinishes()
    {
        var console = new TestConsole()
            .Width(220)
            .Height(70);
        var session = new FakeRaceSession(CreateRaceView());
        var host = new PitWallScreenHost(
            console,
            session,
            Guid.NewGuid(),
            new Theme(noColor: true),
            new RacePacer((_, _) => Task.CompletedTask));

        await host.RunAsync(speedMultiplier: 8);

        Assert.True(session.IsFinished);
        Assert.Contains("CHEQUERED FLAG - CLASSIFICATION", console.Output);
        Assert.Contains("Sam Racer", console.Output);
    }

    [Fact]
    public async Task TheChequeredFlagStaysUpUntilTheNextKey()
    {
        var console = new TestConsole().Width(120).Height(40);
        var session = new FakeRaceSession(CreateRaceView());
        var keys = new HeldKeys();
        int framesAtFlag = 0;
        var host = new PitWallScreenHost(
            console,
            session,
            Guid.NewGuid(),
            new Theme(noColor: true),
            new RacePacer((_, _) => Task.CompletedTask),
            keys,
            frameDelay: (_, token) =>
            {
                // A key pressed during the race must not skip the flag.
                if (session.IsFinished && ++framesAtFlag == 5)
                {
                    keys.Press(' ');
                }

                return Task.Delay(1, token);
            })
        {
            WaitAtFlag = true
        };

        await host.RunAsync(speedMultiplier: 8).WaitAsync(TimeSpan.FromSeconds(10));

        Assert.True(framesAtFlag >= 5);
        Assert.Contains("CHEQUERED FLAG - CLASSIFICATION · PRESS ANY KEY", console.Output);
    }

    /// <summary>Keys the test presses one at a time; never runs out on its own.</summary>
    private sealed class HeldKeys : IRaceKeyInput
    {
        private System.Threading.Channels.ChannelWriter<ConsoleKeyInfo>? _writer;

        public Task ReadKeysAsync(System.Threading.Channels.ChannelWriter<ConsoleKeyInfo> writer, CancellationToken cancellationToken)
        {
            _writer = writer;
            // A key already waiting when the race ends is flushed, not taken as the answer.
            writer.TryWrite(new ConsoleKeyInfo('x', ConsoleKey.X, false, false, false));
            return Task.Delay(Timeout.Infinite, cancellationToken);
        }

        public void Press(char key) => _writer!.TryWrite(new ConsoleKeyInfo(key, ConsoleKey.NoName, false, false, false));
    }

    private static ConsoleKeyInfo CreateFunctionKey(ConsoleKey key)
    {
        return new ConsoleKeyInfo('\0', key, false, false, false);
    }

    private static RaceView CreateRaceView()
    {
        return new RaceView(
            1,
            52,
            TimeSpan.Zero,
            RaceSessionPhase.Racing,
            RaceFlagState.Green,
            true,
            TimingRows: new[]
            {
                new RaceTimingRow(
                    1,
                    7,
                    "SAM",
                    "Sam Racer",
                    "Northstar Racing",
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    true)
            });
    }

    private sealed class FakeRaceSession : IRaceSession
    {
        public FakeRaceSession(RaceView view)
        {
            View = view;
        }

        public RaceView View { get; private set; }

        public bool IsFinished { get; private set; }

        public RaceView GetView(Guid teamId)
        {
            _ = teamId;
            return View;
        }

        public IReadOnlyList<RaceEvent> DrainEvents()
        {
            return Array.Empty<RaceEvent>();
        }

        public RaceCommandSubmission Submit(PitWallCommand command)
        {
            _ = command;
            return new RaceCommandSubmission(RaceCommandSubmissionStatus.Accepted);
        }

        public void Step()
        {
            IsFinished = true;
            View = View with
            {
                Phase = RaceSessionPhase.Finished,
                Classification = new[]
                {
                    new RaceClassificationRow(
                        1,
                        "Sam Racer",
                        "Northstar Racing",
                        52,
                        5088.1,
                        "Finished")
                }
            };
        }
    }
}
