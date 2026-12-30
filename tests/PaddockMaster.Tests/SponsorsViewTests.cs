using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Cli.Screens;
using PaddockMaster.Cli.Title;
using PaddockMaster.Core;
using Spectre.Console;
using Spectre.Console.Testing;

namespace PaddockMaster.Tests;

/// <summary>The Sponsors tab in a large window (design board 56) and the money Core gives it.</summary>
public sealed class SponsorsViewTests
{
    private const string Us = "Northstar";

    // ---- The money -------------------------------------------------------

    [Fact]
    public void EachPlaceAddsFundingBonusAndSponsor()
    {
        SponsorOutlookSnapshot outlook = CreateSeason().GetSponsorOutlook()!;
        SponsorIncomeSnapshot sponsor = outlook.Sponsor;

        Assert.Equal((0, 10, 6, 8), (outlook.RacesRun, outlook.Races, outlook.Target, outlook.DriverTarget));
        Assert.Null(outlook.Place);
        Assert.Null(outlook.DriverPlace);
        Assert.False(sponsor.Paid);
        Assert.Equal(Enumerable.Range(1, 10), outlook.Places.Select(place => place.Position));
        Assert.All(outlook.Places, place =>
        {
            Assert.Equal(CareerRules.SeasonFunding(place.Position), place.Funding);
            Assert.Equal(CareerRules.SponsorBonus(place.Position, 6), place.Bonus);
            Assert.Equal(place.Position <= sponsor.MinimumPosition ? sponsor.Amount : 0, place.Sponsor);
        });
        Assert.Equal(outlook.Places[5].Total - outlook.Places[6].Total, outlook.CostOfMissing);
    }

    [Fact]
    public void MoneyThatIsPaidNoLongerDependsOnTheFinalPlace()
    {
        SponsorOutlookSnapshot outlook = Outlook(CreateSeason(), paid: true);

        Assert.All(outlook.Places, place => Assert.Equal(outlook.Sponsor.Amount, place.Sponsor));
        Assert.Equal(
            outlook.TargetBonus + CareerRules.SeasonFunding(6) - CareerRules.SeasonFunding(7),
            outlook.CostOfMissing);
    }

    [Fact]
    public void AfterTheLastRaceAnUnpaidSponsorPaysNothing()
    {
        GameSession session = CreateSeason();
        FinishSeason(session);
        SponsorOutlookSnapshot outlook = Outlook(session, paid: false);

        Assert.All(outlook.Places, place => Assert.Equal(0, place.Sponsor));
        SeasonReview review = outlook.Review!;
        Assert.Equal(review.ConstructorsPosition, outlook.Place);
        PlaceMoneySnapshot finished = outlook.Places[review.ConstructorsPosition - 1];
        Assert.Equal((review.NextSeasonFunding, review.SponsorBonus), (finished.Funding, finished.Bonus));
    }

    [Fact]
    public void ATeamWithoutASponsorHasNoDealToShow()
    {
        GameSession session = CreateSeason();
        IncomeToComeSnapshot income = session.GetFinanceOutlook().ToCome with { Sponsors = Array.Empty<SponsorIncomeSnapshot>() };

        Assert.Null(SponsorOutlook.Build(income, Us, session.State.Season, 10, 10, 20, 8, false));
        string text = Text(new SponsorsView(new Theme()).Body(session.GetSnapshot(), null, 156, 43).Select(Plain));
        Assert.Contains("SEASON TARGETS", text);
    }

    // ---- The screen ------------------------------------------------------

    [Fact]
    public void BeforeTheFirstRaceTheWindowShowsTheWholeDeal()
    {
        GameSession session = CreateSeason();
        SponsorIncomeSnapshot sponsor = session.GetSponsorOutlook()!.Sponsor;
        string text = Text(Frame(session, 160, 51));

        Assert.All(
            new[]
            {
                $"{sponsor.Name.ToUpperInvariant()} your sponsor", "Pays", "once a season", "Needs", $"top {sponsor.MinimumPosition} in the constructors table",
                "after every race, not only the last", "not raced yet", "Once paid it stays paid", "YOUR CAR carrying their name", "WHEN THE MONEY COMES",
                "SEASON ENDS", "NEXT SEASON", "Target bonus", "New funding", "The last two depend on where you finish the season.",
                "WHAT YOUR FINAL PLACE PAYS", "next season's funding", "less than P6", "SEASON TARGETS set by the board", "P6 or better", "P8 or better",
                "No place yet: it counts from the first race.", "Meet P6", "Miss once", "Miss twice", $"after any race and {sponsor.Name} pays"
            },
            expected => Assert.Contains(expected, text));
        Assert.DoesNotContain("[/]", text);
    }

    [Fact]
    public void ThePlaceIsHeldAgainstBothTargets()
    {
        GameSession session = CreateSeason();
        Race(session);
        SponsorOutlookSnapshot outlook = session.GetSponsorOutlook()!;
        string Shown(int place, int driver) => Wide(session, outlook with { Place = place, DriverPlace = driver });

        Assert.Contains("You are P4: on target.", Shown(4, 9));
        Assert.Contains("Your best driver is P9: 1 place short.", Shown(4, 9));
        Assert.Contains("You are P9: 3 places short.", Shown(9, 8));
        Assert.Contains("Your best driver is P8: on target.", Shown(9, 8));
    }

    [Fact]
    public void APaidSponsorSaysWhenItPaid()
    {
        GameSession session = CreateSeason();
        Race(session);
        SponsorOutlookSnapshot outlook = Outlook(session, paid: true);
        outlook = outlook with { Sponsor = outlook.Sponsor with { PaidRound = 1 } };
        string text = Wide(session, outlook);

        Assert.Contains("paid in R1", text);
        Assert.Contains("in R1, and it stays paid", text);
        Assert.Contains("has already paid.", text);
        Assert.DoesNotContain("not met yet", text);
        Assert.StartsWith($"{outlook.Sponsor.Name} has paid. Finish P6 or better", SponsorsView.Advice(session.GetSnapshot(), outlook));
    }

    [Fact]
    public void ASecondMissIsAnnounced()
    {
        GameSession session = CreateSeason();
        SponsorOutlookSnapshot outlook = session.GetSponsorOutlook()!;

        Assert.False(outlook.LastChance);
        string text = Wide(session, outlook with { LastChance = true });
        Assert.Contains("You missed last season too, so you lose the job.", text);
        Assert.DoesNotContain("Miss once", text);
    }

    [Fact]
    public void AFinishedSeasonSaysWhatWasPaid()
    {
        GameSession session = CreateSeason();
        FinishSeason(session);
        SeasonReview review = session.State.Season!.Review!;
        string text = Text(Frame(session, 160, 51));

        Assert.Contains($"You finished P{review.ConstructorsPosition}.", text);
        Assert.Contains(review.TargetMet ? "Target met" : "Missed", text);
        Assert.Contains("The season is over: P", text);
        Assert.Contains($"Finishing P{review.ConstructorsPosition} decided the last two.", text);
        Assert.DoesNotContain("Miss twice", text);
    }

    [Fact]
    public void TheDrawingsStartAt130By42()
    {
        GameSession session = CreateSeason();

        Assert.Contains("YOUR CAR", Text(Frame(session, 130, 42)));
        Assert.DoesNotContain("YOUR CAR", Text(Frame(session, 129, 42)));
        Assert.DoesNotContain("YOUR CAR", Text(Frame(session, 130, 41)));
    }

    public static TheoryData<int, int> Sizes => new()
    {
        { 80, 24 }, { 107, 32 }, { 126, 41 }, { 129, 42 }, { 130, 42 }, { 130, 44 }, { 144, 46 }, { 159, 51 }, { 160, 30 }, { 160, 40 }, { 160, 50 }, { 160, 51 },
        { 200, 60 }
    };

    [Theory]
    [MemberData(nameof(Sizes))]
    public void EveryStageOfTheSeasonFitsEveryWindow(int width, int height)
    {
        GameSession session = CreateSeason();
        void Check()
        {
            string[] frame = Frame(session, width, height);
            Assert.Equal(height - 1, frame.Length);
            Assert.All(frame, line => Assert.Equal(width, line.Length));
            Assert.EndsWith(".", frame[^3].Trim('║', ' '));
            string text = string.Concat(frame);
            Assert.Equal(text.Count(character => character == '┌'), text.Count(character => character == '└'));
        }

        Check();
        Race(session);
        Check();
        FinishSeason(session);
        Check();
        Run(session, new StartNextSeasonCommand());
        Check();
    }

    [Fact]
    public void WithoutUnicodeTheTabUsesPlainCharacters()
    {
        GameSession session = CreateSeason();
        Race(session);
        string text = Text(new SponsorsView(new Theme(noColor: true, ascii: true))
            .Body(session.GetSnapshot(), session.GetSponsorOutlook(), 156, 43)
            .Select(Plain));

        Assert.All(text, character => Assert.InRange(character, '\n', '~'));
        Assert.Contains("+++", text);
        Assert.Contains("###", text);
    }

    // ---- Helpers ---------------------------------------------------------

    /// <summary>The outlook with the sponsor's money paid or still open, whatever the races brought.</summary>
    private static SponsorOutlookSnapshot Outlook(GameSession session, bool paid)
    {
        IncomeToComeSnapshot income = session.GetFinanceOutlook().ToCome;
        return SponsorOutlook.Build(
            income with { Sponsors = income.Sponsors.Select(sponsor => sponsor with { Paid = paid, PaidRound = null }).ToArray() },
            Us,
            session.State.Season,
            10,
            10,
            20,
            8,
            false)!;
    }

    private static string Wide(GameSession session, SponsorOutlookSnapshot outlook) =>
        Text(new SponsorsView(new Theme()).Body(session.GetSnapshot(), outlook, 156, 43).Select(Plain));

    private static string Text(IEnumerable<string> lines) => string.Join('\n', lines);

    private static string Plain(string line) => string.IsNullOrWhiteSpace(line) ? line : Markup.Remove(line);

    private static string[] Frame(GameSession session, int width, int height)
    {
        GameSnapshot snapshot = session.GetSnapshot();
        SponsorOutlookSnapshot? sponsor = session.GetSponsorOutlook();
        var console = new TestConsole().Width(width).Height(height);
        var screen = new ManagementScreen(console, new Escape(), new Theme(), () => snapshot, animate: false, sleep: _ => { });
        var view = new TeamViewRenderer(new Theme());
        screen.Browse(
            "Team view",
            0,
            0,
            (index, inner) => view.Body(snapshot, TeamTab.Sponsors, index, inner, screen.BodyRows, sponsor: sponsor),
            TeamViewRenderer.Hints(TeamTab.Sponsors),
            advice: index => TeamViewRenderer.Advice(snapshot, TeamTab.Sponsors, index, sponsor: sponsor));
        string output = console.Output.Replace("\r", string.Empty);
        int start = output.LastIndexOf('╔');
        return output[start..(output.IndexOf('╝', start) + 1)].Split('\n');
    }

    private static void Race(GameSession session)
    {
        Run(session, new CompleteCurrentSeasonRaceCommand());
        Run(session, new AdvanceToNextSeasonEventCommand());
    }

    private static void FinishSeason(GameSession session)
    {
        while (session.State.Season!.Outcome == SeasonOutcome.InProgress)
        {
            Run(session, new CompleteCurrentSeasonRaceCommand());
            if (session.State.Season!.Outcome == SeasonOutcome.InProgress)
            {
                Run(session, new AdvanceToNextSeasonEventCommand());
            }
        }
    }

    private static void Run(GameSession session, GameCommand command)
    {
        CommandResult result = session.Execute(command);
        Assert.True(result.Succeeded, result.Error);
    }

    private static GameSession CreateSeason()
    {
        GameSession session = GameSession.Create(2026, new NamePools(
            Enumerable.Range(1, 12).Select(index => $"Team {index}").ToArray(),
            Enumerable.Range(1, 30).Select(index => $"Driver {index}").ToArray(),
            Enumerable.Range(1, 4).Select(index => $"Staff {index}").ToArray()));
        Run(session, new CreateTeamCommand(Us));
        Run(session, new AdvancePhaseCommand(GamePhase.Management));
        Run(session, new StartSeasonCommand());
        return session;
    }

    private sealed class Escape : IKeyReader
    {
        private bool _read;

        public bool KeyAvailable => !_read;

        public ConsoleKeyInfo ReadKey()
        {
            _read = true;
            return new ConsoleKeyInfo('\0', ConsoleKey.Escape, false, false, false);
        }
    }
}
