namespace PaddockMaster.Cli.RaceDisplay.Layouts;

/// <summary>Both race views fit themselves to the terminal; this is the smallest they are drawn for.</summary>
public static class PitWallLayoutSelector
{
    public const int MinimumWidth = 80;
    public const int MinimumHeight = 24;

    public static bool Fits(int width, int height) => width >= MinimumWidth && height >= MinimumHeight;
}
