using System.Text;
using System.Threading.Channels;
using PaddockMaster.Cli.RaceDisplay.Pixels;

namespace PaddockMaster.Cli.RaceDisplay.Session;

public interface IRaceKeyInput
{
    Task ReadKeysAsync(
        ChannelWriter<ConsoleKeyInfo> writer,
        CancellationToken cancellationToken);
}

/// <param name="pixels">Takes the terminal's answers about its size, which arrive as keys.</param>
public sealed class ConsoleInputPump(PixelScreen? pixels = null) : IRaceKeyInput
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
                    ConsoleKeyInfo key = Console.ReadKey(intercept: true);
                    if (key.KeyChar == '\u001b' && pixels is { AwaitsSize: true } && Console.KeyAvailable)
                    {
                        pixels.ReadSize(await ReadAnswerAsync(cancellationToken).ConfigureAwait(false), Console.WindowWidth, Console.WindowHeight);
                        continue;
                    }

                    writer.TryWrite(key);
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

    /// <summary>The rest of "Esc [ 6 ; height ; width t".</summary>
    private static async Task<string> ReadAnswerAsync(CancellationToken cancellationToken)
    {
        var answer = new StringBuilder("\u001b");
        for (int waits = 0; waits < 5 && answer.Length < 32 && answer[^1] != 't';)
        {
            if (Console.KeyAvailable)
            {
                answer.Append(Console.ReadKey(intercept: true).KeyChar);
            }
            else
            {
                waits++;
                await Task.Delay(TimeSpan.FromMilliseconds(10), cancellationToken).ConfigureAwait(false);
            }
        }

        return answer.ToString();
    }
}
