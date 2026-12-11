using System.Globalization;
using Hanamichi.Core.Cameras;
using Hanamichi.Core.Dances;

namespace Hanamichi.Core.Output;

/// <summary>
/// The plan from above (DESIGN.md 1.6, 5.3): what `hanamichi plan` draws, and the small plan at the left of each row of
/// the sheet. The audience (+z) is at the bottom, +x to the right; a one-metre grid. Each dancer's path (the hips)
/// over the shot, a dot where they are when it begins and a tick the way they face; the dancers the shot looks at in
/// ink, the others grey. The line of action dashed, between its two dancers where they are when the shot begins. The
/// camera as the fan of its picture (a moving one: its path, and a faint fan where it begins); the camera of the shot
/// it is compared with, grey. A shot that crosses the line unsaid is red (HM3001), one that says `cross` orange, one
/// on the line grey.
/// </summary>
public static class PlanView
{
    public const uint Ink = 0x30343A, Faint = 0x9AA1AB, Other = 0xC2C7CF, Grid = 0xE6E9EE, LineColor = 0x7A4FBF,
        Crossed = 0xE0281F, OnPurpose = 0xEE8A00, Neutral = 0x8A929C, Title = 0x7A4FBF, CameraColor = 0x2F6FDF;

    private const int PanelWidth = 420, PanelHeight = 360, Margin = 16, Gap = 14, Header = 40, Columns = 3, PanelHead = 34;

    /// <summary>The colour a shot's camera is drawn in, from how it stands to the line.</summary>
    public static uint ColorOf(LineStatus status) => status switch
    {
        LineStatus.Crossed => Crossed,
        LineStatus.CrossedOnPurpose => OnPurpose,
        LineStatus.Neutral => Neutral,
        _ => CameraColor,
    };

    /// <summary>What the plan says of a shot and the line, in short.</summary>
    public static string Describe(LineReview review) => review.Status switch
    {
        LineStatus.None => "no line of action",
        LineStatus.Unrelated => $"line {review.Name}: not in this shot",
        LineStatus.First => $"sets the side of the line {review.Name}",
        LineStatus.Kept => $"keeps shot {review.Against}'s side of {review.Name}",
        LineStatus.Neutral => $"on the line {review.Name}",
        LineStatus.Crossed => $"CROSSES the line {review.Name} (HM3001)",
        _ => $"crosses the line {review.Name} (cross)",
    };

    /// <summary>The whole plan: all the shots together, then one panel a shot.</summary>
    public static Canvas Render(HanamichiCompilation compilation)
    {
        var cameras = compilation.Cameras;
        int panels = cameras.Count + 1;
        int rows = (panels + Columns - 1) / Columns;
        int width = Margin * 2 + Columns * PanelWidth + (Columns - 1) * Gap;
        int height = Margin * 2 + Header + Math.Max(1, rows) * (PanelHeight + Gap);
        var canvas = new Canvas(width, height);
        canvas.Text(Margin, Margin, (compilation.Bound.Title ?? "(no title)") + "  -  plan", 3, Title);
        if (compilation.Bound.Dance is null || cameras.Count == 0)
        {
            canvas.Text(Margin, Margin + Header, "no shot could be solved: run hanamichi check", 2, Faint);
            return canvas;
        }
        var view = View.Of(compilation);
        for (int i = 0; i < panels; i++)
        {
            int x = Margin + i % Columns * (PanelWidth + Gap);
            int y = Margin + Header + i / Columns * (PanelHeight + Gap);
            if (i == 0)
            {
                canvas.Text(x, y, "all shots", 2, Ink);
                DrawAll(canvas, compilation, view, x, y + PanelHead, PanelWidth, PanelHeight - PanelHead);
            }
            else
            {
                var camera = cameras[i - 1];
                var review = compilation.LineOf(camera);
                string head = $"shot {camera.Shot.Number}  {Words.Label(camera.Shot, camera.Over)}";
                canvas.Text(x, y, Fit(head, PanelWidth, 2), 2, Ink);
                var problems = compilation.ProblemsOf(camera).Select(d => d.Code).Where(c => c != "HM3001").Distinct().ToList();
                string status = Describe(review) + (problems.Count > 0 ? "  " + string.Join(" ", problems) : "");
                canvas.Text(x, y + 20, Fit(status, PanelWidth, 1), 1, review.Status is LineStatus.Crossed or LineStatus.CrossedOnPurpose ? ColorOf(review.Status) : Faint);
                DrawShot(canvas, compilation, view, camera, x, y + PanelHead, PanelWidth, PanelHeight - PanelHead);
            }
        }
        return canvas;
    }

    private static string Fit(string text, int width, int scale)
    {
        int most = Math.Max(4, width / (Canvas.GlyphAdvance * scale));
        return text.Length <= most ? text : text[..(most - 2)] + "..";
    }

    /// <summary>The floor area a plan shows (the dancers' paths and every camera), shared by all its panels.</summary>
    public sealed class View
    {
        public double MinX, MinZ, MaxX, MaxZ;

        public static View Of(HanamichiCompilation compilation)
        {
            var v = new View { MinX = double.MaxValue, MinZ = double.MaxValue, MaxX = double.MinValue, MaxZ = double.MinValue };
            void Add(Vec3 p)
            {
                v.MinX = Math.Min(v.MinX, p.X);
                v.MaxX = Math.Max(v.MaxX, p.X);
                v.MinZ = Math.Min(v.MinZ, p.Z);
                v.MaxZ = Math.Max(v.MaxZ, p.Z);
            }
            var dance = compilation.Bound.Dance!;
            int hips = Math.Max(0, dance.JointIndex("pelvis"));
            foreach (var figure in dance.Figures)
                for (int f = 0; f < figure.Frames.Count; f += 5)
                    Add(figure.Joint(f, hips));
            foreach (var camera in compilation.Cameras)
                for (int i = 0; i < camera.Poses.Count; i += Math.Max(1, camera.Poses.Count / 8))
                    Add(camera.Poses[i].Position);
            foreach (var camera in compilation.Cameras)
                Add(camera.End.Position);
            // The set (M3): the room's walls, and every set piece.
            var set = compilation.Bound.Scene;
            if (set.Room is { } room)
            {
                Add(new Vec3(-room.Width / 2, 0, -room.Depth / 2));
                Add(new Vec3(room.Width / 2, 0, room.Depth / 2));
            }
            foreach (var shape in set.Shapes)
                foreach (var corner in shape.Bounds.Corners())
                    Add(corner);
            if (v.MinX > v.MaxX)
            {
                v.MinX = v.MinZ = -3;
                v.MaxX = v.MaxZ = 3;
            }
            const double pad = 0.8;
            v.MinX -= pad;
            v.MinZ -= pad;
            v.MaxX += pad;
            v.MaxZ += pad;
            return v;
        }
    }

    /// <summary>Floor to pixels, inside a box: the same scale both ways, centred.</summary>
    private readonly record struct Map(double Scale, double Left, double Top, View View)
    {
        public static Map Of(View v, int x, int y, int width, int height)
        {
            double scale = Math.Min(width / (v.MaxX - v.MinX), height / (v.MaxZ - v.MinZ));
            return new Map(scale, x + (width - (v.MaxX - v.MinX) * scale) / 2, y + (height - (v.MaxZ - v.MinZ) * scale) / 2, v);
        }

        public (double X, double Y) At(Vec3 p) => (Left + (p.X - View.MinX) * Scale, Top + (p.Z - View.MinZ) * Scale);
    }

    private static void Frame(Canvas canvas, int x, int y, int width, int height, uint color, int thickness)
    {
        canvas.Rect(x, y, width, thickness, color);
        canvas.Rect(x, y + height - thickness, width, thickness, color);
        canvas.Rect(x, y, thickness, height, color);
        canvas.Rect(x + width - thickness, y, thickness, height, color);
    }

    private static void Floor(Canvas canvas, Map map, int x, int y, int width, int height)
    {
        var v = map.View;
        for (int k = (int)Math.Ceiling(v.MinX); k <= (int)Math.Floor(v.MaxX); k++)
        {
            var (a, _) = map.At(new Vec3(k, 0, 0));
            canvas.Line(a, y + 1, a, y + height - 2, k == 0 ? 1.6 : 1, Grid);
        }
        for (int k = (int)Math.Ceiling(v.MinZ); k <= (int)Math.Floor(v.MaxZ); k++)
        {
            var (_, b) = map.At(new Vec3(0, 0, k));
            canvas.Line(x + 1, b, x + width - 2, b, k == 0 ? 1.6 : 1, Grid);
        }
        canvas.Text(x + width / 2 - Canvas.TextWidth("audience", 1) / 2, y + height - 12, "audience", 1, Faint);
    }

    private static void Dashed(Canvas canvas, (double X, double Y) a, (double X, double Y) b, double thickness, uint color)
    {
        double length = Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Y - a.Y) * (b.Y - a.Y));
        const double dash = 8, gap = 5;
        for (double s = 0; s < length; s += dash + gap)
        {
            double e = Math.Min(length, s + dash);
            canvas.Line(a.X + (b.X - a.X) * s / length, a.Y + (b.Y - a.Y) * s / length, a.X + (b.X - a.X) * e / length, a.Y + (b.Y - a.Y) * e / length, thickness, color);
        }
    }

    /// <summary>A camera's picture seen from above: two rays at the edges of its width, joined.</summary>
    private static void Fan(Canvas canvas, Map map, CameraPose pose, uint color, double thickness, string? label)
    {
        var heading = pose.Forward.Flat.Normalized();
        if (heading.Length < 1e-9)
            heading = new Vec3(0, 0, -1);
        double half = pose.HorizontalFov / 2 * Math.PI / 180;
        double reach = Math.Clamp((pose.Aim - pose.Position).Flat.Length, 0.8, 5);
        Vec3 Turn(double a) => new(heading.X * Math.Cos(a) - heading.Z * Math.Sin(a), 0, heading.X * Math.Sin(a) + heading.Z * Math.Cos(a));
        double along = reach / Math.Cos(half);
        var apex = map.At(pose.Position);
        var l = map.At(pose.Position + Turn(-half) * along);
        var r = map.At(pose.Position + Turn(half) * along);
        canvas.Line(apex.X, apex.Y, l.X, l.Y, thickness, color);
        canvas.Line(apex.X, apex.Y, r.X, r.Y, thickness, color);
        canvas.Line(l.X, l.Y, r.X, r.Y, Math.Max(1, thickness - 0.6), color);
        canvas.Disc(apex.X, apex.Y, thickness + 2.5, color);
        if (label is not null)
        {
            // The number behind the camera, away from its picture.
            var back = map.At(pose.Position - heading * (14 / map.Scale + 0.05));
            canvas.Text((int)(back.X - Canvas.TextWidth(label, 2) / 2.0), (int)(back.Y - 7), label, 2, color);
        }
    }

    private static Vec3? Facing(Dance dance, DanceFigure figure, int frame)
    {
        int l = dance.JointIndex("leftHip"), r = dance.JointIndex("rightHip");
        if (l < 0 || r < 0)
            return null;
        var across = (figure.Joint(frame, l) - figure.Joint(frame, r)).Flat;
        var facing = across.Cross(Vec3.Up);
        return facing.Length < 1e-6 ? null : facing.Normalized();
    }

    private const uint WallInk = 0x5A616C, GlassInk = 0x7FB2E0, DoorInk = 0xB08A5A, PieceFill = 0xD5D9DF, PieceEdge = 0x9AA1AB, PropFill = 0xAEB7C2;

    /// <summary>
    /// The set from above (M3, DESIGN.md 6.3): the walls thick, a window a thin blue line across its gap, a door a gap with
    /// a short line where it opens; the set pieces and the props as grey boxes, a held prop a dot at the hand.
    /// </summary>
    private static void Set(Canvas canvas, Map map, Scenes.Scene set, Dance dance, int frame, bool names)
    {
        if (set.Room is { } room)
        {
            foreach (var wall in Enum.GetValues<Syntax.WallSide>())
            {
                double half = room.Length(wall) / 2;
                (double X, double Y) P(double along) => map.At(room.OnWall(wall, along, 0));
                if (!room.HasWall(wall))
                {
                    var a = P(-half);
                    var b = P(half);
                    Dashed(canvas, a, b, 1, Faint);
                    continue;
                }
                double at = -half;
                foreach (var o in room.Openings.Where(o => o.Wall == wall).OrderBy(o => o.At))
                {
                    double from = Math.Max(-half, o.At - o.Width / 2), to = Math.Min(half, o.At + o.Width / 2);
                    if (from > at)
                    {
                        var (ax, ay) = P(at);
                        var (bx, by) = P(from);
                        canvas.Line(ax, ay, bx, by, 4, WallInk);
                    }
                    var (fx, fy) = P(from);
                    var (tx, ty) = P(to);
                    if (o.Door)
                    {
                        // The leaf, open into the room at a right angle from the near jamb.
                        var inward = room.OnWall(wall, 0, 0).Flat * -1;
                        inward = inward.Normalized();
                        var hinge = room.OnWall(wall, from, 0);
                        var (lx, ly) = map.At(hinge + inward * (to - from));
                        canvas.Line(fx, fy, lx, ly, 1.5, DoorInk);
                    }
                    else
                    {
                        canvas.Line(fx, fy, tx, ty, 1.5, GlassInk);
                    }
                    at = Math.Max(at, to);
                }
                if (at < half)
                {
                    var (ax, ay) = P(at);
                    var (bx, by) = P(half);
                    canvas.Line(ax, ay, bx, by, 4, WallInk);
                }
            }
        }
        void Footprint(Scenes.Box box, uint fill, string? label)
        {
            var corners = new[] { box.ToWorld(-box.HalfX, 0, -box.HalfZ), box.ToWorld(box.HalfX, 0, -box.HalfZ), box.ToWorld(box.HalfX, 0, box.HalfZ), box.ToWorld(-box.HalfX, 0, box.HalfZ) }
                .Select(map.At).ToArray();
            canvas.FillTriangle((corners[0].X, corners[0].Y, 1), (corners[1].X, corners[1].Y, 1), (corners[2].X, corners[2].Y, 1), fill);
            canvas.FillTriangle((corners[0].X, corners[0].Y, 1), (corners[2].X, corners[2].Y, 1), (corners[3].X, corners[3].Y, 1), fill);
            for (int i = 0; i < 4; i++)
                canvas.Line(corners[i].X, corners[i].Y, corners[(i + 1) % 4].X, corners[(i + 1) % 4].Y, 1, PieceEdge);
            if (label is not null)
            {
                var c = map.At(box.Centre);
                canvas.Text((int)(c.X - Canvas.TextWidth(label, 1) / 2.0), (int)(c.Y - 3), label, 1, Faint);
            }
        }
        foreach (var shape in set.Shapes)
            Footprint(shape.Bounds, PieceFill, names ? shape.Name : null);
        foreach (var prop in set.Props)
        {
            var box = set.PropBox(prop, dance, frame);
            if (prop.PlacementAt(frame / dance.Fps) is Scenes.HeldPlacement)
            {
                var (x, y) = map.At(box.Centre);
                canvas.Disc(x, y, 3, PropFill);
                canvas.Ring(x, y, 3, 1, PieceEdge);
            }
            else
            {
                Footprint(box, PropFill, null);
            }
            if (names)
            {
                var (x, y) = map.At(box.Centre);
                canvas.Text((int)(x + 5), (int)(y + 2), prop.Name, 1, Faint);
            }
        }
    }

    /// <summary>
    /// The stage's lights (M5) at a frame: the trusses as dark bars, each lit fixture's pool of light on the floor as a ring
    /// in its colour, and the fixtures as dots (in their colour when lit).
    /// </summary>
    private static void Lights(Canvas canvas, Map map, Stages.Stage? stage, int frame, bool names)
    {
        if (stage is null)
            return;
        static uint Rgb(Vec3 c) => (uint)(Math.Clamp(c.X, 0, 1) * 255) << 16 | (uint)(Math.Clamp(c.Y, 0, 1) * 255) << 8 | (uint)(Math.Clamp(c.Z, 0, 1) * 255);
        foreach (var truss in stage.Trusses)
        {
            var (ax, ay) = map.At(truss.Middle - new Vec3(truss.Width / 2, 0, 0));
            var (bx, by) = map.At(truss.Middle + new Vec3(truss.Width / 2, 0, 0));
            canvas.Line(ax, ay, bx, by, 3, WallInk);
            if (names)
                canvas.Text((int)bx + 3, (int)by - 3, truss.Name, 1, Faint);
        }
        var show = stage.Show;
        for (int u = 0; u < show.Units.Count; u++)
        {
            var look = show.Look(u, frame);
            var unit = show.Units[u];
            if (look.Level > 0.01)
            {
                // Where the beam meets the floor: about its width there.
                double radius = Math.Tan(look.Angle * Math.PI / 360) * (look.Aim - unit.Position).Length;
                var (px, py) = map.At(look.Aim with { Y = 0 });
                var (ex, _) = map.At(look.Aim with { Y = 0 } + new Vec3(radius, 0, 0));
                // Darker than the light, so that a white one shows on the white plan.
                canvas.Ring(px, py, Math.Max(2, Math.Abs(ex - px)), 1, Rgb(look.Colour * 0.75));
            }
            var (x, y) = map.At(unit.Position with { Y = 0 });
            canvas.Disc(x, y, 2.5, look.Level > 0.01 ? Rgb(look.Colour) : Other);
            canvas.Ring(x, y, 2.5, 1, PieceEdge);
        }
    }

    private static void Dancers(Canvas canvas, Map map, Dance dance, int first, int last, ISet<string> looked, bool names)
    {
        int hips = Math.Max(0, dance.JointIndex("pelvis"));
        // The others first, so that the ones looked at are drawn over them.
        foreach (var figure in dance.Figures.OrderBy(f => looked.Contains(f.Name)))
        {
            bool shown = looked.Contains(figure.Name);
            uint color = shown ? Ink : Other;
            int step = Math.Max(1, (last - first) / 120);
            var previous = map.At(figure.Joint(first, hips));
            for (int f = first + step; f <= last; f += step)
            {
                var p = map.At(figure.Joint(f, hips));
                canvas.Line(previous.X, previous.Y, p.X, p.Y, shown ? 1.6 : 1, shown ? Faint : Other);
                previous = p;
            }
            var at = map.At(figure.Joint(first, hips));
            if (Facing(dance, figure, first) is { } facing)
            {
                var tip = map.At(figure.Joint(first, hips) + facing * 0.35);
                canvas.Line(at.X, at.Y, tip.X, tip.Y, 2, color);
            }
            canvas.Disc(at.X, at.Y, shown ? 5 : 4, color);
            if (names)
                canvas.Text((int)(at.X - Canvas.TextWidth(figure.Name, 1) / 2.0), (int)(at.Y - 16), figure.Name, 1, shown ? Ink : Faint);
        }
    }

    private static void Line(Canvas canvas, Map map, LineOfActionPoints line, uint color, double thickness)
    {
        var d = (line.B - line.A).Flat;
        if (d.Length < 1e-6)
            return;
        var u = d.Normalized();
        Dashed(canvas, map.At(line.A - u * 1.5), map.At(line.B + u * 1.5), thickness, color);
    }

    private readonly record struct LineOfActionPoints(Vec3 A, Vec3 B);

    private static LineOfActionPoints? LinePoints(Dance dance, LineReview review, int frame)
    {
        if (!review.HasLine)
            return null;
        int hips = Math.Max(0, dance.JointIndex("pelvis"));
        var a = dance.Figures.FirstOrDefault(f => f.Name == review.A);
        var b = dance.Figures.FirstOrDefault(f => f.Name == review.B);
        if (a is null || b is null)
            return null;
        return new LineOfActionPoints(a.Joint(frame, hips).Flat, b.Joint(frame, hips).Flat);
    }

    /// <summary>One shot's plan, in a box: used by `hanamichi plan` and, small, by the sheet.</summary>
    public static void DrawShot(Canvas canvas, HanamichiCompilation compilation, View view, SolvedCamera camera, int x, int y, int width, int height, bool names = true)
    {
        var dance = compilation.Bound.Dance!;
        var review = compilation.LineOf(camera);
        var map = Map.Of(view, x + 4, y + 4, width - 8, height - 8);
        canvas.Clip = (x, y, width, height);
        Floor(canvas, map, x, y, width, height);
        Set(canvas, map, compilation.Bound.Scene, dance, camera.FirstFrame, names);
        Lights(canvas, map, compilation.Bound.Stage, camera.FirstFrame, names);
        if (LinePoints(dance, review, camera.FirstFrame) is { } line)
            Line(canvas, map, line, review.Status is LineStatus.Crossed or LineStatus.CrossedOnPurpose ? ColorOf(review.Status) : LineColor, 2);
        var looked = camera.Shot.Look.Select(t => t.Figure).ToHashSet();
        if (camera.Over is { } over)
            looked.Add(over.Figure);
        Dancers(canvas, map, dance, camera.FirstFrame, camera.LastFrame, looked, names);
        if (review.Against is { } against && compilation.Cameras.FirstOrDefault(c => c.Shot.Number == against) is { } before && before != camera)
            Fan(canvas, map, before.End, Other, 1.5, against.ToString(CultureInfo.InvariantCulture));
        uint color = ColorOf(review.Status);
        if (camera.Moves)
        {
            var previous = map.At(camera.Start.Position);
            foreach (var pose in camera.Poses.Skip(1))
            {
                var p = map.At(pose.Position);
                canvas.Line(previous.X, previous.Y, p.X, p.Y, 2, color);
                previous = p;
            }
            Fan(canvas, map, camera.Start, Blend(color), 1.2, null);
            Fan(canvas, map, camera.End, color, 2, camera.Shot.Number.ToString(CultureInfo.InvariantCulture));
        }
        else
        {
            Fan(canvas, map, camera.Start, color, 2, camera.Shot.Number.ToString(CultureInfo.InvariantCulture));
        }
        canvas.Clip = null;
        bool loud = review.Status is LineStatus.Crossed;
        Frame(canvas, x, y, width, height, loud ? Crossed : review.Status == LineStatus.CrossedOnPurpose ? OnPurpose : Ink, loud ? 3 : 1);
    }

    /// <summary>All the shots together: every dancer's path over the film, and each camera where it begins, numbered.</summary>
    private static void DrawAll(Canvas canvas, HanamichiCompilation compilation, View view, int x, int y, int width, int height)
    {
        var dance = compilation.Bound.Dance!;
        var map = Map.Of(view, x + 4, y + 4, width - 8, height - 8);
        canvas.Clip = (x, y, width, height);
        Floor(canvas, map, x, y, width, height);
        Set(canvas, map, compilation.Bound.Scene, dance, compilation.Cameras.Min(c => c.FirstFrame), true);
        Lights(canvas, map, compilation.Bound.Stage, compilation.Cameras.Min(c => c.FirstFrame), true);
        var cameras = compilation.Cameras;
        int first = cameras.Min(c => c.FirstFrame), last = cameras.Max(c => c.LastFrame);
        var drawn = new HashSet<string>();
        for (int i = 0; i < cameras.Count; i++)
        {
            var review = compilation.Lines[i];
            if (review.HasLine && drawn.Add(review.Name) && LinePoints(dance, review, cameras[i].FirstFrame) is { } line)
                Line(canvas, map, line, LineColor, 1.5);
        }
        Dancers(canvas, map, dance, first, last, dance.Figures.Select(f => f.Name).ToHashSet(), true);
        for (int i = 0; i < cameras.Count; i++)
            Fan(canvas, map, cameras[i].Start, ColorOf(compilation.Lines[i].Status), 1.5, cameras[i].Shot.Number.ToString(CultureInfo.InvariantCulture));
        canvas.Clip = null;
        Frame(canvas, x, y, width, height, Ink, 1);
    }

    /// <summary>A colour halfway to white: for the fan where a moving camera begins.</summary>
    private static uint Blend(uint color)
    {
        uint r = (color >> 16) & 0xFF, g = (color >> 8) & 0xFF, b = color & 0xFF;
        return ((r + 255) / 2) << 16 | ((g + 255) / 2) << 8 | ((b + 255) / 2);
    }
}
