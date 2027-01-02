using System.Text.Json.Nodes;
using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Cli.Screens;
using PaddockMaster.Cli.Title;
using PaddockMaster.Core;
using Spectre.Console.Testing;

namespace PaddockMaster.Tests;

/// <summary>The inbox: who writes and when, reading, answering, and the screen that shows it.</summary>
public sealed class InboxTests
{
    // ---- Receiving -------------------------------------------------------

    [Fact]
    public void ANewCareerStartsWithUnreadEmailsFromTheSponsorAndTheBoard()
    {
        GameSession session = CreateTeam();

        IReadOnlyList<MailSnapshot> mails = session.GetSnapshot().Mail!;
        Assert.Equal(new[] { MailKind.Board, MailKind.Sponsor }, mails.Select(mail => mail.Kind));
        Assert.Contains("P6", mails[0].Body);
        Assert.Contains("750k", mails[1].Body);
        Assert.All(mails, mail => Assert.False(mail.Read));
        Assert.Equal(2, session.GetSnapshot().UnreadMail);
        Assert.Equal(2, session.Events.OfType<MailReceivedEvent>().Count());
    }

    [Fact]
    public void EveryRaceBringsItsResult()
    {
        GameSession session = CreateSeason();
        Run(session, new CompleteCurrentSeasonRaceCommand());

        Season season = session.State.Season!;
        Mail mail = Assert.Single(session.State.Mail!, item => item.Kind == MailKind.Race);
        ChampionshipStanding standing = season.ConstructorStandings.Single(item => item.TeamName == "Northstar");
        Assert.Equal(1, mail.Round);
        Assert.Equal(Holder(session, StaffRules.SportingDirector).Name, mail.From);
        foreach (RaceResult result in season.Calendar[0].Results!.Where(result => result.TeamName == "Northstar"))
        {
            string finish = result.Status == "Retired" ? "DNF" : $"P{result.Position}";
            Assert.Contains(finish, mail.Subject);
            Assert.Contains(result.DriverName!, mail.Body);
        }

        Assert.Contains($"with {standing.Points} point", mail.Body);
    }

    [Fact]
    public void AnEmptySeatNeverStopsAnEmail()
    {
        GameSession session = CreateSeason();
        Run(session, new FireStaffCommand(Holder(session, StaffRules.SportingDirector).Id));
        Run(session, new CompleteCurrentSeasonRaceCommand());

        Assert.Equal("Team office", session.State.Mail!.Single(mail => mail.Kind == MailKind.Race).From);
    }

    [Fact]
    public void ADriverWhoseContractEndsAsksWithFourRacesLeftAndTheEmailClosesWhenTheyExtend()
    {
        GameSession session = CreateSeason();
        Driver driver = session.State.PlayerTeam!.Drivers[0];
        session = Restore(session.State with
        {
            PlayerTeam = session.State.PlayerTeam with
            {
                DriverContracts = session.State.PlayerTeam.DriverContracts!
                    .Select(contract => contract with { SeasonsRemaining = contract.DriverId == driver.Id ? 1 : 3 })
                    .ToArray()
            }
        });
        PlayRaces(session, 5);
        Assert.DoesNotContain(session.State.Mail!, mail => mail.Kind == MailKind.Driver);
        PlayRaces(session, 1);

        MailSnapshot asked = Assert.Single(session.GetSnapshot().Mail!, mail => mail.Kind == MailKind.Driver);
        Assert.Equal(driver.Name, asked.From);
        Assert.True(asked.NeedsReply);

        Run(session, new ExtendDriverContractCommand(driver.Id, 1));
        MailSnapshot closed = session.GetSnapshot().Mail!.Single(mail => mail.Id == asked.Id);
        Assert.False(closed.NeedsReply);
        Assert.Contains("end of season 2", closed.Outcome);
    }

    [Fact]
    public void TheBoardWritesAfterTheSeasonAndBeforeTheNext()
    {
        GameSession session = CreateSeason();
        PlayRaces(session, SeasonCalendar.Circuits.Count);

        SeasonReview review = session.State.Season!.Review!;
        Mail verdict = session.State.Mail!.Last(mail => mail.Kind == MailKind.Board);
        Assert.Contains($"P{review.ConstructorsPosition}", verdict.Body);
        Assert.Contains($"P{review.ConstructorsTarget}", verdict.Body);

        Run(session, new StartNextSeasonCommand());
        Mail target = session.State.Mail!.Last();
        Assert.Equal((MailKind.Board, 2, 0), (target.Kind, target.Season, target.Round));
        Assert.Contains($"P{review.NextConstructorsTarget}", target.Body);
        Assert.Equal(verdict.From, target.From);
    }

    // ---- Reading ---------------------------------------------------------

    [Fact]
    public void ReadingMarksOnlyThatEmailAndIsSaved()
    {
        GameSession session = CreateTeam();
        int id = session.State.Mail![0].Id;

        Assert.Single(Run(session, new ReadMailCommand(id)).Events.OfType<MailReadEvent>());
        Assert.Empty(Run(session, new ReadMailCommand(id)).Events);
        Assert.False(session.Execute(new ReadMailCommand(999)).Succeeded);

        GameSession loaded = Restore(session.State);
        Assert.Equal(new[] { true, false }, loaded.State.Mail!.Select(mail => mail.Read));
        Assert.Equal(GameStore.Serialize(session.State), GameStore.Serialize(loaded.State));
    }

    [Fact]
    public void TheInboxKeepsTheNewestEmailsAndNeverReusesANumber()
    {
        IReadOnlyList<Mail>? inbox = null;
        for (int index = 1; index <= MailRules.Capacity + 5; index++)
        {
            inbox = MailRules.Add(inbox, new Mail(0, 1, 0, MailKind.Board, "A", "B", $"Mail {index}", "Text"));
        }

        Assert.Equal(MailRules.Capacity, inbox!.Count);
        Assert.Equal("Mail 6", inbox[0].Subject);
        Assert.Equal(MailRules.Capacity, inbox.Select(mail => mail.Id).Distinct().Count());
    }

    // ---- Answering -------------------------------------------------------

    [Theory]
    [InlineData(true, "You matched the offer.")]
    [InlineData(false, "You let")]
    public void AnOfferWaitsForAnAnswerAndTheEmailKeepsIt(bool match, string outcome)
    {
        (GameSession session, Staff target) = SessionWithOffer();
        MailSnapshot asked = Assert.Single(session.GetSnapshot().Mail!, mail => mail.NeedsReply);
        Assert.Equal((target.Name, target.Id), (asked.From, asked.PersonId!.Value));

        Run(session, new AnswerStaffOfferCommand(match));

        MailSnapshot answered = session.GetSnapshot().Mail!.Single(mail => mail.Id == asked.Id);
        Assert.False(answered.NeedsReply);
        Assert.StartsWith(outcome, answered.Outcome);
    }

    [Fact]
    public void AnOfferLeftUnansweredEndsInAGoodbye()
    {
        (GameSession session, Staff target) = SessionWithOffer();
        Run(session, new StartSeasonCommand(8, 8));
        Run(session, new CompleteCurrentSeasonRaceCommand());

        Assert.Contains(session.State.Mail!, mail => mail.PersonId == target.Id && mail.Outcome!.StartsWith("You did not answer."));
        Assert.Contains(session.State.Mail!, mail => mail.From == target.Name && mail.Subject.StartsWith("Goodbye"));
    }

    // ---- Older saves -----------------------------------------------------

    [Fact]
    public void ASaveFromBeforeTheInboxOpensWithAnEmptyOneThatKeepsAPendingOffer()
    {
        GameSession session = CreateSeason();
        Assert.Empty(Load(Old(session.State)).State.Mail!);

        (GameSession offered, Staff target) = SessionWithOffer();
        GameSession loaded = Load(Old(offered.State));
        Assert.Equal(SaveMigrations.CurrentVersion, loaded.State.SaveVersion);
        MailSnapshot mail = Assert.Single(loaded.GetSnapshot().Mail!);
        Assert.Equal(target.Name, mail.From);
        Assert.True(mail.NeedsReply);
    }

    private static string Old(GameState state)
    {
        JsonObject json = JsonNode.Parse(GameStore.Serialize(state))!.AsObject();
        json["SaveVersion"] = 9;
        json.Remove("Mail");
        return json.ToJsonString();
    }

    // ---- The screen ------------------------------------------------------

    [Theory]
    [InlineData(80, 24)]
    [InlineData(100, 32)]
    [InlineData(160, 51)]
    public void EveryEmailOfThreeSeasonsIsShownWhole(int width, int height)
    {
        GameSession session = ThreeSeasons.Value;
        GameSnapshot snapshot = session.GetSnapshot();
        int inner = width - 4;
        int rows = height - 1 - 5;
        // The newest emails are kept, and the busiest seasons push out the oldest kinds.
        Assert.InRange(snapshot.Mail!.Select(mail => mail.Kind).Distinct().Count(), 8, 10);
        foreach (Theme theme in new[] { new Theme(), new Theme(noColor: true, ascii: true) })
        {
            for (int index = 0; index < snapshot.Mail!.Count; index++)
            {
                MailSnapshot mail = snapshot.Mail[index];
                Assert.InRange(mail.Body.Length, 1, MailRules.MaxBodyLength);
                string[] lines = new InboxRenderer(theme).Body(snapshot, index, inner, rows)
                    .Select(Spectre.Console.Markup.Remove).ToArray();

                Assert.True(lines.Length <= rows, $"{lines.Length} lines for {rows}: {mail.Subject}\n{mail.Body}");
                Assert.All(lines, line => Assert.InRange(line.Length, 0, inner));
                Assert.Contains(mail.Body.Split(' ')[^1], string.Join('\n', lines));
            }
        }
    }

    [Fact]
    public void MovingThroughTheInboxReadsEachEmailAndTeamHqCountsTheRest()
    {
        GameSession session = CreateTeam();
        Assert.Contains("Inbox (2)", Home(session));

        string frame = Inbox(session);
        Assert.Contains("Welcome to Northstar", frame);
        Assert.Contains("1 UNREAD", frame);
        Assert.Contains("Inbox (1)", Home(session));

        Assert.Contains("ALL READ", Inbox(session, ConsoleKey.DownArrow));
        Assert.DoesNotContain("Inbox (", Home(session));
    }

    [Fact]
    public void AnEmailThatNeedsAnAnswerSaysSo()
    {
        (GameSession session, Staff target) = SessionWithOffer();

        Assert.Equal("(3)", InboxRenderer.Badge(session.State));
        string frame = Inbox(session);
        Assert.Contains("ENTER to answer", frame);
        Assert.Contains($"{target.Name} waits for an answer", frame);

        Run(session, new AnswerStaffOfferCommand(true));
        Assert.Contains("You matched the offer.", string.Join('\n', new InboxRenderer(new Theme())
            .Body(session.GetSnapshot(), 0, 156, 45)));
    }

    // ---- Helpers ---------------------------------------------------------

    private static readonly Lazy<GameSession> ThreeSeasons = new(() =>
    {
        // An inbox as full as it gets: parts in development, wear left alone, every contract ending.
        GameSession session = CreateTeam();
        Run(session, new AdvancePhaseCommand(GamePhase.Management));
        for (int season = 0; season < 3; season++)
        {
            Team team = session.State.PlayerTeam!;
            session = Restore(session.State with
            {
                PlayerTeam = team with
                {
                    Budget = 50_000_000,
                    Finances = team.Finances! with { Balance = 50_000_000 },
                    DriverContracts = team.DriverContracts!.Select(contract => contract with { SeasonsRemaining = 1 }).ToArray()
                }
            });
            Run(session, new StartSeasonCommand(8, 8));
            for (int race = 0; race < SeasonCalendar.Circuits.Count; race++)
            {
                session.Execute(new StartPartProjectCommand(CarPart.FrontWing, CarDevelopmentSpec(session)));
                PlayRaces(session, 1);
            }

            if (season == 2 || session.State.Season!.Review!.CareerOver)
            {
                break;
            }

            // One driver is kept; the other leaves and is replaced.
            Run(session, new ExtendDriverContractCommand(session.State.PlayerTeam!.Drivers[0].Id, 1));
            Run(session, new StartNextSeasonCommand());
            Run(session, new SignDriverCommand(session.State.AvailableDrivers![0].Id, 200_000, 1));
        }

        return session;
    });

    private static string CarDevelopmentSpec(GameSession session) =>
        session.GetPartTree(CarPart.FrontWing).Specs.FirstOrDefault(spec => spec.BlockReason is null)?.Id ?? "v1";

    private static string Inbox(GameSession session, params ConsoleKey[] keys)
    {
        var console = new TestConsole().Width(160).Height(51);
        var screen = new ManagementScreen(console, new Keys(keys), new Theme(), session.GetSnapshot, animate: false, sleep: _ => { });
        screen.Browse(
            InboxRenderer.MenuLabel,
            session.State.Mail!.Count,
            InboxRenderer.Initial(session.GetSnapshot()),
            (index, width) => new InboxRenderer(new Theme()).Body(session.GetSnapshot(), index, width, screen.BodyRows),
            InboxRenderer.Hints,
            advice: index => InboxRenderer.Advice(session.GetSnapshot(), index),
            shown: index => Run(session, new ReadMailCommand(session.GetSnapshot().Mail![index].Id)));
        return LastFrame(console.Output);
    }

    private static string Home(GameSession session)
    {
        var console = new TestConsole().Width(80).Height(24);
        var screen = new ManagementScreen(console, new Keys(), new Theme(), session.GetSnapshot, animate: false, sleep: _ => { });
        screen.Home(HomeMenu.Build(session), key => key.Key == ConsoleKey.Escape ? "done" : null);
        return LastFrame(console.Output);
    }

    private static string LastFrame(string output)
    {
        int start = output.LastIndexOf('╔');
        return output[start..(output.IndexOf('╝', start) + 1)];
    }

    private static Staff Holder(GameSession session, string role) =>
        session.State.PlayerTeam!.Staff.First(member => member.Role == role);

    private static (GameSession Session, Staff Target) SessionWithOffer()
    {
        GameSession session = CreateTeam();
        Run(session, new AdvancePhaseCommand(GamePhase.Management));
        Staff target = session.State.PlayerTeam!.Staff.OrderByDescending(member => member.Rating).First();
        Team rival = session.State.AiTeams![0];
        var offer = new StaffOffer(target.Id, rival.Id, rival.Name, target.SalaryPerRace * 3 / 2, 0);
        // As in a save from before the inbox: loading writes the offer's email.
        GameSession offered = Load(Old(session.State with { StaffOffer = offer }));
        GameState state = offered.State;
        Mail[] mails = session.State.Mail!.Append(state.Mail![0] with { Id = 3 }).ToArray();
        return (Restore(state with { Mail = mails }), target);
    }

    private static void PlayRaces(GameSession session, int races)
    {
        for (int race = 0; race < races; race++)
        {
            Run(session, new CompleteCurrentSeasonRaceCommand());
            if (session.NextRaceIndex is not null)
            {
                Run(session, new AdvanceToNextSeasonEventCommand());
            }
        }
    }

    private static CommandResult Run(GameSession session, GameCommand command)
    {
        CommandResult result = session.Execute(command);
        Assert.True(result.Succeeded, result.Error);
        return result;
    }

    private static GameSession CreateTeam()
    {
        GameSession session = GameSession.Create(2026, Pools());
        Run(session, new CreateTeamCommand("Northstar"));
        return session;
    }

    private static GameSession CreateSeason()
    {
        GameSession session = CreateTeam();
        Run(session, new AdvancePhaseCommand(GamePhase.Management));
        Run(session, new StartSeasonCommand(8, 8));
        return session;
    }

    private static GameSession Restore(GameState state) => Load(GameStore.Serialize(state));

    private static GameSession Load(string json)
    {
        string path = Path.Combine(Path.GetTempPath(), $"paddock-inbox-{Guid.NewGuid():N}.json");
        try
        {
            File.WriteAllText(path, json);
            return GameStore.Restore(path, Pools());
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static NamePools Pools() => new(
        Enumerable.Range(1, 12).Select(index => $"Dynamic Motorsport {index}").ToArray(),
        Enumerable.Range(1, 30).Select(index => $"Gabriel Nakamura {index}").ToArray(),
        Enumerable.Range(1, 4).Select(index => $"Staff {index}").ToArray());

    /// <summary>Presses the keys given, then ESC.</summary>
    private sealed class Keys(params ConsoleKey[] keys) : IKeyReader
    {
        private readonly Queue<ConsoleKey> _keys = new(keys.Append(ConsoleKey.Escape));

        public bool KeyAvailable => _keys.Count > 0;

        public ConsoleKeyInfo ReadKey() => new('\0', _keys.Dequeue(), false, false, false);
    }
}
