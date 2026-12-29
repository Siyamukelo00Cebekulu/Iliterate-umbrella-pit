using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Cli.RaceDisplay.Commands;
using PaddockMaster.Cli.RaceDisplay.Layouts;
using PaddockMaster.Cli.RaceDisplay.Session;
using PaddockMaster.Core;
using Spectre.Console.Rendering;
using Spectre.Console.Testing;

namespace PaddockMaster.Tests.RaceDisplay;

public sealed class PitWallFocusAndClassificationTests
{
    [Theory]
    [InlineData(ConsoleKey.F2, PitWallScreenFocus.PitWall, "SAM RACER")]
    [InlineData(ConsoleKey.F2, PitWallScreenFocus.PitWall, "BATTLE")]
    [InlineData(ConsoleKey.F2, PitWallScreenFocus.PitWall, "RAIN FORECAST L33-L33")]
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
                null),
            Strategy = new RaceStrategyView(
                null,
                null,
                null,
                null,
                null,
                null,
                null),
            Battles = Array.Empty<BattleView>(),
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
        Assert.Contains(expectedContent, console.Output, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void TheRaceHasTwoScreensAndTabSwitchesBetweenThem()
    {
        var host = new PitWallScreenHost(
            new TestConsole().Width(220).Height(70),
            new FakeRaceSession(CreateRaceView()),
            Guid.NewGuid(),
            new Theme(noColor: true));
        var tab = new ConsoleKeyInfo('\t', ConsoleKey.Tab, false, false, false);

        Assert.Equal(PitWallScreenFocus.Map, host.Focus);
        Assert.True(host.HandleFocusHotkey(tab));
        Assert.Equal(PitWallScreenFocus.PitWall, host.Focus);
        Assert.True(host.HandleFocusHotkey(tab));
        Assert.Equal(PitWallScreenFocus.Map, host.Focus);

        // The old data and classic screens' keys do nothing.
        foreach (ConsoleKey key in new[] { ConsoleKey.F4, ConsoleKey.F5 })
        {
            Assert.False(host.HandleFocusHotkey(CreateFunctionKey(key)));
            Assert.Equal(PitWallScreenFocus.Map, host.Focus);
        }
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

        await host.RunAsync(speedMultiplier: 8).WaitAsync(TimeSpan.FromSeconds(60));

        Assert.True(framesAtFlag >= 5);
        Assert.Contains("CHEQUERED FLAG - CLASSIFICATION · PRESS ANY KEY", console.Output);
    }

    /// <summary>
    /// The race can end between two frames, or while one is being built. Either
    /// way a key pressed the moment the classification is drawn must count.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AKeyPressedTheMomentTheFlagAppearsIsTaken(bool endsWhileAFrameIsBuilt)
    {
        var console = new TestConsole().Width(120).Height(40);
        var session = new FakeRaceSession(CreateRaceView()) { FinishesAtView = endsWhileAFrameIsBuilt ? 2 : null };
        var keys = new HeldKeys();
        bool pressed = false;
        console.Pipeline.Attach(new BeforeEachDraw(() =>
        {
            if (session.IsFinished && !pressed)
            {
                pressed = true;
                keys.Press(' ');
            }
        }));
        var host = new PitWallScreenHost(
            console,
            session,
            Guid.NewGuid(),
            new Theme(noColor: true),
            new RacePacer((_, token) => endsWhileAFrameIsBuilt ? Task.Delay(1, token) : Task.CompletedTask),
            keys,
            frameDelay: (_, token) => Task.Delay(1, token))
        {
            WaitAtFlag = true
        };

        await host.RunAsync().WaitAsync(TimeSpan.FromSeconds(60));

        Assert.True(pressed);
        Assert.Contains("CHEQUERED FLAG - CLASSIFICATION", console.Output);
    }

    private sealed class BeforeEachDraw(Action action) : IRenderHook
    {
        public IEnumerable<IRenderable> Process(RenderOptions options, IEnumerable<IRenderable> renderables)
        {
            action();
            return renderables;
        }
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

        /// <summary>Ends the race while this view, counted from 1, is being read.</summary>
        public int? FinishesAtView { get; init; }

        private int _views;

        public RaceView GetView(Guid teamId)
        {
            _ = teamId;
            if (++_views == FinishesAtView)
            {
                Step();
            }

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
