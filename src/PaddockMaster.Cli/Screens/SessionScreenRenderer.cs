using System.Globalization;
using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Cli.RaceDisplay.Commands;
using PaddockMaster.Cli.RaceDisplay.Iso;
using PaddockMaster.Cli.Title;
using PaddockMaster.Core;
using Spectre.Console;

namespace PaddockMaster.Cli.Screens;

/// <summary>What the host adds to a session snapshot: input line, selection, messages, animation.</summary>
public sealed record SessionScreenState(
    string CircuitName,
    int SelectedCar = 1,
    string Input = "",
    string? Feedback = null,
    bool Paused = false,
    int Speed = 1,
    IReadOnlyList<string>? Messages = null,
    double SectorFraction = 0,
    RaceCamera Camera = RaceCamera.Circuit,
    OrderMenuView? Menu = null,
    DecisionView? Decision = null);

/// <summary>
/// The practice and qualifying screen, 80x24 and up, laid out like the race's
/// map wall: a status line, the circuit with every car on track, the timing
/// beside it with what the session is about below (setup, feedback and run
/// plan in practice; the live lap, the cut and tyres in qualifying), your two
/// cars and the command line. Built from lines of markup so every line is
/// exactly the screen width.
/// </summary>
public sealed partial class SessionScreenRenderer
{
    private const int CarsHeight = 4;
    private const int CommandHeight = 3;
    private const int Chrome = 4;
    private readonly Theme _theme;
    private readonly IsoRaceMap _isoMap;

    public SessionScreenRenderer(Theme theme)
    {
        _theme = theme;
        _isoMap = new IsoRaceMap(theme.Pixels);
    }

    /// <summary>The screen as text, with the circuit drawn flat.</summary>
    public IReadOnlyList<string> Lines(TrackSessionSnapshot snapshot, SessionScreenState state, int width = 80, int height = 24)
    {
        (int columns, int rows) = MapSize(width, height);
        return Screen(snapshot, state, width, height, MapTitle(state), MapRows(snapshot, state, columns, rows));
    }

    private static (int Width, int MapWidth, int SideWidth, int MainHeight) Shape(int width, int height)
    {
        width = Math.Max(80, width);
        // One row stays free under a whole screen; above a tutorial card the
        // session gets fewer than 24 rows and uses them all.
        int total = height < 24 ? Math.Max(18, height) : height - 1;
        int sideWidth = width >= 150 ? 50 : Math.Clamp(width * 2 / 5, 40, 48);
        return (width, width - sideWidth, sideWidth, total - 1 - CarsHeight - CommandHeight);
    }

    /// <summary>The cells inside the map panel.</summary>
    private static (int Columns, int Rows) MapSize(int width, int height)
    {
        (_, int mapWidth, _, int mainHeight) = Shape(width, height);
        return (mapWidth - Chrome, mainHeight - 2);
    }

    private IReadOnlyList<string> Screen(
        TrackSessionSnapshot snapshot, SessionScreenState state, int width, int height, string mapTitle, IReadOnlyList<string> mapRows)
    {
        (width, int mapWidth, int sideWidth, int mainHeight) = Shape(width, height);
        var lines = new List<string> { StatusLine(snapshot, state, width) };
        IReadOnlyList<string> map = Box(mapTitle, mapRows, mapWidth, mainHeight);
        IReadOnlyList<string> side = Box(
            snapshot.Kind == SessionKind.Practice ? "TIMING · BEST LAPS" : $"TIMING · {PartName(snapshot)}",
            SideRows(snapshot, state, sideWidth - Chrome, mainHeight - 2),
            sideWidth,
            mainHeight);
        lines.AddRange(map.Zip(side, (left, right) => left + right));
        lines.AddRange(Box("YOUR CARS", CarRows(snapshot, state, width - Chrome), width, CarsHeight));
        // As in the race: what waits for an answer is in the top edge of the order panel.
        string? decision = state.Decision is null ? null : DecisionBar.Draw(_theme, state.Decision, width - 2);
        lines.AddRange(Box(null, new[] { CommandRow(snapshot, state, width - Chrome) }, width, CommandHeight, decision));
        return _theme.Ascii ? lines.Select(Ascii).ToArray() : lines;
    }

    public static string PartName(TrackSessionSnapshot snapshot) => snapshot.Kind == SessionKind.Practice
        ? "PRACTICE"
        : snapshot.Part == SessionPart.Finished ? "QUALIFYING" : snapshot.Part.ToString().ToUpperInvariant();

    /// <summary>The orders worth knowing, as many as fit in <paramref name="width"/>.</summary>
    public static string Hints(SessionKind kind, int width)
    {
        // The most dispensable first: the help lists them all.
        var hints = kind == SessionKind.Practice
            ? new List<string> { "Enter orders", "? help", "1/2 car", "run soft 3", "long run", "box", "setup", "+/- pace", "Space pause", "speed 4", "skip" }
            : new List<string> { "Enter orders", "? help", "1/2 car", "run soft", "abort lap", "box", "+/- pace", "Space pause", "speed 4", "skip" };
        foreach (string spare in new[] { "speed 4", "skip", "box", "Space pause", "+/- pace" })
        {
            if (string.Join("  ", hints).Length <= width)
            {
                break;
            }

            hints.Remove(spare);
        }

        return string.Join("  ", hints);
    }

    private string StatusLine(TrackSessionSnapshot snapshot, SessionScreenState state, int width)
    {
        int length = TrackSession.PartTicks.GetValueOrDefault(snapshot.Part);
        int filled = length == 0 ? 10 : (int)Math.Round(10d * (length - snapshot.TicksLeft) / length);
        string bar = $"[{new string('#', filled)}{new string('-', 10 - filled)}]";
        string clock = snapshot.Finished || snapshot.TicksLeft == 0
            ? "CHEQUERED FLAG"
            : $"{Clock(SecondsLeft(snapshot, state.SectorFraction)),5} LEFT";
        string speed = state.Paused ? "PAUSED" : $"SPEED {state.Speed}x";
        string line = _theme.Header($"{PartName(snapshot)} {bar}  {clock}  {speed}");
        if (!snapshot.Finished)
        {
            line += "  " + _theme.Flag(RaceFlagState.Green);
        }

        string track = snapshot.Wetness >= 0.6 ? "WET" : snapshot.Wetness >= RaceWeather.DampThreshold ? "DAMP" : "DRY";
        string rain = snapshot.Rain <= 0.05 ? "NONE" : snapshot.Rain < 0.4 ? "LIGHT" : "HEAVY";
        var extras = new List<string> { $"TRACK {snapshot.TrackTemperature:0}°C · {track}", $" · RAIN {rain}" };
        if (snapshot.Cut > 0)
        {
            int running = snapshot.Cars.Count(car => car.State != SessionCarState.KnockedOut);
            extras.Add($"   {running} CARS · {running - snapshot.Cut} KNOCKED OUT AT THE FLAG");
        }

        string gap = "   ";
        foreach (string extra in extras)
        {
            if (TextBlocks.Visible(line) + gap.Length + extra.Length > width - 1)
            {
                break;
            }

            line += gap + (track == "DRY" || extra.Contains("CARS", StringComparison.Ordinal) ? _theme.Muted(extra) : _theme.Warning(extra));
            gap = string.Empty;
        }

        return TextBlocks.PadMarkup(line, width);
    }

    /// <summary>
    /// The clock between two steps of the session. A step is up to two minutes
    /// long, so it runs down with the sector the cars are driving.
    /// </summary>
    public static int SecondsLeft(TrackSessionSnapshot snapshot, double sectorFraction)
    {
        if (snapshot.TicksLeft <= 0)
        {
            return snapshot.SecondsLeft;
        }

        double step = snapshot.SecondsLeft / (double)snapshot.TicksLeft;
        return (int)Math.Ceiling(snapshot.SecondsLeft - step * Math.Clamp(sectorFraction, 0, 1));
    }

    private string CommandRow(TrackSessionSnapshot snapshot, SessionScreenState state, int width)
    {
        string prompt = $"CAR {state.SelectedCar} >";
        if (state.Menu is OrderMenuView menu && !snapshot.Finished)
        {
            return _theme.Header(prompt) + " " + OrderMenu.Draw(_theme, menu, width - prompt.Length - 1);
        }

        string typed = $" {state.Input}{(snapshot.Finished ? string.Empty : "_")}  ";
        int room = Math.Max(0, width - prompt.Length - typed.Length);
        string status = snapshot.Finished
            ? "Session over. Press any key."
            : state.Feedback ?? Hints(snapshot.Kind, room);
        return _theme.Header(prompt) + Markup.Escape(typed + TextBlocks.Fit(_theme, status, room));
    }

    // ---- Map -----------------------------------------------------------------

    private static string MapTitle(SessionScreenState state) => $"MAP · {state.CircuitName.ToUpperInvariant()}";

    private IReadOnlyList<string> MapRows(TrackSessionSnapshot snapshot, SessionScreenState state, int width, int height)
    {
        TrackShape shape = TrackMaps.For(SeasonCalendar.Find(state.CircuitName).Code);
        var rows = TrackMaps.Render(_theme, shape, width, height - 1, MapMarkers(snapshot, state.SectorFraction, _theme.Ascii)).ToList();
        int garage = snapshot.Cars.Count(car => car.State == SessionCarState.Garage);
        bool roomy = width >= 72;
        string lap = snapshot.Kind == SessionKind.Practice ? "flying lap" : "push lap";
        string push = _theme.Ascii ? "o" : "●";
        string slow = _theme.Ascii ? "c" : "○";
        rows.Add(roomy
            ? _theme.Good("1 2") + _theme.Muted(" you   ") + push + _theme.Muted($" {lap}   ") + slow +
                _theme.Muted(" out or in lap   ") + _theme.Good(_theme.Ascii ? "|" : "▮") + _theme.Muted(" line   GARAGE ") +
                $"{garage} car{(garage == 1 ? string.Empty : "s")}"
            : _theme.Good("1 2") + _theme.Muted(" you ") + push + _theme.Muted(" lap ") + slow +
                _theme.Muted(" out/in  GARAGE ") + garage);
        return rows;
    }

    /// <summary>
    /// The cars on track. A timed lap runs a third of the circuit per sector;
    /// an out lap comes in over the last third and an in lap leaves over the
    /// first, so every car moves at the same pace. Cars in the garage are not drawn.
    /// </summary>
    public static IReadOnlyList<MapMarker> MapMarkers(TrackSessionSnapshot snapshot, double sectorFraction, bool ascii = false)
    {
        double moving = snapshot.Finished ? 0 : Math.Clamp(sectorFraction, 0, 1);
        return snapshot.Cars
            .Where(IsOut)
            .Select(car =>
            {
                bool timed = car.State == SessionCarState.Flying;
                return new MapMarker(
                    (SectorOf(car) + moving) / RaceSimulation.SectorsPerLap,
                    car.CarNumber?.ToString(CultureInfo.InvariantCulture) ??
                        (ascii ? timed ? "o" : "c" : timed ? "●" : "○"),
                    car.CarNumber is null ? MapMarkerStyle.Field : MapMarkerStyle.Player);
            })
            .ToArray();
    }

    /// <summary>The sector a car on track is driving.</summary>
    private static int SectorOf(SessionCarSnapshot car) => car.State switch
    {
        SessionCarState.OutLap => RaceSimulation.SectorsPerLap - 1,
        SessionCarState.InLap => 0,
        _ => car.Sector
    };

    // ---- Timing --------------------------------------------------------------

    private abstract record Row;

    private sealed record CarRow(SessionCarSnapshot Car) : Row;

    private sealed record DropRow(int From, int To) : Row;

    private sealed record OutRow(SessionPart Part) : Row;

    private sealed record GapRow : Row;

    /// <summary>The timing on top and the session's own panel below it, sharing the column.</summary>
    private IReadOnlyList<string> SideRows(TrackSessionSnapshot snapshot, SessionScreenState state, int width, int height)
    {
        IReadOnlyList<Row> all = AllRows(snapshot);
        // The timing keeps your cars and the drop zone; the rest is shared
        // about 3 to 2 until both fit whole.
        bool practice = snapshot.Kind == SessionKind.Practice;
        // Above a tutorial card practice gives up one more car, so the feedback keeps its heading.
        int least = Math.Min(all.Count + 1, !practice ? 8 : height < 10 ? 5 : 6);
        int info = Math.Max(0, Math.Min(height - least, Math.Max(practice ? 6 : 5, height * 2 / 5)));
        info = Math.Max(info, height - all.Count - 1);
        int timing = height - info;
        var rows = new List<string> { TimingHeading(snapshot, width) };
        rows.AddRange(Window(all, timing - 1).Select(row => row switch
        {
            CarRow car => TimingLine(snapshot, car.Car, width),
            DropRow drop => _theme.Bad(Rule($"DROP ZONE · P{drop.From}-P{drop.To} OUT", width)),
            OutRow part => _theme.Muted(Rule($"OUT IN {part.Part}", width)),
            _ => _theme.Muted(new string(' ', width / 2 - 1) + "···")
        }));
        while (rows.Count < timing)
        {
            rows.Add(string.Empty);
        }

        rows.AddRange(InfoRows(snapshot, state, width, info));
        return rows;
    }

    private static IReadOnlyList<Row> AllRows(TrackSessionSnapshot snapshot)
    {
        var all = new List<Row>();
        int running = snapshot.Cars.Count(car => car.State != SessionCarState.KnockedOut);
        SessionPart? outIn = null;
        foreach (SessionCarSnapshot car in snapshot.Cars)
        {
            if (car.State == SessionCarState.KnockedOut && car.KnockedOutIn != outIn)
            {
                outIn = car.KnockedOutIn;
                all.Add(new OutRow(car.KnockedOutIn));
            }

            all.Add(new CarRow(car));
            if (snapshot.Cut > 0 && car.Position == snapshot.Cut && car.State != SessionCarState.KnockedOut && running > snapshot.Cut)
            {
                all.Add(new DropRow(snapshot.Cut + 1, running));
            }
        }

        return all;
    }

    /// <summary>
    /// The rows that fit: always your cars and the drop zone, with a car
    /// either side of it if there is room, then as many from the top as fit.
    /// "···" marks a gap, unless those rows are needed for cars: in a short
    /// table the position numbers show the gaps well enough.
    /// </summary>
    private static IReadOnlyList<Row> Window(IReadOnlyList<Row> all, int capacity)
    {
        if (all.Count <= capacity)
        {
            return all;
        }

        foreach ((bool neighbours, bool gaps) in new[] { (true, true), (true, false), (false, false) }.Skip(capacity < 8 ? 1 : 0))
        {
            var must = new HashSet<int>();
            for (int index = 0; index < all.Count; index++)
            {
                if (all[index] is CarRow { Car.CarNumber: not null } or DropRow)
                {
                    must.Add(index);
                }

                if (neighbours && all[index] is DropRow)
                {
                    must.Add(index - 1);
                    must.Add(index + 1);
                }
            }

            for (int top = capacity; top >= 0; top--)
            {
                var shown = new SortedSet<int>(must);
                shown.UnionWith(Enumerable.Range(0, Math.Min(top, all.Count)));
                var rows = new List<Row>();
                int previous = -1;
                foreach (int index in shown)
                {
                    if (gaps && index != previous + 1)
                    {
                        rows.Add(new GapRow());
                    }

                    rows.Add(all[index]);
                    previous = index;
                }

                if (gaps && previous != all.Count - 1)
                {
                    rows.Add(new GapRow());
                }

                if (rows.Count <= capacity)
                {
                    return rows;
                }
            }
        }

        return all.Take(capacity).ToArray();
    }

    /// <summary>The driver column takes what the fixed columns leave; sector marks need a wide panel.</summary>
    private static (int Name, bool Sectors) TimingColumns(TrackSessionSnapshot snapshot, int width)
    {
        bool sectors = snapshot.Kind == SessionKind.Qualifying && width >= 40;
        int others = snapshot.Kind == SessionKind.Practice ? 25 : sectors ? 28 : 24;
        return (Math.Clamp(width - others, 11, 18), sectors);
    }

    private string TimingHeading(TrackSessionSnapshot snapshot, int width)
    {
        (int name, bool sectors) = TimingColumns(snapshot, width);
        string head = $"  P {"DRIVER".PadRight(name)} {"BEST",8} {"GAP",6} ";
        return _theme.Muted(head + (snapshot.Kind == SessionKind.Practice ? " L T" : sectors ? "SEC STA" : "STA"));
    }

    /// <summary>The position, or a dash before the car has a lap: until then the order means nothing.</summary>
    private static string Place(SessionCarSnapshot car) => car.BestLap is null && car.State != SessionCarState.KnockedOut
        ? "-"
        : car.Position.ToString(CultureInfo.InvariantCulture);

    private string TimingLine(TrackSessionSnapshot snapshot, SessionCarSnapshot car, int width)
    {
        (int nameWidth, bool sectors) = TimingColumns(snapshot, width);
        bool practice = snapshot.Kind == SessionKind.Practice;
        bool own = car.CarNumber is not null;
        string position = $"{(own ? _theme.OwnCarMarker : " ")}{Place(car),2} ";
        string name = TextBlocks.Pad(car.DriverName.Length <= nameWidth ? car.DriverName : ShortName(car.DriverName), nameWidth);
        string best = $" {LapTime(car.BestLap),8}";
        if (car.State == SessionCarState.KnockedOut)
        {
            string line = position + name + best;
            return own ? _theme.Header(line) : _theme.Muted(line);
        }

        string gap = car.Gap is not double behind
            ? "NO LAP"
            : car.Position == 1 ? practice ? "BEST" : "POLE" : "+" + Seconds(behind, behind < 10 ? 3 : 2);
        bool dropping = snapshot.Cut > 0 && car.Position > snapshot.Cut;
        string driver = own ? _theme.Header(position + name) : dropping ? _theme.Bad(position + name) : Markup.Escape(position + name);
        string text = driver + Markup.Escape($"{best} {gap,6} ");
        if (practice)
        {
            return text + $"{car.Laps,2} " + (car.BestTyre is null ? _theme.Muted("-") : _theme.Tyre(car.BestTyre));
        }

        string status = car.State switch
        {
            SessionCarState.OutLap => _theme.Lit("OUT"),
            SessionCarState.Flying => _theme.Good("PSH"),
            SessionCarState.InLap => _theme.Muted("IN "),
            _ => _theme.Muted("GAR")
        };
        return text + (sectors ? string.Concat(car.SectorMarks.Select(Mark)) + " " : string.Empty) + status;
    }

    /// <summary>A sector's colour: purple best of all, green own best, yellow slower. Letters without colour.</summary>
    private string Mark(SectorMark mark)
    {
        if (_theme.NoColor)
        {
            return mark switch
            {
                SectorMark.SessionBest => "B",
                SectorMark.PersonalBest => "+",
                SectorMark.Slower => "-",
                _ => "."
            };
        }

        string glyph = _theme.Ascii ? "#" : "▮";
        return mark switch
        {
            SectorMark.SessionBest => $"[purple]{glyph}[/]",
            SectorMark.PersonalBest => _theme.Good(glyph),
            SectorMark.Slower => _theme.Warning(glyph),
            _ => _theme.Muted(glyph)
        };
    }

    // ---- Messages and formatting ---------------------------------------------

    /// <summary>A radio line for the player, or null for events they do not need to see.</summary>
    public static string? Describe(SessionEvent sessionEvent, string playerTeam) => sessionEvent switch
    {
        SessionPartStartedEvent started when started.Part != SessionPart.Practice =>
            $"{started.Part} is green.",
        SessionLapEvent lap when lap.TeamName == playerTeam =>
            $"{ShortName(lap.DriverName)} {LapTime(lap.LapTime)}{(lap.SessionBest ? " FASTEST" : lap.PersonalBest ? " PB" : string.Empty)}",
        SessionLapEvent lap when lap.SessionBest =>
            $"{ShortName(lap.DriverName)} fastest: {LapTime(lap.LapTime)}",
        SessionKnockedOutEvent knocked when knocked.TeamName == playerTeam =>
            $"{ShortName(knocked.DriverName)} is out in {knocked.Part}: P{knocked.Position}.",
        SessionMessageEvent message when message.TeamName is null || message.TeamName == playerTeam =>
            message.DriverName is null ? message.Text : $"{ShortName(message.DriverName)}: {message.Text}",
        _ => null
    };

    public static string LapTime(double? seconds)
    {
        if (seconds is not double value)
        {
            return "-:--.---";
        }

        int minutes = (int)(value / 60);
        return minutes.ToString(CultureInfo.InvariantCulture) + ":" +
            (value - minutes * 60).ToString("00.000", CultureInfo.InvariantCulture);
    }

    public static string ShortName(string name)
    {
        string[] parts = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length < 2 || name.Length <= 11 ? name : $"{parts[0][0]}. {parts[^1]}";
    }

    private static string Clock(int seconds) => $"{seconds / 60}:{seconds % 60:00}";

    private static string Signed(double value, int decimals = 3) =>
        (value <= 0 ? "-" : "+") + Seconds(Math.Abs(value), decimals);

    private static string Seconds(double value, int decimals) =>
        value.ToString("0." + new string('0', decimals), CultureInfo.InvariantCulture);

    // ---- Frames --------------------------------------------------------------

    private string Rule(string text, int width)
    {
        char dash = _theme.Ascii ? '-' : '─';
        return $"{new string(dash, 2)} {text} ".PadRight(width, dash);
    }

    /// <summary>A rounded panel like the pit wall's: exactly <paramref name="height"/> lines.</summary>
    /// <param name="banner">Markup two cells narrower than the panel, shown in its top edge instead of a title.</param>
    private IReadOnlyList<string> Box(string? title, IReadOnlyList<string> body, int width, int height, string? banner = null)
    {
        (char h, string v, string tl, string tr, string bl, string br) = _theme.Ascii
            ? ('-', "|", "+", "+", "+", "+")
            : ('─', "│", "╭", "╮", "╰", "╯");
        string Edge(string text) => _theme.NoColor
            ? Markup.Escape(text)
            : $"[#{RetroPalette.AmberDim.ToHex()}]{Markup.Escape(text)}[/]";
        string heading = title is null ? string.Empty : TextBlocks.Fit(_theme, title, width - 4);
        var lines = new List<string>
        {
            banner is not null ? Edge(tl) + banner + Edge(tr) : Edge($"{tl}{h}") + _theme.Section(heading) + Edge(new string(h, width - 3 - heading.Length) + tr)
        };
        for (int row = 0; row < height - 2; row++)
        {
            string text = row < body.Count ? body[row] : string.Empty;
            lines.Add(Edge(v) + " " + TextBlocks.PadMarkup(text, width - Chrome) + " " + Edge(v));
        }

        lines.Add(Edge(bl + new string(h, width - 2) + br));
        return lines;
    }

    private static string Ascii(string line) => line
        .Replace("···", "...")
        .Replace('·', '-')
        .Replace('→', '>')
        .Replace('°', ' ');
}
