using PaddockMaster.Cli.Help;
using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Core;
using Spectre.Console;
using static PaddockMaster.Cli.Screens.TextBlocks;

namespace PaddockMaster.Cli.Screens;

/// <summary>The inbox: every email on the left, newest first, and the one under the cursor open on the right.</summary>
public sealed class InboxRenderer
{
    public const string MenuLabel = "Inbox";
    public const string Hints = "UP/DOWN email  ENTER answer  ESC back";

    /// <summary>The widest a line of an email runs, so a big window stays easy to read.</summary>
    private const int LongestLine = 80;
    private readonly Theme _theme;

    public InboxRenderer(Theme theme)
    {
        _theme = theme;
    }

    public static IReadOnlyList<MailSnapshot> Mails(GameSnapshot snapshot) =>
        snapshot.Mail ?? Array.Empty<MailSnapshot>();

    /// <summary>Where the cursor starts: the newest email not read yet, else the newest.</summary>
    public static int Initial(GameSnapshot snapshot) =>
        Math.Max(0, Mails(snapshot).ToList().FindIndex(mail => !mail.Read));

    /// <summary>The unread count for the Team HQ menu, or null when everything is read.</summary>
    public static string? Badge(GameState state) =>
        state.Mail?.Count(mail => !mail.Read) is > 0 and int unread ? $"({unread})" : null;

    /// <summary>What ENTER does for an email that waits for an answer; null for the others.</summary>
    public static string? Advice(GameSnapshot snapshot, int index) =>
        Mails(snapshot).ElementAtOrDefault(index) is { NeedsReply: true } mail
            ? mail.Kind == MailKind.Driver
                ? $"{mail.From} waits for an answer: ENTER to talk about a new deal."
                : $"{mail.From} waits for an answer: ENTER to match the offer or let them go."
            : null;

    public IReadOnlyList<string> Body(GameSnapshot snapshot, int selected, int width, int height)
    {
        IReadOnlyList<MailSnapshot> mails = Mails(snapshot);
        if (mails.Count == 0)
        {
            return new[] { " " + _theme.Muted("No emails yet. Your team, the board and the sponsor write after races.") };
        }

        selected = Math.Clamp(selected, 0, mails.Count - 1);
        int listWidth = Math.Clamp(width * 2 / 5, 30, 62);
        return Side(
            List(snapshot, mails, selected, listWidth, height),
            Open(snapshot, mails[selected], width - listWidth - 2, height),
            listWidth).ToArray();
    }

    // ---- The list --------------------------------------------------------

    private IReadOnlyList<string> List(GameSnapshot snapshot, IReadOnlyList<MailSnapshot> mails, int selected, int width, int height)
    {
        string unread = snapshot.UnreadMail == 0 ? "ALL READ" : $"{snapshot.UnreadMail} UNREAD";
        var lines = new List<string>
        {
            Spread(_theme.Header(" INBOX"), snapshot.UnreadMail == 0 ? _theme.Muted(unread) : _theme.Header(unread), width)
        };
        string[] rows = mails.Select((mail, index) => Row(snapshot, mail, index == selected, width)).ToArray();
        lines.AddRange(Scrolled(_theme, rows, selected, height - 1));
        return lines;
    }

    private string Row(GameSnapshot snapshot, MailSnapshot mail, bool selected, int width)
    {
        // A wide list also has room for who wrote.
        int from = width >= 50 ? 18 : 0;
        string mark = mail.NeedsReply ? "!" : mail.Read ? " " : _theme.Ascii ? "*" : "●";
        string text = Pad(When(snapshot, mail), 6) +
            (from > 0 ? Pad(Fit(_theme, mail.From, from - 1), from) : string.Empty);
        text += Pad(Fit(_theme, mail.Subject, width - 3 - text.Length), width - 3 - text.Length);
        if (selected)
        {
            return _theme.Selected($" {mark} {text}");
        }

        return " " + (mail.NeedsReply ? _theme.Warning(mark) : _theme.Good(mark)) + " " +
            (mail.Read ? Markup.Escape(text) : _theme.Header(text));
    }

    /// <summary>"R4", "PRE" before the first round, or "S1 R4" for a season gone by.</summary>
    private static string When(GameSnapshot snapshot, MailSnapshot mail) =>
        (mail.Season == snapshot.SeasonNumber ? string.Empty : $"S{mail.Season} ") +
        (mail.Round > 0 ? $"R{mail.Round}" : "PRE");

    // ---- The open email --------------------------------------------------

    private IReadOnlyList<string> Open(GameSnapshot snapshot, MailSnapshot mail, int width, int height)
    {
        int inner = width - 4;
        int room = height - 2;
        string dot = _theme.Ascii ? "-" : "·";
        string title = $"SEASON {mail.Season} {dot} {(mail.Round > 0 ? $"ROUND {mail.Round}" : "BEFORE ROUND 1")}";

        IReadOnlyList<string> foot = mail.NeedsReply
            ? new[] { _theme.Good(Fit(_theme, $"{(_theme.Ascii ? ">" : "▶")} ENTER to answer", inner)) }
            : mail.Outcome is string outcome
                ? HelpContent.Wrap(outcome, Math.Min(inner, LongestLine)).Select(_theme.Look).ToArray()
                : Array.Empty<string>();
        string[][] paragraphs = mail.Body.Split('\n')
            .Select(paragraph => HelpContent.Wrap(paragraph, Math.Min(inner, LongestLine)).Select(Markup.Escape).ToArray())
            .ToArray();
        int text = paragraphs.Sum(paragraph => paragraph.Length);

        // The writer's face, where the window has room for it above the whole email.
        bool face = inner >= 56 && room >= Faces.Rows + 1 + text + paragraphs.Length + foot.Count;
        var lines = new List<string>(face ? Portrait(snapshot, mail, inner) : Heading(mail, inner));
        lines.Add(_theme.Muted(new string(_theme.Ascii ? '-' : '─', inner)));

        // Blank lines between paragraphs give way first when it is tight.
        int spare = room - lines.Count - text - foot.Count;
        for (int index = 0; index < paragraphs.Length; index++)
        {
            lines.AddRange(paragraphs[index]);
            bool last = index == paragraphs.Length - 1;
            if (spare > 0 && (!last || foot.Count > 0))
            {
                lines.Add(string.Empty);
                spare--;
            }
        }

        lines.AddRange(foot);
        if (height >= 24)
        {
            lines.AddRange(Enumerable.Repeat(string.Empty, Math.Max(0, room - lines.Count)));
        }

        return Box(_theme, _theme.Muted(title), lines, width);
    }

    private IReadOnlyList<string> Heading(MailSnapshot mail, int inner)
    {
        var lines = HelpContent.Wrap(mail.Subject, inner).Select(_theme.Header).ToList();
        string role = (_theme.Ascii ? " - " : " · ") + mail.FromRole;
        lines.Add(Markup.Escape(Fit(_theme, mail.From, inner)) +
            _theme.Muted(Fit(_theme, role, Math.Max(0, inner - mail.From.Length))));
        return lines;
    }

    private IReadOnlyList<string> Portrait(GameSnapshot snapshot, MailSnapshot mail, int inner)
    {
        // The same face as on the staff screen, which also goes by age.
        int age = snapshot.Team?.Staff.FirstOrDefault(member => member.Name == mail.From)?.Age ?? 0;
        (IReadOnlyList<string> face, int faceWidth) = Faces.Block(
            _theme, mail.From, age, mail.Kind == MailKind.Driver ? Outfit.RaceSuit : Outfit.Shirt);
        int beside = inner - faceWidth - 2;
        var facts = new List<string> { string.Empty };
        facts.AddRange(HelpContent.Wrap(mail.Subject, beside).Select(_theme.Header));
        facts.Add(string.Empty);
        facts.Add(_theme.Muted("From ") + Markup.Escape(Fit(_theme, mail.From, beside - 5)));
        facts.Add(_theme.Muted("     " + Fit(_theme, mail.FromRole, beside - 5)));
        return face.Select((line, row) => line + "  " + (row < facts.Count ? facts[row] : string.Empty)).ToArray();
    }
}
