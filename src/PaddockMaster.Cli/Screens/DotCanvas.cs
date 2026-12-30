using System.Text;
using PaddockMaster.Cli.RaceDisplay;

namespace PaddockMaster.Cli.Screens;

/// <summary>The colours of a <see cref="DotCanvas"/>, the strongest first: a character shows the strongest one in it.</summary>
internal enum DotInk
{
    Good,
    Header,
    Lit,
    Muted,
    Shadow
}

/// <summary>
/// A drawing in braille dots, two across and four down per character, with
/// words laid over it. Plain terminals get one mark per character instead.
/// </summary>
internal sealed class DotCanvas(Theme theme, int columns, int rows)
{
    private readonly int[,] _bits = new int[columns, rows];
    private readonly DotInk[,] _inks = new DotInk[columns, rows];
    private readonly char[,] _marks = new char[columns, rows];
    private readonly Dictionary<(int Column, int Row), (string Markup, int Length)> _words = new();

    public int DotsWide => columns * 2;

    public int DotsHigh => rows * 4;

    public void Dot(int x, int y, DotInk ink, char mark = '#')
    {
        if (x < 0 || y < 0 || x >= DotsWide || y >= DotsHigh)
        {
            return;
        }

        (int column, int row) = (x / 2, y / 4);
        if (_bits[column, row] == 0 || ink < _inks[column, row])
        {
            _inks[column, row] = ink;
            _marks[column, row] = mark;
        }

        _bits[column, row] |= TrackMaps.BrailleBit(x % 2, y % 4);
    }

    /// <summary>Fills a rectangle <paramref name="high"/> dots up from the row of dots <paramref name="bottom"/>.</summary>
    public void Bar(int left, int bottom, int wide, int high, DotInk ink, char mark = '#')
    {
        for (int y = bottom; y > bottom - high; y--)
        {
            for (int x = left; x < left + wide; x++)
            {
                Dot(x, y, ink, mark);
            }
        }
    }

    /// <summary>Puts a finished piece of markup over the dots; it must fit the line.</summary>
    public void Word(int column, int row, string markup)
    {
        int length = TextBlocks.Visible(markup);
        if (row >= 0 && row < rows && column >= 0 && column + length <= columns)
        {
            _words[(column, row)] = (markup, length);
        }
    }

    /// <summary>The drawing as lines of markup, each exactly as wide as the canvas.</summary>
    public IReadOnlyList<string> Lines()
    {
        var lines = new List<string>(rows);
        for (int row = 0; row < rows; row++)
        {
            var line = new StringBuilder();
            for (int column = 0; column < columns;)
            {
                if (_words.TryGetValue((column, row), out (string Markup, int Length) word))
                {
                    line.Append(word.Markup);
                    column += word.Length;
                    continue;
                }

                bool empty = _bits[column, row] == 0;
                DotInk ink = _inks[column, row];
                var run = new StringBuilder();
                for (; column < columns && !_words.ContainsKey((column, row)) &&
                    (_bits[column, row] == 0) == empty && (empty || _inks[column, row] == ink); column++)
                {
                    run.Append(empty ? ' ' : theme.Ascii ? _marks[column, row] : (char)(0x2800 + _bits[column, row]));
                }

                line.Append(empty ? run.ToString() : Paint(ink, run.ToString()));
            }

            lines.Add(line.ToString());
        }

        return lines;
    }

    private string Paint(DotInk ink, string text) => ink switch
    {
        DotInk.Good => theme.Good(text),
        DotInk.Header => theme.Header(text),
        DotInk.Lit => theme.Lit(text),
        DotInk.Muted => theme.Muted(text),
        _ => theme.Shadow(text)
    };
}
