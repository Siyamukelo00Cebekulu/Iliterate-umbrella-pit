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
                    items.Add(new("Continue race weekend", MenuKind.Race,
                        Detail: $"{(current!.Practice is null ? "Practice" : "Race")} at {nextName}"));
                }
                else if (current is not null)
                {
                    items.Add(new("Continue between-races", MenuKind.Race, Detail: $"{nextName} is done"));
                }

                break;
            case GamePhase.RaceWeekend:
                if (raceOpen)
                {
                    if (current!.Practice is null)
                    {
                        items.Add(new("Run practice", MenuKind.Race,
                            Detail: $"{nextName} · a small bonus for this race"));
                    }

                    items.Add(new("Start the race", MenuKind.Race, SeasonGroup,
                        $"{nextName} · {current.LapCount} laps"));
                }

                items.Add(new("Demo race", MenuKind.Race, SeasonGroup));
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
        }

        items.Add(new("Finances", MenuKind.Info, Office));
        items.Add(new("Calendar", MenuKind.Info, Office));
        items.Add(new("Help", MenuKind.Info, Office));
        items.Add(new("Save game", MenuKind.System, Office));
        items.Add(new("Exit", MenuKind.System, Office));
        return items;
    }
}
