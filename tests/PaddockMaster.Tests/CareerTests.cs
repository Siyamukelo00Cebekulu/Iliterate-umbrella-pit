using System.Text.Json.Nodes;
using PaddockMaster.Core;

namespace PaddockMaster.Tests;

public sealed class CareerTests : IDisposable
{
    private readonly string _directory = Path.Combine(
        Path.GetTempPath(),
        "paddock-career-" + Guid.NewGuid().ToString("N"));

    // ---- Rules -------------------------------------------------------------

    [Theory]
    [InlineData(8, 7)]
    [InlineData(4, 3)]
    [InlineData(3, 3)]
    [InlineData(1, 1)]
    [InlineData(10, 9)]
    public void NextTargetIsOnePlaceBetterUnlessTheTeamIsInTheTopThree(int position, int target)
    {
        Assert.Equal(target, CareerRules.NextTarget(position, teams: 10));
    }

    [Fact]
    public void SponsorBonusRewardsEachPlaceBetterThanTheTarget()
    {
        Assert.Equal(0, CareerRules.SponsorBonus(position: 7, target: 6));
        Assert.Equal(1_000_000, CareerRules.SponsorBonus(position: 6, target: 6));
        Assert.Equal(1_500_000, CareerRules.SponsorBonus(position: 4, target: 6));
    }

    [Fact]
    public void FundingFallsWithEachPlaceDownToAFloor()
    {
        Assert.Equal(5_000_000, CareerRules.SeasonFunding(1));
        Assert.Equal(3_750_000, CareerRules.SeasonFunding(6));
        Assert.Equal(CareerRules.MinimumFunding, CareerRules.SeasonFunding(40));
    }

    [Fact]
    public void OneMissIsAWarningAndTwoInARowEndTheCareer()
    {
        Assert.Equal(BoardVerdict.Pleased, CareerRules.Verdict(targetMet: true, missedLastSeason: true, bankrupt: false));
        Assert.Equal(BoardVerdict.Warning, CareerRules.Verdict(targetMet: false, missedLastSeason: false, bankrupt: false));
        Assert.Equal(BoardVerdict.Sacked, CareerRules.Verdict(targetMet: false, missedLastSeason: true, bankrupt: false));
        Assert.Equal(BoardVerdict.Bankrupt, CareerRules.Verdict(targetMet: true, missedLastSeason: false, bankrupt: true));
    }

    [Fact]
    public void HalfOfWhatTheFittedPartsAddCarriesIntoNextYearsCar()
    {
        Team team = CreateManagementSession().State.PlayerTeam!;
        PartSpec upgrade = CarDevelopment.SpecsFor(CarPart.Floor).First(spec => spec.Parent == CarDevelopment.BaseSpec);
        Team developed = team with
        {
            Parts = CarDevelopment.PartsOf(team)
                .Select(part => part.Part == CarPart.Floor ? part with { Spec = upgrade.Id, Condition = 40 } : part)
                .ToArray()
        };

        CarAttributes carried = CareerRules.CarriedOver(developed);

        foreach (CarAttribute attribute in CarAttributes.All)
        {
            int gain = upgrade.Deltas.TryGetValue(attribute, out int delta) ? delta : 0;
            Assert.Equal(
                Math.Clamp(team.Car.Attributes[attribute] + (int)Math.Round(gain * 0.5, MidpointRounding.ToEven), 0, 100),
                carried[attribute]);
        }
    }

    [Fact]
    public void ReleaseFeeIsHalfTheWagesLeftAcrossSeasons()
    {
        var contract = new DriverContract(Guid.NewGuid(), 100_000, SeasonsRemaining: 2);

        Assert.Equal(14, DriverContractRules.RacesLeft(contract, racesLeftThisSeason: 4));
        Assert.Equal(700_000, DriverContractRules.GetReleaseFee(contract, racesLeftThisSeason: 4));
        Assert.Equal(0, DriverContractRules.GetReleaseFee(contract with { SeasonsRemaining = 1 }, racesLeftThisSeason: 0));
    }

    [Fact]
    public void CarNumberGoesUpEachSeason()
    {
        Assert.Equal("NR-01", CarProfile.CarName("Northstar Racing"));
        Assert.Equal("NR-03", CarProfile.CarName("Northstar Racing", 3));
    }

    // ---- First deals and extensions ------------------------------------------

    [Fact]
    public void FirstDealsRunOneToThreeSeasons()
    {
        GameSession session = CreateManagementSession();

        Assert.All(
            session.State.AiTeams!.SelectMany(team => team.DriverContracts!).Concat(session.State.PlayerTeam!.DriverContracts!),
            contract => Assert.InRange(contract.SeasonsRemaining, 1, CareerRules.MaxContractSeasons));
    }

    [Fact]
    public void ExtendingAddsSeasonsAtTheMarketRateUpToTheLimit()
    {
        GameSession session = CreateManagementSession();
        Driver driver = session.State.PlayerTeam!.Drivers[0];
        DriverContract before = session.State.PlayerTeam.DriverContracts!.Single(contract => contract.DriverId == driver.Id);
        int room = CareerRules.MaxContractSeasons - before.SeasonsRemaining;

        CommandResult tooLong = session.Execute(new ExtendDriverContractCommand(driver.Id, room + 1));
        Assert.False(tooLong.Succeeded);

        if (room == 0)
        {
            Assert.Equal(0, session.GetSnapshot().Team!.DriverContracts!.Single(item => item.DriverId == driver.Id).ExtensionSalary);
            return;
        }

        CommandResult extended = session.Execute(new ExtendDriverContractCommand(driver.Id, room));

        Assert.True(extended.Succeeded);
        DriverContract after = session.State.PlayerTeam!.DriverContracts!.Single(contract => contract.DriverId == driver.Id);
        Assert.Equal(CareerRules.MaxContractSeasons, after.SeasonsRemaining);
        Assert.Equal(Math.Max(before.SalaryPerRace, DriverContractRules.SuggestedSalaryPerRace(driver.Pace)), after.SalaryPerRace);
        Assert.Contains(extended.Events, gameEvent => gameEvent is DriverContractExtendedEvent);
        Assert.Equal(0, session.GetSnapshot().Team!.DriverContracts!.Single(item => item.DriverId == driver.Id).ExtensionSalary);
    }

    // ---- The end of a season --------------------------------------------------

    [Fact]
    public void TheLastRaceBringsTheBoardsReviewAndTheBonus()
    {
        GameSession session = CreateManagementSession();
        Assert.True(session.Execute(new StartSeasonCommand(10, 20)).Succeeded);

        CommandResult lastRace = PlaySeason(session);

        SeasonReview review = session.State.Season!.Review!;
        Assert.Equal(1, review.Season);
        Assert.Equal(10, review.ConstructorsTarget);
        Assert.Equal(PlayerPosition(session), review.ConstructorsPosition);
        Assert.True(review.TargetMet);
        Assert.Equal(BoardVerdict.Pleased, review.Verdict);
        Assert.Equal(CareerRules.SponsorBonus(review.ConstructorsPosition, 10), review.SponsorBonus);
        Assert.Equal(CareerRules.NextTarget(review.ConstructorsPosition, LeagueGenerator.TeamCount), review.NextConstructorsTarget);
        Assert.Contains(
            session.State.PlayerTeam!.Finances!.Transactions,
            transaction => transaction.Amount == review.SponsorBonus && transaction.Description.StartsWith("Season bonus", StringComparison.Ordinal));
        Assert.Equal(session.State.PlayerTeam.Budget, review.Balance);
        Assert.Contains(lastRace.Events, gameEvent => gameEvent is SeasonReviewedEvent);
        Assert.Equal(review, session.GetSnapshot().Season!.Review);
        Assert.False(session.GetSnapshot().CareerOver);
    }

    [Fact]
    public void NoDriverCanBeSignedBetweenTheLastRaceAndTheNextSeason()
    {
        GameSession session = CreateManagementSession();
        Assert.True(session.Execute(new StartSeasonCommand(10, 20)).Succeeded);
        PlaySeason(session);
        Assert.True(session.Execute(new AdvancePhaseCommand(GamePhase.Management)).Succeeded);
        Driver free = session.State.AvailableDrivers!.First();

        Assert.Equal(0, session.GetSnapshot().MaximumContractSeasons);
        Assert.False(session.Execute(new SignDriverCommand(free.Id, 100_000, 1)).Succeeded);
    }

    [Fact]
    public void SettingUpTheNextSeasonRollsTheCareerOver()
    {
        GameSession session = CreateManagementSession();
        Assert.True(session.Execute(new StartSeasonCommand(10, 20)).Succeeded);
        PlaySeason(session);
        GameState before = session.State;
        SeasonReview review = before.Season!.Review!;
        Team player = before.PlayerTeam!;

        CommandResult next = session.Execute(new StartNextSeasonCommand());

        Assert.True(next.Succeeded, next.Error);
        GameState after = session.State;
        Assert.Equal(2, after.SeasonNumber);
        Assert.Null(after.Season);
        Assert.Equal(GamePhase.Management, after.Phase);

        // The finished season is archived without its replays.
        Season archived = Assert.Single(after.CareerHistory!);
        Assert.Equal(review, archived.Review);
        Assert.All(archived.Calendar, seasonEvent =>
        {
            Assert.NotNull(seasonEvent.Results);
            Assert.Null(seasonEvent.CommandHistory);
            Assert.Null(seasonEvent.Weekend);
        });

        // Deals count down; those that end free their drivers.
        foreach (DriverContract contract in player.DriverContracts!)
        {
            Driver driver = player.Drivers.Single(item => item.Id == contract.DriverId);
            if (contract.SeasonsRemaining == 1)
            {
                Assert.DoesNotContain(after.PlayerTeam!.Drivers, item => item.Id == driver.Id);
                Assert.Contains(after.AvailableDrivers!, item => item.Id == driver.Id);
            }
            else
            {
                Assert.Equal(
                    contract.SeasonsRemaining - 1,
                    after.PlayerTeam!.DriverContracts!.Single(item => item.DriverId == driver.Id).SeasonsRemaining);
            }
        }

        // The car keeps half its development and starts on new parts.
        Assert.Equal(CareerRules.CarriedOver(player), after.PlayerTeam!.Car.Attributes);
        Assert.All(CarDevelopment.PartsOf(after.PlayerTeam), part =>
            Assert.Equal((CarDevelopment.BaseSpec, 100), (part.Spec, part.Condition)));
        Assert.Empty(CarDevelopment.ProjectsOf(after.PlayerTeam));
        int refunds = CarDevelopment.ProjectsOf(player).Sum(project => project.Cost);

        // The money for the new season, and targets that follow the review.
        Assert.Equal(
            player.Budget + refunds + review.NextSeasonFunding,
            after.PlayerTeam.Budget);
        Assert.Contains(
            after.PlayerTeam.Finances!.Transactions,
            transaction => transaction.Category == "Funding" && transaction.Amount == review.NextSeasonFunding);
        Assert.All(after.PlayerTeam.Sponsors!, sponsor =>
        {
            Assert.False(sponsor.Paid);
            Assert.Equal(review.NextConstructorsTarget, sponsor.MinimumPosition);
        });

        // Rivals' cars move and the league follows them.
        Assert.All(after.AiTeams!, rival => Assert.Equal(
            CareerRules.Average(rival.Car.Attributes),
            after.League!.Teams.Single(team => team.Id == rival.Id).Strength));
        Assert.Contains(next.Events, gameEvent => gameEvent is NextSeasonPreparedEvent { SeasonNumber: 2 });
    }

    [Fact]
    public void TheSecondSeasonStartsWithTheBoardsTargetAndItsOwnCalendar()
    {
        GameSession session = CreateManagementSession();
        Assert.True(session.Execute(new StartSeasonCommand(10, 20)).Succeeded);
        PlaySeason(session);
        int[] firstSeeds = session.State.Season!.Calendar.Select(item => item.Seed).ToArray();
        SeasonReview review = session.State.Season.Review!;
        Assert.True(session.Execute(new StartNextSeasonCommand()).Succeeded);
        FillSeats(session);

        CommandResult started = session.Execute(new StartSeasonCommand());

        Assert.True(started.Succeeded, started.Error);
        Season season = session.State.Season!;
        Assert.Equal(2, season.Number);
        Assert.Equal(review.NextConstructorsTarget, season.ConstructorsTargetPosition);
        Assert.Equal(CareerRules.DriverObjective(review.NextConstructorsTarget), season.Objective.MaximumFinalPosition);
        Assert.NotEqual(firstSeeds, season.Calendar.Select(item => item.Seed).ToArray());
        Assert.All(season.ConstructorStandings, standing => Assert.Equal(0, standing.Points));
        Assert.All(session.State.AiTeams!, rival => Assert.Equal(2, rival.Drivers.Count));
        Assert.EndsWith("-02", session.GetCarProfile().CarName, StringComparison.Ordinal);

        GameSnapshot snapshot = session.GetSnapshot();
        Assert.Equal(2, snapshot.SeasonNumber);
        PastSeasonSnapshot past = Assert.Single(snapshot.History!);
        Assert.Equal(review, past.Review);
        Assert.All(past.Calendar.Rows, row => Assert.Equal(CalendarStatus.Done, row.Status));
    }

    [Fact]
    public void MissingTheTargetTwiceInARowEndsTheCareer()
    {
        GameSession session = CreateManagementSession();
        Assert.True(session.Execute(new StartSeasonCommand(1, 1)).Succeeded);
        PlaySeason(session);
        Assert.Equal(BoardVerdict.Warning, session.State.Season!.Review!.Verdict);
        Assert.Equal(0, session.State.Season.Review.SponsorBonus);
        Assert.True(session.Execute(new StartNextSeasonCommand()).Succeeded);
        FillSeats(session);
        Assert.True(session.Execute(new StartSeasonCommand(1, 1)).Succeeded);

        PlaySeason(session);

        SeasonReview review = session.State.Season!.Review!;
        Assert.Equal(BoardVerdict.Sacked, review.Verdict);
        Assert.True(session.GetSnapshot().CareerOver);
        Assert.False(session.Execute(new StartNextSeasonCommand()).Succeeded);
        Driver driver = session.State.PlayerTeam!.Drivers[0];
        Assert.False(session.Execute(new ExtendDriverContractCommand(driver.Id, 1)).Succeeded);
    }

    [Fact]
    public void EndingASeasonWithNoMoneyEndsTheCareer()
    {
        GameSession session = CreateManagementSession();
        Assert.True(session.Execute(new StartSeasonCommand(1, 1)).Succeeded);
        PlaySeason(session, stopBeforeLastRace: true);
        string path = SaveAndEdit(session.State, json =>
        {
            json["PlayerTeam"]!["Budget"] = -10_000_000;
            json["PlayerTeam"]!["Finances"]!["Balance"] = -10_000_000;
        });
        GameSession broke = GameStore.Restore(path, Pools());

        Assert.True(broke.Execute(new CompleteCurrentSeasonRaceCommand()).Succeeded);

        Assert.Equal(BoardVerdict.Bankrupt, broke.State.Season!.Review!.Verdict);
        Assert.True(broke.GetSnapshot().CareerOver);
        Assert.False(broke.Execute(new StartNextSeasonCommand()).Succeeded);
    }

    // ---- Saves and determinism -----------------------------------------------

    [Fact]
    public void ACareerOverTwoSeasonsIsDeterministic()
    {
        static string Play()
        {
            GameSession session = CreateManagementSession();
            Assert.True(session.Execute(new StartSeasonCommand()).Succeeded);
            PlaySeason(session);
            Assert.True(session.Execute(new StartNextSeasonCommand()).Succeeded);
            FillSeats(session);
            Assert.True(session.Execute(new StartSeasonCommand()).Succeeded);
            Assert.True(session.Execute(new CompleteCurrentSeasonRaceCommand()).Succeeded);
            return GameStore.Serialize(session.State);
        }

        Assert.Equal(Play(), Play());
    }

    [Fact]
    public void TheCareerHistorySurvivesSaveAndLoad()
    {
        GameSession session = CreateManagementSession();
        Assert.True(session.Execute(new StartSeasonCommand(10, 20)).Succeeded);
        PlaySeason(session);
        Assert.True(session.Execute(new StartNextSeasonCommand()).Succeeded);
        string path = SaveAndEdit(session.State, _ => { });

        GameSession loaded = GameStore.Restore(path, Pools());

        static string Career(GameState state) => System.Text.Json.JsonSerializer.Serialize(new
        {
            state.SeasonNumber,
            state.CareerHistory,
            state.PlayerTeam!.DriverContracts,
            state.PlayerTeam.Car,
            state.PlayerTeam.Sponsors,
            state.League
        });
        Assert.Equal(Career(session.State), Career(loaded.State));
        Assert.Equal(2, loaded.GetSnapshot().SeasonNumber);
        Assert.Equal(session.GetSnapshot().History!.Single().Review, loaded.GetSnapshot().History!.Single().Review);
    }

    [Fact]
    public void AVersionTwoSaveMadeAfterTheLastRaceIsReviewedWhenItLoads()
    {
        GameSession session = CreateManagementSession();
        Assert.True(session.Execute(new StartSeasonCommand(1, 1)).Succeeded);
        PlaySeason(session);
        string path = SaveAndEdit(session.State, json =>
        {
            MakeVersionTwo(json);
            json["Season"]!.AsObject().Remove("Review");
        });

        GameSession loaded = GameStore.Restore(path, Pools());

        Assert.NotNull(loaded.State.Season!.Review);
        Assert.Equal(session.State.Season!.Review, loaded.State.Season.Review);
        Assert.True(loaded.Execute(new StartNextSeasonCommand()).Succeeded);
    }

    [Fact]
    public void VersionTwoDriverDealsRunToTheEndOfTheSeason()
    {
        GameSession session = CreateManagementSession();
        Assert.True(session.Execute(new StartSeasonCommand()).Succeeded);
        int staffRaces = session.State.PlayerTeam!.Staff.First().RacesRemaining;
        string path = SaveAndEdit(session.State, json =>
        {
            MakeVersionTwo(json);
            json["PlayerTeam"]!["DriverContracts"]![0]!["RacesRemaining"] = 4;
        });

        GameSession loaded = GameStore.Restore(path, Pools());

        Assert.Equal(SaveMigrations.CurrentVersion, loaded.State.SaveVersion);
        Assert.Equal(1, loaded.State.SeasonNumber);
        Assert.Null(loaded.State.CareerHistory);
        Assert.All(
            loaded.State.AiTeams!.SelectMany(team => team.DriverContracts!).Concat(loaded.State.PlayerTeam!.DriverContracts!),
            contract => Assert.Equal(1, contract.SeasonsRemaining));
        Assert.Equal(staffRaces, loaded.State.PlayerTeam.Staff.First().RacesRemaining);
        Assert.Equal(1, loaded.State.Season!.Number);
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    // ---- Helpers --------------------------------------------------------------

    /// <summary>Runs the season's races to the end, or to the start of the last one.</summary>
    private static CommandResult PlaySeason(GameSession session, bool stopBeforeLastRace = false)
    {
        while (true)
        {
            Season season = session.State.Season!;
            if (stopBeforeLastRace && season.CurrentEventIndex == season.Calendar.Count - 1)
            {
                return new CommandResult(true, null, Array.Empty<GameEvent>());
            }

            CommandResult race = session.Execute(new CompleteCurrentSeasonRaceCommand());
            Assert.True(race.Succeeded, race.Error);
            if (session.State.Season!.Outcome != SeasonOutcome.InProgress)
            {
                return race;
            }

            CommandResult advance = session.Execute(new AdvanceToNextSeasonEventCommand());
            Assert.True(advance.Succeeded, advance.Error);
        }
    }

    /// <summary>Signs the best free agents into empty seats, for one season.</summary>
    private static void FillSeats(GameSession session)
    {
        while (session.State.PlayerTeam!.Drivers.Count < 2)
        {
            Driver free = session.State.AvailableDrivers!
                .OrderByDescending(driver => driver.Pace)
                .ThenBy(driver => driver.Name, StringComparer.Ordinal)
                .First();
            CommandResult signed = session.Execute(new SignDriverCommand(
                free.Id,
                DriverContractRules.SuggestedSalaryPerRace(free.Pace),
                1));
            Assert.True(signed.Succeeded, signed.Error);
        }
    }

    private static int PlayerPosition(GameSession session) =>
        1 + session.State.Season!.ConstructorStandings
            .OrderByDescending(standing => standing.Points)
            .ThenByDescending(standing => standing.Wins)
            .ThenBy(standing => standing.TeamName, StringComparer.Ordinal)
            .TakeWhile(standing => standing.TeamName != session.State.PlayerTeam!.Name)
            .Count();

    private string SaveAndEdit(GameState state, Action<JsonObject> edit)
    {
        Directory.CreateDirectory(_directory);
        string path = Path.Combine(_directory, Guid.NewGuid().ToString("N") + ".json");
        GameStore.Save(path, state);
        JsonObject json = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
        edit(json);
        File.WriteAllText(path, json.ToJsonString());
        return path;
    }

    /// <summary>Puts a save back in the version 2 shape: driver deals in races, no season number or history.</summary>
    private static void MakeVersionTwo(JsonObject json)
    {
        json["SaveVersion"] = 2;
        json.Remove("SeasonNumber");
        json.Remove("CareerHistory");
        if (json["Season"] is JsonObject season)
        {
            season.Remove("Number");
        }

        IEnumerable<JsonNode?> teams = new[] { json["PlayerTeam"] }
            .Concat(json["AiTeams"]?.AsArray() ?? new JsonArray());
        foreach (JsonObject team in teams.OfType<JsonObject>())
        {
            foreach (JsonObject contract in (team["DriverContracts"]?.AsArray() ?? new JsonArray()).OfType<JsonObject>())
            {
                contract.Remove("SeasonsRemaining");
                contract["RacesRemaining"] = 6;
            }
        }
    }

    private static GameSession CreateManagementSession()
    {
        GameSession session = GameSession.Create(2026, Pools());
        Assert.True(session.Execute(new CreateTeamCommand("Northstar")).Succeeded);
        Assert.True(session.Execute(new AdvancePhaseCommand(GamePhase.Management)).Succeeded);
        return session;
    }

    private static NamePools Pools()
    {
        return new NamePools(
            Enumerable.Range(1, 12).Select(index => $"Team {index}").ToArray(),
            Enumerable.Range(1, 40).Select(index => $"Driver {index}").ToArray(),
            Enumerable.Range(1, 4).Select(index => $"Staff {index}").ToArray());
    }
}
