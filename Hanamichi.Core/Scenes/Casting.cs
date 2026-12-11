using System.Globalization;
using System.Text.Json.Nodes;
using Hanamichi.Core.Cameras;
using Hanamichi.Core.Dances;
using Hanamichi.Core.Syntax;

namespace Hanamichi.Core.Scenes;

/// <summary>A `cast` line, bound: who, from which Shosa file and dancer, where and which way they begin, when, and how long their movement lasts.</summary>
public sealed record BoundCast(string Name, string File, string Dancer, Vec3 At, double Facing, double Starts, bool Loop, double Length, TextSpan Span, string? Seat = null);

/// <summary>
/// Puts the cast in the scene (DESIGN.md 6.3): each `cast` takes one dancer of a Shosa file and moves their whole path —
/// across the floor so that they begin `at` where it says, and round so that they begin facing the way it says — and
/// in time, so that they begin moving at `starts` (standing in their first pose until then; in their last after the end,
/// or round again with `loop`). The cast, with the dancers of a `dance` if there is one, make one <see cref="Dance"/>, which
/// everything after (the cameras, the checks, the sheet) takes as before. Hanamichi does not blend movements (1.8).
/// </summary>
public static class Casting
{
    private static string N(double value) => Math.Round(value, 2).ToString(CultureInfo.InvariantCulture);

    /// <summary>A cast-only scene counts in seconds: its dance has a tempo of 60, so a beat is a second (`bars` are refused).</summary>
    public const double SceneTempo = 60;

    private sealed class Loaded
    {
        public required CastSyntax Syntax;
        public required Dance Source;
        public required DanceFigure Figure;
        public required Vec3 Start;     // where the dancer begins in their file (the pelvis on the floor)
        public required double Facing;  // which way they begin facing there, in degrees
        public Vec3 At;
        public double FacingTo;
        public Vec3? Seat;       // `on chair`: where the hips sit, on the floor
    }

    /// <summary>How far the hips sit behind the front edge of a seat at most: the shins, upright under the knees, then clear its edge (DESIGN.md 6.4.2).</summary>
    public const double SeatFromEdge = 0.25;

    /// <summary>How far `left` or `right` sits from the middle of a wide seat (a sofa's two places).</summary>
    public const double SeatSide = 0.4;

    /// <summary>How high the hips (`pelvis`) are above the seat they sit on (Shosa's DESIGN.md 121).</summary>
    public const double HipsAboveSeat = 0.09;

    /// <summary>Where on a set piece someone sits, on the floor: its middle across (or a side), and at most <see cref="SeatFromEdge"/> behind its front.</summary>
    public static Vec3 SeatPoint(Shape shape, string? side)
    {
        double hd = shape.Depth / 2;
        double across = side is null ? 0 : (side == "left" ? 1 : -1) * Math.Max(0, Math.Min(SeatSide, shape.Width / 2 - SeatSide));
        return new Box(shape.Position, 0, 0, 0, shape.Yaw).ToWorld(across, 0, hd - Math.Min(hd, SeatFromEdge));
    }

    public static (Dance? Dance, List<BoundCast> Casts) Compose(SceneSyntax scene, Dance? dance, DanceSource? source, string? folder, double sceneEnd,
        IReadOnlyList<Shape> shapes, Action<string, DiagnosticSeverity, TextSpan, string> say)
    {
        var casts = new List<BoundCast>();
        if (scene.Casts.Count == 0 || source is null)
            return (dance, casts);

        var files = new Dictionary<string, DanceLoad>();
        var loaded = new List<Loaded>();
        var taken = new HashSet<string>(dance?.Figures.Select(f => f.Name) ?? []);
        foreach (var cast in scene.Casts)
        {
            if (!taken.Add(cast.Name.Value))
            {
                say("HM1031", DiagnosticSeverity.Error, cast.Name.Span, $"There is already someone named '{cast.Name.Value}' in the scene: give each one a name of their own.");
                continue;
            }
            if (shapes.Any(s => s.Name == cast.Name.Value))
            {
                say("HM1031", DiagnosticSeverity.Error, cast.Name.Span, $"'{cast.Name.Value}' is already the name of a set piece.");
                continue;
            }
            var file = cast.Clauses.File!.Value;
            if (!files.TryGetValue(file.Value, out var load))
                files[file.Value] = load = source(file.Value, folder);
            if (load.Problem is not null)
                say("HM1002", load.Dance is null ? DiagnosticSeverity.Error : DiagnosticSeverity.Warning, file.Span, load.Problem);
            if (load.Dance is not { } from)
                continue;
            DanceFigure? figure;
            if (cast.Clauses.Dancer is { } dancer)
            {
                figure = from.Figures.FirstOrDefault(f => f.Name == dancer.Value);
                if (figure is null)
                {
                    say("HM1030", DiagnosticSeverity.Error, dancer.Span, $"{file.Value} has no dancer '{dancer.Value}'. Its dancers: {string.Join(", ", from.Figures.Select(f => f.Name))}.");
                    continue;
                }
            }
            else if (from.Figures.Count == 1)
            {
                figure = from.Figures[0];
            }
            else
            {
                say("HM1030", DiagnosticSeverity.Error, cast.Name.Span, from.Figures.Count == 0
                    ? $"{file.Value} has no dancer."
                    : $"{file.Value} has {from.Figures.Count} dancers: say which one {cast.Name.Value} is (dancer {from.Figures[0].Name}). Its dancers: {string.Join(", ", from.Figures.Select(f => f.Name))}.");
                continue;
            }
            var reference = dance ?? loaded.FirstOrDefault()?.Source;
            if (reference is not null && !reference.Joints.SequenceEqual(from.Joints))
            {
                say("HM1032", DiagnosticSeverity.Error, file.Span, $"{file.Value} has another skeleton than the rest of the scene: its joints are not the same.");
                continue;
            }
            int pelvis = Math.Max(0, from.JointIndex("pelvis"));
            var start = figure.Joint(0, pelvis).Flat;
            double facing = FacingOf(from, figure, 0) is { } f0 ? Scene.Degrees(f0) : 0;
            loaded.Add(new Loaded { Syntax = cast, Source = from, Figure = figure, Start = start, Facing = facing });
        }
        if (loaded.Count == 0)
            return (dance, casts);

        // Where each begins first (a `facing taro` needs taro's place), then which way each faces.
        foreach (var c in loaded)
        {
            c.At = c.Syntax.Clauses.Place is { X: { } x, Z: { } z } ? new Vec3(x, 0, z) : c.Start;
            c.FacingTo = c.Facing;
            if (c.Syntax.Clauses.Place is { On: { } on } seatPlace)
                Sit(c, on, seatPlace, shapes, say);
        }
        foreach (var c in loaded)
        {
            var clauses = c.Syntax.Clauses;
            if (clauses.Place is { } place && place.X is null && place.On is null)
                say("HM1033", DiagnosticSeverity.Error, place.Span, "Someone in the cast stands on the floor (`at X Z`) or sits on a set piece (`on chair`), not `held`.");
            if (clauses.Facing is not { } facing)
                continue;
            if (c.Seat is not null)
            {
                say("HM1033", DiagnosticSeverity.Error, facing.Span, $"{c.Syntax.Name.Value} sits facing the way the {clauses.Place!.On!.Value.Value} faces: turn the set piece (`facing`), not them.");
                continue;
            }
            if (facing.Degrees is { } degrees)
            {
                c.FacingTo = degrees;
                continue;
            }
            string toward = facing.Toward!.Value.Value;
            Vec3? there = (loaded.FirstOrDefault(o => o.Syntax.Name.Value == toward) is { } who ? who.Seat ?? who.At : (Vec3?)null)
                ?? shapes.FirstOrDefault(s => s.Name == toward)?.Position
                ?? (dance?.Figures.FirstOrDefault(f => f.Name == toward) is { } other ? other.Joint(0, Math.Max(0, dance.JointIndex("pelvis"))).Flat : null);
            if (there is null)
            {
                say("HM1007", DiagnosticSeverity.Error, facing.Toward.Value.Span, $"There is no one or no set piece named '{toward}' to face. "
                    + $"The cast: {string.Join(", ", loaded.Select(o => o.Syntax.Name.Value))}" + (shapes.Count > 0 ? $"; the set: {string.Join(", ", shapes.Select(s => s.Name))}." : "."));
                continue;
            }
            if (toward == c.Syntax.Name.Value || (there.Value - c.At).Flat.Length < 1e-6)
            {
                say("HM1033", DiagnosticSeverity.Error, facing.Span, $"{c.Syntax.Name.Value} cannot face {toward}: they stand in the same place.");
                continue;
            }
            c.FacingTo = Scene.Degrees((there.Value - c.At).Flat);
        }

        // One time for all: the dance's frames and tempo when there is one, else the first cast's frames at 60 beats a minute.
        double fps = dance?.Fps ?? loaded[0].Source.Fps;
        double end = Math.Max(sceneEnd, dance?.TotalSeconds ?? 0);
        foreach (var c in loaded)
            end = Math.Max(end, (c.Syntax.Clauses.Starts ?? 0) + Length(c.Source));
        int count = Math.Max(1, (int)Math.Ceiling(end * fps - 1e-6) + 1);

        var figures = new List<DanceFigure>(dance?.Figures ?? []);
        var clipFigures = new JsonArray();
        if (dance?.ClipJson is { } danceClip && JsonNode.Parse(danceClip)?["figures"] is JsonArray own)
            foreach (var f in own)
                clipFigures.Add(f?.DeepClone());
        foreach (var c in loaded)
        {
            var clauses = c.Syntax.Clauses;
            double starts = clauses.Starts ?? 0, length = Length(c.Source);
            bool loop = clauses.Loop || c.Source.Loop;
            double turn = c.FacingTo - c.Facing;
            double cos = Math.Cos(turn * Math.PI / 180), sin = Math.Sin(turn * Math.PI / 180);
            Vec3 Move(Vec3 p)
            {
                var d = p - c.Start;
                return new Vec3(c.At.X + d.X * cos + d.Z * sin, p.Y, c.At.Z - d.X * sin + d.Z * cos);
            }
            // The frame of their file (a fraction: between two frames) at each frame of the scene.
            var moments = new double[count];
            for (int f = 0; f < count; f++)
            {
                double u = f / fps - starts;
                if (u < 0)
                    u = 0;
                else if (u > length)
                    u = loop && length > 0 ? u % length : length;
                moments[f] = u * c.Source.Fps;
            }
            int last = c.Figure.Frames.Count - 1;
            float[] Sample(IReadOnlyList<float[]> frames, double at)
            {
                int i = Math.Clamp((int)Math.Floor(at), 0, last), j = Math.Min(last, i + 1);
                double k = Math.Clamp(at - i, 0, 1);
                var a = frames[i];
                var b = frames[j];
                var r = new float[a.Length];
                for (int n = 0; n < a.Length; n++)
                    r[n] = (float)(a[n] + (b[n] - a[n]) * k);
                return r;
            }
            var frames = new List<float[]>(count);
            for (int f = 0; f < count; f++)
            {
                var raw = Sample(c.Figure.Frames, moments[f]);
                for (int j = 0; j + 2 < raw.Length; j += 3)
                {
                    var p = Move(new Vec3(raw[j], raw[j + 1], raw[j + 2]));
                    raw[j] = (float)p.X;
                    raw[j + 1] = (float)p.Y;
                    raw[j + 2] = (float)p.Z;
                }
                frames.Add(raw);
            }
            string name = c.Syntax.Name.Value;
            figures.Add(new DanceFigure(name, frames));
            clipFigures.Add(ClipFigure(c, name, frames, moments, fps, turn, identity: starts == 0 && Math.Abs(fps - c.Source.Fps) < 1e-9 && (end <= length + 1e-9)));

            if (!loop && starts + length < end - 0.05)
                say("HM1027", DiagnosticSeverity.Info, c.Syntax.Name.Span,
                    $"{name}'s movement ends at {N(starts + length)} s; to the end of the scene ({N(end)} s) they stand in their last pose. Write `loop` to go round again.");
            casts.Add(new BoundCast(name, c.Syntax.Clauses.File!.Value.Value, c.Figure.Name, c.At, c.FacingTo, starts, loop, length, c.Syntax.Span,
                c.Seat is null ? null : string.Join(' ', new[] { c.Syntax.Clauses.Place!.On!.Value.Value, c.Syntax.Clauses.Place.Side?.Value }.OfType<string>())));
        }

        var first = dance ?? loaded[0].Source;
        Dance composed;
        if (dance is not null)
        {
            composed = new Dance(dance.Title, fps, Math.Max(dance.TotalBeats, dance.BeatAt(end)), dance.Tempos, dance.Meters, dance.Joints, figures, dance.Music, dance.Bones)
            {
                ClipJson = ClipOf(dance.ClipJson ?? loaded[0].Source.ClipJson, clipFigures, null),
                File = dance.File,
                Loop = false,
            };
        }
        else
        {
            composed = new Dance(first.Title, fps, end, [new TempoChange(0, SceneTempo)], [new MeterChange(0, 4)], first.Joints, figures, null, first.Bones)
            {
                ClipJson = ClipOf(first.ClipJson, clipFigures, end),
                File = first.File,
                Loop = false,
                InSeconds = true,
            };
        }
        return (composed, casts);
    }

    /// <summary>
    /// `cast hanako "x.shosa" on chair [left|right]` (DESIGN.md 6.4.2): the dancer sits down somewhere in their file
    /// (`height { sit(0.45m) }`); the whole path is moved and turned so that, seated, their hips are over the seat
    /// (<see cref="SeatPoint"/>) and they face the way the set piece faces. Wherever they walk before and after goes with it.
    /// </summary>
    private static void Sit(Loaded c, Located<string> on, PlaceSyntax place, IReadOnlyList<Shape> shapes, Action<string, DiagnosticSeverity, TextSpan, string> say)
    {
        string name = c.Syntax.Name.Value;
        if (shapes.FirstOrDefault(s => s.Name == on.Value) is not { } shape)
        {
            say("HM1007", DiagnosticSeverity.Error, on.Span, $"There is no set piece named '{on.Value}' to sit on."
                + (shapes.Count > 0 ? $" The set: {string.Join(", ", shapes.Select(s => s.Name))}." : ""));
            return;
        }
        int pelvis = Math.Max(0, c.Source.JointIndex("pelvis"));
        var frames = c.Figure.Frames;
        int seated = 0;
        for (int f = 1; f < frames.Count; f++)
            if (c.Figure.Joint(f, pelvis).Y < c.Figure.Joint(seated, pelvis).Y - 1e-4)
                seated = f;
        double low = c.Figure.Joint(seated, pelvis).Y;
        // Seated: the hips well below a straight leg (they may sit from the first frame, so not "lower than at first").
        int hip = c.Source.JointIndex("leftHip"), knee = c.Source.JointIndex("leftKnee"), ankle = c.Source.JointIndex("leftAnkle");
        bool sits = hip >= 0 && knee >= 0 && ankle >= 0
            ? low - c.Figure.Joint(seated, ankle).Y < 0.75 * ((c.Figure.Joint(seated, hip) - c.Figure.Joint(seated, knee)).Length + (c.Figure.Joint(seated, knee) - c.Figure.Joint(seated, ankle)).Length)
            : c.Figure.Joint(0, pelvis).Y - low > 0.2;
        if (!sits)
        {
            say("HM1044", DiagnosticSeverity.Error, on.Span, $"{name} never sits down in {c.Syntax.Clauses.File!.Value.Value}: write `height {{ sit(0.45m) }}` for {c.Figure.Name} there (the seat's height in the brackets).");
            return;
        }
        // The first frame they are down (not the deepest point of a sway), so the seat is where they settle.
        for (int f = 0; f <= seated; f++)
            if (c.Figure.Joint(f, pelvis).Y <= low + 0.01)
            {
                seated = f;
                break;
            }
        double sitsAt = low - HipsAboveSeat;
        if (Math.Abs(sitsAt - shape.Top) > 0.04)
            say("HM1044", DiagnosticSeverity.Warning, on.Span,
                $"{name} sits on a seat {N(sitsAt)} m high in their file, but the {shape.Name}'s is {N(shape.Top)} m: write sit({N(shape.Top)}m) there, or `height` on the {shape.Name}.");

        string? side = place.Side?.Value;
        if (side is not null && Math.Min(SeatSide, shape.Width / 2 - SeatSide) <= 0)
            say("HM1044", DiagnosticSeverity.Warning, place.Side!.Value.Span, $"The {shape.Name} ({N(shape.Width)} m wide) seats one: {name} sits in its middle.");
        var seat = SeatPoint(shape, side);
        double facingSeated = FacingOf(c.Source, c.Figure, seated) is { } fs ? Scene.Degrees(fs) : c.Facing;
        double turn = shape.Yaw - facingSeated;
        double cos = Math.Cos(turn * Math.PI / 180), sin = Math.Sin(turn * Math.PI / 180);
        var d = c.Figure.Joint(seated, pelvis).Flat - c.Start;
        c.FacingTo = c.Facing + turn;
        c.At = new Vec3(seat.X - (d.X * cos + d.Z * sin), 0, seat.Z - (-d.X * sin + d.Z * cos));
        c.Seat = seat;
    }

    /// <summary>How long a dance's movement lasts, in seconds: its frames (a cast is moved frame by frame).</summary>
    private static double Length(Dance dance) =>
        dance.Figures.Count == 0 ? 0 : Math.Max(0, dance.Figures.Max(f => f.Frames.Count) - 1) / dance.Fps;

    /// <summary>Which way a figure faces at a frame, on the floor: square to its hips and shoulders.</summary>
    internal static Vec3? FacingOf(Dance dance, DanceFigure figure, int frame)
    {
        var across = Vec3.Zero;
        int lh = dance.JointIndex("leftHip"), rh = dance.JointIndex("rightHip"), ls = dance.JointIndex("leftShoulder"), rs = dance.JointIndex("rightShoulder");
        if (lh >= 0 && rh >= 0)
            across += figure.Joint(frame, lh) - figure.Joint(frame, rh);
        if (ls >= 0 && rs >= 0)
            across += figure.Joint(frame, ls) - figure.Joint(frame, rs);
        var facing = across.Flat.Cross(Vec3.Up);
        return facing.Length < 1e-6 ? null : facing.Normalized();
    }

    /// <summary>
    /// The figure as the preview reads it (the clip's `figures`): the moved frames; the joint angles and a dressed
    /// figure's `turns` taken at the same moments, the hips turned with the path. Anything else a figure carries (a
    /// juggle, a mouth) counts frames of its own file: it is kept only when the scene's frames are the file's.
    /// </summary>
    private static JsonNode ClipFigure(Loaded c, string name, List<float[]> frames, double[] source, double fps, double turn, bool identity)
    {
        JsonObject figure = new();
        if (c.Source.ClipJson is { } json && JsonNode.Parse(json)?["figures"] is JsonArray all
            && all.FirstOrDefault(f => (string?)f?["name"] == c.Figure.Name) is JsonObject original)
        {
            if (identity)
                figure = (JsonObject)original.DeepClone();
            else if (original["angles"] is JsonArray angles)
                figure["angles"] = Resample(angles, source, null);
            if (original["turns"] is JsonArray turns)
                figure["turns"] = Resample(turns, source, (frame, values) => TurnHips(c, values, turn));
        }
        figure["id"] = name;
        figure["name"] = name;
        var array = new JsonArray();
        foreach (var frame in frames)
        {
            var row = new JsonArray();
            foreach (float v in frame)
                row.Add(Math.Round(v, 4));
            array.Add(row);
        }
        figure["frames"] = array;
        return figure;
    }

    /// <summary>A per-frame array of numbers, taken at <paramref name="source"/>'s moments (the nearest frame: quaternions are not blended here).</summary>
    private static JsonArray Resample(JsonArray values, double[] source, Func<int, double[], double[]>? change)
    {
        var result = new JsonArray();
        int last = values.Count - 1;
        for (int f = 0; f < source.Length; f++)
        {
            int i = Math.Clamp((int)Math.Round(source[f]), 0, Math.Max(0, last));
            if (last < 0 || values[i] is not JsonArray row)
            {
                result.Add(new JsonArray());
                continue;
            }
            var numbers = row.Select(v => v?.GetValue<double>() ?? 0).ToArray();
            if (change is not null)
                numbers = change(f, numbers);
            var copy = new JsonArray();
            foreach (double v in numbers)
                copy.Add(Math.Round(v, 5));
            result.Add(copy);
        }
        return result;
    }

    /// <summary>The hips' turn (relative to the world) turned about the upright by the cast's turn.</summary>
    private static double[] TurnHips(Loaded c, double[] values, double turn)
    {
        if (Math.Abs(turn) < 1e-9 || c.Source.ClipJson is null)
            return values;
        int hips = HipsIndex(c);
        if (hips < 0 || hips * 4 + 3 >= values.Length)
            return values;
        double half = turn * Math.PI / 360, qy = Math.Sin(half), qw = Math.Cos(half);
        double x = values[hips * 4], y = values[hips * 4 + 1], z = values[hips * 4 + 2], w = values[hips * 4 + 3];
        // (0, qy, 0, qw) · (x, y, z, w)
        values[hips * 4] = qw * x + qy * z;
        values[hips * 4 + 1] = qw * y + qy * w;
        values[hips * 4 + 2] = qw * z - qy * x;
        values[hips * 4 + 3] = qw * w - qy * y;
        return values;
    }

    private static int HipsIndex(Loaded c)
    {
        if (c.Source.ClipJson is not { } json || JsonNode.Parse(json)?["skeletonBones"] is not JsonArray bones)
            return -1;
        for (int i = 0; i < bones.Count; i++)
            if ((string?)bones[i] == "hips")
                return i;
        return -1;
    }

    /// <summary>
    /// The clip of the scene for the preview: the first file's clip with every figure of the scene. Its places in the
    /// Shosa source (spans, sections, marks) are left out: they point into another file. A cast-only scene has no song:
    /// its beats are seconds (<paramref name="seconds"/> long).
    /// </summary>
    private static string? ClipOf(string? json, JsonArray figures, double? seconds)
    {
        if (json is null || JsonNode.Parse(json) is not JsonObject clip)
            return null;
        clip["figures"] = figures;
        clip.Remove("spans");
        clip.Remove("sections");
        clip.Remove("marks");
        clip["loop"] = false;
        clip["inplace"] = false;
        if (seconds is { } s)
        {
            clip.Remove("music");
            clip["tempo"] = SceneTempo;
            clip["beatsPerBar"] = 4;
            clip["tempos"] = new JsonArray(new JsonObject { ["beat"] = 0, ["bpm"] = SceneTempo });
            clip["meters"] = new JsonArray(new JsonObject { ["beat"] = 0, ["beatsPerBar"] = 4 });
            clip["totalBeats"] = Math.Round(s, 4);
        }
        return clip.ToJsonString();
    }
}
