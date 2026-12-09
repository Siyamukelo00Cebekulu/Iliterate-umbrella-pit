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
}
