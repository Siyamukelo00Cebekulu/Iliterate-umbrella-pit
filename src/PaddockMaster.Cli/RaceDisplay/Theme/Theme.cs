using PaddockMaster.Cli.RaceDisplay.Pixels;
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

    /// <summary>Set when the terminal may show pictures in real pixels.</summary>
    public PixelScreen? Pixels { get; init; }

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

    /// <summary>A win, a second or a third place: black on light, plain or dark amber.</summary>
    public string Podium(int position, string text) => StyleText(position switch
    {
        1 => "bold rgb(0,0,0) on rgb(255,214,128)",
        2 => "bold rgb(0,0,0) on rgb(255,176,0)",
        _ => "bold rgb(0,0,0) on rgb(196,135,0)"
    }, text);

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

    /// <summary>The fastest of anyone: the timing screens' purple.</summary>
    public string Best(string text) => StyleText("rgb(214,112,214)", text);

    /// <summary>Rain, battery charge and anything running cold.</summary>
    public string Cool(string text) => StyleText("rgb(41,184,219)", text);

    /// <summary>Car and chip colours by team; the player's team is first and gets the brightest amber.</summary>
    public static IReadOnlyList<int> TeamColours { get; } = new[]
    {
        0xff8f13, 0xa8a8a8, 0x3b8eea, 0x29b8db, 0xd670d6, 0x0dbc79, 0xe5e510, 0xf14c4c, 0xc5a100, 0xf0f0f0
    };

    /// <summary>A team's colour chip, or nothing to tell apart without colour.</summary>
    public string TeamChip(int colour)
    {
        int value = TeamColours[Math.Abs(colour) % TeamColours.Count];
        return NoColor ? " " : StyleText($"rgb({value >> 16},{(value >> 8) & 255},{value & 255})", Ascii ? "#" : "■");
    }

    /// <summary>Text in the colour painted on a tyre's sidewall.</summary>
    public string OnTyre(TyreCompound compound, string text) => StyleText(TyreColour(compound), text);

    /// <summary>A run on a set of tyres: black on the tyre's colour.</summary>
    public string TyreBlock(TyreCompound compound, string text) => StyleText($"black on {TyreColour(compound)}", text);

    /// <summary>The player's row in a table: markup on a dark amber bar.</summary>
    public string OwnRow(string markup) => On(markup, 51, 39, 15);

    /// <summary>Markup on a background, keeping its own colours.</summary>
    public string On(string markup, int red, int green, int blue) =>
        NoColor ? markup : $"[on rgb({red},{green},{blue})]{markup}[/]";

    /// <summary>Text in one colour (r,g,b) on a background.</summary>
    public string Band(string text, int red, int green, int blue, string colour) =>
        StyleText($"rgb({colour}) on rgb({red},{green},{blue})", text);

    /// <summary>Dark amber: the car's outline in the x-ray.</summary>
    public string Shadow(string text) => StyleText("rgb(122,80,0)", text);

    /// <summary>Where to look: a panel or screen the tutorial points at.</summary>
    public string Look(string text) => StyleText("bold rgb(90,200,255)", text);

    /// <summary>The tutorial card's heading: black on the same light blue, so it catches the eye.</summary>
    public string TutorialHeading(string text) => StyleText("bold rgb(0,0,0) on rgb(90,200,255)", text);

    /// <summary>
    /// What to press or type: a key or command, shown like a keycap. Its black
    /// is given in full: many terminals draw bold "black" as dark grey.
    /// </summary>
    public string Key(string text) => StyleText("bold rgb(0,0,0) on rgb(255,176,0)", text);

    /// <summary>
    /// Text that matters less. A colour of its own, not the terminal's "dim":
    /// that came out at about 3.4 to 1 against a dark background, and small
    /// text needs 4.5.
    /// </summary>
    public string Muted(string text) => StyleText("rgb(196,135,0)", text);

    /// <summary>A question that waits for an answer: white on dark blue, a bar like nothing else on screen.</summary>
    public string Decision(string text) => StyleText("bold rgb(255,255,255) on rgb(20,58,110)", text);

    /// <summary>One answer as a button, its key first: green for yes, red for no.</summary>
    public string Answer(string key, string text, bool yes) => NoColor
        ? Spectre.Console.Markup.Escape($"[{key}] {text} ")
        : yes
            ? StyleText("bold rgb(0,0,0) on rgb(90,220,120)", $" {key} ") + StyleText("bold rgb(255,255,255) on rgb(18,84,44)", $" {text} ")
            : StyleText("bold rgb(0,0,0) on rgb(255,130,115)", $" {key} ") + StyleText("bold rgb(255,255,255) on rgb(112,32,32)", $" {text} ");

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

        return $"[{TyreColour(compound.Value)}]{letter}[/]";
    }

    private static string TyreColour(TyreCompound compound) => compound switch
    {
        TyreCompound.Soft => "red",
        TyreCompound.Medium => "yellow",
        TyreCompound.Hard => "white",
        TyreCompound.Intermediate => "green",
        TyreCompound.Wet => "blue",
        _ => throw new ArgumentOutOfRangeException(nameof(compound), compound, null)
    };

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

    /// <summary>A bar half a line high, so bars on lines above each other never run together.</summary>
    public string PercentBar(int? percent, int width = 8)
    {
        if (percent is not (>= 0 and <= 100) || width < 1)
        {
            return "--";
        }

        int filled = (int)Math.Round(
            percent.Value / 100d * width,
            MidpointRounding.AwayFromZero);
        char full = Ascii ? '#' : '▄';
        char empty = Ascii ? '-' : '▁';
        return $"{new string(full, filled)}{new string(empty, width - filled)}";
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
