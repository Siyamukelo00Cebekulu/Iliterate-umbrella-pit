using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Cli.RaceDisplay.Commands;
using PaddockMaster.Cli.RaceDisplay.Session;
using PaddockMaster.Core;

namespace PaddockMaster.Tests.RaceDisplay;

public sealed class RacePacerTests
{
    [Theory]
    [InlineData(1, 1000)]
    [InlineData(2, 500)]
    [InlineData(4, 250)]
    [InlineData(8, 125)]
    public void GetTickIntervalKeepsTheRaceResponsive(int speedMultiplier, int milliseconds)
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
        var intervals = new List<TimeSpan>();
        int framesUpdated = 0;
        var pacer = new RacePacer((interval, _) =>
        {
            intervals.Add(interval);
            return Task.CompletedTask;
        });

        await pacer.RunAsync(session, speedMultiplier, () => framesUpdated++);

        Assert.Equal(3, session.StepCount);
        Assert.Equal(3, framesUpdated);
        Assert.All(
            intervals,
            interval => Assert.Equal(
                RacePacer.GetTickInterval(speedMultiplier),
                interval));
    }

    [Fact]
    public void GetTickIntervalRejectsUnsupportedSpeed()
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => RacePacer.GetTickInterval(3));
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
