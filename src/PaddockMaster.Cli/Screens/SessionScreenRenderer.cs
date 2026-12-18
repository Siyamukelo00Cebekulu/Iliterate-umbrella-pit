using System.Globalization;
using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Core;
using Spectre.Console;

namespace PaddockMaster.Cli.Screens;

/// <summary>What the host adds to a session snapshot: input line, selection, messages.</summary>
public sealed record SessionScreenState(
    string CircuitName,
    int SelectedCar = 1,
    string Input = "",
    string? Feedback = null,
    bool Paused = false,
    int Speed = 1,
    IReadOnlyList<string>? Messages = null);

/// <summary>
/// The practice and qualifying timing screen, 80x24 and up: a status line,
/// the timing table (with the drop zone in qualifying), your two cars, the
/// session conditions and radio, and the command line. Built from lines of
/// markup so every line is exactly the screen width.
/// </summary>
public sealed class SessionScreenRenderer
{
    public const int TimingWidth = 44;
    public const string Hints = "1/2 car · run [tyre] [laps] · abort · skip · ? help";
    private readonly Theme _theme;

    public SessionScreenRenderer(Theme theme)
    {
        _theme = theme;
    }

    public IReadOnlyList<string> Lines(TrackSessionSnapshot snapshot, SessionScreenState state, int width = 80, int height = 24)
    {
        width = Math.Max(80, width);
        // 18 rows fill an 80x24 screen; under a tutorial card the body shrinks
        // to 13 and the timing list keeps your cars and the drop zone in view.
        int bodyHeight = Math.Max(height < 24 ? 13 : 18, height - 6);
        int sideWidth = width - TimingWidth - 2;
        var lines = new List<string> { StatusLine(snapshot, state, width) };

        IReadOnlyList<string> timing = TextBlocks.Box(_theme, _theme.Header("TIMING"), TimingRows(snapshot, bodyHeight - 2), TimingWidth);
        int carsHeight = 2 + 3 * Math.Max(1, snapshot.PlayerCars.Count);
        IReadOnlyList<string> cars = TextBlocks.Box(_theme, _theme.Header("YOUR CARS"), CarRows(snapshot, state, sideWidth - 4), sideWidth);
        IReadOnlyList<string> conditions = TextBlocks.Box(
            _theme,
            _theme.Header("SESSION"),
            SessionRows(snapshot, state, sideWidth - 4, bodyHeight - carsHeight - 2),
            sideWidth);
        lines.AddRange(TextBlocks.Side(timing, cars.Concat(conditions).ToArray(), TimingWidth)
            .Select(line => TextBlocks.PadMarkup(line, width)));

        string input = Markup.Escape($"> {state.Input}") + (snapshot.Finished ? string.Empty : "_");
        lines.AddRange(TextBlocks.Box(
            _theme,
            _theme.Header($"CAR {state.SelectedCar}"),
            new[] { TextBlocks.Spread(input, _theme.Muted(Hints), width - 4) },
            width));
        string footer = state.Feedback ?? (snapshot.Finished
            ? "Session over. Press any key."
            : "1 / 2 select a car · Space pause · speed 1|2|4|8 · skip hands the cars to the team");
        string text = TextBlocks.Fit(_theme, " " + footer, width);
        lines.Add(TextBlocks.PadMarkup(state.Feedback is null ? _theme.Muted(text) : Markup.Escape(text), width));
        return lines;
    }

    public static string PartName(TrackSessionSnapshot snapshot) => snapshot.Kind == SessionKind.Practice
        ? "PRACTICE"
        : snapshot.Part == SessionPart.Finished ? "QUALIFYING" : $"QUALIFYING {snapshot.Part}";

    private string StatusLine(TrackSessionSnapshot snapshot, SessionScreenState state, int width)
    {
        string clock = snapshot.Finished
            ? "CHEQUERED FLAG"
            : $"{snapshot.SecondsLeft / 60:00}:{snapshot.SecondsLeft % 60:00} LEFT";
        string left = _theme.Header($"{PartName(snapshot)} · {clock} · {state.CircuitName.ToUpperInvariant()}");
        string track = snapshot.Wetness >= 0.6 ? "WET" : snapshot.Wetness >= RaceWeather.DampThreshold ? "DAMP" : "DRY";
        string trackText = track == "DRY" ? _theme.Good($"TRACK {track}") : _theme.Warning($"TRACK {track}");
        string pause = state.Paused ? _theme.Warning("PAUSED") + "  " : string.Empty;
        string right = $"{trackText}  {pause}{Markup.Escape($"SPEED {state.Speed}x")}";
        return TextBlocks.PadMarkup(" " + TextBlocks.Spread(left, right, width - 2), width);
    }

    // ---- Timing --------------------------------------------------------------

    private abstract record Row;

    private sealed record CarRow(SessionCarSnapshot Car) : Row;

    private sealed record DropRow(int From, int To) : Row;

    private sealed record GapRow : Row;

    private IReadOnlyList<string> TimingRows(TrackSessionSnapshot snapshot, int capacity)
    {
        var rows = new List<string>
        {
            _theme.Muted($" P  {"DRIVER",-11} {"BEST",8} {"GAP",6} T STATUS")
        };
        foreach (Row row in Window(snapshot, capacity - 1))
        {
            rows.Add(row switch
            {
                CarRow car => TimingLine(car.Car),
                DropRow drop => _theme.Bad(Center($"─ DROP ZONE: P{drop.From}-P{drop.To} OUT ─", TimingWidth - 4)),
                _ => _theme.Muted(Center("···", TimingWidth - 4))
            });
        }

        return rows;
    }

    /// <summary>
    /// The rows that fit: always your cars and the drop zone with a car either
    /// side, then as many from the top as there is room for; "···" marks a gap.
    /// </summary>
    private static IReadOnlyList<Row> Window(TrackSessionSnapshot snapshot, int capacity)
    {
        var all = new List<Row>();
        int running = snapshot.Cars.Count(car => car.State != SessionCarState.KnockedOut);
        foreach (SessionCarSnapshot car in snapshot.Cars)
        {
            all.Add(new CarRow(car));
            if (snapshot.Cut > 0 && car.Position == snapshot.Cut && car.State != SessionCarState.KnockedOut && running > snapshot.Cut)
            {
                all.Add(new DropRow(snapshot.Cut + 1, running));
            }
        }

        if (all.Count <= capacity)
        {
            return all;
        }

        var must = new HashSet<int>();
        for (int index = 0; index < all.Count; index++)
        {
            if (all[index] is CarRow { Car.CarNumber: not null })
            {
                must.Add(index);
            }

            if (all[index] is DropRow)
            {
                must.Add(index - 1);
                must.Add(index);
                must.Add(index + 1);
            }
        }

        must.RemoveWhere(index => index < 0 || index >= all.Count);
        for (int top = capacity; top >= 0; top--)
        {
            var shown = new SortedSet<int>(must);
            for (int index = 0; index < top && index < all.Count; index++)
            {
                shown.Add(index);
            }

            var rows = new List<Row>();
            int previous = -1;
            foreach (int index in shown)
            {
                if (index != previous + 1)
                {
                    rows.Add(new GapRow());
                }

                rows.Add(all[index]);
                previous = index;
            }

            if (previous != all.Count - 1)
            {
                rows.Add(new GapRow());
            }

            if (rows.Count <= capacity)
            {
                return rows;
            }
        }

        return all.Take(capacity).ToArray();
    }

    private string TimingLine(SessionCarSnapshot car)
    {
        bool own = car.CarNumber is not null;
        string mark = own ? _theme.OwnCarMarker : " ";
        string status = car.State switch
        {
            SessionCarState.Garage => "pit",
            SessionCarState.OutLap => "out",
            SessionCarState.Flying => $"S{car.Sector + 1}",
            SessionCarState.InLap => "in",
            _ => "OUT"
        };
        string gap = car.Gap is null ? string.Empty : car.Gap == 0 ? "--" : "+" + Seconds(car.Gap.Value, car.Gap < 10 ? 3 : 2);
        string text = $"{car.Position,2} {mark}{TextBlocks.Pad(ShortName(car.DriverName), 11)} {LapTime(car.BestLap),8} {gap,6} ";
        string tyre = car.Tyre is null ? " " : _theme.Tyre(car.Tyre);
        string line = Markup.Escape(text) + tyre + " " + Markup.Escape(TextBlocks.Pad(status, 5));
        if (car.State == SessionCarState.KnockedOut)
        {
            return _theme.Muted(text + (car.Tyre is null ? " " : "-") + " " + TextBlocks.Pad(status, 5));
        }

        return own && !_theme.NoColor ? $"[bold]{line}[/]" : line;
    }

    // ---- Your cars -----------------------------------------------------------

    private IReadOnlyList<string> CarRows(TrackSessionSnapshot snapshot, SessionScreenState state, int width)
    {
        var rows = new List<string>();
        if (snapshot.PlayerCars.Count == 0)
        {
            rows.AddRange(new[] { "No cars entered.", string.Empty, string.Empty });
            return rows;
        }

        foreach (PlayerSessionCarSnapshot own in snapshot.PlayerCars)
        {
            SessionCarSnapshot? car = snapshot.Cars.FirstOrDefault(item => item.CarNumber == own.CarNumber);
            bool selected = own.CarNumber == state.SelectedCar;
            string head = $"{own.CarNumber} {TextBlocks.Pad(ShortName(own.DriverName), 13)} P{car?.Position,-2} {LapTime(car?.BestLap),8}";
            head = TextBlocks.Fit(_theme, head, width - 2);
            rows.Add((selected ? _theme.OwnCarMarker + " " : "  ") + (selected ? _theme.Header(head) : Markup.Escape(head)));
            rows.Add("  " + StateText(car, own, width - 2));
            rows.Add("  " + HintText(snapshot, car, own, width - 2));
        }

        return rows;
    }

    private string StateText(SessionCarSnapshot? car, PlayerSessionCarSnapshot own, int width)
    {
        string team = own.Auto ? " · TEAM PLAN" : string.Empty;
        if (car is null)
        {
            return string.Empty;
        }

        string block = _theme.Ascii ? "#" : "■";
        string tyre = car.Tyre is null ? string.Empty : " on " + _theme.Tyre(car.Tyre) + (car.FreshTyre ? " new" : " used");
        string text = car.State switch
        {
            SessionCarState.Garage => Markup.Escape(TextBlocks.Fit(_theme, "in the garage" + team, width)),
            SessionCarState.OutLap => _theme.Warning($"{block} OUT LAP") + tyre,
            SessionCarState.InLap => Markup.Escape($"{block} IN LAP") + tyre,
            SessionCarState.KnockedOut => _theme.Muted($"out in {car.KnockedOutIn}"),
            _ => _theme.Good($"{block} PUSH LAP S{car.Sector + 1}") + Delta(car.SectorDelta)
        };
        return text;
    }

    private string Delta(double? delta)
    {
        if (delta is null)
        {
            return string.Empty;
        }

        string text = " " + (delta <= 0 ? "-" : "+") + Seconds(Math.Abs(delta.Value), 2);
        return delta <= 0 ? _theme.Good(text) : _theme.Warning(text);
    }

    private string HintText(TrackSessionSnapshot snapshot, SessionCarSnapshot? car, PlayerSessionCarSnapshot own, int width)
    {
        if (snapshot.Kind == SessionKind.Practice)
        {
            int bonus = WeekendRules.SetupBonus(own.Setup);
            return $"setup {own.Setup,3}% {_theme.PercentBar(own.Setup, 6)} " + _theme.Good($"+{bonus} pace");
        }

        if (car is null || car.State == SessionCarState.KnockedOut || snapshot.Finished)
        {
            return car is null ? string.Empty : _theme.Muted($"starts P{car.Position}");
        }

        if (car.State == SessionCarState.Garage && snapshot.TicksLeft is >= 2 and <= 5)
        {
            return _theme.Warning("time for one lap: go now");
        }

        if (car.State == SessionCarState.Garage && snapshot.TicksLeft < 2)
        {
            return _theme.Muted("too late for another lap");
        }

        if (own.TargetToProgress is double target)
        {
            string next = snapshot.Part == SessionPart.Q1 ? "Q2" : "Q3";
            return _theme.Warning(TextBlocks.Fit(_theme, $"needs {LapTime(target)} for {next}", width));
        }

        if (car.BestLap is null)
        {
            return _theme.Muted("no time yet");
        }

        return snapshot.Part == SessionPart.Q3
            ? _theme.Good(car.Position == 1 ? "on pole" : $"on target for P{car.Position}")
            : _theme.Good($"safe for now: P{car.Position}");
    }

    // ---- Session -------------------------------------------------------------

    private IReadOnlyList<string> SessionRows(TrackSessionSnapshot snapshot, SessionScreenState state, int width, int capacity)
    {
        var rows = new List<string>();
        string rain = snapshot.Rain <= 0.05 ? "none" : snapshot.Rain < 0.4 ? "light" : "heavy";
        rows.Add(Markup.Escape(TextBlocks.Fit(_theme,
            $"Track {(int)Math.Round(snapshot.Wetness * 100),3}% wet · rain {rain}", width)));
        rows.Add(Markup.Escape($"Rubber {Seconds(snapshot.Evolution, 1)}s a lap"));
        PlayerSessionCarSnapshot? own = snapshot.PlayerCars.FirstOrDefault(car => car.CarNumber == state.SelectedCar) ??
            snapshot.PlayerCars.FirstOrDefault();
        if (own is not null)
        {
            string sets = string.Join(" ", own.Tyres.Select(item => _theme.Tyre(item.Compound) + Markup.Escape($"{item.Fresh}")));
            int used = own.Tyres.Sum(item => item.Used);
            rows.Add($"New {sets}" + Markup.Escape(used > 0 ? $" +{used} used" : string.Empty));
        }

        if (snapshot.Kind == SessionKind.Qualifying)
        {
            rows.Add(snapshot.Cut > 0
                ? Markup.Escape($"Cut P{snapshot.Cut} {(snapshot.CutTime is double cut ? LapTime(cut) : "no time")}")
                : Markup.Escape(snapshot.Finished ? "Grid set" : "Top ten: for pole"));
        }
        else
        {
            rows.Add(Readings(snapshot.Readings, width));
        }

        // Short of room (under a tutorial card) the rubber line gives way first.
        if (rows.Count > capacity)
        {
            rows.RemoveAt(1);
        }

        IReadOnlyList<string> messages = state.Messages ?? Array.Empty<string>();
        int room = Math.Max(0, capacity - rows.Count);
        rows.AddRange(messages.TakeLast(room).Select(message => Markup.Escape(TextBlocks.Fit(_theme, message, width))));
        while (rows.Count < capacity)
        {
            rows.Add(string.Empty);
        }

        return rows.Take(Math.Max(capacity, 0)).ToList();
    }

    private string Readings(IReadOnlyList<TyreReading> readings, int width)
    {
        if (readings.Count == 0)
        {
            return _theme.Muted("Run laps to learn the tyres");
        }

        IEnumerable<string> parts = readings
            .Where(reading => reading.Compound is TyreCompound.Soft or TyreCompound.Medium or TyreCompound.Hard)
            .Select(reading => _theme.Tyre(reading.Compound) + Markup.Escape(reading.LapsOfLife is int life ? $" {life}L" : " ?L"));
        string line = "Life " + string.Join(" ", parts);
        return TextBlocks.Visible(line) <= width ? line : _theme.Muted("Tyre life logged");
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

    private static string Seconds(double value, int decimals) =>
        value.ToString("0." + new string('0', decimals), CultureInfo.InvariantCulture);

    private static string Center(string text, int width)
    {
        int left = Math.Max(0, (width - text.Length) / 2);
        return new string(' ', left) + text;
    }
}
