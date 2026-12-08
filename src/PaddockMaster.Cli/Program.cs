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

    string choice = AnsiConsole.Prompt(
        new SelectionPrompt<string>()
            .Title("[grey]Navigation[/]")
            .AddChoices(
                "Refresh dashboard",
                "Advance to Management",
                "Allocate R&D",
                "Run demo race",
                "Save team",
                "Exit"));

    if (choice == "Exit")
    {
        break;
    }

    if (choice == "Refresh dashboard")
    {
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
}

return 0;
