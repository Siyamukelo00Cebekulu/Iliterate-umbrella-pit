using Spectre.Console;
using Spectre.Console.Rendering;

namespace PaddockMaster.Cli.RaceDisplay.Tutorial;

/// <summary>The tutorial's card, drawn under the pit wall in a fixed height.</summary>
public static class TutorialCard
{
    /// <summary>Rows the card takes: two borders, two lines of text, the task and a hint.</summary>
    public const int Height = 6;

    public static IRenderable Build(Theme theme, TutorialStep step, int number, int count, bool paused, int width)
    {
        int inner = Math.Max(10, width - 4);
        string separator = theme.Ascii ? " - " : " · ";
        string arrow = theme.Ascii ? ">" : "▶";
        var lines = new List<string>();
        foreach (string line in step.Lines.Take(2))
        {
            lines.Add(Markup.Escape(PitWallScreenRenderer.Fit(line, inner)));
        }

        while (lines.Count < 2)
        {
            lines.Add(string.Empty);
        }

        lines.Add(theme.Header(PitWallScreenRenderer.Fit($"{arrow} {step.Task}", inner)));
        lines.Add(theme.Muted(PitWallScreenRenderer.Fit(
            step.PausesRace && paused
                ? "The race waits for you. Type quit twice to leave the tutorial."
                : "The race is running. Type quit twice to leave the tutorial.",
            inner)));

        var panel = new Panel(new Markup(string.Join(Environment.NewLine, lines)))
            .Header(theme.Section($"TUTORIAL{separator}{number}/{count}{separator}{step.Title}"))
            .Border(theme.FrameBorder)
            .BorderColor(theme.BorderColor);
        panel.Expand = true;
        panel.Height = Height;
        return panel;
    }
}
