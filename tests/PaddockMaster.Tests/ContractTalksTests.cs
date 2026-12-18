using System.Text.Json.Nodes;
using PaddockMaster.Core;

namespace PaddockMaster.Tests;

public sealed class ContractTalksTests
{
    private const int Seed = 2026;

    // ---- Rules -----------------------------------------------------------

    [Fact]
    public void EveryoneTakesBetweenEightyAndAHundredPercentOfTheirAskFixedForTheSeason()
    {
        Guid person = Guid.NewGuid();
        int[] lowest = Enumerable.Range(1, 40)
            .Select(_ => NegotiationRules.LowestSalary(100_000, Seed, Guid.NewGuid(), 1))
            .ToArray();

        Assert.All(lowest, salary => Assert.InRange(salary, 80_000, 100_000));
        Assert.True(lowest.Distinct().Count() > 5, "everyone has their own price");
        Assert.Equal(
            NegotiationRules.LowestSalary(100_000, Seed, person, 1),
            NegotiationRules.LowestSalary(100_000, Seed, person, 1));
    }

    [Fact]
    public void EachCounterHalvesTheGapToTheirLowestSalary()
    {
        Assert.Equal(100_000, NegotiationRules.Asking(100_000, 80_000, 0));
        Assert.Equal(90_000, NegotiationRules.Asking(100_000, 80_000, 1));
        Assert.Equal(85_000, NegotiationRules.Asking(100_000, 80_000, 2));
        // Rounded up to the thousand, never above the opening ask.
        Assert.Equal(91_000, NegotiationRules.Asking(100_000, 81_001, 1));
        Assert.Equal(100_000, NegotiationRules.Asking(100_000, 100_000, 2));
    }

    [Fact]
    public void AnOfferIsTakenCounteredOrEndsTalks()
    {
        Assert.Equal(OfferOutcome.Accepted, NegotiationRules.Answer(80_000, 100_000, 80_000, 0).Outcome);

        OfferAnswer counter = NegotiationRules.Answer(75_000, 100_000, 80_000, 0);
        Assert.Equal(new OfferAnswer(OfferOutcome.Countered, 90_000, 2), counter);
        Assert.Equal(new OfferAnswer(OfferOutcome.Countered, 85_000, 1), NegotiationRules.Answer(75_000, 100_000, 80_000, 1));

        // The third short offer, or one under 70% of the ask, ends talks.
        Assert.Equal(OfferOutcome.WalkedOut, NegotiationRules.Answer(79_000, 100_000, 80_000, 2).Outcome);
        Assert.Equal(OfferOutcome.WalkedOut, NegotiationRules.Answer(69_000, 100_000, 80_000, 0).Outcome);
    }

    // ---- Drivers ---------------------------------------------------------

    [Fact]
    public void ADriverCountersAShortOfferAndSignsForTheCounter()
    {
        GameSession session = SessionWithAnEmptySeat(out _);
        DriverMarketSnapshot candidate = Candidate(session);
        int lowest = NegotiationRules.LowestSalary(candidate.SuggestedSalaryPerRace, Seed, candidate.Id, 1);
        int offer = (int)Math.Ceiling(candidate.SuggestedSalaryPerRace * 0.75);
        Assert.True(offer < lowest);

        CommandResult result = session.Execute(new SignDriverCommand(candidate.Id, offer, 1));

        Assert.True(result.Succeeded, result.Error);
        ContractOfferRefusedEvent refused = Assert.IsType<ContractOfferRefusedEvent>(Assert.Single(result.Events));
        Assert.False(refused.WalkedOut);
        Assert.Equal(2, refused.OffersLeft);
        Assert.InRange(refused.AskingSalary, lowest, candidate.SuggestedSalaryPerRace);
        DriverMarketSnapshot after = session.GetSnapshot().DriverMarket!.Single(driver => driver.Id == candidate.Id);
        Assert.Equal(refused.AskingSalary, after.AskingSalaryPerRace);
        Assert.Equal(2, after.OffersLeft);
        Assert.Single(session.State.PlayerTeam!.Drivers);

        CommandResult signed = session.Execute(new SignDriverCommand(candidate.Id, after.AskingSalaryPerRace, 1));

        Assert.Contains(signed.Events, item => item is DriverSignedEvent);
        Assert.Contains(
            session.GetSnapshot().Team!.DriverContracts!,
            contract => contract.DriverId == candidate.Id && contract.SalaryPerRace == after.AskingSalaryPerRace);
        Assert.DoesNotContain(session.State.ContractTalks!, talks => talks.PersonId == candidate.Id);
    }

    [Fact]
    public void AnOfferFarBelowTheAskEndsTalksUntilAfterTheNextRace()
    {
        GameSession session = SessionWithAnEmptySeat(out _);
        DriverMarketSnapshot candidate = Candidate(session);

        CommandResult insult = session.Execute(new SignDriverCommand(candidate.Id, candidate.SuggestedSalaryPerRace / 2, 1));

        Assert.True(Assert.IsType<ContractOfferRefusedEvent>(Assert.Single(insult.Events)).WalkedOut);
        Assert.Contains(session.State.News!, item => item.Text == $"{candidate.Name} walks out of contract talks with Northstar");
        DriverMarketSnapshot closed = session.GetSnapshot().DriverMarket!.Single(driver => driver.Id == candidate.Id);
        Assert.False(closed.CanTalk);
        Assert.Equal(TalksClosedReason.WalkedOut, closed.ClosedReason);
        Assert.Contains("ask again after the next race", closed.ClosedMessage);

        CommandResult again = session.Execute(new SignDriverCommand(candidate.Id, candidate.SuggestedSalaryPerRace, 1));
        Assert.False(again.Succeeded);
        Assert.Contains("walked out of talks", again.Error);

        // Fill the seat with someone else and race: talks open again.
        DriverMarketSnapshot other = Candidate(session, skip: candidate.Id);
        Assert.Contains(session.Execute(new SignDriverCommand(other.Id, other.SuggestedSalaryPerRace, 1)).Events, item => item is DriverSignedEvent);
        RunRace(session);

        Assert.DoesNotContain(session.State.ContractTalks!, talks => talks.PersonId == candidate.Id);
    }

    [Fact]
    public void ThreeShortOffersEndTalks()
    {
        GameSession session = SessionWithAnEmptySeat(out _);
        DriverMarketSnapshot candidate = Candidate(session);
        int offer = (int)Math.Ceiling(candidate.SuggestedSalaryPerRace * 0.75);

        ContractOfferRefusedEvent[] answers = Enumerable.Range(0, 3)
            .Select(_ => session.Execute(new SignDriverCommand(candidate.Id, offer, 1)).Events.OfType<ContractOfferRefusedEvent>().Single())
            .ToArray();

        Assert.Equal(new[] { false, false, true }, answers.Select(answer => answer.WalkedOut));
        Assert.Equal(new[] { 2, 1, 0 }, answers.Select(answer => answer.OffersLeft));
        Assert.True(answers[1].AskingSalary <= answers[0].AskingSalary);
    }

    [Fact]
    public void AReleasedDriverWillNotSignForTheTeamAgainForFiveRaces()
    {
        GameSession session = SessionWithAnEmptySeat(out DriverContractSnapshot released);

        CommandResult back = session.Execute(new SignDriverCommand(released.DriverId, released.SalaryPerRace * 2, 1));

        Assert.False(back.Succeeded);
        Assert.Contains("will not sign for you again", back.Error);
        Assert.Contains("in 5 races", back.Error);
        DriverMarketSnapshot listed = session.GetSnapshot().DriverMarket!.Single(driver => driver.Id == released.DriverId);
        Assert.Equal(TalksClosedReason.Released, listed.ClosedReason);
        Assert.Equal(NegotiationRules.ReturnBanRaces, listed.ClosedRaces);

        DriverMarketSnapshot other = Candidate(session, skip: released.DriverId);
        Assert.Contains(session.Execute(new SignDriverCommand(other.Id, other.SuggestedSalaryPerRace, 1)).Events, item => item is DriverSignedEvent);
        RunRace(session);

        ContractTalks talks = Assert.Single(session.State.ContractTalks!);
        Assert.Equal(NegotiationRules.ReturnBanRaces - 1, talks.ClosedRaces);
    }

    [Fact]
    public void RivalsCanStillSignADriverThePlayerReleased()
    {
        GameSession session = SessionWithAnEmptySeat(out DriverContractSnapshot released);
        Team rival = session.State.AiTeams![0];
        // A rival with an empty seat signs the best free driver: make it the one the player let go.
        Driver best = session.State.AvailableDrivers!.Single(driver => driver.Id == released.DriverId) with { Pace = 99 };
        GameState state = session.State with
        {
            AvailableDrivers = session.State.AvailableDrivers!.Select(driver => driver.Id == best.Id ? best : driver).ToArray(),
            AiTeams = session.State.AiTeams!
                .Select(team => team.Id == rival.Id
                    ? team with
                    {
                        Drivers = team.Drivers.Take(1).ToArray(),
                        DriverContracts = DriverContractRules.GetContracts(team).Take(1).ToArray()
                    }
                    : team)
                .ToArray()
        };
        session = Restore(state);
        DriverMarketSnapshot other = Candidate(session, skip: released.DriverId);
        Assert.Contains(session.Execute(new SignDriverCommand(other.Id, other.SuggestedSalaryPerRace, 1)).Events, item => item is DriverSignedEvent);

        Assert.True(session.Execute(new StartSeasonCommand()).Succeeded);

        Assert.Contains(session.State.AiTeams!.Single(team => team.Id == rival.Id).Drivers, driver => driver.Id == released.DriverId);
        Assert.Equal(released.DriverId, Assert.Single(session.State.ContractTalks!).PersonId);
    }

    // ---- Staff -----------------------------------------------------------

    [Fact]
    public void StaffCounterAShortOfferAndSignForTheirNewAsk()
    {
        GameSession session = CreateManagementSession();
        StaffCandidateSnapshot candidate = session.GetSnapshot().StaffMarket!
            .First(item => item.Role == StaffRules.PitCrewChief && item.TeamName is null);
        int lowest = NegotiationRules.LowestSalary(candidate.AskingSalary, Seed, candidate.Id, 1);
        int offer = (int)Math.Ceiling(candidate.AskingSalary * 0.75);
        Assert.True(offer < lowest);

        CommandResult result = session.Execute(new HireStaffCommand(candidate.Id, SalaryPerRace: offer));

        ContractOfferRefusedEvent refused = Assert.IsType<ContractOfferRefusedEvent>(Assert.Single(result.Events));
        Assert.False(refused.WalkedOut);
        StaffCandidateSnapshot after = session.GetSnapshot().StaffMarket!.Single(item => item.Id == candidate.Id);
        Assert.Equal(refused.AskingSalary, after.AskingSalary);
        Assert.Equal(2, after.OffersLeft);

        // Without a salary, the offer is what they ask now.
        Assert.True(session.Execute(new HireStaffCommand(candidate.Id)).Succeeded);
        Staff signed = StaffRules.Holder(session.State.PlayerTeam!, StaffRules.PitCrewChief)!;
        Assert.Equal(candidate.Id, signed.Id);
        Assert.Equal(refused.AskingSalary, signed.SalaryPerRace);
    }

    [Fact]
    public void StaffLetGoOrReplacedWillNotComeBackForFiveRaces()
    {
        GameSession session = CreateManagementSession();
        Staff fired = StaffRules.Holder(session.State.PlayerTeam!, StaffRules.ChiefMechanic)!;
        Staff replaced = StaffRules.Holder(session.State.PlayerTeam!, StaffRules.PitCrewChief)!;
        StaffCandidateSnapshot newcomer = session.GetSnapshot().StaffMarket!
            .First(item => item.Role == StaffRules.PitCrewChief && item.TeamName is null);
        Assert.True(session.Execute(new FireStaffCommand(fired.Id)).Succeeded);
        Assert.True(session.Execute(new HireStaffCommand(newcomer.Id)).Succeeded);

        foreach (Staff member in new[] { fired, replaced })
        {
            CommandResult back = session.Execute(new HireStaffCommand(member.Id));
            Assert.False(back.Succeeded);
            Assert.Contains("will not sign for you again", back.Error);
            StaffCandidateSnapshot listed = session.GetSnapshot().StaffMarket!.Single(item => item.Id == member.Id);
            Assert.Equal(TalksClosedReason.Released, listed.ClosedReason);
            Assert.False(listed.CanTalk);
        }
    }

    [Fact]
    public void StaffWhoLeaveForARivalCannotBePoachedStraightBack()
    {
        GameSession session = CreateManagementSession();
        Staff target = session.State.PlayerTeam!.Staff.OrderByDescending(member => member.Rating).First();
        Team rival = session.State.AiTeams![0];
        session = Restore(session.State with
        {
            StaffOffer = new StaffOffer(target.Id, rival.Id, rival.Name, target.SalaryPerRace * 3 / 2, 0)
        });
        Assert.True(session.Execute(new AnswerStaffOfferCommand(false)).Succeeded);
        Assert.Contains(session.State.AiTeams!.Single(team => team.Id == rival.Id).Staff, member => member.Id == target.Id);

        CommandResult back = session.Execute(new HireStaffCommand(target.Id));

        Assert.False(back.Succeeded);
        Assert.Contains("has just left you for a rival", back.Error);
        Assert.Equal(TalksClosedReason.LeftForRival, Assert.Single(session.State.ContractTalks!).ClosedReason);
    }

    // ---- Saves -----------------------------------------------------------

    [Fact]
    public void TalksAreSavedWithTheCareer()
    {
        GameSession session = SessionWithAnEmptySeat(out DriverContractSnapshot released);

        GameSession loaded = Restore(session.State);

        Assert.Equal(session.State.ContractTalks, loaded.State.ContractTalks);
        Assert.False(loaded.Execute(new SignDriverCommand(released.DriverId, released.SalaryPerRace, 1)).Succeeded);
    }

    [Fact]
    public void AVersionThreeSaveLoadsWithEveryoneOpenToTalks()
    {
        GameSession session = SessionWithAnEmptySeat(out DriverContractSnapshot released);
        string path = Path.Combine(Path.GetTempPath(), $"paddock-talks-{Guid.NewGuid():N}.json");
        try
        {
            GameStore.Save(path, session.State);
            JsonObject json = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
            json["SaveVersion"] = 3;
            json.Remove("ContractTalks");
            File.WriteAllText(path, json.ToJsonString());

            GameSession loaded = GameStore.Restore(path, Pools());

            Assert.Equal(SaveMigrations.CurrentVersion, loaded.State.SaveVersion);
            Assert.Null(loaded.State.ContractTalks);
            Assert.True(loaded.GetSnapshot().DriverMarket!.Single(driver => driver.Id == released.DriverId).CanTalk);
        }
        finally
        {
            File.Delete(path);
        }
    }

    // ---- Helpers ---------------------------------------------------------

    private static GameSession SessionWithAnEmptySeat(out DriverContractSnapshot released)
    {
        GameSession session = CreateManagementSession();
        released = session.GetSnapshot().Team!.DriverContracts!.First();
        Assert.True(session.Execute(new ReleaseDriverCommand(released.DriverId)).Succeeded);
        return session;
    }

    private static DriverMarketSnapshot Candidate(GameSession session, Guid? skip = null) =>
        session.GetSnapshot().DriverMarket!
            .First(driver => driver.CanTalk && driver.Id != skip);

    private static void RunRace(GameSession session)
    {
        if (session.State.Season is null)
        {
            Assert.True(session.Execute(new StartSeasonCommand()).Succeeded);
        }

        CommandResult race = session.Execute(new CompleteCurrentSeasonRaceCommand());
        Assert.True(race.Succeeded, race.Error);
    }

    private static GameSession CreateManagementSession()
    {
        GameSession session = GameSession.Create(Seed, Pools());
        Assert.True(session.Execute(new CreateTeamCommand("Northstar")).Succeeded);
        Assert.True(session.Execute(new AdvancePhaseCommand(GamePhase.Management)).Succeeded);
        return session;
    }

    private static NamePools Pools() => new(
        Enumerable.Range(1, 12).Select(index => $"Team {index}").ToArray(),
        Enumerable.Range(1, 30).Select(index => $"Driver {index}").ToArray(),
        Enumerable.Range(1, 4).Select(index => $"Staff {index}").ToArray());

    private static GameSession Restore(GameState state)
    {
        string path = Path.Combine(Path.GetTempPath(), $"paddock-talks-{Guid.NewGuid():N}.json");
        try
        {
            GameStore.Save(path, state);
            return GameStore.Restore(path, Pools());
        }
        finally
        {
            File.Delete(path);
        }
    }
}
