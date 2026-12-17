using PaddockMaster.Cli.Title;
using PaddockMaster.Core;
using Spectre.Console;

namespace PaddockMaster.Cli.RaceDisplay;

public sealed class Theme
{
    public Theme(bool noColor = false, bool ascii = false)
    {
        NoColor = noColor;
        Ascii = ascii;
    }

    public bool NoColor { get; }

    public bool Ascii { get; }

    public BoxBorder Border => Ascii ? BoxBorder.Ascii : BoxBorder.Rounded;

    /// <summary>The double-line frame drawn around whole screens.</summary>
    public BoxBorder FrameBorder => Ascii ? BoxBorder.Ascii : BoxBorder.Double;

    public TableBorder TableBorder => Ascii ? TableBorder.Ascii : TableBorder.Rounded;

    /// <summary>Dim amber for panel and table borders; terminal default without colour.</summary>
    public Color BorderColor => NoColor ? Color.Default : RetroPalette.AmberDim;

    public string Header(string text)
    {
        return StyleText("bold rgb(255,214,128)", text);
    }

    /// <summary>A highlighted menu row: black on an amber bar.</summary>
    public string Selected(string text)
    {
        return StyleText("black on rgb(255,176,0)", text);
    }

    public string Good(string text) => StyleText("green", text);

    /// <summary>The main next action: black on a green bar.</summary>
    public string Primary(string text) => StyleText("black on green", text);

    public string Warning(string text) => StyleText("yellow", text);

    public string Bad(string text) => StyleText("red", text);

    public string Section(string text)
    {
        return StyleText("bold", text);
    }

    /// <summary>Bright amber: the part lit up in the car x-ray.</summary>
    public string Lit(string text) => StyleText("rgb(255,176,0)", text);

    /// <summary>Dark amber: the car's outline in the x-ray.</summary>
    public string Shadow(string text) => StyleText("rgb(122,80,0)", text);

    /// <summary>Where to look: a panel or screen the tutorial points at.</summary>
    public string Look(string text) => StyleText("bold rgb(90,200,255)", text);

    /// <summary>The tutorial card's heading: black on the same light blue, so it catches the eye.</summary>
    public string TutorialHeading(string text) => StyleText("bold black on rgb(90,200,255)", text);

    /// <summary>What to press or type: a key or command, shown like a keycap.</summary>
    public string Key(string text) => StyleText("bold black on rgb(255,176,0)", text);

    public string Muted(string text)
    {
        return StyleText("dim", text);
    }

    public string OwnCarMarker => Ascii ? ">" : "►";

    public string Tyre(TyreCompound? compound)
    {
        if (compound is null)
        {
            return "--";
        }

        string letter = compound.Value switch
        {
            TyreCompound.Soft => "S",
            TyreCompound.Medium => "M",
            TyreCompound.Hard => "H",
            TyreCompound.Intermediate => "I",
            TyreCompound.Wet => "W",
            _ => throw new ArgumentOutOfRangeException(nameof(compound), compound, null)
        };
        if (NoColor)
        {
            return letter;
        }

        string color = compound.Value switch
        {
            TyreCompound.Soft => "red",
            TyreCompound.Medium => "yellow",
            TyreCompound.Hard => "white",
            TyreCompound.Intermediate => "green",
            TyreCompound.Wet => "blue",
            _ => throw new ArgumentOutOfRangeException(nameof(compound), compound, null)
        };
        return $"[{color}]{letter}[/]";
    }

    public string Wetness(TrackWetness? wetness)
    {
        return wetness switch
        {
            TrackWetness.Dry => "DRY",
            TrackWetness.Damp => "DAMP",
            TrackWetness.Wet => "WET",
            _ => "--"
        };
    }

    public string Estimate(EstimatedValueView? estimate)
    {
        if (estimate is null || string.IsNullOrWhiteSpace(estimate.Value))
        {
            return "--";
        }

        string value = Spectre.Console.Markup.Escape(estimate.Value);
        if (estimate.IsExact)
        {
            return NoColor ? value : $"[dim]{value}[/]";
        }

        if (string.IsNullOrWhiteSpace(estimate.Range) ||
            estimate.Confidence is null)
        {
            return "--";
        }

        string confidence = estimate.Confidence.Value.ToString().ToLowerInvariant();
        string rangeSeparator = Ascii ? "+/-" : "±";
        string display = Spectre.Console.Markup.Escape(
            $"~{estimate.Value} ({rangeSeparator}{estimate.Range}, {confidence})");
        return NoColor ? display : $"[dim]{display}[/]";
    }

    public string RadioTag(RadioMessageType type)
    {
        string label = type switch
        {
            RadioMessageType.Driver => "DRV",
            RadioMessageType.Engineer => "ENG",
            RadioMessageType.RaceControl => "CTRL",
            _ => throw new ArgumentOutOfRangeException(nameof(type), type, null)
        };
        if (NoColor)
        {
            return label;
        }

        string color = type switch
        {
            RadioMessageType.Driver => "cyan",
            RadioMessageType.Engineer => "green",
            RadioMessageType.RaceControl => "yellow",
            _ => throw new ArgumentOutOfRangeException(nameof(type), type, null)
        };
        return $"[{color}]{label}[/]";
    }

    public string RaceControlTag(RaceControlMessageType type)
    {
        string label = type switch
        {
            RaceControlMessageType.Incident => "INCIDENT",
            RaceControlMessageType.SafetyCarDeployed => "SC",
            RaceControlMessageType.SafetyCarEnding => "SC ENDING",
            RaceControlMessageType.FlagChanged => "FLAG",
            RaceControlMessageType.WeatherChanged => "WEATHER",
            _ => throw new ArgumentOutOfRangeException(nameof(type), type, null)
        };
        if (NoColor)
        {
            return label;
        }

        string color = type switch
        {
            RaceControlMessageType.Incident => "red",
            RaceControlMessageType.SafetyCarDeployed or
                RaceControlMessageType.SafetyCarEnding or
                RaceControlMessageType.FlagChanged => "yellow",
            RaceControlMessageType.WeatherChanged => "cyan",
            _ => throw new ArgumentOutOfRangeException(nameof(type), type, null)
        };
        return $"[{color} bold]{label}[/]";
    }

    public string PercentBar(int? percent, int width = 8)
    {
        if (percent is not (>= 0 and <= 100) || width < 1)
        {
            return "--";
        }

        int filled = (int)Math.Round(
            percent.Value / 100d * width,
            MidpointRounding.AwayFromZero);
        char full = Ascii ? '#' : '█';
        char empty = Ascii ? '-' : '░';
        return $"{new string(full, filled)}{new string(empty, width - filled)}";
    }

    public string RainForecastBar(IReadOnlyList<int?> probabilities)
    {
        if (probabilities.Count == 0)
        {
            return "--";
        }

        const string unicodeLevels = "░▒▓█";
        const string asciiLevels = ".:=#";
        string levels = Ascii ? asciiLevels : unicodeLevels;
        var bar = new char[probabilities.Count];
        for (int index = 0; index < probabilities.Count; index++)
        {
            int? probability = probabilities[index];
            if (probability is not (>= 0 and <= 100))
            {
                bar[index] = '?';
                continue;
            }

            int level = Math.Min(
                levels.Length - 1,
                probability.Value * levels.Length / 100);
            bar[index] = levels[level];
        }

        return new string(bar);
    }

    public string Sparkline(IReadOnlyList<double?> samples)
    {
        const string unicodeLevels = "▁▂▃▄▅▆▇█";
        const string asciiLevels = ".:-=+*#@";
        string levels = Ascii ? asciiLevels : unicodeLevels;
        double[] values = samples
            .Where(value => value.HasValue && double.IsFinite(value.Value))
            .Select(value => value.GetValueOrDefault())
            .ToArray();
        if (values.Length == 0)
        {
            return "--";
        }

        double minimum = values.Min();
        double maximum = values.Max();
        double range = maximum - minimum;
        var sparkline = new char[samples.Count];
        for (int index = 0; index < samples.Count; index++)
        {
            if (samples[index] is not double value || !double.IsFinite(value))
            {
                sparkline[index] = '?';
                continue;
            }

            int level = range == 0
                ? (levels.Length - 1) / 2
                : (int)Math.Round(
                    (value - minimum) / range * (levels.Length - 1),
                    MidpointRounding.AwayFromZero);
            sparkline[index] = levels[level];
        }

        return new string(sparkline);
    }

    public string Sector(SectorTiming? sector)
    {
        if (sector is null)
        {
            return "--";
        }

        string symbol = sector.Class == SectorTimingClass.Slower
            ? Ascii ? "=" : "■"
            : Ascii ? "^" : "▲";
        string value = Spectre.Console.Markup.Escape($"{symbol} {sector.Time}");
        if (NoColor)
        {
            return value;
        }

        string color = sector.Class switch
        {
            SectorTimingClass.OverallBest => "purple",
            SectorTimingClass.PersonalBest => "green",
            SectorTimingClass.Slower => "yellow",
            _ => throw new ArgumentOutOfRangeException(nameof(sector))
        };
        return $"[{color}]{value}[/]";
    }

    public string Flag(RaceFlagState flag)
    {
        string label = flag switch
        {
            RaceFlagState.Green => "GREEN",
            RaceFlagState.Yellow => "YELLOW",
            RaceFlagState.SafetyCar => "SAFETY CAR",
            RaceFlagState.VirtualSafetyCar => "VSC",
            RaceFlagState.Red => "RED FLAG",
            _ => throw new ArgumentOutOfRangeException(nameof(flag), flag, null)
        };

        if (NoColor)
        {
            return Spectre.Console.Markup.Escape($"[{label}]");
        }

        string color = flag switch
        {
            RaceFlagState.Green => "green",
            RaceFlagState.Yellow or RaceFlagState.SafetyCar or
                RaceFlagState.VirtualSafetyCar => "yellow",
            RaceFlagState.Red => "red",
            _ => throw new ArgumentOutOfRangeException(nameof(flag), flag, null)
        };
        string marker = Ascii ? "*" : "●";
        return $"[{color} bold]{marker} {label}[/]";
    }

    private string StyleText(string style, string text)
    {
        string escaped = Spectre.Console.Markup.Escape(text);
        return NoColor ? escaped : $"[{style}]{escaped}[/]";
    }
}
