using Spectre.Console;

namespace PaddockMaster.Cli;

public static class NavigationPrompt
{
    public static bool PromptYesNo(IAnsiConsole console, string title)
    {
        string choice = console.Prompt(
            new SelectionPrompt<string>()
                .Title(title)
                .AddChoices("Yes", "No"));
        return choice == "Yes";
    }

    public static int PromptRaceSpeed(IAnsiConsole console)
    {
        string choice = console.Prompt(
            new SelectionPrompt<string>()
                .Title("Simulation speed")
                .AddChoices("1x", "2x", "4x", "8x"));
        return choice switch
        {
            "1x" => 1,
            "2x" => 2,
            "4x" => 4,
            "8x" => 8,
            _ => throw new InvalidOperationException(
                $"Unexpected race speed selection: {choice}")
        };
    }
}
