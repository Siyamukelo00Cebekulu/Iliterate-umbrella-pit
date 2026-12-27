using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Cli.Screens;
using PaddockMaster.Cli.Title;
using PaddockMaster.Core;
using Spectre.Console.Testing;

namespace PaddockMaster.Tests;

public sealed class StaffTests
{
    // ---- Rules -----------------------------------------------------------

    [Fact]
    public void EveryRoleMovesItsOwnNumbers()
    {
        StaffEffects average = StaffRules.EffectsOf(TeamWith(60));

        StaffEffects With(string role, int rating) => StaffRules.EffectsOf(TeamWith(60, (role, rating)));

        Assert.True(With(StaffRules.TechnicalDirector, 90).ProjectOdds > average.ProjectOdds);
        Assert.True(With(StaffRules.TechnicalDirector, 90).FasterBuilds);
        Assert.True(With(StaffRules.ChiefAerodynamicist, 90).AeroOdds > average.AeroOdds);
        Assert.True(With(StaffRules.PitCrewChief, 90).PitStopDelta < average.PitStopDelta);
        Assert.True(With(StaffRules.PitCrewChief, 40).PitErrorPerMille > average.PitErrorPerMille);
        Assert.True(With(StaffRules.TyrePerformance, 90).TyreWearScale < average.TyreWearScale);
        Assert.True(With(StaffRules.SportingDirector, 40).PenaltyPerMille > average.PenaltyPerMille);
        Assert.True(With(StaffRules.ChiefMechanic, 90).PartWearScale < average.PartWearScale);
        Assert.True(With(StaffRules.ChiefMechanic, 90).FailureRiskScale < average.FailureRiskScale);
        Assert.True(With(StaffRules.TeamOperations, 90).OperationsCostScale < average.OperationsCostScale);
        Assert.Equal(90, With(StaffRules.HeadOfStrategy, 90).Strategy);
    }

    [Fact]
    public void RaceEngineersAddPaceToTheirOwnCar()
    {
        Team team = TeamWith(60);
        team = team with
        {
            Staff = team.Staff
                .Select(member => member.Role == StaffRules.RaceEngineer && member.Seat == 2 ? member with { Rating = 90 } : member)
                .ToArray()
        };

        Assert.Equal(0, StaffRules.PaceBonus(team, 1));
        Assert.Equal(3, StaffRules.PaceBonus(team, 2));
    }

    [Fact]
    public void DepartmentHeadsChangeTheOddsOfTheirOwnParts()
    {
        Team team = TeamWith(60, (StaffRules.ChiefAerodynamicist, 90));

        Assert.True(StaffRules.ProjectOddsFor(team, CarPart.FrontWing) > StaffRules.ProjectOddsFor(team, CarPart.PowerUnit));
    }

    [Fact]
    public void EffectTextIsTheSameWhateverTheMachineCulture()
    {
        System.Globalization.CultureInfo original = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("de-DE");
            Assert.Contains("Pit stops -0.8s", StaffRules.Describe(StaffRules.PitCrewChief, 80));
            Assert.Contains("Slow stop chance 4%", StaffRules.Describe(StaffRules.PitCrewChief, 65));
            Assert.Contains("Slow stop chance 0.4%", StaffRules.Describe(StaffRules.PitCrewChief, 74));
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = original;
        }
    }

    [Fact]
    public void WagesAreTheSumOfSalaries()
    {
        Team team = TeamWith(70);

        Assert.Equal(team.Staff.Sum(member => member.SalaryPerRace), StaffRules.Wages(team));
        Assert.Equal(StaffRules.Seats.Count * StaffRules.SalaryFor(70), StaffRules.Wages(team));
    }

    [Fact]
    public void AnAiTeamFillsAnEmptySeatFromTheMarket()
    {
        Team team = TeamWith(60);
        team = team with { Budget = 5_000_000, Staff = team.Staff.Where(member => member.Role != StaffRules.PitCrewChief).ToArray() };
        IReadOnlyList<Staff> market = StaffRules.RefreshMarket(null, 7, 0, 60);

        (Team filled, IReadOnlyList<Staff> left, IReadOnlyList<Staff> hired) = StaffRules.FillVacancies(team, market);

        Staff signed = Assert.Single(hired);
        Assert.Equal(StaffRules.PitCrewChief, signed.Role);
        Assert.Equal(StaffRules.Seats.Count, filled.Staff.Count);
        Assert.DoesNotContain(left, member => member.Id == signed.Id);
        Assert.Equal(
            market.Where(member => member.Role == StaffRules.PitCrewChief).Max(member => member.Rating),
            signed.Rating);
    }

    // ---- Race ------------------------------------------------------------

    [Fact]
    public void AQuickPitCrewSavesTimeInTheRace()
    {
        double Time(double delta) => RaceTime(entry => entry with { PitStopDelta = delta }, out _);

        Assert.Equal(2.4, Time(1.2) - Time(-1.2), 1);
    }

    [Fact]
    public void PitMishapsAndPenaltiesShowUpAsEventsOnlyWhenTheCrewIsWeak()
    {
        RaceTime(entry => entry with { PitErrorPerMille = 1000, PenaltyPerMille = 1000 }, out IReadOnlyList<RaceEvent> weak);
        RaceTime(entry => entry, out IReadOnlyList<RaceEvent> clean);

        Assert.Contains(weak.OfType<PitStopIssueEvent>(), issue => issue.TeamName == "Team 1" && issue.Description.StartsWith("Slow stop"));
        Assert.Contains(weak.OfType<PitStopIssueEvent>(), issue => issue.TeamName == "Team 1" && issue.SecondsLost == 5);
        Assert.Empty(clean.OfType<PitStopIssueEvent>());
    }

    // ---- Session ---------------------------------------------------------

    [Fact]
    public void ANewTeamHasEverySeatFilledAndAMarketToShopIn()
    {
        GameSession session = CreateManagementSession();
        GameSnapshot snapshot = session.GetSnapshot();

        Assert.Equal(StaffRules.Seats.Count, session.State.PlayerTeam!.Staff.Count);
        Assert.All(session.State.AiTeams!, team => Assert.Equal(StaffRules.Seats.Count, team.Staff.Count));
        Assert.All(StaffRules.Roles, role => Assert.Contains(snapshot.StaffMarket!, candidate => candidate.Role == role.Name && candidate.TeamName is null));
        Assert.Contains(snapshot.StaffMarket!, candidate => candidate.TeamName is not null && candidate.ReleaseFee > 0);
    }

    [Fact]
    public void AnOldSaveWithTwoStaffGetsThirteenSeats()
    {
        GameSession session = CreateManagementSession();
        Team old = session.State.PlayerTeam! with
        {
            Staff = new[]
            {
                new Staff(Guid.NewGuid(), "Ana Chief", "Chief Engineer", 72),
                new Staff(Guid.NewGuid(), "Ben Calls", "Race Strategist", 66)
            }
        };

        GameSession restored = Restore(session.State with { PlayerTeam = old, StaffMarket = null });
        Team team = restored.State.PlayerTeam!;

        Assert.Equal(StaffRules.Seats.Count, team.Staff.Count);
        Assert.Equal("Ana Chief", StaffRules.Holder(team, StaffRules.TechnicalDirector)!.Name);
        Assert.Equal(66, StaffRules.RatingOf(team, StaffRules.HeadOfStrategy));
        Assert.All(team.Staff, member => Assert.True(member.SalaryPerRace > 0 && member.RacesRemaining > 0));
        Assert.NotEmpty(restored.State.StaffMarket!);
    }

    [Fact]
    public void HiringAFreeAgentPaysTheOutgoingHolderAndSendsThemToTheMarket()
    {
        GameSession session = CreateManagementSession();
        Staff outgoing = StaffRules.Holder(session.State.PlayerTeam!, StaffRules.PitCrewChief)!;
        StaffCandidateSnapshot candidate = session.GetSnapshot().StaffMarket!
            .First(item => item.Role == StaffRules.PitCrewChief && item.TeamName is null);
        int budget = session.State.PlayerTeam!.Budget;

        CommandResult result = session.Execute(new HireStaffCommand(candidate.Id));

        Assert.True(result.Succeeded, result.Error);
        Team team = session.State.PlayerTeam!;
        Staff signed = StaffRules.Holder(team, StaffRules.PitCrewChief)!;
        Assert.Equal(candidate.Id, signed.Id);
        Assert.Equal(candidate.AskingSalary, signed.SalaryPerRace);
        Assert.Equal(StaffRules.ContractRaces, signed.RacesRemaining);
        Assert.Equal(budget - StaffRules.Severance(outgoing), team.Budget);
        Assert.Contains(session.State.StaffMarket!, member => member.Id == outgoing.Id);
        Assert.DoesNotContain(session.State.StaffMarket!, member => member.Id == candidate.Id);
        string role = StaffRules.Role(StaffRules.PitCrewChief).Short.ToLowerInvariant();
        Assert.Equal($"{candidate.Name} joins {team.Name} as {role}", session.State.News![^1].Text);
    }

    [Fact]
    public void PoachingPaysTheRivalWhoFillTheSeatAgain()
    {
        GameSession session = CreateManagementSession();
        StaffCandidateSnapshot candidate = session.GetSnapshot().StaffMarket!
            .First(item => item.Role == StaffRules.ChiefMechanic && item.TeamName is not null);
        Team rival = session.State.AiTeams!.Single(team => team.Name == candidate.TeamName);
        Staff outgoing = StaffRules.Holder(session.State.PlayerTeam!, StaffRules.ChiefMechanic)!;
        int budget = session.State.PlayerTeam!.Budget;

        CommandResult result = session.Execute(new HireStaffCommand(candidate.Id));

        Assert.True(result.Succeeded, result.Error);
        Assert.Equal(budget - candidate.ReleaseFee - StaffRules.Severance(outgoing), session.State.PlayerTeam!.Budget);
        Team after = session.State.AiTeams!.Single(team => team.Id == rival.Id);
        Assert.DoesNotContain(after.Staff, member => member.Id == candidate.Id);
        Assert.NotNull(StaffRules.Holder(after, StaffRules.ChiefMechanic));
        Assert.Equal(rival.Budget + candidate.ReleaseFee, after.Budget);
        string role = StaffRules.Role(StaffRules.ChiefMechanic).Short.ToLowerInvariant();
        Assert.Equal(
            $"{candidate.Name} leaves {rival.Name} to join {session.State.PlayerTeam!.Name} as {role}",
            session.State.News![^1].Text);
    }

    [Fact]
    public void ReleasingSomeonePaysSeveranceAndLeavesTheSeatEmpty()
    {
        GameSession session = CreateManagementSession();
        Staff member = StaffRules.Holder(session.State.PlayerTeam!, StaffRules.TyrePerformance)!;
        int budget = session.State.PlayerTeam!.Budget;

        Assert.True(session.Execute(new FireStaffCommand(member.Id)).Succeeded);

        Team team = session.State.PlayerTeam!;
        Assert.Equal(budget - StaffRules.Severance(member), team.Budget);
        Assert.Null(StaffRules.Holder(team, StaffRules.TyrePerformance));
        Assert.Equal(StaffRules.VacantRating, StaffRules.RatingOf(team, StaffRules.TyrePerformance));
    }

    [Fact]
    public void ASeatLeftEmptyIsStillEmptyAfterLoading()
    {
        GameSession session = CreateManagementSession();
        Staff member = StaffRules.Holder(session.State.PlayerTeam!, StaffRules.TyrePerformance)!;
        Assert.True(session.Execute(new FireStaffCommand(member.Id)).Succeeded);
        Team before = session.State.PlayerTeam!;

        GameSession restored = Restore(session.State);
        Team team = restored.State.PlayerTeam!;

        Assert.Null(StaffRules.Holder(team, StaffRules.TyrePerformance));
        Assert.Equal(before.Staff.Select(item => item.Id), team.Staff.Select(item => item.Id));
        Assert.Equal(before.Budget, team.Budget);
        Assert.Equal(session.State.StaffMarket!.Select(item => item.Id), restored.State.StaffMarket!.Select(item => item.Id));
        Assert.Null(StaffRules.Holder(restored.CreateRehearsal().State.PlayerTeam!, StaffRules.TyrePerformance));
    }

    [Fact]
    public void ARivalsEmptySeatIsStillEmptyAfterLoading()
    {
        GameSession session = CreateManagementSession();
        Team rival = session.State.AiTeams![0];
        Team shortHanded = rival with { Staff = rival.Staff.Where(item => item.Role != StaffRules.PitCrewChief).ToArray() };
        Team[] rivals = session.State.AiTeams!.Select(item => item.Id == rival.Id ? shortHanded : item).ToArray();

        GameSession restored = Restore(session.State with { AiTeams = rivals });

        Team team = restored.State.AiTeams!.Single(item => item.Id == rival.Id);
        Assert.Null(StaffRules.Holder(team, StaffRules.PitCrewChief));
        Assert.Equal(StaffRules.Seats.Count - 1, team.Staff.Count);
    }

    [Fact]
    public void MatchingAnOfferKeepsThemOnTheNewSalary()
    {
        (GameSession session, Staff target, StaffOffer offer) = SessionWithOffer();

        Assert.True(session.Execute(new AnswerStaffOfferCommand(true)).Succeeded);

        Staff kept = session.State.PlayerTeam!.Staff.Single(member => member.Id == target.Id);
        Assert.Equal(offer.SalaryPerRace, kept.SalaryPerRace);
        Assert.Null(session.State.StaffOffer);
    }

    [Fact]
    public void LettingThemGoBringsInTheReleaseFeeAndTheRivalTakesThem()
    {
        (GameSession session, Staff target, StaffOffer offer) = SessionWithOffer();
        int budget = session.State.PlayerTeam!.Budget;

        Assert.True(session.Execute(new AnswerStaffOfferCommand(false)).Succeeded);

        Assert.DoesNotContain(session.State.PlayerTeam!.Staff, member => member.Id == target.Id);
        Assert.Equal(budget + StaffRules.ReleaseFee(target), session.State.PlayerTeam!.Budget);
        Team rival = session.State.AiTeams!.Single(team => team.Id == offer.TeamId);
        Assert.Contains(rival.Staff, member => member.Id == target.Id && member.SalaryPerRace == offer.SalaryPerRace);
        Assert.Equal(StaffRules.Seats.Count, rival.Staff.Count);
    }

    [Fact]
    public void AnOfferLeftUnansweredIsTakenAfterTheNextRace()
    {
        GameSession session = CreateManagementSession();
        Assert.True(session.Execute(new StartSeasonCommand(8, 8)).Succeeded);
        (session, Staff target, _) = SessionWithOffer(session);

        Assert.True(session.Execute(new CompleteCurrentSeasonRaceCommand()).Succeeded);

        Assert.DoesNotContain(session.State.PlayerTeam!.Staff, member => member.Id == target.Id);
        Assert.Contains(session.State.News!, item => item.Text.Contains($"{target.Name} leaves for"));
    }

    // ---- Screens ---------------------------------------------------------

    [Fact]
    public void TheStaffScreenFitsAndShowsEveryDepartment()
    {
        GameSession session = CreateManagementSession();

        string[] frame = Render(session, (renderer, width) => renderer.Roster(session.GetSnapshot(), 4, width), "Staff");

        AssertFits(frame);
        string text = string.Join('\n', frame);
        Assert.Contains($"STAFF · {StaffRules.Seats.Count} OF {StaffRules.Seats.Count} SEATS FILLED", text);
        Assert.Contains("TECHNICAL", text);
        Assert.Contains("RACE OPERATIONS", text);
        Assert.Contains("SPORTING", text);
        Assert.Contains("MANAGEMENT", text);
        Assert.Contains("RACE ENGINEER 1", text);
        Assert.Contains("EFFECTS", text);
        Assert.Contains("▀▀▀▀", text);
    }

    [Fact]
    public void AnOfferAndAnEmptySeatShowOnTheStaffScreen()
    {
        (GameSession session, Staff target, StaffOffer offer) = SessionWithOffer();
        Staff gone = StaffRules.Holder(session.State.PlayerTeam!, StaffRules.SportingDirector)!;
        if (gone.Id == target.Id)
        {
            gone = StaffRules.Holder(session.State.PlayerTeam!, StaffRules.TeamOperations)!;
        }

        Assert.True(session.Execute(new FireStaffCommand(gone.Id)).Succeeded);
        int seat = StaffRules.SeatIndex(target.Role, target.Seat);

        string text = string.Join('\n', Render(session, (renderer, width) => renderer.Roster(session.GetSnapshot(), seat, width), "Staff"));

        Assert.Contains($"{offer.TeamName.ToUpperInvariant()} OFFER", text);
        Assert.Contains("vacant", text);
        Assert.Contains($"{offer.TeamName} want {target.Name}", StaffRenderer.Advice(session.GetSnapshot()));
        Assert.Contains($"{offer.TeamName} want {target.Name}", HomeRenderer.Advice(session.GetSnapshot()));
    }

    [Fact]
    public void TheMarketFitsAndShowsFreeAgentsAndPoachTargets()
    {
        GameSession session = CreateManagementSession();
        int role = StaffRules.Roles.ToList().FindIndex(item => item.Name == StaffRules.PitCrewChief);
        int poach = StaffRenderer.Candidates(session.GetSnapshot(), role).ToList().FindIndex(item => item.TeamName is not null);

        string[] frame = Render(session, (renderer, width) => renderer.Market(session.GetSnapshot(), role, poach, 0, width), "Staff market");

        AssertFits(frame);
        string text = string.Join('\n', frame);
        Assert.Contains("PIT CREW CHIEF", text);
        Assert.Contains("NOW AT", text);
        Assert.Contains("free agent", text);
        Assert.Contains("POACH", text);
        Assert.Contains("Replaces", text);
        Assert.Contains("release fee", text);
    }

    [Fact]
    public void TheMarketMarksStaffYouLetGoAsNoTalks()
    {
        GameSession session = CreateManagementSession();
        Staff fired = StaffRules.Holder(session.State.PlayerTeam!, StaffRules.PitCrewChief)!;
        Assert.True(session.Execute(new FireStaffCommand(fired.Id)).Succeeded);
        int role = StaffRules.Roles.ToList().FindIndex(item => item.Name == StaffRules.PitCrewChief);
        int index = StaffRenderer.Candidates(session.GetSnapshot(), role).ToList().FindIndex(item => item.Id == fired.Id);

        string[] frame = Render(session, (renderer, width) => renderer.Market(session.GetSnapshot(), role, index, 0, width), "Staff market");

        AssertFits(frame);
        string text = string.Join('\n', frame);
        Assert.Contains(TalksText.NoTalks, text);
        Assert.Contains("Let go: back in 5 races", text);
    }

    [Fact]
    public void TheStaffMarketIsOnTheTeamMenu()
    {
        GameSession session = CreateManagementSession();

        List<MenuItem> items = HomeMenu.Build(session);

        Assert.Contains(items, item => item.Label == "Staff market" && item.Group == "TEAM");
    }

    [Fact]
    public void APortraitIsTheSameForTheSameNameAndDiffersBetweenPeople()
    {
        Assert.Equal(Faces.Text("Lena Silva"), Faces.Text("Lena Silva"));
        Assert.All(Faces.Text("Lena Silva"), line => Assert.Equal(12, line.Length));
        string[] names = { "Lena Silva", "Bruno Mensah", "Yuki Castillo", "Zanele Ncube", "Diego Holm" };
        Assert.True(names.Select(name => string.Join('|', Faces.Text(name))).Distinct().Count() > 1);
    }

    [Fact]
    public void PixelPortraitsUseTheFourAmbersAndDifferBetweenPeople()
    {
        string[] names =
        {
            "Lena Silva", "Bruno Mensah", "Yuki Castillo", "Zanele Ncube", "Diego Holm",
            "Ingrid Haas", "Ravi Sato", "Greta Lund", "Tomas Kruger", "Sofia Varga"
        };

        var faces = new HashSet<string>();
        foreach (string name in names)
        {
            int[,] pixels = Faces.Pixels(name, 40);
            Assert.Equal(Faces.Size, pixels.GetLength(0));
            Assert.All(pixels.Cast<int>(), tone => Assert.InRange(tone, 0, 4));
            Assert.Equal(pixels, Faces.Pixels(name, 40));
            faces.Add(string.Join(',', pixels.Cast<int>()));

            IReadOnlyList<string> lines = Faces.Markup(name, 40);
            Assert.Equal(Faces.Rows, lines.Count);
            Assert.All(lines, line => Assert.Equal(Faces.Size, Spectre.Console.Markup.Remove(line).Length));
        }

        Assert.Equal(names.Length, faces.Count);
    }

    [Fact]
    public void APlainTerminalKeepsTheTextPortrait()
    {
        GameSession session = CreateManagementSession();
        var renderer = new StaffRenderer(new Theme(noColor: true));

        string text = string.Join('\n', renderer.Roster(session.GetSnapshot(), 0, 76));

        Assert.DoesNotContain("▀", text);
        Assert.All(text.Split('\n'), line => Assert.InRange(Spectre.Console.Markup.Remove(line).Length, 0, 76));
        Assert.Contains(Faces.Text(StaffRules.Holder(session.State.PlayerTeam!, StaffRules.TechnicalDirector)!.Name)[2], text);
    }

    // ---- Helpers ---------------------------------------------------------

    private static Team TeamWith(int rating, params (string Role, int Rating)[] overrides)
    {
        Staff[] staff = StaffRules.Seats
            .Select(seat => new Staff(
                Guid.NewGuid(),
                $"{seat.Role} {seat.Seat}",
                seat.Role,
                overrides.FirstOrDefault(item => item.Role == seat.Role).Rating is int custom and > 0 ? custom : rating,
                Seat: seat.Seat,
                SalaryPerRace: StaffRules.SalaryFor(rating),
                RacesRemaining: 5))
            .ToArray();
        return new Team(Guid.NewGuid(), "Test", 1_000_000, Array.Empty<Driver>(), staff, Car.FromLegacy(60, 60, 60), Array.Empty<Facility>());
    }

    private static double RaceTime(Func<RaceEntry, RaceEntry> player, out IReadOnlyList<RaceEvent> events)
    {
        RaceEntry[] grid = Enumerable.Range(1, 20)
            .Select(index => new RaceEntry($"Team {index}", 70, 70, 100, 70, DriverName: $"Driver {index}"))
            .ToArray();
        // Team 1 is far quicker so it runs in clean air and traffic does not blur the numbers.
        grid[0] = player(grid[0] with { Power = 95, Aero = 95, DriverPace = 95 });
        var race = new RaceSimulation(grid, 40, 11);
        race.QueueCommand(new PitCommand(TyreCompound.Hard, "Team 1", "Driver 1"), 20 * RaceSimulation.SectorsPerLap);
        race.RunToEnd();
        events = race.Events;
        return race.GetResults().Single(result => result.TeamName == "Team 1").TotalTime;
    }

    private static (GameSession Session, Staff Target, StaffOffer Offer) SessionWithOffer(GameSession? session = null)
    {
        session ??= CreateManagementSession();
        Staff target = session.State.PlayerTeam!.Staff.OrderByDescending(member => member.Rating).First();
        Team rival = session.State.AiTeams![0];
        var offer = new StaffOffer(target.Id, rival.Id, rival.Name, target.SalaryPerRace * 3 / 2, 0);
        GameSession restored = Restore(session.State with { StaffOffer = offer });
        return (restored, target, offer);
    }

    private static GameSession CreateManagementSession()
    {
        GameSession session = GameSession.Create(2026, Pools());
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
        string path = Path.Combine(Path.GetTempPath(), $"paddock-staff-{Guid.NewGuid():N}.json");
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

    private static void AssertFits(string[] frame)
    {
        Assert.Equal(23, frame.Length);
        Assert.All(frame, line => Assert.Equal(80, line.Length));
    }

    private static string[] Render(GameSession session, Func<StaffRenderer, int, IReadOnlyList<string>> body, string title)
    {
        var console = new TestConsole().Width(80).Height(24);
        ManagementScreen screen = new(
            console,
            new KeyQueue(new[] { new ConsoleKeyInfo('\0', ConsoleKey.Escape, false, false, false) }),
            new Theme(),
            session.GetSnapshot,
            animate: false,
            sleep: _ => { });
        var renderer = new StaffRenderer(new Theme());
        screen.Browse(title, StaffRenderer.SeatCount, 0, (_, width) => body(renderer, width), StaffRenderer.RosterHints);
        string output = console.Output.Replace("\r", string.Empty);
        int start = output.LastIndexOf('╔');
        int end = output.IndexOf('╝', start);
        string[] frame = output[start..(end + 1)].Split('\n');
        return frame;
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
