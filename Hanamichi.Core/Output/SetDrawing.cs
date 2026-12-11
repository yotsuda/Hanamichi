using Hanamichi.Core.Cameras;
using Hanamichi.Core.Dances;
using Hanamichi.Core.Scenes;
using Hanamichi.Core.Syntax;

namespace Hanamichi.Core.Output;

/// <summary>
/// The set in a picture of the sheet (M3, DESIGN.md 6.3): the walls (the windows pale, the doors darker), the set pieces
/// and the props, as grey faces filled into the canvas's depth buffer, so that the dancers drawn after them are hidden
/// behind a table or a wall. A storyboard in grey: the backdrop is not drawn (the preview and the MP4 show it).
/// </summary>
public static class SetDrawing
{
    private const uint WallColor = 0xE6E1D8, GlassColor = 0xDCE7F1, DoorColor = 0xC4B49C, PieceColor = 0xB9BFC7, PropColor = 0x98A3B0, EdgeColor = 0x7D8590;

    private static readonly Vec3 Light = new Vec3(0.4, 0.85, 0.5).Normalized();

    /// <summary>A face to fill: its corners in turn, its outward normal (null: seen from both sides, not shaded), its colour.</summary>
    private readonly record struct Face(Vec3[] Corners, Vec3? Normal, uint Color);

    /// <summary>Fills the set seen by <paramref name="camera"/> at a frame into the canvas (whose depth buffer it resets), then outlines the pieces.</summary>
    public static void Draw(Canvas canvas, CameraPose camera, Scene set, Dance? dance, int frame, Func<Vec3, (double X, double Y, double Depth)> at)
    {
        canvas.ResetDepth();
        if (set.IsEmpty)
            return;
        var faces = new List<Face>();
        var edges = new List<(Vec3 A, Vec3 B)>();
        if (set.Room is { } room)
        {
            foreach (var wall in Enum.GetValues<WallSide>().Where(room.HasWall))
            {
                var inward = Inward(wall);
                foreach (var (from, to, bottom, top) in room.Panels(wall))
                    faces.Add(new Face(Quad(room, wall, from, to, bottom, top), inward, WallColor));
                foreach (var o in room.Openings.Where(o => o.Wall == wall))
                    faces.Add(new Face(Quad(room, wall, o.At - o.Width / 2, o.At + o.Width / 2, o.Sill, Math.Min(room.Height, o.Sill + o.Height)), null, o.Door ? DoorColor : GlassColor));
            }
        }
        foreach (var shape in set.Shapes)
            foreach (var box in shape.Boxes)
                AddBox(box, PieceColor, faces, edges);
        foreach (var prop in set.Props)
            AddBox(set.PropBox(prop, dance, frame), PropColor, faces, edges);

        foreach (var face in faces)
        {
            var normal = face.Normal;
            if (normal is { } n && (face.Corners[0] - camera.Position).Dot(n) >= 0)
                continue;   // its back: the front faces of the same box hide it
            double shade = normal is { } m ? 0.74 + 0.26 * Math.Max(0, m.Dot(Light)) : 1;
            Fill(canvas, camera, face.Corners, Shade(face.Color, shade), at);
        }
        foreach (var (a, b) in edges)
        {
            var (pa, pb) = (camera.Project(a), camera.Project(b));
            if (pa.Depth < 0.1 || pb.Depth < 0.1)
                continue;
            var sa = at(a);
            var sb = at(b);
            canvas.Depth = Math.Min(sa.Depth, sb.Depth) + Math.Abs(sa.Depth - sb.Depth) / 2 - 0.02;
            canvas.Line(sa.X, sa.Y, sb.X, sb.Y, 1, EdgeColor);
        }
        canvas.Depth = null;
    }

    private static Vec3 Inward(WallSide wall) => wall switch
    {
        WallSide.North => new Vec3(0, 0, 1),
        WallSide.South => new Vec3(0, 0, -1),
        WallSide.East => new Vec3(-1, 0, 0),
        _ => new Vec3(1, 0, 0),
    };

    private static Vec3[] Quad(Room room, WallSide wall, double from, double to, double bottom, double top) =>
        [room.OnWall(wall, from, bottom), room.OnWall(wall, to, bottom), room.OnWall(wall, to, top), room.OnWall(wall, from, top)];

    private static void AddBox(Box box, uint color, List<Face> faces, List<(Vec3, Vec3)> edges)
    {
        foreach (var (corners, normal) in box.Faces())
            faces.Add(new Face(corners, normal, color));
        var c = box.Corners().ToArray();   // index bits: x (4), y (2), z (1)
        for (int i = 0; i < 8; i++)
            foreach (int bit in new[] { 1, 2, 4 })
                if ((i & bit) == 0)
                    edges.Add((c[i], c[i | bit]));
    }

    private static uint Shade(uint color, double k)
    {
        uint r = (uint)Math.Clamp(((color >> 16) & 0xFF) * k, 0, 255), g = (uint)Math.Clamp(((color >> 8) & 0xFF) * k, 0, 255), b = (uint)Math.Clamp((color & 0xFF) * k, 0, 255);
        return r << 16 | g << 8 | b;
    }

    /// <summary>A flat polygon, cut where it passes behind the camera (depth 0.05 m), filled as a fan of triangles.</summary>
    private static void Fill(Canvas canvas, CameraPose camera, Vec3[] corners, uint color, Func<Vec3, (double X, double Y, double Depth)> at)
    {
        const double near = 0.05;
        var kept = new List<Vec3>();
        for (int i = 0; i < corners.Length; i++)
        {
            var a = corners[i];
            var b = corners[(i + 1) % corners.Length];
            double da = (a - camera.Position).Dot(camera.Forward), db = (b - camera.Position).Dot(camera.Forward);
            if (da >= near)
                kept.Add(a);
            if ((da >= near) != (db >= near))
                kept.Add(a + (b - a) * ((near - da) / (db - da)));
        }
        if (kept.Count < 3)
            return;
        var points = kept.Select(at).ToList();
        for (int i = 1; i + 1 < points.Count; i++)
            canvas.FillTriangle(points[0], points[i], points[i + 1], color);
    }
}
