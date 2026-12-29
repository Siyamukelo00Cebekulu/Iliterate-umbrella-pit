using PaddockMaster.Core;
using Spectre.Console;
using static PaddockMaster.Cli.Screens.TextBlocks;

namespace PaddockMaster.Cli.Screens;

/// <summary>
/// The HISTORY tab in a large window (design boards 40 and 41): the seasons,
/// the career's firsts and where the next trophy may come from on the left,
/// the trophy cabinet on the right. A window too low for the trophies lists
/// them instead.
/// </summary>
public sealed partial class CareerHistoryView
{
    private const int LeftWidth = 56;
    private const int LeastRightWidth = 45;
    private const int LeastHeight = 24;
    private const int BoardHeight = 43;

    private static bool HasRoom(int width, int height) => width >= LeftWidth + 2 + LeastRightWidth && height >= LeastHeight;

    private IReadOnlyList<string> Wide(GameSnapshot snapshot, CareerOutlookSnapshot career, int width, int height)
    {
        height = Math.Min(height, BoardHeight);
        IReadOnlyList<string> firsts = Firsts(career, roomy: height >= 40);
        // The next trophies keep room for a few circuits and the board's target.
        IReadOnlyList<string> seasons = Seasons(snapshot, height - firsts.Count - (height >= 40 ? 17 : 10));
        string[] left = seasons
            .Concat(firsts)
            .Concat(NextTrophies(snapshot, career, height - seasons.Count - firsts.Count))
            .ToArray();
        IReadOnlyList<string> right = Cabinet(career, width - LeftWidth - 2, height);
        return left.Zip(right, (a, b) => a + "  " + b).ToArray();
    }

    // ---- The seasons -----------------------------------------------------

    private IReadOnlyList<string> Seasons(GameSnapshot snapshot, int most)
    {
        const int inner = LeftWidth - 4;
        const int beforeChampions = 39;
        string Row(string season, string finish, string target, string points, string wins, string board, string champion) =>
            Pad(season, 7) + Pad(finish, 7) + Pad(target, 6) + points.PadLeft(4) + wins.PadLeft(5) + " " + Pad(board, 9) +
            Fit(champion, inner - beforeChampions);

        IReadOnlyList<SeasonReview> reviews = Reviews(snapshot);
        List<string> rows = reviews
            .Select(review =>
            {
                bool title = review.ConstructorsPosition == 1;
                string text = Row(
                    review.Season.ToString(),
                    $"P{review.ConstructorsPosition}",
                    $"P{review.ConstructorsTarget}",
                    review.Points.ToString(),
                    review.Wins.ToString(),
                    Verdict(review.Verdict),
                    title ? "you" : review.ConstructorsChampion);
                return review.Verdict switch
                {
                    BoardVerdict.Pleased => title ? _theme.Good(text) : Markup.Escape(text),
                    BoardVerdict.Warning => _theme.Warning(text),
                    _ => _theme.Bad(text)
                };
            })
            .ToList();
        if (Current(snapshot, Row, round => $"round {round}") is string current)
        {
            rows.Add(_theme.Header(current));
        }

        var body = new List<string> { _theme.Muted(Row("SEASON", "FINISH", "TARGET", "PTS", "WINS", "BOARD", "CHAMPIONS")) };
        bool roomy = rows.Count * 2 + 3 <= most;
        // The latest seasons stay in view when there are too many.
        foreach (string row in rows.TakeLast(Math.Max(1, most - 3)))
        {
            body.Add(row);
            if (roomy)
            {
                body.Add(string.Empty);
            }
        }

        return TextBlocks.Box(_theme, _theme.Header("CAREER") + " " + _theme.Muted(Shortened(Summary(reviews), inner - 9)), body, LeftWidth);
    }

    // ---- The firsts ------------------------------------------------------

    private IReadOnlyList<string> Firsts(CareerOutlookSnapshot career, bool roomy)
    {
        const int nameWidth = 20;
        const int inner = LeftWidth - 4;
        var body = new List<string>();
        foreach (CareerFirstSnapshot first in career.Firsts)
        {
            if (roomy && body.Count > 0)
            {
                body.Add(string.Empty);
            }

            string name = first.Kind switch
            {
                CareerFirst.Points => "First points",
                CareerFirst.Podium => "First podium",
                CareerFirst.Win => "First win",
                CareerFirst.BoardTarget => "Board target met",
                CareerFirst.ConstructorsTitle => "Constructors title",
                _ => "Drivers title"
            };
            if (first.Season is not int season)
            {
                body.Add(Tick(false) + Markup.Escape(Pad(name, nameWidth)) + _theme.Muted(first.Kind switch
                {
                    CareerFirst.Points => "a top-10 finish",
                    CareerFirst.Podium => "a top-3 finish",
                    CareerFirst.Win => "one car first",
                    CareerFirst.BoardTarget => career.Target == 1 ? "P1 this season" : $"P{career.Target} or better this season",
                    CareerFirst.ConstructorsTitle => $"first after round {SeasonCalendar.Circuits.Count}",
                    _ => "best driver of the year"
                }));
                continue;
            }

            string how = first.Kind switch
            {
                CareerFirst.Win => $"S{season} {first.Circuit}, {Surname(first.Name)}",
                CareerFirst.BoardTarget => $"S{season}, P{first.Position}",
                CareerFirst.ConstructorsTitle => $"S{season}, {first.Points} points",
                CareerFirst.DriversTitle => $"S{season}, {first.Name}",
                _ => $"S{season} {first.Circuit}" + (first.Position is int place ? $", P{place}" : string.Empty)
            };
            body.Add(Tick(true) + _theme.Header(Pad(name, nameWidth)) + _theme.Good(Fit(how, inner - nameWidth - 2)));
        }

        return TextBlocks.Box(_theme, _theme.Header("FIRSTS") + " " + _theme.Muted("each one happens once"), body, LeftWidth);
    }

    private string Tick(bool done) => done
        ? _theme.Good(_theme.Ascii ? "x " : "■ ")
        : _theme.Muted(_theme.Ascii ? "- " : "□ ");

    // ---- The next trophy -------------------------------------------------

    private IReadOnlyList<string> NextTrophies(GameSnapshot snapshot, CareerOutlookSnapshot career, int height)
    {
        const int inner = LeftWidth - 4;
        const int barWidth = 32;
        int room = height - 2;
        string[] rows = career.Next
            .Select((next, index) =>
                _theme.Muted(Pad($"R{next.Round}", 4)) +
                (index == 0 ? _theme.Header(Pad(next.Circuit, 12)) : Markup.Escape(Pad(next.Circuit, 12))) +
                (next.Suit == CircuitSuit.Good ? _theme.Good(_theme.PercentBar(next.Fit, barWidth)) : _theme.Header(_theme.PercentBar(next.Fit, barWidth))) +
                $"{next.Fit,4}")
            .ToArray();
        string note = career.Next.Count > 0 ? "Circuits you have not won yet, best fit first."
            : career.Circuits.All(circuit => circuit.Seasons.Count > 0) ? "You have won at every circuit."
            : "No circuit left this season that you have not won.";

        string[] board = Wrapped(ThisSeason(snapshot, career), inner).Select(_theme.Muted).Prepend(_theme.Header("THIS SEASON")).ToArray();
        string[] notes = Wrapped(note, inner).Select(_theme.Muted).ToArray();
        // Close together, and without the note, before a circuit is left out.
        var below = new List<string>();
        if (rows.Length == 0 || Math.Min(rows.Length, 4) + notes.Length + board.Length + 2 <= room)
        {
            below.AddRange(rows.Length == 0 ? notes : notes.Prepend(string.Empty));
        }

        below.Add(string.Empty);
        below.AddRange(board);
        int free = Math.Max(1, room - below.Count);
        bool roomy = rows.Length * 2 - 1 <= free;
        var body = new List<string>();
        body.AddRange(roomy ? rows.SelectMany(row => new[] { row, string.Empty }).SkipLast(1) : rows.Take(free));
        body.AddRange(below);
        while (body.Count < room)
        {
            body.Add(string.Empty);
        }

        return TextBlocks.Box(_theme, _theme.Header("WHERE THE NEXT TROPHY MAY COME") + " " + _theme.Muted("car fit"), body.Take(room).ToArray(), LeftWidth);
    }

    /// <summary>What the board wants from this season and how it stands.</summary>
    private static string ThisSeason(GameSnapshot snapshot, CareerOutlookSnapshot career)
    {
        SeasonSnapshot? season = snapshot.Season;
        if (season?.Review is SeasonReview review)
        {
            return review.CareerOver
                ? $"You finished P{review.ConstructorsPosition}. The career is over."
                : $"You finished P{review.ConstructorsPosition} against a target of P{review.ConstructorsTarget}. " +
                    $"Next season the board wants P{review.NextConstructorsTarget}.";
        }

        bool again = career.Target == 1 && snapshot.History?.LastOrDefault()?.Review?.ConstructorsPosition == 1;
        string wanted = career.Target == 1
            ? $"Win the constructors title{(again ? " again" : string.Empty)} to meet the target."
            : $"Finish P{career.Target} or better in the constructors table.";
        int run = season?.Calendar.Count(item => item.RaceCompleted) ?? 0;
        if (career.LastChance)
        {
            wanted += " Miss it again and you are out.";
        }
        else if (run == 0)
        {
            wanted += " Miss the target two seasons in a row and you are out.";
        }

        int place = season is null ? 0 : TeamViewRenderer.ConstructorsPlace(snapshot);
        return run == 0 || place < 1
            ? wanted
            : $"{wanted} You are P{place} after {Count(run)} {(run == 1 ? "round" : "rounds")}, {Count(season!.Calendar.Count - run)} still to go.";
    }

    // ---- The cabinet -----------------------------------------------------

    private IReadOnlyList<string> Cabinet(CareerOutlookSnapshot career, int width, int height)
    {
        int inner = width - 4;
        int rows = height - 2;
        int titles = career.ConstructorsTitles.Count + career.DriversTitles.Count;
        int won = career.Circuits.Count(circuit => circuit.Seasons.Count > 0);
        string summary = titles + won == 0
            ? inner >= 64 ? $"empty for now: 2 titles and {career.Circuits.Count} circuits to win" : "empty for now"
            : $"{titles} {(titles == 1 ? "title" : "titles")} · {won} of {career.Circuits.Count} circuits won";
        IReadOnlyList<string> body = inner >= TrophyCabinet.LeastWidth && rows >= TrophyCabinet.LeastRows
            ? TrophyCabinet.Draw(career, inner, rows, _theme)
            : TrophyList(career, inner, rows);
        return TextBlocks.Box(_theme, _theme.Header("TROPHY CABINET") + " " + _theme.Muted(Shortened(summary, inner - 17)), body, width);
    }

    private IReadOnlyList<string> TrophyList(CareerOutlookSnapshot career, int width, int rows)
    {
        const int nameWidth = 24;
        string Line(string name, IReadOnlyList<int> seasons, bool title = false) => seasons.Count > 0
            ? Tick(true) + _theme.Header(Pad(name, nameWidth)) + _theme.Good(TrophyCabinet.Seasons(seasons, width - nameWidth - 2, title))
            : Tick(false) + Markup.Escape(Pad(name, nameWidth)) + _theme.Muted("not won yet");
        string[] lines = new[]
            {
                Line("Constructors champions", career.ConstructorsTitles, true),
                Line("Drivers champion", career.DriversTitles, true),
                string.Empty
            }
            .Concat(career.Circuits.Select(circuit => Line(circuit.Circuit, circuit.Seasons)))
            .ToArray();
        return lines.Concat(Enumerable.Repeat(string.Empty, Math.Max(0, rows - lines.Length))).Take(rows).ToArray();
    }

    // ---- Words -----------------------------------------------------------

    /// <summary>Drops the last parts of "4 seasons done · 1 title · 7 wins" until it fits.</summary>
    private string Shortened(string text, int width)
    {
        while (text.Length > width && text.LastIndexOf(" · ", StringComparison.Ordinal) is > 0 and int end)
        {
            text = text[..end];
        }

        return _theme.Ascii ? text.Replace('·', '|') : text;
    }

    private static string Surname(string? name) => name?.Split(' ')[^1] ?? string.Empty;

    private static string Count(int value) =>
        value is >= 0 and <= 10
            ? new[] { "none", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten" }[value]
            : value.ToString();

    /// <summary><paramref name="text"/> in lines of at most <paramref name="width"/>, broken between words.</summary>
    private static IReadOnlyList<string> Wrapped(string text, int width)
    {
        var lines = new List<string> { string.Empty };
        foreach (string word in text.Split(' '))
        {
            string longer = lines[^1].Length == 0 ? word : lines[^1] + " " + word;
            if (longer.Length <= width)
            {
                lines[^1] = longer;
            }
            else
            {
                lines.Add(word);
            }
        }

        return lines;
    }
}
