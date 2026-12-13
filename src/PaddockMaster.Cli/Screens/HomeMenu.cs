using PaddockMaster.Core;

namespace PaddockMaster.Cli.Screens;

/// <summary>The Team HQ menu for the current phase: the main action first, then the groups.</summary>
public static class HomeMenu
{
    public static List<MenuItem> Build(GameSession session)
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

        // The first Race item is the main action on the green bar.
        switch (state.Phase)
        {
            case GamePhase.TeamCreation:
                items.Add(new("Advance to Management", MenuKind.Race, Detail: "set up the team"));
                break;
            case GamePhase.Management:
                if (season is null)
                {
                    items.Add(new("Start season", MenuKind.Race,
                        Detail: $"{SeasonCalendar.Circuits.Count} rounds from {SeasonCalendar.Circuits[0].Name}"));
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
                    WeekendState? weekend = current!.Weekend;
                    if (weekend?.Grid is null)
                    {
                        if (weekend?.PracticeDone != true)
                        {
                            items.Add(new("Practice", MenuKind.Race, SeasonGroup,
                                $"{nextName} · laps build setup, learn the tyres"));
                            items.Add(new("Sim practice", MenuKind.Race, SeasonGroup, "the team runs both cars"));
                        }

                        items.Add(new("Qualifying", MenuKind.Race, SeasonGroup, "Q1, Q2, Q3 · sets the grid"));
                        items.Add(new("Sim qualifying", MenuKind.Race, SeasonGroup, "the team runs both cars"));
                    }

                    items.Add(new("Start the race", MenuKind.Race, SeasonGroup, weekend?.Grid is null
                        ? $"{current.LapCount} laps · qualifying simulated first"
                        : $"{nextName} · {current.LapCount} laps"));
                }

                items.Add(new("Tutorial race", MenuKind.Race, SeasonGroup, "learn the pit wall · no career effect"));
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
        items.Add(new("Help", MenuKind.Info, Office));
        items.Add(new("Save game", MenuKind.System, Office));
        items.Add(new("Exit", MenuKind.System, Office));
        return items;
    }
}
