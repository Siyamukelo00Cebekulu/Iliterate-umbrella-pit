using System.Threading.Channels;

namespace PaddockMaster.Cli.RaceDisplay.Session;

public interface IRaceKeyInput
{
    Task ReadKeysAsync(
        ChannelWriter<ConsoleKeyInfo> writer,
        CancellationToken cancellationToken);
}

public sealed class ConsoleInputPump : IRaceKeyInput
{
    public async Task ReadKeysAsync(
        ChannelWriter<ConsoleKeyInfo> writer,
        CancellationToken cancellationToken)
    {
        try
        {
            if (Console.IsInputRedirected)
            {
                return;
            }

            while (!cancellationToken.IsCancellationRequested)
            {
                if (Console.KeyAvailable)
                {
                    writer.TryWrite(Console.ReadKey(intercept: true));
                }
                else
                {
                    await Task.Delay(
                        TimeSpan.FromMilliseconds(20),
                        cancellationToken).ConfigureAwait(false);
                }
            }
        }
        finally
        {
            writer.TryComplete();
        }
    }
}
