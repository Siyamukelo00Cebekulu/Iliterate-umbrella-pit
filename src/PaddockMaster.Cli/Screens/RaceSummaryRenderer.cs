using System.Globalization;
using PaddockMaster.Cli.Help;
using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Cli.RaceDisplay.Session;
using PaddockMaster.Core;
using Spectre.Console;

namespace PaddockMaster.Cli.Screens;

public enum RaceSummaryPage
{
    Summary,
    Setups,
    Rivals,
    Orders
}

/// <summary>
/// The race summary (boards 30 to 32, plus the orders page): the result and
/// how it came about, the cars, the rivals' strategies, and lap by lap what
/// every car was told to do and the fuel it had. Pages are lines of markup.
/// From <see cref="WideWidth"/> columns the panels stand in two columns; below
/// that they stack, and the page scrolls when it is taller than the terminal.
/// </summary>
public sealed partial class RaceSummaryRenderer
{
    public const int WideWidth = 116;

    /// <summary>Rows around the scrolling page: the title line, and the key line in its box.</summary>
    public const int FixedRows = 4;

    private readonly Theme _theme;
    private readonly RaceDebrief _debrief;
    private readonly SetupDebrief? _setups;
    private readonly RaceReport _report;
    private readonly string _circuit;
    private readonly IReadOnlyDictionary<string, (string Code, int Colour)> _teams;

    public RaceSummaryRenderer(Theme theme, RaceReport report, string playerTeamName, string circuit)
    {
        _theme = theme;
        _report = report;
        _debrief = RaceDebrief.Build(report, playerTeamName);
        _setups = SetupDebrief.Build(_debrief);
        _circuit = circuit;
        _teams = RaceSimulationSession.TeamCodes(report.Cars.Select(car => car.TeamName), playerTeamName);
    }

    public int CarCount => _debrief.Cars.Count;

    /// <summary>The player's car whose setup is worth keeping; null for a race run before cars had setups.</summary>
    public DebriefCar? SetupToSave => _setups?.ToSave.Car;

    /// <summary>The car the orders page opens on: the player's best finisher.</summary>
    public int InitialCar => Math.Max(0, _debrief.Cars.ToList().FindIndex(car => car.Own));

    /// <summary>The whole screen, exactly <paramref name="height"/> lines.</summary>
    /// <param name="saveKey">What the setups page says about its S key; null when there is nothing to save.</param>
    public IReadOnlyList<string> Build(
        RaceSummaryPage page, int width, int height, int scroll = 0, int selectedCar = 0, string? saveKey = null)
    {
        IReadOnlyList<string> body = Page(page, width, height, selectedCar);
        int room = Math.Max(1, height - FixedRows);
        int first = Math.Clamp(scroll, 0, Math.Max(0, body.Count - room));
        var lines = new List<string> { TitleLine(page, width) };
        lines.AddRange(body.Skip(first).Take(room));
        while (lines.Count < room + 1)
        {
            lines.Add(string.Empty);
        }

        string keys = page == RaceSummaryPage.Orders
            ? $"{_theme.Header("UP/DOWN")} {_theme.Muted("car")}  "
            : page == RaceSummaryPage.Setups && saveKey is not null
                ? $"{_theme.Header("S")} {_theme.Muted(TextBlocks.Fit(_theme, saveKey, width - 58))}  "
                : string.Empty;
        string more = body.Count > room
            ? $"{_theme.Header(page == RaceSummaryPage.Orders ? "PGUP/PGDN" : "UP/DOWN")} {_theme.Muted($"scroll {first + 1}-{first + room}/{body.Count}")}  "
            : string.Empty;
        lines.AddRange(Panel(
            null,
            new[] { $"{_theme.Header("1-4")} {_theme.Muted("page")}  {keys}{more}{_theme.Good("ENTER back")}" },
            width));
        return lines;
    }

    /// <summary>How far the page can scroll at this size.</summary>
    public int MaximumScroll(RaceSummaryPage page, int width, int height, int selectedCar = 0) =>
        Math.Max(0, Page(page, width, height, selectedCar).Count - Math.Max(1, height - FixedRows));

    private IReadOnlyList<string> Page(RaceSummaryPage page, int width, int height, int selectedCar) => page switch
    {
        RaceSummaryPage.Summary => SummaryPage(width),
        RaceSummaryPage.Setups => SetupsPage(width),
        RaceSummaryPage.Rivals => RivalsPage(width),
        _ => OrdersPage(width, height, Math.Clamp(selectedCar, 0, CarCount - 1))
    };

    private string TitleLine(RaceSummaryPage page, int width)
    {
        string tabs = string.Join(' ', Enum.GetValues<RaceSummaryPage>().Select(item =>
        {
            string name = width >= 100 || item == page ? $" {(int)item + 1} {item.ToString().ToUpperInvariant()} " : $" {(int)item + 1} ";
            // Without colour the open page is bracketed instead of lit.
            return item == page
                ? _theme.NoColor ? Markup.Escape($"[{name.Trim()}]") : _theme.Selected(name)
                : _theme.Muted(name);
        }));
        int room = width - 2 - TextBlocks.Visible(tabs) - 1;
        string dot = _theme.Ascii ? "-" : "·";
        string start = $"RACE SUMMARY  {_circuit.ToUpperInvariant()} {dot} {_report.LapCount} LAPS";
        string shown = _theme.Header(TextBlocks.Fit(_theme, start, room));
        if (start.Length + 2 + _debrief.Weather.Length <= room)
        {
            shown += "  " + _theme.Muted(_debrief.Weather);
        }

        return " " + TextBlocks.Spread(shown, tabs, width - 2);
    }

    // ---- Page 1: summary -------------------------------------------------------

    private IReadOnlyList<string> SummaryPage(int width) => Columns(
        width,
        inner => new[] { ("RESULT", Result(inner)), ("THE RACE IN SHORT", InShort(inner)), ("YOUR CARS", YourCars(inner)) },
        inner => new[] { ("POSITIONS LAP BY LAP", PositionChart(inner)), ("KEY MOMENTS", MomentLines(_debrief.Moments, inner)), ("GO DEEPER", GoDeeper(inner)) });

    private IReadOnlyList<string> Result(int inner)
    {
        // Columns go in as they fit; the driver takes what is left.
        bool tyres = inner >= 48, best = inner >= 58, team = inner >= 66;
        int name = Math.Min(20, inner - (4 + 5 + 9 + 4) - (tyres ? 12 : 0) - (best ? 10 : 0) - (team ? 7 : 0));
        var lines = new List<string>
        {
            _theme.Muted("  P " + "DRIVER".PadRight(name) + "GRID " + "GAP".PadLeft(8) + " " +
                (tyres ? " " + "TYRES".PadRight(11) : string.Empty) + (best ? "BEST".PadLeft(9) + " " : string.Empty) +
                "PTS".PadLeft(4) + (team ? "  TEAM" : string.Empty))
        };
        double? fastest = _debrief.Cars.Min(car => car.BestLap);
        double winner = _report.Cars[0].TotalTime;
        foreach (DebriefCar car in _debrief.Cars)
        {
            string gap = car.Car.Retired ? "OUT" : car.Car.Position == 1 ? "WINNER" : Invariant($"+{car.Car.TotalTime - winner:0.0}");
            // The last sets fitted, if a wet race went through more than fit.
            string sets = string.Join(' ', car.Stints.TakeLast(5).Select(stint => _theme.Tyre(stint.Tyre)));
            string bestLap = car.BestLap is double lap ? LapClock(lap) : "--";
            string line = $"{Text(car, (car.Own ? _theme.OwnCarMarker : " ") + $"{car.Car.Position,2} ")}" +
                Text(car, TextBlocks.Pad(TextBlocks.Fit(_theme, car.Car.DriverName, name - 1), name)) +
                Places(car.PlacesGained, 5) +
                (car.Car.Retired ? _theme.Bad(gap.PadLeft(8)) : Text(car, gap.PadLeft(8))) + " " +
                (tyres ? " " + TextBlocks.PadMarkup(sets, 11) : string.Empty) +
                (best ? (car.BestLap == fastest ? _theme.Best(bestLap.PadLeft(9)) : _theme.Muted(bestLap.PadLeft(9))) + " " : string.Empty) +
                Text(car, $"{car.Points,4}") +
                (team ? "  " + Team(car.Car.TeamName) : string.Empty);
            lines.Add(OwnRow(car, line, inner));
        }

        return lines;
    }

    private IReadOnlyList<string> InShort(int inner)
    {
        var lines = HelpContent.Wrap(_debrief.Headline, inner).Select(_theme.Header).ToList();
        foreach (string paragraph in _debrief.Story)
        {
            lines.Add(string.Empty);
            lines.AddRange(HelpContent.Wrap(paragraph, inner).Select(Markup.Escape));
        }

        return lines;
    }

    private IReadOnlyList<string> YourCars(int inner)
    {
        var lines = new List<string>();
        foreach (OwnCarVerdict verdict in _debrief.OwnCars)
        {
            DebriefCar car = verdict.Car;
            string place = car.Car.Retired ? "OUT" : $"P{car.Car.Position}";
            string led = car.LapsLed > 0 ? $", led {Count(car.LapsLed, "lap")}" : string.Empty;
            lines.Add($"{_theme.Header(car.ShortName.ToUpperInvariant())}  " +
                Tone(car.Points > 0 ? DebriefTone.Good : car.PlacesGained < 0 ? DebriefTone.Bad : DebriefTone.Plain, $"{place}  {Count(car.Points, "point")}") +
                _theme.Muted($"  from P{car.Car.Grid}{led}"));
            string stints = string.Join(", ", car.Stints.Select(stint => $"{_theme.Tyre(stint.Tyre)} {Count(stint.Laps, "lap")}"));
            lines.AddRange(Flow($"{_theme.Muted($"  {Count(car.Stops, "stop")}: ")}{stints}", inner));
            lines.AddRange(HelpContent.Wrap(verdict.Text, inner - 2).Select(line => "  " + Tone(verdict.Tone, line)));
            lines.Add(string.Empty);
        }

        lines.AddRange(Labelled("NEXT RACE", _debrief.NextRace, inner, 11, Markup.Escape, _theme.Header));
        return lines;
    }

    private IReadOnlyList<string> GoDeeper(int inner)
    {
        DebriefCar fastest = _debrief.Cars.MaxBy(car => car.Car.TopSectorKph)!;
        DebriefCar pushed = _debrief.Cars.MaxBy(car => car.PushLaps)!;
        var lines = new List<string>();
        void Entry(string page, string text)
        {
            lines.Add(_theme.Header(page));
            lines.AddRange(HelpContent.Wrap(text, inner - 2).Select(line => "  " + Markup.Escape(line)));
        }

        Entry("2 SETUPS", Invariant($"{fastest.ShortName} was quickest through a sector, averaging {fastest.Car.TopSectorKph:0} km/h."));
        Entry("3 RIVALS", _debrief.Comparison.Lesson);
        Entry("4 ORDERS", pushed.PushLaps == 0
            ? "Pace, fuel and battery for every car. Nobody pushed."
            : $"Pace, fuel and battery for every car. {pushed.ShortName} pushed most: {Count(pushed.PushLaps, "lap")}.");
        return lines;
    }

    private IReadOnlyList<string> MomentLines(IReadOnlyList<DebriefMoment> moments, int inner) => moments
        .SelectMany(moment => Labelled($"L{moment.Lap}", moment.Text, inner, 5, line => Tone(moment.Tone, line), _theme.Header))
        .ToArray();

    // ---- Page 2: setups --------------------------------------------------------

    private IReadOnlyList<string> SetupsPage(int width) => _setups is not SetupDebrief setups ? EarlierSetupsPage(width) : Columns(
        width,
        inner => new[]
        {
            ("YOUR SETUPS", Dialled(setups, inner)),
            ("WHAT THEY DID ON TRACK", OnTrack(inner)),
            ("WHAT THE SETUPS DID", SetupFindings(setups, inner)),
            ($"NEXT TIME AT {_circuit.ToUpperInvariant()}", setups.NextTime.SelectMany(advice =>
                Labelled(_theme.Ascii ? ">" : "▶", advice, inner, 2, Markup.Escape, _theme.Good)).ToArray())
        },
        inner => new[]
        {
            ($"THE OTHER {setups.Rivals.Count} CARS · ESTIMATED", RivalSetups(setups, inner)),
            ("WHAT THE FIELD TELLS US", SetupNotes(setups, inner))
        });

    private IReadOnlyList<string> Dialled(SetupDebrief setups, int inner)
    {
        const int label = 14;
        int column = (inner - label) / setups.Own.Count;
        int slider = column >= 33 ? 19 : 10;
        string Row(string name, Func<OwnSetup, string> cell) =>
            name.PadRight(label) + string.Concat(setups.Own.Select(car => TextBlocks.PadMarkup(cell(car), column)));
        var lines = new List<string>
        {
            _theme.Muted("SETTING".PadRight(label)) + string.Concat(setups.Own.Select(car =>
                _theme.Header(TextBlocks.Pad(TextBlocks.Fit(_theme, car.Car.ShortName.ToUpperInvariant(), column - 1), column))))
        };
        lines.AddRange(CarSetup.Settings.Select(setting => Row(CarSetupRules.NameOf(setting), car =>
            SetupSliders.Slider(_theme, car.Range, setting, car.Setup[setting], slider) + "  " +
            SetupSliders.Value(_theme, car.Range, setting, car.Setup[setting]))));
        lines.Add(string.Empty);
        lines.Add(Row("In range", car => Tone(
            car.InRange == CarSetup.Settings.Count ? DebriefTone.Good : DebriefTone.Bad, $"{car.InRange}/{CarSetup.Settings.Count}")));
        lines.Add(Row("Practice", car =>
            Markup.Escape($"{car.Car.Car.Setup ?? 0}%, +{WeekendRules.SetupBonus(car.Car.Car.Setup ?? 0)} race pace")));
        lines.Add(Row("Start", car => $"{_theme.Tyre(car.Car.Car.StartingTyre)} tyres, 100 kg"));
        lines.Add(SetupSliders.Legend(_theme));
        return lines;
    }

    private IReadOnlyList<string> SetupFindings(SetupDebrief setups, int inner)
    {
        var lines = new List<string>();
        foreach (OwnSetup car in setups.Own)
        {
            lines.Add(_theme.Header(car.Car.ShortName.ToUpperInvariant()));
            foreach ((string text, DebriefTone tone) in car.Findings)
            {
                lines.AddRange(HelpContent.Wrap(text, inner - 2).Select(line => "  " + Tone(tone, line)));
            }

            lines.AddRange(HelpContent.Wrap($"\"{car.Quote}\"", inner - 2).Select(line => "  " + _theme.Muted(line)));
        }

        return lines;
    }

    private IReadOnlyList<string> RivalSetups(SetupDebrief setups, int inner)
    {
        // The driver's name gives way first; suspension goes on the narrowest.
        int bar = inner >= 76 ? 10 : 5;
        bool suspension = inner >= 64;
        int name = Math.Clamp(inner - (4 + 7 + bar + 4 + 8 + (suspension ? 10 : 0) + 5 + 4), 10, 20);
        string Sure(int sureness)
        {
            string dots = _theme.Ascii
                ? new string('*', sureness) + new string('.', 3 - sureness)
                : new string('●', sureness) + new string('○', 3 - sureness);
            return sureness == 3 ? _theme.Good(dots) : sureness == 2 ? Markup.Escape(dots) : _theme.Bad(dots);
        }

        var lines = new List<string>
        {
            _theme.Muted("  P " + "DRIVER".PadRight(name) + "TEAM   " + "WING".PadRight(bar + 4) + "GEARS   " +
                (suspension ? "SUSP.     " : string.Empty) + "KM/H SURE")
        };
        foreach (RivalSetup rival in setups.Rivals)
        {
            lines.Add(Markup.Escape(
                    $" {rival.Car.Car.Position,2} " + TextBlocks.Pad(TextBlocks.Fit(_theme, rival.Car.Car.DriverName, name - 1), name)) +
                TextBlocks.PadMarkup(Team(rival.Car.Car.TeamName), 7) +
                Markup.Escape($"{_theme.PercentBar(rival.Wing * 10, bar)} {rival.Wing,-3}") +
                CarSetupRules.GearingBand(rival.Gearing).PadRight(8) +
                (!suspension ? string.Empty : rival.Suspension is int click
                    ? CarSetupRules.SuspensionBand(click).PadRight(10)
                    : _theme.Muted("not seen  ")) +
                Invariant($"{rival.Car.Car.TopSectorKph,4:0} ") + Sure(rival.Sureness));
        }

        lines.Add(string.Empty);
        lines.AddRange(HelpContent.Wrap(
            "Estimates: wing and gears from speeds, suspension from onboard video. Three dots is sure, one a guess. KM/H is the best average through a sector.",
            inner).Select(_theme.Muted));
        return lines;
    }

    private IReadOnlyList<string> SetupNotes(SetupDebrief setups, int inner) => setups.Field
        .SelectMany(note => note.Who.Length == 0
            ? Labelled(note.Label, note.Text, inner, note.Label.Length + 2, Markup.Escape, _theme.Muted)
            : HelpContent.Wrap(note.Text, inner - 2).Select(line => "  " + Markup.Escape(line)).Prepend(
                $"{_theme.Muted(note.Label)}  {_theme.Header(TextBlocks.Fit(_theme, note.Who, inner - note.Label.Length - 2))}"))
        .ToArray();

    /// <summary>A race run before cars had setups: what practice found, and how the cars are built.</summary>
    private IReadOnlyList<string> EarlierSetupsPage(int width) => Columns(
        width,
        inner => new[] { ("YOUR SETUPS", Setups(inner)), ("WHAT THEY DID ON TRACK", OnTrack(inner)), ("NEXT TIME HERE", SetupAdvice(inner)) },
        inner => new[] { ("ALL CARS · HOW THEY ARE BUILT", Builds(inner)), ("WHAT THE FIELD TELLS US", FieldNotes(inner)) });

    private IReadOnlyList<string> Setups(int inner)
    {
        CarReport[] own = _debrief.OwnCars.Select(item => item.Car.Car).ToArray();
        if (own.All(car => car.Setup is null))
        {
            return HelpContent.Wrap("No setup work was recorded for this race.", inner).Select(_theme.Muted).ToArray();
        }

        const int label = 14;
        int column = (inner - label) / Math.Max(1, own.Length);
        int bar = Math.Clamp(column - 7, 5, 20);
        string Cell(int percent) => TextBlocks.PadMarkup(
            Tone(Known(percent), _theme.PercentBar(Math.Clamp(percent, 0, 100), bar)) + $" {percent,3}%", column);
        var lines = new List<string>
        {
            _theme.Muted("SETUP FOUND".PadRight(label)) + string.Concat(own.Select(car =>
                _theme.Header(TextBlocks.Pad(TextBlocks.Fit(_theme, Short(car).ToUpperInvariant(), column - 1), column))))
        };
        for (int area = 0; area < SetupRules.Areas.Count; area++)
        {
            int index = area;
            lines.Add(SetupName(SetupRules.Areas[area]).PadRight(label) + string.Concat(own.Select(car =>
                car.SetupAreas is { } found && index < found.Count ? Cell(found[index]) : TextBlocks.PadMarkup(_theme.Muted("--"), column))));
        }

        lines.Add(string.Empty);
        lines.Add(_theme.Header("OVERALL".PadRight(label)) + string.Concat(own.Select(car => Cell(car.Setup ?? 0))));
        lines.Add(_theme.Muted("Worth".PadRight(label)) + string.Concat(own.Select(car =>
            $"+{WeekendRules.SetupBonus(car.Setup ?? 0)} race pace".PadRight(column))));
        lines.Add("Start".PadRight(label) + string.Concat(own.Select(car =>
            TextBlocks.PadMarkup($"{_theme.Tyre(car.StartingTyre)} tyres, full tank", column))));
        return lines;
    }

    /// <summary>The part of each car that practice left furthest from known.</summary>
    private IReadOnlyList<string> SetupAdvice(int inner)
    {
        var lines = new List<string>();
        foreach (DebriefCar car in _debrief.OwnCars.Select(item => item.Car))
        {
            string text;
            if (car.Car.Setup is not int setup || setup == 0 || car.Car.SetupAreas is not { Count: > 0 } areas)
            {
                text = "Raced without a setup. Practice laps before qualifying are worth up to 5 points of race pace.";
            }
            else
            {
                int weakest = areas.Min();
                string part = SetupName(SetupRules.Areas[areas.ToList().IndexOf(weakest)]).ToLowerInvariant();
                text = SetupRules.Knowledge(weakest) == SetupKnowledge.Known
                    ? "Every part was known: practice did its job."
                    : $"The {part} was the weak point at {weakest}%. In practice, the setup order works on the weakest part first.";
            }

            lines.Add(_theme.Header(car.ShortName.ToUpperInvariant()));
            lines.AddRange(HelpContent.Wrap(text, inner - 2).Select(line => "  " + Markup.Escape(line)));
        }

        return lines;
    }

    private static DebriefTone Known(int percent) => SetupRules.Knowledge(percent) switch
    {
        SetupKnowledge.Known => DebriefTone.Good,
        SetupKnowledge.Close => DebriefTone.Plain,
        _ => DebriefTone.Bad
    };

    private static string SetupName(SetupArea area) => area switch
    {
        SetupArea.FrontWing => "Front wing",
        SetupArea.RearWing => "Rear wing",
        SetupArea.BrakeBias => "Brake bias",
        _ => area.ToString()
    };

    private IReadOnlyList<string> OnTrack(int inner)
    {
        DebriefCar[] own = _debrief.OwnCars.Select(item => item.Car).ToArray();
        const int label = 22;
        int column = (inner - label) / Math.Max(1, own.Length);
        string Row(string name, Func<DebriefCar, double?> value, Func<double, string> show, bool lowIsGood)
        {
            double?[] values = own.Select(value).ToArray();
            double? best = lowIsGood ? values.Min() : values.Max();
            // Judged on what is shown, so two equal readings are never a win.
            bool differs = values.Select(item => item is double number ? show(number) : "--").Distinct().Count() > 1;
            return name.PadRight(label) + string.Concat(values.Select(item =>
            {
                string text = TextBlocks.Pad(item is double number ? show(number) : "--", column);
                return differs && item == best ? _theme.Good(text) : Markup.Escape(text);
            }));
        }

        string? Setup(string name, Func<OwnSetup, (string Text, DebriefTone Tone)> read) => _setups is null
            ? null
            : name.PadRight(label) + string.Concat(_setups.Own.Select(read).Select(item => Tone(item.Tone, item.Text.PadRight(column))));

        return new[]
        {
            _theme.Muted("MEASURED".PadRight(label)) + string.Concat(own.Select(car =>
                _theme.Header(TextBlocks.Pad(TextBlocks.Fit(_theme, car.ShortName.ToUpperInvariant(), column - 1), column)))),
            Setup("Corner balance", item => item.Effect.Balance switch
            {
                CornerBalance.RearSlides => ("rear slides", DebriefTone.Bad),
                CornerBalance.FrontPushes => ("front pushes", DebriefTone.Bad),
                _ => ("neutral", DebriefTone.Good)
            }),
            Setup("In the rain", item => item.Effect.WetSeconds >= 0.2 ? ("nervous", DebriefTone.Bad)
                : item.Effect.WetSeconds <= -0.2 ? ("stable", DebriefTone.Good) : ("normal", DebriefTone.Plain)),
            Row("Quickest sector", car => car.Car.TopSectorKph, value => Invariant($"{value:0} km/h avg"), lowIsGood: false),
            Row("Best lap", car => car.BestLap, LapClock, lowIsGood: true),
            Row("Tyre wear a lap", car => WearPerLap(car.Car), value => Invariant($"{value:0.0}%"), lowIsGood: true),
            Row("Worst tyre wear", car => car.Car.Laps.Count == 0 ? null : car.Car.Laps.Max(lap => lap.WearPercent), value => Invariant($"{value:0}%"), lowIsGood: true),
            Row("Lowest fuel", car => car.LowestFuelKg, value => Invariant($"{value:0.0} kg"), lowIsGood: false),
            Row("Fuel at the flag", car => car.FuelAtFlagKg, value => Invariant($"{value:0.0} kg"), lowIsGood: false)
        }.OfType<string>().ToArray();
    }

    /// <summary>Average wear a lap: each set's last reading over the laps it did.</summary>
    private static double? WearPerLap(CarReport car)
    {
        CarLap[] lastOnSet = car.Laps.Where((lap, index) => lap.NewTyre is not null || index == car.Laps.Count - 1).ToArray();
        int laps = lastOnSet.Sum(lap => lap.TyreAge);
        return laps == 0 ? null : lastOnSet.Sum(lap => lap.WearPercent) / (double)laps;
    }

    private IReadOnlyList<string> Builds(int inner)
    {
        int name = Math.Min(20, inner - 44);
        int bar = inner >= 74 ? 8 : 4;
        var lines = new List<string>
        {
            _theme.Muted("  P " + "DRIVER".PadRight(name) + "TEAM  " + "STRAIGHTS".PadRight(bar + 6) + "CORNERS".PadRight(bar + 6) + "TYRES " + "KM/H")
        };
        foreach (DebriefCar car in _debrief.Cars)
        {
            string Rating(int value) => TextBlocks.PadMarkup(Markup.Escape($"{_theme.PercentBar(value, bar)} {value,3}"), bar + 6);
            lines.Add(OwnRow(
                car,
                Text(car, (car.Own ? _theme.OwnCarMarker : " ") + $"{car.Car.Position,2} ") +
                Text(car, TextBlocks.Pad(TextBlocks.Fit(_theme, car.Car.DriverName, name - 1), name)) +
                Team(car.Car.TeamName) + " " + Rating(car.Car.Straights) + Rating(car.Car.Corners) +
                Text(car, $"{car.Car.TyreCare,4}  ") + Text(car, Invariant($"{car.Car.TopSectorKph,4:0}")),
                inner));
        }

        lines.Add(string.Empty);
        lines.AddRange(HelpContent.Wrap(
            "Ratings out of 100 as raced. TYRES is how gently the car treats them. KM/H is its best average through a sector.",
            inner).Select(_theme.Muted));
        return lines;
    }

    private IReadOnlyList<string> FieldNotes(int inner)
    {
        var lines = new List<string>();
        void Entry(string label, DebriefCar car, string text)
        {
            lines.Add($"{_theme.Muted(label)}  {_theme.Header(car.ShortName)}{_theme.Muted($", {car.Car.TeamName}")}");
            lines.AddRange(HelpContent.Wrap(text, inner - 2).Select(line => "  " + Markup.Escape(line)));
        }

        DebriefCar straights = _debrief.Cars.MaxBy(car => car.Car.Straights)!;
        DebriefCar corners = _debrief.Cars.MaxBy(car => car.Car.Corners)!;
        DebriefCar? lap = _debrief.Cars.Where(car => car.BestLap is not null).MinBy(car => car.BestLap);
        string Ended(DebriefCar car) => car.Car.Retired ? "Did not finish." : $"P{car.Car.Grid} to P{car.Car.Position}.";
        Entry("BEST ON STRAIGHTS", straights, $"Rated {straights.Car.Straights}. {Ended(straights)}");
        Entry("BEST IN CORNERS", corners, $"Rated {corners.Car.Corners}. {Ended(corners)}");
        if (lap is not null)
        {
            Entry("FASTEST LAP", lap, $"{LapClock(lap.BestLap!.Value)}. {Ended(lap)}");
        }

        return lines;
    }

    // ---- Page 3: rivals --------------------------------------------------------

    private IReadOnlyList<string> RivalsPage(int width)
    {
        string comparison = _debrief.Comparison.Rain ? "WHO GOT THE RAIN RIGHT" : "DID STOPPING PAY";
        if (width < WideWidth)
        {
            return Stack(
                width,
                inner => new[]
                {
                    ("WHAT EVERY CAR DID", Strategies(inner)),
                    (comparison, Comparison(inner)),
                    ("THE BEST RIVALS", _debrief.Rivals.SelectMany(card => Card(card, inner).Append(string.Empty)).SkipLast(1).ToArray()),
                    ("PLACES TRADED WITH YOU", Traded(inner)),
                    ("WHAT TO EXPECT NEXT TIME", Habits(inner))
                });
        }

        int left = width * 2 / 3;
        var top = Beside(
            Panel("WHAT EVERY CAR DID", Strategies(left - 4), left),
            Panel(comparison, Comparison(width - left - 5), width - left - 1),
            left, width - left - 1);
        var lines = new List<string>(top);
        if (_debrief.Rivals.Count > 0)
        {
            int count = _debrief.Rivals.Count;
            int card = (width - (count - 1)) / count;
            IReadOnlyList<string>[] cards = _debrief.Rivals
                .Select((rival, index) => index == count - 1 ? width - (card + 1) * (count - 1) : card)
                .Select((size, index) => Panel(null, Card(_debrief.Rivals[index], size - 4), size))
                .ToArray();
            int widthSoFar = card;
            IReadOnlyList<string> row = cards[0];
            for (int index = 1; index < count; index++)
            {
                int size = index == count - 1 ? width - (card + 1) * (count - 1) : card;
                row = Beside(row, cards[index], widthSoFar, size);
                widthSoFar += size + 1;
            }

            lines.AddRange(row);
        }

        lines.AddRange(Beside(
            Panel("PLACES TRADED WITH YOU", Traded(left - 4), left),
            Panel("WHAT TO EXPECT NEXT TIME", Habits(width - left - 5), width - left - 1),
            left, width - left - 1));
        return lines;
    }

    private IReadOnlyList<string> Strategies(int inner)
    {
        const int plan = 28;
        int laps = _report.LapCount;
        bool places = inner >= 80;
        int fixedWidth = 4 + (places ? 5 : 0);
        int name = Math.Clamp(inner - fixedWidth - plan - laps * (inner >= 100 ? 2 : 1) - 1, 10, 20);
        int strip = Math.Max(10, Math.Min(laps * 2, inner - fixedWidth - plan - name - 1));
        // Where a lap starts along the strip: every lap gets its share of the width.
        int Column(int lap) => lap * strip / laps;

        var lines = new List<string>
        {
            _theme.Muted(string.Empty.PadRight(4 + name)) + ConditionsRuler(strip, Column),
            _theme.Muted("  P " + "DRIVER".PadRight(name) + $"L1{$"L{laps}".PadLeft(strip - 2)}" + " " + "PLAN".PadRight(plan) + (places ? " +/-" : string.Empty))
        };
        foreach (DebriefCar car in _debrief.Cars)
        {
            var tyres = new System.Text.StringBuilder();
            int end = 0;
            foreach (Stint stint in car.Stints)
            {
                int cells = Column(stint.FirstLap - 1 + stint.Laps) - Column(stint.FirstLap - 1);
                end += cells;
                // A gap at the end of each run keeps two of the same tyre apart.
                tyres.Append(TyreRun(stint, Math.Max(0, cells - 1))).Append(cells > 0 ? " " : string.Empty);
            }

            lines.Add(OwnRow(
                car,
                Text(car, (car.Own ? _theme.OwnCarMarker : " ") + $"{car.Car.Position,2} ") +
                Text(car, TextBlocks.Pad(TextBlocks.Fit(_theme, name >= 18 ? car.Car.DriverName : car.ShortName, name - 1), name)) +
                tyres + new string(' ', strip - end) + " " +
                Tone(car.PlanTone, TextBlocks.Pad(TextBlocks.Fit(_theme, car.Plan, plan), plan)) +
                (places ? " " + Places(car.PlacesGained, 4) : string.Empty),
                inner));
        }

        return lines;
    }

    /// <summary>Safety cars and rain above the tyre strips, over the laps they lasted.</summary>
    private string ConditionsRuler(int strip, Func<int, int> column)
    {
        var line = new System.Text.StringBuilder();
        for (int lap = 0; lap < _report.Conditions.Count;)
        {
            string kind = Condition(_report.Conditions[lap]);
            int end = lap;
            while (end < _report.Conditions.Count && Condition(_report.Conditions[end]) == kind)
            {
                end++;
            }

            int cells = column(end) - column(lap);
            string text = BandLabel(kind, cells);
            line.Append(kind switch
            {
                "" => text,
                "WET" => _theme.Band(text, 18, 48, 75, "41,184,219"),
                _ => _theme.Band(text, 59, 52, 16, "229,229,16")
            });
            lap = end;
        }

        return line.ToString();
    }

    /// <summary>A band's name, cut short of the edge so that two bands never read as one word.</summary>
    private static string BandLabel(string kind, int cells) =>
        TextBlocks.Pad(kind.Length < cells ? kind : kind[..Math.Max(0, cells - 1)], cells);

    private static string Condition(LapConditions lap) =>
        lap.Flag == TrackFlag.SafetyCar ? "SC" : lap.Flag == TrackFlag.VirtualSafetyCar ? "VSC" : lap.NeedsWetTyres ? "WET" : string.Empty;

    private string TyreRun(Stint stint, int cells)
    {
        string letter = Markup.Remove(new Theme(noColor: true).Tyre(stint.Tyre));
        string label = $"{letter}{stint.Laps}";
        label = label.Length <= cells ? label : letter.Length <= cells ? letter : string.Empty;
        char fill = _theme.NoColor ? (_theme.Ascii ? '=' : '─') : ' ';
        int left = (cells - label.Length) / 2;
        return _theme.TyreBlock(stint.Tyre, new string(fill, left) + label + new string(fill, cells - label.Length - left));
    }

    private IReadOnlyList<string> Comparison(int inner)
    {
        StrategyComparison comparison = _debrief.Comparison;
        var lines = HelpContent.Wrap(
            comparison.Rain
                ? $"Average time lost from lap {comparison.FromLap} to the flag against the best choice, by the lap each car took wet tyres. Quicker cars lose less, so take it as a guide."
                : "Average places gained from the grid, by the number of stops:",
            inner).Select(_theme.Muted).ToList();
        double scale = Math.Max(0.1, comparison.Groups.Max(group => Math.Abs(group.Value)));
        int bar = Math.Max(4, inner - 9 - 20);
        foreach (StrategyGroup group in comparison.Groups)
        {
            int cells = Math.Max(1, (int)Math.Round(Math.Abs(group.Value) / scale * bar));
            string value = comparison.Rain ? Invariant($"{group.Value:0.0}s") : Invariant($"{group.Value:+0.0;-0.0;0.0}");
            lines.Add(string.Empty);
            lines.Add(_theme.Header(group.Label.PadRight(9)) + Tone(group.Tone, new string(_theme.Ascii ? '#' : '█', cells)) +
                $" {value}" + _theme.Muted($"  {Count(group.Drivers.Count, "car")}"));
            lines.AddRange(HelpContent.Wrap(string.Join(", ", group.Drivers), inner - 9).Select(line => new string(' ', 9) + _theme.Muted(line)));
        }

        lines.Add(string.Empty);
        lines.AddRange(HelpContent.Wrap(comparison.Lesson, inner).Select(Markup.Escape));
        return lines;
    }

    private IReadOnlyList<string> Card(RivalCard card, int inner)
    {
        DebriefCar car = card.Car;
        var lines = new List<string>
        {
            $"{_theme.Header(TextBlocks.Fit(_theme, car.ShortName.ToUpperInvariant(), inner - 14))}  P{car.Car.Position}  {Team(car.Car.TeamName)}"
        };
        lines.AddRange(Labelled("PLAN", $"{car.Plan}; {string.Join(", ", car.Stints.Select(stint => $"{Markup.Remove(new Theme(noColor: true).Tyre(stint.Tyre))}{stint.Laps}"))}", inner, 8, line => Tone(car.PlanTone, line), _theme.Muted));
        lines.AddRange(Labelled("ORDERS", card.Orders, inner, 8, Markup.Escape, _theme.Muted));
        lines.AddRange(Labelled(
            "FUEL",
            car.LowestFuelKg is double low ? Invariant($"lowest {low:0} kg, {car.FuelAtFlagKg:0} kg at the flag") : "--",
            inner, 8, Markup.Escape, _theme.Muted));
        lines.AddRange(Labelled("RESULT", card.Result, inner, 8, Markup.Escape, _theme.Muted));
        foreach (((string text, DebriefTone tone), int index) in card.VersusYou.Select((item, index) => (item, index)))
        {
            lines.AddRange(Labelled(index == 0 ? "VS YOU" : string.Empty, text, inner, 8, line => Tone(tone, line), _theme.Muted));
        }

        return lines;
    }

    private IReadOnlyList<string> Traded(int inner) => _debrief.PlacesTraded.Count == 0
        ? HelpContent.Wrap("Nobody who finished swapped places with your cars.", inner).Select(_theme.Muted).ToArray()
        : MomentLines(_debrief.PlacesTraded, inner);

    private IReadOnlyList<string> Habits(int inner) => _debrief.Habits
        .SelectMany(habit => HelpContent.Wrap(habit.Text, inner - 2)
            .Select(line => "  " + Markup.Escape(line))
            .Prepend(Team(habit.TeamName) + " " + _theme.Header(TextBlocks.Fit(_theme, habit.TeamName, inner - 7))))
        .ToArray();

    // ---- Page 4: orders --------------------------------------------------------

    /// <summary>The lap table with its panel's edges.</summary>
    private const int LapTableWidth = 80;

    /// <summary>What the field table needs beside the driver and the laps.</summary>
    private const int FieldColumns = 4 + 26;

    private IReadOnlyList<string> OrdersPage(int width, int height, int selected)
    {
        DebriefCar car = _debrief.Cars[selected];
        string title = $"{car.Car.DriverName.ToUpperInvariant()} · LAP BY LAP";
        // The lap table is the widest here: it gets its width, the field the rest.
        int field = width - LapTableWidth - 1;
        if (field >= FieldColumns + _report.LapCount + 14)
        {
            int right = Math.Max(LapTableWidth, (width - 1) / 2);
            int left = width - 1 - right;
            return Beside(
                Stack(left, inner => new[] { ("ORDERS TO EVERY CAR", Field(inner, selected, CarCount)) }),
                Stack(right, inner => new[] { (title, LapTable(car, inner)), ("WHEN THE ORDERS CHANGED", Changes(car, inner)) }),
                left,
                right);
        }

        // Short of room, the field shows the cars around the chosen one.
        int around = Math.Clamp(height - FixedRows - 17, 3, CarCount);
        return Stack(width, inner => new[]
        {
            ("ORDERS TO EVERY CAR", Field(inner, selected, around)),
            (title, LapTable(car, inner)),
            ("WHEN THE ORDERS CHANGED", Changes(car, inner))
        });
    }

    private IReadOnlyList<string> Field(int inner, int selected, int rows)
    {
        int laps = _report.LapCount;
        int name = Math.Clamp(inner - FieldColumns - laps, 10, 20);
        int strip = Math.Min(laps, inner - FieldColumns - name);
        var lines = new List<string>
        {
            _theme.Muted("  P " + "DRIVER".PadRight(name) + TextBlocks.Pad("PACE BY LAP", strip) + " PUSH SAVE  LOW KG  END KG")
        };
        int first = Math.Clamp(selected - rows / 2, 0, Math.Max(0, CarCount - rows));
        foreach ((DebriefCar car, int index) in _debrief.Cars.Select((car, index) => (car, index)).Skip(first).Take(rows))
        {
            string start = (car.Own ? _theme.OwnCarMarker : " ") + $"{car.Car.Position,2} " +
                TextBlocks.Pad(TextBlocks.Fit(_theme, name >= 18 ? car.Car.DriverName : car.ShortName, name - 1), name);
            string pace = string.Concat(car.Car.Laps.Take(strip).Select(lap => PaceMark(lap.Pace)));
            string fuel = Invariant($"{car.LowestFuelKg,7:0.0} {car.FuelAtFlagKg,7:0.0}");
            string line = (index == selected ? _theme.Selected(start) : Text(car, start)) +
                TextBlocks.PadMarkup(pace, strip) + Text(car, $" {car.PushLaps,4} {car.SavingLaps,4} ") +
                (car.LowestFuelKg < 10 ? _theme.Bad(fuel) : Text(car, fuel));
            lines.Add(OwnRow(car, line, inner));
        }

        string dot = _theme.Ascii ? "." : "·";
        lines.Add($"{PaceMark(PaceMode.Push)} {_theme.Muted("push")}  {dot} {_theme.Muted("standard")}  " +
            $"{PaceMark(PaceMode.Conserve)} {_theme.Muted("conserve")}  {PaceMark(PaceMode.TyreSave)} {_theme.Muted("tyre save")}  {PaceMark(PaceMode.FuelSave)} {_theme.Muted("fuel save")}");
        return lines;
    }

    private string PaceMark(PaceMode pace) => pace switch
    {
        PaceMode.Push => _theme.Bad("P"),
        PaceMode.Conserve => _theme.Good("C"),
        PaceMode.TyreSave => _theme.Good("T"),
        PaceMode.FuelSave => _theme.Cool("F"),
        _ => _theme.Muted(_theme.Ascii ? "." : "·")
    };

    private IReadOnlyList<string> LapTable(DebriefCar car, int inner)
    {
        var lines = new List<string>
        {
            _theme.Muted("LAP POS TYRE  WEAR FUEL KG PACE      MIX  BATTERY     CALL   " + "TIME".PadLeft(8))
        };
        foreach ((CarLap lap, int index) in car.Car.Laps.Select((lap, index) => (lap, index)))
        {
            string wear = $"{lap.WearPercent,4}%";
            string fuel = Invariant($"{lap.FuelKg,7:0.0}");
            string pace = PaceName(lap.Pace).PadRight(9);
            string call = lap.Stance == BattleStance.None ? "-" : lap.Stance.ToString().ToLowerInvariant();
            lines.Add(
                _theme.Muted($"{index + 1,3} ") + $"{"P" + lap.Position,3} " +
                _theme.Tyre(lap.Tyre) + $"{lap.TyreAge,3} " +
                (lap.WearPercent > 100 ? _theme.Bad(wear) : wear) + " " +
                (lap.FuelKg < 10 ? _theme.Bad(fuel) : fuel) + " " +
                (lap.Pace == PaceMode.Push ? _theme.Bad(pace) : lap.Pace == PaceMode.Neutral ? _theme.Muted(pace) : _theme.Good(pace)) + " " +
                (lap.Mix == FuelMix.Standard ? _theme.Muted("std ") : lap.Mix.ToString().ToLowerInvariant().PadRight(4)) + " " +
                TextBlocks.Pad($"{BatteryName(lap.Battery)} {lap.BatteryPercent}%", 11) + " " +
                call.PadRight(6) + " " + LapClock(lap.LapTime).PadLeft(8) +
                (lap.NewTyre is TyreCompound tyre ? $" {_theme.Header("PIT")} {_theme.Tyre(tyre)}" : string.Empty));
        }

        if (car.Car.Retired)
        {
            lines.Add(_theme.Bad($"Out on lap {car.Car.RetiredLap}: {car.Car.RetiredReason}."));
        }

        lines.AddRange(HelpContent.Wrap("Fuel and wear are at the end of the lap, before any stop. A stop fills the tank to 100 kg.", inner).Select(_theme.Muted));
        return lines;
    }

    private IReadOnlyList<string> Changes(DebriefCar car, int inner)
    {
        if (car.Car.Orders.Count == 0)
        {
            return HelpContent.Wrap("None: standard pace and mix, balanced battery, all race.", inner).Select(_theme.Muted).ToArray();
        }

        return car.Car.Orders
            .GroupBy(order => (order.Lap, order.Sector))
            .SelectMany(group => Labelled(
                $"L{group.Key.Lap} S{group.Key.Sector}",
                string.Join(", ", group.Select(OrderText)),
                inner, 8, Markup.Escape, _theme.Header))
            .ToArray();
    }

    private static string OrderText(CarOrder order) => order.Kind switch
    {
        CarOrderKind.Pace => $"pace {PaceName(Enum.Parse<PaceMode>(order.Value))}",
        CarOrderKind.Mix => $"{order.Value.ToLowerInvariant()} fuel mix",
        CarOrderKind.Battery => $"battery {order.Value.ToLowerInvariant()}",
        _ => order.Value == nameof(BattleStance.None) ? "stop fighting" : order.Value.ToLowerInvariant()
    };

    private static string PaceName(PaceMode pace) => pace switch
    {
        PaceMode.Neutral => "standard",
        PaceMode.TyreSave => "tyre save",
        PaceMode.FuelSave => "fuel save",
        _ => pace.ToString().ToLowerInvariant()
    };

    private static string BatteryName(BatteryMode mode) => mode switch
    {
        BatteryMode.Harvest => "charge",
        BatteryMode.Balanced => "bal",
        _ => mode.ToString().ToLowerInvariant()
    };

    // ---- Layout ----------------------------------------------------------------

    /// <summary>Two columns of panels on a wide terminal, one stack on a narrow one.</summary>
    private IReadOnlyList<string> Columns(
        int width,
        Func<int, (string Title, IReadOnlyList<string> Lines)[]> left,
        Func<int, (string Title, IReadOnlyList<string> Lines)[]> right)
    {
        if (width < WideWidth)
        {
            return Stack(width, inner => left(inner).Concat(right(inner)).ToArray());
        }

        int leftWidth = (width - 1) / 2;
        int rightWidth = width - 1 - leftWidth;
        return Beside(Stack(leftWidth, left), Stack(rightWidth, right), leftWidth, rightWidth);
    }

    private IReadOnlyList<string> Stack(int width, Func<int, (string Title, IReadOnlyList<string> Lines)[]> panels) =>
        panels(width - 4).SelectMany(panel => Panel(panel.Title, panel.Lines, width)).ToArray();

    /// <summary>Two blocks side by side; the shorter one's last box grows to meet the other.</summary>
    private IReadOnlyList<string> Beside(IReadOnlyList<string> left, IReadOnlyList<string> right, int leftWidth, int rightWidth)
    {
        int rows = Math.Max(left.Count, right.Count);
        IReadOnlyList<string> a = Grow(left, rows, leftWidth);
        IReadOnlyList<string> b = Grow(right, rows, rightWidth);
        return Enumerable.Range(0, rows).Select(row => $"{a[row]} {b[row]}").ToArray();
    }

    private IReadOnlyList<string> Grow(IReadOnlyList<string> block, int rows, int width)
    {
        string side = _theme.Muted(_theme.Ascii ? "|" : "│");
        string blank = side + new string(' ', width - 2) + side;
        return block.SkipLast(1).Concat(Enumerable.Repeat(blank, rows - block.Count)).Append(block[^1]).ToArray();
    }

    private IReadOnlyList<string> Panel(string? title, IReadOnlyList<string> body, int width)
    {
        (char h, string v, string tl, string tr, string bl, string br) = _theme.Ascii
            ? ('-', "|", "+", "+", "+", "+")
            : ('─', "│", "╭", "╮", "╰", "╯");
        string heading = title is null ? string.Empty
            : TextBlocks.Fit(_theme, _theme.Ascii ? title.Replace('·', '-') : title, width - 4);
        var lines = new List<string>
        {
            _theme.Muted(tl + h) + _theme.Header(heading) + _theme.Muted(new string(h, width - 3 - heading.Length) + tr)
        };
        lines.AddRange(body.Select(line => $"{_theme.Muted(v)} {TextBlocks.PadMarkup(line, width - 4)} {_theme.Muted(v)}"));
        lines.Add(_theme.Muted(bl + new string(h, width - 2) + br));
        return lines;
    }

    // ---- Small pieces ----------------------------------------------------------

    /// <summary>A label with text wrapped beside it.</summary>
    private static IEnumerable<string> Labelled(
        string label,
        string text,
        int inner,
        int labelWidth,
        Func<string, string> style,
        Func<string, string> labelStyle) =>
        HelpContent.Wrap(text, inner - labelWidth).Select((line, index) =>
            labelStyle((index == 0 ? label : string.Empty).PadRight(labelWidth)) + style(line));

    /// <summary>Breaks a line of comma-separated markup where it would run past the panel.</summary>
    private static IEnumerable<string> Flow(string markup, int inner)
    {
        string line = string.Empty;
        foreach (string part in markup.Split(", "))
        {
            string joined = line.Length == 0 ? part : $"{line}, {part}";
            if (line.Length > 0 && TextBlocks.Visible(joined) > inner - 1)
            {
                yield return line + ",";
                joined = "    " + part;
            }

            line = joined;
        }

        yield return line;
    }

    private string OwnRow(DebriefCar car, string line, int inner) =>
        car.Own ? _theme.OwnRow(TextBlocks.PadMarkup(line, inner)) : line;

    private string Text(DebriefCar car, string text) => car.Own ? _theme.Header(text) : Markup.Escape(text);

    private string Short(CarReport report) => _debrief.Cars.First(car => car.Car == report).ShortName;

    private string Team(string teamName) =>
        $"{_theme.TeamChip(_teams[teamName].Colour)} {_theme.Muted(_teams[teamName].Code)}";

    private string Places(int gained, int width) => gained == 0
        ? _theme.Muted("=".PadRight(width))
        : gained > 0
            ? _theme.Good($"{(_theme.Ascii ? "+" : "▲")}{gained}".PadRight(width))
            : _theme.Bad($"{(_theme.Ascii ? "-" : "▼")}{-gained}".PadRight(width));

    private string Tone(DebriefTone tone, string text) => tone switch
    {
        DebriefTone.Good => _theme.Good(text),
        DebriefTone.Bad => _theme.Bad(text),
        DebriefTone.Flag => _theme.Warning(text),
        DebriefTone.Rain => _theme.Cool(text),
        _ => Markup.Escape(text)
    };

    private static string Count(int count, string noun) => count == 1 ? $"1 {noun}" : $"{count} {noun}s";

    private static string LapClock(double seconds)
    {
        // Rounded first, so 59.996 never shows as 0:60.00.
        double rounded = Math.Round(seconds, 2);
        int minutes = (int)(rounded / 60);
        return Invariant($"{minutes}:{rounded - minutes * 60:00.00}");
    }

    private static string Invariant(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
}
