using Spectre.Console;
using Spectre.Console.Rendering;

namespace PaddockMaster.Cli.RaceDisplay.Tutorial;

/// <summary>The tutorial's card, drawn under the pit wall in a fixed height.</summary>
public static class TutorialCard
{
    /// <summary>Rows the card takes: two borders, two lines of text, the task and a hint.</summary>
    public const int Height = 6;

    private const string Running = "The race is running. To leave: ENTER, Race, Leave the race.";

    /// <summary>The same rows between two cards: the screen above keeps its size, and the player knows more is coming.</summary>
    public static IRenderable BuildBetween(Theme theme, int done, int count, int width, string running = Running)
    {
        int inner = Math.Max(10, width - 4);
        return Frame(
            theme,
            done == 0 ? "STARTING" : $"{done}/{count}{Separator(theme)}DONE",
            new[] { theme.Muted(PitWallScreenRenderer.Fit("The next card comes up here soon.", inner)), string.Empty, string.Empty, theme.Muted(PitWallScreenRenderer.Fit(running, inner)) });
    }

    private static string Separator(Theme theme) => theme.Ascii ? " - " : " · ";

    private static IRenderable Frame(Theme theme, string title, IEnumerable<string> lines)
    {
        var panel = new Panel(new Markup(string.Join(Environment.NewLine, lines)))
            .Header(theme.TutorialHeading($" TUTORIAL{Separator(theme)}{title} "))
            .Border(theme.FrameBorder)
            .BorderColor(theme.BorderColor);
        panel.Expand = true;
        panel.Height = Height;
        return panel;
    }

    public static IRenderable Build(
        Theme theme,
        TutorialStep step,
        int number,
        int count,
        bool paused,
        int width,
        string waiting = "The race waits for you. To leave: ENTER, Race, Leave the race.",
        string running = Running)
    {
        int inner = Math.Max(10, width - 4);
        string arrow = theme.Ascii ? ">" : "▶";
        var lines = new List<string>();
        foreach (string line in step.Lines.Take(2))
        {
            lines.Add(Highlight(theme, line, inner, Markup.Escape));
        }

        while (lines.Count < 2)
        {
            lines.Add(string.Empty);
        }

        lines.Add(Highlight(theme, $"{arrow} {step.Task}", inner, theme.Header));
        lines.Add(theme.Muted(PitWallScreenRenderer.Fit(
            step.PausesRace && paused ? waiting : running,
            inner)));

        return Frame(theme, $"{number}/{count}{Separator(theme)}{step.Title}", lines);
    }

    /// <summary>The text as the player reads it, without the highlight marks.</summary>
    public static string Plain(string text) => string.Concat(Parse(text).Select(part => part.Text));

    /// <summary>
    /// Colours <c>{place}</c> marks as somewhere to look and <c>`key`</c> marks
    /// as something to press; the rest gets <paramref name="plain"/>. A line too
    /// wide for the card is cut and shown without highlights.
    /// </summary>
    public static string Highlight(Theme theme, string text, int width, Func<string, string> plain)
    {
        string visible = Plain(text);
        if (visible.Length > width)
        {
            return plain(PitWallScreenRenderer.Fit(visible, width));
        }

        return string.Concat(Parse(text).Select(part => part.Mark switch
        {
            '{' => theme.Look(part.Text),
            '`' => theme.Key(part.Text),
            _ => part.Text.Length == 0 ? string.Empty : plain(part.Text)
        }));
    }

    private static IEnumerable<(char Mark, string Text)> Parse(string text)
    {
        int index = 0;
        while (index < text.Length)
        {
            int open = text.IndexOfAny(new[] { '{', '`' }, index);
            if (open < 0)
            {
                yield return ('\0', text[index..]);
                yield break;
            }

            char close = text[open] == '{' ? '}' : '`';
            int end = text.IndexOf(close, open + 1);
            if (end < 0)
            {
                yield return ('\0', text[index..]);
                yield break;
            }

            yield return ('\0', text[index..open]);
            yield return (text[open], text[(open + 1)..end]);
            index = end + 1;
        }
    }
}
