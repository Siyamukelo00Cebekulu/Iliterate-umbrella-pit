using System.Globalization;
using PaddockMaster.Core;
using Spectre.Console;

namespace PaddockMaster.Cli.Screens;

/// <summary>What sits under the timing (setup, feedback, the live lap, the cut) and the two-line YOUR CARS panel.</summary>
public sealed partial class SessionScreenRenderer
{
    /// <summary>
    /// A block under the timing. Lower priorities are shown first when rows are
    /// short; headings go last, except where the rows mean nothing without one
    /// (<paramref name="Labelled"/>): that heading stays or the whole block goes.
    /// </summary>
    private sealed record Block(int Priority, string? Heading, IReadOnlyList<string> Rows, bool Labelled = false)
    {
        public int Height => Rows.Count + (Labelled ? 1 : 0);
    }

    private IReadOnlyList<string> InfoRows(TrackSessionSnapshot snapshot, SessionScreenState state, int width, int height)
    {
        PlayerSessionCarSnapshot? own = snapshot.PlayerCars.FirstOrDefault(car => car.CarNumber == state.SelectedCar) ??
            snapshot.PlayerCars.FirstOrDefault();
        if (own is null || height <= 0)
        {
            return Array.Empty<string>();
        }

        // In the order they are drawn.
        var blocks = snapshot.Kind == SessionKind.Practice
            ? PracticeBlocks(snapshot, state, own, width, height)
            : QualifyingBlocks(snapshot, own, width);
        string[] radio = (state.Messages ?? Array.Empty<string>())
            .Select(message => Markup.Escape(TextBlocks.Fit(_theme, message, width)))
            .ToArray();
        blocks.Add(new Block(5, "RADIO", radio.TakeLast(1).ToArray()));

        var shown = new HashSet<Block>();
        int used = 0;
        foreach (Block block in blocks.Where(block => block.Rows.Count > 0).OrderBy(block => block.Priority))
        {
            if (used + block.Height <= height)
            {
                shown.Add(block);
                used += block.Height;
            }
        }

        var headed = new HashSet<Block>();
        foreach (Block block in shown.Where(block => block.Heading is not null).OrderBy(block => block.Priority).ToArray())
        {
            // A heading and the blank line above it.
            int more = block.Labelled ? 1 : 2;
            if (used + more <= height)
            {
                headed.Add(block);
                used += more;
            }
        }

        var rows = new List<string>();
        if (used < height && blocks.First(shown.Contains) is Block first && !headed.Contains(first))
        {
            // Sets the panel apart from the timing above it.
            rows.Add(string.Empty);
            used++;
        }

        foreach (Block block in blocks.Where(shown.Contains))
        {
            if (headed.Contains(block))
            {
                rows.Add(string.Empty);
            }

            if (headed.Contains(block) || block.Labelled)
            {
                rows.Add(_theme.Header(block.Heading!));
            }

            rows.AddRange(block.Heading == "RADIO"
                ? radio.TakeLast(Math.Max(1, 1 + height - used))
                : block.Rows);
        }

        return rows;
    }

    // ---- Practice --------------------------------------------------------------

    private List<Block> PracticeBlocks(TrackSessionSnapshot snapshot, SessionScreenState state, PlayerSessionCarSnapshot own, int width, int height)
    {
        string setup = _theme.Header("SETUP") + $" car {own.CarNumber}: found " + _theme.Header($"{own.Setup}%") +
            _theme.Good($"  +{WeekendRules.SetupBonus(own.Setup)} pace");
        var areas = new List<string> { Bar(own.Setup, Math.Min(20, width), own.Setup >= SetupRules.KnownPercent) };
        areas.AddRange(own.SetupAreas.Select(area =>
        {
            string knowledge = area.Knowledge.ToString().ToLowerInvariant();
            string row = Markup.Escape(TextBlocks.Pad(AreaName(area.Area), 12));
            return area.Knowledge switch
            {
                SetupKnowledge.Known => row + _theme.Good($"{_theme.PercentBar(area.Percent, 10)}  {knowledge}"),
                SetupKnowledge.Close => row + $"{_theme.PercentBar(area.Percent, 10)}  {knowledge}",
                _ => row + _theme.Bad($"{_theme.PercentBar(area.Percent, 10)}  {knowledge}")
            };
        }));

        // Under a tutorial card there is only room for the car you picked.
        string[] feedback = snapshot.PlayerCars
            .Where(car => height >= 4 || car.CarNumber == own.CarNumber)
            .Select(car => _theme.Good($"{car.CarNumber} ") + Markup.Escape(TextBlocks.Fit(
                _theme,
                FeedbackText(snapshot, car, state.CircuitName, width - 2),
                width - 2)))
            .ToArray();

        string Cells(Func<PracticeProgramme, string> cell) => string.Concat(snapshot.PlayerCars.Select(car =>
        {
            string text = cell(car.Programme);
            return " " + new string(' ', Math.Max(0, 5 - text.Length)) + (text is "ok" or "✓" ? _theme.Good(text) : Markup.Escape(text));
        }));
        string done = _theme.Ascii ? "ok" : "✓";
        string Ticked(bool value) => value ? done : "·";
        string Count(int laps, int target) => laps >= target ? done : laps == 0 ? "·" : $"{laps}/{target}";
        string[] programme =
        {
            TextBlocks.Pad("Install lap", 18) + Cells(plan => Ticked(plan.InstallLap)),
            TextBlocks.Pad("Quali sim, softs", 18) + Cells(plan => Ticked(plan.QualifyingSimulation)),
            TextBlocks.Pad("Long run, mediums", 18) + Cells(plan => Count(plan.LongRunLaps, SetupRules.LongRunLaps)),
            TextBlocks.Pad("Tyre life, hards", 18) + Cells(plan => Count(plan.HardRunLaps, SetupRules.HardRunLaps))
        };
        string cars = string.Concat(snapshot.PlayerCars.Select(car => $" {"car " + car.CarNumber,5}"));

        return new List<Block>
        {
            new(0, null, new[] { setup }),
            new(3, null, areas),
            new(1, "DRIVER FEEDBACK", feedback, Labelled: true),
            new(4, TextBlocks.Pad("PROGRAMME", 18) + cars, programme, Labelled: true),
            new(2, null, new[] { TyresRow(own) }),
            new(6, null, new[] { Readings(snapshot.Readings, width) })
        };
    }

    public static string AreaName(SetupArea area) => area switch
    {
        SetupArea.FrontWing => "Front wing",
        SetupArea.RearWing => "Rear wing",
        SetupArea.BrakeBias => "Brake bias",
        _ => area.ToString()
    };

    /// <summary>What the driver says about the car, naming a corner of this circuit when it fits.</summary>
    private static string FeedbackText(TrackSessionSnapshot snapshot, PlayerSessionCarSnapshot own, string circuit, int width)
    {
        if (own.SetupWork is SetupArea work)
        {
            return $"Changing {AreaName(work).ToLowerInvariant()}, {Clock(own.SetupSecondsLeft)} left.";
        }

        if (own.Feedback is not SetupArea area)
        {
            bool run = snapshot.Cars.Any(car => car.CarNumber == own.CarNumber && car.Laps > 0);
            return !run ? "No laps yet: nothing to report."
                : own.SetupAreas.All(item => item.Knowledge == SetupKnowledge.Known) ? "Happy with the car."
                : "Needs a lap on the new setup.";
        }

        (string complaint, string place) = area switch
        {
            SetupArea.FrontWing => ("Washes wide", "at"),
            SetupArea.RearWing => ("Rear steps out", "at"),
            SetupArea.Suspension => ("Kerbs upset it", "at"),
            SetupArea.Gearing => ("Wrong gear", "out of"),
            _ => ("Locks up", "into")
        };
        IReadOnlyList<TrackCorner> corners = TrackMaps.For(SeasonCalendar.Find(circuit).Code).Corners;
        string corner = corners.Count == 0
            ? string.Empty
            : $" {place} " + CultureInfo.InvariantCulture.TextInfo.ToTitleCase(
                corners[((int)area + own.CarNumber) % corners.Count].Name.ToLowerInvariant());
        string fix = $": {AreaName(area).ToLowerInvariant()}?";
        string full = complaint + corner + fix;
        return full.Length <= width ? full : complaint + fix;
    }

    private string Readings(IReadOnlyList<TyreReading> readings, int width)
    {
        string[] parts = readings
            .Where(reading => reading.LapsOfLife is not null)
            .Select(reading => _theme.Tyre(reading.Compound) + $" {reading.LapsOfLife}L")
            .ToArray();
        string line = _theme.Header(TextBlocks.Pad("TYRE LIFE", 12)) + string.Join("  ", parts);
        return parts.Length > 0 && TextBlocks.Visible(line) <= width
            ? line
            : _theme.Muted(TextBlocks.Fit(_theme, "3 laps on a tyre show its life", width));
    }

    // ---- Qualifying ------------------------------------------------------------

    private List<Block> QualifyingBlocks(TrackSessionSnapshot snapshot, PlayerSessionCarSnapshot own, int width)
    {
        SessionCarSnapshot car = snapshot.Cars.First(item => item.CarNumber == own.CarNumber);
        string arrow = "→";
        int label = width >= 40 ? 12 : 7;
        var live = new List<string>();
        if (car.State == SessionCarState.Flying && car.CurrentSectors.Count > 0)
        {
            live.Add(string.Join("  ", Enumerable.Range(0, car.SectorMarks.Count).Select(sector =>
                sector >= car.CurrentSectors.Count
                    ? _theme.Muted($"S{sector + 1} ...")
                    : $"S{sector + 1} " + Marked(car.SectorMarks[sector], SectorText(car, own, sector)))));
            live.Add($"PREDICTED {_theme.Header(LapTime(own.PredictedLap))} {arrow} " + _theme.Good($"P{own.PredictedPosition}"));
        }
        else
        {
            string status = car.State switch
            {
                SessionCarState.OutLap => "Out lap: the timed lap starts next.",
                SessionCarState.Flying => "On a timed lap.",
                SessionCarState.InLap => "On the way in.",
                SessionCarState.KnockedOut => $"Out in {car.KnockedOutIn}: starts P{car.Position}.",
                _ => snapshot.Finished ? $"Starts P{car.Position}." : "In the garage."
            };
            live.Add(Markup.Escape(TextBlocks.Fit(_theme, status, width)));
            live.Add(car.LastLap is double last ? $"LAST LAP  {LapTime(last)}" : _theme.Muted("No lap yet this round"));
        }

        string cut = snapshot.Cut > 0
            ? $"CUT FOR {(snapshot.Part == SessionPart.Q1 ? "Q2" : "Q3")}  " + _theme.Bad($"P{snapshot.Cut} {LapTime(snapshot.CutTime)}")
            : $"POLE  {_theme.Header(LapTime(snapshot.Cars[0].BestLap))}";
        string[] chances = snapshot.PlayerCars.Select(item =>
        {
            SessionCarSnapshot place = snapshot.Cars.First(entry => entry.CarNumber == item.CarNumber);
            return _theme.Good($"{item.CarNumber} ") + ChanceText(snapshot, place, item, width - 2);
        }).ToArray();
        string track = snapshot.Wetness >= RaceWeather.DampThreshold
            ? $"{(int)Math.Round(snapshot.Wetness * 100)}% wet"
            : $"rubbering in, {Signed(snapshot.Evolution, 1)}s a lap";

        return new List<Block>
        {
            new(0, $"LIVE · CAR {own.CarNumber} · {ShortName(own.DriverName).ToUpperInvariant()}", live),
            new(1, null, new[] { cut }),
            new(4, null, chances),
            new(2, null, new[] { TyresRow(own) }),
            new(6, null, new[] { _theme.Header(TextBlocks.Pad("TRACK", label)) + Markup.Escape(track) }),
            new(7, null, new[]
            {
                _theme.Header(TextBlocks.Pad("KEY", label)) + Mark(SectorMark.SessionBest) + " best of all  " + Mark(SectorMark.PersonalBest) + " own best",
                new string(' ', label) + Mark(SectorMark.Slower) + " slower"
            })
        };
    }

    /// <summary>The sector against the car's best lap of the round, or its time on the first lap.</summary>
    private static string SectorText(SessionCarSnapshot car, PlayerSessionCarSnapshot own, int sector) =>
        sector < own.SectorDeltas.Count ? Signed(own.SectorDeltas[sector]) : Seconds(car.CurrentSectors[sector], 2);

    private string Marked(SectorMark mark, string text) => mark switch
    {
        _ when _theme.NoColor => text + Mark(mark),
        SectorMark.SessionBest => $"[purple]{Markup.Escape(text)}[/]",
        SectorMark.PersonalBest => _theme.Good(text),
        _ => _theme.Warning(text)
    };

    private string ChanceText(TrackSessionSnapshot snapshot, SessionCarSnapshot car, PlayerSessionCarSnapshot own, int width)
    {
        string name = ShortName(own.DriverName);
        if (car.State == SessionCarState.KnockedOut || snapshot.Finished)
        {
            return _theme.Muted(TextBlocks.Fit(_theme, $"{name} starts P{car.Position}.", width));
        }

        if (car.BestLap is null)
        {
            return _theme.Warning(TextBlocks.Fit(_theme, $"{name} has no lap yet.", width));
        }

        if (own.TargetToProgress is not null && snapshot.CutTime is double cut)
        {
            return _theme.Bad(TextBlocks.Fit(_theme, $"{name} is P{car.Position}, {Seconds(car.BestLap.Value - cut, 3)} short.", width));
        }

        return Markup.Escape(TextBlocks.Fit(_theme, $"{name} is P{car.Position}{(snapshot.Cut > 0 ? ", inside the cut" : string.Empty)}.", width));
    }

    // ---- Shared ----------------------------------------------------------------

    private string TyresRow(PlayerSessionCarSnapshot own)
    {
        string sets = string.Join(" ", own.Tyres.Select(item => _theme.Tyre(item.Compound) + item.Fresh));
        int used = own.Tyres.Sum(item => item.Used);
        return _theme.Header("NEW TYRES") + " " + sets + (used > 0 ? _theme.Muted($" +{used} used") : string.Empty);
    }

    private string Bar(int percent, int width, bool good)
    {
        string bar = _theme.PercentBar(percent, width);
        return good ? _theme.Good(bar) : bar;
    }

    // ---- Your cars ---------------------------------------------------------------

    private IReadOnlyList<string> CarRows(TrackSessionSnapshot snapshot, SessionScreenState state, int width)
    {
        if (snapshot.PlayerCars.Count == 0)
        {
            return new[] { _theme.Muted("No cars of yours in this session.") };
        }

        bool roomy = width >= 100;
        return snapshot.PlayerCars.Take(2).Select(own =>
        {
            SessionCarSnapshot car = snapshot.Cars.First(item => item.CarNumber == own.CarNumber);
            string name = TextBlocks.Pad(ShortName(own.DriverName).ToUpperInvariant(), 12);
            string head = $"{own.CarNumber} {name} {"P" + Place(car),-3}";
            string gap = roomy ? "  " : " ";
            string pace = own.Pace switch
            {
                PaceMode.Push => "PUSH",
                PaceMode.Conserve => "SAVE",
                _ => "STD "
            };
            string tyre = car.Tyre is null
                ? "-    "
                : _theme.Tyre(car.Tyre) + $" {(int)Math.Round(own.TyreLaps ?? 0),2}L";
            string fuel = own.FuelKg is not double kg
                ? "--"
                : kg.ToString(roomy ? "0.0" : "0", CultureInfo.InvariantCulture) + "kg";
            int barWidth = roomy ? 10 : 5;
            string bar = own.TyreLeftPercent is int left ? _theme.PercentBar(left, barWidth) : new string(' ', barWidth);
            bool dropping = own.TargetToProgress is not null;
            string line = (own.CarNumber == state.SelectedCar ? _theme.Good(head) : dropping ? _theme.Bad(head) : Markup.Escape(head)) +
                Markup.Escape($" {LapTime(car.BestLap),8}{gap}") + tyre + " " + bar + gap +
                (roomy ? "FUEL " : string.Empty) + fuel.PadLeft(roomy ? 6 : 4) + gap + pace + gap;
            (string status, string detail) = Activity(snapshot, car, own, roomy);
            status = TextBlocks.Fit(_theme, status, width - TextBlocks.Visible(line));
            line += _theme.Header(status) + gap;
            detail = TextBlocks.Fit(_theme, detail, width - TextBlocks.Visible(line));
            return line + (car.State == SessionCarState.Garage && dropping ? _theme.Warning(detail) : _theme.Muted(detail));
        }).ToArray();
    }

    /// <summary>What the car is doing, and what matters about it now.</summary>
    private (string Status, string Detail) Activity(
        TrackSessionSnapshot snapshot,
        SessionCarSnapshot car,
        PlayerSessionCarSnapshot own,
        bool roomy)
    {
        string plan = own.Auto ? "team plan" : string.Empty;
        if (snapshot.Finished || car.State == SessionCarState.KnockedOut)
        {
            return snapshot.Kind == SessionKind.Practice
                ? ("DONE", $"setup {own.Setup}%")
                : (car.KnockedOutIn == SessionPart.Finished ? "DONE" : $"OUT IN {car.KnockedOutIn}", $"starts P{car.Position}");
        }

        if (own.SetupWork is SetupArea work)
        {
            return ("SETUP CHANGE", roomy
                ? $"{AreaName(work).ToLowerInvariant()} · {Clock(own.SetupSecondsLeft)} left"
                : $"{Clock(own.SetupSecondsLeft)} left");
        }

        switch (car.State)
        {
            case SessionCarState.OutLap:
                return ("OUT LAP", own.RunLaps == 1 ? "one timed lap" : $"{own.RunLaps} timed laps");
            case SessionCarState.InLap:
                return ("IN LAP", car.LastLap is double last ? $"last {LapTime(last)}" : plan);
            case SessionCarState.Flying when snapshot.Kind == SessionKind.Practice:
                string run = own.RunLaps >= SetupRules.LongRunLaps ? "LONG RUN" : "RUN";
                string lap = LapTime(own.ExpectedLap);
                return ($"{run} {own.RunLapsDone}/{own.RunLaps}", roomy ? $"next lap {lap[..^2]} target" : $"next {lap[..^2]}");
            case SessionCarState.Flying:
                string sectors = string.Join(roomy ? " · " : " ", car.CurrentSectors.Select((_, sector) =>
                    $"S{sector + 1} {SectorText(car, own, sector)}"));
                return ("PUSH LAP", sectors.Length == 0
                    ? "sector 1"
                    : roomy ? $"{sectors} · on for P{own.PredictedPosition}" : $"S{car.Sector} {SectorText(car, own, car.Sector - 1)} for P{own.PredictedPosition}");
        }

        if (snapshot.TicksLeft < 2)
        {
            return ("IN GARAGE", roomy ? "too late for another lap" : "no time left");
        }

        if (snapshot.Kind == SessionKind.Practice)
        {
            return ("IN GARAGE", plan.Length > 0 ? plan : own.Feedback is not null
                ? roomy ? $"setup {own.Setup}% · pick Setup to improve it" : $"setup {own.Setup}%"
                : $"setup {own.Setup}%");
        }

        if (snapshot.TicksLeft <= 5)
        {
            return ("IN GARAGE", roomy ? $"{Clock(snapshot.SecondsLeft)} left · time for one lap: go now" : "one lap: go now");
        }

        return ("IN GARAGE", own.TargetToProgress is double target
            ? $"needs {LapTime(target)}"
            : plan.Length > 0 ? plan : car.BestLap is null ? "no lap yet" : string.Empty);
    }
}
