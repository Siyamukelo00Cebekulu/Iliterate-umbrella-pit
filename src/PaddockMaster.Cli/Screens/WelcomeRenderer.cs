using PaddockMaster.Cli.RaceDisplay;
using Spectre.Console;

namespace PaddockMaster.Cli.Screens;

/// <summary>
/// The two pages a new player sees before the tutorial: the welcome with
/// the keys and colours, and how every screen is laid out.
/// </summary>
public sealed class WelcomeRenderer
{
    public const string WelcomeHints = "LEFT/RIGHT move  ENTER choose  S skip";
    public const string ReadingHints = "ENTER next  ESC back";

    private readonly Theme _theme;

    public WelcomeRenderer(Theme theme)
    {
        _theme = theme;
    }

    /// <summary>The two choices on the welcome page, left to right.</summary>
    public static IReadOnlyList<string> Choices(FirstSessionTutorial tutorial) => new[]
    {
        tutorial.Progress.Steps.Count > 0 ? "CONTINUE TUTORIAL" : "START TUTORIAL",
        "Skip for now"
    };

    public IReadOnlyList<string> Welcome(string teamName, FirstSessionTutorial tutorial, int selected, int width)
    {
        string rule = _theme.Muted(new string(_theme.Ascii ? '-' : '─', width));
        var lines = new List<string>
        {
            Markup.Escape($" You run {teamName}: build the car, hire the people and make the calls"),
            Markup.Escape(" from the pit wall. Ten races, one championship."),
            rule,
            " " + _theme.Header(TextBlocks.Pad("KEYS", 38)) + _theme.Header("COLOURS")
        };

        (string Key, string What)[] keys =
        {
            ("ARROWS", "move the selection"),
            ("ENTER", "do the highlighted thing"),
            ("ESC", "go back one screen"),
            ("TAB", "next pit-wall screen"),
            ("LEFT/RIGHT", "switch tabs"),
            ("?", "help for this screen"),
            ("> type", "give orders in a session")
        };
        (Func<string, string> Style, string Name, string What)[] colours =
        {
            (_theme.Selected, "SELECTED", "where ENTER will act"),
            (_theme.Header, "BRIGHT", "numbers that matter"),
            (_theme.Good, "GREEN", "good news, the next step"),
            (_theme.Bad, "RED", "a risk: act soon"),
            (_theme.Look, "BLUE", "where the tutorial points"),
            (_theme.Muted, "DIM", "background detail"),
            (Markup.Escape, string.Empty, string.Empty)
        };
        for (int row = 0; row < keys.Length; row++)
        {
            string key = " " + _theme.Header(TextBlocks.Pad(keys[row].Key, 11)) + Markup.Escape(TextBlocks.Pad(keys[row].What, 27));
            (Func<string, string> style, string name, string what) = colours[row];
            string colour = name.Length == 0 ? string.Empty : style(TextBlocks.Pad(name, 9)) + " " + Markup.Escape(what);
            lines.Add(key + colour);
        }

        lines.Add(rule);
        lines.Add(" " + _theme.Header("THE TUTORIAL") + Markup.Escape("  eight steps; 6-8 are a weekend that doesn't count"));
        string Step(TutorialStop stop) =>
            (tutorial.IsDone(stop) ? _theme.Good(_theme.Ascii ? "+" : "✓") : " ") +
            Markup.Escape($"{(int)stop} {FirstSessionTutorial.Name(stop)}");
        TutorialStop[] stops = Enum.GetValues<TutorialStop>();
        lines.Add(" " + string.Join("   ", stops.Take(4).Select(Step)));
        lines.Add(" " + string.Join("   ", stops.Skip(4).Select(Step)));
        lines.Add(rule);

        IReadOnlyList<string> choices = Choices(tutorial);
        string arrow = _theme.Ascii ? ">" : "▶";
        lines.Add("  " + string.Join("   ", choices.Select((choice, index) => index == selected
            ? _theme.Selected($" {(index == 0 ? arrow + " " : string.Empty)}{choice} ")
            : Markup.Escape($" {choice} "))));
        return lines;
    }

    public IReadOnlyList<string> Reading(string budget, int width)
    {
        bool ascii = _theme.Ascii;
        char h = ascii ? '-' : '─';
        string v = ascii ? "|" : "│";
        (string tl, string tr, string ml, string mr, string bl, string br) = ascii
            ? ("+", "+", "+", "+", "+", "+")
            : ("┌", "┐", "├", "┤", "└", "┘");
        const int Inner = 35;
        string Edge(string left, string right) => "  " + _theme.Muted(left + new string(h, Inner) + right);
        string Row(string inside, string label = "", string what = "") =>
            "  " + _theme.Muted(v) + Markup.Escape(TextBlocks.Pad(" " + inside, Inner)) + _theme.Muted(v) +
            (label.Length == 0 ? string.Empty : " " + _theme.Look(TextBlocks.Pad(label, 12)) + Markup.Escape(what));
        string arrow = ascii ? ">" : "▶";
        string box = ascii ? "[" : "┌";
        string boxEnd = ascii ? "]" : "┐";
        string under = ascii ? "[" + new string('-', 12) + "]" : "└" + new string('─', 12) + "┘";

        return new[]
        {
            Markup.Escape(" Every screen is built the same way. Learn these six parts once."),
            string.Empty,
            Edge(tl, tr),
            Row(TextBlocks.Pad("1  TEAM HQ", 20) + budget.PadLeft(13), "1 HEADER", "where you are, money"),
            Edge(ml, mr),
            Row($"2  {box} NEXT EVENT {boxEnd}  {box} BUDGET {boxEnd}", "2 PANELS", "the facts you decide on"),
            Row($"   {under}"),
            Row("3  Car & parts", "3 SELECTION", "what ENTER will act on"),
            Row($"4  {arrow} CONTINUE RACE WEEKEND  ENTER", "4 ACTION", "the main move, in green"),
            Edge(ml, mr),
            Row("5  Gearbox at 18%. Replace it?", "5 ADVICE", "your team flags problems"),
            Row("6  ARROWS move  ENTER select", "6 KEYS", "what works here"),
            Edge(bl, br),
            string.Empty,
            Markup.Escape(" When you are unsure, read the advice line first, then press ENTER.")
        };
    }
}
