using PaddockMaster.Cli.RaceDisplay.Pixels;
using Spectre.Console;

namespace PaddockMaster.Cli.RaceDisplay;

public sealed record PitWallDisplayOptions(bool NoColor, bool Ascii)
{
    public static PitWallDisplayOptions Parse(IEnumerable<string> arguments)
    {
        string[] options = arguments.ToArray();
        return new PitWallDisplayOptions(
            options.Contains("--no-color", StringComparer.OrdinalIgnoreCase),
            options.Contains("--ascii", StringComparer.OrdinalIgnoreCase));
    }

    public Theme CreateTheme(PixelScreen? pixels = null)
    {
        return new Theme(NoColor, Ascii) { Pixels = pixels };
    }

    /// <summary>The terminal, kept to the game's own size.</summary>
    public IAnsiConsole CreateConsole()
    {
        return AnsiConsole.Create(new AnsiConsoleSettings
        {
            Out = new LockedOutput(new AnsiConsoleOutput(Console.Out)),
            Ansi = NoColor ? AnsiSupport.No : AnsiSupport.Detect,
            ColorSystem = NoColor
                ? ColorSystemSupport.NoColors
                : ColorSystemSupport.Detect
        });
    }
}
