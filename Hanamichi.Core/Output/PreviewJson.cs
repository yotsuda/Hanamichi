using System.Text;
using System.Text.Json;
using Hanamichi.Core.Cameras;
using Hanamichi.Core.Syntax;

namespace Hanamichi.Core.Output;

/// <summary>
/// What `hanamichi preview` writes: everything the preview of the VS Code extension draws, in one JSON
/// (DESIGN.md 3.3). The clip of the dance as `shosa clip` wrote it (the dancers are drawn from it as in
/// Shosa's preview), every shot with its time, its line in the source and its solved camera, and the
/// diagnostics. Offsets are into the text in UTF-16 code units (a C# string index, what VS Code counts).
/// </summary>
public static class PreviewJson
{
    public static string Write(HanamichiCompilation compilation)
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
            // How the film ends past its last shot (DESIGN.md 8.10): the MP4 holds the last picture, then fades to black.
            w.WriteStartObject("ending");
            w.WriteNumber("hold", R(bound.Ending.Hold));
            w.WriteNumber("fade", R(bound.Ending.Fade));
            w.WriteEndObject();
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
    private static void WriteScene(Utf8JsonWriter w, HanamichiCompilation compilation)
    {
        var bound = compilation.Bound;
        var set = bound.Scene;
        var dance = bound.Dance;
        if (!set.IsEmpty)
        {
            w.WriteStartObject("set");
            // On a stage (M5) the room is the stage's, which `stage` below draws.
            if (set.Room is { } room && bound.Stage is null)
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
        if (bound.Stage is { } stage)
            WriteStage(w, stage);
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

    /// <summary>
    /// The stage and its lights (M5, DESIGN.md 8.4): the deck, the floor, the screen, the haze, the trusses, and every
    /// fixture with what it gives at each frame of the clip — `frames` flat, 8 numbers a frame: level (0 to 1), red, green,
    /// blue (0 to 1), the point it aims at (x y z) and the beam's width (degrees, the whole cone). The screen's level and
    /// colour at each frame, 4 numbers a frame, in `screen.frames`.
    /// </summary>
    private static void WriteStage(Utf8JsonWriter w, Stages.Stage stage)
    {
        var show = stage.Show;
        w.WriteStartObject("stage");
        w.WriteNumber("width", R(stage.Deck.Width));
        w.WriteNumber("depth", R(stage.Deck.Depth));
        w.WriteNumber("up", R(stage.Deck.Up));
        w.WriteNumber("height", R(stage.Deck.Height));
        w.WriteStartObject("floor");
        w.WriteBoolean("gloss", stage.Floor.Gloss);
        w.WriteString("colour", Stages.LightColours.Hex(stage.Floor.Colour));
        if (stage.Floor.Pattern is { } pattern)
            w.WriteString("pattern", pattern);
        // The cues that change the pattern: [seconds, pattern] in order of time.
        w.WriteStartArray("changes");
        foreach (var (seconds, next) in stage.FloorChanges)
        {
            w.WriteStartArray();
            w.WriteNumberValue(R(seconds));
            w.WriteStringValue(next);
            w.WriteEndArray();
        }
        w.WriteEndArray();
        w.WriteEndObject();
        w.WriteNumber("haze", R(stage.Haze));
        if (stage.Starcloth is { } star)
            w.WriteString("starcloth", Stages.LightColours.Hex(star));
        // The song's beat at each frame, for what the page moves on the beat (the floor's pattern, the starcloth).
        w.WriteStartArray("beats");
        for (int f = 0; f < show.Frames; f++)
            w.WriteNumberValue(Math.Round(show.BeatAt(f), 3));
        w.WriteEndArray();
        // The bar at each frame (from 0, with how far into it), for what flashes on a bar's first beat.
        w.WriteStartArray("bars");
        for (int f = 0; f < show.Frames; f++)
            w.WriteNumberValue(Math.Round(show.BarAt(f), 3));
        w.WriteEndArray();
        w.WriteNumber("fps", R(show.Fps));
        if (stage.Screen is { } screen)
        {
            w.WriteStartObject("screen");
            if (screen.FullPath is { } path && File.Exists(path))
                w.WriteString("file", path);
            w.WriteStartArray("frames");
            for (int f = 0; f < show.Frames; f++)
            {
                var (level, colour) = show.Screen(f);
                w.WriteNumberValue(Math.Round(level, 3));
                w.WriteNumberValue(Math.Round(colour.X, 3));
                w.WriteNumberValue(Math.Round(colour.Y, 3));
                w.WriteNumberValue(Math.Round(colour.Z, 3));
            }
            w.WriteEndArray();
            w.WriteEndObject();
        }
        w.WriteStartArray("trusses");
        foreach (var truss in stage.Trusses)
        {
            w.WriteStartObject();
            w.WriteString("name", truss.Name);
            Vector(w, "middle", truss.Middle);
            w.WriteNumber("width", R(truss.Width));
            w.WriteEndObject();
        }
        w.WriteEndArray();
        w.WriteStartArray("fixtures");
        for (int u = 0; u < show.Units.Count; u++)
        {
            var unit = show.Units[u];
            w.WriteStartObject();
            w.WriteString("label", unit.Label);
            w.WriteString("kind", unit.Kind);
            w.WriteNumber("brightness", Stages.LightShow.Brightness(unit.Kind));
            Vector(w, "position", unit.Position);
            w.WriteStartArray("frames");
            for (int f = 0; f < show.Frames; f++)
            {
                var look = show.Look(u, f);
                w.WriteNumberValue(Math.Round(look.Level, 3));
                w.WriteNumberValue(Math.Round(look.Colour.X, 3));
                w.WriteNumberValue(Math.Round(look.Colour.Y, 3));
                w.WriteNumberValue(Math.Round(look.Colour.Z, 3));
                w.WriteNumberValue(Math.Round(look.Aim.X, 3));
                w.WriteNumberValue(Math.Round(look.Aim.Y, 3));
                w.WriteNumberValue(Math.Round(look.Aim.Z, 3));
                w.WriteNumberValue(Math.Round(look.Angle, 2));
            }
            w.WriteEndArray();
            w.WriteEndObject();
        }
        w.WriteEndArray();
        w.WriteEndObject();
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
