using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Core;
using Spectre.Console;
using static PaddockMaster.Cli.Screens.PeopleLayout;
using static PaddockMaster.Cli.Screens.TextBlocks;

namespace PaddockMaster.Cli.Screens;

/// <summary>
/// The interview round for a seat next season (design board 70): its four
/// steps, a card for each driver with what you know by now, and the questions.
/// </summary>
public sealed class InterviewsRenderer
{
    public const string MenuLabel = "Interviews";
    public const string Hints = "LEFT/RIGHT driver  UP/DOWN question  ENTER ask  T test day  O offer  X drop  ESC back";
    public const string ShortHints = "LEFT/RIGHT driver  ENTER ask  T test day  O offer  X drop  ESC back";
    private const int StepsRows = 9;
    private const int CardRows = 17;
    private const int AskRows = WideRows - StepsRows - CardRows - 2;
    private const int AskWidth = 96;

    public static IReadOnlyList<(InterviewQuestion Question, string Text, string Shows)> Questions { get; } = new[]
    {
        (InterviewQuestion.WhatWouldMakeYouSign, "What would make you sign?", "Shows if they need to be the number one"),
        (InterviewQuestion.LowestPay, "What is the least you would take?", "Shows the lowest pay, which talks normally keep hidden"),
        (InterviewQuestion.HowLong, "How long would you stay?", "Shows the longest deal they sign"),
        (InterviewQuestion.Engineer, "How do you work with an engineer?", "Shows how well they would learn in your team")
    };

    private readonly Theme _theme;

    public InterviewsRenderer(Theme theme) => _theme = theme;

    public static string Advice(InterviewsSnapshot round, int candidate)
    {
        InterviewCandidateSnapshot chosen = round.Candidates[Math.Clamp(candidate, 0, round.Candidates.Count - 1)];
        string name = Last(chosen.Driver.Name);
        if (!round.Moving && round.Step != InterviewStep.Offer)
        {
            return $"{round.RunBy ?? "HR"} is on another job, so the round waits. J: who works where.";
        }

        int left = round.QuestionsEach - chosen.Answers.Count;
        return round.Step switch
        {
            InterviewStep.Call => $"{round.RunBy} is calling them. You can ask your questions after the next race.",
            InterviewStep.Interview when left > 0 => $"{(left == 1 ? "One question" : $"{left} questions")} left for {name}. ENTER asks the one you are on.",
            InterviewStep.Interview => $"{name} has answered all you may ask. The test day comes after the next race.",
            InterviewStep.TestDay when chosen.TestBooked => $"The test day for {name} is booked: you know more after the next race.",
            InterviewStep.TestDay => $"T books a test day for {name}: {Money(NextSeasonRules.TestDayCost)}, and the range closes in.",
            _ => $"You know all you can. ENTER or O makes {name} an offer, before a rival does."
        };
    }

    public IReadOnlyList<string> Body(GameSnapshot snapshot, InterviewsSnapshot round, int candidate, int question, int width, int height)
    {
        candidate = Math.Clamp(candidate, 0, round.Candidates.Count - 1);
        if (!IsWide(width, height))
        {
            return Compact(snapshot, round, candidate, question, width, height);
        }

        var lines = new List<string>(Steps(snapshot, round, width)) { string.Empty };
        // Three cards across, whatever the number of drivers.
        int card = (width - 2) / NextSeasonRules.MaximumCandidates;
        IReadOnlyList<string>[] cards = Enumerable.Range(0, NextSeasonRules.MaximumCandidates).Select(index =>
        {
            int wide = index == NextSeasonRules.MaximumCandidates - 1 ? width - 2 - card * index : card;
            return index < round.Candidates.Count
                ? Card(round, round.Candidates[index], index == candidate, wide)
                : Enumerable.Repeat(new string(' ', wide), CardRows).ToArray();
        }).ToArray();
        lines.AddRange(Row(1, cards));
        lines.Add(string.Empty);
        lines.AddRange(Row(2, Ask(round, round.Candidates[candidate], question), Worth(width - AskWidth - 2)));
        return lines;
    }

    private static string Kept(InterviewStep step) => step switch
    {
        InterviewStep.Call => "CALL",
        InterviewStep.Interview => "INTERVIEW",
        InterviewStep.TestDay => "TEST DAY",
        _ => "OFFER"
    };

    /// <summary>When a step comes: each race moves the round on by one.</summary>
    private static string When(GameSnapshot snapshot, InterviewsSnapshot round, InterviewStep step)
    {
        int ahead = step - round.Step;
        if (ahead < 0)
        {
            return "done";
        }

        CalendarRow[] left = snapshot.Calendar?.Rows.Where(row => row.Status != CalendarStatus.Done).ToArray() ?? Array.Empty<CalendarRow>();
        string before = left.ElementAtOrDefault(ahead) is CalendarRow race ? $"before R{race.Round} {race.Circuit}" : "after the last race";
        return ahead == 0 ? $"now, {before}" : before;
    }

    private IReadOnlyList<string> Steps(GameSnapshot snapshot, InterviewsSnapshot round, int width)
    {
        int inner = width - 4;
        int column = inner / 4;
        (InterviewStep Step, string What)[] steps =
        {
            (InterviewStep.Call, "who is interested"),
            (InterviewStep.Interview, $"ask each driver {(round.QuestionsEach == 3 ? "three" : "two")} questions"),
            (InterviewStep.TestDay, "see how good they could become"),
            (InterviewStep.Offer, "seat, seasons and pay")
        };
        string Mark(InterviewStep step) => step < round.Step ? _theme.Good(_theme.Ascii ? "x" : "✓")
            : step == round.Step ? _theme.Header(_theme.Ascii ? ">" : "▶")
            : _theme.Muted(_theme.Ascii ? "o" : "○");
        Func<string, string> Ink(InterviewStep step) => step < round.Step ? _theme.Good : step == round.Step ? _theme.Header : _theme.Muted;
        var body = new List<string>
        {
            string.Empty,
            string.Concat(steps.Select(step => PadMarkup(Mark(step.Step) + " " + Ink(step.Step)($"{(int)step.Step + 1} {Kept(step.Step)}"), column))),
            string.Concat(steps.Select(step => PadMarkup("  " +
                (step.Step == round.Step ? _theme.Section(When(snapshot, round, step.Step)) : _theme.Muted(When(snapshot, round, step.Step))), column))),
            string.Concat(steps.Select(step => PadMarkup("  " + _theme.Muted(step.What), column))),
            string.Empty,
            _theme.Section("A step takes one race.") + _theme.Muted(
                $" A round costs {Money(NextSeasonRules.RoundCost)} and a test day {Money(NextSeasonRules.TestDayCost)} for each driver. While you talk, rivals do too.")
        };
        return Panel(
            _theme, "INTERVIEW ROUND FOR NEXT SEASON", round.RunBy is string hr ? $"run by {hr} (HR, {round.RunByRating})" : "nobody runs it: hire an HR manager",
            body, width, StepsRows);
    }

    private IReadOnlyList<string> Card(InterviewsSnapshot round, InterviewCandidateSnapshot candidate, bool selected, int width)
    {
        int inner = width - 4;
        NextSeasonDriverSnapshot driver = candidate.Driver;
        int asked = candidate.Answers.Count;
        string count = $"{asked} of {round.QuestionsEach}";
        var facts = new List<string>
        {
            Fact(_theme, "Pace", _theme.Header($"{driver.Pace}"), 10),
            Fact(_theme, "Could be", _theme.Good(Range(driver.Potential)), 10),
            Fact(_theme, "Asks", Markup.Escape(Money(driver.AskingSalary)), 10),
            Fact(_theme, "Asked", asked >= round.QuestionsEach ? _theme.Good(count) : asked > 0 ? _theme.Header(count) : _theme.Bad(count), 10),
            Fact(_theme, "Test day", candidate.Tested ? _theme.Good("done") : candidate.TestBooked ? _theme.Good("booked") : _theme.Muted("no"), 10),
            string.Empty,
            driver.WontJoin is string reason ? _theme.Bad(Fit(_theme, reason, inner - 18)) : string.Empty
        };
        string dot = _theme.Ascii ? "-" : "·";
        var body = new List<string>();
        body.AddRange(Portrait(_theme, driver.Name, 0, Outfit.RaceSuit, facts));
        body.Add(string.Empty);
        body.Add(_theme.Muted("YOU KNOW"));
        IEnumerable<string> known = candidate.Answers.Select(answer => answer.Text);
        if (candidate.Tested)
        {
            known = known.Append($"The test day: {Range(driver.Potential)} is possible");
        }

        string[] lines = known.Select(text => $"{_theme.Header(dot)} {_theme.Header(Fit(_theme, text, inner - 2))}").ToArray();
        body.AddRange(lines.Length == 0 ? new[] { _theme.Muted($"{dot} Nothing yet") } : lines);
        string note = $"{Age(driver.Age)} {dot} {driver.TeamName ?? "no team"}";
        if (!selected)
        {
            return Panel(_theme, driver.Name.ToUpperInvariant(), note, body, width, CardRows);
        }

        // The driver you are on has the thick frame.
        string title = _theme.Header(Fit(_theme, driver.Name.ToUpperInvariant(), width - 8));
        int room = width - 8 - driver.Name.Length;
        string[] filled = body.Take(CardRows - 2).Concat(Enumerable.Repeat(string.Empty, Math.Max(0, CardRows - 2 - body.Count))).ToArray();
        return Box(_theme, room > 3 ? $"{title} {_theme.Muted(Fit(_theme, note, room))}" : title, filled, width, heavy: true);
    }

    private IReadOnlyList<string> Ask(InterviewsSnapshot round, InterviewCandidateSnapshot candidate, int question)
    {
        const int inner = AskWidth - 4;
        int left = Math.Max(0, round.QuestionsEach - candidate.Answers.Count);
        var body = new List<string> { string.Empty };
        for (int index = 0; index < Questions.Count; index++)
        {
            (InterviewQuestion asked, string text, string shows) = Questions[index];
            InterviewAnswer? answer = candidate.Answers.FirstOrDefault(item => item.Question == asked);
            bool here = index == question;
            string state = answer is not null ? _theme.Good("ASKED") : here && left > 0 && round.Step == InterviewStep.Interview ? _theme.Good("ENTER") : string.Empty;
            body.Add(Pick(_theme, Spread(answer is not null ? _theme.Good(text) : here ? _theme.Header(text) : Markup.Escape(text), state, inner - 2), inner, here));
            body.Add(Pick(_theme, "  " + (answer is not null ? _theme.Section(answer.Text) : _theme.Muted(shows)), inner, here && !_theme.NoColor));
            if (index < Questions.Count - 1)
            {
                body.Add(string.Empty);
            }
        }

        string note = round.Step switch
        {
            InterviewStep.Call => "after the next race",
            InterviewStep.Interview => left == 0 ? "no questions left" : left == 1 ? "one question left" : $"{left} questions left",
            _ => "the interviews are over"
        };
        return Panel(_theme, $"ASK {candidate.Driver.Name.ToUpperInvariant()}", note, body, AskWidth, AskRows);
    }

    private IReadOnlyList<string> Worth(int width)
    {
        int inner = width - 4;
        var body = new List<string> { string.Empty };
        void Add(string text)
        {
            body.AddRange(Words(_theme, text, inner));
            body.Add(string.Empty);
        }

        Add("Without it you guess the pay and the potential, and a promise can come as a surprise.");
        Add($"An HR manager rated {NextSeasonRules.ThirdQuestionRating} or better asks three questions, not two.");
        Add("Number one: a driver who wants car 1 and gets car 2 leaves after one season, whatever the deal says.");
        return Panel(_theme, "WHAT A GOOD ROUND BUYS", string.Empty, body, width, AskRows);
    }

    // ---- The small window ------------------------------------------------

    private IReadOnlyList<string> Compact(GameSnapshot snapshot, InterviewsSnapshot round, int candidate, int question, int width, int height)
    {
        InterviewCandidateSnapshot chosen = round.Candidates[candidate];
        NextSeasonDriverSnapshot driver = chosen.Driver;
        var lines = new List<string>
        {
            Strip(_theme, round.Candidates.Select(item => Last(item.Driver.Name).ToUpperInvariant()).ToArray(), candidate, width),
            " " + _theme.Header($"STEP {(int)round.Step + 1} OF 4: {Kept(round.Step)}") + " " + _theme.Muted(Fit(_theme, When(snapshot, round, round.Step), width - 30)),
            Rule(_theme, width)
        };
        string count = $"{chosen.Answers.Count} of {round.QuestionsEach}";
        lines.Add(" " + _theme.Header(Fit(_theme, driver.Name, 24)) + _theme.Muted(Fit(_theme, $", {Age(driver.Age)}, {driver.TeamName ?? "no team"}", width - 28)));
        lines.Add(" " + _theme.Muted("Pace ") + _theme.Header($"{driver.Pace}") + _theme.Muted("   Could be ") + _theme.Good(Range(driver.Potential)) +
            _theme.Muted("   Asks ") + Markup.Escape(Money(driver.AskingSalary)) + _theme.Muted("   Asked ") + Markup.Escape(count) +
            _theme.Muted("   Test ") + Markup.Escape(chosen.Tested ? "done" : chosen.TestBooked ? "booked" : "no"));
        lines.Add(string.Empty);
        for (int index = 0; index < Questions.Count; index++)
        {
            (InterviewQuestion asked, string text, string shows) = Questions[index];
            InterviewAnswer? answer = chosen.Answers.FirstOrDefault(item => item.Question == asked);
            lines.Add(Pick(_theme, answer is not null ? _theme.Good(text) : Markup.Escape(text), width, index == question));
            lines.Add("   " + (answer is not null ? _theme.Header(Fit(_theme, answer.Text, width - 4)) : _theme.Muted(Fit(_theme, shows, width - 4))));
        }

        lines.Add(string.Empty);
        lines.Add(" " + _theme.Muted(Fit(_theme, $"Each race moves the round on a step. A test day costs {Money(NextSeasonRules.TestDayCost)}.", width - 2)));
        return lines.Take(height).ToArray();
    }
}
