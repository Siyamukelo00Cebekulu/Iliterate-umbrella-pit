using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Cli.RaceDisplay.Commands;
using PaddockMaster.Cli.RaceDisplay.Session;
using PaddockMaster.Core;
using Spectre.Console.Testing;
using System.Threading.Channels;

namespace PaddockMaster.Tests.RaceDisplay;

public sealed class PitWallInputTests
{
    [Fact]
    public async Task LineStartKeysSelectCarAndStepPaceButAreTypedInsideACommand()
    {
        var session = new TwoCarSession();
        PitWallScreenHost host = CreateHost(
            session,
            Keys("2+pit now\rpace 1 std\r"),
            out TestConsole console);

        await RunBrieflyAsync(host);

        Assert.Equal(2, host.SelectedCar);
        Assert.Equal(
            new PitWallCommand[]
            {
                new SetPaceCommand(2, PitWallPaceMode.Push),
                new PitCallCommand(2, 0, null),
                new SetPaceCommand(1, PitWallPaceMode.Standard)
            },
            session.Submitted);
        Assert.Contains("CAR 2 >", console.Output);
    }

    [Fact]
    public async Task UpArrowRecallsThePreviousCommand()
    {
        var session = new TwoCarSession();
        IEnumerable<ConsoleKeyInfo> keys = Keys("pace 1 push\r")
            .Append(new ConsoleKeyInfo('\0', ConsoleKey.UpArrow, false, false, false))
            .Concat(Keys("\r"));
        PitWallScreenHost host = CreateHost(session, keys, out _);

        await RunBrieflyAsync(host);

        Assert.Equal(
            new PitWallCommand[]
            {
                new SetPaceCommand(1, PitWallPaceMode.Push),
                new SetPaceCommand(1, PitWallPaceMode.Push)
            },
            session.Submitted);
    }

    [Fact]
    public async Task SpaceInsideACommandIsTypedNotAPause()
    {
        var session = new TwoCarSession();
        PitWallScreenHost host = CreateHost(session, Keys("pit 2 now\r"), out _);

        await RunBrieflyAsync(host);

        Assert.False(host.IsPaused);
        Assert.Equal(new PitWallCommand[] { new PitCallCommand(2, 0, null) }, session.Submitted);
    }

    private static PitWallScreenHost CreateHost(
        TwoCarSession session,
        IEnumerable<ConsoleKeyInfo> keys,
        out TestConsole console)
    {
        console = new TestConsole().Width(150).Height(50);
        return new PitWallScreenHost(
            console,
            session,
            Guid.Empty,
            new Theme(noColor: true),
            new RacePacer((_, token) => Task.Delay(TimeSpan.FromMilliseconds(1), token)),
            new BufferedKeys(keys));
    }

    private static async Task RunBrieflyAsync(PitWallScreenHost host)
    {
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(400));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => host.RunAsync(1, cancellation.Token));
    }

    private static IEnumerable<ConsoleKeyInfo> Keys(string text)
    {
        return text.Select(character => new ConsoleKeyInfo(
            character,
            character switch
            {
                '\r' => ConsoleKey.Enter,
                ' ' => ConsoleKey.Spacebar,
                '+' => ConsoleKey.OemPlus,
                >= '0' and <= '9' => ConsoleKey.D0 + (character - '0'),
                _ => (ConsoleKey)char.ToUpperInvariant(character)
            },
            false,
            false,
            false));
    }

    private sealed class TwoCarSession : IRaceSession
    {
        public List<PitWallCommand> Submitted { get; } = new();

        public bool IsFinished => false;

        public RaceView GetView(Guid teamId)
        {
            return new RaceView(
                1,
                20,
                TimeSpan.Zero,
                RaceSessionPhase.Racing,
                RaceFlagState.Green,
                true,
                OwnCars: new[] { Car(1, "Neutral"), Car(2, "Neutral") });
        }

        public IReadOnlyList<RaceEvent> DrainEvents() => Array.Empty<RaceEvent>();

        public RaceCommandSubmission Submit(PitWallCommand command)
        {
            Submitted.Add(command);
            return new RaceCommandSubmission(RaceCommandSubmissionStatus.Queued, AppliesOnLap: 2);
        }

        public void Step()
        {
        }

        private static OwnCarView Car(int number, string pace)
        {
            return new OwnCarView(
                $"Driver {number}",
                TyreCompound.Medium,
                1,
                null, null, 100, 30, 3, null, null, null,
                pace,
                null, null, null, null, null, null, null, null, null, null, null, null,
                CarNumber: number);
        }
    }

    private sealed class BufferedKeys : IRaceKeyInput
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
}
