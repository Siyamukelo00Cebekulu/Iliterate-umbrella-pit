using PaddockMaster.Core;
using PaddockMaster.Cli.RaceDisplay;
using Spectre.Console;

namespace PaddockMaster.Cli;

public enum DashboardSection
{
    Overview,
    Calendar,
    Drivers,
    DriverMarket,
    Staff,
    Car,
    Facilities,
    Development,
    Finances,
    Sponsors,
    Objectives,
    Championship
}

public sealed class DashboardRenderer
{
    private readonly Theme _theme;
    private readonly IAnsiConsole _console;

    public DashboardRenderer(Theme? theme = null, IAnsiConsole? console = null)
    {
        _theme = theme ?? new Theme();
        _console = console ?? AnsiConsole.Console;
    }

    public void Render(GameSnapshot snapshot, DashboardSection section)
    {
        if (_theme.Ascii)
        {
            _console.MarkupLine(_theme.Header("=== PADDOCK MASTER ==="));
        }
        else
        {
            _console.Write(
                new Rule(_theme.Header("PADDOCK MASTER"))
                    .RuleStyle(Color.Cyan));
        }

        _console.MarkupLine(
            _theme.Header($"== {GetSectionTitle(section)} =="));

        if (snapshot.Team is null)
        {
            _console.MarkupLine("[yellow]No team has been created yet.[/]");
            return;
        }

        if (snapshot.Calendar is not null && section != DashboardSection.Calendar)
        {
            new CalendarRenderer(_theme, _console).RenderStrip(snapshot.Calendar);
        }

        switch (section)
        {
            case DashboardSection.Overview:
                RenderOverview(snapshot);
                break;
            case DashboardSection.Calendar:
                if (snapshot.Calendar is not null)
                {
                    new CalendarRenderer(_theme, _console).RenderTable(snapshot.Calendar);
                }
                break;
            case DashboardSection.Drivers:
                RenderDrivers(snapshot.Team);
                break;
            case DashboardSection.DriverMarket:
                RenderDriverMarket(snapshot.DriverMarket, snapshot.MaximumContractRaces);
                break;
            case DashboardSection.Staff:
                RenderStaff(snapshot.Team);
                break;
            case DashboardSection.Car:
                RenderCar(snapshot.Team.Car);
                break;
            case DashboardSection.Facilities:
                RenderFacilities(snapshot.Team);
                break;
            case DashboardSection.Development:
                RenderDevelopment(snapshot.Team);
                break;
            case DashboardSection.Finances:
                RenderFinances(snapshot.Team.Finances);
                break;
            case DashboardSection.Sponsors:
                RenderSponsors(snapshot.Team.Sponsors);
                break;
            case DashboardSection.Objectives:
                RenderObjectives(snapshot.Team.Objectives);
                break;
            case DashboardSection.Championship:
                RenderChampionship(snapshot.Season);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(section), section, null);
        }
    }

    public static string GetSectionTitle(DashboardSection section)
    {
        return section switch
        {
            DashboardSection.Overview => "Team Overview",
            DashboardSection.Calendar => "Season Calendar",
            DashboardSection.Drivers => "Drivers",
            DashboardSection.DriverMarket => "Driver Market",
            DashboardSection.Staff => "Staff",
            DashboardSection.Car => "Car Ratings",
            DashboardSection.Facilities => "Facilities",
            DashboardSection.Development => "Component Development",
            DashboardSection.Finances => "Finances",
            DashboardSection.Sponsors => "Sponsors",
            DashboardSection.Objectives => "Objectives",
            DashboardSection.Championship => "Championship",
            _ => throw new ArgumentOutOfRangeException(nameof(section), section, null)
        };
    }

    private void RenderOverview(GameSnapshot snapshot)
    {
        TeamSnapshot team = snapshot.Team!;
        string seasonProgress = snapshot.Season is null
            ? "Not started"
            : snapshot.Season.CurrentEventIndex < snapshot.Season.Calendar.Count
                ? $"{snapshot.Season.CurrentEventIndex + 1}/{snapshot.Season.Calendar.Count} - " +
                  Escape(snapshot.Season.Calendar[snapshot.Season.CurrentEventIndex].Name)
                : snapshot.Season.Outcome.ToString();
        string practiceStatus = snapshot.Season is not null &&
            snapshot.Season.CurrentEventIndex < snapshot.Season.Calendar.Count
                ? snapshot.Season.Calendar[snapshot.Season.CurrentEventIndex].Practice is PracticeResultSnapshot practice
                    ? $"{practice.Focus} (+{practice.RatingBonus})"
                    : "Not completed"
                : "Unavailable";

        var overview = new Panel(
            new Markup(
                $"[bold white]{Escape(team.Name)}[/]\n" +
                $"Phase: [bold cyan]{snapshot.Phase}[/]\n" +
                $"Available budget: [bold green]{team.Budget:C0}[/]\n" +
                $"Season: [bold yellow]{seasonProgress}[/]\n" +
                $"Race weekend practice: [bold cyan]{practiceStatus}[/]\n" +
                $"Drivers: [bold]{team.Drivers.Count}[/]   " +
                $"Staff: [bold]{team.Staff.Count}[/]   " +
                $"Facilities: [bold]{team.Facilities.Count}[/]"))
        {
            Header = new PanelHeader("Team"),
            Border = _theme.Border
        };

        _console.Write(overview);

        if (team.Finances?.Bankrupt == true)
        {
            _console.MarkupLine("[bold red]The team is bankrupt.[/]");
        }

        if (team.DevelopmentProject is not null)
        {
            _console.MarkupLine(
                $"[bold yellow]Active development:[/] " +
                $"{Escape(team.DevelopmentProject.Component)} " +
                $"([cyan]{team.DevelopmentProject.Progress}%[/])");
        }
    }

    private void RenderDrivers(TeamSnapshot team)
    {
        var table = CreateTable(
            "Driver", "Pace", "Potential range", "Salary / race", "Races left", "Release fee");
        foreach (DriverSnapshot driver in team.Drivers)
        {
            DriverContractSnapshot? contract = team.DriverContracts?
                .FirstOrDefault(item => item.DriverId == driver.Id);
            table.AddRow(
                Escape(driver.Name),
                $"[bold green]{driver.Pace}[/]",
                $"[yellow]{driver.Potential.Minimum}-{driver.Potential.Maximum}[/]",
                contract is null ? "[grey]Unavailable[/]" : $"[green]{contract.SalaryPerRace:C0}[/]",
                contract?.RacesRemaining.ToString() ?? "[grey]-[/]",
                contract is null ? "[grey]-[/]" : $"[yellow]{contract.ReleaseFee:C0}[/]");
        }

        WriteTable(table, "Driver lineup and contracts");
    }

    private void RenderDriverMarket(
        IReadOnlyList<DriverMarketSnapshot>? market,
        int maximumContractRaces)
    {
        if (market is null || market.Count == 0)
        {
            _console.MarkupLine("[grey]No drivers are currently available in the market.[/]");
            return;
        }

        var table = CreateTable(
            "Driver", "Pace", "Potential range", "Suggested salary / race");
        foreach (DriverMarketSnapshot driver in market)
        {
            table.AddRow(
                Escape(driver.Name),
                $"[bold green]{driver.Pace}[/]",
                $"[yellow]{driver.Potential.Minimum}-{driver.Potential.Maximum}[/]",
                $"[green]{driver.SuggestedSalaryPerRace:C0}[/]");
        }

        WriteTable(table, $"Available drivers | Maximum contract: {maximumContractRaces} races");
    }

    private void RenderStaff(TeamSnapshot team)
    {
        var table = CreateTable(
            "Staff member", "Role", "Rating", "Engineering", "Strategy", "Development");
        foreach (StaffSnapshot staff in team.Staff)
        {
            table.AddRow(
                Escape(staff.Name),
                Escape(staff.Role),
                $"[bold green]{staff.Rating}[/]",
                staff.Engineering.ToString(),
                staff.Strategy.ToString(),
                staff.Development.ToString());
        }

        WriteTable(table, "Team staff");
    }

    private void RenderCar(CarSnapshot car)
    {
        var table = CreateTable("Rating", "Value", "Breakdown");
        table.AddRow(
            "Power",
            $"[bold green]{car.Power}[/]",
            FormatBreakdown(car.PowerBreakdown));
        table.AddRow(
            "Aero",
            $"[bold green]{car.Aero}[/]",
            FormatBreakdown(car.AeroBreakdown));
        table.AddRow(
            "Reliability",
            $"[bold green]{car.Reliability}[/]",
            FormatBreakdown(car.ReliabilityBreakdown));
        WriteTable(table, "Car ratings and modifiers");
    }

    private void RenderFacilities(TeamSnapshot team)
    {
        var table = CreateTable("Facility", "Level", "Next upgrade");
        foreach (FacilitySnapshot facility in team.Facilities)
        {
            table.AddRow(
                Escape(facility.Name),
                $"[bold cyan]{facility.Level}[/]",
                $"[yellow]{facility.NextUpgradeCost:C0}[/]");
        }

        WriteTable(table, "Facilities");
    }

    private void RenderDevelopment(TeamSnapshot team)
    {
        if (team.DevelopmentProject is null)
        {
            _console.MarkupLine("[grey]No component development project is active.[/]");
            return;
        }

        _console.Write(
            new Panel(
                new Markup(
                    $"Component: [bold cyan]{Escape(team.DevelopmentProject.Component)}[/]\n" +
                    $"Progress: [bold green]{team.DevelopmentProject.Progress}%[/]"))
            {
                Header = new PanelHeader("Active project"),
                Border = _theme.Border
            });
    }

    private void RenderFinances(FinanceSnapshot? finances)
    {
        if (finances is null)
        {
            _console.MarkupLine("[grey]Financial information is not available.[/]");
            return;
        }

        var table = CreateTable("Category", "Kind", "Amount", "Description");
        foreach (FinancialTransactionSnapshot transaction in finances.Transactions)
        {
            string amountColor = transaction.Kind.Equals(
                "Income", StringComparison.OrdinalIgnoreCase)
                ? "green"
                : "red";
            table.AddRow(
                Escape(transaction.Category),
                Escape(transaction.Kind),
                $"[{amountColor}]{transaction.Amount:C0}[/]",
                Escape(transaction.Description));
        }

        string balanceColor = finances.Bankrupt ? "red" : "green";
        WriteTable(
            table,
            $"Recent transactions | Balance: [{balanceColor}]{finances.Balance:C0}[/]");
        if (finances.Bankrupt)
        {
            _console.MarkupLine("[bold red]Bankruptcy conditions have been met.[/]");
        }
    }

    private void RenderSponsors(IReadOnlyList<SponsorSnapshot>? sponsors)
    {
        if (sponsors is null || sponsors.Count == 0)
        {
            _console.MarkupLine("[grey]There are no active sponsor agreements.[/]");
            return;
        }

        var table = CreateTable("Sponsor", "Payment", "Objective", "Status");
        foreach (SponsorSnapshot sponsor in sponsors)
        {
            string status = sponsor.Paid
                ? "[green]Paid[/]"
                : sponsor.ObjectiveMet
                    ? "[yellow]Payment ready[/]"
                    : "[grey]Waiting[/]";
            table.AddRow(
                Escape(sponsor.Name),
                $"[green]{sponsor.PaymentAmount:C0}[/]",
                Escape(sponsor.ObjectiveDescription),
                status);
        }

        WriteTable(table, "Sponsor agreements");
    }

    private void RenderObjectives(IReadOnlyList<ObjectiveSnapshot>? objectives)
    {
        if (objectives is null || objectives.Count == 0)
        {
            _console.MarkupLine("[grey]There are no active team objectives.[/]");
            return;
        }

        var table = CreateTable("Objective", "Current", "Target", "Status");
        foreach (ObjectiveSnapshot objective in objectives)
        {
            string status = objective.Completed
                ? objective.Evaluated ? "[green]Completed[/]" : "[cyan]On track[/]"
                : "[yellow]Not met[/]";
            table.AddRow(
                Escape(objective.Name),
                objective.CurrentPosition.ToString(),
                objective.TargetPosition.ToString(),
                status);
        }

        WriteTable(table, "Team objectives");
    }

    private void RenderChampionship(SeasonSnapshot? season)
    {
        if (season is null)
        {
            _console.MarkupLine("[grey]A season has not started yet.[/]");
            return;
        }

        string eventStatus = season.CurrentEventIndex < season.Calendar.Count
            ? $"Event {season.CurrentEventIndex + 1}/{season.Calendar.Count}: " +
              Escape(season.Calendar[season.CurrentEventIndex].Name)
            : "Season complete";
        _console.MarkupLine($"[bold yellow]{eventStatus}[/]");

        var driverTable = CreateTable("Rank", "Driver", "Team", "Points", "Wins");
        AddRankedStandings(driverTable, season.DriverStandings, useDriverName: true);
        WriteTable(driverTable, "Driver standings");

        var constructorTable = CreateTable("Rank", "Constructor", "Points", "Wins");
        AddRankedStandings(constructorTable, season.ConstructorStandings, useDriverName: false);
        WriteTable(
            constructorTable,
            $"Constructors standings | Target: P{season.ConstructorsTargetPosition}");

        if (season.Outcome != SeasonOutcome.InProgress)
        {
            string outcomeColor = season.Outcome == SeasonOutcome.Won ? "green" : "red";
            _console.MarkupLine(
                $"[bold {outcomeColor}]{season.Outcome}[/]: " +
                $"{Markup.Escape(season.OutcomeExplanation ?? string.Empty)}");
        }
    }

    private static void AddRankedStandings(
        Table table,
        IReadOnlyList<ChampionshipStandingSnapshot> standings,
        bool useDriverName)
    {
        IEnumerable<(ChampionshipStandingSnapshot Standing, int Rank)> ranked = standings
            .Select((standing, index) => (Standing: standing, Rank: index + 1));
        if (useDriverName)
        {
            ranked = ranked.Take(20);
        }

        foreach (var item in ranked)
        {
            if (useDriverName)
            {
                table.AddRow(
                    item.Rank.ToString(),
                    Escape(item.Standing.Name),
                    Escape(item.Standing.TeamName),
                    item.Standing.Points.ToString(),
                    item.Standing.Wins.ToString());
            }
            else
            {
                table.AddRow(
                    item.Rank.ToString(),
                    Escape(item.Standing.TeamName),
                    item.Standing.Points.ToString(),
                    item.Standing.Wins.ToString());
            }
        }
    }

    private Table CreateTable(params string[] headers)
    {
        var table = new Table()
            .Border(_theme.Ascii ? TableBorder.Ascii : TableBorder.Rounded)
            .BorderColor(_theme.NoColor ? Color.Grey : Color.Blue);
        foreach (string header in headers)
        {
            table.AddColumn($"[bold cyan]{header}[/]");
        }

        return table;
    }

    private void WriteTable(Table table, string title)
    {
        _console.Write(
            new Panel(table)
                .Header($"[bold yellow]{title}[/]")
                .Border(_theme.Border)
                .BorderColor(_theme.NoColor ? Color.Grey : Color.Blue));
    }

    private static string Escape(string value)
    {
        return Markup.Escape(value);
    }

    private static string FormatBreakdown(IReadOnlyList<RatingModifierSnapshot>? breakdown)
    {
        if (breakdown is null || breakdown.Count == 0)
        {
            return "[grey]No modifiers[/]";
        }

        return string.Join(
            "\n",
            breakdown.Select(modifier =>
                $"[grey]{Escape(modifier.Source)}:[/] " +
                $"[{(modifier.Value >= 0 ? "green" : "red")}]" +
                $"{(modifier.Value >= 0 ? "+" : "")}{modifier.Value}[/]"));
    }
}
