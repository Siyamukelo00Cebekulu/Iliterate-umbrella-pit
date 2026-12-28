using System.Text;
using Spectre.Console;
using Spectre.Console.Rendering;

namespace PaddockMaster.Cli.RaceDisplay.Iso;

/// <summary>Text laid over the picture, in terminal cells. Paper in <see cref="IsoPicture.Night"/> is the terminal's own background.</summary>
public sealed record IsoLabel(int Column, int Row, string Text, Rgb Ink, Rgb Paper, bool Bold = false);

/// <summary>
/// A picture in characters, for terminals without real pixels: each cell is
/// split in quarters and drawn in the two colours that suit it best. A
/// terminal with too few colours for that gets the fallback instead.
/// </summary>
public sealed class IsoPicture : IRenderable
{
    /// <summary>Pixels of the scene that make up one cell.</summary>
    public const int CellWidth = 4;
    public const int CellHeight = 8;

    /// <summary>The colour behind the model.</summary>
    public static readonly Rgb Night = Rgb.Hex(0x0c0c0c);

    /// <summary>By quarters inked: 1 top left, 2 top right, 4 bottom left, 8 bottom right.</summary>
    private const string Quarters = " ▘▝▀▖▌▞▛▗▚▐▜▄▙▟█";

    private readonly int _columns;
    private readonly int _rows;
    private readonly (char Glyph, Style Style)[] _cells;
    private readonly IRenderable _fallback;

    public IsoPicture(IsoScene scene, IReadOnlyList<IsoLabel> labels, IRenderable fallback)
    {
        _columns = scene.Width / CellWidth;
        _rows = scene.Height / CellHeight;
        _fallback = fallback;
        _cells = new (char, Style)[_columns * _rows];
        for (int row = 0; row < _rows; row++)
        {
            for (int column = 0; column < _columns; column++)
            {
                _cells[row * _columns + column] = Cell(scene, column, row);
            }
        }

        foreach (IsoLabel label in labels)
        {
            for (int index = 0; index < label.Text.Length; index++)
            {
                if (label.Row >= 0 && label.Row < _rows && label.Column + index >= 0 && label.Column + index < _columns)
                {
                    _cells[label.Row * _columns + label.Column + index] = (label.Text[index], StyleOf(label));
                }
            }
        }
    }

    public static Style StyleOf(IsoLabel label) => new(
        Exact(label.Ink),
        label.Paper == Night ? Color.Default : Exact(label.Paper),
        label.Bold ? Decoration.Bold : Decoration.None);

    public Measurement Measure(RenderOptions options, int maxWidth) => new(Math.Min(_columns, maxWidth), Math.Min(_columns, maxWidth));

    /// <summary>Sixteen colours are too few to tell the road, the grass and ten teams apart.</summary>
    public static bool CanShow(RenderOptions options) => options.ColorSystem >= ColorSystem.EightBit;

    public IEnumerable<Segment> Render(RenderOptions options, int maxWidth) =>
        CanShow(options) ? RenderCells(_cells, _columns, _rows, maxWidth) : _fallback.Render(options, maxWidth);

    /// <summary>Cells as segments, one for each run in the same style.</summary>
    public static IEnumerable<Segment> RenderCells((char Glyph, Style Style)[] cells, int columns, int rows, int maxWidth)
    {
        var segments = new List<Segment>();
        int width = Math.Min(columns, maxWidth);
        var text = new StringBuilder();
        for (int row = 0; row < rows; row++)
        {
            ReadOnlySpan<(char Glyph, Style Style)> line = cells.AsSpan(row * columns, width);
            for (int column = 0; column < width;)
            {
                Style style = line[column].Style;
                text.Clear();
                while (column < width && line[column].Style.Equals(style))
                {
                    text.Append(line[column++].Glyph);
                }

                segments.Add(new Segment(text.ToString(), style));
            }

            segments.Add(Segment.LineBreak);
        }

        return segments;
    }

    private static (char Glyph, Style Style) Cell(IsoScene scene, int column, int row)
    {
        Span<(int Red, int Green, int Blue, bool Solid)> quarters = stackalloc (int, int, int, bool)[4];
        int solid = 0;
        for (int quarter = 0; quarter < 4; quarter++)
        {
            quarters[quarter] = Average(
                scene, column * CellWidth + quarter % 2 * (CellWidth / 2), row * CellHeight + quarter / 2 * (CellHeight / 2));
            solid |= quarters[quarter].Solid ? 1 << quarter : 0;
        }

        if (solid == 0)
        {
            return (' ', Style.Plain);
        }

        if (solid != 15)
        {
            // The edge of the model: what is behind it stays the terminal's background, whatever that is.
            return (Quarters[solid], new Style(Mix(quarters, solid, out _)));
        }

        // Halves first: they win a tie, and most of the picture is ground in one shade.
        (int best, long least, Color ink, Color paper) = (3, long.MaxValue, default, default);
        foreach (int inked in new[] { 3, 5, 1, 2, 4, 6, 7 })
        {
            Color top = Mix(quarters, inked, out long above);
            Color bottom = Mix(quarters, 15 - inked, out long below);
            if (above + below < least)
            {
                (best, least, ink, paper) = (inked, above + below, top, bottom);
            }
        }

        return (Quarters[best], new Style(ink, paper));
    }

    /// <summary>The average of the chosen quarters, and how far they are from it.</summary>
    private static Color Mix(ReadOnlySpan<(int Red, int Green, int Blue, bool Solid)> quarters, int chosen, out long error)
    {
        (int red, int green, int blue, int count) = (0, 0, 0, 0);
        for (int quarter = 0; quarter < 4; quarter++)
        {
            if ((chosen >> quarter & 1) == 1)
            {
                (red, green, blue, count) = (red + quarters[quarter].Red, green + quarters[quarter].Green, blue + quarters[quarter].Blue, count + 1);
            }
        }

        (red, green, blue) = (red / count, green / count, blue / count);
        error = 0;
        for (int quarter = 0; quarter < 4; quarter++)
        {
            if ((chosen >> quarter & 1) == 1)
            {
                (int r, int g, int b) = (quarters[quarter].Red - red, quarters[quarter].Green - green, quarters[quarter].Blue - blue);
                error += r * r + g * g + b * b;
            }
        }

        // Close shades are drawn as one, so a moving picture sends far less to the terminal.
        return new Color((byte)(red & 0xf8 | 4), (byte)(green & 0xf8 | 4), (byte)(blue & 0xf8 | 4));
    }

    /// <summary>One quarter of a cell. Nothing of the background is mixed in, or the model would get a dark rim.</summary>
    private static (int Red, int Green, int Blue, bool Solid) Average(IsoScene scene, int left, int top)
    {
        (int red, int green, int blue, int count) = (0, 0, 0, 0);
        for (int y = top; y < top + CellHeight / 2; y++)
        {
            for (int x = left; x < left + CellWidth / 2; x++)
            {
                Rgb pixel = scene.Pixels[y * scene.Width + x];
                if (pixel != Night)
                {
                    (red, green, blue, count) = (red + pixel.R, green + pixel.G, blue + pixel.B, count + 1);
                }
            }
        }

        return count * 2 < CellWidth / 2 * (CellHeight / 2) ? (0, 0, 0, false) : (red / count, green / count, blue / count, true);
    }

    private static Color Exact(Rgb colour) => new(colour.R, colour.G, colour.B);
}
