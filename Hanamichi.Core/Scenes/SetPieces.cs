using Hanamichi.Core.Cameras;
using Hanamichi.Core.Syntax;

namespace Hanamichi.Core.Scenes;

/// <summary>
/// The built-in set pieces (DESIGN.md 6.2, point 2): grey boxes with names, so that a room can be written in text alone.
/// Each is a few boxes (a table is its top and four legs), for hitting, hiding and drawing. `size` and `height` stretch
/// it, the seat and the top with it.
/// </summary>
public static class SetPieces
{
    /// <summary>The size of each piece when not written: width (across), depth (front to back), height, and the height of its top or seat.</summary>
    public static (double Width, double Depth, double Height, double Top) Default(string kind) => kind switch
    {
        "table" => (1.2, 0.7, 0.72, 0.72),
        "chair" => (0.45, 0.45, 0.9, 0.45),
        "sofa" => (1.8, 0.85, 0.85, 0.42),
        "shelf" => (0.8, 0.35, 1.8, 1.8),
        "bed" => (1.0, 2.0, 0.5, 0.5),
        "riser" => (2.0, 1.0, 0.4, 0.4),
        _ => (0.5, 0.5, 0.5, 0.5),
    };

    /// <summary>The rise of a step of `stairs` at most, and the tread when the depth is not written (M5).</summary>
    public const double StepRise = 0.2, StepTread = 0.28;

    /// <summary>
    /// `stairs at X Z [facing …] [size WxD]` (M5): from the stage's edge down to the audience's floor, <paramref name="drop"/>
    /// below. `at` is the middle of the top edge, `facing` the way down (front when not written).
    /// </summary>
    public static Shape Stairs(string name, Vec3 position, double yaw, double? width, double? depth, double drop, TextSpan span)
    {
        int steps = Math.Max(1, (int)Math.Ceiling(drop / StepRise - 1e-9));
        double w = width ?? 1.2, run = depth ?? steps * StepTread, tread = run / steps, rise = drop / steps;
        var boxes = new List<Box>();
        var local = new Box(position, 0, 0, 0, yaw);
        for (int k = 1; k <= steps; k++)
        {
            double top = -k * rise, z0 = (k - 1) * tread, z1 = k * tread;
            if (top <= -drop + 1e-9)
                break;   // the last step is the audience's floor
            var centre = local.ToWorld(0, (top - drop) / 2, (z0 + z1) / 2);
            boxes.Add(new Box(centre, w / 2, (top + drop) / 2, (z1 - z0) / 2, yaw));
        }
        // Its bounds stand on the audience's floor and reach up to the stage's.
        var middle = position + Scene.Heading(yaw) * (run / 2) - Vec3.Up * drop;
        return new Shape(name, "stairs", middle, yaw, w, run, drop, 0, boxes, span);
    }

    public static Shape Build(string kind, string name, Vec3 position, double yaw, double? width, double? depth, double? height, TextSpan span)
    {
        var d = Default(kind);
        double w = width ?? d.Width, dp = depth ?? d.Depth, h = height ?? d.Height;
        double top = d.Top * h / d.Height;
        var boxes = new List<Box>();
        // A box from (x0, y0, z0) to (x1, y1, z1) in the piece's own axes, the floor under its middle the origin.
        void Part(double x0, double x1, double y0, double y1, double z0, double z1)
        {
            var local = new Box(position, 0, 0, 0, yaw);
            var centre = local.ToWorld((x0 + x1) / 2, (y0 + y1) / 2, (z0 + z1) / 2);
            boxes.Add(new Box(centre, Math.Abs(x1 - x0) / 2, Math.Abs(y1 - y0) / 2, Math.Abs(z1 - z0) / 2, yaw));
        }
        double hw = w / 2, hd = dp / 2;
        void Legs(double legTop, double leg, double inset)
        {
            foreach (double sx in new[] { -1.0, 1.0 })
                foreach (double sz in new[] { -1.0, 1.0 })
                {
                    double cx = sx * (hw - inset - leg / 2), cz = sz * (hd - inset - leg / 2);
                    Part(cx - leg / 2, cx + leg / 2, 0, legTop, cz - leg / 2, cz + leg / 2);
                }
        }
        switch (kind)
        {
            case "table":
                Part(-hw, hw, top - 0.04, top, -hd, hd);
                Legs(top - 0.04, 0.05, 0.05);
                break;
            case "chair":
                Part(-hw, hw, top - 0.04, top, -hd, hd);
                Legs(top - 0.04, 0.04, 0.02);
                Part(-hw, hw, top, h, -hd, -hd + 0.04);   // the back, behind the seat (the front faces the way it faces)
                break;
            case "sofa":
                Part(-hw, hw, 0, top, -hd, hd);
                Part(-hw, hw, top, h, -hd, -hd + 0.2);
                Part(-hw, -hw + 0.15, top, top + 0.2, -hd + 0.2, hd);
                Part(hw - 0.15, hw, top, top + 0.2, -hd + 0.2, hd);
                break;
            default:   // shelf, bed, box: one box
                Part(-hw, hw, 0, h, -hd, hd);
                break;
        }
        return new Shape(name, kind, position, yaw, w, dp, h, top, boxes, span);
    }
}
