using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Cli.Screens;
using PaddockMaster.Core;
using Spectre.Console;
using Spectre.Console.Rendering;

namespace PaddockMaster.Cli;

/// <summary>The final timesheet of practice, or the grid after qualifying.</summary>
public static class SessionResultsRenderer
{
    public static IRenderable Build(TrackSessionSnapshot snapshot, string playerTeamName, Theme theme)
    {
        var table = new Table()
            .Border(theme.TableBorder)
            .BorderColor(theme.BorderColor);
        table.AddColumn(new TableColumn(theme.Header("P")).RightAligned());
        table.AddColumn(theme.Header("Driver"));
        table.AddColumn(theme.Header("Team"));
        table.AddColumn(new TableColumn(theme.Header("Best")).RightAligned());
        table.AddColumn(new TableColumn(theme.Header(snapshot.Kind == SessionKind.Practice ? "Laps" : "Out in")).RightAligned());

        foreach (SessionCarSnapshot car in snapshot.Cars.OrderBy(car => car.Position))
        {
            bool own = car.TeamName == playerTeamName;
            string Cell(string text) => own ? theme.Header(text) : Markup.Escape(text);
            string last = snapshot.Kind == SessionKind.Practice
                ? car.Laps.ToString()
                : car.KnockedOutIn == SessionPart.Finished ? "-" : car.KnockedOutIn.ToString();
            table.AddRow(
                Cell((own ? "> " : string.Empty) + car.Position),
                Cell(TextBlocks.Fit(theme, car.DriverName, 19)),
                Cell(TextBlocks.Fit(theme, car.TeamName, 18)),
                Cell(SessionScreenRenderer.LapTime(car.BestLap)),
                car.KnockedOutIn == SessionPart.Finished || snapshot.Kind == SessionKind.Practice
                    ? Cell(last)
                    : theme.Muted(last));
        }

        return table;
    }
}
