using System.Globalization;
using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Core;
using Spectre.Console;

namespace PaddockMaster.Cli.Screens;

/// <summary>
/// Builds the body lines (Spectre markup) of the Car &amp; parts screen and a
/// part's development tree. Each line fits <c>width</c> visible columns.
/// </summary>
public sealed class CarPartsRenderer
{
    private const int LeftWidth = 48;
    private readonly Theme _theme;

    public CarPartsRenderer(Theme theme)
    {
        _theme = theme;
    }

    private string Bar => _theme.Ascii ? "|" : "│";

    // ---- Car & parts -----------------------------------------------------

    public IReadOnlyList<string> CarParts(TeamSnapshot team, int selected, int width)
    {
        CarDevelopmentSnapshot development = team.Development!;
        CarSnapshot car = team.Car;
        var right = new List<string>
        {
            _theme.Muted("PERFORMANCE"),
            Family("POWER", car.Power),
            Family("AERO", car.Aero),
            Family("CHASSIS", car.Chassis ?? 0),
            Family("RELIAB", car.Reliability),
            string.Empty,
            _theme.Muted($"KEY AT {(development.NextCircuitCode ?? "TRACKS")}"),
        };
        foreach (CarAttribute attribute in development.KeyAttributes)
        {
            int value = car.Attributes?[attribute] ?? 0;
            right.Add($"{(_theme.Ascii ? ">" : "▸")} {Pad(CarDevelopmentView.ShortName(attribute), 12)}{value,3}");
        }

        var lines = new List<string>
        {
            _theme.Muted(" " + Pad("PART", 12) + " " + Pad("SPEC", 4) + " " + Pad("CONDITION", 16) + Pad("LIFE", 9) + "RISK") +
                $" {_theme.Muted(Bar)} " + right[0]
        };
        for (int index = 0; index < development.Parts.Count; index++)
        {
            PartSnapshot part = development.Parts[index];
            string life = part.RacesLeft == 1 ? "1 race" : $"{part.RacesLeft} races";
            string plain = $" {Pad(part.Name, 12)} {Pad(part.Spec, 4)} ";
            string bar = _theme.PercentBar(part.Condition, 10);
            string tail = $" {part.Condition,3}% {Pad(life, 8)} ";
            string risk = Pad(part.Risk, 4);
            string row;
            if (index == selected)
            {
                row = _theme.Selected((Pad(plain + bar + tail + risk, LeftWidth)));
            }
            else
            {
                row = Markup.Escape(plain) + Condition(part.Condition, bar) + Markup.Escape(tail) +
                    Condition(part.Condition, risk) + new string(' ', LeftWidth - (plain + bar + tail + risk).Length);
            }

            string side = index + 1 < right.Count ? right[index + 1] : string.Empty;
            lines.Add($"{row} {_theme.Muted(Bar)} {side}");
        }

        lines.Add(_theme.Muted(new string(_theme.Ascii ? '-' : '─', width)));
        string slots = $"SLOTS {development.Projects.Count}/{development.Slots}";
        lines.Add(_theme.Section("IN DEVELOPMENT") +
            new string(' ', Math.Max(1, width - 14 - slots.Length)) + _theme.Muted(slots));
        foreach (PartProjectSnapshot project in development.Projects)
        {
            int done = project.TotalRaces - project.RacesRemaining;
            string ready = project.RacesRemaining == 1
                ? "ready after next race"
                : $"ready in {project.RacesRemaining} races";
            string label = Fit($"{project.PartName} {project.Spec} {project.SpecName}", 26);
            string changes = Fit(project.Changes, width - 26 - 12 - ready.Length - 6);
            lines.Add(
                $"{_theme.Header((Pad(label, 26)))} {Markup.Escape(Pad(changes, width - 26 - 12 - ready.Length - 5))}" +
                $"{_theme.PercentBar(100 * done / Math.Max(1, project.TotalRaces), 10)}  {_theme.Good(ready)}");
        }

        for (int free = development.Projects.Count; free < development.Slots; free++)
        {
            lines.Add(_theme.Muted("free slot   pick a part and press ENTER to start a project"));
        }

        // The selected part in more detail.
        if (selected >= 0 && selected < development.Parts.Count)
        {
            PartSnapshot part = development.Parts[selected];
            PartSpec fitted = CarDevelopment.Spec(part.Part, part.Spec);
            string[] next = CarDevelopment.SpecsFor(part.Part)
                .Where(spec => spec.Parent == part.Spec)
                .Select(spec => $"{spec.Id} {spec.Name}")
                .ToArray();
            lines.Add(_theme.Muted(new string(_theme.Ascii ? '-' : '─', width)));
            string specName = fitted.Name.Length == 0 ? "original part" : fitted.Name;
            lines.Add(
                $"{_theme.Header(part.Name.ToUpperInvariant())} {Markup.Escape(part.Spec)} {_theme.Muted(specName)} · " +
                $"{part.Condition}% · ~{part.RacesLeft} {(part.RacesLeft == 1 ? "race" : "races")} left · " +
                $"new part {Markup.Escape(Money(part.ReplaceCost))}");
            lines.Add(
                $"{_theme.Muted("Next specs")}  " +
                (part.Building
                    ? _theme.Header("a new spec is being built")
                    : next.Length == 0
                        ? _theme.Muted("none: this is the top of the tree")
                        : Markup.Escape(Fit(string.Join(" · ", next), width - 12))));
        }

        return lines;
    }

    /// <summary>One line about the selected part for the status area.</summary>
    public static string PartAdvice(PartSnapshot part)
    {
        string cost = Money(part.ReplaceCost);
        return part.Risk switch
        {
            "HIGH" => $"{part.Name} is at {part.Condition}%: a failure is likely. R replaces it for {cost}.",
            "med" => $"{part.Name} at {part.Condition}%, about {part.RacesLeft} races left. R replaces it for {cost}.",
            _ => part.Building
                ? $"{part.Name}: a new spec is being built. ENTER shows the tree."
                : $"{part.Name} at {part.Condition}%. ENTER opens its upgrade tree."
        };
    }

    // ---- Development tree ---------------------------------------------

    public IReadOnlyList<string> Tree(PartTreeSnapshot tree, int selected, string? nextCode, int width)
    {
        string fittedName = tree.FittedName.Length == 0 ? tree.FittedSpec : $"{tree.FittedSpec} {tree.FittedName}";
        string prefix = $"FITTED  {tree.Name} {fittedName}   condition {tree.Condition}%   ";
        string vsBase = tree.FittedChanges == "no change" ? "the original part" : "vs v1: " + tree.FittedChanges;
        var lines = new List<string>
        {
            $"{_theme.Muted("FITTED")}  {_theme.Header(($"{tree.Name} {fittedName}"))}   " +
            $"{_theme.Muted("condition")} {tree.Condition}%   " +
            _theme.Muted(Fit(vsBase, width - prefix.Length)),
            string.Empty
        };

        SpecNodeSnapshot[] tier2 = tree.Specs.Where(spec => spec.Tier == 2).ToArray();
        int row = 0;
        for (int index = 0; index < tier2.Length; index++)
        {
            bool last = index == tier2.Length - 1;
            string glyph = _theme.Ascii
                ? (index == 0 ? "v1-+-" : last ? "   `-" : "   +-")
                : (index == 0 ? "v1─┬─" : last ? "   └─" : "   ├─");
            lines.Add(Node(tier2[index], Pad(glyph, 8), row++ == selected, width));
            foreach (SpecNodeSnapshot child in tree.Specs.Where(spec => spec.Parent == tier2[index].Id))
            {
                string childGlyph = _theme.Ascii
                    ? (last ? "     `-" : "   | `-")
                    : (last ? "     └─" : "   │ └─");
                lines.Add(Node(child, Pad(childGlyph, 8), row++ == selected, width));
            }
        }

        lines.Add(string.Empty);
        SpecNodeSnapshot pick = Ordered(tree)[Math.Clamp(selected, 0, tree.Specs.Count - 1)];
        string title = $" {pick.Id} {pick.Name} ";
        lines.Add(_theme.Muted(_theme.Ascii ? "--" : "──") + _theme.Header((title)) +
            _theme.Muted(new string(_theme.Ascii ? '-' : '─', Math.Max(0, width - title.Length - 2))));
        lines.Add($"{_theme.Muted("Changes ")} {Markup.Escape(Fit(pick.Changes, width - 9))}");
        lines.Add($"{_theme.Muted("Summary ")} {Markup.Escape(Fit(pick.Summary, width - 9))}");
        foreach (string effectLine in LapEffects(pick.LapEffects, nextCode, width))
        {
            lines.Add(effectLine);
        }

        lines.Add(
            $"{_theme.Muted("Build   ")} {pick.BuildRaces} {(pick.BuildRaces == 1 ? "race" : "races")} · " +
            $"success {pick.SuccessChance}% · {Markup.Escape(Money(pick.Cost))} · " +
            Markup.Escape($"{tree.Facility} level {tree.FacilityLevel}"));
        lines.Add(_theme.Muted("         A failed build refunds half. Facilities and staff raise the odds."));
        return lines;
    }

    /// <summary>The specs in the order the tree lists them (and the selection moves).</summary>
    public static IReadOnlyList<SpecNodeSnapshot> Ordered(PartTreeSnapshot tree)
    {
        var ordered = new List<SpecNodeSnapshot>();
        foreach (SpecNodeSnapshot parent in tree.Specs.Where(spec => spec.Tier == 2))
        {
            ordered.Add(parent);
            ordered.AddRange(tree.Specs.Where(spec => spec.Parent == parent.Id));
        }

        return ordered;
    }

    public static string Money(int amount)
    {
        string symbol = NumberFormatInfo.CurrentInfo.CurrencySymbol;
        string value = amount >= 1_000_000
            ? (amount / 1_000_000d).ToString("0.0#", CultureInfo.CurrentCulture) + "M"
            : amount >= 1_000
                ? (amount / 1_000).ToString(CultureInfo.CurrentCulture) + "k"
                : amount.ToString(CultureInfo.CurrentCulture);
        return $"{symbol} {value}";
    }

    private string Node(SpecNodeSnapshot spec, string glyph, bool selected, int width)
    {
        string status = spec.Status switch
        {
            SpecStatus.Fitted => "FITTED",
            SpecStatus.Built => "built",
            SpecStatus.Building => "BUILDING",
            SpecStatus.Available => spec.BlockReason is null ? "ready" : "busy",
            SpecStatus.Locked => "locked",
            _ => "closed"
        };
        string label = Pad($"{spec.Id} {spec.Name}", 20);
        string cost = Pad(Money(spec.Cost), 8);
        string races = $"{spec.BuildRaces}r";
        // glyph label _changes_ cost _races__status(8)
        int changesWidth = width - glyph.Length - label.Length - 1 - 1 - cost.Length - 1 - races.Length - 2 - 8;
        string shown = spec.Status switch
        {
            SpecStatus.Fitted => "on the car",
            SpecStatus.Built => "built: part of the fitted spec",
            _ => spec.Changes
        };
        string changes = Pad(Fit(shown, changesWidth), changesWidth);
        string plain = $"{glyph}{label} {changes} {cost} {races}  {Pad(status, 8)}";
        if (selected)
        {
            return _theme.Selected((Pad(plain, width)));
        }

        string body = $"{label} {changes} {cost} {races}  ";
        string statusText = Pad(status, 8);
        return _theme.Muted(glyph) + spec.Status switch
        {
            SpecStatus.Fitted or SpecStatus.Built => _theme.Good(body + statusText),
            SpecStatus.Building => Markup.Escape(body) + _theme.Header(statusText),
            SpecStatus.Available => _theme.Header(body) + (spec.BlockReason is null ? _theme.Good(statusText) : _theme.Muted(statusText)),
            _ => _theme.Muted(body + statusText)
        };
    }

    private IEnumerable<string> LapEffects(IReadOnlyList<CircuitLapEffect> effects, string? nextCode, int width)
    {
        string label = _theme.Muted("Lap time ");
        var cells = effects.Select(effect =>
        {
            string text = FormattableString.Invariant($"{effect.Code} {effect.Seconds:+0.00;-0.00;0.00}s");
            string styled = effect.Seconds < -0.005 ? _theme.Good(text)
                : effect.Seconds > 0.005 ? _theme.Bad(text)
                : _theme.Muted(text);
            return effect.Code == nextCode ? $"[underline]{styled}[/]" : styled;
        }).ToArray();
        int perLine = Math.Max(1, (width - 9) / 13);
        for (int start = 0; start < cells.Length; start += perLine)
        {
            yield return (start == 0 ? label : new string(' ', 9)) +
                string.Join("  ", cells.Skip(start).Take(perLine));
        }
    }

    private string Family(string name, int value)
    {
        return $"{Pad(name, 8)}{value,2} {_theme.Header(_theme.PercentBar(value, 10))}";
    }

    private string Condition(int condition, string text)
    {
        return condition >= 50 ? _theme.Good(text)
            : condition >= 25 ? _theme.Warning(text)
            : _theme.Bad(text);
    }

    private static string Pad(string text, int width) =>
        text.Length >= width ? text[..width] : text.PadRight(width);

    private string Fit(string text, int width)
    {
        if (width <= 0)
        {
            return string.Empty;
        }

        return text.Length <= width ? text : text[..Math.Max(0, width - 1)] + (_theme.Ascii ? "." : "…");
    }
}
