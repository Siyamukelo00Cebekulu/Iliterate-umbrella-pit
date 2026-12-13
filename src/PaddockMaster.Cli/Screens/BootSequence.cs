using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Core;
using Spectre.Console;
using Spectre.Console.Rendering;

namespace PaddockMaster.Cli.Screens;

/// <summary>
/// The hand-over from the title to Team HQ: the frame powers on like a CRT
/// (a line that opens into the double frame), then the pit wall systems type
/// out the career they are loading. About a second and a half; any key skips.
/// </summary>
public static class BootSequence
{
    public const int Width = 80;
    public const int Height = 23;
    private const int OpenFrames = 6;
    private const int CharactersPerFrame = 6;

    /// <summary>The lines the systems type out for this career.</summary>
    public static IReadOnlyList<string> Report(GameSnapshot snapshot)
    {
        TeamSnapshot? team = snapshot.Team;
        SeasonSnapshot? season = snapshot.Season;
        string round = season is null
            ? "PRE-SEASON"
            : season.CurrentEventIndex >= season.Calendar.Count
                ? "SEASON COMPLETE"
                : $"ROUND {season.CurrentEventIndex + 1} OF {season.Calendar.Count} · " +
                  SeasonCalendar.Find(season.Calendar[season.CurrentEventIndex].Name).Name.ToUpperInvariant();
        return new[]
        {
            "PADDOCK MASTER · PIT WALL SYSTEMS",
            string.Empty,
            Row("LINK TEAM", team?.Name.ToUpperInvariant() ?? "NEW TEAM"),
            Row("SEASON", round),
            Row("BUDGET", team is null ? "--" : CarPartsRenderer.Money(team.Budget)),
            Row("DRIVERS", team is null ? "0" : team.Drivers.Count.ToString()),
            Row("STAFF ON STATION", team is null ? "0" : team.Staff.Count.ToString()),
            Row("TELEMETRY", "OK"),
            string.Empty,
            "> ENTERING TEAM HQ"
        };
    }

    /// <summary>Every frame of the sequence, as lines of markup <see cref="Width"/> wide.</summary>
    public static IEnumerable<IReadOnlyList<string>> Frames(GameSnapshot snapshot, Theme theme)
    {
        // Power on: a bright line across the middle that opens to the full frame.
        for (int frame = 0; frame <= OpenFrames; frame++)
        {
            int half = (Height - 2) * frame / (OpenFrames * 2);
            yield return Frame(theme, Array.Empty<string>(), half);
        }

        IReadOnlyList<string> report = Report(snapshot);
        int total = report.Sum(line => line.Length);
        for (int typed = 0; typed <= total + CharactersPerFrame; typed += CharactersPerFrame)
        {
            yield return Frame(theme, Typed(report, typed), (Height - 2) / 2);
        }
    }

    /// <summary>Plays the sequence; returns early when <paramref name="skip"/> says a key was pressed.</summary>
    public static void Play(IAnsiConsole console, GameSnapshot snapshot, Theme theme, Func<bool> skip, Action<TimeSpan> sleep)
    {
        IReadOnlyList<string>[] frames = Frames(snapshot, theme).ToArray();
        console.Live(Render(frames[0], theme)).Start(context =>
        {
            foreach (IReadOnlyList<string> frame in frames)
            {
                context.UpdateTarget(Render(frame, theme));
                context.Refresh();
                if (skip())
                {
                    return;
                }

                sleep(TimeSpan.FromMilliseconds(28));
            }

            sleep(TimeSpan.FromMilliseconds(350));
        });
    }

    private static IRenderable Render(IReadOnlyList<string> frame, Theme theme) =>
        new AmberTint(new Markup(string.Join("\n", frame)), !theme.NoColor);

    private static string Row(string name, string value) =>
        $"> {name} {new string('.', Math.Max(2, 22 - name.Length))} {value}";

    private static IReadOnlyList<string> Typed(IReadOnlyList<string> report, int characters)
    {
        var lines = new List<string>();
        foreach (string line in report)
        {
            if (characters <= 0)
            {
                break;
            }

            lines.Add(line.Length <= characters ? line : line[..characters]);
            characters -= Math.Max(1, line.Length);
        }

        return lines;
    }

    /// <summary>The frame opened <paramref name="half"/> rows above and below the middle, with the typed text inside.</summary>
    private static IReadOnlyList<string> Frame(Theme theme, IReadOnlyList<string> text, int half)
    {
        int middle = Height / 2;
        int top = middle - half - 1;
        int bottom = middle + half + 1;
        (char h, char v, char tl, char tr, char bl, char br) = theme.Ascii
            ? ('=', '|', '+', '+', '+', '+')
            : ('═', '║', '╔', '╗', '╚', '╝');
        int textTop = middle - 6;
        var lines = new List<string>(Height);
        for (int row = 0; row < Height; row++)
        {
            if (half == 0 && row == middle)
            {
                lines.Add(theme.Header(new string(h, Width)));
            }
            else if (half > 0 && (row == top || row == bottom))
            {
                lines.Add(Markup.Escape(row == top
                    ? tl + new string(h, Width - 2) + tr
                    : bl + new string(h, Width - 2) + br));
            }
            else if (half > 0 && row > top && row < bottom)
            {
                int index = row - textTop;
                string inner = index >= 0 && index < text.Count
                    ? Style(theme, index, text[index])
                    : string.Empty;
                lines.Add(Markup.Escape(v.ToString()) + "  " + TextBlocks.PadMarkup(inner, Width - 4) + Markup.Escape(v.ToString()));
            }
            else
            {
                lines.Add(new string(' ', Width));
            }
        }

        return lines;
    }

    private static string Style(Theme theme, int index, string text) => index switch
    {
        0 => theme.Header(text),
        _ when text.StartsWith("> ENTERING", StringComparison.Ordinal) => theme.Good(text),
        _ => Markup.Escape(text)
    };
}
