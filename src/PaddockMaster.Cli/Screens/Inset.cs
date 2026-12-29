using Spectre.Console.Rendering;

namespace PaddockMaster.Cli.Screens;

/// <summary>One renderable with another laid over some of its cells.</summary>
internal sealed class Inset(IRenderable page, IRenderable picture, int column, int row, int columns, int rows) : IRenderable
{
    public Measurement Measure(RenderOptions options, int maxWidth) => page.Measure(options, maxWidth);

    public IEnumerable<Segment> Render(RenderOptions options, int maxWidth)
    {
        List<SegmentLine> lines = Segment.SplitLines(page.Render(options, maxWidth), maxWidth);
        List<SegmentLine> laid = Segment.SplitLines(picture.Render(options, columns), columns);
        for (int index = 0; index < lines.Count; index++)
        {
            if (index > 0)
            {
                yield return Segment.LineBreak;
            }

            bool covered = index >= row && index < row + rows && index - row < laid.Count;
            foreach (Segment segment in covered ? Cells(lines[index], 0, column) : lines[index])
            {
                yield return segment;
            }

            if (covered)
            {
                foreach (Segment segment in laid[index - row])
                {
                    yield return segment;
                }

                int short_ = columns - laid[index - row].Sum(segment => segment.CellCount());
                if (short_ > 0)
                {
                    yield return Segment.Padding(short_);
                }

                foreach (Segment segment in Cells(lines[index], column + columns, int.MaxValue))
                {
                    yield return segment;
                }
            }
        }
    }

    /// <summary>The part of a line from one cell up to another.</summary>
    private static IEnumerable<Segment> Cells(IEnumerable<Segment> line, int from, int to)
    {
        int at = 0;
        foreach (Segment segment in line)
        {
            int length = segment.CellCount();
            (int start, int end) = (Math.Max(from, at), Math.Min(to, at + length));
            if (start < end)
            {
                Segment rest = start > at ? segment.Split(start - at).Second! : segment;
                yield return end < at + length ? rest.Split(end - start).First : rest;
            }

            at += length;
        }
    }
}
