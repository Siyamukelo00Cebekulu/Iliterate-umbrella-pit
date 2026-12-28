using PaddockMaster.Core;

namespace PaddockMaster.Cli.Screens;

/// <summary>The Team HQ menu for the current phase: the main action first, then the groups.</summary>
public static class HomeMenu
{
    public const string RaceLengthLabel = "Race length";

    /// <summary>The setting in words, as the menu and its status line show it.</summary>
    public static string Name(RaceLength length) => length switch
    {
        RaceLength.Full => "official distance",
        RaceLength.Half => "half distance",
        _ => "short, 20 laps"
    };

    /// <param name="tutorial">
    /// The career's first-session tutorial. While it runs, the rehearsal
    /// weekend leads the menu and the season's own sessions are locked; once
    /// it is done or skipped, Office ▸ Tutorial plays it again.
    /// </param>
    public static List<MenuItem> Build(GameSession session, FirstSessionTutorial? tutorial = null)
    {
        const string Team = "TEAM";
        const string Car = "CAR";
        const string SeasonGroup = "SEASON";
        const string Office = "OFFICE";
        var items = new List<MenuItem>();
        GameState state = session.State;
        Season? season = state.Season;
        SeasonEvent? current = season is not null && season.CurrentEventIndex < season.Calendar.Count
            ? season.Calendar[season.CurrentEventIndex]
            : null;
        bool raceOpen = current is { RaceCompleted: false };
        string nextName = current is null ? string.Empty : SeasonCalendar.Find(current.Name).Name;

        // The rehearsal weekend comes first, one session at a time.
        if (tutorial?.Current is TutorialStop step && step >= TutorialStop.Practice)
        {
            const string Rehearsal = "tutorial weekend · nothing counts";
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

        // While the tutorial runs, the season's own sessions wait for it.
        string? locked = tutorial?.WeekendLock;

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
        else
        {
            AddPhaseItems(items, state, season, current, raceOpen, nextName, locked);
        }

        if (season?.Calendar.Any(seasonEvent => seasonEvent.Report is not null) == true)
        {
            items.Add(new("Race summary", MenuKind.Info, SeasonGroup));
        }

        items.Add(new("Drivers", MenuKind.Info, Team));
        if (state.Phase != GamePhase.TeamCreation)
        {
            items.Add(new("Driver market", MenuKind.Action, Team));
        }

        items.Add(new("Staff", MenuKind.Info, Team));
        if (state.Phase != GamePhase.TeamCreation)
        {
            items.Add(new("Staff market", MenuKind.Action, Team));
        }

        items.Add(new("Standings", MenuKind.Info, Team));
        if (state.AiTeams is { Count: > 0 })
        {
            items.Add(new(RivalTeamsRenderer.MenuLabel, MenuKind.Info, Team));
        }

        if (state.Phase != GamePhase.TeamCreation)
        {
            items.Add(new("Car & parts", MenuKind.Action, Car));
            items.Add(new("Facilities", MenuKind.Action, Car));
            if (current is not null)
            {
                items.Add(new("Circuit guide", MenuKind.Info, Car));
            }
        }

        items.Add(new("Finances", MenuKind.Info, Office));
        items.Add(new("Calendar", MenuKind.Info, Office));
        items.Add(new(RaceLengthLabel, MenuKind.Info, Office, Name(state.RaceLength)));
        items.Add(new("Help", MenuKind.Info, Office));
        if (tutorial is { Active: false })
        {
            items.Add(new("Tutorial", MenuKind.Info, Office));
        }

        items.Add(new("Save game", MenuKind.System, Office));
        items.Add(new("Exit", MenuKind.System, Office));
        return items;
    }

    /// <summary>The main actions for the phase of a season still in progress.</summary>
    private static void AddPhaseItems(
        List<MenuItem> items,
        GameState state,
        Season? season,
        SeasonEvent? current,
        bool raceOpen,
        string nextName,
        string? locked)
    {
        const string SeasonGroup = "SEASON";
        switch (state.Phase)
        {
            case GamePhase.TeamCreation:
                items.Add(new("Advance to Management", MenuKind.Race, Detail: "set up the team"));
                break;
            case GamePhase.Management:
                if (season is null)
                {
                    SeasonReview? last = state.CareerHistory?.LastOrDefault()?.Review;
                    items.Add(new("Start season", MenuKind.Race,
                        Detail: last is null
                            ? $"{SeasonCalendar.Circuits.Count} rounds from {SeasonCalendar.Circuits[0].Name}"
                            : $"season {state.SeasonNumber} · board target P{last.NextConstructorsTarget} · {SeasonCalendar.Circuits.Count} rounds"));
                }
                else if (raceOpen)
                {
                    string stage = current!.Weekend?.Grid is not null
                        ? "Race"
                        : current.Weekend?.PracticeDone == true ? "Qualifying" : "Practice";
                    items.Add(new("Continue race weekend", MenuKind.Race, Detail: $"{stage} at {nextName}"));
                }
                else if (current is not null)
                {
                    items.Add(new("Continue between-races", MenuKind.Race, Detail: $"{nextName} is done"));
                }

                break;
            case GamePhase.RaceWeekend:
                if (raceOpen)
                {
                    // The weekend runs in order: only the session that is due
                    // is offered, live on the green bar or simulated beside it.
                    WeekendState? weekend = current!.Weekend;
                    if (weekend?.Grid is not null)
                    {
                        items.Add(new("Start the race", MenuKind.Race, SeasonGroup,
                            $"{nextName} · {current.LapCount} laps", locked));
                    }
                    else if (weekend?.PracticeDone == true)
                    {
                        items.Add(new("Qualifying", MenuKind.Race, SeasonGroup,
                            $"{nextName} · Q1, Q2, Q3 · sets the grid", locked));
                        if (locked is null)
                        {
                            items.Add(new("Sim qualifying", MenuKind.Race, SeasonGroup, "the team runs both cars"));
                        }
                    }
                    else
                    {
                        items.Add(new("Practice", MenuKind.Race, SeasonGroup,
                            $"{nextName} · laps build setup, learn the tyres", locked));
                        if (locked is null)
                        {
                            items.Add(new("Sim practice", MenuKind.Race, SeasonGroup, "the team runs both cars"));
                        }
                    }
                }

                if (raceOpen && locked is null)
                {
                    items.Add(new(CarSetupScreen.MenuLabel, MenuKind.Action, "CAR", current!.Weekend?.Grid is null
                        ? "wings, suspension, gears, brakes, tyres"
                        : "parc ferme: look only"));
                }

                if (locked is null)
                {
                    items.Add(new("Tutorial race", MenuKind.Race, SeasonGroup, "learn the pit wall · no career effect"));
                }

                items.Add(new("Back to factory", MenuKind.System, SeasonGroup));
                break;
            case GamePhase.BetweenRaces:
                if (season is not null && season.CurrentEventIndex + 1 < season.Calendar.Count)
                {
                    string following = SeasonCalendar.Find(season.Calendar[season.CurrentEventIndex + 1].Name).Name;
                    items.Add(new("Next round", MenuKind.Race, Detail: $"on to {following}"));
                }
                else
                {
                    items.Add(new("Next round", MenuKind.Race, Detail: "the season's last round is done"));
                }

                items.Add(new("Back to factory", MenuKind.System, SeasonGroup));
                break;
        }
    }
}
