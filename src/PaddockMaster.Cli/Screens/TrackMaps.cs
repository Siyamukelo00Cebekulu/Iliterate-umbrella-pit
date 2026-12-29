using PaddockMaster.Cli.RaceDisplay;
using Spectre.Console;

namespace PaddockMaster.Cli.Screens;

/// <summary>A named corner at a fraction of the lap from the start/finish line.</summary>
public sealed record TrackCorner(string Name, double At);

/// <summary>
/// A circuit outline: points from the start/finish line in the racing
/// direction, evenly spaced along the lap, as x0,y0,x1,y1... in 0-1.
/// <see cref="Aspect"/> is real width over height.
/// </summary>
public sealed record TrackShape(string Code, double Aspect, double LengthMetres, IReadOnlyList<double> Coordinates, IReadOnlyList<TrackCorner> Corners)
{
    public int Count => Coordinates.Count / 2;

    /// <summary>The point <paramref name="at"/> of a lap from the line (any value; it wraps).</summary>
    public (double X, double Y) PointAt(double at)
    {
        double position = (at - Math.Floor(at)) * Count;
        int index = (int)Math.Floor(position) % Count;
        int next = (index + 1) % Count;
        double t = position - Math.Floor(position);
        return (
            Coordinates[index * 2] + (Coordinates[next * 2] - Coordinates[index * 2]) * t,
            Coordinates[index * 2 + 1] + (Coordinates[next * 2 + 1] - Coordinates[index * 2 + 1]) * t);
    }
}

public enum MapMarkerStyle
{
    Field,
    Leader,
    Player,
    SafetyCar
}

/// <summary>Something drawn on the map: a car at <see cref="At"/> laps (only the fraction matters).</summary>
public sealed record MapMarker(double At, string Text, MapMarkerStyle Style);

/// <summary>
/// Track maps drawn in the terminal with braille dots (two by four per
/// character, so the outline keeps its real proportions), corner names placed
/// where they fit, and cars as markers along the lap.
/// </summary>
public static partial class TrackMaps
{
    /// <summary>A plain oval for demo races and circuits without a traced outline.</summary>
    public static TrackShape Test { get; } = BuildTestTrack();

    public static TrackShape For(string? code) =>
        code is not null && Shapes.TryGetValue(code, out TrackShape? shape) ? shape : Test;

    public static bool HasOutline(string? code) => code is not null && Shapes.ContainsKey(code);

    /// <summary>
    /// The map as <paramref name="height"/> lines of markup, each exactly
    /// <paramref name="width"/> characters wide.
    /// </summary>
    public static IReadOnlyList<string> Render(
        Theme theme,
        TrackShape shape,
        int width,
        int height,
        IReadOnlyList<MapMarker>? markers = null,
        bool labels = true)
    {
        width = Math.Max(4, width);
        height = Math.Max(2, height);
        int dotsWide = width * 2;
        int dotsHigh = height * 4;
        var dots = new bool[dotsWide, dotsHigh];
        double scale = Math.Min((dotsWide - 2) / shape.Aspect, dotsHigh - 2);
        double left = (dotsWide - shape.Aspect * scale) / 2;
        double top = (dotsHigh - scale) / 2;

        (double X, double Y) Dot((double X, double Y) point) =>
            (left + point.X * shape.Aspect * scale, top + point.Y * scale);

        // Trace the outline in small steps so no dot is skipped.
        int steps = shape.Count * 24;
        for (int step = 0; step <= steps; step++)
        {
            (double x, double y) = Dot(shape.PointAt(step / (double)steps));
            int column = Math.Clamp((int)Math.Round(x), 0, dotsWide - 1);
            int row = Math.Clamp((int)Math.Round(y), 0, dotsHigh - 1);
            dots[column, row] = true;
        }

        var cells = new string?[width, height];
        var used = new bool[width, height];
        for (int column = 0; column < width; column++)
        {
            for (int row = 0; row < height; row++)
            {
                int bits = 0;
                for (int dx = 0; dx < 2; dx++)
                {
                    for (int dy = 0; dy < 4; dy++)
                    {
                        if (dots[column * 2 + dx, row * 4 + dy])
                        {
                            bits |= BrailleBit(dx, dy);
                        }
                    }
                }

                if (bits != 0)
                {
                    used[column, row] = true;
                    cells[column, row] = theme.Ascii ? "." : ((char)(0x2800 + bits)).ToString();
                }
            }
        }

        (int Column, int Row) Cell(double at)
        {
            (double x, double y) = Dot(shape.PointAt(at));
            return (Math.Clamp((int)(x / 2), 0, width - 1), Math.Clamp((int)(y / 4), 0, height - 1));
        }

        if (labels)
        {
            PlaceLabels(theme, shape, cells, used, width, height, Cell);
        }

        (int lineColumn, int lineRow) = Cell(0);
        cells[lineColumn, lineRow] = theme.Good(theme.Ascii ? "|" : "▮");

        // Lower priority first, so your cars and the safety car end up on top.
        foreach (MapMarker marker in (markers ?? Array.Empty<MapMarker>()).OrderBy(marker => marker.Style))
        {
            (int column, int row) = Cell(marker.At);
            string text = marker.Style == MapMarkerStyle.Field && theme.Ascii ? "o" : marker.Text;
            for (int index = 0; index < text.Length && column + index < width; index++)
            {
                string glyph = text[index].ToString();
                cells[column + index, row] = marker.Style switch
                {
                    MapMarkerStyle.Player => theme.Good(glyph),
                    MapMarkerStyle.SafetyCar => theme.Bad(glyph),
                    MapMarkerStyle.Leader => theme.Header(glyph),
                    _ => theme.Section(glyph)
                };
            }
        }

        var lines = new List<string>(height);
        for (int row = 0; row < height; row++)
        {
            var line = new System.Text.StringBuilder();
            for (int column = 0; column < width; column++)
            {
                line.Append(cells[column, row] ?? " ");
            }

            lines.Add(line.ToString());
        }

        return lines;
    }

    /// <summary>
    /// A large map with the lap's three sectors in three shades and START at
    /// the line (design board 42). <paramref name="sectorEnds"/> holds where
    /// each sector ends, as a fraction of the lap.
    /// </summary>
    public static IReadOnlyList<string> RenderSectors(
        Theme theme,
        TrackShape shape,
        int width,
        int height,
        IReadOnlyList<double> sectorEnds)
    {
        width = Math.Max(4, width);
        height = Math.Max(2, height);
        int dotsWide = width * 2;
        int dotsHigh = height * 4;
        // The track is three dots wide where there is room for it.
        int thick = height >= 14 ? 1 : 0;
        // Room at the edges for the thicker line, and for a name above and below it.
        int marginY = height >= 14 ? 6 : 1;
        // Names go beside the track, so a wide map leaves some room for them on both sides.
        int marginX = width >= 40 ? 14 : 2;
        double scale = Math.Min((dotsWide - marginX * 2) / shape.Aspect, dotsHigh - marginY * 2);
        double left = (dotsWide - shape.Aspect * scale) / 2;
        double top = (dotsHigh - scale) / 2;
        (double X, double Y) Dot(double at)
        {
            (double x, double y) = shape.PointAt(at);
            return (left + x * shape.Aspect * scale, top + y * scale);
        }

        var bits = new int[width, height];
        var sectors = new int[width, height];
        var track = new List<(int Column, int Row, double Lap)>();
        int steps = shape.Count * 24;
        for (int step = 0; step < steps; step++)
        {
            double at = step / (double)steps;
            int sector = 1 + sectorEnds.TakeWhile(end => at >= end).Count();
            (double x, double y) = Dot(at);
            for (int dx = -thick; dx <= thick; dx++)
            {
                for (int dy = -thick; dy <= thick; dy++)
                {
                    int column = Math.Clamp((int)Math.Round(x) + dx, 0, dotsWide - 1);
                    int row = Math.Clamp((int)Math.Round(y) + dy, 0, dotsHigh - 1);
                    bits[column / 2, row / 4] |= BrailleBit(column % 2, row % 4);
                    // Where two sectors share a character, the earlier one keeps it.
                    if (sectors[column / 2, row / 4] == 0)
                    {
                        sectors[column / 2, row / 4] = sector;
                        track.Add((column / 2, row / 4, at));
                    }
                }
            }
        }

        var cells = new string?[width, height];
        for (int column = 0; column < width; column++)
        {
            for (int row = 0; row < height; row++)
            {
                if (bits[column, row] != 0)
                {
                    cells[column, row] = SectorInk(theme, sectors[column, row], (char)(0x2800 + bits[column, row]));
                }
            }
        }

        (int Column, int Row) Cell(double at)
        {
            (double x, double y) = Dot(at);
            return (Math.Clamp((int)(x / 2), 0, width - 1), Math.Clamp((int)(y / 4), 0, height - 1));
        }

        PlaceName(new TrackCorner("START", 0), Cell(0), cells, track, theme.Good);
        foreach (TrackCorner corner in shape.Corners)
        {
            PlaceName(corner, Cell(corner.At), cells, track, theme.Lit);
        }

        (int lineColumn, int lineRow) = Cell(0);
        cells[lineColumn, lineRow] = theme.Good(theme.Ascii ? "|" : "▮");
        return Enumerable.Range(0, height)
            .Select(row => string.Concat(Enumerable.Range(0, width).Select(column => cells[column, row] ?? " ")))
            .ToArray();
    }

    /// <summary>A sector's shade on the map; without Unicode each sector has its own character.</summary>
    public static string SectorInk(Theme theme, int sector, char glyph) => sector switch
    {
        1 => theme.Header(theme.Ascii ? "#" : glyph.ToString()),
        2 => theme.Lit(theme.Ascii ? "+" : glyph.ToString()),
        _ => theme.Muted(theme.Ascii ? "." : glyph.ToString())
    };

    /// <summary>Corner names outside the track, beside their corner, where they fit without touching anything.</summary>
    private static void PlaceLabels(
        Theme theme,
        TrackShape shape,
        string?[,] cells,
        bool[,] used,
        int width,
        int height,
        Func<double, (int Column, int Row)> cell)
    {
        (int centreColumn, int centreRow) = (width / 2, height / 2);
        foreach (TrackCorner corner in shape.Corners)
        {
            (int column, int row) = cell(corner.At);
            string name = corner.Name;
            bool right = column >= centreColumn;
            int[] rows = row >= centreRow ? new[] { row, row + 1, row - 1 } : new[] { row, row - 1, row + 1 };
            foreach (bool toRight in new[] { right, !right })
            {
                bool placed = false;
                foreach (int candidateRow in rows)
                {
                    int start = toRight ? column + 2 : column - 1 - name.Length;
                    if (candidateRow < 0 || candidateRow >= height || start < 0 || start + name.Length > width)
                    {
                        continue;
                    }

                    bool free = true;
                    for (int x = start - 1; x <= start + name.Length && free; x++)
                    {
                        if (x >= 0 && x < width && used[x, candidateRow])
                        {
                            free = false;
                        }
                    }

                    if (!free)
                    {
                        continue;
                    }

                    for (int index = 0; index < name.Length; index++)
                    {
                        cells[start + index, candidateRow] = theme.Muted(name[index].ToString());
                        used[start + index, candidateRow] = true;
                    }

                    placed = true;
                    break;
                }

                if (placed)
                {
                    break;
                }
            }
        }
    }

    /// <summary>
    /// A name as close to its corner as it fits, on any side. It must be
    /// nearer to that corner than to any other part of the track, or it would
    /// name the wrong place; if there is no such spot it is left out.
    /// </summary>
    private static void PlaceName(TrackCorner corner, (int Column, int Row) at, string?[,] cells, IReadOnlyList<(int Column, int Row, double Lap)> track, Func<string, string> ink)
    {
        const int reachColumns = 9;
        const int reachRows = 4;
        const double sameCorner = 0.07;
        int width = cells.GetLength(0);
        int height = cells.GetLength(1);
        int length = corner.Name.Length;

        // A character is about twice as tall as it is wide.
        static double Distance(int start, int length, int row, int column, int otherRow)
        {
            double across = Math.Max(0, Math.Max(start - column, column - (start + length - 1)));
            double down = (row - otherRow) * 2;
            return Math.Sqrt(across * across + down * down);
        }

        (int Start, int Row)? best = null;
        double bestDistance = double.MaxValue;
        for (int row = Math.Max(0, at.Row - reachRows); row <= Math.Min(height - 1, at.Row + reachRows); row++)
        {
            for (int start = Math.Max(0, at.Column - reachColumns - length); start <= Math.Min(width - length, at.Column + reachColumns); start++)
            {
                double distance = Distance(start, length, row, at.Column, at.Row);
                // One free character on both sides keeps the name off the track and off other names.
                if (distance >= bestDistance ||
                    Enumerable.Range(start - 1, length + 2).Any(column => column >= 0 && column < width && cells[column, row] is not null))
                {
                    continue;
                }

                double toCorner = double.MaxValue;
                double toOtherPart = double.MaxValue;
                foreach ((int column, int other, double lap) in track)
                {
                    double gap = Distance(start, length, row, column, other);
                    double apart = Math.Abs(lap - corner.At);
                    if (Math.Min(apart, 1 - apart) <= sameCorner)
                    {
                        toCorner = Math.Min(toCorner, gap);
                    }
                    else
                    {
                        toOtherPart = Math.Min(toOtherPart, gap);
                    }
                }

                // A name halfway between two parts of the track could mean either.
                if (toCorner < toOtherPart)
                {
                    (best, bestDistance) = ((start, row), distance);
                }
            }
        }

        if (best is var (labelStart, labelRow))
        {
            for (int index = 0; index < length; index++)
            {
                cells[labelStart + index, labelRow] = ink(corner.Name[index].ToString());
            }
        }
    }

    /// <summary>Braille dot numbering: columns of 1-2-3-7 and 4-5-6-8.</summary>
    internal static int BrailleBit(int dx, int dy) => (dx, dy) switch
    {
        (0, 0) => 0x01,
        (0, 1) => 0x02,
        (0, 2) => 0x04,
        (0, 3) => 0x40,
        (1, 0) => 0x08,
        (1, 1) => 0x10,
        (1, 2) => 0x20,
        _ => 0x80
    };

    private static TrackShape BuildTestTrack()
    {
        // A stadium: two straights joined by half circles, clockwise from the line.
        const int Count = 120;
        var coordinates = new List<double>(Count * 2);
        double straight = 1.2;
        double perimeter = 2 * straight + 2 * Math.PI * 0.5;
        for (int index = 0; index < Count; index++)
        {
            double distance = perimeter * index / Count;
            double x;
            double y;
            if (distance < straight / 2)
            {
                (x, y) = (0.5 + straight / 2 + distance, 0);
            }
            else if ((distance -= straight / 2) < Math.PI * 0.5)
            {
                double angle = -Math.PI / 2 + distance / 0.5;
                (x, y) = (0.5 + straight + 0.5 * Math.Cos(angle), 0.5 + 0.5 * Math.Sin(angle));
            }
            else if ((distance -= Math.PI * 0.5) < straight)
            {
                (x, y) = (0.5 + straight - distance, 1);
            }
            else if ((distance -= straight) < Math.PI * 0.5)
            {
                double angle = Math.PI / 2 + distance / 0.5;
                (x, y) = (0.5 + 0.5 * Math.Cos(angle), 0.5 + 0.5 * Math.Sin(angle));
            }
            else
            {
                (x, y) = (0.5 + distance - Math.PI * 0.5, 0);
            }

            coordinates.Add(x / (1 + straight));
            coordinates.Add(y);
        }

        return new TrackShape("TEST", 1 + straight, 4000, coordinates, new[] { new TrackCorner("TURN 1", 0.2), new TrackCorner("TURN 2", 0.7) });
    }
}
