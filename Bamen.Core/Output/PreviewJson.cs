using System.Text;
using System.Text.Json;
using Bamen.Core.Cameras;
using Bamen.Core.Syntax;

namespace Bamen.Core.Output;

/// <summary>
/// What `bamen preview` writes: everything the preview of the VS Code extension draws, in one JSON
/// (DESIGN.md 3.3). The clip of the dance as `shosa clip` wrote it (the dancers are drawn from it as in
/// Shosa's preview), every shot with its time, its line in the source and its solved camera, and the
/// diagnostics. Offsets are into the text in UTF-16 code units (a C# string index, what VS Code counts).
/// </summary>
public static class PreviewJson
{
    public static string Write(BamenCompilation compilation)
    {
        var bound = compilation.Bound;
        using var stream = new MemoryStream();
        using (var w = new Utf8JsonWriter(stream, new JsonWriterOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
        {
            w.WriteStartObject();
            if (bound.Title is { } title)
                w.WriteString("title", title);
            if (bound.Dance?.File is { } file)
                w.WriteString("dance", file);
            w.WriteNumber("aspect", R(SolvedCamera.Aspect));
            w.WritePropertyName("clip");
            if (bound.Dance?.ClipJson is { } clip)
                w.WriteRawValue(clip, skipInputValidation: true);
            else
                w.WriteNullValue();

            w.WriteStartArray("shots");
            foreach (var c in compilation.Cameras)
            {
                var shot = c.Shot;
                w.WriteStartObject();
                w.WriteNumber("shot", shot.Number);
                w.WriteNumber("start", R(shot.Start));
                w.WriteNumber("end", R(shot.End));
                w.WriteNumber("src", shot.Syntax.Span.Start);
                w.WriteNumber("len", shot.Syntax.Span.Length);
                // What the stage says while it plays: "2  medium low  alice  dolly in".
                w.WriteString("label", Words.Label(shot, c.Over));
                w.WriteStartArray("look");
                foreach (string figure in shot.Look.Where(t => !t.IsThing).Select(t => t.Figure).Distinct())
                    w.WriteStringValue(figure);
                w.WriteEndArray();
                if (shot.Look.Any(t => t.IsThing))
                {
                    w.WriteStartArray("things");
                    foreach (var t in shot.Look.Where(t => t.IsThing))
                        w.WriteStringValue(t.Figure);
                    w.WriteEndArray();
                }
                if (c.Over is { } over)
                    w.WriteString("over", over.Figure);
                Vector(w, "position", c.Position);
                Vector(w, "aim", c.Aim);
                Vector(w, "up", c.Up);
                w.WriteNumber("verticalFov", R(c.VerticalFov));
                w.WriteNumber("focalLength", R(c.FocalLength));
                // How it stands to the line of action (DESIGN.md 5): the corner plan draws it, red when it crosses.
                var review = compilation.LineOf(c);
                if (review.HasLine)
                {
                    w.WriteStartObject("line");
                    w.WriteString("a", review.A);
                    w.WriteString("b", review.B);
                    w.WriteString("status", review.Status.ToString().ToLowerInvariant());
                    if (review.Against is { } against)
                        w.WriteNumber("against", against);
                    w.WriteString("text", PlanView.Describe(review));
                    w.WriteEndObject();
                }
                w.WriteStartArray("problems");
                foreach (string code in compilation.ProblemsOf(c).Select(d => d.Code).Distinct())
                    w.WriteStringValue(code);
                w.WriteEndArray();
                if (c.Moves)
                {
                    // A moving camera: [position, aim, up, verticalFov] flat, one array a frame from firstFrame.
                    w.WriteNumber("firstFrame", c.FirstFrame);
                    w.WriteStartArray("frames");
                    foreach (var pose in c.Poses)
                    {
                        w.WriteStartArray();
                        foreach (var v in new[] { pose.Position, pose.Aim, pose.Up })
                        {
                            w.WriteNumberValue(R(v.X));
                            w.WriteNumberValue(R(v.Y));
                            w.WriteNumberValue(R(v.Z));
                        }
                        w.WriteNumberValue(R(pose.VerticalFov));
                        w.WriteEndArray();
                    }
                    w.WriteEndArray();
                }
                w.WriteEndObject();
            }
            w.WriteEndArray();

            WriteScene(w, compilation);

            w.WriteStartArray("diagnostics");
            foreach (var d in compilation.Diagnostics)
            {
                w.WriteStartObject();
                w.WriteNumber("start", d.Span.Start);
                w.WriteNumber("length", d.Span.Length);
                w.WriteString("severity", d.Severity switch { DiagnosticSeverity.Error => "error", DiagnosticSeverity.Warning => "warning", _ => "info" });
                w.WriteString("code", d.Code);
                w.WriteString("message", d.Message);
                w.WriteEndObject();
            }
            w.WriteEndArray();
            w.WriteEndObject();
        }
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    /// <summary>
    /// The set, the backdrop and the lines spoken (M3), for the preview to build and the MP4 to show: the room (its
    /// walls as panels with the openings cut out), every box of the set pieces, each prop's model (its file, scale and
    /// the offset of its box from the model's origin) and where its box is at every frame (x y z yaw), and the lines.
    /// </summary>
    private static void WriteScene(Utf8JsonWriter w, BamenCompilation compilation)
    {
        var bound = compilation.Bound;
        var set = bound.Scene;
        var dance = bound.Dance;
        if (!set.IsEmpty)
        {
            w.WriteStartObject("set");
            if (set.Room is { } room)
            {
                w.WriteStartObject("room");
                w.WriteNumber("width", R(room.Width));
                w.WriteNumber("depth", R(room.Depth));
                w.WriteNumber("height", R(room.Height));
                w.WriteStartArray("walls");
                foreach (var wall in Enum.GetValues<WallSide>().Where(room.HasWall))
                {
                    w.WriteStartObject();
                    w.WriteString("side", wall.ToString().ToLowerInvariant());
                    w.WriteStartArray("panels");
                    foreach (var (from, to, bottom, top) in room.Panels(wall))
                        Quad(w, room.OnWall(wall, from, bottom), room.OnWall(wall, to, top));
                    w.WriteEndArray();
                    w.WriteStartArray("windows");
                    foreach (var o in room.Openings.Where(o => o.Wall == wall && !o.Door))
                        Quad(w, room.OnWall(wall, o.At - o.Width / 2, o.Sill), room.OnWall(wall, o.At + o.Width / 2, Math.Min(room.Height, o.Sill + o.Height)));
                    w.WriteEndArray();
                    w.WriteStartArray("doors");
                    foreach (var o in room.Openings.Where(o => o.Wall == wall && o.Door))
                        Quad(w, room.OnWall(wall, o.At - o.Width / 2, 0), room.OnWall(wall, o.At + o.Width / 2, Math.Min(room.Height, o.Height)));
                    w.WriteEndArray();
                    w.WriteEndObject();
                }
                w.WriteEndArray();
                w.WriteEndObject();
            }
            w.WriteStartArray("shapes");
            foreach (var shape in set.Shapes)
            {
                w.WriteStartObject();
                w.WriteString("name", shape.Name);
                w.WriteString("kind", shape.Kind);
                w.WriteStartArray("boxes");
                foreach (var box in shape.Boxes)
                    Box(w, box);
                w.WriteEndArray();
                w.WriteEndObject();
            }
            w.WriteEndArray();
            w.WriteStartArray("props");
            foreach (var prop in set.Props)
            {
                w.WriteStartObject();
                w.WriteString("name", prop.Name);
                if (prop.FullPath is { } path && File.Exists(path))
                    w.WriteString("file", path);
                w.WriteNumber("scale", R(prop.Scale));
                Vector(w, "size", new Vec3(prop.Width, prop.Height, prop.Depth));
                Vector(w, "offset", prop.Offset);
                // Where its box is at each frame of the clip: [x, y, z, yaw in degrees].
                w.WriteStartArray("frames");
                int count = dance is null ? 1 : Math.Max(1, dance.Figures.Count > 0 ? dance.Figures.Max(f => f.Frames.Count) : 1);
                for (int f = 0; f < count; f++)
                {
                    var box = set.PropBox(prop, dance, f);
                    w.WriteStartArray();
                    w.WriteNumberValue(R(box.Centre.X));
                    w.WriteNumberValue(R(box.Centre.Y));
                    w.WriteNumberValue(R(box.Centre.Z));
                    w.WriteNumberValue(R(box.Yaw));
                    w.WriteEndArray();
                }
                w.WriteEndArray();
                w.WriteEndObject();
            }
            w.WriteEndArray();
            if (set.Backdrop is { } backdrop && File.Exists(backdrop.FullPath))
            {
                w.WriteStartObject("backdrop");
                w.WriteString("file", backdrop.FullPath);
                w.WriteNumber("turn", R(backdrop.Turn));
                w.WriteEndObject();
            }
            w.WriteEndObject();
        }
        if (bound.Dialogue.Count > 0)
        {
            w.WriteStartArray("says");
            foreach (var say in bound.Dialogue)
            {
                w.WriteStartObject();
                w.WriteString("name", say.Name);
                w.WriteString("text", say.Text);
                w.WriteNumber("start", R(say.Start));
                w.WriteNumber("end", R(say.End));
                w.WriteNumber("src", say.Span.Start);
                w.WriteNumber("len", say.Span.Length);
                w.WriteEndObject();
            }
            w.WriteEndArray();
        }
    }

    /// <summary>An upright rectangle on a wall, from one corner to the opposite: [x0, y0, z0, x1, y1, z1].</summary>
    private static void Quad(Utf8JsonWriter w, Vec3 a, Vec3 b)
    {
        w.WriteStartArray();
        foreach (double v in new[] { a.X, a.Y, a.Z, b.X, b.Y, b.Z })
            w.WriteNumberValue(R(v));
        w.WriteEndArray();
    }

    /// <summary>A box: [cx, cy, cz, half x, half y, half z, yaw in degrees].</summary>
    private static void Box(Utf8JsonWriter w, Scenes.Box box)
    {
        w.WriteStartArray();
        foreach (double v in new[] { box.Centre.X, box.Centre.Y, box.Centre.Z, box.HalfX, box.HalfY, box.HalfZ, box.Yaw })
            w.WriteNumberValue(R(v));
        w.WriteEndArray();
    }

    private static double R(double value) => Math.Round(value, 4);

    private static void Vector(Utf8JsonWriter w, string name, Vec3 v)
    {
        w.WriteStartArray(name);
        w.WriteNumberValue(R(v.X));
        w.WriteNumberValue(R(v.Y));
        w.WriteNumberValue(R(v.Z));
        w.WriteEndArray();
    }
}
