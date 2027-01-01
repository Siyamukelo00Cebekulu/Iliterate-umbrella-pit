namespace PaddockMaster.Cli.RaceDisplay.Session;

/// <summary>
/// Drives an <see cref="IRaceSession"/> in real time. Each session step is one
/// sector; at 1x a sector takes <see cref="SectorDurationAtNormalSpeed"/>, so a
/// three-sector lap takes 30 seconds. Race time accrues in small frame slices so
/// that pausing freezes the clock mid-sector and speed changes apply at once.
/// </summary>
public sealed class RacePacer
{
    public static readonly TimeSpan SectorDurationAtNormalSpeed = TimeSpan.FromSeconds(10);

    public static readonly TimeSpan FrameSlice = TimeSpan.FromMilliseconds(50);

    /// <summary>The most one slice may count for, so a computer that was asleep doesn't skip laps.</summary>
    public static readonly TimeSpan LongestSlice = TimeSpan.FromMilliseconds(500);

    private readonly Func<TimeSpan, CancellationToken, Task> _delayAsync;
    private readonly Func<TimeSpan>? _clock;
    private long _sectorProgressTicks;

    /// <summary>How far through the sector being driven the clock is, 0 to 1 (for animation only).</summary>
    public double SectorProgress =>
        Math.Clamp(Interlocked.Read(ref _sectorProgressTicks) / (double)SectorDurationAtNormalSpeed.Ticks, 0, 1);

    /// <param name="clock">
    /// Measures how long each slice really took. A browser draws and races on
    /// one thread, so there a slice lasts until the frame is drawn and would
    /// slow the race down; elsewhere a slice counts as <see cref="FrameSlice"/>.
    /// </param>
    public RacePacer(
        Func<TimeSpan, CancellationToken, Task>? delayAsync = null,
        Func<TimeSpan>? clock = null)
    {
        _delayAsync = delayAsync ?? Task.Delay;
        _clock = clock ?? (delayAsync is null && OperatingSystem.IsBrowser()
            ? () => TimeSpan.FromMilliseconds(Environment.TickCount64)
            : null);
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
            SectorDurationAtNormalSpeed.Ticks / speedMultiplier);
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
        CancellationToken cancellationToken = default,
        Func<bool>? isPaused = null)
    {
        await RunAsync(
            () => session.IsFinished,
            session.Step,
            speedMultiplier,
            tickCompleted,
            cancellationToken,
            isPaused).ConfigureAwait(false);
    }

    /// <summary>Paces anything that advances one sector per step (a race, practice, qualifying).</summary>
    public async Task RunAsync(
        Func<bool> isFinished,
        Action step,
        Func<int> speedMultiplier,
        Action tickCompleted,
        CancellationToken cancellationToken = default,
        Func<bool>? isPaused = null)
    {
        TimeSpan raceTimeIntoSector = TimeSpan.Zero;
        TimeSpan last = _clock?.Invoke() ?? TimeSpan.Zero;
        while (!isFinished())
        {
            await _delayAsync(FrameSlice, cancellationToken)
                .ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            TimeSpan slice = FrameSlice;
            if (_clock is not null)
            {
                TimeSpan now = _clock();
                slice = now - last < LongestSlice ? now - last : LongestSlice;
                last = now;
            }

            if (isFinished())
            {
                break;
            }

            if (isPaused?.Invoke() == true)
            {
                continue;
            }

            int speed = speedMultiplier();
            _ = GetTickInterval(speed);
            raceTimeIntoSector += slice * speed;
            if (raceTimeIntoSector < SectorDurationAtNormalSpeed)
            {
                Interlocked.Exchange(ref _sectorProgressTicks, raceTimeIntoSector.Ticks);
                continue;
            }

            raceTimeIntoSector -= SectorDurationAtNormalSpeed;
            Interlocked.Exchange(ref _sectorProgressTicks, raceTimeIntoSector.Ticks);
            step();
            tickCompleted();
        }
    }
}
