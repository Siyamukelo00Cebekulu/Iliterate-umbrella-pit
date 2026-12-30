using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Cli.Screens;
using PaddockMaster.Cli.Title;
using Spectre.Console;

namespace PaddockMaster.Cli.Help;

/// <summary>Runs the help overlay full screen until the player closes it.</summary>
public static class HelpBrowser
{
    public static void Run(
        IAnsiConsole console,
        IKeyReader keys,
        HelpContent content,
        Theme theme,
        string? topic = null)
    {
        var overlay = new HelpOverlay(content, theme);
        overlay.Open(topic);
        int width = Math.Max(40, console.Profile.Width);
        // One line short of the terminal so the frame never scrolls it.
        int height = Math.Clamp(console.Profile.Height - 1, 12, GameWindow.Height);
        console.Clear(true);
        console.Live(new AmberTint(overlay.Build(width, height), !theme.NoColor)).Start(context =>
        {
            context.Refresh();
            while (overlay.HandleKey(keys.ReadKey()))
            {
                context.UpdateTarget(new AmberTint(overlay.Build(width, height), !theme.NoColor));
            }
        });
    }
}
