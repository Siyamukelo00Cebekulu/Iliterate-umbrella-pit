using System.Text;
using PaddockMaster.Cli.Screens;
using Spectre.Console;
using Spectre.Console.Rendering;

namespace PaddockMaster.Cli.RaceDisplay.Iso;

/// <summary>Text laid over the picture, in terminal cells.</summary>
public sealed record IsoLabel(int Column, int Row, string Text, Rgb Ink, Rgb Paper, bool Bold = false);

/// <summary>
/// A picture in half blocks: one text row holds two rows of pixels, the top
/// one as the foreground and the bottom one as the background. A terminal
/// that cannot show it gets <paramref name="fallback"/> instead.
/// </summary>
public sealed class IsoPicture(int columns, int rows, Rgb[] pixels, IReadOnlyList<IsoLabel> labels, IRenderable fallback) : IRenderable
{
    /// <summary>The colour behind the model.</summary>
    public static readonly Rgb Night = Rgb.Hex(0x0c0c0c);

    public Measurement Measure(RenderOptions options, int maxWidth) => new(Math.Min(columns, maxWidth), Math.Min(columns, maxWidth));

    /// <summary>Sixteen colours are too few to tell the road, the grass and ten teams apart.</summary>
    public static bool CanShow(RenderOptions options) => options.ColorSystem >= ColorSystem.EightBit;

    public IEnumerable<Segment> Render(RenderOptions options, int maxWidth)
    {
        if (!CanShow(options))
        {
            return fallback.Render(options, maxWidth);
        }

        var segments = new List<Segment>();
        int width = Math.Min(columns, maxWidth);
        var text = new StringBuilder();
        for (int row = 0; row < rows; row++)
        {
            (char Glyph, Style Style)[] line = Line(row);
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

    private (char Glyph, Style Style)[] Line(int row)
    {
        var line = new (char, Style)[columns];
        Color empty = Shade(Night);
        for (int column = 0; column < columns; column++)
        {
            Color top = Shade(pixels[row * 2 * columns + column]);
            Color bottom = Shade(pixels[(row * 2 + 1) * columns + column]);
            // Nothing there: leave the terminal's own background.
            line[column] = top == empty && bottom == empty ? (' ', Style.Plain) : ('▀', new Style(top, bottom));
        }

        foreach (IsoLabel label in labels.Where(label => label.Row == row))
        {
            var style = new Style(Exact(label.Ink), Exact(label.Paper), label.Bold ? Decoration.Bold : Decoration.None);
            for (int index = 0; index < label.Text.Length; index++)
            {
                if (label.Column + index >= 0 && label.Column + index < columns)
                {
                    line[label.Column + index] = (label.Text[index], style);
                }
            }
        }

        return line;
    }

    /// <summary>Close shades are drawn as one, so a moving picture sends far less to the terminal.</summary>
    private static Color Shade(Rgb colour) =>
        new((byte)(colour.R & 0xf8 | 4), (byte)(colour.G & 0xf8 | 4), (byte)(colour.B & 0xf8 | 4));

    private static Color Exact(Rgb colour) => new(colour.R, colour.G, colour.B);

    /// <summary>A scene drawn <paramref name="scale"/> times too large, averaged down: smooth edges from few pixels.</summary>
    public static Rgb[] Shrink(IsoScene scene, int scale)
    {
        int width = scene.Width / scale;
        int height = scene.Height / scale;
        var small = new Rgb[width * height];
        for (int row = 0; row < height; row++)
        {
            for (int column = 0; column < width; column++)
            {
                (int red, int green, int blue) = (0, 0, 0);
                for (int y = 0; y < scale; y++)
                {
                    for (int x = 0; x < scale; x++)
                    {
                        Rgb pixel = scene.Pixels[(row * scale + y) * scene.Width + column * scale + x];
                        red += pixel.R;
                        green += pixel.G;
                        blue += pixel.B;
                    }
                }

                int parts = scale * scale;
                small[row * width + column] = new Rgb((byte)(red / parts), (byte)(green / parts), (byte)(blue / parts));
            }
        }

        return small;
    }
}
