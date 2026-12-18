using PaddockMaster.Core;
using PaddockMaster.Cli.RaceDisplay;
using Spectre.Console;
using Spectre.Console.Rendering;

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
    private List<IRenderable> _items = new();

    public DashboardRenderer(Theme? theme = null, IAnsiConsole? console = null)
    {
        _theme = theme ?? new Theme();
        _console = console ?? AnsiConsole.Console;
    }

    public void Render(GameSnapshot snapshot, DashboardSection section)
    {
        _console.Write(Build(snapshot, section));
    }

    /// <summary>
    /// Builds a dashboard section. With <paramref name="includeHeader"/> off,
    /// the title and calendar strip are left to the screen that hosts it.
    /// </summary>
    public IRenderable Build(
        GameSnapshot snapshot,
        DashboardSection section,
        bool includeHeader = true)
    {
        _items = new List<IRenderable>();
        BuildInto(snapshot, section, includeHeader);
        return new Rows(_items);
    }

    /// <summary>A few lines about the team for the management home screen.</summary>
    public IRenderable BuildSummary(GameSnapshot snapshot)
    {
        TeamSnapshot? team = snapshot.Team;
        if (team is null)
        {
            return new Markup(_theme.Warning("No team has been created yet."));
        }

        SeasonSnapshot? season = snapshot.Season;
        string round = season is null
            ? "Season not started"
            : season.CurrentEventIndex < season.Calendar.Count
                ? $"Round {season.CurrentEventIndex + 1}/{season.Calendar.Count} " +
                  season.Calendar[season.CurrentEventIndex].Name
                : $"Season over: {season.Outcome}";
        string practice = season is not null &&
            season.CurrentEventIndex < season.Calendar.Count
                ? season.Calendar[season.CurrentEventIndex].Practice is PracticeResultSnapshot done
                    ? $"{done.Focus} +{done.RatingBonus}"
                    : "not run"
                : "-";
        string budget = team.Finances?.Bankrupt == true
            ? _theme.Bad($"{team.Budget:C0} BANKRUPT")
            : _theme.Good($"{team.Budget:C0}");
        var lines = new List<string>
        {
            $"{_theme.Header(team.Name.ToUpperInvariant())}   {_theme.Muted("phase")} " +
            $"{Escape(PhaseName(snapshot.Phase))}",
            $"{_theme.Muted("budget")} {budget}   {_theme.Muted("drivers")} {team.Drivers.Count}   " +
            $"{_theme.Muted("staff")} {team.Staff.Count}   {_theme.Muted("facilities")} {team.Facilities.Count}",
            $"{_theme.Muted("season")} {Escape(round)}   {_theme.Muted("practice")} {Escape(practice)}"
        };
        if (NextCircuit(season) is Circuit circuit)
        {
            string keys = string.Join(
                ", ",
                circuit.Character.KeyAttributes()
                    .Select(attribute => CarAttributes.DisplayName(attribute).ToLowerInvariant()));
            lines.Add(
                $"{_theme.Muted("next track")} {Escape(circuit.Name)}: " +
                $"{Escape(circuit.Character.Traits)}");
            lines.Add($"{_theme.Muted("car needs")} {Escape(keys)}");
        }

        if (team.Development is CarDevelopmentSnapshot development)
        {
            string projects = development.Projects.Count == 0
                ? "no projects running"
                : string.Join(", ", development.Projects.Select(project =>
                    $"{project.PartName} {project.Spec} ({project.RacesRemaining} to go)"));
            lines.Add($"{_theme.Muted("development")} {Escape(projects)}");
            PartSnapshot[] worn = development.Parts.Where(part => part.Risk != "low").ToArray();
            if (worn.Length > 0)
            {
                lines.Add(
                    $"{_theme.Muted("parts")} " +
                    string.Join(", ", worn.Select(part => part.Risk == "HIGH"
                        ? _theme.Bad($"{part.Name} {part.Condition}%")
                        : _theme.Warning($"{part.Name} {part.Condition}%"))));
            }
        }

        return new Markup(string.Join(Environment.NewLine, lines));
    }

    public static string PhaseName(GamePhase phase)
    {
        return phase switch
        {
            GamePhase.TeamCreation => "Team creation",
            GamePhase.Management => "Management",
            GamePhase.RaceWeekend => "Race weekend",
            GamePhase.BetweenRaces => "Between races",
            _ => phase.ToString()
        };
    }

    private void BuildInto(GameSnapshot snapshot, DashboardSection section, bool includeHeader)
    {
        if (includeHeader)
        {
            if (_theme.Ascii)
            {
                EmitLine(_theme.Header("=== PADDOCK MASTER ==="));
            }
            else
            {
                Emit(
                    new Rule(_theme.Header("PADDOCK MASTER"))
                        .RuleStyle(new Style(_theme.BorderColor)));
            }

            EmitLine(
                _theme.Header($"== {GetSectionTitle(section)} =="));
        }

        if (snapshot.Team is null)
        {
            EmitLine("[yellow]No team has been created yet.[/]");
            return;
        }

        if (includeHeader && snapshot.Calendar is not null && section != DashboardSection.Calendar)
        {
            foreach (string line in new CalendarRenderer(_theme, _console).BuildStrip(snapshot.Calendar))
            {
                EmitLine(line);
            }
        }

        switch (section)
        {
            case DashboardSection.Overview:
                RenderOverview(snapshot);
                break;
            case DashboardSection.Calendar:
                if (snapshot.Calendar is not null)
                {
                    Emit(new CalendarRenderer(_theme, _console).BuildTable(snapshot.Calendar));
                }
                break;
            case DashboardSection.Drivers:
                RenderDrivers(snapshot.Team);
                break;
            case DashboardSection.DriverMarket:
                RenderDriverMarket(snapshot.DriverMarket, snapshot.MaximumContractSeasons);
                break;
            case DashboardSection.Staff:
                RenderStaff(snapshot.Team);
                break;
            case DashboardSection.Car:
                RenderCar(snapshot.Team.Car, NextCircuit(snapshot.Season));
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
            DashboardSection.Development => "Parts & development",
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
                $"Phase: [bold rgb(255,214,128)]{snapshot.Phase}[/]\n" +
                $"Available budget: [bold green]{team.Budget:C0}[/]\n" +
                $"Season: [bold rgb(255,214,128)]{seasonProgress}[/]\n" +
                $"Race weekend practice: [bold rgb(255,214,128)]{practiceStatus}[/]\n" +
                $"Drivers: [bold]{team.Drivers.Count}[/]   " +
                $"Staff: [bold]{team.Staff.Count}[/]   " +
                $"Facilities: [bold]{team.Facilities.Count}[/]"))
        {
            Header = new PanelHeader("Team"),
            Border = _theme.Border
        };

        Emit(overview);

        if (team.Finances?.Bankrupt == true)
        {
            EmitLine("[bold red]The team is bankrupt.[/]");
        }

        if (team.DevelopmentProject is not null)
        {
            EmitLine(
                $"[bold rgb(255,214,128)]Active development:[/] " +
                $"{Escape(team.DevelopmentProject.Component)} " +
                $"([rgb(255,214,128)]{team.DevelopmentProject.Progress}%[/])");
        }
    }

    private void RenderDrivers(TeamSnapshot team)
    {
        var table = CreateTable(
            "Driver", "Pace", "Potential range", "Salary / race", "Seasons left", "Release fee");
        foreach (DriverSnapshot driver in team.Drivers)
        {
            DriverContractSnapshot? contract = team.DriverContracts?
                .FirstOrDefault(item => item.DriverId == driver.Id);
            table.AddRow(
                Escape(driver.Name),
                $"[bold green]{driver.Pace}[/]",
                $"[yellow]{driver.Potential.Minimum}-{driver.Potential.Maximum}[/]",
                contract is null ? "[grey]Unavailable[/]" : $"[green]{contract.SalaryPerRace:C0}[/]",
                contract?.SeasonsRemaining.ToString() ?? "[grey]-[/]",
                contract is null ? "[grey]-[/]" : $"[yellow]{contract.ReleaseFee:C0}[/]");
        }

        WriteTable(table, "Driver lineup and contracts");
    }

    private void RenderDriverMarket(
        IReadOnlyList<DriverMarketSnapshot>? market,
        int maximumContractSeasons)
    {
        if (market is null || market.Count == 0)
        {
            EmitLine("[grey]No drivers are currently available in the market.[/]");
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

        WriteTable(
            table,
            maximumContractSeasons > 0
                ? $"Available drivers | Maximum contract: {maximumContractSeasons} seasons"
                : "Available drivers | Signing opens when the next season is set up");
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

    private void RenderCar(CarSnapshot car, Circuit? nextCircuit)
    {
        var table = CreateTable("Family", "Value", "Breakdown");
        table.AddRow(
            "Power",
            $"[bold green]{car.Power}[/]",
            FormatBreakdown(car.PowerBreakdown));
        table.AddRow(
            "Aero",
            $"[bold green]{car.Aero}[/]",
            FormatBreakdown(car.AeroBreakdown));
        if (car.Chassis is int chassis)
        {
            table.AddRow("Chassis", $"[bold green]{chassis}[/]", "[grey]Half of power and aero work[/]");
        }

        table.AddRow(
            "Reliability",
            $"[bold green]{car.Reliability}[/]",
            FormatBreakdown(car.ReliabilityBreakdown));
        WriteTable(table, "Car ratings and modifiers");

        if (car.Attributes is not CarAttributes attributes)
        {
            return;
        }

        IReadOnlyList<CarAttribute> key = nextCircuit?.Character.KeyAttributes()
            ?? Array.Empty<CarAttribute>();
        var detail = CreateTable("Attribute", "Value", "", "Race effect");
        foreach (CarAttribute attribute in CarAttributes.All)
        {
            int value = attributes[attribute];
            bool matters = key.Contains(attribute);
            string name = CarAttributes.DisplayName(attribute);
            detail.AddRow(
                matters ? _theme.Good($"> {name}") : $"  {Escape(name)}",
                RatingColour(value),
                Bar(value),
                $"[grey]{Escape(CarAttributes.RaceEffect(attribute))}[/]");
        }

        string title = nextCircuit is null
            ? "Car attributes"
            : $"Car attributes ({Escape(nextCircuit.Name)}: > matters most)";
        WriteTable(detail, title);
    }

    private static Circuit? NextCircuit(SeasonSnapshot? season)
    {
        return season is not null && season.CurrentEventIndex < season.Calendar.Count
            ? SeasonCalendar.Find(season.Calendar[season.CurrentEventIndex].Name)
            : null;
    }

    private string RatingColour(int value)
    {
        string text = value.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return value >= 75 ? _theme.Good(text) : value >= 55 ? text : _theme.Bad(text);
    }

    private string Bar(int value)
    {
        int filled = Math.Clamp((value + 5) / 10, 0, 10);
        string full = _theme.Ascii ? "#" : "\u2588";
        string empty = _theme.Ascii ? "." : "\u2591";
        string lit = string.Concat(Enumerable.Repeat(full, filled));
        string unlit = string.Concat(Enumerable.Repeat(empty, 10 - filled));
        return _theme.NoColor
            ? lit + unlit
            : $"[rgb(255,176,0)]{lit}[/][rgb(150,100,0)]{unlit}[/]";
    }

    private void RenderFacilities(TeamSnapshot team)
    {
        var table = CreateTable("Facility", "Level", "Next upgrade");
        foreach (FacilitySnapshot facility in team.Facilities)
        {
            table.AddRow(
                Escape(facility.Name),
                $"[bold rgb(255,214,128)]{facility.Level}[/]",
                $"[yellow]{facility.NextUpgradeCost:C0}[/]");
        }

        WriteTable(table, "Facilities");
    }

    private void RenderDevelopment(TeamSnapshot team)
    {
        if (team.Development is CarDevelopmentSnapshot development)
        {
            var parts = CreateTable("Part", "Spec", "Condition", "Races left", "Risk", "New part");
            foreach (PartSnapshot part in development.Parts)
            {
                parts.AddRow(
                    Escape(part.Name),
                    Escape(part.Spec),
                    $"{part.Condition}%",
                    part.RacesLeft.ToString(),
                    part.Risk == "HIGH" ? "[red]HIGH[/]" : Escape(part.Risk),
                    $"{part.ReplaceCost:C0}");
            }

            WriteTable(parts, "Parts");
            if (development.Projects.Count == 0)
            {
                EmitLine($"[grey]No part projects running ({development.Slots} slots free).[/]");
            }
            else
            {
                var projects = CreateTable("Project", "Changes", "Races to go", "Success");
                foreach (PartProjectSnapshot project in development.Projects)
                {
                    projects.AddRow(
                        Escape($"{project.PartName} {project.Spec} {project.SpecName}"),
                        Escape(project.Changes),
                        project.RacesRemaining.ToString(),
                        $"{project.SuccessChance}%");
                }

                WriteTable(projects, $"Projects {development.Projects.Count}/{development.Slots}");
            }
        }

        if (team.DevelopmentProject is null)
        {
            if (team.Development is not null)
            {
                return;
            }

            EmitLine("[grey]No component development project is active.[/]");
            return;
        }

        Emit(
            new Panel(
                new Markup(
                    $"Component: [bold rgb(255,214,128)]{Escape(team.DevelopmentProject.Component)}[/]\n" +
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
            EmitLine("[grey]Financial information is not available.[/]");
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
            EmitLine("[bold red]Bankruptcy conditions have been met.[/]");
        }
    }

    private void RenderSponsors(IReadOnlyList<SponsorSnapshot>? sponsors)
    {
        if (sponsors is null || sponsors.Count == 0)
        {
            EmitLine("[grey]There are no active sponsor agreements.[/]");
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
            EmitLine("[grey]There are no active team objectives.[/]");
            return;
        }

        var table = CreateTable("Objective", "Current", "Target", "Status");
        foreach (ObjectiveSnapshot objective in objectives)
        {
            string status = objective.Completed
                ? objective.Evaluated ? "[green]Completed[/]" : "[rgb(255,214,128)]On track[/]"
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
            EmitLine("[grey]A season has not started yet.[/]");
            return;
        }

        string eventStatus = season.CurrentEventIndex < season.Calendar.Count
            ? $"Event {season.CurrentEventIndex + 1}/{season.Calendar.Count}: " +
              Escape(season.Calendar[season.CurrentEventIndex].Name)
            : "Season complete";
        EmitLine($"[bold rgb(255,214,128)]{eventStatus}[/]");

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
            EmitLine(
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
            .Border(_theme.TableBorder)
            .BorderColor(_theme.BorderColor);
        foreach (string header in headers)
        {
            table.AddColumn($"[bold rgb(255,214,128)]{header}[/]");
        }

        return table;
    }

    private void WriteTable(Table table, string title)
    {
        Emit(
            new Panel(table)
                .Header($"[bold rgb(255,214,128)]{title}[/]")
                .Border(_theme.Border)
                .BorderColor(_theme.BorderColor));
    }

    private void Emit(IRenderable renderable)
    {
        _items.Add(renderable);
    }

    private void EmitLine(string markup)
    {
        _items.Add(new Markup(markup));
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
