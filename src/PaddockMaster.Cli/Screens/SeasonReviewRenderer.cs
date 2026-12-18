using PaddockMaster.Cli.Help;
using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Core;
using Spectre.Console;

namespace PaddockMaster.Cli.Screens;

/// <summary>
/// The board's review of a finished season: the result against the target,
/// the money, what the board says, and what the next season asks. Lines of
/// markup, each exactly the page width; it fits an 80x24 terminal.
/// </summary>
public sealed class SeasonReviewRenderer
{
    private readonly Theme _theme;

    public SeasonReviewRenderer(Theme theme)
    {
        _theme = theme;
    }

    public IReadOnlyList<string> Lines(GameSnapshot snapshot, SeasonReview review, int width = 76)
    {
        int teams = snapshot.Season?.ConstructorStandings.Count ?? 0;
        string verdict = review.Verdict switch
        {
            BoardVerdict.Pleased => _theme.Good("BOARD PLEASED"),
            BoardVerdict.Warning => _theme.Warning("BOARD WARNING"),
            BoardVerdict.Sacked => _theme.Bad("SACKED"),
            _ => _theme.Bad("BANKRUPT")
        };
        var lines = new List<string>
        {
            TextBlocks.Spread(_theme.Header("THE BOARD'S VERDICT"), verdict, width),
            string.Empty
        };

        int leftWidth = (width - 2) / 2;
        int rightWidth = width - 2 - leftWidth;
        string Row(string label, string value) =>
            _theme.Muted(TextBlocks.Pad(label, 12)) + value;
        string Mark(bool met) => met
            ? _theme.Good(_theme.Ascii ? " met" : " ✓ met")
            : _theme.Bad(_theme.Ascii ? " missed" : " ✗ missed");

        var season = new List<string>
        {
            Row("Finished", Markup.Escape(teams > 0 ? $"P{review.ConstructorsPosition} of {teams}" : $"P{review.ConstructorsPosition}")),
            Row("Target", Markup.Escape($"P{review.ConstructorsTarget}") + Mark(review.TargetMet)),
            Row("Points", Markup.Escape($"{review.Points} · {Count(review.Wins, "win")}")),
            Row(
                "Best driver",
                review.BestDriverName is null
                    ? _theme.Muted("none")
                    : Markup.Escape(Fit($"{Surname(review.BestDriverName)} P{review.BestDriverPosition}", leftWidth - 4 - 12 - 10)) +
                        (review.DriverObjectiveMet
                            ? _theme.Good($" {(_theme.Ascii ? "+" : "✓")} top {review.DriverObjective}")
                            : _theme.Muted($" {(_theme.Ascii ? "x" : "✗")} top {review.DriverObjective}")))
        };

        // Each row is at most 12 + 12 columns: it fits a box at 80x24.
        var money = new List<string>
        {
            Row(
                "Bonus",
                review.SponsorBonus > 0
                    ? _theme.Good("+" + CarPartsRenderer.Money(review.SponsorBonus))
                    : _theme.Muted("none")),
            Row(
                "Balance",
                review.Balance <= 0 ? _theme.Bad(CarPartsRenderer.Money(review.Balance)) : Markup.Escape(CarPartsRenderer.Money(review.Balance))),
            Row(
                "Funding",
                review.CareerOver
                    ? _theme.Muted("-")
                    : Markup.Escape(CarPartsRenderer.Money(review.NextSeasonFunding))),
            Row(
                "Next target",
                review.CareerOver ? _theme.Muted("-") : _theme.Header($"P{review.NextConstructorsTarget}"))
        };

        lines.AddRange(TextBlocks.Side(
            TextBlocks.Box(_theme, _theme.Header("SEASON"), season, leftWidth),
            TextBlocks.Box(_theme, _theme.Header("MONEY"), money, rightWidth),
            leftWidth));
        lines.Add(string.Empty);

        foreach (string line in HelpContent.Wrap(Statement(review), width - 2))
        {
            lines.Add(" " + (review.CareerOver ? _theme.Bad(line) : Markup.Escape(line)));
        }

        lines.Add(string.Empty);
        string champions = $"{review.DriversChampion} ({review.DriversChampionTeam}) · constructors: {review.ConstructorsChampion}";
        lines.Add(" " + _theme.Muted("CHAMPIONS  ") + Markup.Escape(Fit(champions, width - 12)));

        if (!review.CareerOver)
        {
            DriverContractSnapshot[] ending = snapshot.Team?.DriverContracts?
                .Where(contract => contract.EndsThisSeason)
                .ToArray() ?? Array.Empty<DriverContractSnapshot>();
            string contracts = ending.Length == 0
                ? "Both drivers are signed for next season."
                : $"{string.Join(" and ", ending.Select(contract => contract.DriverName))}: deal ends now. " +
                  "Extend in Drivers, or sign a replacement once the next season is set up.";
            foreach ((string line, int index) in HelpContent.Wrap(contracts, width - 12).Select((line, index) => (line, index)))
            {
                lines.Add(" " + _theme.Muted(index == 0 ? "DRIVERS    " : "           ") +
                    (ending.Length == 0 ? Markup.Escape(line) : _theme.Warning(line)));
            }

            lines.Add(string.Empty);
            foreach (string line in HelpContent.Wrap(
                $"Choose Next season in Team HQ when you are ready: season {review.Season + 1} starts with half of this year's upgrades on the car.",
                width - 2))
            {
                lines.Add(" " + _theme.Muted(line));
            }
        }

        return lines.Select(line => TextBlocks.PadMarkup(line, width)).ToArray();
    }

    private static string Statement(SeasonReview review) => review.Verdict switch
    {
        BoardVerdict.Pleased when review.ConstructorsPosition == 1 =>
            $"Champions! The board is delighted. Next season it expects you to defend the title.",
        BoardVerdict.Pleased =>
            $"The board is pleased: P{review.ConstructorsPosition} against a target of P{review.ConstructorsTarget}. " +
            $"Next season it wants P{review.NextConstructorsTarget} or better.",
        BoardVerdict.Warning =>
            $"The board expected P{review.ConstructorsTarget} and got P{review.ConstructorsPosition}. There is no bonus, " +
            $"and if you miss next season's target of P{review.NextConstructorsTarget} as well, you are out.",
        BoardVerdict.Sacked =>
            $"P{review.ConstructorsPosition} against a target of P{review.ConstructorsTarget}, the second miss in a row. " +
            "The board has let you go: your career with the team is over.",
        _ => "The team finished the season with no money left. The doors close and your career is over."
    };

    private static string Count(int count, string noun) => count == 1 ? $"1 {noun}" : $"{count} {noun}s";

    private static string Surname(string name) =>
        name.Split(' ', StringSplitOptions.RemoveEmptyEntries).LastOrDefault() ?? name;

    private string Fit(string text, int width) => TextBlocks.Fit(_theme, text, width);
}
