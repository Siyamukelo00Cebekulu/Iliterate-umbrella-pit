using System.Globalization;
using Spectre.Console;

namespace PaddockMaster.Cli.RaceDisplay;

/// <summary>
/// A question the game waits on: who asks, the question first and then the
/// reason, and the answers. Y gives the first answer and N the last; any
/// between them are typed as <c>radio 2</c>.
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
        int LengthOf(IReadOnlyList<(string Key, string Text)> answers) => answers.Sum(answer => answer.Key.Length + answer.Text.Length + 3);

        IReadOnlyList<(string Key, string Text)> all = Answers(decision.Answers);
        int needed = Asked(decision.Question).Length;
        IReadOnlyList<(string Key, string Text)> shown = who.Length + needed + 2 + LengthOf(all) <= width
            ? all
            : all.Where(answer => answer.Key.Length == 1).ToArray();
        int room = Math.Max(0, width - who.Length - LengthOf(shown) - 1);
        string question = decision.Question.Length <= room ? decision.Question
            : needed <= room ? Asked(decision.Question)
            : PitWallScreenRenderer.Fit(Asked(decision.Question), room);
        question = theme.Ascii ? question.Replace('·', '-') : question;
        return theme.Decision(who + question.PadRight(room + 1)) +
            string.Concat(shown.Select(answer => theme.DecisionKey(answer.Key) + theme.Decision($" {answer.Text}  ")));
    }

    /// <summary>The answers that have to be typed because they are neither the first nor the last.</summary>
    public static IReadOnlyList<string> Typed(IReadOnlyList<string> answers) =>
        Answers(answers).Where(answer => answer.Key.Length > 1).Select(answer => $"{answer.Key} {answer.Text}").ToArray();

    private static IReadOnlyList<(string Key, string Text)> Answers(IReadOnlyList<string> answers) => answers
        .Select((answer, index) => (
            index == 0 ? "Y"
                : index == answers.Count - 1 ? "N"
                : string.Create(CultureInfo.InvariantCulture, $"radio {index + 1}"),
            answer))
        .ToArray();

    /// <summary>The question without the reason after it.</summary>
    private static string Asked(string question)
    {
        int end = question.IndexOf('?');
        return end < 0 ? question : question[..(end + 1)];
    }
}
