namespace PaddockMaster.Cli.RaceDisplay.Session;

public sealed class RacePacer
{
    private readonly Func<TimeSpan, CancellationToken, Task> _delayAsync;

    public RacePacer(
        Func<TimeSpan, CancellationToken, Task>? delayAsync = null)
    {
        _delayAsync = delayAsync ?? Task.Delay;
    }

    public static TimeSpan GetTickInterval(int speedMultiplier)
    {
        if (speedMultiplier is not (1 or 2 or 4 or 8))
        {
            throw new ArgumentOutOfRangeException(
                nameof(speedMultiplier),
                "Race speed must be 1x, 2x, 4x, or 8x.");
        }

        return TimeSpan.FromTicks(
            TimeSpan.FromSeconds(10).Ticks / 3 / speedMultiplier);
    }

    public async Task RunAsync(
        IRaceSession session,
        int speedMultiplier,
        Action tickCompleted,
        CancellationToken cancellationToken = default)
    {
        _ = GetTickInterval(speedMultiplier);
        await RunAsync(
            session,
            () => speedMultiplier,
            tickCompleted,
            cancellationToken).ConfigureAwait(false);
    }

    public async Task RunAsync(
        IRaceSession session,
        Func<int> speedMultiplier,
        Action tickCompleted,
        CancellationToken cancellationToken = default)
    {
        while (!session.IsFinished)
        {
            TimeSpan tickInterval = GetTickInterval(speedMultiplier());
            await _delayAsync(tickInterval, cancellationToken)
                .ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            if (session.IsFinished)
            {
                break;
            }

            session.Step();
            tickCompleted();
        }
    }
}
