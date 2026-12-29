namespace PaddockMaster.Cli.Screens;

/// <summary>
/// Pictures kept as pairs of rows: a row of braille, then a colour letter for
/// each of its characters.
/// </summary>
internal static class BraillePicture
{
    /// <summary>
    /// The dots of <paramref name="source"/> at <paramref name="scale"/> in
    /// <paramref name="wide"/> by <paramref name="high"/> characters. A character
    /// has one colour: the one with the lowest <paramref name="rank"/> in it.
    /// </summary>
    public static (int[,] Bits, char[,] Colours) Scale(
        IReadOnlyList<string> source,
        int wide,
        int high,
        double scale,
        Func<char, int> rank,
        Func<char, bool>? skip = null)
    {
        var bits = new int[wide, high];
        var colours = new char[wide, high];
        for (int row = 0; row < source.Count / 2; row++)
        {
            string dots = source[row * 2];
            string inks = source[row * 2 + 1];
            for (int column = 0; column < dots.Length; column++)
            {
                if (dots[column] == ' ' || skip?.Invoke(inks[column]) == true)
                {
                    continue;
                }

                for (int dot = 0; dot < 8; dot++)
                {
                    // A braille character is U+2800 plus one bit for each of its eight dots.
                    int dx = dot & 1;
                    int dy = dot >> 1;
                    if (((dots[column] - 0x2800) & TrackMaps.BrailleBit(dx, dy)) == 0)
                    {
                        continue;
                    }

                    int x = (int)((column * 2 + dx) * scale);
                    int y = (int)((row * 4 + dy) * scale);
                    if (x >= wide * 2 || y >= high * 4)
                    {
                        continue;
                    }

                    bits[x / 2, y / 4] |= TrackMaps.BrailleBit(x % 2, y % 4);
                    char now = colours[x / 2, y / 4];
                    if (now == '\0' || rank(inks[column]) < rank(now))
                    {
                        colours[x / 2, y / 4] = inks[column];
                    }
                }
            }
        }

        return (bits, colours);
    }
}
