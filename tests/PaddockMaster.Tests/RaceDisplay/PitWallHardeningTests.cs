using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Cli.RaceDisplay.Commands;
using PaddockMaster.Cli.RaceDisplay.Session;
using PaddockMaster.Core;
using Spectre.Console;
using Spectre.Console.Testing;
using System.Text.RegularExpressions;
using System.Threading.Channels;

namespace PaddockMaster.Tests.RaceDisplay;

public sealed class PitWallHardeningTests
{
    [Fact]
    public void DisplayOptionsParseFlagsAndCreateMatchingThemeAndConsole()
    {
        PitWallDisplayOptions options = PitWallDisplayOptions.Parse(
            new[] { "--seed", "2026", "--NO-COLOR", "--ascii" });

        Assert.True(options.NoColor);
        Assert.True(options.Ascii);
        Assert.True(options.CreateTheme().NoColor);
        Assert.True(options.CreateTheme().Ascii);
        Assert.Equal(
            ColorSystem.NoColors,
            options.CreateConsole().Profile.Capabilities.ColorSystem);
    }

    [Fact]
    public void AsciiNoColorRenderingUsesPlainAsciiSymbolsAndUnits()
    {
        var console = new TestConsole()
            .Width(220)
            .Height(70)
            .Colors(ColorSystem.NoColors)
            .SupportsAnsi(false);
        var view = new RaceView(
            4,
            20,
            TimeSpan.FromMinutes(8),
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
                    "1:30.000",
                    "1:29.000",
                    new SectorTiming("30.000", SectorTimingClass.OverallBest),
                    null,
                    null,
                    "M",
                    4,
                    0,
                    "OnTrack",
                    1,
                    85,
                    "Neutral",
                    true)
            },
            Strategy: new RaceStrategyView(
                new EstimatedValueView("5-7", "1 lap", EstimateConfidence.Medium),
                TyreCompound.Hard,
                1,
                null,
                null,
                null,
                null),
            Radio: new RadioPanelView(
                1,
                new[]
                {
                    new RadioMessageView(
                        4,
                        "08:00",
                        RadioMessageType.Engineer,
                        "Engineer",
                        "Driver",
                        "Keep pushing.",
                        true,
                        false,
                        null)
                }),
            Weather: new WeatherView(
                20,
                25,
                8,
                "NW",
                45,
                TrackWetness.Dry,
                1,
                10,
                new[] { new WeatherForecastPoint(5, 10, EstimateConfidence.Medium) },
                EstimateConfidence.Medium,
                null),
            Telemetry: new TelemetryView(
                new TelemetrySampleView(280, 7, 11, 90, 0, 100, 80, 90),
                new[]
                {
                    new TelemetrySampleView(220, 6, 10, 90, 0, 100, 80, 90),
                    new TelemetrySampleView(280, 7, 11, 90, 0, 100, 80, 90)
                },
                null));

        console.Write(new PitWallScreenRenderer(new Theme(noColor: true, ascii: true)).Build(
            view,
            console.Profile.Width,
            console.Profile.Height));

        Assert.Contains("DELTA", console.Output);
        Assert.Contains("AIR 20.0C", console.Output);
        Assert.Contains("RADIO | 1 UNREAD", console.Output);
        Assert.Contains("+/-1 lap", console.Output);
        Assert.DoesNotContain("Δ", console.Output);
        Assert.DoesNotContain("°", console.Output);
        Assert.DoesNotContain("·", console.Output);
        Assert.DoesNotContain("±", console.Output);
        Assert.DoesNotContain("►", console.Output);
        Assert.DoesNotContain("█", console.Output);
        Assert.Empty(Regex.Matches(console.Output, "\u001b\\[[0-9;]*m")
            .Select(match => match.Value));
    }

    [Fact]
    public async Task CancellingRunStopsBeforeAnotherRaceStep()
    {
        using var cancellation = new CancellationTokenSource();
        var session = new FakeRaceSession();
        var console = new TestConsole()
            .Width(150)
            .Height(50);
        var pacer = new RacePacer((_, token) =>
        {
            cancellation.Cancel();
            return Task.FromCanceled(token);
        });
        var host = new PitWallScreenHost(
            console,
            session,
            Guid.NewGuid(),
            new Theme(noColor: true),
            pacer);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => host.RunAsync(8, cancellation.Token));

        Assert.Equal(0, session.StepCount);
        Assert.True(session.ViewRequestCount >= 1);
    }

    [Fact]
    public async Task EnterSubmitsTypedCommandWhileRaceIsRunning()
    {
        var console = new TestConsole()
            .Width(150)
            .Height(50);
        var session = new FakeRaceSession();
        var input = new BufferedRaceKeyInput(
            "pace 2 push\r".Select(character => new ConsoleKeyInfo(
                character,
                character == '\r' ? ConsoleKey.Enter : (ConsoleKey)char.ToUpperInvariant(character),
                false,
                false,
                false)));
        var host = new PitWallScreenHost(
            console,
            session,
            Guid.NewGuid(),
            new Theme(noColor: true),
            new RacePacer((interval, token) => Task.Delay(
                TimeSpan.FromMilliseconds(20),
                token)),
            input);

        await host.RunAsync(speedMultiplier: 8);

        Assert.Equal(new SetPaceCommand(2, PitWallPaceMode.Push), session.LastCommand);
        Assert.True(session.IsFinished);
    }

    [Theory]
    [InlineData(ConsoleKey.Spacebar, ' ')]
    [InlineData(ConsoleKey.F6, '\0')]
    public async Task PauseKeyOnEmptyCommandLineStopsTheRaceClock(ConsoleKey key, char character)
    {
        var console = new TestConsole()
            .Width(150)
            .Height(50);
        var session = new FakeRaceSession();
        var input = new BufferedRaceKeyInput(new[]
        {
            new ConsoleKeyInfo(character, key, false, false, false)
        });
        using var cancellation = new CancellationTokenSource();
        int slices = 0;
        // 8x needs 25 slices per sector; allow well over two sectors' worth.
        var pacer = new RacePacer((_, token) =>
        {
            if (++slices > 60)
            {
                cancellation.Cancel();
            }

            return Task.Delay(TimeSpan.FromMilliseconds(1), token);
        });
        var host = new PitWallScreenHost(
            console,
            session,
            Guid.NewGuid(),
            new Theme(noColor: true),
            pacer,
            input);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => host.RunAsync(8, cancellation.Token));

        Assert.True(host.IsPaused);
        Assert.Equal(0, session.StepCount);
        Assert.Contains("PAUSED", console.Output);
    }

    private sealed class FakeRaceSession : IRaceSession
    {
        public int StepCount { get; private set; }

        public int ViewRequestCount { get; private set; }

        public PitWallCommand? LastCommand { get; private set; }

        public bool IsFinished { get; private set; }

        public RaceView GetView(Guid teamId)
        {
            _ = teamId;
            ViewRequestCount++;
            return new RaceView(
                1,
                20,
                TimeSpan.Zero,
                RaceSessionPhase.Racing,
                RaceFlagState.Green,
                true);
        }

        public IReadOnlyList<RaceEvent> DrainEvents()
        {
            return Array.Empty<RaceEvent>();
        }

        public RaceCommandSubmission Submit(PitWallCommand command)
        {
            LastCommand = command;
            return new RaceCommandSubmission(RaceCommandSubmissionStatus.Accepted);
        }

        public void Step()
        {
            StepCount++;
            IsFinished = true;
        }
    }

    private sealed class BufferedRaceKeyInput : IRaceKeyInput
    {
        private readonly ConsoleKeyInfo[] _keys;

        public BufferedRaceKeyInput(IEnumerable<ConsoleKeyInfo> keys)
        {
            _keys = keys.ToArray();
        }

        public Task ReadKeysAsync(
            ChannelWriter<ConsoleKeyInfo> writer,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            foreach (ConsoleKeyInfo key in _keys)
            {
                writer.TryWrite(key);
            }

            writer.TryComplete();
            return Task.CompletedTask;
        }
    }
}
