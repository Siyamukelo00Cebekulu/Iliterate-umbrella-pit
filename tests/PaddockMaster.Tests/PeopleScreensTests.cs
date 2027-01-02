using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Cli.Screens;
using PaddockMaster.Core;
using static PaddockMaster.Tests.PeopleFixture;

namespace PaddockMaster.Tests;

/// <summary>The screens about people (design boards 66 to 71), opened and driven with keys.</summary>
public sealed class PeopleScreensTests
{
    private static readonly (string Name, Action<PeopleScreens> Open)[] Screens =
    {
        ("INBOX", people => people.Inbox()),
        ("INBOX", people => people.Inbox(InboxFolder.ToDo)),
        ("INBOX", people => people.Inbox(InboxFolder.People)),
        ("CONTRACTS", people => people.Contracts()),
        ("DRIVER GROWTH", people => people.Growth()),
        ("DRIVER MARKET", people => people.Market(MarketTab.NextSeason)),
        ("DRIVER MARKET", people => people.Market(MarketTab.FreeNow)),
        ("DRIVER MARKET", people => people.Market(MarketTab.Rookies)),
        ("WHO WORKS WHERE", people => people.Work())
    };

    /// <summary>A season in round 7 with a seat to fill, deals ending and an interview round on its questions.</summary>
    private static GameSession Busy()
    {
        GameSession session = WithTeam(WithDeals(Season(races: 5), 1, 3), team => team with
        {
            Budget = 20_000_000,
            Finances = team.Finances! with { Balance = 20_000_000 }
        });
        session = WithStaff(session, StaffRules.ChiefMechanic, member => member with { RacesRemaining = 3, DealEnd = DealEnd.Asks });
        session = WithStaff(session, StaffRules.HrRecruitment, member => member with { Rating = 70 });
        Run(session, new StartInterviewsCommand(session.GetNextSeasonMarket().Drivers
            .Where(driver => driver.TeamName is null).Take(2).Select(driver => driver.Id).ToArray()));
        Race(session);
        return session;
    }

    [Theory]
    [InlineData(80, 24)]
    [InlineData(100, 32)]
    [InlineData(126, 44)]
    [InlineData(160, 51)]
    public void EveryScreenFitsEveryWindowInEveryPhase(int width, int height)
    {
        GameSession fresh = GameSession.Create(2026, Pools());
        Run(fresh, new CreateTeamCommand("Northstar"));
        Run(fresh, new AdvancePhaseCommand(GamePhase.Management));
        GameSession over = WithDeals(Season(races: 10), 1);
        foreach (GameSession session in new[] { fresh, Season(), Busy(), over })
        {
            foreach ((string name, Action<PeopleScreens> open) in Screens)
            {
                foreach (string frame in Show(session, open, "vvvv", width, height))
                {
                    string[] lines = Lines(frame, width, height);
                    Assert.Contains(name, lines[1]);
                    Assert.DoesNotContain("[/]", frame);
                    Assert.Contains("ESC back", lines[^2]);
                }
            }
        }

        Assert.All(Show(Busy(), people => people.Interviews(), "v>vv", width, height), frame =>
            Assert.Contains("INTERVIEWS", Lines(frame, width, height)[1]));
    }

    [Theory]
    [InlineData(80, 24)]
    [InlineData(160, 51)]
    public void WithoutColourTheCursorIsAMark(int width, int height)
    {
        var plain = new Theme(noColor: true, ascii: true);
        GameSession session = Busy();
        foreach (Action<PeopleScreens> open in Screens.Select(screen => screen.Open).Append(people => people.Interviews()))
        {
            string text = Show(session, open, "", width, height, plain)[0];
            Assert.DoesNotContain("─", text);
            Assert.DoesNotContain("●", text);
        }

        Assert.Contains(">Gabriel Nakamura", Show(session, people => people.Contracts(), "", width, height, plain)[0]);
    }

    [Fact]
    public void TheToDoListOpensTheScreenForEachThing()
    {
        GameSession session = Busy();
        string first = Show(session, people => people.Inbox(InboxFolder.ToDo))[0];
        IReadOnlyList<TodoSnapshot> todos = session.GetSnapshot().Todo!;
        Assert.Contains($"TO DO {todos.Count}", first);
        Assert.Contains("BEFORE ", first);
        Assert.Contains("LATER", first);
        Assert.Contains("NEW, NOTHING TO ANSWER", first);
        Assert.Contains("EVERYTHING FOR THE NEXT RACE", first);

        for (int index = 0; index < todos.Count; index++)
        {
            var opened = new Opened();
            IReadOnlyList<string> frames = Show(session, people => people.Inbox(InboxFolder.ToDo), new string('v', index) + "!", opened: opened);
            string all = string.Join('\n', frames);
            switch (todos[index].Place)
            {
                case TodoPlace.Parts:
                    Assert.Equal(new[] { "parts" }, opened.Calls);
                    break;
                case TodoPlace.Contracts:
                    Assert.Contains("WHEN EVERY DEAL ENDS", all);
                    break;
                case TodoPlace.Jobs:
                    Assert.Contains("SWAP THE ENGINEERS?", all);
                    break;
                case TodoPlace.Interviews:
                    Assert.Contains("INTERVIEW ROUND", all);
                    break;
            }
        }
    }

    [Fact]
    public void LPutsAnItemOffAndFoldersShowTheirOwnEmails()
    {
        GameSession session = Busy();
        int later = session.GetSnapshot().Todo!.ToList().FindIndex(item => item.CanWait);
        int count = session.GetSnapshot().Todo!.Count;
        Show(session, people => people.Inbox(InboxFolder.ToDo), new string('v', later) + "l");
        Assert.Equal(count - 1, session.GetSnapshot().Todo!.Count);

        GameSnapshot snapshot = session.GetSnapshot();
        Assert.All(InboxRenderer.Mails(snapshot, InboxFolder.Board), mail => Assert.True(mail.Kind is MailKind.Board or MailKind.Sponsor));
        Assert.NotEmpty(InboxRenderer.Mails(snapshot, InboxFolder.People));
        string all = string.Join('\n', Show(session, people => people.Inbox(), ">>>>"));
        Assert.Contains("Welcome to Northstar", all);
    }

    [Fact]
    public void AStaffDealIsAgreedFromTheContracts()
    {
        GameSession session = Busy();
        Staff mechanic = Holder(session, StaffRules.ChiefMechanic);

        string all = string.Join('\n', Show(session, people => people.Contracts(mechanic.Id), "!!"));

        Assert.Contains("asks you", all);
        Assert.Contains("10 more races", all);
        Assert.Equal(mechanic.RacesRemaining + 10, Holder(session, StaffRules.ChiefMechanic).RacesRemaining);
        Show(session, people => people.Contracts(mechanic.Id), "a");
        Assert.Equal(DealEnd.Renews, Holder(session, StaffRules.ChiefMechanic).DealEnd);

        var opened = new Opened();
        Show(session, people => people.Contracts(), "!", opened: opened);
        Show(session, people => people.Contracts(mechanic.Id), "m", opened: opened);
        Assert.Equal(new[] { "driver 0", $"{StaffRules.ChiefMechanic} 0" }, opened.Calls);
    }

    [Fact]
    public void GrowthShowsTheForecastAndNeverTheRealLimit()
    {
        GameSession session = WithTeam(Season(), team => team with
        {
            Drivers = team.Drivers.Select(driver => driver with { Age = 20, Pace = 61, Peak = 83, Potential = new PotentialRange(76, 88) }).ToArray()
        });
        Race(session, 2);
        IReadOnlyList<string> frames = Show(session, people => people.Growth(), ">");

        Assert.Contains("PACE RACE BY RACE", frames[0]);
        Assert.Contains("Coaching, if you give it", frames[0]);
        Assert.Contains("car 1", frames[0]);
        Assert.Contains("car 2", frames[^1]);
        Assert.All(frames, frame => Assert.DoesNotContain("83", frame));
        Assert.Contains("JOBS BEFORE", string.Join('\n', Show(session, people => people.Growth(), "j")));
    }

    [Fact]
    public void ADriverIsSignedForNextSeasonWithTheKeys()
    {
        GameSession session = WithDeals(Season(races: 6), 1, 3);
        IReadOnlyList<NextSeasonDriverSnapshot> drivers = session.GetNextSeasonMarket().Drivers;
        int row = drivers.ToList().FindIndex(driver => driver.CanSign);

        // ENTER, the first open car, one season, the price asked.
        string all = string.Join('\n', Show(session, people => people.Market(), new string('v', row) + "!!!!"));

        Assert.Contains("FREE WHEN THIS SEASON ENDS", all);
        Assert.Contains($"{drivers[row].Name} signs for car 1", all);
        Assert.Equal(drivers[row].Name, session.GetNextSeasonMarket().Seats[0].DriverName);
    }

    [Fact]
    public void AnInterviewRoundStartsFromTheMarketAndAsksItsQuestions()
    {
        GameSession session = WithTeam(WithDeals(Season(races: 5), 1), team => team with
        {
            Budget = 20_000_000,
            Finances = team.Finances! with { Balance = 20_000_000 }
        });
        string start = string.Join('\n', Show(session, people => people.Market(MarketTab.Rookies), " i!"));
        Assert.Contains("is on the interview list (1 of 3)", start);
        Assert.Contains("INTERVIEW ROUND FOR NEXT SEASON", start);
        Assert.Equal(InterviewStep.Call, session.GetInterviews()!.Step);

        Race(session);
        string ask = string.Join('\n', Show(session, people => people.Interviews(), "v!"));
        InterviewAnswer answer = Assert.Single(session.GetInterviews()!.Candidates[0].Answers);
        Assert.Equal(InterviewQuestion.LowestPay, answer.Question);
        Assert.Contains(answer.Text, ask);

        Race(session);
        Show(session, people => people.Interviews(), "t");
        Assert.True(session.GetInterviews()!.Candidates[0].TestBooked);
        Show(session, people => people.Interviews(), "x!");
        Assert.Null(session.GetInterviews());
    }

    [Fact]
    public void JobsAndTheSwapAreSetWithTheKeys()
    {
        GameSession session = Season();
        Show(session, people => people.Work(), ">");
        Assert.Equal(StaffJob.Setup, Holder(session, StaffRules.RaceEngineer, 1).Job);
        Show(session, people => people.Work(), "<");
        Assert.Equal(StaffJob.Rest, Holder(session, StaffRules.RaceEngineer, 1).Job);
        Show(session, people => people.Work(), "v!");
        Assert.Equal(session.GetWorkBoard().Jobs[1].Suggested, Holder(session, StaffRules.RaceEngineer, 2).Job);

        // Nobody to scout yet, so the job after it is taken and the screen says why.
        string hr = string.Join('\n', Show(session, people => people.Work(), "vv>>"));
        Assert.Equal(StaffJob.Contracts, Holder(session, StaffRules.HrRecruitment).Job);
        Assert.Contains("Choose a driver to scout", hr);

        string first = Holder(session, StaffRules.RaceEngineer, 1).Name;
        Show(session, people => people.Work(), "x!");
        Assert.Equal(first, Holder(session, StaffRules.RaceEngineer, 2).Name);
    }

    [Fact]
    public void AnEmptySeatTodayOpensTheFreeDrivers()
    {
        GameSession session = WithDeals(Season(races: 6), 1);
        Run(session, new ReleaseDriverCommand(session.State.PlayerTeam!.Drivers[0].Id));
        var opened = new Opened();

        string first = Show(session, people => people.Market(), "!", opened: opened)[0];

        Assert.Contains("FREE AGENT", first);
        Assert.StartsWith("sign ", Assert.Single(opened.Calls));
    }
}
