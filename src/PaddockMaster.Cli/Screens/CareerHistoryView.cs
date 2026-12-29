using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Core;
using Spectre.Console;

namespace PaddockMaster.Cli.Screens;

/// <summary>
/// The HISTORY tab: one row per season of the career, oldest first and the
/// current season last, with where the team finished, the board's target and
/// verdict, and who took the title. Each line fits <c>width</c> columns.
/// </summary>
public sealed partial class CareerHistoryView
{
    /// <summary>Columns before CHAMPIONS: season, finish, target, points, wins, board.</summary>
    private const int FixedWidth = 7 + 7 + 7 + 6 + 6 + 10;

    private readonly Theme _theme;

    public CareerHistoryView(Theme theme)
    {
        _theme = theme;
    }

    /// <summary>Every finished season's review, including the current one once its last race is run.</summary>
    public static IReadOnlyList<SeasonReview> Reviews(GameSnapshot snapshot) =>
        (snapshot.History ?? Array.Empty<PastSeasonSnapshot>())
            .Select(season => season.Review)
            .Append(snapshot.Season?.Review)
            .OfType<SeasonReview>()
            .ToArray();

    public IReadOnlyList<string> Body(GameSnapshot snapshot, int width, int height = 0, CareerOutlookSnapshot? career = null)
    {
        if (career is not null && HasRoom(width, height))
        {
            return Wide(snapshot, career, width, height);
        }

        IReadOnlyList<SeasonReview> reviews = Reviews(snapshot);
        var lines = new List<string>
        {
            " " + _theme.Header("CAREER") + "  " + Markup.Escape(Shortened(Summary(reviews), width - 10)),
            string.Empty
        };

        bool champions = width >= FixedWidth + 12;
        string Row(string season, string finish, string target, string points, string wins, string board, string champion) =>
            " " + TextBlocks.Pad(season, 7) + TextBlocks.Pad(finish, 7) + TextBlocks.Pad(target, 7) +
            points.PadLeft(4) + "  " + wins.PadLeft(4) + "  " + TextBlocks.Pad(board, 10) +
            (champions ? Fit(champion, width - FixedWidth - 1) : string.Empty);
        lines.Add(_theme.Muted(Row("SEASON", "FINISH", "TARGET", "PTS", "WINS", "BOARD", "CHAMPIONS")));

        var rows = new List<string>();
        foreach (SeasonReview review in reviews)
        {
            string text = Row(
                review.Season.ToString(),
                $"P{review.ConstructorsPosition}",
                $"P{review.ConstructorsTarget}",
                review.Points.ToString(),
                review.Wins.ToString(),
                Verdict(review.Verdict),
                review.ConstructorsChampion);
            rows.Add(review.Verdict switch
            {
                BoardVerdict.Pleased => Markup.Escape(text),
                BoardVerdict.Warning => _theme.Warning(text),
                _ => _theme.Bad(text)
            });
        }

        if (Current(snapshot, Row, round => $"after round {round}") is string current)
        {
            rows.Add(_theme.Header(current));
        }

        if (rows.Count == 0)
        {
            rows.Add(_theme.Muted(" No seasons yet."));
        }

        // On a short screen the latest seasons stay in view.
        int room = height > 0 ? Math.Max(1, height - lines.Count) : rows.Count;
        lines.AddRange(rows.Skip(Math.Max(0, rows.Count - room)));
        return lines.Select(line => TextBlocks.PadMarkup(line, width)).ToArray();
    }

    public static string Advice(GameSnapshot snapshot)
    {
        IReadOnlyList<SeasonReview> reviews = Reviews(snapshot);
        if (reviews.Count == 0)
        {
            return "Your first season: each finished season adds a row here. Each win fills a place in the cabinet.";
        }

        SeasonReview last = reviews[^1];
        return last.Verdict switch
        {
            BoardVerdict.Warning => "The board gave you a warning: miss the next target too and you are out.",
            BoardVerdict.Sacked or BoardVerdict.Bankrupt => "Your career is over. Start a new one from the title screen.",
            _ => $"{Seasons(reviews.Count)} done. Meet each season's target to keep the job."
        };
    }

    /// <summary>The season being raced, or waiting to start; null once it has a review.</summary>
    private static string? Current(
        GameSnapshot snapshot,
        Func<string, string, string, string, string, string, string, string> row,
        Func<int, string> round)
    {
        SeasonSnapshot? season = snapshot.Season;
        if (season?.Review is not null || snapshot.Team is null || snapshot.CareerOver)
        {
            return null;
        }

        if (season is null)
        {
            SeasonReview? last = snapshot.History?.LastOrDefault()?.Review;
            return row(
                snapshot.SeasonNumber.ToString(),
                "-",
                last is null ? "-" : $"P{last.NextConstructorsTarget}",
                "-",
                "-",
                "to start",
                string.Empty);
        }

        ChampionshipStandingSnapshot[] constructors = season.ConstructorStandings.ToArray();
        int place = Array.FindIndex(constructors, standing => standing.TeamName == snapshot.Team.Name);
        int done = season.Calendar.Count(item => item.RaceCompleted);
        return row(
            season.Number.ToString(),
            done == 0 || place < 0 ? "-" : $"P{place + 1}",
            $"P{season.ConstructorsTargetPosition}",
            place < 0 ? "-" : constructors[place].Points.ToString(),
            place < 0 ? "-" : constructors[place].Wins.ToString(),
            "racing",
            $"{round(done)} of {season.Calendar.Count}");
    }

    private static string Summary(IReadOnlyList<SeasonReview> reviews)
    {
        if (reviews.Count == 0)
        {
            return "first season";
        }

        int titles = reviews.Count(review => review.ConstructorsPosition == 1);
        int wins = reviews.Sum(review => review.Wins);
        return $"{Seasons(reviews.Count)} done · {titles} {(titles == 1 ? "title" : "titles")} · " +
            $"{wins} {(wins == 1 ? "win" : "wins")} · best P{reviews.Min(review => review.ConstructorsPosition)}";
    }

    private static string Verdict(BoardVerdict verdict) => verdict switch
    {
        BoardVerdict.Pleased => "pleased",
        BoardVerdict.Warning => "warning",
        BoardVerdict.Sacked => "sacked",
        _ => "bankrupt"
    };

    private static string Seasons(int count) => count == 1 ? "1 season" : $"{count} seasons";

    private string Fit(string text, int width) => TextBlocks.Fit(_theme, text, width);
}
