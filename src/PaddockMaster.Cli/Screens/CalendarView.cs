using System.Globalization;
using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Core;
using Spectre.Console;

namespace PaddockMaster.Cli.Screens;

/// <summary>
/// The calendar with the circuit beside it: the rounds on the left, and the
/// map and result of the round under the cursor on the right. UP/DOWN move
/// one round at a time through every season played, oldest first, so going
/// up past round 1 lands on the last round of the season before.
/// </summary>
public sealed partial class CalendarView
{
    /// <summary>Width of the circuit panel on the right.</summary>
    public const int SideWidth = 34;

    public const string Hints = "LEFT/RIGHT tab  UP/DOWN round  ENTER race summary  ESC back";

    private readonly Theme _theme;

    public CalendarView(Theme theme)
    {
        _theme = theme;
    }

    /// <summary>
    /// The seasons to browse, oldest first: the career's finished seasons,
    /// then the current one (a preview before it starts).
    /// </summary>
    public static IReadOnlyList<CalendarSnapshot> Seasons(GameSnapshot snapshot) =>
        (snapshot.History ?? Array.Empty<PastSeasonSnapshot>())
            .Select(season => season.Calendar)
            .Append(snapshot.Calendar)
            .OfType<CalendarSnapshot>()
            .Where(calendar => calendar.Rows.Count > 0)
            .ToArray();

    /// <summary>Rounds across every season: how far UP/DOWN can move.</summary>
    public static int Count(IReadOnlyList<CalendarSnapshot> seasons) => seasons.Sum(season => season.Rows.Count);

    /// <summary>Where the cursor starts: the next race of the latest season, else its last round.</summary>
    public static int Initial(IReadOnlyList<CalendarSnapshot> seasons)
    {
        if (seasons.Count == 0)
        {
            return 0;
        }

        int before = Count(seasons) - seasons[^1].Rows.Count;
        IReadOnlyList<CalendarRow> rows = seasons[^1].Rows;
        int next = rows.ToList().FindIndex(row => row.Status == CalendarStatus.Next);
        int done = rows.ToList().FindLastIndex(row => row.Status == CalendarStatus.Done);
        return before + (next >= 0 ? next : Math.Max(0, done));
    }

    /// <summary>The season and round a flat cursor position points at.</summary>
    public static (int Season, int Round) Locate(IReadOnlyList<CalendarSnapshot> seasons, int selected)
    {
        int index = Math.Clamp(selected, 0, Math.Max(0, Count(seasons) - 1));
        for (int season = 0; season < seasons.Count; season++)
        {
            if (index < seasons[season].Rows.Count)
            {
                return (season, index);
            }

            index -= seasons[season].Rows.Count;
        }

        return (Math.Max(0, seasons.Count - 1), 0);
    }

    /// <param name="outlook">What the season means for the player's car; without it only the small layout is drawn.</param>
    public IReadOnlyList<string> Body(
        IReadOnlyList<CalendarSnapshot> seasons,
        int selected,
        int width,
        int height = 0,
        IReadOnlyList<CircuitOutlookSnapshot>? outlook = null)
    {
        if (seasons.Count == 0)
        {
            return new[] { " " + _theme.Muted("No calendar yet.") };
        }

        height = height > 0 ? height : 16;
        (int seasonIndex, int roundIndex) = Locate(seasons, selected);
        CalendarSnapshot season = seasons[seasonIndex];
        if (outlook is not null && HasRoom(season, width, height))
        {
            return Wide(seasons, seasonIndex, roundIndex, width, height, outlook);
        }

        int sideWidth = Math.Min(SideWidth, Math.Max(24, width / 2 - 4));
        int listWidth = width - sideWidth - 2;

        IReadOnlyList<string> list = List(seasons, seasonIndex, roundIndex, listWidth, height);
        IReadOnlyList<string> side = Side(season.Rows[roundIndex], sideWidth, height);
        return TextBlocks.Side(list, side, listWidth)
            .Select(line => TextBlocks.PadMarkup(line, width))
            .ToArray();
    }

    // ---- Rounds ----------------------------------------------------------

    private IReadOnlyList<string> List(
        IReadOnlyList<CalendarSnapshot> seasons,
        int seasonIndex,
        int roundIndex,
        int width,
        int height)
    {
        CalendarSnapshot season = seasons[seasonIndex];
        string title = seasons.Count == 1 ? "SEASON" : $"SEASON {seasonIndex + 1} OF {seasons.Count}";
        string arrows = (seasonIndex > 0 ? (_theme.Ascii ? "^ older  " : "▲ older  ") : string.Empty) +
            (seasonIndex < seasons.Count - 1 ? (_theme.Ascii ? "v newer" : "▼ newer") : string.Empty);
        string points = season.IsPreview ? "PREVIEW" : $"{season.PlayerPointsTotal} PTS";
        var lines = new List<string>
        {
            TextBlocks.Spread(
                _theme.Header(title) + (arrows.Length > 0 ? "  " + _theme.Muted(arrows.TrimEnd()) : string.Empty),
                _theme.Header(points),
                width)
        };

        int circuitWidth = Math.Max(8, width - 4 - 4 - 10 - 4);
        lines.Add(_theme.Muted(
            TextBlocks.Pad("RND", 4) + TextBlocks.Pad("", 4) + TextBlocks.Pad("CIRCUIT", circuitWidth) +
            TextBlocks.Pad("YOU", 10) + "PTS".PadLeft(4)));

        // Scroll the rounds so the cursor stays in view on short screens.
        int room = Math.Max(1, height - lines.Count);
        int first = Math.Clamp(roundIndex - room / 2, 0, Math.Max(0, season.Rows.Count - room));
        foreach ((CalendarRow row, int index) in season.Rows.Select((row, index) => (row, index)).Skip(first).Take(room))
        {
            string you = row.Status switch
            {
                CalendarStatus.Next => "NEXT",
                CalendarStatus.Done when row.PlayerFinishes.Count > 0 => string.Join(" ", row.PlayerFinishes),
                CalendarStatus.Done => "DONE",
                _ => string.Empty
            };
            string pts = row.Status == CalendarStatus.Done && row.PlayerPoints is int value ? value.ToString() : string.Empty;
            string text = TextBlocks.Pad($"R{row.Round}", 4) + TextBlocks.Pad(row.Code, 4) +
                TextBlocks.Pad(TextBlocks.Fit(_theme, row.Circuit, circuitWidth - 1), circuitWidth) +
                TextBlocks.Pad(TextBlocks.Fit(_theme, you, 9), 10) + pts.PadLeft(4);
            lines.Add(index == roundIndex
                ? _theme.Selected(TextBlocks.Pad(text, width))
                : row.Status switch
                {
                    CalendarStatus.Next => _theme.Header(text),
                    CalendarStatus.Done => Markup.Escape(text),
                    _ => _theme.Muted(text)
                });
        }

        return lines;
    }

    // ---- Circuit ---------------------------------------------------------

    private IReadOnlyList<string> Side(CalendarRow row, int width, int height)
    {
        Circuit circuit = SeasonCalendar.Find(row.Circuit);
        int inner = width - 4;
        var info = new List<string>
        {
            _theme.Muted(string.Create(
                CultureInfo.InvariantCulture,
                $"{circuit.Country} · {circuit.Character.LengthKm:0.0} km · {row.LapCount} laps"))
        };
        switch (row.Status)
        {
            case CalendarStatus.Done:
                info.Add(_theme.Muted("Winner ") + Markup.Escape(TextBlocks.Fit(_theme, row.Winner ?? "-", inner - 7)));
                string finishes = row.PlayerFinishes.Count == 0 ? "-" : string.Join(" ", row.PlayerFinishes);
                string points = row.PlayerPoints is int value ? $" · {value} pts" : string.Empty;
                info.Add(_theme.Muted("You    ") + Finish(row, TextBlocks.Fit(_theme, finishes + points, inner - 7)));
                break;
            case CalendarStatus.Next:
                info.Add(_theme.Header("Next race"));
                break;
            default:
                info.Add(_theme.Muted("Still to come"));
                break;
        }

        // The map takes whatever height the rounds leave, at least four rows.
        int mapRows = Math.Clamp(height - 2 - info.Count, 4, 14);
        // Wide circuits leave empty rows above and below; drop them.
        var body = new List<string>(TrackMaps.Render(_theme, TrackMaps.For(circuit.Code), inner, mapRows, labels: false)
            .Where(line => line.Trim().Length > 0));
        body.AddRange(info);
        string title = _theme.Look($"R{row.Round} {circuit.Name.ToUpperInvariant()}");
        return TextBlocks.Box(_theme, title, body, width);
    }

    private string Finish(CalendarRow row, string text) => row.BestPlayerPosition switch
    {
        null when row.PlayerFinishes.Count > 0 => _theme.Bad(text),
        <= 10 => _theme.Good(text),
        _ => Markup.Escape(text)
    };
}
