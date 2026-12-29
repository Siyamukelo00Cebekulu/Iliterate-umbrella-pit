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
    public async Task KeysAndTheMenuActOnTheSelectedCar()
    {
        var session = new TwoCarSession();
        PitWallScreenHost host = CreateHost(
            session,
            MenuKeys.Keys("2+" + MenuKeys.Race("pit in 1 medium") + "1" + MenuKeys.Race("fuel rich") + MenuKeys.Race("orders swap") + MenuKeys.Race("attack")),
            out TestConsole console);

        await RunBrieflyAsync(host);

        Assert.Equal(1, host.SelectedCar);
        Assert.Equal(
            new PitWallCommand[]
            {
                new SetPaceCommand(2, PitWallPaceMode.Push),
                new PitCallCommand(2, 1, PitWallTyre.Medium),
                new SetFuelMixCommand(1, FuelMixMode.Rich),
                new SetTeamOrdersCommand(TeamOrder.Swap),
                new BattleCommand(1, Attack: true)
            },
            session.Submitted);
        Assert.Contains("CAR 1 >", console.Output);
    }

    [Fact]
    public async Task TypingAnOrderDoesNothingButSayWhereTheOrdersAre()
    {
        var session = new TwoCarSession();
        await RunBrieflyAsync(CreateHost(session, MenuKeys.Keys("box"), out TestConsole console));

        Assert.Empty(session.Submitted);
        Assert.Contains(OrderMenu.NoTyping, console.Output);

        // Enter then opens the menu; letters over it do nothing either. (Y and N would answer a question.)
        await RunBrieflyAsync(CreateHost(session, MenuKeys.Keys("box\rpace"), out console));

        Assert.Empty(session.Submitted);
        Assert.Contains("▸Pit", console.Output);
    }

    [Fact]
    public async Task TheOrderLineSaysHowToOpenTheMenuAndWhatItHolds()
    {
        PitWallScreenHost host = CreateHost(new TwoCarSession(), Array.Empty<ConsoleKeyInfo>(), out TestConsole console);

        await RunBrieflyAsync(host);

        Assert.Contains("CAR 1 > Press ENTER for the order menu: pit, pace, battery, fuel, battle, team orders and race speed", console.Output);
        foreach (int width in new[] { 68, 90, 110, 140 })
        {
            string line = Spectre.Console.Markup.Remove(OrderMenu.DrawClosed(new Theme(), null, OrderMenu.RaceOrders, width));
            Assert.StartsWith("Press ENTER for ", line);
            Assert.EndsWith("1/2 car  ? help  +/- pace  SPACE pause", line);
            Assert.True(line.Length <= width, line);
            string answered = Spectre.Console.Markup.Remove(OrderMenu.DrawClosed(new Theme(), "N. Mensah: battery on attack.", OrderMenu.RaceOrders, width));
            Assert.Equal("N. Mensah: battery on attack.   ENTER for orders", answered);
        }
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
                null, 100, 30, null, null, null, null,
                pace,
                null,
                CarNumber: number);
        }
    }
}
