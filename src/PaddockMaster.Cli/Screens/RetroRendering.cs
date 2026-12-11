using PaddockMaster.Cli.Title;
using Spectre.Console;
using Spectre.Console.Rendering;

namespace PaddockMaster.Cli.Screens;

/// <summary>
/// Colours every segment that has no colour of its own amber, so plain text
/// and borders look like an amber CRT while meaningful colours (tyres, flags,
/// good and bad values) keep their own colour.
/// </summary>
public sealed class AmberTint : IRenderable
{
    private readonly IRenderable _inner;
    private readonly bool _enabled;

    public AmberTint(IRenderable inner, bool enabled = true)
    {
        _inner = inner;
        _enabled = enabled;
    }

    public Measurement Measure(RenderOptions options, int maxWidth)
    {
        return _inner.Measure(options, maxWidth);
    }

    public IEnumerable<Segment> Render(RenderOptions options, int maxWidth)
    {
        foreach (Segment segment in _inner.Render(options, maxWidth))
        {
            if (!_enabled || segment.IsLineBreak || segment.IsControlCode ||
                segment.Style.Foreground != Color.Default)
            {
                yield return segment;
                continue;
            }

            Style style = segment.Style;
            yield return new Segment(
                segment.Text,
                new Style(RetroPalette.Amber, style.Background, style.Decoration));
        }
    }
}

/// <summary>
/// Shows a fixed number of lines of another renderable, starting at an
/// offset. Lets long screens scroll inside a frame that never moves.
/// </summary>
public sealed class Viewport : IRenderable
{
    private readonly IRenderable _inner;
    private readonly int _offset;
    private readonly int _height;

    public Viewport(IRenderable inner, int offset, int height)
    {
        _inner = inner;
        _offset = Math.Max(0, offset);
        _height = Math.Max(1, height);
    }

    public Measurement Measure(RenderOptions options, int maxWidth)
    {
        return new Measurement(maxWidth, maxWidth);
    }

    public IEnumerable<Segment> Render(RenderOptions options, int maxWidth)
    {
        List<SegmentLine> lines = Segment.SplitLines(_inner.Render(options, maxWidth), maxWidth);
        for (int index = 0; index < _height; index++)
        {
            if (index > 0)
            {
                yield return Segment.LineBreak;
            }

            int source = _offset + index;
            if (source < lines.Count && lines[source].Count > 0)
            {
                foreach (Segment segment in lines[source])
                {
                    yield return segment;
                }
            }
            else
            {
                yield return new Segment(" ");
            }
        }
    }

    /// <summary>How many lines <paramref name="renderable"/> takes at this width.</summary>
    public static int CountLines(IAnsiConsole console, IRenderable renderable, int width)
    {
        RenderOptions options = RenderOptions.Create(console, console.Profile.Capabilities);
        return Segment.SplitLines(renderable.Render(options, width), width).Count;
    }
}
