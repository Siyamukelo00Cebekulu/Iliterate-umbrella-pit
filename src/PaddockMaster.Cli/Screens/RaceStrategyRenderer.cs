using System.Globalization;
using PaddockMaster.Cli.Help;
using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Core;
using Spectre.Console;

namespace PaddockMaster.Cli.Screens;

/// <summary>
/// Draws the race strategy screen from a <see cref="StrategyBoard"/>: both
/// cars side by side with the weather, tyres, rivals and the engineer on a big
/// terminal, one car at a time on a small one.
/// </summary>
public static class RaceStrategyRenderer
{
    private const int WideWidth = 150;
    private const int WideHeight = 46;
    private const int WideKeyRows = 3;
    private const int LeftWidth = 102;
    private const int MaximumWidth = 160;
    private const int LabelWidth = 15;

    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    /// <summary>The whole screen, exactly <paramref name="height"/> lines.</summary>
    /// <param name="practised">Whether practice was run, for the weekend's steps.</param>
    /// <param name="keys">Whether the keys and notes are at the foot; the tutorial's card has them instead.</param>
    public static IReadOnlyList<string> Build(
        Theme theme, StrategyBoard board, StrategyFocus focus, string note, bool practised, int width, int height, bool keys = true)
    {
        IReadOnlyList<string> lines = width >= WideWidth && height >= WideHeight - (keys ? 0 : WideKeyRows)
            ? Wide(theme, board, focus, note, practised, Math.Min(width, MaximumWidth), height, keys)
            : Compact(theme, board, focus, note, Math.Min(width, 120), height, keys);
        return lines.Concat(Enumerable.Repeat(string.Empty, Math.Max(0, height - lines.Count))).Take(height).ToArray();
    }

    // ---- The full board --------------------------------------------------------

    private static IReadOnlyList<string> Wide(
        Theme theme, StrategyBoard board, StrategyFocus focus, string note, bool practised, int width, int height, bool showKeys)
    {
        string mark = theme.Ascii ? "ok" : "✓";
        string Done(string step, bool done) => theme.Muted(done ? $"{step} {mark}" : step);
        var lines = new List<string>
        {
            " " + TextBlocks.Spread(
                $"{theme.Header("RACE STRATEGY")}  {theme.Header(Place(theme, board))}  {theme.Good("GRID SET")}  {Sky(theme, board)}",
                $"{Done("PRACTICE", practised)}  {Done("QUALIFYING", true)}  {Chip(theme, "STRATEGY", on: true)}  {theme.Muted("RACE")}",
                width - 2)
        };
        int right = width - LeftWidth - 3;
        int body = height - 1 - (showKeys ? WideKeyRows : 0);
        StrategyCar chosen = board.Cars[focus.Car];
        var left = new List<string>();
        left.AddRange(Box(theme, $"READY PLANS{Dot(theme)}TIMES FOR {Surname(chosen).ToUpperInvariant()}", ReadyPlans(theme, board, focus), LeftWidth));
        foreach (StrategyCar car in board.Cars)
        {
            left.AddRange(Box(theme, CarTitle(theme, car), CarPanel(theme, board, car, focus), LeftWidth, Focused(car, focus)));
        }

        left.AddRange(Box(theme, "BOTH CARS TOGETHER", Together(theme, board, LeftWidth - 4), LeftWidth));
        left.AddRange(Box(theme, "HOW TO READ THIS", Fill(HowTo(theme, LeftWidth - 4), body - left.Count - 2), LeftWidth));

        var side = new List<string>();
        side.AddRange(Box(theme, "CHANCE OF RAIN BY LAP", RainPanel(theme, board, right - 4, 5), right));
        side.AddRange(Box(theme, "TYRES AND STOPS", TyresPanel(theme, board, right - 4), right));
        side.AddRange(Box(theme, "WHAT RIVALS MAY DO", RivalsPanel(theme, board, right - 4), right));
        side.AddRange(Box(theme, "ENGINEER", Fill(Engineer(theme, board, right - 4, body - side.Count - 2), body - side.Count - 2), right));
        lines.AddRange(TextBlocks.Side(left.Take(body).ToArray(), side.Take(body).ToArray(), LeftWidth));
        if (!showKeys)
        {
            return lines;
        }

        string Key(string key, string what) => $"{theme.Header(key)} {theme.Muted(what)}";
        string keys = string.Join("   ", Key("TAB", "next choice"), Key(theme.Ascii ? "LEFT/RIGHT" : "◄ ►", "change"), Key("N", "no stop"),
            Key("A-D", "ready plan"), Key("1/2", "car"), Key("ESC", "back"));
        string enter = theme.Primary($" ENTER Lock in and go to the grid {theme.OwnCarMarker} ");
        lines.AddRange(TextBlocks.Box(theme, theme.Muted("KEYS"), new[]
        {
            TextBlocks.Spread(note.Length > 0 ? theme.Warning(TextBlocks.Fit(theme, note, width - 6 - TextBlocks.Visible(enter))) : keys, enter, width - 6)
        }, width - 2).Select(line => " " + line));
        return lines;
    }

    private static IReadOnlyList<string> ReadyPlans(Theme theme, StrategyBoard board, StrategyFocus focus)
    {
        const int Name = 23;
        const int Strip = 26;
        const int Time = 10;
        StrategyCar car = board.Cars[focus.Car];
        string Head(string text, int width) => theme.Muted(TextBlocks.Pad(text, width));
        var lines = new List<string>
        {
            Head("PLAN", Name) + Head("TYRES BY LAP, IF DRY", Strip + 2) +
                Head("IF DRY", Time) + Head("IF RAIN", Time) + Head("ON BALANCE", Time + 2) + Head("USE ON", 14),
            string.Empty
        };
        for (int index = 0; index < car.Ready.Count; index++)
        {
            ReadyPlan ready = car.Ready[index];
            StrategyEstimate estimate = ready.Estimate;
            lines.Add(
                theme.Header($"{(char)('A' + index)} ") + TextBlocks.PadMarkup(theme.Lit(Capital(StrategyChoices.Name(ready.Plan))), Name - 2) +
                TextBlocks.PadMarkup(StintStrip(theme, estimate.Dry, board.Laps, Strip), Strip + 2) +
                TextBlocks.PadMarkup(Loss(theme, estimate.DryLoss, estimate.RunsDry), Time) +
                TextBlocks.PadMarkup(Loss(theme, estimate.RainLoss, estimate.RunsDryInRain), Time) +
                TextBlocks.PadMarkup(Loss(theme, estimate.OnBalance, estimate.RunsDry), Time + 2) +
                string.Join(" ", board.Cars.Select(item => Chip(theme, $"Car {item.CarNumber}", StrategyChoices.Alike(item.Plan, ready.Plan)))));
            lines.Add(string.Empty);
        }

        string rain = car.Ready.All(ready => ready.Estimate.Rain.Any(stint => !RaceWeather.IsSlick(stint.Tyre)))
            ? "If it rains, all four box for rain tyres."
            : "Rain may come too late to box for it.";
        lines.Add(theme.Muted($"Time lost to the quickest plan. {rain} Balance: {board.Rain.Chance}% rain."));
        return lines;
    }

    private static IReadOnlyList<string> CarPanel(Theme theme, StrategyBoard board, StrategyCar car, StrategyFocus focus)
    {
        const int Controls = 50;
        const int Inner = LeftWidth - 4;
        int strip = Inner - Controls - 6 - 9;
        StrategyEstimate estimate = car.Estimate;
        string[] controls = Enum.GetValues<StrategyChoice>().Select(choice => Control(theme, board, car, choice, focus)).ToArray();
        string[] why = Why(board, car).SelectMany(line => HelpContent.Wrap(line, Inner - Controls)).ToArray();
        var right = new List<string>
        {
            theme.Muted(TextBlocks.Pad("LAP", 6) + LapScale(board.Laps, strip)),
            theme.Header(TextBlocks.Pad("DRY", 6)) + StintStrip(theme, estimate.Dry, board.Laps, strip) + "  " + Loss(theme, estimate.DryLoss, estimate.RunsDry),
            string.Empty,
            theme.Cool(TextBlocks.Pad("RAIN", 6)) + StintStrip(theme, estimate.Rain, board.Laps, strip) + "  " + Loss(theme, estimate.RainLoss, estimate.RunsDryInRain),
            string.Empty,
            $"{theme.Muted("TYRE LIFE USED")} {Life(theme, estimate)}   {theme.Muted("FUEL LEFT")} {FuelLeft(theme, estimate)}",
            $"{theme.Muted("ON BALANCE")} {Loss(theme, estimate.OnBalance, estimate.RunsDry)}"
        };
        right.AddRange(why.Take(2).Select(theme.Lit));
        return Enumerable.Range(0, 9)
            .Select(row => TextBlocks.PadMarkup(row % 2 == 0 ? controls[row / 2] : string.Empty, Controls) + (row < right.Count ? right[row] : string.Empty))
            .ToArray();
    }

    /// <summary>One choice: its name, then what it can be with the chosen one lit.</summary>
    private static string Control(Theme theme, StrategyBoard board, StrategyCar car, StrategyChoice choice, StrategyFocus focus)
    {
        CarStrategy plan = car.Plan;
        bool here = focus.Car == car.CarNumber - 1 && focus.Choice == choice;
        bool stops = plan.StopLap is not null;
        string TyreChips(TyreCompound chosen, bool on) => string.Join(" ", StrategyRules.Slicks.Select(tyre =>
            Chip(theme, tyre.ToString(), on && tyre == chosen, text => theme.TyreBlock(tyre, text), dim: !on)));
        (string label, string values) = choice switch
        {
            StrategyChoice.StartTyre => ("START TYRE", TyreChips(plan.StartTyre, on: true)),
            StrategyChoice.PlannedStop => ("PLANNED STOP", Chip(theme, "None", !stops) + " " + Chip(theme, "-", false) + " " +
                TextBlocks.PadMarkup(stops ? theme.Header($"L{plan.StopLap}") : theme.Muted("no stop"), 8) + Chip(theme, "+", false)),
            StrategyChoice.NextTyre => ("NEXT TYRE", TyreChips(plan.NextTyre, stops)),
            StrategyChoice.OpeningPace => ($"FIRST {StrategyRules.OpeningLaps} LAPS", string.Join(" ", StrategyRules.OpeningPaces.Select(pace =>
                Chip(theme, pace == PaceMode.Neutral ? "Standard" : pace.ToString(), pace == plan.OpeningPace)))),
            _ => ("IF RAIN, BOX", string.Join(" ", board.Rain.StopLaps.Select(lap =>
                Chip(theme, $"L{lap}", lap == plan.RainStopLap, text => theme.TyreBlock(TyreCompound.Wet, text)))))
        };
        string name = TextBlocks.Pad($"{(here ? theme.OwnCarMarker : " ")} {label}", LabelWidth);
        return (here ? theme.Header(name) : theme.Muted(name)) + " " + values;
    }

    /// <summary>A button: lit when it is the one chosen, in brackets where there is no colour.</summary>
    private static string Chip(Theme theme, string text, bool on, Func<string, string>? ink = null, bool dim = false) =>
        theme.NoColor ? Markup.Escape(on ? $"[{text}]" : $" {text} ")
            : on ? (ink ?? theme.Key)($" {text} ")
            : theme.Band($" {text} ", 51, 39, 15, dim ? "150,104,0" : "255,176,0");

    /// <summary>The stints of a plan as blocks in the tyres' colours, each with how many laps it does.</summary>
    internal static string StintStrip(Theme theme, IReadOnlyList<RacePlanStint> stints, int laps, int width)
    {
        int At(int lap) => (int)Math.Round((lap - 1) * width / (double)laps);
        return string.Concat(stints.Select((stint, index) =>
        {
            bool last = index == stints.Count - 1;
            int cells = Math.Max(1, (last ? width : At(stint.ToLap + 1)) - At(stint.FromLap));
            int block = last || cells < 2 ? cells : cells - 1;
            string label = $"{TyreLetter(stint.Tyre)}{stint.ToLap - stint.FromLap + 1}";
            label = label.Length <= block ? label : label[..1];
            string text = theme.NoColor
                ? label + new string('=', block - label.Length)
                : new string(' ', (block - label.Length) / 2) + label + new string(' ', block - label.Length - (block - label.Length) / 2);
            return theme.TyreBlock(stint.Tyre, text) + new string(' ', cells - block);
        }));
    }

    private static char TyreLetter(TyreCompound tyre) => tyre.ToString()[0];

    private static string LapScale(int laps, int width)
    {
        int step = laps <= 30 ? 5 : laps <= 60 ? 10 : 20;
        var row = Enumerable.Repeat(' ', width).ToArray();
        foreach (int lap in Enumerable.Range(0, laps / step + 1).Select(index => Math.Max(1, index * step)))
        {
            string text = lap.ToString(Invariant);
            int at = Math.Min((int)Math.Round((lap - 1) * width / (double)laps), width - text.Length);
            text.CopyTo(0, row, at, text.Length);
        }

        return new string(row);
    }

    private static IReadOnlyList<string> Together(Theme theme, StrategyBoard board, int inner)
    {
        (string head, Func<string, string> ink, string first, string second) = Both(theme, board);
        string button = theme.NoColor ? Markup.Escape("[E] Engineer's plan") : $"{theme.Key(" E ")}{theme.Band(" Engineer's plan ", 51, 39, 15, "255,176,0")}";
        return new[]
        {
            ink(head),
            TextBlocks.Spread(theme.Lit(TextBlocks.Fit(theme, first, inner - 1 - TextBlocks.Visible(button))), button, inner),
            theme.Muted(TextBlocks.Fit(theme, second, inner))
        };
    }

    /// <summary>What the two plans do for the team between them.</summary>
    private static (string Head, Func<string, string> Ink, string First, string Second) Both(Theme theme, StrategyBoard board)
    {
        if (board.Cars.Count < 2)
        {
            return ("One car to plan for.", theme.Lit, string.Empty, string.Empty);
        }

        StrategyCar one = board.Cars[0];
        StrategyCar two = board.Cars[1];
        if (one.Estimate.RunsDry || two.Estimate.RunsDry)
        {
            bool both = one.Estimate.RunsDry && two.Estimate.RunsDry;
            return (both ? "Neither car has the fuel for its plan." : $"{Surname(one.Estimate.RunsDry ? one : two)} does not have the fuel for this plan.", theme.Bad,
                "If it stays dry, the tank is empty before the flag.",
                "A stop fills it: plan one, or press E for the engineer's plan.");
        }

        if (StrategyChoices.Alike(one.Plan, two.Plan))
        {
            ReadyPlan dry = two.Ready.MinBy(item => item.Estimate.DryLoss)!;
            ReadyPlan wet = one.Ready.MinBy(item => item.Estimate.RainLoss)!;
            return ("Both cars are on the same plan.", theme.Header,
                "If the forecast is wrong, it is wrong for both of them.",
                StrategyChoices.Alike(dry.Plan, wet.Plan)
                    ? "The same plan is quickest in the dry and in the rain, so there is little to cover."
                    : $"To cover both, put {Surname(one)} on {StrategyChoices.Name(wet.Plan)}, and {Surname(two)} on {StrategyChoices.Name(dry.Plan)}.");
        }

        static int Better(double a, double b) => a < b - 0.05 ? 1 : b < a - 0.05 ? 2 : 0;
        int inDry = Better(one.Estimate.DryLoss, two.Estimate.DryLoss);
        int inRain = Better(one.Estimate.RainLoss, two.Estimate.RainLoss);
        string Who(int car) => Surname(car == 1 ? one : two);
        if (inDry != 0 && inRain != 0 && inDry != inRain)
        {
            return ("Your cars cover both outcomes.", theme.Good,
                $"{Who(inDry)} is better placed if it stays dry, {Who(inRain)} if it rains.",
                "One of them is sure to be on the slower plan.");
        }

        int better = inDry != 0 ? inDry : inRain;
        return better == 0
            ? ("Your cars are split, and neither plan costs time.", theme.Good, "The plans differ but finish level.", "A safety car or traffic would decide between them.")
            : ("Your cars are split, but one plan is slower either way.", theme.Bad,
                $"{Who(3 - better)} has the slower plan{(inDry != 0 && inRain != 0 ? " in the dry and in the rain" : inDry != 0 ? " in the dry, and gains nothing in the rain" : " in the rain, and gains nothing in the dry")}.",
                "Change it, or keep it only to gain from a safety car.");
    }

    private static IReadOnlyList<string> HowTo(Theme theme, int inner)
    {
        string Tyre(TyreCompound tyre, string name) => $"{theme.Tyre(tyre)} {theme.Lit(name)}";
        return new[]
        {
            $"{Tyre(TyreCompound.Soft, "soft")}  {Tyre(TyreCompound.Medium, "medium")}  {Tyre(TyreCompound.Hard, "hard")}  " +
                $"{Tyre(TyreCompound.Intermediate, "inters")}  {Tyre(TyreCompound.Wet, "wets")}{theme.Lit(". The number is how many laps the set does.")}",
            theme.Muted("These are model estimates. Traffic, safety cars and the real rain will move them."),
            theme.Muted(TextBlocks.Fit(theme, "The rain stop is only made if rain is there or due; after it, the engineer calls the tyres.", inner))
        };
    }

    // ---- The right column --------------------------------------------------------

    private static IReadOnlyList<string> RainPanel(Theme theme, StrategyBoard board, int inner, int rows)
    {
        RaceRainOutlook rain = board.Rain;
        var lines = RainChart(theme, rain, inner, rows).ToList();
        if (rain.LikelyFrom is int from)
        {
            lines.Add(theme.Lit("Likely from ") + theme.Cool($"L{from}") + theme.Lit($", heaviest near L{rain.PeakLap}."));
        }
        else
        {
            lines.Add(theme.Lit(rain.Chance < 25 ? "Rain is unlikely" : "Rain is possible") + theme.Lit($", most of all around L{rain.PeakLap}."));
        }

        lines.Add(theme.Muted(
            $"Confidence {rain.Confidence.ToString().ToLowerInvariant()}. Track {Number(rain.TrackTemperature, "0")}{(theme.Ascii ? "C" : "°C")} and dry now."));
        return lines;
    }

    /// <summary>A bar a lap, or a bar for a few laps when they do not fit.</summary>
    internal static IReadOnlyList<string> RainChart(Theme theme, RaceRainOutlook rain, int width, int rows)
    {
        const int Axis = 5;
        const string Eighths = " ▁▂▃▄▅▆▇█";
        int room = width - Axis;
        int laps = rain.ByLap.Count;
        int each = (laps + room - 1) / room;
        int[] bars = rain.ByLap.Chunk(each).Select(chunk => chunk.Max()).ToArray();
        int cell = Math.Clamp(room / bars.Length, 1, 3);
        var lines = new List<string>();
        for (int row = 0; row < rows; row++)
        {
            int percent = (rows - row) * 100 / rows;
            string label = row == 0 ? "100%" : row == rows / 2 ? " 50%" : row == rows - 1 ? "  0%" : "    ";
            bool guide = row == 0 || row == rows / 2;
            string line = theme.Muted(label + " ");
            foreach (int value in bars)
            {
                double filled = Math.Clamp(value / 100d * rows - (rows - 1 - row), 0, 1);
                int level = (int)Math.Round(filled * 8);
                Func<string, string> ink = value >= 50 ? theme.Look : value >= 30 ? theme.Cool : theme.Shadow;
                string bar = theme.Ascii ? filled >= 0.5 ? "#" : " " : Eighths[level].ToString();
                int solid = cell > 1 ? cell - 1 : 1;
                line += bar == " " && guide
                    ? theme.Shadow(new string(theme.Ascii ? '-' : '─', cell))
                    : ink(string.Concat(Enumerable.Repeat(bar, solid))) + new string(' ', cell - solid);
            }

            lines.Add(line);
        }

        var axis = Enumerable.Repeat(' ', width).ToArray();
        int step = laps <= 30 ? 5 : laps <= 60 ? 10 : 20;
        foreach (int lap in Enumerable.Range(0, laps / step + 1).Select(index => Math.Max(1, index * step)))
        {
            string text = lap.ToString(Invariant);
            text.CopyTo(0, axis, Math.Min(Axis + (lap - 1) / each * cell, width - text.Length), text.Length);
        }

        lines.Add(theme.Muted(new string(axis)));
        return lines;
    }

    private static IReadOnlyList<string> TyresPanel(Theme theme, StrategyBoard board, int inner)
    {
        int spare = Math.Clamp((inner - 39) / 3, 0, 3);
        int first = 8 + spare;
        int second = 10 + spare;
        int third = 13 + spare;
        string Head(string text, int width) => theme.Muted(TextBlocks.Pad(text, width));
        var lines = new List<string> { Head("TYRE", first) + Head("WHEN NEW", second) + Head("LOSES A LAP", third) + Head("LASTS", 7) };
        lines.AddRange(board.Tyres.Select(item => TextBlocks.PadMarkup(theme.OnTyre(item.Tyre, item.Tyre == TyreCompound.Intermediate ? "Inter" : item.Tyre.ToString()), first) +
            theme.Lit(TextBlocks.Pad(item.Tyre == TyreCompound.Intermediate ? "wet only" : $"{Number(item.PaceSeconds, "+0.0;-0.0;0.0")}s", second)) +
            theme.Lit(TextBlocks.Pad($"{Number(item.LossPerLap, "0.00")}s", third)) +
            theme.Lit($"{item.Laps} laps")));
        lines.Add(string.Empty);
        lines.Add($"{theme.Muted("PIT STOP")} {theme.Header($"{Number(board.StopSeconds, "0.0")}s")}  {theme.Muted("VSC")} {theme.Lit($"{Number(board.VirtualSafetyCarStopSeconds, "0.0")}s")}  {theme.Muted("SAFETY CAR")} {theme.Lit($"{Number(board.SafetyCarStopSeconds, "0.0")}s")}");
        lines.AddRange(HelpContent.Wrap("Every stop also fills the tank to 100 kg. The extra weight costs a few seconds more.", inner).Select(theme.Muted));
        return lines;
    }

    private static IReadOnlyList<string> RivalsPanel(Theme theme, StrategyBoard board, int inner)
    {
        const int Name = 10;
        const int Before = 4 + Name + 2;
        var lines = new List<string>();
        foreach (StrategyRival rival in board.Rivals)
        {
            IReadOnlyList<string> text = HelpContent.Wrap(RivalPlan(rival), inner - Before);
            string surname = LastName(rival.DriverName);
            bool shared = board.Rivals.Count(other => LastName(other.DriverName) == surname) > 1;
            string name = TextBlocks.Pad(TextBlocks.Fit(theme, shared ? $"{rival.DriverName[0]}. {surname}" : surname, Name - 1), Name);
            lines.Add(theme.Muted(TextBlocks.Pad($"P{rival.GridPosition}", 4)) + theme.Header(name) + theme.Tyre(rival.StartTyre) + " " + theme.Lit(text[0]));
            lines.AddRange(text.Skip(1).Take(1).Select(line => new string(' ', Before) + theme.Lit(line)));
        }

        lines.AddRange(HelpContent.Wrap("Our guess at their plans: see their tyres on the grid.", inner).Select(theme.Muted));
        return lines;
    }

    private static string RivalPlan(StrategyRival rival)
    {
        string stop = rival.StopLap is int lap ? $"Stops about L{lap} for {StrategyChoices.Tyres(rival.NextTyre!.Value)}." : "No dry stop.";
        string pace = rival.PaceSeconds >= 0.3 ? " Quicker than you." : rival.PaceSeconds <= -0.3 ? " Slower than you." : " Your pace.";
        string rain = rival.RainReactionLaps == 1 ? " Quick to change for rain." : rival.RainReactionLaps > 2 ? " Slow to change for rain." : string.Empty;
        return stop + pace + rain;
    }

    /// <summary>The engineer's advice; short of room, the last advice goes first and what is final always stays.</summary>
    private static IReadOnlyList<string> Engineer(Theme theme, StrategyBoard board, int inner, int rows = int.MaxValue)
    {
        var advised = new List<string[]>();
        string[] Wrapped(Func<string, string> ink, string text) => HelpContent.Wrap(text, inner).Select(ink).ToArray();
        void Say(Func<string, string> ink, string text) => advised.Add(Wrapped(ink, text));
        CarStrategy[] picks = board.Cars.Select(car => car.Ready[0].Plan).ToArray();
        if (picks.Length > 1 && StrategyChoices.Name(picks[0]) == StrategyChoices.Name(picks[1]))
        {
            Say(theme.Good, $"Start both on {Start(picks[0])}.");
        }
        else
        {
            foreach (StrategyCar car in board.Cars)
            {
                Say(theme.Good, $"{Surname(car)}: start on {Start(car.Ready[0].Plan)}.");
            }
        }

        foreach (string advice in Advice(board))
        {
            Say(theme.Lit, advice);
        }

        if (board.Cars[0].Ready.Skip(1).Any(plan => plan.Estimate.OnBalance < 1))
        {
            Say(theme.Muted, "Too close to call? Put one car on each.");
        }

        string[] final = new[] { string.Empty, theme.Header("YOU CAN STILL CHANGE IN THE RACE") }
            .Concat(Wrapped(theme.Lit, "Stops, tyres, pace, fuel mix and battery."))
            .Concat(Wrapped(theme.Bad, "Only the starting tyre is final."))
            .ToArray();
        while (advised.Count > 1 && advised.Sum(lines => lines.Length) + final.Length > rows)
        {
            advised.RemoveAt(advised.Count - 1);
        }

        return advised.SelectMany(lines => lines).Concat(final).ToArray();
    }

    private static string Start(CarStrategy plan) => StrategyChoices.Tyres(plan.StartTyre) +
        (plan.StopLap is int stop ? $" and stop on L{stop} for {StrategyChoices.Tyres(plan.NextTyre)}" : " and plan no stop");

    /// <summary>Why the engineer picks the plan: what rain, the other tyres and a stop would do to it.</summary>
    private static IEnumerable<string> Advice(StrategyBoard board)
    {
        StrategyCar car = board.Cars[0];
        ReadyPlan pick = car.Ready[0];
        string chance = board.Rain.LikelyFrom is not null ? "Rain is likely."
            : $"Rain is {(board.Rain.Chance < 25 ? "unlikely" : "possible")} ({board.Rain.Chance}%).";
        yield return $"{chance} If it comes, box on L{pick.Plan.RainStopLap}.";

        // Against the plan that wins the weather the pick is worse in.
        ReadyPlan dry = car.Ready.MinBy(plan => plan.Estimate.DryLoss)!;
        ReadyPlan rain = car.Ready.MinBy(plan => plan.Estimate.RainLoss)!;
        double inDry = pick.Estimate.DryLoss - dry.Estimate.DryLoss;
        double inRain = pick.Estimate.RainLoss - rain.Estimate.RainLoss;
        string Named(ReadyPlan plan) => $"Plan {(char)('A' + car.Ready.ToList().IndexOf(plan))} ({StrategyChoices.Name(plan.Plan)})";
        if (inDry < 0.05 && inRain < 0.05)
        {
            yield return "Nothing beats it, wet or dry.";
        }
        else if (inDry >= inRain)
        {
            yield return $"{Named(dry)} only wins if it stays dry, by about {Seconds(inDry)}.";
        }
        else
        {
            yield return $"{Named(rain)} only wins if it rains, by about {Seconds(inRain)}.";
        }

        double[] other = car.Ready.Where(plan => plan.Plan.StopLap is null != pick.Plan.StopLap is null).Select(plan => plan.Estimate.DryLoss).ToArray();
        if (other.Length > 0 && other.Min() - pick.Estimate.DryLoss >= 0.5)
        {
            string cost = Seconds(other.Min() - pick.Estimate.DryLoss);
            yield return pick.Plan.StopLap is null
                ? $"In the dry a planned stop is at least {cost} slower."
                : $"In the dry, running without a stop is {cost} slower.";
        }
    }

    // ---- The compact layout ------------------------------------------------------

    /// <summary>One car at a time, the ready plans above it; more panels as the terminal gets taller.</summary>
    private static IReadOnlyList<string> Compact(
        Theme theme, StrategyBoard board, StrategyFocus focus, string note, int width, int height, bool showKeys)
    {
        int wide = width - 1;
        int inner = wide - 4;
        StrategyCar car = board.Cars[focus.Car];
        var lines = new List<string>
        {
            " " + TextBlocks.Spread(theme.Header($"RACE STRATEGY{Dot(theme)}{Place(theme, board)}"), Sky(theme, board, brief: width < 100), wide - 2)
        };

        int name = 22;
        int strip = Math.Max(8, inner - name - 27);
        string Letter(int index, bool on)
        {
            char letter = (char)('A' + index);
            return theme.NoColor ? $"{letter}{(on ? '*' : ' ')}" : (on ? theme.Key(letter.ToString()) : theme.Header(letter.ToString())) + " ";
        }

        string Head(string text, int cells) => theme.Muted(TextBlocks.Pad(text, cells));
        var plans = new List<string>
        {
            Head("PLAN", name) + Head("TYRES IF DRY", strip + 1) + Head("IF DRY", 9) + Head("IF RAIN", 9) + Head("BALANCE", 8)
        };
        plans.AddRange(car.Ready.Select((ready, index) =>
            Letter(index, StrategyChoices.Alike(car.Plan, ready.Plan)) +
            theme.Lit(TextBlocks.Pad(TextBlocks.Fit(theme, Capital(StrategyChoices.Name(ready.Plan)), name - 3), name - 2)) +
            TextBlocks.PadMarkup(StintStrip(theme, ready.Estimate.Dry, board.Laps, strip), strip + 1) +
            TextBlocks.PadMarkup(Loss(theme, ready.Estimate.DryLoss, ready.Estimate.RunsDry), 9) +
            TextBlocks.PadMarkup(Loss(theme, ready.Estimate.RainLoss, ready.Estimate.RunsDryInRain), 9) +
            Loss(theme, ready.Estimate.OnBalance, ready.Estimate.RunsDry)));
        lines.AddRange(Box(theme, $"READY PLANS{Dot(theme)}TIME LOST TO THE QUICKEST", plans, wide));

        const int Controls = 45;
        StrategyEstimate estimate = car.Estimate;
        int bar = Math.Max(6, inner - Controls - 14);
        string[] results =
        {
            theme.Header(TextBlocks.Pad("DRY", 6)) + StintStrip(theme, estimate.Dry, board.Laps, bar) + " " + Loss(theme, estimate.DryLoss, estimate.RunsDry),
            theme.Cool(TextBlocks.Pad("RAIN", 6)) + StintStrip(theme, estimate.Rain, board.Laps, bar) + " " + Loss(theme, estimate.RainLoss, estimate.RunsDryInRain),
            $"{theme.Muted("TYRE LIFE USED")} {Life(theme, estimate)}",
            $"{theme.Muted("FUEL LEFT")} {FuelLeft(theme, estimate)}",
            $"{theme.Muted("ON BALANCE")} {Loss(theme, estimate.OnBalance, estimate.RunsDry)}"
        };
        var panel = Enum.GetValues<StrategyChoice>()
            .Select((choice, index) => TextBlocks.PadMarkup(Control(theme, board, car, choice, focus), Controls) + results[index])
            .Concat(Why(board, car).Append(string.Empty).Take(2).Select(line => theme.Lit(TextBlocks.Fit(theme, line, inner))))
            .ToList();
        lines.AddRange(Box(theme, CarTitle(theme, car) + (board.Cars.Count > 1 ? $"{Dot(theme)}{(focus.Car == 0 ? 2 : 1)} FOR THE OTHER CAR" : string.Empty), panel, wide, heavy: false));

        var extras = new IReadOnlyList<string>[]
        {
            Box(theme, "CHANCE OF RAIN BY LAP", RainStrip(theme, board, inner), wide),
            Box(theme, "ENGINEER", Engineer(theme, board, inner), wide),
            Box(theme, "BOTH CARS TOGETHER", Together(theme, board, inner), wide),
            Box(theme, "TYRES AND STOPS", TyresPanel(theme, board, inner), wide),
            Box(theme, "WHAT RIVALS MAY DO", RivalsPanel(theme, board, inner), wide)
        };
        (string head, Func<string, string> ink, _, _) = Both(theme, board);
        int footer = showKeys ? 2 : 0;
        bool together = height - footer - lines.Count - extras[0].Count >= 1;
        foreach (IReadOnlyList<string> extra in extras)
        {
            // The two-car line below stands in for its panel when there is no room.
            if (lines.Count + extra.Count + footer + 1 <= height)
            {
                lines.AddRange(extra);
                together &= !ReferenceEquals(extra, extras[2]);
            }
        }

        if (!showKeys)
        {
            return lines;
        }

        if (note.Length > 0)
        {
            lines.Add(" " + theme.Warning(TextBlocks.Fit(theme, note, wide - 2)));
        }
        else if (together)
        {
            lines.Add(" " + ink(TextBlocks.Fit(theme, head, wide - 2)));
        }

        string Key(string key, string what) => $"{theme.Header(key)} {theme.Muted(what)}";
        string arrows = theme.Ascii ? "< >" : "◄►";
        lines.Add(" " + string.Join("  ", Key("TAB", "next"), Key(arrows, "change"), Key("A-D", "plan"), Key("1/2", "car"), Key("N", "no stop"), Key("E", "engineer's"), Key("ESC", "back")));
        lines.Add(" " + theme.Primary($" ENTER Lock in and go to the grid {theme.OwnCarMarker} "));
        return lines;
    }

    /// <summary>The rain forecast on one line, a character a lap.</summary>
    private static IReadOnlyList<string> RainStrip(Theme theme, StrategyBoard board, int inner)
    {
        const string Levels = "▁▂▃▄▅▆▇█";
        const string AsciiLevels = ".:-=+*#@";
        int laps = board.Rain.ByLap.Count;
        int each = (laps + inner - 41) / (inner - 40);
        string bars = string.Concat(board.Rain.ByLap.Chunk(each).Select(chunk =>
        {
            int percent = chunk.Max();
            string bar = (theme.Ascii ? AsciiLevels : Levels)[Math.Min(7, percent * 8 / 100)].ToString();
            return percent >= 50 ? theme.Look(bar) : percent >= 30 ? theme.Cool(bar) : theme.Muted(bar);
        }));
        string text = board.Rain.LikelyFrom is not null
            ? $"heaviest around L{board.Rain.PeakLap} ({board.Rain.PeakPercent}%)"
            : $"{board.Rain.Chance}%, most around L{board.Rain.PeakLap}";
        return new[] { $"{theme.Muted("L1")} {bars} {theme.Muted($"L{laps}")}  {theme.Lit(text)}" };
    }

    // ---- Small pieces --------------------------------------------------------------

    private static IReadOnlyList<string> Box(Theme theme, string title, IReadOnlyList<string> body, int width, bool heavy = false) =>
        TextBlocks.Box(theme, heavy ? theme.Header(title) : theme.Muted(title), body, width, heavy);

    private static bool Focused(StrategyCar car, StrategyFocus focus) => car.CarNumber - 1 == focus.Car;

    private static IReadOnlyList<string> Fill(IReadOnlyList<string> lines, int height) => height <= 0
        ? Array.Empty<string>()
        : lines.Take(height).Concat(Enumerable.Repeat(string.Empty, Math.Max(0, height - lines.Count))).ToArray();

    private static string Dot(Theme theme) => theme.Ascii ? " | " : " · ";

    private static string Place(Theme theme, StrategyBoard board) => $"{board.Circuit.ToUpperInvariant()}{Dot(theme)}{board.Laps} LAPS";

    private static string CarTitle(Theme theme, StrategyCar car) =>
        $"CAR {car.CarNumber}{Dot(theme)}{Surname(car).ToUpperInvariant()}{Dot(theme)}STARTS P{car.GridPosition}";

    private static string Surname(StrategyCar car) => Markup.Escape(LastName(car.DriverName));

    private static string LastName(string name) => name[(name.LastIndexOf(' ') + 1)..];

    private static string Sky(Theme theme, StrategyBoard board, bool brief = false)
    {
        RaceRainOutlook rain = board.Rain;
        return rain.LikelyFrom is int from ? theme.Cool(brief ? $"DRY, RAIN FROM L{from}" : $"DRY, RAIN LIKELY FROM L{from}")
            : theme.Muted(rain.Chance < 25 ? "DRY, RAIN UNLIKELY" : "DRY, RAIN POSSIBLE");
    }

    private static string Loss(Theme theme, double seconds, bool runsDry) => runsDry
        ? theme.Bad("no fuel")
        : Math.Abs(seconds) < 0.05
        ? theme.Good("best")
        : (seconds < 0 ? (Func<string, string>)theme.Good : seconds < 5 ? theme.Lit : theme.Bad)($"{Number(seconds, "+0.0;-0.0")}s");

    private static string Life(Theme theme, StrategyEstimate estimate)
    {
        string text = $"{estimate.TyreLifePercent}%";
        return estimate.TyreLifePercent > 100 ? theme.Bad(text) : estimate.TyreLifePercent > 85 ? theme.Lit(text) : theme.Good(text);
    }

    private static string FuelLeft(Theme theme, StrategyEstimate estimate)
    {
        string text = $"{Number(Math.Max(0, estimate.FuelLeftKg), "0")} kg";
        return estimate.FuelLeftKg > 5 ? theme.Good(text) : theme.Bad(text);
    }

    /// <summary>The one or two things about a car's plan that matter most.</summary>
    private static IReadOnlyList<string> Why(StrategyBoard board, StrategyCar car)
    {
        CarStrategy plan = car.Plan;
        StrategyEstimate estimate = car.Estimate;
        var lines = new List<string>();
        if (estimate.RunsDry)
        {
            lines.Add(plan.StopLap is null
                ? $"The tank runs dry before the end: plan a stop{(estimate.ExtraStop is (int by, _, _) ? $" near L{by}" : string.Empty)}."
                : "The tank runs dry before the end: move the stop, or box twice.");
        }

        if (estimate.WornFromLap is int worn)
        {
            TyreCompound tyre = estimate.Dry.First(stint => stint.FromLap <= worn && worn <= stint.ToLap).Tyre;
            lines.Add($"{Capital(StrategyChoices.Tyres(tyre))} wear out by L{worn} if dry.");
        }

        if (!estimate.RunsDry && estimate.ExtraStop is (int lap, TyreCompound next, double gain))
        {
            lines.Add($"{(plan.StopLap is null ? "A" : "Another")} stop on L{lap} for {StrategyChoices.Tyres(next)} would be {Seconds(gain)} quicker.");
        }

        if (plan.OpeningPace == PaceMode.Push)
        {
            lines.Add("Pushing early uses up tyres.");
        }
        else if (plan.OpeningPace == PaceMode.Conserve)
        {
            lines.Add("Conserving early costs time.");
        }

        if (board.Rain.LikelyFrom is int from && plan.RainStopLap >= from && plan.RainStopLap != car.Ready[0].Plan.RainStopLap)
        {
            int soaked = plan.RainStopLap - from + 1;
            lines.Add($"L{plan.RainStopLap} is {(soaked == 1 ? "one wet lap" : $"{soaked} wet laps")} on slicks.");
        }

        if (plan.StopLap is int stop)
        {
            lines.Add($"The L{stop} stop costs {Number(board.StopSeconds, "0.0")}s and refills the tank.");
        }

        if (lines.Count == 0)
        {
            lines.Add(estimate.DryLoss < 0.05 && estimate.RainLoss < 0.05 ? "As quick as any, wet or dry."
                : estimate.DryLoss <= estimate.RainLoss ? $"Better if it stays dry. Loses {Seconds(estimate.RainLoss)} if it rains."
                : $"Better if it rains. Loses {Seconds(estimate.DryLoss)} if it stays dry.");
        }

        return lines.Take(2).ToArray();
    }

    private static string Capital(string text) => char.ToUpperInvariant(text[0]) + text[1..];

    private static string Seconds(double value) => $"{Number(value, value < 10 ? "0.0" : "0")}s";

    private static string Number(double value, string format) => value.ToString(format, Invariant);
}
