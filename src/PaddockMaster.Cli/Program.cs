using PaddockMaster.Cli;
using PaddockMaster.Core;
using Spectre.Console;

int seed = 2026;
string teamName = "Northstar Racing";
string savePath = "save.json";

for (int index = 0; index < args.Length - 1; index++)
{
    switch (args[index])
    {
        case "--seed" when int.TryParse(args[index + 1], out int parsedSeed):
            seed = parsedSeed;
            index++;
            break;
        case "--name":
            teamName = args[index + 1];
            index++;
            break;
        case "--save":
            savePath = args[index + 1];
            index++;
            break;
    }
}

string contentPath = Path.Combine(AppContext.BaseDirectory, "content", "name-pools.json");
NamePools pools = ContentLoader.LoadNamePools(contentPath);
GameSession session = GameSession.Create(seed, pools);
CommandResult created = session.Execute(new CreateTeamCommand(teamName));

if (!created.Succeeded)
{
    AnsiConsole.MarkupLine($"[red]Error:[/] {created.Error}");
    return 1;
}

GameStore.Save(savePath, session.State);

var renderer = new DashboardRenderer();
while (true)
{
    renderer.Render(session.GetSnapshot());

    if (Console.IsInputRedirected)
    {
        break;
    }

    var choices = new List<string>
    {
        "Refresh dashboard",
        "Save team"
    };

    if (session.State.Phase == GamePhase.TeamCreation)
    {
        choices.Insert(1, "Advance to Management");
    }
    else if (session.State.Phase == GamePhase.Management)
    {
        choices.Add("Allocate R&D");
        if (session.State.Season is null)
        {
            choices.Add("Start season");
        }
        else
        {
            if (session.State.Season.CurrentEventIndex < session.State.Season.Calendar.Count &&
                !session.State.Season.Calendar[session.State.Season.CurrentEventIndex].RaceCompleted)
            {
                choices.Add("Continue race weekend");
            }
            else
            {
                choices.Add("Continue between-races");
            }
        }
        choices.Add("Apply recurring costs");
        choices.Add("Process sponsor payments");
    }
    else if (session.State.Phase == GamePhase.RaceWeekend)
    {
        if (session.State.Season is not null)
        {
            choices.Add("Complete current race");
        }
        choices.Add("Run demo race");
        choices.Add("Return to Management");
    }
    else if (session.State.Phase == GamePhase.BetweenRaces)
    {
        choices.Add("Advance to next season event");
        choices.Add("Apply recurring costs");
        choices.Add("Process sponsor payments");
        choices.Add("Return to Management");
    }
    choices.Add("Exit");

    string choice = AnsiConsole.Prompt(
        new SelectionPrompt<string>()
            .Title("[grey]Navigation[/]")
            .AddChoices(choices));

    if (choice == "Exit")
    {
        break;
    }

    if (choice == "Refresh dashboard")
    {
        continue;
    }

    if (choice == "Apply recurring costs")
    {
        CommandResult result = session.Execute(
            new ApplyRecurringCostsCommand());
        if (result.Succeeded)
        {
            AnsiConsole.MarkupLine("[green]Recurring costs applied.[/] ");
        }
        else
        {
            AnsiConsole.MarkupLine(
                $"[yellow]{Markup.Escape(result.Error ?? "Unable to apply costs.")}[/]");
        }
        AnsiConsole.Confirm("Press Enter to continue");
        continue;
    }

    if (choice == "Process sponsor payments")
    {
        CommandResult result = session.Execute(
            new ProcessSponsorPaymentsCommand());
        if (result.Succeeded)
        {
            AnsiConsole.MarkupLine("[green]Sponsor payments processed.[/] ");
        }
        else
        {
            AnsiConsole.MarkupLine(
                $"[yellow]{Markup.Escape(result.Error ?? "Unable to process sponsors.")}[/]");
        }
        AnsiConsole.Confirm("Press Enter to continue");
        continue;
    }

    if (choice == "Continue between-races")
    {
        CommandResult advanced = session.Execute(
            new AdvancePhaseCommand(GamePhase.BetweenRaces));
        if (advanced.Succeeded)
        {
            AnsiConsole.MarkupLine("[green]Returned to Between Races.[/] ");
        }
        else
        {
            AnsiConsole.MarkupLine(
                $"[yellow]{Markup.Escape(advanced.Error ?? "Unable to enter Between Races.")}[/]");
        }
        AnsiConsole.Confirm("Press Enter to continue");
        continue;
    }

    if (choice == "Continue race weekend")
    {
        CommandResult advanced = session.Execute(
            new AdvancePhaseCommand(GamePhase.RaceWeekend));
        if (advanced.Succeeded)
        {
            AnsiConsole.MarkupLine("[green]Returned to Race Weekend.[/] ");
        }
        else
        {
            AnsiConsole.MarkupLine(
                $"[yellow]{Markup.Escape(advanced.Error ?? "Unable to return to Race Weekend.")}[/]");
        }
        AnsiConsole.Confirm("Press Enter to continue");
        continue;
    }

    if (choice == "Start season")
    {
        CommandResult started = session.Execute(
            new StartSeasonCommand(8, 8));
        if (started.Succeeded)
        {
            AnsiConsole.MarkupLine("[green]Season started.[/] Constructors target: P8. Driver objective: P8.");
        }
        else
        {
            AnsiConsole.MarkupLine(
                $"[yellow]{Markup.Escape(started.Error ?? "Unable to start season.")}[/]");
        }

        AnsiConsole.Confirm("Press Enter to continue");
        continue;
    }

    if (choice == "Complete current race")
    {
        CommandResult completed = session.Execute(
            new CompleteCurrentSeasonRaceCommand());
        if (completed.Succeeded)
        {
            AnsiConsole.MarkupLine("[green]The current race has been added to the championship.[/]");
        }
        else
        {
            AnsiConsole.MarkupLine(
                $"[yellow]{Markup.Escape(completed.Error ?? "Unable to complete race.")}[/]");
        }

        AnsiConsole.Confirm("Press Enter to continue");
        continue;
    }

    if (choice == "Advance to next season event")
    {
        CommandResult advanced = session.Execute(
            new AdvanceToNextSeasonEventCommand());
        if (advanced.Succeeded)
        {
            AnsiConsole.MarkupLine("[green]Advanced to the next season event.[/] ");
        }
        else
        {
            AnsiConsole.MarkupLine(
                $"[yellow]{Markup.Escape(advanced.Error ?? "Unable to advance.")}[/]");
        }

        AnsiConsole.Confirm("Press Enter to continue");
        continue;
    }

    if (choice == "Allocate R&D")
    {
        int power = AnsiConsole.Prompt(
            new TextPrompt<int>("Power allocation percentage:")
                .Validate(value => value is >= 0 and <= 100));
        int aero = AnsiConsole.Prompt(
            new TextPrompt<int>("Aero allocation percentage:")
                .Validate(value => value is >= 0 and <= 100));
        int reliability = 100 - power - aero;

        if (reliability < 0)
        {
            AnsiConsole.MarkupLine("[yellow]Power and aero totals must not exceed 100.[/]");
        }
        else
        {
            CommandResult allocated = session.Execute(
                new AllocateRdCommand(power, aero, reliability));
            if (allocated.Succeeded)
            {
                AnsiConsole.MarkupLine(
                    $"[green]Allocated[/] {power}% power, {aero}% aero, {reliability}% reliability.");
            }
            else
            {
                AnsiConsole.MarkupLine(
                    $"[yellow]{Markup.Escape(allocated.Error ?? "Unable to allocate R&D.")}[/]");
            }
        }

        AnsiConsole.Confirm("Press Enter to continue");
        continue;
    }

    if (choice == "Save team")
    {
        GameStore.Save(savePath, session.State);
        AnsiConsole.MarkupLine(
            $"[green]Saved[/] to {Markup.Escape(Path.GetFullPath(savePath))}");
        AnsiConsole.Confirm("Press Enter to continue");
        continue;
    }

    if (choice == "Run demo race")
    {
        string speed = AnsiConsole.Prompt(
            new SelectionPrompt<string>()
                .Title("Simulation speed")
                .AddChoices("Fast", "Normal", "Slow"));
        int delay = speed switch
        {
            "Fast" => 25,
            "Slow" => 300,
            _ => 100
        };

        var raceViewer = new RaceViewer();
        raceViewer.Run(20, delay);
        AnsiConsole.Confirm("Press Enter to return");
        continue;
    }

    if (choice == "Advance to Management")
    {
        CommandResult advanced = session.Execute(
            new AdvancePhaseCommand(GamePhase.Management));
        if (advanced.Succeeded)
        {
            AnsiConsole.MarkupLine("[green]Advanced to Management.[/]");
        }
        else
        {
            AnsiConsole.MarkupLine(
                $"[yellow]{Markup.Escape(advanced.Error ?? "Unable to advance.")}[/]");
        }

        AnsiConsole.Confirm("Press Enter to continue");
    }

    if (choice == "Return to Management")
    {
        CommandResult advanced = session.Execute(
            new AdvancePhaseCommand(GamePhase.Management));
        if (advanced.Succeeded)
        {
            AnsiConsole.MarkupLine("[green]Returned to Management.[/] ");
        }
        else
        {
            AnsiConsole.MarkupLine(
                $"[yellow]{Markup.Escape(advanced.Error ?? "Unable to return to Management.")}[/]");
        }
        AnsiConsole.Confirm("Press Enter to continue");
    }
}

return 0;
