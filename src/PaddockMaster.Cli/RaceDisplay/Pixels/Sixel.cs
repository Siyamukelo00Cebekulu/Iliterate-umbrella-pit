using System.Runtime.InteropServices;
using System.Text;
using PaddockMaster.Cli.RaceDisplay.Iso;

namespace PaddockMaster.Cli.RaceDisplay.Pixels;

/// <summary>
/// Writes pixels as a sixel image: bands six pixels tall, each drawn one
/// colour at a time, with runs of the same six pixels shortened.
/// </summary>
public static class Sixel
{
    /// <summary>What every sixel terminal can hold at once.</summary>
    public const int MaxColours = 256;

    public static void Append(StringBuilder output, ReadOnlySpan<Rgb> pixels, int width)
    {
        int height = pixels.Length / width;
        var colours = new List<Rgb>();
        int[] indexed = Index(pixels, colours);
        output.Append("\u001bP0;1;0q\"1;1;").Append(width).Append(';').Append(height);
        for (int colour = 0; colour < colours.Count; colour++)
        {
            static int Percent(byte value) => (value * 100 + 127) / 255;
            Rgb rgb = colours[colour];
            output.Append('#').Append(colour).Append(";2;").Append(Percent(rgb.R)).Append(';').Append(Percent(rgb.G)).Append(';').Append(Percent(rgb.B));
        }

        var bits = new byte[colours.Count * width];
        var from = new int[colours.Count];
        var to = new int[colours.Count];
        var used = new List<int>();
        for (int top = 0; top < height; top += 6)
        {
            Array.Fill(from, int.MaxValue);
            used.Clear();
            for (int line = 0; line < Math.Min(6, height - top); line++)
            {
                int start = (top + line) * width;
                byte bit = (byte)(1 << line);
                for (int column = 0; column < width; column++)
                {
                    int colour = indexed[start + column];
                    bits[colour * width + column] |= bit;
                    if (from[colour] == int.MaxValue)
                    {
                        used.Add(colour);
                        (from[colour], to[colour]) = (column, column);
                    }
                    else
                    {
                        from[colour] = Math.Min(from[colour], column);
                        to[colour] = Math.Max(to[colour], column);
                    }
                }
            }

            for (int index = 0; index < used.Count; index++)
            {
                int colour = used[index];
                Span<byte> row = bits.AsSpan(colour * width, width);
                output.Append(index == 0 ? string.Empty : "$").Append('#').Append(colour);
                AppendRun(output, 0, from[colour]);
                for (int column = from[colour]; column <= to[colour];)
                {
                    byte value = row[column];
                    int next = column + 1;
                    while (next <= to[colour] && row[next] == value)
                    {
                        next++;
                    }

                    AppendRun(output, value, next - column);
                    column = next;
                }

                row.Clear();
            }

            output.Append('-');
        }

        output.Append("\u001b\\");
    }

    private static void AppendRun(StringBuilder output, byte value, int length)
    {
        char glyph = (char)(63 + value);
        if (length > 3)
        {
            output.Append('!').Append(length).Append(glyph);
        }
        else
        {
            output.Append(glyph, length);
        }
    }

    /// <summary>Gives every colour a number, dropping fine shades only when there are too many.</summary>
    private static int[] Index(ReadOnlySpan<Rgb> pixels, List<Rgb> colours)
    {
        var indexed = new int[pixels.Length];
        var known = new Dictionary<Rgb, int>();
        for (int drop = 0; ; drop++)
        {
            colours.Clear();
            known.Clear();
            Rgb last = default;
            int number = -1;
            int at = 0;
            for (; at < pixels.Length; at++)
            {
                Rgb pixel = pixels[at];
                if (number < 0 || pixel != last)
                {
                    last = pixel;
                    Rgb shade = new((byte)(pixel.R >> drop << drop), (byte)(pixel.G >> drop << drop), (byte)(pixel.B >> drop << drop));
                    ref int found = ref CollectionsMarshal.GetValueRefOrAddDefault(known, shade, out bool exists);
                    if (!exists)
                    {
                        if (colours.Count == MaxColours)
                        {
                            break;
                        }

                        found = colours.Count;
                        colours.Add(shade);
                    }

                    number = found;
                }

                indexed[at] = number;
            }

            if (at == pixels.Length)
            {
                return indexed;
            }
        }
    }
}
