using PaddockMaster.Core;
using Spectre.Console;

namespace PaddockMaster.Cli;

public sealed class DashboardRenderer
{
    public void Render(GameSnapshot snapshot)
    {
        AnsiConsole.Write(
            new FigletText("Paddock Master")
                .Centered()
                .Color(Color.Blue));

        if (snapshot.Team is null)
        {
            AnsiConsole.MarkupLine("[yellow]No team has been created yet.[/]");
            return;
        }

        var teamPanel = new Panel(
            new Markup(
                $"[bold]{Escape(snapshot.Team.Name)}[/]\n" +
                $"Budget: [green]{snapshot.Team.Budget:C0}[/]\n" +
                $"Phase: [cyan]{snapshot.Phase}[/]"))
        {
            Header = new PanelHeader("Team"),
            Border = BoxBorder.Rounded
        };

        var driverTable = new Table()
            .AddColumn("Driver")
            .AddColumn("Pace")
            .AddColumn("Potential");
        foreach (DriverSnapshot driver in snapshot.Team.Drivers)
        {
            driverTable.AddRow(
                Escape(driver.Name),
                driver.Pace.ToString(),
                $"{driver.Potential.Minimum}-{driver.Potential.Maximum}");
        }

        var staffTable = new Table()
            .AddColumn("Staff")
            .AddColumn("Role")
            .AddColumn("Rating");
        foreach (StaffSnapshot staff in snapshot.Team.Staff)
        {
            staffTable.AddRow(
                Escape(staff.Name),
                Escape(staff.Role),
                staff.Rating.ToString());
        }

        var carPanel = new Panel(
            new Markup(
                $"Power: [bold]{snapshot.Team.Car.Power}[/]\n" +
                $"{FormatBreakdown(snapshot.Team.Car.PowerBreakdown)}\n" +
                $"Aero: [bold]{snapshot.Team.Car.Aero}[/]\n" +
                $"{FormatBreakdown(snapshot.Team.Car.AeroBreakdown)}\n" +
                $"Reliability: [bold]{snapshot.Team.Car.Reliability}[/]\n" +
                $"{FormatBreakdown(snapshot.Team.Car.ReliabilityBreakdown)}"))
        {
            Header = new PanelHeader("Car"),
            Border = BoxBorder.Rounded
        };

        var facilityTable = new Table()
            .AddColumn("Facility")
            .AddColumn("Level");
        foreach (FacilitySnapshot facility in snapshot.Team.Facilities)
        {
            facilityTable.AddRow(
                Escape(facility.Name),
                facility.Level.ToString());
        }

        var topRow = new Columns(teamPanel, carPanel).Collapse();
        AnsiConsole.Write(topRow);
        AnsiConsole.Write(
            new Columns(
                new Panel(driverTable).Header("Drivers").Border(BoxBorder.Rounded),
                new Panel(staffTable).Header("Staff").Border(BoxBorder.Rounded),
                new Panel(facilityTable).Header("Facilities").Border(BoxBorder.Rounded))
                .Collapse());

        if (snapshot.Season is not null)
        {
            RenderSeason(snapshot.Season);
        }
    }

    private static string Escape(string value)
    {
        return value.Replace("[", "[[").Replace("]", "]]");
    }

    private static string FormatBreakdown(IReadOnlyList<RatingModifierSnapshot>? breakdown)
    {
        if (breakdown is null)
        {
            return string.Empty;
        }

        return string.Join(
            "\n",
            breakdown.Select(modifier =>
                $"  {Escape(modifier.Source)}: {(modifier.Value >= 0 ? "+" : "")}{modifier.Value}"));
    }

    private static void RenderSeason(SeasonSnapshot season)
    {
        SeasonEventSnapshot current = season.Calendar[season.CurrentEventIndex];
        var table = new Table()
            .AddColumn("Driver")
            .AddColumn("Team")
            .AddColumn("Points")
            .AddColumn("Wins");

        foreach (ChampionshipStandingSnapshot standing in season.DriverStandings.Take(10))
        {
            table.AddRow(
                Escape(standing.Name),
                Escape(standing.TeamName),
                standing.Points.ToString(),
                standing.Wins.ToString());
        }

        AnsiConsole.Write(
            new Panel(table)
                .Header(
                    $"Season {season.CurrentEventIndex + 1}/{season.Calendar.Count}: " +
                    $"{Escape(current.Name)}")
                .Border(BoxBorder.Rounded));

        var constructorsTable = new Table()
            .AddColumn("Constructor")
            .AddColumn("Points")
            .AddColumn("Wins");
        foreach (ChampionshipStandingSnapshot standing in season.ConstructorStandings)
        {
            constructorsTable.AddRow(
                Escape(standing.TeamName),
                standing.Points.ToString(),
                standing.Wins.ToString());
        }

        AnsiConsole.Write(
            new Panel(constructorsTable)
                .Header($"Constructors target: P{season.ConstructorsTargetPosition}")
                .Border(BoxBorder.Rounded));

        if (season.Outcome != SeasonOutcome.InProgress)
        {
            AnsiConsole.MarkupLine(
                $"[bold {(season.Outcome == SeasonOutcome.Won ? "green" : "red")}]" +
                $"{season.Outcome}[/]: {Markup.Escape(season.OutcomeExplanation ?? string.Empty)}");
        }
    }
}
