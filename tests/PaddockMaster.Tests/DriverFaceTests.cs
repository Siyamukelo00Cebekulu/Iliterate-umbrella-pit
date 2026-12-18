using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Cli.Screens;
using PaddockMaster.Cli.Title;
using PaddockMaster.Core;
using Spectre.Console.Testing;

namespace PaddockMaster.Tests;

public sealed class DriverFaceTests
{
    [Fact]
    public void DriversWearARaceSuitAndKeepTheirFace()
    {
        int[,] staff = Faces.Pixels("Lena Silva");
        int[,] driver = Faces.Pixels("Lena Silva", outfit: Outfit.RaceSuit);

        // Same head (rows above the collar), different clothes.
        for (int row = 0; row < 11; row++)
        {
            for (int column = 0; column < Faces.Size; column++)
            {
                Assert.Equal(staff[row, column], driver[row, column]);
            }
        }

        Assert.NotEqual(
            string.Join(',', staff.Cast<int>().Skip(12 * Faces.Size)),
            string.Join(',', driver.Cast<int>().Skip(12 * Faces.Size)));
        Assert.Equal(driver, Faces.Pixels("Lena Silva", outfit: Outfit.RaceSuit));
    }

    [Fact]
    public void APlainThemeGetsTheTextFaceAtFullHeight()
    {
        (IReadOnlyList<string> lines, int width) = Faces.Block(new Theme(ascii: true), "Diego Holm", outfit: Outfit.RaceSuit);

        Assert.Equal(Faces.TextWidth, width);
        Assert.Equal(Faces.Rows, lines.Count);
        Assert.DoesNotContain(lines, line => line.Contains('▀'));
    }

    [Fact]
    public void TheDriverMarketFitsAndShowsAFaceForTheChosenDriver()
    {
        GameSession session = CreateSession();
        GameSnapshot snapshot = session.GetSnapshot();
        DriverMarketSnapshot chosen = snapshot.DriverMarket![1];

        string[] frame = Render(session, 1);

        Assert.Equal(23, frame.Length);
        Assert.All(frame, line => Assert.Equal(80, line.Length));
        string text = string.Join('\n', frame);
        Assert.Contains("DRIVER MARKET", text);
        Assert.Contains("SEATS 2/2", text);
        Assert.Contains("FREE AGENT", text);
        Assert.Contains("▀▀▀▀", text);
        Assert.Contains(chosen.Name.Split(' ')[0], text);
        Assert.Contains("Seats full", text);
        Assert.Contains("vs ", text);
    }

    [Fact]
    public void WithASeatFreeTheMarketInvitesYouToSign()
    {
        GameSession session = CreateSession();
        DriverContractSnapshot contract = session.GetSnapshot().Team!.DriverContracts![0];
        Assert.True(session.Execute(new ReleaseDriverCommand(contract.DriverId)).Succeeded);

        IReadOnlyList<DriverMarketSnapshot> drivers = DriverMarketRenderer.Drivers(session.GetSnapshot());
        int open = drivers.ToList().FindIndex(driver => driver.CanTalk);
        string text = string.Join('\n', Render(session, open));

        Assert.Contains("SEATS 1/2", text);
        Assert.Contains("ENTER: make an offer", text);
        Assert.Contains(CarPartsRenderer.Money(drivers[open].SuggestedSalaryPerRace), text);
        Assert.Null(DriverMarketRenderer.Advice(session.GetSnapshot()));
    }

    [Fact]
    public void ADriverYouReleasedIsMarkedNoTalksAndACounterShowsTheNewAsk()
    {
        GameSession session = CreateSession();
        DriverContractSnapshot contract = session.GetSnapshot().Team!.DriverContracts![0];
        Assert.True(session.Execute(new ReleaseDriverCommand(contract.DriverId)).Succeeded);
        List<DriverMarketSnapshot> drivers = DriverMarketRenderer.Drivers(session.GetSnapshot()).ToList();
        DriverMarketSnapshot other = drivers.First(driver => driver.CanTalk);
        CommandResult counter = session.Execute(new SignDriverCommand(
            other.Id, (int)Math.Ceiling(other.SuggestedSalaryPerRace * 0.75), 1));
        int asking = counter.Events.OfType<ContractOfferRefusedEvent>().Single().AskingSalary;

        string released = string.Join('\n', Render(session, drivers.FindIndex(driver => driver.Id == contract.DriverId)));
        string countered = string.Join('\n', Render(session, drivers.FindIndex(driver => driver.Id == other.Id)));

        Assert.Contains(TalksText.NoTalks, released);
        Assert.Contains("Let go: no talks for 5 races", released);
        Assert.Contains(CarPartsRenderer.Money(asking), countered);
        Assert.Contains("ENTER: make an offer (2 left)", countered);
    }

    private static GameSession CreateSession()
    {
        GameSession session = GameSession.Create(2026, new NamePools(
            Enumerable.Range(1, 12).Select(index => $"Team {index}").ToArray(),
            Enumerable.Range(1, 30).Select(index => $"Driver {index}").ToArray(),
            Enumerable.Range(1, 4).Select(index => $"Staff {index}").ToArray()));
        Assert.True(session.Execute(new CreateTeamCommand("Northstar")).Succeeded);
        Assert.True(session.Execute(new AdvancePhaseCommand(GamePhase.Management)).Succeeded);
        Assert.NotEmpty(session.GetSnapshot().DriverMarket!);
        return session;
    }

    private static string[] Render(GameSession session, int selected)
    {
        var console = new TestConsole().Width(80).Height(24);
        ManagementScreen screen = new(
            console,
            new KeyQueue(new[] { new ConsoleKeyInfo('\0', ConsoleKey.Escape, false, false, false) }),
            new Theme(),
            session.GetSnapshot,
            animate: false,
            sleep: _ => { });
        var renderer = new DriverMarketRenderer(new Theme());
        screen.Browse(
            "Driver market",
            DriverMarketRenderer.Drivers(session.GetSnapshot()).Count,
            selected,
            (index, width) => renderer.Body(session.GetSnapshot(), index, width),
            DriverMarketRenderer.Hints,
            advice: _ => DriverMarketRenderer.Advice(session.GetSnapshot()));
        string output = console.Output.Replace("\r", string.Empty);
        int start = output.LastIndexOf('╔');
        int end = output.IndexOf('╝', start);
        return output[start..(end + 1)].Split('\n');
    }

    private sealed class KeyQueue : IKeyReader
    {
        private readonly Queue<ConsoleKeyInfo> _keys;

        public KeyQueue(IEnumerable<ConsoleKeyInfo> keys)
        {
            _keys = new Queue<ConsoleKeyInfo>(keys);
        }

        public bool KeyAvailable => _keys.Count > 0;

        public ConsoleKeyInfo ReadKey() => _keys.Dequeue();
    }
}
