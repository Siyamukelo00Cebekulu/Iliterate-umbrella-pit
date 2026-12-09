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

    public string Header(string text)
    {
        return StyleText("bold cyan", text);
    }

    public string Section(string text)
    {
        return StyleText("bold", text);
    }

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
            _ => throw new ArgumentOutOfRangeException(nameof(compound), compound, null)
        };
        return $"[{color}]{letter}[/]";
    }

    public string Estimate(EstimatedValueView? estimate)
    {
        if (estimate is null ||
            string.IsNullOrWhiteSpace(estimate.Value) ||
            string.IsNullOrWhiteSpace(estimate.Range) ||
            estimate.Confidence is null)
        {
            return "--";
        }

        string confidence = estimate.Confidence.Value.ToString().ToLowerInvariant();
        string display = Spectre.Console.Markup.Escape(
            $"~{estimate.Value} (±{estimate.Range}, {confidence})");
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
