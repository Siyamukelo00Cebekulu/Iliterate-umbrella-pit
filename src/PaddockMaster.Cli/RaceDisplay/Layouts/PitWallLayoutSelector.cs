namespace PaddockMaster.Cli.RaceDisplay.Layouts;

public enum PitWallLayoutMode
{
    Wide,
    Standard,
    Compact,
    TooSmall
}

public static class PitWallLayoutSelector
{
    public static PitWallLayoutMode Select(int width, int height)
    {
        if (width >= 140 && height >= 42)
        {
            return PitWallLayoutMode.Wide;
        }

        if (width >= 110 && height >= 32)
        {
            return PitWallLayoutMode.Standard;
        }

        if (width >= 80 && height >= 24)
        {
            return PitWallLayoutMode.Compact;
        }

        return PitWallLayoutMode.TooSmall;
    }
}
