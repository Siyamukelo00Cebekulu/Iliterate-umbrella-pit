using System.Globalization;
using System.Text.RegularExpressions;
using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Core;
using Spectre.Console;

namespace PaddockMaster.Cli.Screens;

/// <summary>
/// Builds the body lines (Spectre markup) of the Car &amp; parts screen and a
/// part's development tree. Each line fits <c>width</c> visible columns.
/// </summary>
public sealed partial class CarPartsRenderer
{
    private const int LeftWidth = 40;
    private readonly Theme _theme;

    public CarPartsRenderer(Theme theme)
    {
        _theme = theme;
    }

    private string Bar => _theme.Ascii ? "|" : "│";

    // ---- Car & parts (design board 02) ------------------------------------

    /// <summary>The keys of the action strip, in the order it lists them.</summary>
    public enum PartAction
    {
        Replace,
        StartProject,
        Detail
    }

    /// <summary>The main action for a part: replace it when worn, otherwise its upgrade tree.</summary>
    public static PartAction PrimaryAction(PartSnapshot part) =>
        part.Risk is "HIGH" or "med" ? PartAction.Replace
        : part.Building ? PartAction.Detail
        : PartAction.StartProject;

    public IReadOnlyList<string> CarParts(TeamSnapshot team, int selected, int width, int height = 0)
    {
        CarDevelopmentSnapshot development = team.Development!;
        CarSnapshot car = team.Car;
        selected = Math.Clamp(selected, 0, development.Parts.Count - 1);
        PartSnapshot chosen = development.Parts[selected];
        int rightWidth = Math.Max(10, width - LeftWidth - 3);

        // Rows the rest of the screen needs, so a taller terminal gets a bigger car.
        int fixedRows = 1 + development.Parts.Count + 1 + 1 + development.Slots + 1 + 1;
        int spare = height > 0 ? Math.Max(0, height - fixedRows) : 0;
        int spriteRows = Math.Clamp(CarSprite.RowsFor(rightWidth), 4, 4 + spare);

        string? next = development.NextCircuitCode;
        // Families that matter most at the next race; none outside a season.
        HashSet<CarFamily> key = next is null
            ? new HashSet<CarFamily>()
            : development.KeyAttributes.Select(CarAttributes.FamilyOf).ToHashSet();
        string marker = _theme.Ascii ? ">" : "▸";
        var right = new List<string>
        {
            PartTitle(chosen, rightWidth)
        };
        right.AddRange(CarSprite.XRay(chosen.Part, rightWidth, spriteRows, _theme));
        string keyNote = next is null ? string.Empty : $"{marker} key at {next}";
        right.Add(_theme.Muted("PERFORMANCE") + new string(' ', Math.Max(1, rightWidth - 11 - keyNote.Length)) + _theme.Muted(keyNote));
        right.Add(Family("POWER", car.Power, key.Contains(CarFamily.Power)));
        right.Add(Family("AERO", car.Aero, key.Contains(CarFamily.Aero)));
        right.Add(Family("CHASSIS", car.Chassis ?? 0, key.Contains(CarFamily.Chassis)));
        right.Add(Family("RELIAB", car.Reliability, key.Contains(CarFamily.Reliability)));

        var left = new List<string>
        {
            _theme.Muted(Pad("PART      SPEC CONDITION     LEFT  RISK", LeftWidth))
        };
        for (int index = 0; index < development.Parts.Count; index++)
        {
            left.Add(PartRow(development.Parts[index], index == selected));
        }

        var lines = new List<string>();
        string bar = _theme.Muted(Bar);
        for (int row = 0; row < Math.Max(left.Count, right.Count); row++)
        {
            string leftText = row < left.Count ? left[row] : new string(' ', LeftWidth);
            string rightText = row < right.Count ? right[row] : string.Empty;
            lines.Add($"{leftText} {bar} {rightText}");
        }

        char dash = _theme.Ascii ? '-' : '─';
        lines.Add(_theme.Muted(new string(dash, LeftWidth + 1) + (_theme.Ascii ? "+" : "┴") + new string(dash, Math.Max(0, width - LeftWidth - 2))));
        string slots = $"SLOTS {development.Projects.Count}/{development.Slots}";
        lines.Add(_theme.Muted("IN DEVELOPMENT") + new string(' ', Math.Max(1, width - 14 - slots.Length)) + _theme.Muted(slots));
        foreach (PartProjectSnapshot project in development.Projects)
        {
            lines.Add(ProjectRow(project, development.NextCircuit, width));
        }

        for (int free = development.Projects.Count; free < development.Slots; free++)
        {
            lines.Add(_theme.Muted("free slot   start a project to use it"));
        }

        lines.Add(_theme.Muted(new string(dash, width)));
        lines.Add(ActionStrip(chosen, development, width));
        return lines;
    }

    /// <summary>One line about the selected part for the status area.</summary>
    public static string PartAdvice(PartSnapshot part, string? nextCircuit = null)
    {
        string cost = Money(part.ReplaceCost);
        string at = nextCircuit is null ? "in the next race" : $"at {nextCircuit}";
        string left = part.RacesLeft == 1 ? "1 race left" : $"{part.RacesLeft} races left";
        return part.Risk switch
        {
            "HIGH" => $"{left} on the {part.Name.ToLowerInvariant()}: a failure {at} retires the car. ENTER replaces it for {cost}.",
            "med" => $"{part.Name} at {part.Condition}%, about {left}. ENTER replaces it for {cost}.",
            _ => part.Building
                ? $"{part.Name}: a new spec is being built. ENTER shows the tree."
                : $"{part.Name} at {part.Condition}%. ENTER opens its upgrade tree."
        };
    }

    private string PartTitle(PartSnapshot part, int width)
    {
        string left = part.RacesLeft == 1 ? "1 race left" : $"{part.RacesLeft} races left";
        string name = $"{part.Name.ToUpperInvariant()} {part.Spec}";
        string tail = Fit(left, Math.Max(0, width - name.Length - 3));
        return _theme.Header(name) + " · " + Condition(part.Condition, tail);
    }

    private string PartRow(PartSnapshot part, bool selected)
    {
        // "Name      SPEC CONDITION     LEFT  RISK"
        string name = $"{Pad(part.Name, 10)} {Pad(part.Spec, 3)} ";
        string bar = _theme.PercentBar(part.Condition, 10);
        string tail = $" {part.Condition,3}% {part.RacesLeft,3}  ";
        string risk = Pad(part.Risk, 4);
        string plain = name + bar + tail + risk;
        string padding = new string(' ', Math.Max(0, LeftWidth - plain.Length));
        if (selected)
        {
            return _theme.Selected(Pad(name, name.Length)) + Condition(part.Condition, bar) +
                Markup.Escape(tail) + Condition(part.Condition, risk == "HIGH" ? "HIGH" : risk) + padding;
        }

        return Markup.Escape(name) + Condition(part.Condition, bar) + Markup.Escape(tail) +
            (part.Risk == "low" ? _theme.Muted(risk) : Condition(part.Condition, risk)) + padding;
    }

    private string ProjectRow(PartProjectSnapshot project, string? nextCircuit, int width)
    {
        string ready = project.RacesRemaining == 1
            ? $"ready after {nextCircuit ?? "the next race"}"
            : $"ready in {project.RacesRemaining} races";
        string label = Pad($"{project.PartName} {project.Spec}", 15);
        int changesWidth = Math.Max(0, width - 15 - 1 - 10 - 2 - ready.Length - 1);
        int done = project.TotalRaces - project.RacesRemaining;
        return _theme.Header(Markup.Escape(label)) + " " + Changes(Fit(project.Changes, changesWidth), changesWidth) +
            _theme.Header(_theme.PercentBar(100 * done / Math.Max(1, project.TotalRaces), 10)) + "  " +
            Markup.Escape(ready) + " ";
    }

    /// <summary>"downforce +5 drag eff -2" with gains green and losses red, padded to <paramref name="width"/>.</summary>
    private string Changes(string text, int width)
    {
        var parts = new List<string>();
        foreach (Match change in ChangePattern().Matches(text))
        {
            string piece = change.Value.Trim();
            parts.Add(piece.Contains('+') ? _theme.Good(piece) : piece.Contains('-') ? _theme.Bad(piece) : Markup.Escape(piece));
        }

        string plain = string.Join(" ", ChangePattern().Matches(text).Select(change => change.Value.Trim()));
        return (parts.Count == 0 ? Markup.Escape(text) : string.Join(" ", parts)) +
            new string(' ', Math.Max(1, width - (parts.Count == 0 ? text.Length : plain.Length) + 1));
    }

    private string ActionStrip(PartSnapshot part, CarDevelopmentSnapshot development, int width)
    {
        PartAction primary = PrimaryAction(part);
        if (primary == PartAction.StartProject && development.Projects.Count >= development.Slots && development.Projects.Count > 0)
        {
            // No green bar for something that can't be done now: say when it can.
            int races = development.Projects.Min(project => project.RacesRemaining);
            string full = $" SLOTS FULL, NEXT FREE IN {races} RACE{(races == 1 ? string.Empty : "S")} ";
            return _theme.Warning(full) + "   " + Markup.Escape(Fit("Part detail (D)   Replace (R)   Back", Math.Max(0, width - full.Length - 3)));
        }

        string Label(PartAction action) => action switch
        {
            PartAction.Replace => $"REPLACE {part.Name.ToUpperInvariant()} · {Money(part.ReplaceCost)}",
            PartAction.StartProject => "START PROJECT",
            _ => "PART DETAIL"
        };
        string Plain(PartAction action) => action switch
        {
            PartAction.Replace => "Replace (R)",
            PartAction.StartProject => "Start project",
            _ => "Part detail (D)"
        };
        string arrow = _theme.Ascii ? ">" : "▶";
        string others = string.Join("   ", Enum.GetValues<PartAction>()
            .Where(action => action != primary && !(primary == PartAction.Detail && action == PartAction.StartProject))
            .Select(Plain)
            .Append("Back"));
        string first = $" {arrow} {Label(primary)} ";
        return _theme.Primary(first) + "   " + Markup.Escape(Fit(others, Math.Max(0, width - first.Length - 3)));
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
        string arrow = _theme.Ascii ? ">" : "▶";
        bool canStart = pick.Status == SpecStatus.Available && pick.BlockReason is null;
        lines.Add(canStart
            ? _theme.Primary($" {arrow} START {pick.Id} · {Money(pick.Cost)} ") + "   Other part (LEFT/RIGHT)   Back"
            : _theme.Muted("Other part (LEFT/RIGHT)   Back"));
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

    private string Family(string name, int value, bool key)
    {
        string marker = key ? (_theme.Ascii ? " >" : " ▸") : string.Empty;
        return $"{Pad(name, 8)}{value,2} {_theme.Header(_theme.PercentBar(value, 10))}{_theme.Header(marker)}";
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

    [GeneratedRegex(@"[A-Za-z][A-Za-z -]*? [+-]\d+%?|life \+\d+%")]
    private static partial Regex ChangePattern();
}
