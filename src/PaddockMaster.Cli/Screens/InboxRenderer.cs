using PaddockMaster.Cli.Help;
using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Core;
using Spectre.Console;
using static PaddockMaster.Cli.Screens.TextBlocks;

namespace PaddockMaster.Cli.Screens;

/// <summary>The folders of the inbox, in the order LEFT/RIGHT moves through them.</summary>
public enum InboxFolder
{
    All,
    ToDo,
    People,
    Car,
    Board
}

/// <summary>
/// The inbox (design board 66): every email on the left, newest first, and the
/// one under the cursor open on the right. The TO DO folder lists what waits
/// for you instead, the most urgent first, and opens the screen for it.
/// </summary>
public sealed class InboxRenderer
{
    public const string MenuLabel = "Inbox";
    public const string Hints = "LEFT/RIGHT folder  UP/DOWN email  ENTER answer or open  ESC back";
    public const string TodoHints = "LEFT/RIGHT folder  UP/DOWN item  ENTER open the screen  L later  ESC back";

    /// <summary>The widest a line of an email runs, so a big window stays easy to read.</summary>
    private const int LongestLine = 80;
    private readonly Theme _theme;

    public InboxRenderer(Theme theme)
    {
        _theme = theme;
    }

    private static readonly InboxFolder[] Folders = Enum.GetValues<InboxFolder>();

    /// <summary>The emails in a folder; none in TO DO, which has <see cref="Todos"/>.</summary>
    public static IReadOnlyList<MailSnapshot> Mails(GameSnapshot snapshot, InboxFolder folder = InboxFolder.All)
    {
        IReadOnlyList<MailSnapshot> mails = snapshot.Mail ?? Array.Empty<MailSnapshot>();
        return folder == InboxFolder.All ? mails : mails.Where(mail => FolderOf(mail.Kind) == folder).ToArray();
    }

    private static InboxFolder FolderOf(MailKind kind) => kind switch
    {
        MailKind.Board or MailKind.Sponsor => InboxFolder.Board,
        MailKind.Race or MailKind.Car => InboxFolder.Car,
        MailKind.Weekend => InboxFolder.All,
        _ => InboxFolder.People
    };

    public static IReadOnlyList<TodoSnapshot> Todos(GameSnapshot snapshot) => snapshot.Todo ?? Array.Empty<TodoSnapshot>();

    public static int Count(GameSnapshot snapshot, InboxFolder folder) =>
        folder == InboxFolder.ToDo ? Todos(snapshot).Count : Mails(snapshot, folder).Count;

    public static InboxFolder Step(InboxFolder folder, int step) => (InboxFolder)(((int)folder + step + Folders.Length) % Folders.Length);

    /// <summary>The screen ENTER opens for an email with nothing to answer, or null.</summary>
    public static string? Opens(MailSnapshot mail) => mail.Kind switch
    {
        MailKind.Weekend => "the to-do list",
        MailKind.Growth => DriverGrowthRenderer.MenuLabel,
        MailKind.Market => "next season's drivers",
        _ => null
    };

    public static string Name(TodoPlace place) => place switch
    {
        TodoPlace.StaffOffer => "the offer",
        TodoPlace.Contracts => ContractsRenderer.MenuLabel,
        TodoPlace.Interviews => InterviewsRenderer.MenuLabel,
        TodoPlace.Jobs => WorkRenderer.MenuLabel,
        TodoPlace.Parts => "Car & parts",
        _ => "Driver market"
    };

    /// <summary>Where the cursor starts: the newest email not read yet, else the newest.</summary>
    public static int Initial(GameSnapshot snapshot) =>
        Math.Max(0, Mails(snapshot).ToList().FindIndex(mail => !mail.Read));

    /// <summary>The unread count for the Team HQ menu, or null when everything is read.</summary>
    public static string? Badge(GameState state) =>
        state.Mail?.Count(mail => !mail.Read) is > 0 and int unread ? $"({unread})" : null;

    /// <summary>What ENTER does for an email that waits for an answer; null for the others.</summary>
    public static string? Advice(GameSnapshot snapshot, int index, InboxFolder folder = InboxFolder.All)
    {
        if (folder == InboxFolder.ToDo)
        {
            return Todos(snapshot).ElementAtOrDefault(index) is TodoSnapshot todo
                ? $"{todo.Subject}: ENTER opens {Name(todo.Place)}." + (todo.CanWait ? " L puts it off until after the next race." : string.Empty)
                : "Nothing waits for you.";
        }

        return Mails(snapshot, folder).ElementAtOrDefault(index) is { NeedsReply: true } mail
            ? mail.Kind is MailKind.Driver or MailKind.Contract
                ? $"{mail.From} waits for an answer: ENTER to talk about a new deal."
                : $"{mail.From} waits for an answer: ENTER to match the offer or let them go."
            : null;
    }

    public IReadOnlyList<string> Body(GameSnapshot snapshot, int selected, int width, int height, InboxFolder folder = InboxFolder.All)
    {
        string strip = PeopleLayout.Strip(_theme, Folders.Select(item => item switch
        {
            InboxFolder.ToDo => Todos(snapshot).Count is > 0 and int todo ? $"TO DO {todo}" : "TO DO",
            _ => item.ToString().ToUpperInvariant()
        }).ToArray(), (int)folder, width - 12);
        string unread = snapshot.UnreadMail == 0 ? "ALL READ" : $"{snapshot.UnreadMail} UNREAD";
        var lines = new List<string>
        {
            Spread(strip, snapshot.UnreadMail == 0 ? _theme.Muted(unread) : _theme.Header(unread), width)
        };
        int count = Count(snapshot, folder);
        if (count == 0 && folder != InboxFolder.ToDo)
        {
            lines.Add(string.Empty);
            lines.Add(" " + _theme.Muted("No emails here yet. Your team, the board and the sponsor write after races."));
            return lines;
        }

        bool roomy = height >= 30;
        if (roomy)
        {
            lines.Add(PeopleLayout.Rule(_theme, width));
        }

        int rows = height - lines.Count;
        selected = Math.Clamp(selected, 0, Math.Max(0, count - 1));
        int listWidth = PeopleLayout.IsWide(width, rows) ? 70 : Math.Clamp(width * 2 / 5, 30, 62);
        int openWidth = width - listWidth - 2;
        bool boxed = PeopleLayout.IsWide(width, rows);
        IReadOnlyList<string> Boxed(string title, string note, Func<int, int, IReadOnlyList<string>> list) => boxed
            ? PeopleLayout.Panel(_theme, title, note, list(listWidth - 4, rows - 2), listWidth, rows)
            : list(listWidth, rows);
        if (folder == InboxFolder.ToDo)
        {
            lines.AddRange(Side(
                Boxed("TO DO", "most urgent first", (wide, high) => TodoList(snapshot, selected, wide, high)),
                count == 0 ? Array.Empty<string>() : OpenTodo(snapshot, Todos(snapshot)[selected], openWidth, rows),
                listWidth));
            return lines;
        }

        IReadOnlyList<MailSnapshot> mails = Mails(snapshot, folder);
        IReadOnlyList<string> list = Boxed("EMAILS", "newest first", (wide, high) =>
            Scrolled(_theme, mails.Select((mail, index) => Row(snapshot, mail, index == selected, wide)).ToArray(), selected, high));
        lines.AddRange(Side(list, Open(snapshot, mails[selected], openWidth, rows), listWidth));
        return lines;
    }

    // ---- The to-do list --------------------------------------------------

    private static string? NextCircuit(GameSnapshot snapshot) =>
        snapshot.Calendar?.Rows.FirstOrDefault(row => row.Status == CalendarStatus.Next)?.Circuit;

    private IReadOnlyList<string> TodoList(GameSnapshot snapshot, int selected, int width, int rows)
    {
        IReadOnlyList<TodoSnapshot> todos = Todos(snapshot);
        bool roomy = rows >= 24;
        var lines = new List<string>();
        int at = 0;
        bool? urgent = null;
        for (int index = 0; index < todos.Count; index++)
        {
            TodoSnapshot todo = todos[index];
            bool now = !todo.CanWait;
            if (urgent != now)
            {
                urgent = now;
                string heading = now ? $"BEFORE {(NextCircuit(snapshot) ?? "THE NEXT RACE").ToUpperInvariant()}" : "LATER";
                if (roomy && lines.Count == 0)
                {
                    lines.Add(string.Empty);
                }

                lines.Add(_theme.Header(heading) + " " + PeopleLayout.Rule(_theme, width - heading.Length - 2));
                if (roomy)
                {
                    lines.Add(string.Empty);
                }
            }

            string left = now ? "next race" : PeopleLayout.Races(todo.RacesLeft);
            string subject = Fit(_theme, todo.Subject, width - left.Length - 6);
            if (index == selected)
            {
                at = lines.Count;
            }

            lines.Add(PeopleLayout.Pick(
                _theme,
                Spread((now ? _theme.Bad("!") : _theme.Header("!")) + " " + (index == selected ? _theme.Header(subject) : Markup.Escape(subject)),
                    now ? _theme.Bad(left) : _theme.Header(left), width - 2),
                width,
                index == selected));
            if (roomy)
            {
                lines.Add(PeopleLayout.Pick(_theme, "  " + _theme.Muted(Fit(_theme, todo.Detail, width - 4)), width, index == selected && !_theme.NoColor));
                lines.Add(string.Empty);
            }
        }

        if (todos.Count == 0)
        {
            lines.AddRange(new[] { string.Empty, " " + _theme.Good("Nothing waits for you."), string.Empty });
        }

        // The rest of a tall list: what is new, so TO DO can be the only folder you look at.
        MailSnapshot[] fresh = Mails(snapshot).Where(mail => !mail.Read && !mail.NeedsReply && mail.Kind != MailKind.Weekend).ToArray();
        string dot = _theme.Ascii ? "*" : "●";
        if (roomy && fresh.Length > 0 && rows - lines.Count >= 9)
        {
            const string heading = "NEW, NOTHING TO ANSWER";
            lines.Add(_theme.Header(heading) + " " + PeopleLayout.Rule(_theme, width - heading.Length - 2));
            lines.Add(string.Empty);
            foreach (MailSnapshot mail in fresh.Take((rows - lines.Count - 4) / 3))
            {
                lines.Add($" {_theme.Good(dot)} {Markup.Escape(Fit(_theme, mail.Subject, width - 4))}");
                lines.Add("   " + _theme.Muted(Fit(_theme, $"{mail.From}, {mail.FromRole}", width - 4)));
                lines.Add(string.Empty);
            }
        }

        if (roomy && rows - lines.Count >= 4)
        {
            lines.AddRange(Enumerable.Repeat(string.Empty, rows - lines.Count - 3));
            lines.Add(_theme.Muted("An item leaves TO DO when you act on it or its race has gone."));
            lines.Add(_theme.Header("L") + _theme.Muted(" puts it off until after the next race, if it can wait."));
            return lines;
        }

        return Scrolled(_theme, lines, at, rows);
    }

    private IReadOnlyList<string> OpenTodo(GameSnapshot snapshot, TodoSnapshot todo, int width, int rows)
    {
        int inner = width - 4;
        TeamSnapshot? team = snapshot.Team;
        StaffSnapshot? Holder(string role) => team?.Staff.FirstOrDefault(member => member.Role == role);
        bool driver = team?.Drivers.Any(item => item.Id == todo.PersonId) == true;
        StaffSnapshot? staff = driver ? null : team?.Staff.FirstOrDefault(item => item.Id == todo.PersonId) ?? Holder(todo.Place switch
        {
            TodoPlace.Parts => StaffRules.ChiefMechanic,
            TodoPlace.Interviews or TodoPlace.DriverMarket => StaffRules.HrRecruitment,
            _ => StaffRules.SportingDirector
        });
        string? name = driver ? team!.Drivers.First(item => item.Id == todo.PersonId).Name : staff?.Name;
        string left = todo.CanWait ? $"{PeopleLayout.Races(todo.RacesLeft)} to do it in" : "before the next race";
        IReadOnlyList<string> text = HelpContent.Wrap(todo.Body, Math.Min(inner, LongestLine));
        var facts = new List<string> { string.Empty };
        facts.AddRange(HelpContent.Wrap(todo.Subject, Math.Max(10, inner - 18)).Select(_theme.Header));
        facts.Add(string.Empty);
        facts.Add(Markup.Escape(Fit(_theme, name ?? "Team office", inner - 18)));
        facts.Add(_theme.Muted(Fit(_theme, driver ? "Driver" : staff?.Role ?? "Administration", inner - 18)));
        facts.Add(todo.CanWait ? _theme.Muted(left) : _theme.Bad(left));
        bool face = name is not null && inner >= 40 && rows >= text.Count + 16;
        var body = new List<string>(face
            ? PeopleLayout.Portrait(_theme, name!, staff?.Age ?? 0, driver ? Outfit.RaceSuit : Outfit.Shirt, facts)
            : HelpContent.Wrap(todo.Subject, inner).Select(_theme.Header).Append(todo.CanWait ? _theme.Muted(left) : _theme.Bad(left)));
        body.Add(PeopleLayout.Rule(_theme, inner));
        body.AddRange(text.Select(Markup.Escape));
        body.Add(string.Empty);
        body.Add(_theme.Good(Fit(_theme, $"{(_theme.Ascii ? ">" : "▶")} ENTER opens {Name(todo.Place)}", inner)));
        if (todo.CanWait)
        {
            body.Add(_theme.Muted(Fit(_theme, "  L puts it off until after the next race", inner)));
        }

        // A tall window has room for the whole list with the screens it opens: a checklist until the lights go out.
        TodoSnapshot[] urgent = Todos(snapshot).Where(item => !item.CanWait).ToArray();
        if (urgent.Length > 1 && rows - body.Count >= urgent.Length * 3 + 8)
        {
            body.Add(string.Empty);
            body.Add(PeopleLayout.Rule(_theme, inner));
            body.Add(_theme.Header("EVERYTHING FOR THE NEXT RACE"));
            for (int index = 0; index < urgent.Length; index++)
            {
                TodoSnapshot item = urgent[index];
                string opens = $"opens {Name(item.Place)}";
                string subject = Fit(_theme, item.Subject, inner - opens.Length - 6);
                body.Add(string.Empty);
                body.Add(Spread(
                    _theme.Header(Pad($"{index + 1}", 4)) + (item.Key == todo.Key ? _theme.Header(subject) : Markup.Escape(subject)),
                    _theme.Good(opens), inner));
                body.Add("    " + _theme.Muted(Fit(_theme, item.Detail, inner - 4)));
            }
        }

        string title = todo.CanWait ? "LATER" : $"BEFORE {(NextCircuit(snapshot) ?? "THE NEXT RACE").ToUpperInvariant()}";
        return PeopleLayout.Panel(_theme, title, string.Empty, body, width, Math.Min(rows, rows >= 24 ? rows : body.Count + 2));
    }

    // ---- The list --------------------------------------------------------

    private string Row(GameSnapshot snapshot, MailSnapshot mail, bool selected, int width)
    {
        // A wide list also has room for who wrote.
        int from = width >= 50 ? 18 : 0;
        string mark = mail.NeedsReply ? "!" : mail.Read ? " " : _theme.Ascii ? "*" : "●";
        string text = Pad(When(snapshot, mail), 7) +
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
                : Opens(mail) is string place
                    ? new[] { _theme.Good(Fit(_theme, $"{(_theme.Ascii ? ">" : "▶")} ENTER opens {place}", inner)) }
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
