using System.Globalization;
using PaddockMaster.Cli.Help;
using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Core;
using Spectre.Console;

namespace PaddockMaster.Cli.Screens;

/// <summary>What to draw besides the setups: where the player is, and what the last key did.</summary>
/// <param name="Team">The team and its money, for the top corner of a big terminal.</param>
/// <param name="Failed">Whether <paramref name="Note"/> says why something did not work.</param>
public sealed record SetupView(int Car, int Row, string Note = "", bool Failed = false, string Team = "");

/// <summary>
/// Draws the car setup screen from a <see cref="SetupBench"/>: everything about
/// one car on a big terminal (design boards 45 and 46), both cars' sliders on a
/// small one.
/// </summary>
public static class CarSetupRenderer
{
    private const int WideWidth = 150;
    private const int WideHeight = 45;

    /// <summary>Lines the big layout needs with nothing squeezed.</summary>
    private const int FullHeight = 50;
    private const int MaximumWidth = 160;

    /// <summary>Room inside the left boxes for every column at full width.</summary>
    private const int FullInner = 108;
    private const int RightWidth = 42;
    private const int CompactWidth = 120;
    private const int LabelWidth = 16;

    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    /// <summary>The whole screen, exactly <paramref name="height"/> lines.</summary>
    public static IReadOnlyList<string> Build(Theme theme, SetupBench bench, SetupView view, int width, int height)
    {
        IReadOnlyList<string> lines = width >= WideWidth && height >= WideHeight
            ? Wide(theme, bench, view, Math.Min(width, MaximumWidth), height)
            : Compact(theme, bench, view, Math.Min(width, CompactWidth), height);
        return lines.Concat(Enumerable.Repeat(string.Empty, Math.Max(0, height - lines.Count))).Take(height).ToArray();
    }

    // ---- The full board --------------------------------------------------------

    private static IReadOnlyList<string> Wide(Theme theme, SetupBench bench, SetupView view, int width, int height)
    {
        CarSetupSheet sheet = bench.Cars[view.Car];
        CarSetupSheet? other = Other(bench, view);
        SetupSetting setting = CarSetup.Settings[view.Row];
        int inner = width - 4;
        int left = inner - RightWidth - 2;
        // Low windows lose the gaps between lines first, never a line that says something.
        int squeeze = Math.Max(0, FullHeight - height);
        string tabs = string.Join("  ", bench.Cars.Select((car, index) =>
        {
            string name = $"{car.CarNumber} {car.DriverName.ToUpperInvariant()}";
            return index != view.Car ? theme.Muted($" {name} ")
                : theme.NoColor ? Markup.Escape($"[{name}]") : theme.Selected($" {name} ");
        }));
        var lines = new List<string>
        {
            TextBlocks.Spread(theme.Header($"PADDOCK MASTER {Dot(theme)} CAR SETUP {Dot(theme)} {bench.Circuit.ToUpperInvariant()}"), theme.Header(view.Team), inner),
            TextBlocks.Spread(tabs, theme.Muted(bench.Locked ?? "Open until qualifying, then fixed for the race"), inner),
            theme.Muted(new string(theme.Ascii ? '-' : '─', inner))
        };
        int body = height - lines.Count - 4;
        var one = new List<string>();
        one.AddRange(TextBlocks.Box(
            theme, Title(theme, "SETTINGS", $"{sheet.DriverName}, car {sheet.CarNumber}"), Sliders(theme, sheet, other, view, left - 4, squeeze), left));
        one.AddRange(TextBlocks.Box(
            theme, Title(theme, CarSetupRules.NameOf(setting).ToUpperInvariant(), "lit on the car"), Part(theme, sheet, setting, left - 4), left));
        one.AddRange(TextBlocks.Box(
            theme, Title(theme, "ONE CLICK FROM HERE", "wet lap is on a soaked track"),
            Fill(OneClick(theme, sheet, setting, left - 4), body - one.Count - 2), left));

        const int room = RightWidth - 4;
        var two = new List<string>();
        two.AddRange(TextBlocks.Box(theme, theme.Header("HOW READY IS THE SETUP"), Ready(theme, sheet, other, room, squeeze > 2), RightWidth));
        two.AddRange(TextBlocks.Box(theme, theme.Header("AGAINST THE CREW'S SETUP"), Against(theme, sheet, room, squeeze > 3), RightWidth));
        two.AddRange(TextBlocks.Box(theme, theme.Header("RACE FORECAST"), Forecast(theme, bench, sheet, room, body - two.Count - 2), RightWidth));
        lines.AddRange(one.Take(body).Zip(two.Take(body), (a, b) => $"{TextBlocks.PadMarkup(a, left)}  {b}"));
        lines.Add(Note(theme, bench, sheet, view, inner));
        lines.Add(WideKeys(theme, bench, other));
        return Framed(theme, lines, width);
    }

    private static IReadOnlyList<string> Sliders(Theme theme, CarSetupSheet sheet, CarSetupSheet? other, SetupView view, int inner, int squeeze)
    {
        bool narrow = inner < FullInner;
        const int Name = 15;
        const int Lean = 32;
        string gap = narrow ? string.Empty : " ";
        int slider = narrow ? 19 : 28;
        const int Right = 17;
        const int Value = 9;
        string Tail(string text) => text.PadLeft(Math.Max(0, inner - Lean - 3 - slider - 1 - Right - gap.Length - 2 * Value));
        var lines = new List<string>
        {
            theme.Muted("SETTING".PadRight(18) + "MOVE LEFT FOR".PadLeft(Lean - 18) + new string(' ', slider + 4) +
                "MOVE RIGHT FOR".PadRight(Right) + gap + "NOW".PadRight(Value) + "CREW".PadRight(Value) +
                Tail(other is null ? string.Empty : Surname(other).ToUpperInvariant()))
        };
        // A gap after every setting when there is room, as many as fit when there is not.
        int gaps = Math.Max(0, 8 - squeeze);
        void Gap()
        {
            if (gaps-- > 0)
            {
                lines.Add(string.Empty);
            }
        }

        Gap();
        foreach (SetupSetting setting in CarSetup.Settings)
        {
            bool here = setting == CarSetup.Settings[view.Row];
            int now = sheet.Setup[setting];
            int crew = sheet.Crew[setting];
            (string down, string up) = Ways(setting);
            string value = $"{CarSetupRules.ValueOf(setting, now)}".PadRight(Value);
            string row =
                (here ? theme.Header($"{theme.OwnCarMarker} {CarSetupRules.NameOf(setting)}".PadRight(Name)) : theme.Lit($"  {CarSetupRules.NameOf(setting)}".PadRight(Name))) +
                theme.Muted(down.PadLeft(Lean - Name)) + "   " +
                SetupSliders.Slider(theme, sheet.Range, setting, now, slider, crew) + " " +
                theme.Muted(up.PadRight(Right)) + gap +
                (sheet.Range.Contains(setting, now) ? theme.Header(value) : theme.Bad(theme.NoColor ? value.TrimEnd().PadRight(Value - 1)[..(Value - 1)] + "!" : value)) +
                (now == crew ? theme.Muted(CarSetupRules.ValueOf(setting, crew).PadRight(Value)) : theme.Header(CarSetupRules.ValueOf(setting, crew).PadRight(Value))) +
                theme.Muted(Tail(other is null ? string.Empty : CarSetupRules.ValueOf(setting, other.Setup[setting])));
            lines.Add(here ? theme.OwnRow(TextBlocks.PadMarkup(row, inner)) : row);
            Gap();
        }

        while (squeeze == 0 && lines.Count < 17)
        {
            lines.Add(string.Empty);
        }

        lines.Add($"{theme.Good(theme.Ascii ? "==" : "━━")} {theme.Muted("best range, from practice")}    {theme.Header(theme.Ascii ? "o" : "●")} {theme.Muted("set now")}   " +
            $"{theme.Bad(theme.Ascii ? "x" : "●")} {theme.Muted("outside the range")}   {theme.Header(theme.Ascii ? "c" : "○")} {theme.Muted(narrow ? "the crew's" : "the crew's setting, if you moved it")}");
        lines.Add(theme.Muted("Within one click of the true best costs nothing. Each click further out loses about 0.05s a lap."));
        return lines;
    }

    /// <summary>The car with the part this setting changes lit up, and what the setting does.</summary>
    private static IReadOnlyList<string> Part(Theme theme, CarSetupSheet sheet, SetupSetting setting, int inner)
    {
        const int Words = 28;
        int picture = inner - Words - 1;
        IReadOnlyList<string> car = CarSprite.XRay(LitOn(setting), picture, 10, theme);
        var words = new List<string> { theme.Header("WHAT IT DOES") };
        words.AddRange(HelpContent.Wrap(What(setting), Words).Select(theme.Lit));
        words.Add(string.Empty);
        (string sure, Func<string, string> ink) = Sureness(theme, sheet, setting);
        words.Add($"{theme.Header("BEST RANGE")}  {ink(sure)}");
        words.Add(theme.Header(RangeOf(sheet, setting)));
        if (Knowledge(sheet, setting) != SetupKnowledge.Known)
        {
            words.Add(theme.Muted("More laps narrow it."));
        }

        return Enumerable.Range(0, 10)
            .Select(row => TextBlocks.PadMarkup(car[row], picture + 1) + (row < words.Count ? words[row] : string.Empty))
            .Append(theme.Muted(Hint(setting)))
            .ToArray();
    }

    private static IReadOnlyList<string> OneClick(Theme theme, CarSetupSheet sheet, SetupSetting setting, int inner)
    {
        int[] widths = inner < FullInner ? new[] { 14, 12, 14, 14, 11, 9, 7 } : new[] { 14, 15, 15, 15, 12, 10, 9 };
        int last = inner - widths.Sum();
        string[] heads = { "SETTING", "STRAIGHTS", "FAST CORNERS", "SLOW CORNERS", "TYRE WEAR", "WET LAP", "FUEL" };
        string Row(string arrow, SetupStep? step)
        {
            if (step is null)
            {
                return theme.Muted($"{arrow} the end of the scale");
            }

            IEnumerable<string> cells = Readings(step.Effect).Select((reading, index) => Ink(theme, reading, reading.Text.PadLeft(widths[index + 1])));
            return theme.Header($"{arrow} {CarSetupRules.ValueOf(setting, step.Click)}".PadRight(widths[0])) + string.Concat(cells) +
                (step.InRange ? theme.Good("in range".PadLeft(last)) : theme.Bad("outside".PadLeft(last)));
        }

        return new[]
        {
            theme.Muted(heads[0].PadRight(widths[0]) + string.Concat(heads.Skip(1).Select((head, index) => head.PadLeft(widths[index + 1]))) + "BEST RANGE".PadLeft(last)),
            string.Empty,
            Row(theme.Ascii ? "<" : "◄", At(sheet.Down, setting)),
            string.Empty,
            Row(theme.OwnCarMarker, At(sheet.Up, setting)),
            string.Empty,
            theme.Muted("Green is better, red is worse. A dry lap evens out: what one place gains, another gives back.")
        };
    }

    // ---- The right column --------------------------------------------------------

    private static IReadOnlyList<string> Ready(Theme theme, CarSetupSheet sheet, CarSetupSheet? other, int inner, bool tight)
    {
        const int Bar = 17;
        string Work(string name, int percent, bool own)
        {
            int full = (int)Math.Round(percent / 100d * Bar);
            string done = new(theme.Ascii ? '#' : '▄', full);
            string bar = (own ? theme.Good(done) : theme.Muted(done)) + theme.Shadow(new string(theme.Ascii ? '-' : '▁', Bar - full));
            string label = TextBlocks.Pad(name, 15);
            return TextBlocks.Spread((own ? theme.Lit(label) : theme.Muted(label)) + bar, own ? theme.Header($"{percent}%") : theme.Muted($"{percent}%"), inner);
        }

        int all = CarSetup.Settings.Count;
        int inRange = sheet.Range.Count(sheet.Setup);
        int found = sheet.Knowledge.Count(knowledge => knowledge == SetupKnowledge.Known);
        var lines = new List<string> { Work("Practice work", sheet.Practice, own: true) };
        lines.Add(other is null ? string.Empty : Work(Surname(other), other.Practice, own: false));
        lines.AddRange(new[]
        {
            string.Empty,
            TextBlocks.Spread(theme.Lit("Settings in range"), (inRange == all ? theme.Good($"{inRange} of {all}") : theme.Bad($"{inRange} of {all}")), inner),
            TextBlocks.Spread(theme.Lit("Ranges found"), theme.Header($"{found} of {all}"), inner),
            string.Empty,
            theme.Muted("Practice work earns pace on its own."),
            theme.Muted("The sliders do not change this number.")
        });
        return Tighten(lines, tight ? 2 : 0);
    }

    private static IReadOnlyList<string> Against(Theme theme, CarSetupSheet sheet, int inner, bool tight)
    {
        const int Label = 14;
        const int Half = 8;
        string[] names = { "Straights", "Fast corners", "Slow corners", "Tyre wear", "Wet lap", "Fuel" };
        var lines = new List<string> { theme.Muted(new string(' ', Label) + "  worse" + "  " + "better") };
        lines.AddRange(Readings(sheet.Change).Select((reading, index) =>
        {
            int cells = reading.Same ? 0 : Math.Clamp((int)Math.Round(Math.Abs(reading.Value) / reading.Scale * Half), 1, Half);
            string Side(bool filled, bool toTheLeft)
            {
                string line = theme.Shadow(new string(theme.Ascii ? '-' : '▁', Half - (filled ? cells : 0)));
                string bar = filled ? Ink(theme, reading, new string(theme.Ascii ? '#' : '▄', cells)) : string.Empty;
                return toTheLeft ? line + bar : bar + line;
            }

            return TextBlocks.Spread(
                theme.Lit(names[index].PadRight(Label)) +
                Side(!reading.Same && !reading.Better, toTheLeft: true) + theme.Header(theme.Ascii ? "|" : "│") + Side(!reading.Same && reading.Better, toTheLeft: false),
                Ink(theme, reading, reading.Text), inner);
        }));
        lines.Add(string.Empty);
        lines.AddRange(HelpContent.Wrap(Verdict(sheet), inner).Take(3).Select(theme.Muted));
        while (lines.Count < 11)
        {
            lines.Add(string.Empty);
        }

        return Tighten(lines, tight ? 1 : 0);
    }

    private static IReadOnlyList<string> Forecast(Theme theme, SetupBench bench, CarSetupSheet sheet, int inner, int height)
    {
        SessionForecast rain = bench.RaceForecast;
        bool dry = rain.PeakRain < 0.1;
        int wet = (int)Math.Round(rain.WetShare * inner);
        string Block(int cells, bool isWet) => theme.Ascii || theme.NoColor
            ? new string(isWet ? '~' : theme.Ascii ? '=' : '▄', cells)
            : isWet ? theme.Cool(new string('▄', cells)) : theme.Lit(new string('▄', cells));
        var lines = new List<string>
        {
            TextBlocks.Spread(theme.Lit("Heaviest rain"), theme.Look(Percent(rain.PeakRain)), inner),
            TextBlocks.Spread(theme.Lit("Wet part of the race"), theme.Look(Percent(rain.WetShare)), inner),
            Block(wet, isWet: true) + Block(inner - wet, isWet: false),
            TextBlocks.Spread(theme.Cool("wet"), theme.Lit("dry"), inner),
            theme.Muted(dry ? "The race looks dry." : $"{Percent(rain.PeakRain)} is how hard, not how likely."),
            string.Empty,
            theme.Header("WAYS TO LEAN THE CAR"),
            theme.Cool("W  WET".PadLeft(26)) + theme.Header("D  DRY".PadLeft(inner - 26))
        };
        SetupReading[][] leans = sheet.Leans.Select(lean => Readings(lean.Change)).ToArray();
        foreach ((string name, int index) in new[] { ("Wet lap", 4), ("Straights", 0), ("Tyre wear", 3) })
        {
            lines.Add(theme.Lit(name.PadRight(12)) +
                Ink(theme, leans[0][index], leans[0][index].Text.PadLeft(14)) +
                Ink(theme, leans[1][index], leans[1][index].Text.PadLeft(inner - 26)));
        }

        lines.Add(string.Empty);
        foreach (SetupLean lean in sheet.Leans)
        {
            string key = lean.Kind == SetupLeanKind.Wet ? theme.Look("W") : theme.Header("D");
            lines.AddRange(HelpContent.Wrap(Moves(lean.Setup, sheet.Crew), inner - 3)
                .Select((line, index) => (index == 0 ? key : " ") + "  " + theme.Muted(line)));
        }

        lines.Add(string.Empty);
        lines.AddRange(HelpContent.Wrap(
            bench.CrewExpectRain ? "The crew have already added a click of rear wing for the rain."
                : dry ? "The crew have set the car for a dry race."
                : "The crew see too little rain to set the car for it.", inner).Select(theme.Muted));
        if (sheet.Leans.FirstOrDefault(lean => lean.Fitted) is SetupLean fitted)
        {
            lines.Add(theme.Good($"{(theme.Ascii ? "*" : "✓")} {fitted.Kind} lean is on the car now."));
        }

        return Fill(Tighten(lines, Math.Max(0, lines.Count - height)), height);
    }

    private static string Note(Theme theme, SetupBench bench, CarSetupSheet sheet, SetupView view, int width)
    {
        string text = view.Note.Length > 0 ? view.Note
            : bench.Locked ?? (sheet.ByCrew
                ? "Set by the crew. Safe as it is: change it only if you want to lean towards speed, tyres or rain."
                : "Your own setup. R puts the crew's back.");
        text = TextBlocks.Fit(theme, text, width);
        return view.Failed || (bench.Locked is not null && view.Note.Length == 0) ? theme.Warning(text) : theme.Good(text);
    }

    private static string WideKeys(Theme theme, SetupBench bench, CarSetupSheet? other)
    {
        string Key(string key, string what) => $"{theme.Header(key)} {theme.Muted(what)}";
        var keys = new List<string> { Key("UP/DOWN", "setting") };
        if (bench.Locked is null)
        {
            keys.Add(Key("LEFT/RIGHT", "move"));
        }

        if (other is not null)
        {
            keys.Add(Key("TAB", "other car"));
        }

        if (bench.Locked is null)
        {
            if (other is not null)
            {
                keys.Add(Key("C", $"copy {Surname(other)}"));
            }

            keys.Add(Key("W/D", "lean"));
        }

        keys.Add(Key("S", $"save for {bench.Circuit}"));
        if (bench.Locked is null)
        {
            keys.Add(bench.Saved is null ? theme.Muted("L nothing saved") : Key("L", "load the saved one"));
            keys.Add(Key("R", "crew's setup"));
        }

        keys.Add(theme.Good(bench.Locked is null ? "ENTER done" : "ENTER back"));
        return string.Join("   ", keys);
    }

    /// <summary>The double amber frame every management screen has.</summary>
    private static IReadOnlyList<string> Framed(Theme theme, IReadOnlyList<string> lines, int width)
    {
        (char h, char v, string corners) = theme.Ascii ? ('-', '|', "++++") : ('═', '║', "╔╗╚╝");
        string Edge(char from, char to) => theme.Lit(from + new string(h, width - 2) + to);
        return lines
            .Select(line => $"{theme.Lit(v.ToString())} {TextBlocks.PadMarkup(line, width - 4)} {theme.Lit(v.ToString())}")
            .Prepend(Edge(corners[0], corners[1]))
            .Append(Edge(corners[2], corners[3]))
            .ToArray();
    }

    // ---- A small terminal --------------------------------------------------------

    private static IReadOnlyList<string> Compact(Theme theme, SetupBench bench, SetupView view, int wide, int height)
    {
        CarSetupSheet sheet = bench.Cars[view.Car];
        SetupSetting setting = CarSetup.Settings[view.Row];
        string rain = bench.RaceForecast.PeakRain < 0.1
            ? theme.Good("race: dry")
            : theme.Cool($"race: rain {Percent(bench.RaceForecast.PeakRain)}, wet for {Percent(bench.RaceForecast.WetShare)} of it");
        var lines = new List<string>
        {
            " " + TextBlocks.Spread(theme.Header($"CAR SETUP {Dot(theme)} {bench.Circuit.ToUpperInvariant()}"), rain, wide - 2)
        };
        lines.AddRange(TextBlocks.Box(theme, theme.Header("SETTINGS"), BothCars(theme, bench, view, wide - 4), wide));
        lines.AddRange(TextBlocks.Box(
            theme,
            theme.Header($"{sheet.DriverName.ToUpperInvariant()} {Dot(theme)} {(sheet.ByCrew ? "SET BY THE CREW" : "AGAINST THE CREW'S SETUP")}"),
            Change(theme, sheet, setting, wide - 4),
            wide));
        // The car itself, once there is room for a picture worth looking at.
        int spare = height - lines.Count - 2 - 2;
        if (spare >= 7)
        {
            int rows = Math.Min(spare, 10);
            lines.AddRange(TextBlocks.Box(
                theme,
                Title(theme, CarSetupRules.NameOf(setting).ToUpperInvariant(), "lit on the car"),
                CarSprite.XRay(LitOn(setting), wide - 4, rows, theme),
                wide));
        }

        bool locked = bench.Locked is not null && view.Note.Length == 0;
        string note = TextBlocks.Fit(theme, locked ? bench.Locked! : view.Note, wide - 2);
        lines.Add(" " + (locked || view.Failed ? theme.Warning(note) : theme.Good(note)));
        string Key(string key, string what) => $"{theme.Header(key)} {theme.Muted(what)}";
        lines.Add(" " + string.Join("  ", bench.Locked is null
            ? new[] { Key("ARROWS", "change"), Key("TAB", "car"), Key("C", "copy"), Key("W/D", "lean"), Key("L", "load"), Key("S", "save"), Key("R", "crew's"), theme.Good("ENTER done") }
            : new[] { Key("UP/DOWN", "setting"), Key("TAB", "car"), Key("S", "save"), theme.Good("ENTER back") }));
        return lines;
    }

    private static IReadOnlyList<string> BothCars(Theme theme, SetupBench bench, SetupView view, int inner)
    {
        int column = (inner - LabelWidth) / bench.Cars.Count;
        int slider = column >= 34 ? 19 : 10;
        var lines = new List<string>
        {
            new string(' ', LabelWidth) + string.Concat(bench.Cars.Select((sheet, index) =>
            {
                string name = TextBlocks.Fit(theme, $"{sheet.CarNumber} {sheet.DriverName.ToUpperInvariant()}", column - 4);
                return TextBlocks.PadMarkup(index == view.Car
                    ? theme.NoColor ? Markup.Escape($"[{name}]") : theme.Selected($" {name} ")
                    : theme.Muted($" {name} "), column);
            }))
        };
        for (int index = 0; index < CarSetup.Settings.Count; index++)
        {
            SetupSetting setting = CarSetup.Settings[index];
            string name = TextBlocks.Pad($"{(index == view.Row ? theme.OwnCarMarker : " ")} {CarSetupRules.NameOf(setting)}", LabelWidth);
            lines.Add((index == view.Row ? theme.Header(name) : Markup.Escape(name)) + string.Concat(bench.Cars.Select(sheet =>
                TextBlocks.PadMarkup(
                    SetupSliders.Slider(theme, sheet.Range, setting, sheet.Setup[setting], slider, sheet.Crew[setting]) + "  " +
                    SetupSliders.Value(theme, sheet.Range, setting, sheet.Setup[setting]), column))));
        }

        lines.Add($"  {SetupSliders.Legend(theme)}  {theme.Header(theme.Ascii ? "c" : "○")} {theme.Muted("the crew's")}");
        return lines;
    }

    /// <summary>What the chosen car's setup changes, what one click would, and the two leans.</summary>
    private static IReadOnlyList<string> Change(Theme theme, CarSetupSheet sheet, SetupSetting setting, int inner)
    {
        string[] names = inner >= 100
            ? new[] { "Straights", "Fast corners", "Slow corners", "Tyre wear", "Wet lap", "Fuel" }
            : new[] { "Straight", "Fast", "Slow", "Wear", "Wet", "Fuel" };
        string Row(string head, SetupEffect effect)
        {
            // Only what changes; the least important goes first where the line is short.
            string[] changes = Readings(effect).Select((reading, index) => (reading, index)).Where(item => !item.reading.Same)
                .Select(item => $"{theme.Muted(names[item.index])} {Ink(theme, item.reading, item.reading.Text)}")
                .ToArray();
            int room = inner - 12;
            return theme.Header(head.PadRight(12)) + (changes.Length == 0
                ? theme.Muted("nothing changed yet")
                : string.Join("  ", changes.TakeWhile(change => (room -= TextBlocks.Visible(change) + 2) >= -2)));
        }

        string Step(string arrow, SetupStep? step) => step is null
            ? theme.Muted($"{arrow} the end of the scale")
            : Row($"{arrow} {CarSetupRules.ValueOf(setting, step.Click)}{(step.InRange ? string.Empty : " !")}", step.Effect);
        string sure = Knowledge(sheet, setting) switch
        {
            SetupKnowledge.Known => $"Practice found the best range: {RangeOf(sheet, setting)}.",
            SetupKnowledge.Close => $"Practice is close: {RangeOf(sheet, setting)}. More laps narrow it.",
            _ => $"A wide guess: {RangeOf(sheet, setting)}. Practice laps narrow it."
        };
        (string down, string up) = Ways(setting);
        var lines = new List<string>
        {
            Row("NOW", sheet.Change),
            Step(theme.Ascii ? "<" : "◄", At(sheet.Down, setting)),
            Step(theme.OwnCarMarker, At(sheet.Up, setting)),
            theme.Header(TextBlocks.Fit(theme, $"{CarSetupRules.NameOf(setting)}: left for {Plain(down)}; right for {Plain(up)}", inner)),
            theme.Muted(TextBlocks.Fit(theme, sure, inner))
        };
        lines.AddRange(sheet.Leans.Select(lean =>
            $"{(lean.Kind == SetupLeanKind.Wet ? theme.Look("W") : theme.Header("D"))} {theme.Lit($"{lean.Kind} lean:")} " +
            (lean.Fitted ? theme.Good("on the car now") : theme.Muted(TextBlocks.Fit(theme, Moves(lean.Setup, sheet.Crew), inner - 13)))));
        return lines;
    }

    private static string Plain(string way) => way[(way.IndexOf(':') + 1)..].Trim();

    // ---- Words and numbers -------------------------------------------------------

    /// <summary>One thing a setup changes, as the screen shows it.</summary>
    /// <param name="Value">The change, positive when it is better for the car.</param>
    /// <param name="Scale">The change that fills its bar.</param>
    private sealed record SetupReading(double Value, string Text, double Scale)
    {
        public bool Same => Text == "same";

        public bool Better => Value > 0;
    }

    /// <summary>Straights, fast corners, slow corners, tyre wear, wet lap and fuel, in that order.</summary>
    private static SetupReading[] Readings(SetupEffect effect)
    {
        SetupReading Reading(double value, string format, string unit, bool lowIsGood, double scale)
        {
            string text = value.ToString(format, Invariant);
            return new SetupReading(lowIsGood ? -value : value, text.Any(letter => letter is >= '1' and <= '9') ? text + unit : "same", scale);
        }

        return new[]
        {
            Reading(effect.StraightSpeed, "+0.0;-0.0;0", "", lowIsGood: false, 6),
            Reading(effect.Fast, "+0.0;-0.0;0", "", lowIsGood: false, 2),
            Reading(effect.Slow, "+0.0;-0.0;0", "", lowIsGood: false, 2),
            Reading(effect.WearPercent, "+0.0;-0.0;0", "%", lowIsGood: true, 6),
            Reading(effect.WetSeconds, "+0.00;-0.00;0", "s", lowIsGood: true, 0.8),
            Reading(effect.FuelPercent, "+0.0;-0.0;0", "%", lowIsGood: true, 2)
        };
    }

    private static string Ink(Theme theme, SetupReading reading, string text) =>
        reading.Same ? theme.Muted(text) : reading.Better ? theme.Good(text) : theme.Bad(text);

    /// <summary>What the setup is good for against the crew's, and what it gives up.</summary>
    private static string Verdict(CarSetupSheet sheet)
    {
        if (sheet.ByCrew || sheet.Setup == sheet.Crew)
        {
            return "This is the crew's setup, so nothing has changed yet. The bars grow as you move a setting.";
        }

        (string Good, string Bad)[] words =
        {
            ("faster on the straights", "slower on the straights"),
            ("quicker through fast corners", "slower through fast corners"),
            ("quicker through slow corners", "slower through slow corners"),
            ("kinder to its tyres", "harder on its tyres"),
            ("better on a wet track", "worse on a wet track"),
            ("lighter on fuel", "heavier on fuel")
        };
        (SetupReading Reading, int Index)[] moved = Readings(sheet.Change)
            .Select((reading, index) => (reading, index))
            .Where(item => !item.reading.Same)
            .OrderByDescending(item => Math.Abs(item.reading.Value) / item.reading.Scale)
            .ToArray();
        string[] better = moved.Where(item => item.Reading.Better).Take(2).Select(item => words[item.Index].Good).ToArray();
        string[] worse = moved.Where(item => !item.Reading.Better).Take(better.Length == 0 ? 2 : 1).Select(item => words[item.Index].Bad).ToArray();
        string text = (better.Length, worse.Length) switch
        {
            (0, 0) => "moved, but next to nothing changes",
            (0, _) => string.Join(" and ", worse),
            (_, 0) => string.Join(" and ", better),
            _ => $"{string.Join(" and ", better)}, but {worse[0]}"
        };
        return char.ToUpperInvariant(text[0]) + text[1..] + ".";
    }

    /// <summary>How a setup differs from the crew's: "suspension 2 softer, ride height +1".</summary>
    private static string Moves(CarSetup setup, CarSetup crew)
    {
        int wing = setup.FrontWing - crew.FrontWing;
        bool pair = wing != 0 && setup.RearWing - crew.RearWing == wing;
        string[] moves = CarSetup.Settings.Where(setting => setup[setting] != crew[setting] && !(pair && setting == SetupSetting.RearWing)).Select(setting =>
        {
            int clicks = setup[setting] - crew[setting];
            string name = pair && setting == SetupSetting.FrontWing ? "both wings" : CarSetupRules.NameOf(setting).ToLowerInvariant();
            return setting switch
            {
                SetupSetting.FrontWing or SetupSetting.RearWing => $"{name} {Math.Abs(clicks)} {(clicks > 0 ? "more" : "less")}",
                SetupSetting.Suspension => $"{name} {Math.Abs(clicks)} {(clicks > 0 ? "firmer" : "softer")}",
                _ => string.Create(Invariant, $"{name} {clicks:+0;-0}")
            };
        }).ToArray();
        return moves.Length == 0 ? "no room for it in the best ranges" : string.Join(", ", moves);
    }

    /// <summary>What moving a setting left and right is for.</summary>
    private static (string Left, string Right) Ways(SetupSetting setting) => setting switch
    {
        SetupSetting.FrontWing => ("faster straights", "grip, tyre life"),
        SetupSetting.RearWing => ("faster straights", "grip, rain"),
        SetupSetting.Suspension => ("soft: tyres, rain", "firm: fast turns"),
        SetupSetting.RideHeight => ("fast corners", "rain, slow turns"),
        SetupSetting.Gearing => ("slow corners", "top speed, fuel"),
        SetupSetting.BrakeBias => ("slow corners", "braking"),
        _ => ("saves tyres", "straights")
    };

    private static string What(SetupSetting setting) => setting switch
    {
        SetupSetting.FrontWing => "More wing gives grip in fast corners and spares the tyres, but costs straight-line speed.",
        SetupSetting.RearWing => "More wing gives grip, most of all in the rain, but costs straight-line speed.",
        SetupSetting.Suspension => "Firm suits fast corners. Soft spares the tyres and is steadier in the rain.",
        SetupSetting.RideHeight => "Low is quicker through fast corners. High copes with rain and slow turns.",
        SetupSetting.Gearing => "Long gears add top speed and save fuel. Short ones pull out of slow corners.",
        SetupSetting.BrakeBias => "Forward helps the car brake. Back helps it turn into slow corners.",
        _ => "High pressure is quicker on the straights. Low spares the tyres."
    };

    /// <summary>What goes with a setting, for the line under the car.</summary>
    private static string Hint(SetupSetting setting) => setting switch
    {
        SetupSetting.FrontWing or SetupSetting.RearWing => "Move both wings together: one out of step makes the car slide and wears its tyres.",
        SetupSetting.Suspension => "Ride height is learned in the same practice laps as the suspension.",
        SetupSetting.RideHeight => "Learned in the same practice laps as the suspension.",
        SetupSetting.Gearing => "More speed on the straights makes passing easier.",
        SetupSetting.BrakeBias => "Tyre pressure is learned in the same practice laps as the brake bias.",
        _ => "Learned in the same practice laps as the brake bias."
    };

    /// <summary>The pixels of the car a setting changes. No part of the car carries the tyres, so they are picked by shape.</summary>
    private static Func<int, int, bool> LitOn(SetupSetting setting) => setting switch
    {
        SetupSetting.FrontWing => (x, y) => CarSprite.IsPart(CarPart.FrontWing, x, y),
        SetupSetting.RearWing => (x, y) => CarSprite.IsPart(CarPart.RearWing, x, y),
        SetupSetting.Suspension => (x, y) => CarSprite.IsPart(CarPart.Suspension, x, y),
        SetupSetting.RideHeight => (x, y) => CarSprite.IsPart(CarPart.Floor, x, y),
        SetupSetting.Gearing => (x, y) => CarSprite.IsPart(CarPart.Gearbox, x, y),
        SetupSetting.BrakeBias => (x, y) => CarSprite.IsPart(CarPart.Brakes, x, y),
        _ => CarSprite.IsTyre
    };

    private static (string Text, Func<string, string> Ink) Sureness(Theme theme, CarSetupSheet sheet, SetupSetting setting) =>
        Knowledge(sheet, setting) switch
        {
            SetupKnowledge.Known => ("found", theme.Good),
            SetupKnowledge.Close => ("close", theme.Lit),
            _ => ("a guess", theme.Muted)
        };

    private static string RangeOf(CarSetupSheet sheet, SetupSetting setting) =>
        $"{CarSetupRules.ValueOf(setting, sheet.Range.Low[setting])} to {CarSetupRules.ValueOf(setting, sheet.Range.High[setting])}";

    private static SetupKnowledge Knowledge(CarSetupSheet sheet, SetupSetting setting) => At(sheet.Knowledge, setting);

    /// <summary>The item of a list kept in <see cref="CarSetup.Settings"/> order.</summary>
    private static T At<T>(IReadOnlyList<T> items, SetupSetting setting) => items[(int)setting];

    internal static CarSetupSheet? Other(SetupBench bench, SetupView view) =>
        bench.Cars.Count > 1 ? bench.Cars[(view.Car + 1) % bench.Cars.Count] : null;

    internal static string Surname(CarSetupSheet sheet) => sheet.DriverName.Split(' ')[^1];

    private static string Title(Theme theme, string title, string rest) => $"{theme.Header(title)} {theme.Muted(rest)}";

    private static string Dot(Theme theme) => theme.Ascii ? "-" : "·";

    private static string Percent(double share) => $"{(int)Math.Round(share * 100)}%";

    /// <summary>The list with its last <paramref name="blanks"/> empty lines left out.</summary>
    private static IReadOnlyList<string> Tighten(IReadOnlyList<string> lines, int blanks)
    {
        var kept = lines.ToList();
        for (int index = kept.Count - 1; index >= 0 && blanks > 0; index--)
        {
            if (kept[index].Length == 0)
            {
                kept.RemoveAt(index);
                blanks--;
            }
        }

        return kept;
    }

    private static IReadOnlyList<string> Fill(IReadOnlyList<string> lines, int height) =>
        lines.Concat(Enumerable.Repeat(string.Empty, Math.Max(0, height - lines.Count))).Take(Math.Max(0, height)).ToArray();
}
