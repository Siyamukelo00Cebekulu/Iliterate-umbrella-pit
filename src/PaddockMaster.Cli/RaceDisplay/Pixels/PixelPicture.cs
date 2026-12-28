using PaddockMaster.Cli.RaceDisplay.Iso;
using Spectre.Console;
using Spectre.Console.Rendering;

namespace PaddockMaster.Cli.RaceDisplay.Pixels;

/// <summary>The cells of a picture staged on a <see cref="PixelScreen"/>, with its labels as ordinary text.</summary>
public sealed class PixelPicture : IRenderable
{
    private readonly int _columns;
    private readonly int _rows;
    private readonly (char Glyph, Style Style)[] _cells;

    public PixelPicture(int columns, int rows, IReadOnlyList<IsoLabel> labels)
    {
        (_columns, _rows) = (columns, rows);
        _cells = new (char, Style)[columns * rows];
        Array.Fill(_cells, (PixelScreen.Cell, Style.Plain));
        foreach (IsoLabel label in labels)
        {
            for (int index = 0; index < label.Text.Length; index++)
            {
                _cells[label.Row * columns + label.Column + index] = (label.Text[index], IsoPicture.StyleOf(label));
            }
        }
    }

    public Measurement Measure(RenderOptions options, int maxWidth) => new(Math.Min(_columns, maxWidth), Math.Min(_columns, maxWidth));

    public IEnumerable<Segment> Render(RenderOptions options, int maxWidth) => IsoPicture.RenderCells(_cells, _columns, _rows, maxWidth);
}
