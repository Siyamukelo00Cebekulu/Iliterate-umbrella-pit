using PaddockMaster.Core;
using static PaddockMaster.Tests.PeopleFixture;

namespace PaddockMaster.Tests;

/// <summary>Jobs between races, staff deals that run out and the to-do list (design boards 66, 67 and 71).</summary>
public sealed class StaffJobTests
{
    // ---- Jobs ------------------------------------------------------------

    [Fact]
    public void APreparedSetupStartsThatCarAheadAndOnlyThatCar()
    {
        GameSession session = Season();
        Run(session, new SetStaffJobCommand(Holder(session, StaffRules.RaceEngineer, 1).Id, StaffJob.Setup));

        TrackSession practice = session.CreateTrackSession(SessionKind.Practice, simulate: false);

        Assert.Equal(new[] { JobRules.PreparedSetup, 0 }, practice
            .UpdateWeekend(WeekendRules.NewWeekend(session.State.PlayerTeam!.Drivers.Select(driver => driver.Name))).Cars.Select(car => car.Setup));
    }

    [Fact]
    public void CoachingMakesAYoungDriverGrowFaster()
    {
        GameSession Career(StaffJob job)
        {
            GameSession session = WithTeam(Season(), team => team with
            {
                Drivers = team.Drivers.Select(driver => driver with { Age = 20, Pace = 60, PaceFraction = 0, Peak = 88, Potential = new PotentialRange(80, 92) }).ToArray()
            });
            Run(session, new SetStaffJobCommand(Holder(session, StaffRules.RaceEngineer, 1).Id, job));
            Race(session, 3);
            return session;
        }

        double rested = DriverGrowthRules.Exact(Career(StaffJob.Rest).State.PlayerTeam!.Drivers[0]);
        double coached = DriverGrowthRules.Exact(Career(StaffJob.Coach).State.PlayerTeam!.Drivers[0]);
        Assert.InRange((coached - 60) / (rested - 60), 1.2, 1.3);
    }

    [Fact]
    public void OnlyTheRightPeopleDoAJob()
    {
        GameSession session = Season();

        Assert.False(session.Execute(new SetStaffJobCommand(Holder(session, StaffRules.ChiefMechanic).Id, StaffJob.Setup)).Succeeded);
        Assert.False(session.Execute(new SetStaffJobCommand(Holder(session, StaffRules.HrRecruitment).Id, StaffJob.Coach)).Succeeded);
        Assert.False(session.Execute(new SetStaffJobCommand(Holder(session, StaffRules.HrRecruitment).Id, StaffJob.Scout)).Succeeded);
        Assert.False(session.Execute(new SetStaffJobCommand(Guid.Empty, StaffJob.Setup)).Succeeded);
    }

    [Fact]
    public void ScoutingClosesInOnOneDriver()
    {
        GameSession session = With(Season(), state => state with
        {
            AvailableDrivers = state.AvailableDrivers!.Select((driver, index) => index < 2
                ? driver with { Age = 20, Peak = Math.Max(driver.Pace, 82), Potential = new PotentialRange(72, 92) }
                : driver).ToArray()
        });
        Driver[] watched = session.State.AvailableDrivers!.Take(2).ToArray();
        Run(session, new SetStaffJobCommand(Holder(session, StaffRules.HrRecruitment).Id, StaffJob.Scout, watched[0].Id));
        Race(session, 2);

        int Width(Guid id)
        {
            PotentialRange range = session.State.AvailableDrivers!.Single(driver => driver.Id == id).Potential;
            return range.Maximum - range.Minimum;
        }

        Assert.Equal(20 - 2 * JobRules.ScoutedPoints, Width(watched[0].Id));
        Assert.Equal(20, Width(watched[1].Id));
    }

    [Fact]
    public void KnowingEachOtherAddsPaceAndASwapStartsAgain()
    {
        GameSession session = WithDeals(Season(), 3);
        int before = StaffRules.PaceBonus(session.State.PlayerTeam!, 1);
        Race(session, 6);
        Assert.Equal(6, session.GetWorkBoard().Cars[0].RacesTogether);
        Assert.Equal(before + 1, StaffRules.PaceBonus(session.State.PlayerTeam!, 1));

        (string one, string two) = (Holder(session, StaffRules.RaceEngineer, 1).Name, Holder(session, StaffRules.RaceEngineer, 2).Name);
        WorkCarSnapshot[] board = session.GetWorkBoard().Cars.ToArray();
        Run(session, new SwapRaceEngineersCommand());

        Assert.Equal((two, one), (Holder(session, StaffRules.RaceEngineer, 1).Name, Holder(session, StaffRules.RaceEngineer, 2).Name));
        Assert.Equal(board.Select(car => car.RacesLikeSwapped), session.GetWorkBoard().Cars.Select(car => car.RacesLike));
        Assert.All(session.GetWorkBoard().Cars, car => Assert.Equal(0, car.RacesTogether));
    }

    // ---- Deals -----------------------------------------------------------

    private static GameSession Ending(DealEnd end, int races = 3) => WithStaff(
        WithDeals(Season(), 3), StaffRules.ChiefMechanic, member => member with { RacesRemaining = races, DealEnd = end });

    [Fact]
    public void AStaffDealRenewsByItselfUnlessYouWantToBeAsked()
    {
        GameSession renews = Ending(DealEnd.Renews);
        string name = Holder(renews, StaffRules.ChiefMechanic).Name;
        Race(renews, 3);
        Assert.Equal(name, Holder(renews, StaffRules.ChiefMechanic).Name);

        GameSession asks = Ending(DealEnd.Asks, races: 4);
        Race(asks);
        MailSnapshot mail = asks.GetSnapshot().Mail!.Single(item => item.Kind == MailKind.Contract);
        Assert.True(mail.NeedsReply);
        Assert.Contains(asks.GetSnapshot().Todo!, item => item.PersonId == mail.PersonId && item.Place == TodoPlace.Contracts);
        Race(asks, 3);
        Assert.Null(StaffRules.Holder(asks.State.PlayerTeam!, StaffRules.ChiefMechanic));
        Assert.Contains(asks.Events.OfType<StaffLeftEvent>(), left => left.Name == name && left.NewTeam is null);
        Assert.False(asks.GetSnapshot().Mail!.Single(item => item.Id == mail.Id).NeedsReply);
    }

    [Theory]
    [InlineData(10)]
    [InlineData(20)]
    public void ANewDealIsSignedAtThePriceShown(int races)
    {
        GameSession session = Ending(DealEnd.Asks);
        DealSnapshot deal = session.GetContractBoard().Deals.Single(item => item.Role == StaffRules.ChiefMechanic);
        Assert.True(deal.CanTalk);
        Assert.True(deal.LongRenewal > deal.Renewal);

        Run(session, new RenewStaffCommand(deal.PersonId, races));

        Staff member = Holder(session, StaffRules.ChiefMechanic);
        Assert.Equal((3 + races, races == 10 ? deal.Renewal : deal.LongRenewal), (member.RacesRemaining, member.SalaryPerRace));
        Assert.False(session.Execute(new RenewStaffCommand(deal.PersonId)).Succeeded);
    }

    [Fact]
    public void HrOnContractsLowersThePriceAndThenStaysOnTheJob()
    {
        GameSession session = Ending(DealEnd.Asks);
        Staff hr = Holder(session, StaffRules.HrRecruitment);
        int Price() => session.GetContractBoard().Deals.Single(item => item.Role == StaffRules.ChiefMechanic).Renewal;
        int full = Price();
        Run(session, new SetStaffJobCommand(hr.Id, StaffJob.Contracts));
        Assert.InRange(Price(), full * 0.93, full * 0.97);

        Run(session, new RenewStaffCommand(Holder(session, StaffRules.ChiefMechanic).Id));
        Assert.False(session.Execute(new SetStaffJobCommand(hr.Id, StaffJob.Interviews)).Succeeded);
        Race(session);
        Run(session, new SetStaffJobCommand(hr.Id, StaffJob.Interviews));
    }

    [Fact]
    public void LettingADealEndEmptiesTheSeat()
    {
        GameSession session = Ending(DealEnd.Renews, races: 1);
        Run(session, new SetDealEndCommand(Holder(session, StaffRules.ChiefMechanic).Id, DealEnd.Leaves));
        Race(session);

        Assert.Null(StaffRules.Holder(session.State.PlayerTeam!, StaffRules.ChiefMechanic));
    }

    // ---- The to-do list --------------------------------------------------

    [Fact]
    public void OnlyWhatCanWaitIsPutOffAndItComesBack()
    {
        GameSession session = Ending(DealEnd.Asks);
        TodoSnapshot deal = session.GetSnapshot().Todo!.Single(item => item.Place == TodoPlace.Contracts);
        TodoSnapshot jobs = session.GetSnapshot().Todo!.Single(item => item.Place == TodoPlace.Jobs);
        Assert.Equal((3, 1), (deal.RacesLeft, jobs.RacesLeft));
        Assert.Equal(1, session.GetSnapshot().Todo![0].RacesLeft);

        Assert.False(session.Execute(new PutOffTodoCommand(jobs.Key)).Succeeded);
        Run(session, new PutOffTodoCommand(deal.Key));
        Assert.DoesNotContain(session.GetSnapshot().Todo!, item => item.Key == deal.Key);

        Race(session);
        Assert.Contains(session.GetSnapshot().Todo!, item => item.Key == deal.Key && item.RacesLeft == 2);
        Assert.False(session.Execute(new PutOffTodoCommand("gone")).Succeeded);
    }

    [Fact]
    public void AJobGivenLeavesTheList()
    {
        GameSession session = Season();
        foreach (int car in new[] { 1, 2 })
        {
            Assert.Contains(session.GetSnapshot().Todo!, item => item.Place == TodoPlace.Jobs);
            Run(session, new SetStaffJobCommand(Holder(session, StaffRules.RaceEngineer, car).Id, StaffJob.Rest));
        }

        Assert.DoesNotContain(session.GetSnapshot().Todo!, item => item.Place == TodoPlace.Jobs);
    }
}
