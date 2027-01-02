using PaddockMaster.Core;
using static PaddockMaster.Tests.PeopleFixture;

namespace PaddockMaster.Tests;

/// <summary>Signing and interviewing drivers for next season while this one runs (design boards 69 and 70).</summary>
public sealed class NextSeasonTests
{
    private static NextSeasonDriverSnapshot Willing(GameSession session) =>
        session.GetNextSeasonMarket().Drivers.First(driver => driver.CanSign);

    private static GameSession WithBudget(GameSession session) => WithTeam(session, team => team with
    {
        Budget = 20_000_000,
        Finances = team.Finances! with { Balance = 20_000_000 }
    });

    // ---- Signing ---------------------------------------------------------

    [Fact]
    public void NobodySignsForNextSeasonBeforeRoundSix()
    {
        GameSession session = WithDeals(Season(races: 5), 1);
        Guid driver = session.GetNextSeasonMarket().Drivers[0].Id;

        Assert.NotNull(session.GetNextSeasonMarket().Closed);
        Assert.False(session.Execute(new SignNextSeasonDriverCommand(driver, 1, 500_000, 1)).Succeeded);

        Race(session);
        Assert.Null(session.GetNextSeasonMarket().Closed);
        Assert.Contains(session.State.Mail!, mail => mail.Kind == MailKind.Market);
    }

    [Fact]
    public void ADriverSignedForNextSeasonArrivesInTheWinterInTheSeatPromised()
    {
        GameSession session = WithDeals(Season(races: 6), 1, 3);
        NextSeasonDriverSnapshot driver = Willing(session);
        string[] now = session.State.PlayerTeam!.Drivers.Select(item => item.Name).ToArray();
        int balance = session.State.PlayerTeam.Budget;

        Run(session, new SignNextSeasonDriverCommand(driver.Id, 1, driver.AskingSalary, 1));

        Assert.Equal(now, session.State.PlayerTeam.Drivers.Select(item => item.Name));
        Assert.Equal(balance, session.State.PlayerTeam.Budget);
        Assert.Equal(driver.Name, session.GetNextSeasonMarket().Seats[0].DriverName);
        Assert.Equal("Northstar", session.GetNextSeasonMarket().Drivers.FirstOrDefault(item => item.Id == driver.Id)?.SignedFor);

        Race(session, 4);
        Run(session, new StartNextSeasonCommand());

        Team team = session.State.PlayerTeam!;
        Assert.Equal(new[] { driver.Name, now[1] }, team.Drivers.Select(item => item.Name));
        DriverContract deal = team.DriverContracts!.Single(contract => contract.DriverId == driver.Id);
        Assert.Equal((driver.AskingSalary, 1), (deal.SalaryPerRace, deal.SeasonsRemaining));
        Assert.DoesNotContain(session.State.AvailableDrivers!, item => item.Id == driver.Id);
        Assert.DoesNotContain(session.State.AiTeams!.SelectMany(rival => rival.Drivers), item => item.Id == driver.Id);
        Assert.Null(session.State.NextSeasonDeals);
    }

    [Fact]
    public void ASeatUnderContractAndASeatPromisedCannotBeSold()
    {
        GameSession session = WithDeals(Season(races: 6), 1, 3);
        NextSeasonDriverSnapshot[] drivers = session.GetNextSeasonMarket().Drivers.Where(item => item.CanSign).Take(2).ToArray();

        Assert.False(session.Execute(new SignNextSeasonDriverCommand(drivers[0].Id, 2, 500_000, 1)).Succeeded);
        Run(session, new SignNextSeasonDriverCommand(drivers[0].Id, 1, 500_000, 1));
        Assert.False(session.Execute(new SignNextSeasonDriverCommand(drivers[1].Id, 1, 500_000, 1)).Succeeded);
        // The driver who was replaced cannot be extended over the one who signed.
        Assert.False(session.Execute(new ExtendDriverContractCommand(session.State.PlayerTeam!.Drivers[0].Id, 1)).Succeeded);
    }

    [Fact]
    public void ALowOfferIsCounteredLikeAnyOther()
    {
        GameSession session = WithDeals(Season(races: 6), 1);
        NextSeasonDriverSnapshot driver = Willing(session);

        CommandResult result = session.Execute(new SignNextSeasonDriverCommand(driver.Id, 1, driver.AskingSalary / 3, 1));

        Assert.Single(result.Events.OfType<ContractOfferRefusedEvent>());
        Assert.Null(session.GetNextSeasonMarket().Seats[0].DriverName);
    }

    [Fact]
    public void TheBestDriversWantABetterTeam()
    {
        Driver fast = new(Guid.Empty, "Fast", 85, new PotentialRange(85, 85), 28, 85);

        Assert.Equal(3, NextSeasonRules.WantedPlace(fast));
        Assert.Null(NextSeasonRules.WantedPlace(fast with { Pace = 70 }));
        GameSession session = Season(races: 6);
        int place = session.GetSponsorOutlook()!.Place!.Value;
        Assert.All(
            session.GetNextSeasonMarket().Drivers.Where(driver => driver.TeamName is not null),
            driver => Assert.Equal(
                NextSeasonRules.WantedPlace(new Driver(driver.Id, driver.Name, driver.Pace, driver.Potential)) is int wanted && place > wanted,
                driver.WontJoin is not null));
    }

    [Fact]
    public void RivalsFillOneSeatARoundAndMayTakeADriverYouDidNotAnswer()
    {
        GameSession session = WithDeals(Season(races: 5), 1);
        // Your first driver is the one everybody wants.
        session = WithTeam(session, team => team with
        {
            Drivers = team.Drivers.Select((driver, index) => index == 0
                ? driver with { Pace = 80, Peak = 80, Age = 30, Potential = new PotentialRange(80, 80) }
                : driver).ToArray()
        });
        session = With(session, state => state with
        {
            AiTeams = state.AiTeams!.Select(rival => rival with
            {
                Drivers = rival.Drivers.Select(driver => driver with { Pace = 66, Peak = 66, Age = 30, Potential = new PotentialRange(66, 66) }).ToArray(),
                DriverContracts = rival.Drivers.Select(driver => new DriverContract(driver.Id, 80_000, 1)).ToArray()
            }).ToArray(),
            AvailableDrivers = state.AvailableDrivers!.Select(driver => driver with { Pace = 50, Peak = 50, Age = 30, Potential = new PotentialRange(50, 50) }).ToArray()
        });
        Guid star = session.State.PlayerTeam!.Drivers[0].Id;
        int open = session.GetNextSeasonMarket().RivalSeatsOpen;
        Race(session);
        Assert.InRange(open - session.GetNextSeasonMarket().RivalSeatsOpen, 0, 1);
        Race(session);
        Assert.DoesNotContain(session.State.NextSeasonDeals ?? Array.Empty<NextSeasonDeal>(), deal => deal.DriverId == star);
        Race(session, 2);

        NextSeasonDeal lost = session.State.NextSeasonDeals!.Single(deal => deal.DriverId == star);
        Assert.NotEqual("Northstar", lost.TeamName);
        Assert.Contains("signed for", session.GetContractBoard().Deals[0].Note);
        Assert.False(session.Execute(new ExtendDriverContractCommand(star, 1)).Succeeded);
        Race(session);
        Assert.Contains(session.State.PlayerTeam!.Drivers, driver => driver.Id == star);
        Run(session, new StartNextSeasonCommand());
        Assert.Contains(session.State.AiTeams!.Single(team => team.Name == lost.TeamName).Drivers, driver => driver.Id == star);
    }

    [Fact]
    public void ADriverWhoWantedCarOneLeavesAfterASeasonInCarTwo()
    {
        Guid first = Enumerable.Range(1, 100).Select(index => new Guid(index, 0, 0, new byte[8]))
            .First(id => DriverCharacter.Of(id).WantsFirstSeat);
        GameSession Career(int seat) => WithTeam(WithDeals(Season(), 3), team =>
        {
            Driver star = team.Drivers[0] with { Id = first, Name = "Number One" };
            Driver[] drivers = seat == 1 ? new[] { star, team.Drivers[1] } : new[] { team.Drivers[1], star };
            return team with
            {
                Drivers = drivers,
                DriverContracts = drivers.Select(driver => new DriverContract(driver.Id, 90_000, 3, driver.Id == first)).ToArray()
            };
        });

        foreach (int seat in new[] { 1, 2 })
        {
            GameSession session = Career(seat);
            Race(session, SeasonEngine.EventCount);
            Run(session, new StartNextSeasonCommand());
            Assert.Equal(seat == 1, session.State.PlayerTeam!.Drivers.Any(driver => driver.Id == first));
        }
    }

    // ---- Interviews ------------------------------------------------------

    [Fact]
    public void ARoundTakesFourStepsAndShowsWhatTalksKeepHidden()
    {
        GameSession session = WithBudget(WithDeals(Season(races: 5), 1));
        session = WithStaff(session, StaffRules.HrRecruitment, member => member with { Rating = 70 });
        Guid[] ids = session.GetNextSeasonMarket().Drivers.Where(driver => driver.TeamName is null).Take(2).Select(driver => driver.Id).ToArray();
        int balance = session.State.PlayerTeam!.Budget;

        Run(session, new StartInterviewsCommand(ids));
        Assert.Equal(balance - NextSeasonRules.RoundCost, session.State.PlayerTeam!.Budget);
        Assert.Equal(StaffJob.Interviews, Holder(session, StaffRules.HrRecruitment).Job);
        Assert.False(session.Execute(new AskInterviewQuestionCommand(ids[0], InterviewQuestion.LowestPay)).Succeeded);
        Race(session);

        Assert.Equal(InterviewStep.Interview, session.GetInterviews()!.Step);
        Assert.Contains(session.GetSnapshot().Todo!, item => item.Place == TodoPlace.Interviews && item.RacesLeft == 1);
        Run(session, new AskInterviewQuestionCommand(ids[0], InterviewQuestion.LowestPay));
        Run(session, new AskInterviewQuestionCommand(ids[0], InterviewQuestion.HowLong));
        Assert.False(session.Execute(new AskInterviewQuestionCommand(ids[0], InterviewQuestion.Engineer)).Succeeded);
        InterviewCandidateSnapshot asked = session.GetInterviews()!.Candidates.First(item => item.Driver.Id == ids[0]);
        Assert.Equal(2, asked.Answers.Count);
        Assert.NotNull(asked.Driver.LowestPay);
        Assert.InRange(asked.Driver.LongestDeal, 1, 3);
        Assert.Null(asked.Driver.WantsFirstSeat);
        Assert.False(session.Execute(new BookTestDayCommand(ids[0])).Succeeded);
        Race(session);

        Run(session, new BookTestDayCommand(ids[0]));
        Race(session);

        InterviewsSnapshot offer = session.GetInterviews()!;
        Assert.Equal(InterviewStep.Offer, offer.Step);
        InterviewCandidateSnapshot tested = offer.Candidates.First(item => item.Driver.Id == ids[0]);
        Assert.True(tested.Tested);
        Assert.InRange(tested.Driver.Potential.Maximum - tested.Driver.Potential.Minimum, 0, NextSeasonRules.TestedRange);
        // The lowest pay they gave is taken.
        Run(session, new SignNextSeasonDriverCommand(ids[0], 1, tested.Driver.LowestPay!.Value, 1));
        Assert.DoesNotContain(session.GetInterviews()?.Candidates ?? Array.Empty<InterviewCandidateSnapshot>(), item => item.Driver.Id == ids[0]);
    }

    [Fact]
    public void AGoodHrManagerAsksThreeQuestionsAndAnotherJobMakesTheRoundWait()
    {
        GameSession session = WithBudget(WithDeals(Season(races: 5), 1));
        session = WithStaff(session, StaffRules.HrRecruitment, member => member with { Rating = NextSeasonRules.ThirdQuestionRating });
        Guid[] ids = session.GetNextSeasonMarket().Drivers.Where(driver => driver.TeamName is null).Take(1).Select(driver => driver.Id).ToArray();
        Run(session, new StartInterviewsCommand(ids));
        Assert.Equal(3, session.GetInterviews()!.QuestionsEach);

        Run(session, new SetStaffJobCommand(Holder(session, StaffRules.HrRecruitment).Id, StaffJob.Contracts));
        Race(session);

        Assert.Equal(InterviewStep.Call, session.GetInterviews()!.Step);
        Assert.False(session.GetInterviews()!.Moving);
        Run(session, new DropInterviewCommand(ids[0]));
        Assert.Null(session.GetInterviews());
    }

    [Fact]
    public void ARoundNeedsASeatMoneyAndOneToThreeDrivers()
    {
        GameSession session = WithBudget(WithDeals(Season(races: 5), 1));
        Guid[] ids = session.GetNextSeasonMarket().Drivers.Take(4).Select(driver => driver.Id).ToArray();
        Assert.False(session.Execute(new StartInterviewsCommand(ids)).Succeeded);
        Assert.False(session.Execute(new StartInterviewsCommand(Array.Empty<Guid>())).Succeeded);
        Assert.False(session.Execute(new StartInterviewsCommand(new[] { Guid.Empty })).Succeeded);
        Assert.False(WithDeals(session, 3).Execute(new StartInterviewsCommand(ids.Take(1).ToArray())).Succeeded);
        Assert.False(WithTeam(session, team => team with { Budget = 1_000, Finances = team.Finances! with { Balance = 1_000 } })
            .Execute(new StartInterviewsCommand(ids.Take(1).ToArray())).Succeeded);
    }

    [Fact]
    public void TheSameCommandsAlwaysGiveTheSameCareer()
    {
        static string Play()
        {
            GameSession session = WithBudget(WithDeals(Season(races: 6), 1));
            Guid driver = Willing(session).Id;
            Run(session, new StartInterviewsCommand(new[] { driver }));
            Race(session, 4);
            Run(session, new StartNextSeasonCommand());
            return GameStore.Serialize(session.State);
        }

        Assert.Equal(Play(), Play());
    }
}
