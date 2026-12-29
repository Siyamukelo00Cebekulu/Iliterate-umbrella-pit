using System.Threading.Channels;
using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Cli.RaceDisplay.Session;

namespace PaddockMaster.Tests.RaceDisplay;

/// <summary>
/// A fake clock that makes the pacer and the screen take strict turns:
/// one frame slice of race time, then one pass of the screen loop. Keys
/// scripted for a sector tick are queued just before the screen's turn, so
/// every run sees the same keys at the same race moment, however slow the
/// machine is.
/// </summary>
internal sealed class LockstepRaceClock : IRaceKeyInput
{
    private readonly SemaphoreSlim _pacerTurn = new(0);
    private readonly SemaphoreSlim _hostTurn = new(0);
    private readonly Func<bool> _finished;
    private readonly Action<ChannelWriter<ConsoleKeyInfo>> _press;
    private ChannelWriter<ConsoleKeyInfo>? _writer;
    private bool _pacerStarted;

    /// <summary>Presses the keys scripted for each sector tick.</summary>
    public LockstepRaceClock(
        Func<int> currentTick,
        Func<bool> finished,
        IDictionary<int, string> script)
        : this(finished, Scripted(currentTick, script))
    {
    }

    /// <summary>Calls <paramref name="press"/> once before every turn of the screen.</summary>
    public LockstepRaceClock(Func<bool> finished, Action<ChannelWriter<ConsoleKeyInfo>> press)
    {
        _finished = finished;
        _press = press;
    }

    public Task ReadKeysAsync(ChannelWriter<ConsoleKeyInfo> writer, CancellationToken cancellationToken)
    {
        _writer = writer;
        _press(writer);
        return Task.Delay(Timeout.Infinite, cancellationToken);
    }

    public async Task PacerDelay(TimeSpan slice, CancellationToken cancellationToken)
    {
        if (_pacerStarted)
        {
            _hostTurn.Release();
        }

        _pacerStarted = true;
        // Never back on xUnit's own threads, which longer tests can hold for many seconds.
        await _pacerTurn.WaitAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task HostDelay(TimeSpan frame, CancellationToken cancellationToken)
    {
        _pacerTurn.Release();
        while (!await _hostTurn.WaitAsync(TimeSpan.FromMilliseconds(20), cancellationToken).ConfigureAwait(false))
        {
            if (_finished())
            {
                break;
            }
        }

        _press(_writer!);
    }

    private static Action<ChannelWriter<ConsoleKeyInfo>> Scripted(Func<int> currentTick, IDictionary<int, string> script)
    {
        var waiting = new SortedDictionary<int, string>(script);
        return writer =>
        {
            int tick = currentTick();
            foreach (int due in waiting.Keys.Where(due => due <= tick).ToArray())
            {
                foreach (char character in waiting[due])
                {
                    writer.TryWrite(ToKey(character));
                }

                waiting.Remove(due);
            }
        };
    }

    private static ConsoleKeyInfo ToKey(char character)
    {
        ConsoleKey key = character switch
        {
            '\r' => ConsoleKey.Enter,
            '\u001b' => ConsoleKey.Escape,
            ' ' => ConsoleKey.Spacebar,
            '?' => ConsoleKey.Oem2,
            >= '0' and <= '9' => ConsoleKey.D0 + (character - '0'),
            _ => (ConsoleKey)char.ToUpperInvariant(character)
        };
        return new ConsoleKeyInfo(character, key, false, false, false);
    }
}
