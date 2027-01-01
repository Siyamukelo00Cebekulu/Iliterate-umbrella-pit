using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using PaddockMaster.Cli.RaceDisplay.Iso;

namespace PaddockMaster.Cli.RaceDisplay.Pixels;

/// <summary>A finished picture in real pixels, and the text cells that lie on top of it.</summary>
public sealed record PixelImage(int Columns, int Rows, int Width, int Height, Rgb[] Pixels, IReadOnlyList<IsoLabel> Labels);

/// <summary>
/// Pictures in real pixels inside the terminal, for terminals that show sixel
/// images. A panel fills the picture's cells with <see cref="Cell"/>; on the
/// way out (<see cref="Weave"/>) those cells are skipped instead of written,
/// and only the strips of the picture that changed are sent. Everything
/// around the picture stays ordinary text.
/// </summary>
public sealed class PixelScreen
{
    /// <summary>Stands for a cell the picture covers. A private-use character, so no text contains it.</summary>
    public const char Cell = '\uE000';

    /// <summary>Terminals keep only so many pixels; a still strip is sent again before it can be dropped.</summary>
    private const long PixelsBeforeRepeat = 12_000_000;

    private const int StripRows = 3;
    private const string Escape = "\u001b";
    private PixelImage? _staged;
    private PixelImage? _shown;
    private long[] _sentAt = Array.Empty<long>();
    private long _pixelsSent;

    public bool Supported { get; private set; }

    /// <summary>
    /// True once after the cells have changed size while the window kept its
    /// columns and rows, as the browser version does when its page is resized.
    /// </summary>
    public static Func<bool> CellsChanged { get; set; } = () => false;

    public double CellWidth { get; private set; } = 10;

    public double CellHeight { get; private set; } = 20;

    /// <summary>The terminal's own background, so the picture has no visible edge.</summary>
    public Rgb Background { get; private set; } = IsoPicture.Night;

    /// <summary>A screen with known answers, for tests.</summary>
    public static PixelScreen With(double cellWidth, double cellHeight, Rgb background) =>
        new() { Supported = true, CellWidth = cellWidth, CellHeight = cellHeight, Background = background };

    /// <summary>
    /// Asks the terminal whether it shows sixel images, how large its cells
    /// are and what its background is. Every terminal answers the last
    /// question, so this waits only as long as the answer takes.
    /// </summary>
    public void Ask(TextWriter output, Func<char?> readAnswer, int columns, int rows, TimeSpan patience)
    {
        output.Write($"{Escape}[14t{Escape}[16t{Escape}]11;?{Escape}\\{Escape}[c");
        output.Flush();
        var answer = new StringBuilder();
        var clock = Stopwatch.StartNew();
        while (clock.Elapsed < patience && !Attributes.IsMatch(answer.ToString()))
        {
            if (readAnswer() is char character)
            {
                answer.Append(character);
            }
            else
            {
                Thread.Sleep(2);
            }
        }

        Read(answer.ToString(), columns, rows);
    }

    private static readonly Regex Attributes = new($@"{Escape}\[\?([\d;]*)c", RegexOptions.CultureInvariant);

    /// <summary>Reads the terminal's answers; anything missing leaves pictures off or the usual sizes.</summary>
    public void Read(string answer, int columns, int rows)
    {
        Forget();
        Match attributes = Attributes.Match(answer);
        // The first number is the terminal's class; 4 after it means sixel.
        Supported = attributes.Success && attributes.Groups[1].Value.Split(';').Skip(1).Contains("4");
        (CellWidth, CellHeight) = (10, 20);
        ReadSize(answer, columns, rows);
        Match paper = Regex.Match(answer, @"\]11;rgb:([0-9a-fA-F]{2})[0-9a-fA-F]*/([0-9a-fA-F]{2})[0-9a-fA-F]*/([0-9a-fA-F]{2})");
        if (paper.Success)
        {
            byte Part(int group) => byte.Parse(paper.Groups[group].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            Background = new Rgb(Part(1), Part(2), Part(3));
        }
    }

    /// <summary>
    /// Asks for the size of a cell again, after the window has changed: it
    /// may have been zoomed. The answer comes in among the keys, and whoever
    /// reads those hands it to <see cref="ReadSize"/>.
    /// </summary>
    public void AskSize(TextWriter output)
    {
        Forget();
        if (Supported)
        {
            AwaitsSize = true;
            output.Write($"{Escape}[16t{Escape}[14t");
            output.Flush();
        }
    }

    /// <summary>An answer to <see cref="AskSize"/> may be among the keys.</summary>
    public bool AwaitsSize { get; private set; }

    public void ReadSize(string answer, int columns, int rows)
    {
        Match cell = Regex.Match(answer, $@"{Escape}\[6;(\d+);(\d+)t");
        Match window = Regex.Match(answer, $@"{Escape}\[4;(\d+);(\d+)t");
        if (cell.Success)
        {
            (CellHeight, CellWidth) = (Number(cell, 1), Number(cell, 2));
        }

        // The whole window shared out is exact where a cell is not a whole number of pixels.
        if (window.Success && columns > 0 && rows > 0)
        {
            (double width, double height) = (Number(window, 2) / columns, Number(window, 1) / rows);
            if (!cell.Success || (Math.Abs(width - CellWidth) < 1 && Math.Abs(height - CellHeight) < 1))
            {
                (CellWidth, CellHeight) = (width, height);
            }
        }

        AwaitsSize &= !window.Success;
        if (CellWidth is < 3 or > 80 || CellHeight is < 6 or > 160)
        {
            Supported = false;
        }
    }

    private static double Number(Match match, int group) => double.Parse(match.Groups[group].Value, CultureInfo.InvariantCulture);

    /// <summary>The picture for the next frame.</summary>
    public void Stage(PixelImage image) => _staged = image;

    /// <summary>The terminal no longer shows the picture: send all of it next time.</summary>
    public void Forget() => _shown = null;

    /// <summary>Puts the staged picture into a frame of text on its way to the terminal.</summary>
    public string Weave(string output)
    {
        int first = output.IndexOf(Cell);
        if (first < 0)
        {
            // A frame without the picture has written over it.
            if (output.Contains('\n'))
            {
                Forget();
            }

            return output;
        }

        var woven = new StringBuilder(output.Length + 4096);
        // The terminal shows the frame when it is complete, so nothing flickers.
        woven.Append(Escape).Append("[?2026h").Append(output, 0, first);
        AppendChanges(woven);
        for (int index = first; index < output.Length;)
        {
            int from = index;
            while (index < output.Length && output[index] == Cell)
            {
                index++;
            }

            if (index > from)
            {
                woven.Append(Escape).Append('[').Append(index - from).Append('C');
            }

            int next = output.IndexOf(Cell, index);
            next = next < 0 ? output.Length : next;
            woven.Append(output, index, next - index);
            index = next;
        }

        return woven.Append(Escape).Append("[?2026l").ToString();
    }

    private void AppendChanges(StringBuilder woven)
    {
        if (_staged is not PixelImage image)
        {
            return;
        }

        int strips = (image.Rows + StripRows - 1) / StripRows;
        bool fresh = _shown is not PixelImage shown || shown.Width != image.Width || shown.Height != image.Height ||
            shown.Columns != image.Columns || shown.Rows != image.Rows;
        if (fresh)
        {
            _sentAt = new long[strips];
        }

        bool saved = false;
        for (int strip = 0; strip < strips; strip++)
        {
            int topRow = strip * StripRows;
            int endRow = Math.Min(image.Rows, topRow + StripRows);
            int top = LineOf(image, topRow);
            int end = LineOf(image, endRow);
            if (!fresh && _pixelsSent - _sentAt[strip] < PixelsBeforeRepeat && Same(image, _shown!, top, end, topRow, endRow))
            {
                continue;
            }

            if (!saved)
            {
                woven.Append(Escape).Append('7').Append(Escape).Append("[0m");
                saved = true;
            }

            // Old text goes first: a tag that has moved would stay on top of the picture.
            string blank = new(' ', image.Columns);
            for (int row = topRow; row < endRow; row++)
            {
                MoveTo(woven, row).Append(blank);
            }

            MoveTo(woven, topRow);
            Sixel.Append(woven, image.Pixels.AsSpan(top * image.Width, (end - top) * image.Width), image.Width);
            _pixelsSent += (long)(end - top) * image.Width;
            _sentAt[strip] = _pixelsSent;
        }

        if (saved)
        {
            woven.Append(Escape).Append('8');
        }

        _shown = image;
    }

    /// <summary>To the first column of a row of the picture, from the saved top left corner.</summary>
    private static StringBuilder MoveTo(StringBuilder woven, int row)
    {
        woven.Append(Escape).Append('8').Append(Escape).Append("[0m");
        return row == 0 ? woven : woven.Append(Escape).Append('[').Append(row).Append('B');
    }

    private static int LineOf(PixelImage image, int row) => (int)Math.Round(row * (double)image.Height / image.Rows);

    private static bool Same(PixelImage image, PixelImage shown, int top, int end, int topRow, int endRow)
    {
        static ReadOnlySpan<byte> Bytes(PixelImage of, int from, int to) =>
            MemoryMarshal.AsBytes(of.Pixels.AsSpan(from * of.Width, (to - from) * of.Width));
        IEnumerable<(int, int, int)> Places(PixelImage of) => of.Labels
            .Where(label => label.Row >= topRow && label.Row < endRow)
            .Select(label => (label.Row, label.Column, label.Text.Length));
        return Bytes(image, top, end).SequenceEqual(Bytes(shown, top, end)) && Places(image).SequenceEqual(Places(shown));
    }
}
