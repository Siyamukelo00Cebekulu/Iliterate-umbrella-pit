namespace PaddockMaster.Cli.RaceDisplay.Iso;

/// <summary>
/// The circuit as a model on a slab of park: road, kerbs, gravel and
/// barriers from the outline, with stands, a pit building and trees placed
/// where there is room. The same circuit always gets the same scenery.
/// </summary>
public sealed class IsoWorld
{
    private const double KerbBend = 7;
    private const double GravelBend = 9;
    private static readonly Rgb GrassDark = Rgb.Hex(0x263821);
    private static readonly Rgb GrassLight = Rgb.Hex(0x2b3f25);
    private static readonly Rgb Verge = Rgb.Hex(0x32482a);
    private static readonly Rgb Asphalt = Rgb.Hex(0x57585f);
    private static readonly Rgb RubberedIn = Rgb.Hex(0x4a4b52);
    private static readonly Rgb PitRoad = Rgb.Hex(0x3a3b41);
    private static readonly Rgb Paint = Rgb.Hex(0xc4c4be);
    private static readonly Rgb KerbRed = Rgb.Hex(0xc4342e);
    private static readonly Rgb Gravel = Rgb.Hex(0x786540);
    private static readonly Rgb GravelDark = Rgb.Hex(0x6f5d3a);
    private static readonly Rgb Amber = Rgb.Hex(0xffb000);
    private static readonly Rgb Barrier = Rgb.Hex(0x8e8e96);
    private static readonly Rgb Concrete = Rgb.Hex(0x5c5c64);
    private static readonly Rgb[] Crowd =
        new[] { 0xffb000, 0xc9503f, 0xd8d8d8, 0x3b78c4, 0x8a8a8a, 0xffd680, 0x5b5b60 }.Select(Rgb.Hex).ToArray();

    private readonly IsoTrack _track;
    private readonly bool _close;
    private readonly double _margin;
    private readonly double _runOff;
    private readonly double _half;
    private readonly bool[][] _wall;
    private readonly List<Item> _items = new();
    private readonly List<(double X, double Y)> _built = new();

    /// <summary>Something standing on the ground, drawn only when it can be seen.</summary>
    private sealed record Item(double X, double Y, double Reach, Action<IsoScene> Draw);

    /// <param name="close">Full detail for the camera that follows a car; without it, only what shows from far away.</param>
    public IsoWorld(IsoTrack track, bool close)
    {
        _track = track;
        _close = close;
        _margin = close ? 40 : 11;
        _half = track.RoadWidth / 2;
        _runOff = close ? 7 : 5;
        AddBuildings();
        AddTrees();
        AddGantry();
        _wall = new[] { 1, -1 }.Select(side => Enumerable.Range(0, track.Count).Select(index =>
        {
            double out_ = _half + _runOff;
            Point3 edge = Edge(index, side * out_);
            return track.DistanceTo(edge.X, edge.Y) > out_ - 1.2;
        }).ToArray()).ToArray();
    }

    /// <summary>The share of the lap either side of the line that is the pit straight.</summary>
    private const double PitStraight = 0.05;

    public void Draw(IsoScene scene)
    {
        DrawGround(scene);
        foreach (Item item in _items.Where(item => scene.Sees(item.X, item.Y, item.Reach)))
        {
            item.Draw(scene);
        }
    }

    // ---- Ground ----------------------------------------------------------------

    private void DrawGround(IsoScene scene)
    {
        double tile = _close ? 12 : 9;
        (double right, double bottom) = (_track.Width + _margin, _track.Height + _margin);
        scene.Ground((x, y) => x < -_margin || x > right || y < -_margin || y > bottom
            ? null
            : (((int)Math.Floor(x / tile) + (int)Math.Floor(y / tile)) & 1) == 0 ? GrassLight : GrassDark);

        // The cut edge of the slab.
        double depth = _close ? 14 : 9;
        foreach ((double low, double high, Rgb colour) in new[]
        {
            (-1d, 0d, Rgb.Hex(0x466438)),
            (-depth * 0.55, -1d, Rgb.Hex(0x684e30)),
            (-depth, -depth * 0.55, Rgb.Hex(0x4a3a2a))
        })
        {
            scene.Quad(new(-_margin, bottom, low), new(right, bottom, low), new(right, bottom, high), new(-_margin, bottom, high), colour);
            scene.Quad(new(right, -_margin, low), new(right, bottom, low), new(right, bottom, high), new(right, -_margin, high), colour.Lit(0.68));
        }

        int[] seen = Enumerable.Range(0, _track.Count)
            .Where(index => scene.Sees(_track.Points[index].X, _track.Points[index].Y, 30))
            .ToArray();
        void Ribbon(int index, double from, double to, Rgb colour, double lift) => scene.Quad(
            Edge(index, from), Edge(index + 1, from), Edge(index + 1, to), Edge(index, to), colour, lift);

        double kerb = _close ? 1.1 : 1.4;
        foreach (int index in seen)
        {
            double bend = _track.BendAt(index);
            Ribbon(index, -_half - _runOff * 0.8, _half + _runOff * 0.8, Verge, 0.001);
            if (Math.Abs(bend) > GravelBend)
            {
                int outside = bend > 0 ? -1 : 1;
                Ribbon(index, outside * _half, outside * (_half + _runOff * 0.75), ((index >> 1) & 1) == 1 ? Gravel : GravelDark, 0.002);
            }

            if (Math.Abs(bend) > KerbBend && !OnPitStraight(index))
            {
                Rgb colour = ((index / 2) & 1) == 1 ? KerbRed : Paint;
                Ribbon(index, _half, _half + kerb, colour, 0.003);
                Ribbon(index, -_half - kerb, -_half, colour, 0.003);
            }

            if (OnPitStraight(index))
            {
                Ribbon(index, _half + _runOff * 0.45, _half + _runOff * 0.95, PitRoad, 0.004);
            }

            Ribbon(index, -_half, _half, Asphalt, 0.005);
            if (_close)
            {
                double line = _track.LineAt(index) * _half * 0.62;
                Ribbon(index, line - 1.1, line + 1.1, RubberedIn, 0.006);
                Ribbon(index, -_half, -_half + 0.35, Paint, 0.007);
                Ribbon(index, _half - 0.35, _half, Paint, 0.007);
            }
        }

        DrawStartLine(scene);
        double height = _close ? 1 : 0.7;
        for (int side = 0; side < 2; side++)
        {
            foreach (int index in seen.Where(index => _wall[side][index] && _wall[side][(index + 1) % _track.Count]))
            {
                if (side == 0 && OnPitStraight(index))
                {
                    continue;
                }

                double at = (side == 0 ? 1 : -1) * (_half + _runOff);
                scene.Face(Edge(index, at), Edge(index + 1, at), Edge(index + 1, at, height), Edge(index, at, height), index / 8 % 4 == 0 ? Amber : Barrier);
            }
        }
    }

    private void DrawStartLine(IsoScene scene)
    {
        Func<double, double, double, Point3> place = Beside(0);
        double square = _close ? 1 : 1.5;
        for (int row = 0; row < 2; row++)
        {
            int column = 0;
            for (double across = -_half; across < _half - 0.01; across += square, column++)
            {
                double to = Math.Min(_half, across + square);
                scene.Quad(place(row * square, across, 0), place((row + 1) * square, across, 0), place((row + 1) * square, to, 0),
                    place(row * square, to, 0), ((row + column) & 1) == 1 ? Paint : Rgb.Hex(0x1a1a1c), 0.009);
            }
        }
    }

    private bool OnPitStraight(int index) =>
        index < PitStraight * _track.Count || index > (1 - PitStraight) * _track.Count;

    private Point3 Edge(int index, double across, double up = 0)
    {
        (double x, double y) = _track.Points[index % _track.Count];
        (double dx, double dy) = _track.Directions[index % _track.Count];
        return new Point3(x - dy * across, y + dx * across, up);
    }

    /// <summary>Local axes at a point of the lap: forward along the road, across it, and up.</summary>
    private Func<double, double, double, Point3> Beside(double lap, double distance = 0, int side = 1)
    {
        RoadSpot spot = _track.At(lap);
        (double cos, double sin) = (Math.Cos(spot.Heading), Math.Sin(spot.Heading));
        return (forward, across, up) =>
        {
            double out_ = (distance + across) * side;
            return new Point3(spot.X + forward * cos - out_ * sin, spot.Y + forward * sin + out_ * cos, up);
        };
    }

    // ---- Buildings and trees ---------------------------------------------------

    private void AddBuildings()
    {
        double size = _close ? 1 : 0.5;
        Build(0, 1, _half + _runOff + 1.5, 90 * size, 11 * size, PitBuilding);
        double stand = _half + _runOff + 1;
        foreach (double at in new[] { -0.045, 0, 0.045 })
        {
            Build(at, -1, stand, 42 * size, 9 * size, Stand);
        }

        // One stand on the outside of each of the busier corners.
        for (double at = 0.12; at < 0.9; at += 0.09)
        {
            RoadSpot spot = _track.At(at);
            Build(at, spot.Bend > 0 ? -1 : 1, stand + 1, 26 * size, 8 * size, Stand);
        }
    }

    private void Build(
        double lap,
        int side,
        double distance,
        double length,
        double depth,
        Action<IsoScene, Func<double, double, double, Point3>, double, double> draw)
    {
        Func<double, double, double, Point3> place = Beside(lap, distance, side);
        var floor = new List<(double X, double Y)>();
        for (double along = -length / 2; along <= length / 2; along += 2)
        {
            for (double back = 0; back <= depth; back += 2)
            {
                Point3 point = place(along, back, 0);
                floor.Add((point.X, point.Y));
            }
        }

        // Never on the road, off the slab or in another building.
        if (floor.Any(point => _track.DistanceTo(point.X, point.Y) < _half + 2 ||
                point.X < 1 - _margin || point.Y < 1 - _margin || point.X > _track.Width + _margin - 1 || point.Y > _track.Height + _margin - 1 ||
                _built.Any(other => Math.Abs(other.X - point.X) < 2 && Math.Abs(other.Y - point.Y) < 2)))
        {
            return;
        }

        _built.AddRange(floor);
        Point3 middle = place(0, depth / 2, 0);
        _items.Add(new Item(middle.X, middle.Y, length + depth + 8, scene => draw(scene, place, length, depth)));
    }

    private void Stand(IsoScene scene, Func<double, double, double, Point3> place, double length, double depth)
    {
        const int Rows = 5;
        double step = _close ? 1.05 : 0.8;
        double row = depth / Rows;
        double person = _close ? 0.9 : 1.2;
        for (int tier = 0; tier < Rows; tier++)
        {
            double top = (tier + 1) * step;
            Block(tier * row, (tier + 1) * row, 0, top, -length / 2, length / 2, Concrete);
            int pick = tier * 5;
            for (double at = -length / 2 + 0.4; at < length / 2 - person; at += person * 1.25)
            {
                pick = (pick * 31 + 17) % 101;
                if (pick % 6 != 0)
                {
                    Block((tier + 0.4) * row, (tier + 0.8) * row, top, top + person * 0.9, at, at + person * 0.8, Crowd[pick % Crowd.Length]);
                }
            }
        }

        double roof = Rows * step + (_close ? 3.6 : 2.2);
        Block(depth, depth + 0.5, 0, roof, -length / 2, length / 2, Rgb.Hex(0x46464e));
        Block(depth * 0.5, depth + 0.5, roof, roof + 0.5, -length / 2, length / 2, Rgb.Hex(0xb07a14));

        void Block(double near, double far, double low, double high, double from, double to, Rgb colour) =>
            scene.Solid(place, from, to, new(near, far, low, high), new(near, far, low, high), colour);
    }

    private void PitBuilding(IsoScene scene, Func<double, double, double, Point3> place, double length, double depth)
    {
        double height = _close ? 3 : 2;
        Block(0, depth, 0, height, -length / 2, length / 2, Rgb.Hex(0x686972));
        Block(-0.4, depth + 0.4, height, height + 0.4, -length / 2 - 0.4, length / 2 + 0.4, Rgb.Hex(0xa07014));
        double garage = length / 10;
        for (int index = 0; index < 10; index++)
        {
            double from = -length / 2 + index * garage;
            Block(depth * 0.3, depth * 0.75, height, height * 1.5, from + garage * 0.2, from + garage * 0.8,
                Rgb.Hex(index % 3 == 0 ? 0x3a6080 : 0x4a4e58));
            Block(-0.1, 0, 0, height * 0.8, from + garage * 0.12, from + garage * 0.88, Rgb.Hex(0x222328));
        }

        void Block(double near, double far, double low, double high, double from, double to, Rgb colour) =>
            scene.Solid(place, from, to, new(near, far, low, high), new(near, far, low, high), colour);
    }

    private void AddGantry()
    {
        Func<double, double, double, Point3> place = Beside(0);
        RoadSpot spot = _track.At(0);
        double reach = _half + 1.4;
        double height = _close ? 6.4 : 5;
        _items.Add(new Item(spot.X, spot.Y, 16, scene =>
        {
            foreach (int side in new[] { -1, 1 })
            {
                var post = new SolidEnd(side * reach - 0.3, side * reach + 0.3, 0, height);
                scene.Solid(place, -0.3, 0.3, post, post, Rgb.Hex(0x787880));
            }

            var beam = new SolidEnd(-reach, reach, height - 1.4, height);
            scene.Solid(place, -0.4, 0.4, beam, beam, Amber);
        }));
    }

    private void AddTrees()
    {
        // A fixed scatter of its own: scenery is not part of the race's dice.
        int state = 7;
        double Next() => (state = (int)(state * 16807L % 2147483647)) / 2147483647d;
        double step = _close ? 11 : 9;
        double clear = _half + _runOff + (_close ? 4 : 2.5);
        double room = _close ? 6 : 4;
        for (double x = 3 - _margin; x < _track.Width + _margin - 3; x += step)
        {
            for (double y = 3 - _margin; y < _track.Height + _margin - 3; y += step)
            {
                (double treeX, double treeY) = (x + Next() * step * 0.8, y + Next() * step * 0.8);
                double size = (_close ? 1.5 : 1.35) * (0.75 + Next() * 0.5);
                (double kind, double skip) = (Next(), Next());
                // Nor where a tree would stand in front of the road.
                if (skip < 0.25 || _track.DistanceTo(treeX, treeY) < clear ||
                    _track.DistanceTo(treeX - size * 4, treeY - size * 4) < _half + 1 ||
                    _built.Any(point => Math.Abs(point.X - treeX) < room && Math.Abs(point.Y - treeY) < room))
                {
                    continue;
                }

                Rgb leaves = Rgb.Hex(kind < 0.5 ? 0x2c542e : kind < 0.85 ? 0x366030 : 0x5c622c);
                _items.Add(new Item(treeX, treeY, 9, scene => Tree(scene, treeX, treeY, size, leaves)));
            }
        }
    }

    private static void Tree(IsoScene scene, double x, double y, double size, Rgb leaves)
    {
        Point3 Place(double forward, double left, double up) => new(x + forward, y + left, up);
        void Block(double half, double low, double high, Rgb colour) =>
            scene.Solid(Place, -half * size, half * size, new(-half * size, half * size, low * size, high * size),
                new(-half * size, half * size, low * size, high * size), colour);
        scene.Quad(Place(-0.4 * size, -1.9 * size, 0.02), Place(1.9 * size, -1.9 * size, 0.02), Place(1.9 * size, 0.8 * size, 0.02),
            Place(-0.4 * size, 0.8 * size, 0.02), Rgb.Hex(0x1c2a19), 0.01);
        Block(0.2, 0, 1.2, Rgb.Hex(0x523c26));
        Block(1.15, 1.0, 2.3, leaves);
        Block(0.85, 2.3, 3.3, leaves);
        Block(0.45, 3.3, 4.1, leaves);
    }
}
