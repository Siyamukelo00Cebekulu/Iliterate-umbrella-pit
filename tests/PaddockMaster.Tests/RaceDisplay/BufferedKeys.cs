using PaddockMaster.Cli.RaceDisplay.Session;
using System.Threading.Channels;

namespace PaddockMaster.Tests.RaceDisplay;

/// <summary>Feeds a fixed list of keys to the race screen, then completes.</summary>
internal sealed class BufferedKeys : IRaceKeyInput
{
    private readonly ConsoleKeyInfo[] _keys;

    public BufferedKeys(IEnumerable<ConsoleKeyInfo> keys)
    {
        _keys = keys.ToArray();
    }

    public Task ReadKeysAsync(
        ChannelWriter<ConsoleKeyInfo> writer,
        CancellationToken cancellationToken)
    {
        foreach (ConsoleKeyInfo key in _keys)
        {
            writer.TryWrite(key);
        }

        writer.TryComplete();
        return Task.CompletedTask;
    }
}
