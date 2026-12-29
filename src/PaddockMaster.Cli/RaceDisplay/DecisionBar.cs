using Spectre.Console;

namespace PaddockMaster.Cli.RaceDisplay;

/// <summary>
/// A question the game waits on: who asks, the question first and then the
/// reason, and the answers. Y gives the first answer and N the last; any
/// between them are picked under Reply in the order menu.
/// </summary>
public sealed record DecisionView(string Who, string Question, IReadOnlyList<string> Answers);

/// <summary>
/// The one place that shows what needs an answer: a bright bar in the top
/// edge of the order panel. That row is there either way, so nothing on
/// screen moves when a question opens or closes.
/// </summary>
public static class DecisionBar
{
    /// <summary>The bar, exactly <paramref name="width"/> cells wide. The answers always stay; the reason goes first.</summary>
    public static string Draw(Theme theme, DecisionView decision, int width)
    {
        // Without colour the bar is only a line of text, so it gets a mark.
        string who = $" {(theme.NoColor ? "! " : string.Empty)}{decision.Who}  ";
        string[] shown = decision.Answers.Count < 2
            ? decision.Answers.ToArray()
            : new[] { decision.Answers[0], decision.Answers[^1] };
        // Each answer is a button: its key, its text and a gap after it.
        int needed = Asked(decision.Question).Length;
        int room = Math.Max(0, width - who.Length - shown.Sum(answer => answer.Length + 6) - 1);
        string question = decision.Question.Length <= room ? decision.Question
            : needed <= room ? Asked(decision.Question)
            : PitWallScreenRenderer.Fit(Asked(decision.Question), room);
        question = theme.Ascii ? question.Replace('·', '-') : question;
        return theme.Decision(who + question.PadRight(room + 1)) +
            string.Concat(shown.Select((answer, index) =>
                theme.Answer(index == 0 ? "Y" : "N", answer, yes: index == 0) + theme.Decision(" ")));
    }

    /// <summary>The answers without a key of their own, for the radio to list.</summary>
    public static IReadOnlyList<string> Others(IReadOnlyList<string> answers) => answers.Count < 3
        ? Array.Empty<string>()
        : answers.Skip(1).SkipLast(1).Select(answer => $"Or {answer}: ENTER, Reply").ToArray();

    /// <summary>The question without the reason after it.</summary>
    private static string Asked(string question)
    {
        int end = question.IndexOf('?');
        return end < 0 ? question : question[..(end + 1)];
    }
}
