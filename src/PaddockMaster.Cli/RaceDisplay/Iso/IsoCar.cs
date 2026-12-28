namespace PaddockMaster.Cli.RaceDisplay.Iso;

/// <summary>An open-wheel car, 5.6 metres long and 2 wide, built from about 25 solids.</summary>
public static class IsoCar
{
    public const double Length = 5.6;
    public const double FarLength = 9;
    private static readonly Rgb Rubber = Rgb.Hex(0x26262a);
    private static readonly Rgb Sidewall = Rgb.Hex(0x18181b);
    private static readonly Rgb Rim = Rgb.Hex(0x303036);
    private static readonly Rgb Carbon = Rgb.Hex(0x1e1f24);
    private static readonly Rgb Shadow = Rgb.Hex(0x141518);

    public static void Draw(IsoScene scene, double x, double y, double heading, Rgb body, Rgb trim, Rgb tyre, double scale, double steer = 0)
    {
        double cos = Math.Cos(heading) * scale;
        double sin = Math.Sin(heading) * scale;
        Point3 Place(double forward, double left, double up) =>
            new(x + forward * cos + left * sin, y + forward * sin - left * cos, up * scale + 0.03);
        Point3 OnRoad(double forward, double left)
        {
            // The shadow falls a little to one side.
            Point3 under = Place(forward, left, 0);
            return new Point3(under.X + 0.30 * scale, under.Y - 0.25 * scale, 0.02);
        }

        void Part(double from, double to, double half, double bottom, double top, Rgb colour, double? frontHalf = null, double? frontBottom = null, double? frontTop = null) =>
            scene.Solid(Place, from, to, new(-half, half, bottom, top),
                new(-(frontHalf ?? half), frontHalf ?? half, frontBottom ?? bottom, frontTop ?? top), colour);

        scene.Quad(OnRoad(-2.8, -1), OnRoad(2.7, -1), OnRoad(2.7, 1), OnRoad(-2.8, 1), Shadow, 0.02);
        Part(-1.9, 1.0, 0.72, 0.08, 0.16, Carbon); // floor
        Part(0.9, 2.75, 0.34, 0.16, 0.62, body, 0.12, 0.16, 0.34); // nose
        Part(2.1, 2.76, 0.17, 0.3, 0.46, trim, 0.13, 0.2, 0.37); // nose tip
        Part(-0.5, 0.95, 0.38, 0.14, 0.64, body, 0.35); // tub
        foreach (int side in new[] { -1, 1 })
        {
            SolidEnd End(double inner, double outer, double bottom, double top) =>
                side > 0 ? new(inner, outer, bottom, top) : new(-outer, -inner, bottom, top);
            scene.Solid(Place, -1.75, 0.35, End(0.2, 0.42, 0.14, 0.36), End(0.3, 0.84, 0.16, 0.64), body); // sidepod
            scene.Solid(Place, -1.2, 0.3, End(0.3, 0.6, 0.44, 0.47), End(0.4, 0.8, 0.6, 0.67), trim);
            scene.Solid(Place, 2.2, 2.85, End(0.93, 1.0, 0.08, 0.38), End(0.93, 1.0, 0.08, 0.3), trim); // wing ends
            scene.Solid(Place, -2.75, -2.2, End(0.72, 0.8, 0.35, 1.02), End(0.72, 0.8, 0.35, 0.98), trim);
            scene.Solid(Place, 0.05, 0.95, End(0.2, 0.28, 0.84, 0.92), End(0.0, 0.08, 0.8, 0.88), Carbon); // halo
        }

        Part(-2.2, -0.45, 0.1, 0.3, 0.52, body, 0.24, 0.5, 1.0); // engine cover
        Part(-0.62, -0.38, 0.17, 0.8, 1.06, trim); // airbox
        Part(-0.35, 0.3, 0.24, 0.6, 0.68, Carbon); // cockpit
        Part(-0.2, 0.12, 0.15, 0.62, 0.92, trim); // helmet
        Part(2.3, 2.85, 1.0, 0.1, 0.17, body); // front wing
        Part(2.62, 2.85, 0.94, 0.08, 0.2, trim);
        Part(-2.75, -2.3, 0.78, 0.86, 0.96, body); // rear wing
        Part(-2.75, -2.62, 0.78, 0.92, 1.08, trim);
        Part(-2.6, -2.4, 0.06, 0.3, 0.9, Carbon);
        foreach ((double axle, double width, double radius) in new[] { (1.75, 0.34, 0.36), (-1.7, 0.42, 0.37) })
        {
            foreach (int side in new[] { -1, 1 })
            {
                Wheel(scene, Place, axle, side, width, radius, axle > 0 ? steer : 0, tyre);
            }
        }
    }

    /// <summary>A car from far away: a bright block in the team's colour, which is all a few pixels can say.</summary>
    public static void DrawFar(IsoScene scene, double x, double y, double heading, Rgb body)
    {
        (double cos, double sin) = (Math.Cos(heading), Math.Sin(heading));
        Point3 Place(double forward, double left, double up) =>
            new(x + forward * cos + left * sin, y + forward * sin - left * cos, up);
        var shadow = new SolidEnd(-3.6, 3.6, 0.1, 0.4);
        var shell = new SolidEnd(-2.4, 2.4, 0.4, 3);
        scene.Solid(Place, -FarLength / 2 - 1, FarLength / 2 + 1, shadow, shadow, Shadow);
        scene.Solid(Place, -FarLength / 2, FarLength / 2, shell, shell, body.Lit(1.25));
    }

    private static void Wheel(IsoScene scene, Func<double, double, double, Point3> place, double axle, int side, double width, double radius, double steer, Rgb tyre)
    {
        const int Spokes = 10;
        double cos = Math.Cos(steer);
        double sin = Math.Sin(steer);
        double inner = side * (1 - width);
        Point3 At(double angle, double left, double reach)
        {
            double forward = Math.Cos(angle) * reach;
            double across = left - side;
            return place(axle + forward * cos - across * sin, side + forward * sin + across * cos, radius + Math.Sin(angle) * reach);
        }

        for (int spoke = 0; spoke < Spokes; spoke++)
        {
            double a = spoke * Math.Tau / Spokes;
            double b = (spoke + 1) * Math.Tau / Spokes;
            scene.Face(At(a, inner, radius), At(b, inner, radius), At(b, side, radius), At(a, side, radius), Rubber);
            // The compound's colour is the ring painted on the sidewall.
            Ring(radius, radius * 0.72, Sidewall);
            Ring(radius * 0.72, radius * 0.46, tyre);
            Ring(radius * 0.46, 0, Rim);

            void Ring(double outer, double hole, Rgb colour) =>
                scene.Quad(At(a, side, outer), At(b, side, outer), At(b, side, hole), At(a, side, hole), colour);
        }
    }
}
