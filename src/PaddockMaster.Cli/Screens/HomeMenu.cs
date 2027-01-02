using PaddockMaster.Core;

namespace PaddockMaster.Cli.Screens;

/// <summary>
/// The Team HQ menu: one menu all year. The main action follows the season,
/// and the four columns under it keep the same items in the same places; what
/// cannot be used yet is locked and says why.
/// </summary>
public static class HomeMenu
{
    public const string SetUpLabel = "Set up your team";
    public const string TeamViewLabel = "Team view";
    public const string SignDriverLabel = "Sign a driver";
    private const string SeasonGroup = "SEASON";
    private const string TeamGroup = "TEAM";
    private const string CarGroup = "CAR";
    private const string OfficeGroup = "OFFICE";
    public const string RaceLengthLabel = "Race length";

    /// <summary>The setting in words, as the menu and its status line show it.</summary>
    public static string Name(RaceLength length) => length switch
    {
        RaceLength.Full => "official distance",
        RaceLength.Half => "half distance",
        _ => "short, 20 laps"
    };

    /// <summary>The status line after a change: which round it starts with, and what the weekend under way keeps.</summary>
    public static string LengthChanged(GameSession session)
    {
        string length = Name(session.State.RaceLength);
        if (session.State.Season is not Season season || session.RaceLengthFromRound == 1)
        {
            return $"Races now run {length}. Autosaved.";
        }

        if (session.RaceLengthFromRound is not int from)
        {
            return $"From next season: {length}. The last weekend has begun. Autosaved.";
        }

        SeasonEvent current = season.Calendar[season.CurrentEventIndex];
        return $"From round {from}: {length}." +
            (current.RaceCompleted ? string.Empty : $" {SeasonCalendar.Find(current.Name).Name} keeps its {current.LapCount} laps.") +
            " Autosaved.";
    }

    /// <param name="tutorial">
    /// The career's first-session tutorial. While it runs, the rehearsal
    /// weekend leads the menu and the season's own sessions are locked; once
    /// it is done or skipped, Office ▸ Tutorial plays it again.
    /// </param>
    public static List<MenuItem> Build(GameSession session, FirstSessionTutorial? tutorial = null)
    {
        var items = new List<MenuItem>();
        GameState state = session.State;
        Season? season = state.Season;
        SeasonEvent? current = season is not null && season.CurrentEventIndex < season.Calendar.Count
            ? season.Calendar[season.CurrentEventIndex]
            : null;
        string? setUp = state.Phase == GamePhase.TeamCreation ? $"{SetUpLabel} first." : null;
        // While the tutorial runs, the season's own sessions wait for it.
        string? wait = tutorial?.WeekendLock;
        // Nothing races without two drivers, so signing one comes before the rest.
        string? noDrivers = setUp is null && season?.Review is null && !DriverContractRules.HasValidLineup(state.PlayerTeam)
            ? "You need two drivers to race: sign one first."
            : null;
        if (noDrivers is not null)
        {
            items.Add(new(SignDriverLabel, MenuKind.Race, SeasonGroup, "you need two to race"));
        }

        AddRehearsal(items, tutorial);

        // After the last race the board's review and the next season lead;
        // otherwise the first open Race item is the main action on the green bar.
        if (season?.Review is SeasonReview review)
        {
            items.Add(new("Season review", MenuKind.Race, SeasonGroup, review.CareerOver
                ? "the board's verdict · career over"
                : $"P{review.ConstructorsPosition} against a target of P{review.ConstructorsTarget}"));
            if (!review.CareerOver)
            {
                items.Add(new("Next season", MenuKind.Race, SeasonGroup,
                    $"season {review.Season + 1} · deals, car and money roll over"));
            }
        }
        else if (setUp is not null)
        {
            items.Add(new(SetUpLabel, MenuKind.Race, SeasonGroup, "opens the car, the markets and the season"));
        }
        else if (season is null)
        {
            SeasonReview? last = state.CareerHistory?.LastOrDefault()?.Review;
            items.Add(new("Start season", MenuKind.Race, SeasonGroup,
                last is null
                    ? $"{SeasonCalendar.Circuits.Count} rounds from {SeasonCalendar.Circuits[0].Name}"
                    : $"season {state.SeasonNumber} · board target P{last.NextConstructorsTarget} · {SeasonCalendar.Circuits.Count} rounds",
                noDrivers));
        }
        else if (current is { RaceCompleted: false })
        {
            AddSessions(items, current, wait ?? noDrivers);
        }
        else
        {
            items.Add(new("Next round", MenuKind.Race, SeasonGroup,
                session.NextRaceIndex is int next
                    ? $"on to {SeasonCalendar.Find(season.Calendar[next].Name).Name}"
                    : "the season's last round is done",
                noDrivers));
        }

        items.Add(new("Race summary", MenuKind.Info, SeasonGroup, "how the last race was won and lost",
            season?.Calendar.Any(seasonEvent => seasonEvent.Report is not null) == true ? null : "Opens after your first race."));
        items.Add(new("Tutorial race", MenuKind.Info, SeasonGroup, "learn the pit wall; no effect on your career", wait));

        items.Add(new(TeamViewLabel, MenuKind.Info, TeamGroup, "drivers, car, money, sponsors, standings, calendar, history"));
        items.Add(new("Driver market", MenuKind.Action, TeamGroup, "every free driver, quickest first", setUp));
        items.Add(new(ContractsRenderer.MenuLabel, MenuKind.Info, TeamGroup, "when every deal ends, and what happens then", setUp));
        items.Add(new("Staff", MenuKind.Info, TeamGroup, "your thirteen seats and what each person changes"));
        items.Add(new("Staff market", MenuKind.Action, TeamGroup, "all twelve roles and the best upgrade for each", setUp));
        items.Add(new(RivalTeamsRenderer.MenuLabel, MenuKind.Info, TeamGroup, "their drivers and staff, and who you could poach",
            state.AiTeams is { Count: > 0 } ? null : setUp ?? "There are no rivals yet."));

        items.Add(new("Car & parts", MenuKind.Action, CarGroup, "wear, repairs and upgrades", setUp));
        items.Add(new(WorkRenderer.MenuLabel, MenuKind.Action, CarGroup, "race engineers, their cars and jobs", setUp));
        items.Add(new("Facilities", MenuKind.Action, CarGroup, "factory and wind tunnel", setUp));
        items.Add(new("Circuit guide", MenuKind.Info, CarGroup, "the next track, corner by corner",
            session.NextRaceIndex is null ? setUp ?? "Opens when the season starts." : null));
        items.Add(new(CarSetupScreen.MenuLabel, MenuKind.Action, CarGroup, current?.Weekend?.Grid is null
                ? "wings, suspension, gears, brakes, tyres"
                : "parc ferme: look only",
            setUp ?? wait ?? (current is { RaceCompleted: false } ? null : "Opens at the next race weekend.")));

        items.Add(new(InboxRenderer.MenuLabel, MenuKind.Info, OfficeGroup, "emails from your team, the board and the sponsor",
            Badge: InboxRenderer.Badge(state)));
        items.Add(new(RaceLengthLabel, MenuKind.Info, OfficeGroup, $"now {Name(state.RaceLength)}"));
        items.Add(new("Help", MenuKind.Info, OfficeGroup, "how everything works"));
        if (tutorial is { Active: false })
        {
            items.Add(new("Tutorial", MenuKind.Info, OfficeGroup, "the guided first session, from step 1"));
        }

        items.Add(new("Save game", MenuKind.System, OfficeGroup, "the game also saves after every race"));
        items.Add(new("Exit", MenuKind.System, OfficeGroup, "back to the title screen"));
        return items;
    }

    /// <summary>The tutorial's rehearsal weekend, one session at a time.</summary>
    private static void AddRehearsal(List<MenuItem> items, FirstSessionTutorial? tutorial)
    {
        const string Rehearsal = "tutorial weekend · nothing counts";
        if (tutorial?.Current is not TutorialStop step || step < TutorialStop.Practice)
        {
            return;
        }

        if (step == TutorialStop.Practice)
        {
            items.Add(new(FirstSessionTutorial.TryPractice, MenuKind.Race, SeasonGroup, Rehearsal));
        }

        if (step <= TutorialStop.Qualifying)
        {
            items.Add(new(FirstSessionTutorial.TryQualifying, MenuKind.Race, SeasonGroup, Rehearsal,
                step < TutorialStop.Qualifying ? $"{FirstSessionTutorial.TryPractice} comes first." : null));
        }

        items.Add(new(FirstSessionTutorial.TryRace, MenuKind.Race, SeasonGroup, Rehearsal,
            step < TutorialStop.Race ? $"{FirstSessionTutorial.TryQualifying} comes first." : null));
    }

    /// <summary>
    /// The weekend runs in order: only the session that is due is offered,
    /// live on the green bar or simulated beside it.
    /// </summary>
    private static void AddSessions(List<MenuItem> items, SeasonEvent current, string? locked)
    {
        string circuit = SeasonCalendar.Find(current.Name).Name;
        void Add(string label, string detail, string? sim)
        {
            items.Add(new(label, MenuKind.Race, SeasonGroup, $"{circuit} · {detail}", locked));
            if (sim is not null && locked is null)
            {
                items.Add(new(sim, MenuKind.Race, SeasonGroup, "the team runs both cars"));
            }
        }

        if (current.Weekend?.Grid is not null)
        {
            Add("Start the race", $"race plans, then {current.LapCount} laps", null);
        }
        else if (current.Weekend?.PracticeDone == true)
        {
            Add("Qualifying", "Q1, Q2, Q3 · sets the grid", "Sim qualifying");
        }
        else
        {
            Add("Practice", "laps build setup, learn the tyres", "Sim practice");
        }
    }
}
