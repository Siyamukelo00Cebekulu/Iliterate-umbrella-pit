using PaddockMaster.Cli;
using Spectre.Console.Testing;

namespace PaddockMaster.Tests;

public sealed class NavigationPromptTests
{
    [Fact]
    public void PromptDefaultsToYesWhenAccepted()
    {
        var console = new TestConsole().Interactive();
        console.Input.PushKey(ConsoleKey.Enter);

        bool choice = NavigationPrompt.PromptYesNo(console, "Continue?");

        Assert.True(choice);
    }

    [Fact]
    public void ArrowDownSelectsNo()
    {
        var console = new TestConsole().Interactive();
        console.Input.PushKey(ConsoleKey.DownArrow);
        console.Input.PushKey(ConsoleKey.Enter);

        bool choice = NavigationPrompt.PromptYesNo(console, "Continue?");

        Assert.False(choice);
    }
}
