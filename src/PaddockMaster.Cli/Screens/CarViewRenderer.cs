using System.Globalization;
using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Core;
using Spectre.Console;

namespace PaddockMaster.Cli.Screens;

/// <summary>
/// The CAR tab of the team view (design board 14): the car's profile against
/// the field, the tracks it suits and the upgrades staff and drivers ask for.
/// Each line fits <c>width</c> visible columns.
/// </summary>
public sealed class CarViewRenderer
{
    private const int LeftWidth = 41;

    /// <summary>Rows above the suggestions: profile and tracks, plus the separator under them.</summary>
    private const int TopRows = 12;

    private readonly Theme _theme;

    public CarViewRenderer(Theme theme)
    {
        _theme = theme;
    }

    public static string Hints => "LEFT/RIGHT tab  UP/DOWN pick  ENTER develop  P parts  ESC back";

    public IReadOnlyList<string> Body(CarProfileSnapshot profile, string? nextCircuit, int selected, int width, int rows)
    {
        int rightWidth = Math.Max(10, width - LeftWidth - 3);
        List<string> left = Profile(profile);
        List<string> right = Tracks(profile, rightWidth);
        var lines = new List<string>();
        string bar = _theme.Muted(_theme.Ascii ? "|" : "│");
        for (int row = 0; row < Math.Max(left.Count, right.Count); row++)
        {
            string leftText = row < left.Count ? left[row] : new string(' ', LeftWidth);
            lines.Add($"{leftText} {bar} {(row < right.Count ? right[row] : string.Empty)}");
        }

        lines.Add(SuggestionRule(width));
        IReadOnlyList<UpgradeSuggestionSnapshot> suggestions = profile.Suggestions;
        if (suggestions.Count == 0)
        {
            lines.Add(_theme.Muted("Nothing to suggest: every part is building or at the top of its tree."));
            return lines;
        }

        // Show a window of suggestions that keeps the selected one in view.
        int visible = Math.Max(1, rows > 0 ? rows - lines.Count : suggestions.Count);
        selected = Math.Clamp(selected, 0, suggestions.Count - 1);
        int first = Math.Clamp(selected - visible + 1, 0, Math.Max(0, suggestions.Count - visible));
        foreach ((UpgradeSuggestionSnapshot suggestion, int index) in suggestions
            .Select((suggestion, index) => (suggestion, index))
            .Skip(first)
            .Take(visible))
        {
            lines.Add(SuggestionRow(suggestion, index == selected, nextCircuit, width));
        }

        return lines;
    }

    /// <summary>The status line for the selected suggestion.</summary>
    public static string? Advice(CarProfileSnapshot profile, int selected)
    {
        if (profile.Suggestions.Count == 0)
        {
            return profile.UrgentParts.Count > 0
                ? $"The {profile.UrgentParts[0].Name.ToLowerInvariant()} has {RacesLeft(profile.UrgentParts[0].RacesLeft)}. P opens Car & parts."
                : "P opens Car & parts.";
        }

        UpgradeSuggestionSnapshot pick = profile.Suggestions[Math.Clamp(selected, 0, profile.Suggestions.Count - 1)];
        string spec = $"{pick.PartName} {pick.SpecId}";
        string terms = $"{CarPartsRenderer.Money(pick.Cost)}, {Races(pick.BuildRaces)}";
        if (pick.Building)
        {
            return $"{spec} is being built: ready in {Races(pick.ReadyInRaces ?? 1)}.";
        }

        string[] askers = profile.Suggestions
            .Where(other => other.Part == pick.Part && other.SpecId == pick.SpecId)
            .Select(other => Surname(other.Person))
            .Distinct()
            .ToArray();
        if (askers.Length > 1)
        {
            string names = string.Join(", ", askers[..^1]) + " and " + askers[^1];
            return $"{names} {(askers.Length == 2 ? "both" : "all")} ask for {spec}: {terms}.";
        }

        return pick.BlockReason ??
            FormattableString.Invariant(
                $"{spec}: {AreaShort(pick.Area)} +{pick.AreaGain}, about {pick.LapGainSeconds:0.00}s a lap. ENTER develops it: {terms}.");
    }

    // ---- Profile ---------------------------------------------------------

    private List<string> Profile(CarProfileSnapshot profile)
    {
        var lines = new List<string>
        {
            _theme.Header(Pad($"CAR PROFILE · {profile.CarName}", 26)) + _theme.Muted(Pad("vs avg rank", LeftWidth - 26))
        };
        foreach (CarAreaSnapshot area in profile.Areas)
        {
            string delta = area.VersusAverage.ToString("+0;-0;0", CultureInfo.InvariantCulture).PadLeft(3);
            string styledDelta = area.VersusAverage >= CarProfile.Margin ? _theme.Good(delta)
                : area.VersusAverage <= -CarProfile.Margin ? _theme.Bad(delta)
                : _theme.Muted(delta);
            string plain = $"{Pad(AreaName(area.Area), 13)}{new string(' ', 10)} {area.Value,2}  {delta}    {Ordinal(area.Rank),-4}";
            lines.Add(
                Markup.Escape(Pad(AreaName(area.Area), 13)) +
                _theme.Header(_theme.PercentBar(area.Value, 10)) +
                Markup.Escape($" {area.Value,2}  ") + styledDelta +
                Markup.Escape($"    {Ordinal(area.Rank),-4}") +
                new string(' ', Math.Max(0, LeftWidth - plain.Length)));
        }

        lines.Add(Labelled(_theme.Good("STRONG"), profile.Strong.Count == 0 ? "nothing stands out" : string.Join(", ", profile.Strong.Select(AreaShort))));
        lines.Add(Labelled(_theme.Bad("WEAK  "), profile.Weak.Count == 0 ? "no clear weakness" : string.Join(", ", profile.Weak.Select(AreaShort))));
        string[] needs = profile.Weak.Select(Need)
            .Concat(profile.UrgentParts.Select(part => $"a {part.Name.ToLowerInvariant()}: {RacesLeft(part.RacesLeft)}"))
            .ToArray();
        string needText = needs.Length == 0 ? "nothing urgent" : string.Join(", ", needs);
        IReadOnlyList<string> wrapped = Wrap(needText, LeftWidth - 8, 2);
        lines.Add(Labelled(_theme.Header("NEEDS "), wrapped[0]));
        lines.Add(Labelled(new string(' ', 6), wrapped.Count > 1 ? wrapped[1] : string.Empty));
        return lines;
    }

    private string Labelled(string label, string text) =>
        label + "  " + Markup.Escape(Pad(text, LeftWidth - 8));

    // ---- Tracks ----------------------------------------------------------

    private List<string> Tracks(CarProfileSnapshot profile, int width)
    {
        const string title = "BEST TRACKS FOR THIS CAR";
        var lines = new List<string>
        {
            _theme.Header(title) + new string(' ', Math.Max(1, width - title.Length - 3)) + _theme.Muted("fit")
        };
        int count = profile.Circuits.Count;
        for (int index = 0; index < count; index++)
        {
            CircuitFitSnapshot circuit = profile.Circuits[index];
            string bar = _theme.PercentBar(circuit.Fit, 10);
            string styledBar = index < count / 3 ? _theme.Good(bar)
                : index >= count - count / 3 ? _theme.Bad(bar)
                : _theme.Header(bar);
            string round = circuit.Round >= 10 ? $"Rd{circuit.Round}" : $"Rd {circuit.Round}";
            string note = circuit.IsNext ? $"{round} · now"
                : circuit.BestFinish is int finish ? $"{round} · P{finish}"
                : $"{round} · {DemandWord(circuit.Demand)}";
            string code = Pad(circuit.Code, 3);
            string fitted = Fit(note, Math.Max(0, width - 19));
            lines.Add(
                (circuit.IsNext ? _theme.Header(code) : Markup.Escape(code)) + " " + styledBar +
                Markup.Escape($" {circuit.Fit,3} ") +
                (circuit.IsNext ? _theme.Good(fitted) : _theme.Muted(fitted)));
        }

        return lines;
    }

    // ---- Suggestions -----------------------------------------------------

    private string SuggestionRule(int width)
    {
        char dash = _theme.Ascii ? '-' : '─';
        string title = " SUGGESTED UPGRADES · staff and drivers ";
        char[] line = (dash + title + new string(dash, Math.Max(0, width - title.Length - 1))).ToCharArray();
        int junction = LeftWidth + 1;
        if (junction < line.Length && line[junction] == dash)
        {
            line[junction] = _theme.Ascii ? '+' : '┴';
        }

        string text = new(line);
        return _theme.Muted(text[..1]) + _theme.Header(title) + _theme.Muted(text[(1 + title.Length)..]);
    }

    private string SuggestionRow(UpgradeSuggestionSnapshot suggestion, bool selected, string? nextCircuit, int width)
    {
        string marker = selected ? (_theme.Ascii ? "> " : "▸ ") : "  ";
        string who = Pad(Fit($"{Surname(suggestion.Person)} · {RoleLabel(suggestion)}", 15), 16);
        string spec = Pad($"{suggestion.PartName} {suggestion.SpecId}", 15);
        string effect = $"{AreaShort(suggestion.Area)} +{suggestion.AreaGain}";
        int reasonWidth = Math.Max(0, width - marker.Length - who.Length - spec.Length - 15);
        string reason = Pad(Fit(Reason(suggestion, nextCircuit), reasonWidth - 1), reasonWidth);
        string effectText = Pad(effect, 15);
        if (selected)
        {
            return _theme.Selected(marker + who + spec + reason + effectText);
        }

        return Markup.Escape(marker) + _theme.Header(who) + Markup.Escape(spec) +
            _theme.Muted(reason) + _theme.Good(effectText);
    }

    private static string Reason(UpgradeSuggestionSnapshot suggestion, string? nextCircuit)
    {
        if (suggestion.Building)
        {
            return suggestion.ReadyInRaces == 1
                ? $"Building now, ready after {nextCircuit ?? "the next race"}"
                : $"Building now, ready in {Races(suggestion.ReadyInRaces ?? 1)}";
        }

        if (suggestion.DriverNumber is not null)
        {
            return suggestion.Area switch
            {
                CarArea.Straights => "\"Passed on every straight\"",
                CarArea.FastCorners => "\"No grip in quick corners\"",
                CarArea.SlowCorners => "\"No front end in hairpins\"",
                CarArea.Braking => "\"Locking up into hairpins\"",
                CarArea.TyreCare => "\"Rears gone after ten laps\"",
                _ => "\"Don't trust it to finish\""
            };
        }

        return suggestion.AreaDeficitSeconds >= 0.005
            ? FormattableString.Invariant($"{AreaPhrase(suggestion.Area)} cost {suggestion.AreaDeficitSeconds:0.00}s a lap")
            : FormattableString.Invariant($"Worth {suggestion.LapGainSeconds:0.00}s a lap");
    }

    // ---- Words -----------------------------------------------------------

    public static string AreaName(CarArea area) => area switch
    {
        CarArea.Straights => "Straights",
        CarArea.FastCorners => "Fast corners",
        CarArea.SlowCorners => "Slow corners",
        CarArea.Braking => "Braking",
        CarArea.TyreCare => "Tyre care",
        _ => "Reliability"
    };

    public static string AreaShort(CarArea area) => AreaName(area).ToLowerInvariant();

    private static string AreaPhrase(CarArea area) => area switch
    {
        CarArea.Straights => "Straights",
        CarArea.FastCorners => "Fast turns",
        CarArea.SlowCorners => "Slow turns",
        _ => "Braking"
    };

    private static string Need(CarArea area) => area switch
    {
        CarArea.Straights => "top speed",
        CarArea.FastCorners => "high-speed grip",
        CarArea.SlowCorners => "front-end grip",
        CarArea.Braking => "stronger brakes",
        CarArea.TyreCare => "kinder tyres",
        _ => "reliability"
    };

    internal static string DemandWord(CarArea? demand) => demand switch
    {
        CarArea.Straights => "power",
        CarArea.FastCorners => "fast",
        CarArea.SlowCorners => "slow",
        CarArea.Braking => "brakes",
        CarArea.TyreCare => "tyres",
        CarArea.Reliability => "heat",
        _ => "mixed"
    };

    private static string RoleLabel(UpgradeSuggestionSnapshot suggestion) =>
        suggestion.DriverNumber is int number ? $"#{number}" : suggestion.StaffRole switch
        {
            StaffRules.TechnicalDirector => "TD",
            StaffRules.ChiefAerodynamicist => "aero",
            StaffRules.VehicleDynamics => "dyn",
            StaffRules.Powertrain => "PU",
            _ => "staff"
        };

    private static string Surname(string name)
    {
        string[] words = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        // "Driver 12" style names keep both words.
        return words.Length > 1 && !int.TryParse(words[^1], out _) ? words[^1] : name;
    }

    private static string Ordinal(int rank) => rank switch
    {
        1 => "1st",
        2 => "2nd",
        3 => "3rd",
        _ => $"{rank}th"
    };

    private static string Races(int races) => races == 1 ? "1 race" : $"{races} races";

    private static string RacesLeft(int races) => races == 1 ? "1 race left" : $"{races} races left";

    private static IReadOnlyList<string> Wrap(string text, int width, int maxLines)
    {
        var lines = new List<string>();
        string current = string.Empty;
        foreach (string word in text.Split(' '))
        {
            string candidate = current.Length == 0 ? word : current + " " + word;
            if (candidate.Length > width && current.Length > 0)
            {
                lines.Add(current);
                current = word;
            }
            else
            {
                current = candidate;
            }
        }

        lines.Add(current);
        if (lines.Count > maxLines)
        {
            lines = lines.Take(maxLines).ToList();
            lines[^1] = lines[^1].Length >= width ? lines[^1][..(width - 1)] + "…" : lines[^1] + "…";
        }

        return lines;
    }

    private static string Pad(string text, int width) =>
        width <= 0 ? string.Empty : text.Length >= width ? text[..width] : text.PadRight(width);

    private string Fit(string text, int width)
    {
        if (width <= 0)
        {
            return string.Empty;
        }

        return text.Length <= width ? text : text[..Math.Max(0, width - 1)] + (_theme.Ascii ? "." : "…");
    }
}
