using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Cli.RaceDisplay.Commands;
using PaddockMaster.Cli.RaceDisplay.Session;
using PaddockMaster.Core;

namespace PaddockMaster.Tests.RaceDisplay;

public sealed class RacePacerTests
{
    [Theory]
    [InlineData(1, 10000)]
    [InlineData(2, 5000)]
    [InlineData(4, 2500)]
    [InlineData(8, 1250)]
    public void SectorTakesTenSecondsAtNormalSpeed(int speedMultiplier, int milliseconds)
    {
        Assert.Equal(
            TimeSpan.FromMilliseconds(milliseconds),
            RacePacer.GetTickInterval(speedMultiplier));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(4)]
    [InlineData(8)]
    public async Task RunAsyncAdvancesSessionAtTheSelectedSpeed(int speedMultiplier)
    {
        var session = new FakeRaceSession(3);
        var clock = new FakeClock();
        int framesUpdated = 0;
        var pacer = new RacePacer(clock.DelayAsync);

        await pacer.RunAsync(session, speedMultiplier, () => framesUpdated++);

        Assert.Equal(3, session.StepCount);
        Assert.Equal(3, framesUpdated);
        Assert.Equal(
            RacePacer.GetTickInterval(speedMultiplier) * 3,
            clock.Elapsed);
    }

    [Fact]
    public async Task WithAClockSlowFramesDontSlowTheRace()
    {
        var session = new FakeRaceSession(2);
        TimeSpan now = TimeSpan.FromHours(1);
        int slices = 0;
        var pacer = new RacePacer(
            (_, _) =>
            {
                slices++;
                now += TimeSpan.FromMilliseconds(125);
                return Task.CompletedTask;
            },
            () => now);

        await pacer.RunAsync(session, 8, () => { });

        Assert.Equal(RacePacer.GetTickInterval(8) * 2, TimeSpan.FromMilliseconds(125) * slices);
    }

    [Fact]
    public async Task WithAClockALongSleepDoesNotSkipLaps()
    {
        var session = new FakeRaceSession(1);
        TimeSpan now = TimeSpan.Zero;
        int slices = 0;
        var pacer = new RacePacer(
            (_, _) =>
            {
                slices++;
                now += TimeSpan.FromHours(1);
                return Task.CompletedTask;
            },
            () => now);

        await pacer.RunAsync(session, 1, () => { });

        Assert.Equal(RacePacer.GetTickInterval(1), RacePacer.LongestSlice * slices);
    }

    [Fact]
    public async Task PausingFreezesTheRaceClockMidSector()
    {
        var session = new FakeRaceSession(2);
        var clock = new FakeClock();
        bool paused = false;
        var stepTimes = new List<TimeSpan>();
        // Pause 4s into the first sector for 60s of wall time.
        clock.OnAdvance = elapsed =>
        {
            if (elapsed == TimeSpan.FromSeconds(4))
            {
                paused = true;
            }
            else if (elapsed == TimeSpan.FromSeconds(64))
            {
                paused = false;
            }
        };
        var pacer = new RacePacer(clock.DelayAsync);

        await pacer.RunAsync(
            session,
            () => 1,
            () => stepTimes.Add(clock.Elapsed),
            isPaused: () => paused);

        Assert.Equal(
            new[] { TimeSpan.FromSeconds(70), TimeSpan.FromSeconds(80) },
            stepTimes);
    }

    [Fact]
    public async Task SpeedChangesApplyWithinTheCurrentSector()
    {
        var session = new FakeRaceSession(1);
        var clock = new FakeClock();
        int speed = 1;
        clock.OnAdvance = elapsed =>
        {
            if (elapsed == TimeSpan.FromSeconds(2))
            {
                speed = 8;
            }
        };
        var pacer = new RacePacer(clock.DelayAsync);

        await pacer.RunAsync(session, () => speed, () => { });

        // 2s at 1x, then the remaining 8s of race time at 8x = 1s.
        Assert.Equal(TimeSpan.FromSeconds(3), clock.Elapsed);
    }

    [Fact]
    public void GetTickIntervalRejectsUnsupportedSpeed()
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => RacePacer.GetTickInterval(3));
    }

    private sealed class FakeClock
    {
        public TimeSpan Elapsed { get; private set; }

        public Action<TimeSpan>? OnAdvance { get; set; }

        public Task DelayAsync(TimeSpan interval, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Elapsed += interval;
            OnAdvance?.Invoke(Elapsed);
            return Task.CompletedTask;
        }
    }

    private sealed class FakeRaceSession : IRaceSession
    {
        private readonly int _stepsUntilFinished;

        public FakeRaceSession(int stepsUntilFinished)
        {
            _stepsUntilFinished = stepsUntilFinished;
        }

        public int StepCount { get; private set; }

        public bool IsFinished => StepCount >= _stepsUntilFinished;

        public RaceView GetView(Guid teamId)
        {
            _ = teamId;
            return new RaceView(
                StepCount,
                _stepsUntilFinished,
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
            _ = command;
            return new RaceCommandSubmission(RaceCommandSubmissionStatus.Queued);
        }

        public void Step()
        {
            StepCount++;
        }
    }
}
