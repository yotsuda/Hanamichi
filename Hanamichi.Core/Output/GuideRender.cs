using Hanamichi.Core.Cameras;
using Hanamichi.Core.Dances;
using Hanamichi.Core.Scenes;
using Hanamichi.Core.Syntax;

namespace Hanamichi.Core.Output;

/// <summary>What a pixel of a guide shows: nothing (the sky, far away), the room, a set piece, a prop or a person.</summary>
public enum GuideKind { Nothing, Room, Piece, Prop, Person }

/// <summary>
/// One frame of a shot as the guides for video generation see it (M4, DESIGN.md 7.3): at each pixel, how far it is from
/// the camera (along its axis, metres; infinity where nothing is), whose it is (an index into <see cref="GuideRender.Names"/>)
/// and which face (so that lines can be drawn where faces meet). <see cref="SetDepth"/> is the depth before the people
/// were drawn (what may hide a joint of the pose).
/// </summary>
public sealed class GuideFrame
{
    public GuideFrame(int width, int height)
    {
        Width = width;
        Height = height;
        Depth = new float[width * height];
        SetDepth = new float[width * height];
        Owner = new int[width * height];
        Face = new int[width * height];
        Array.Fill(Depth, float.PositiveInfinity);
    }

    public int Width { get; }
    public int Height { get; }
    public float[] Depth { get; }
    public float[] SetDepth { get; }
    public int[] Owner { get; }
    public int[] Face { get; }
}

/// <summary>
/// Draws the guides (DESIGN.md 7.3) without a GPU, as the sheet is drawn: the room, the set pieces and the props as
/// boxes (filled triangles into a depth buffer), the people as capsules round their bones (each pixel's ray against
/// each capsule: round silhouettes with true depth, the coarse 3D layout the CoaG paper found enough to steer a video
/// model). From that: <c>depth</c> (near white), <c>lines</c> (white where faces meet or the depth jumps), <c>mask</c>
/// (a colour for each person and prop) and <c>pose</c> (OpenPose's 18 points and colours).
/// </summary>
public sealed class GuideRender
{
    private readonly Dance _dance;
    private readonly Scene _set;
    private readonly int _width, _height;
    private readonly List<(string Name, GuideKind Kind)> _names = [("", GuideKind.Nothing), ("room", GuideKind.Room)];
    private readonly Dictionary<string, int> _ownerOf = new() { ["room"] = 1 };

    public GuideRender(Dance dance, Scene set, int width, int height)
    {
        _dance = dance;
        _set = set;
        _width = width;
        _height = height;
        // A door is the room's, but named, so that the prompt can say whether one is in view.
        if (set.Room?.Openings.Any(o => o.Door) == true)
            Add("door", GuideKind.Room);
        foreach (var shape in set.Shapes)
            Add(shape.Name, GuideKind.Piece);
        foreach (var prop in set.Props)
            Add(prop.Name, GuideKind.Prop);
        foreach (var figure in dance.Figures)
            Add(figure.Name, GuideKind.Person);
        _bones = Capsules(dance);
        _hands = [.. new[] { "leftHand", "rightHand" }.Select(dance.JointIndex).Where(i => i >= 0)];
    }

    private readonly List<int> _hands;

    private void Add(string name, GuideKind kind)
    {
        if (_ownerOf.ContainsKey(name))
            return;
        _ownerOf[name] = _names.Count;
        _names.Add((name, kind));
    }

    /// <summary>Whose each owner index is: 0 nothing, 1 the room, then the set pieces, the props and the people.</summary>
    public IReadOnlyList<(string Name, GuideKind Kind)> Names => _names;

    public int OwnerOf(string name) => _ownerOf.GetValueOrDefault(name);

    // ---- The camera: pixels from the camera's own directions. The width keeps the sensor's field of view (36 mm
    // across); a picture of another shape than 16:9 shows a little more or less above and below.

    private static double PixelsPerUnit(CameraPose pose, int width) => pose.FocalLength / (SolvedCamera.SensorWidth / 2) * width / 2;

    /// <summary>Where a point falls in the picture (pixels, from the top left) and how far in front of the camera it is.</summary>
    public static (double X, double Y, double Depth) Project(CameraPose pose, Vec3 p, int width, int height)
    {
        var d = p - pose.Position;
        double z = d.Dot(pose.Forward), k = PixelsPerUnit(pose, width);
        if (z < 1e-6)
            return (0, 0, z);
        return (width / 2.0 + d.Dot(pose.Right) / z * k, height / 2.0 - d.Dot(pose.Up) / z * k, z);
    }

    public GuideFrame Render(CameraPose pose, int frame)
    {
        var g = new GuideFrame(_width, _height);
        int face = 1;
        DrawSet(g, pose, frame, ref face);
        Array.Copy(g.Depth, g.SetDepth, g.Depth.Length);
        foreach (var figure in _dance.Figures)
        {
            int owner = OwnerOf(figure.Name);
            int personFace = face++;
            foreach (var (a, b, r) in _bones)
                Capsule(g, pose, figure.Joint(frame, a), b < 0 ? figure.Joint(frame, a) : figure.Joint(frame, b), r, owner, personFace);
            foreach (int joint in _hands)
                if (Hand.Of(_dance, figure, joint, frame) is { } hand)
                    foreach (var (a, b, r) in HandCapsules(hand, Holding(figure, joint, frame)))
                        Capsule(g, pose, a, b, r, owner, personFace);
            foreach (var (a, b, r) in FaceCapsules(figure, frame))
                Capsule(g, pose, a, b, r, owner, personFace);
        }
        return g;
    }

    /// <summary>
    /// The face on the ball of the head (DESIGN.md 7.6): a chin forward and down, and a nose. With a bare ball, Wan2.2
    /// turned two people seen side on, facing each other, to the camera: the depth said nothing of which way they looked.
    /// </summary>
    private IEnumerable<(Vec3 A, Vec3 B, double Radius)> FaceCapsules(DanceFigure figure, int frame)
    {
        int head = _dance.JointIndex("head"), nose = _dance.JointIndex("nose"), chest = _dance.JointIndex("chest");
        if (head < 0 || nose < 0 || chest < 0)
            yield break;
        Vec3 h = figure.Joint(frame, head), up = (h - figure.Joint(frame, chest)).Normalized(), f = figure.Joint(frame, nose) - h;
        f = (f - up * f.Dot(up)).Normalized();
        if (f.Length < 0.5 || up.Length < 0.5)
            yield break;
        yield return (h - up * 0.02, h + f * 0.05 - up * 0.08, 0.07);              // the jaw and the chin
        yield return (h + f * 0.08, h + f * 0.115 - up * 0.03, 0.02);   // the nose
    }

    /// <summary>The box of what a hand holds at a frame, or null.</summary>
    private Box? Holding(DanceFigure figure, int joint, int frame)
    {
        foreach (var prop in _set.Props)
            if (prop.PlacementAt(frame / _dance.Fps) is HeldPlacement h && h.Figure == figure.Name && h.JointIndex == joint)
                return _set.PropBox(prop, _dance, frame);
        return null;
    }

    /// <summary>
    /// A hand as capsules (DESIGN.md 7.6): the palm on along the forearm and, empty, the fingers on beyond it a little
    /// curled; holding something, the thumb and the first finger pinch its edge from its two faces at the grip and the
    /// other three are closed under. A ball at the wrist read to a video model as a fist pressed on what it held.
    /// </summary>
    public static IEnumerable<(Vec3 A, Vec3 B, double Radius)> HandCapsules(Hand hand, Box? held)
    {
        var w = hand.Wrist;
        var knuckles = w + hand.Along * 0.085;
        yield return (w, knuckles, 0.032);
        if (held is not { } box)
        {
            yield return (knuckles, knuckles + hand.Along * 0.07 - hand.Up * 0.015, 0.02);
            yield return (w + hand.Along * 0.02 + hand.Up * 0.02, w + hand.Along * 0.07 + hand.Up * 0.03, 0.016);
            yield break;
        }
        // The thumb on the face toward the box's front, the first finger on its back, the tips at the grip.
        var side = box.Front.Dot(hand.Up.Cross(hand.Along)) < 0 ? -box.Front : box.Front;
        double gap = box.HalfZ + 0.012;
        var grip = hand.Grip;
        yield return (w + hand.Along * 0.03 + hand.Up * 0.02 + side * 0.02, grip + side * gap, 0.015);
        yield return (knuckles + hand.Up * 0.01, knuckles + hand.Along * 0.03 + hand.Up * 0.01 - side * 0.01, 0.015);
        yield return (knuckles + hand.Along * 0.03 + hand.Up * 0.01 - side * 0.01, grip - side * gap, 0.014);
        yield return (knuckles - hand.Up * 0.01, knuckles + hand.Along * 0.02 - hand.Up * 0.04, 0.019);
    }

    // ---- The set

    private void DrawSet(GuideFrame g, CameraPose pose, int frame, ref int face)
    {
        double xLow = -20, xHigh = 20, zLow = -20, zHigh = 20;
        if (_set.Room is { } room)
            (xLow, xHigh, zLow, zHigh) = (-room.Width / 2, room.Width / 2, -room.Depth / 2, room.Depth / 2);
        Polygon(g, pose, [new(xLow, 0, zLow), new(xHigh, 0, zLow), new(xHigh, 0, zHigh), new(xLow, 0, zHigh)], 1, face++);
        if (_set.Room is { } r)
        {
            foreach (var wall in Enum.GetValues<WallSide>().Where(r.HasWall))
            {
                var inward = Inward(wall);
                // Seen from inside only, as the preview has it: a camera outside looks in as into a doll's house.
                if ((r.OnWall(wall, 0, 0) - pose.Position).Dot(inward) >= 0)
                    continue;
                int wallFace = face++;
                foreach (var (from, to, bottom, top) in r.Panels(wall))
                    Polygon(g, pose, Quad(r, wall, from, to, bottom, top), 1, wallFace);
                // A door is a face of its own in the wall; a window is a hole the far sky shows through.
                foreach (var o in r.Openings.Where(o => o.Wall == wall && o.Door))
                    Polygon(g, pose, Quad(r, wall, o.At - o.Width / 2, o.At + o.Width / 2, o.Sill, Math.Min(r.Height, o.Sill + o.Height)), OwnerOf("door"), face++);
            }
            if (r.Open.Count == 0)
                Polygon(g, pose, [new(xLow, r.Height, zLow), new(xHigh, r.Height, zLow), new(xHigh, r.Height, zHigh), new(xLow, r.Height, zHigh)], 1, face++);
        }
        foreach (var (name, box) in _set.Boxes(_dance, frame))
        {
            int owner = OwnerOf(name);
            foreach (var (corners, _) in box.Faces())
                Polygon(g, pose, corners, owner, face++);
        }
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

    /// <summary>A flat polygon, cut where it passes behind the camera, filled as a fan of triangles.</summary>
    private static void Polygon(GuideFrame g, CameraPose pose, Vec3[] corners, int owner, int face)
    {
        const double near = 0.05;
        var kept = new List<Vec3>();
        for (int i = 0; i < corners.Length; i++)
        {
            Vec3 a = corners[i], b = corners[(i + 1) % corners.Length];
            double da = (a - pose.Position).Dot(pose.Forward), db = (b - pose.Position).Dot(pose.Forward);
            if (da >= near)
                kept.Add(a);
            if ((da >= near) != (db >= near))
                kept.Add(a + (b - a) * ((near - da) / (db - da)));
        }
        if (kept.Count < 3)
            return;
        var points = kept.Select(p => Project(pose, p, g.Width, g.Height)).ToList();
        for (int i = 1; i + 1 < points.Count; i++)
            Triangle(g, points[0], points[i], points[i + 1], owner, face);
    }

    private static void Triangle(GuideFrame g, (double X, double Y, double Depth) a, (double X, double Y, double Depth) b, (double X, double Y, double Depth) c, int owner, int face)
    {
        double area = (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);
        if (Math.Abs(area) < 1e-9)
            return;
        int x0 = Math.Max(0, (int)Math.Floor(Math.Min(a.X, Math.Min(b.X, c.X)))), x1 = Math.Min(g.Width - 1, (int)Math.Ceiling(Math.Max(a.X, Math.Max(b.X, c.X))));
        int y0 = Math.Max(0, (int)Math.Floor(Math.Min(a.Y, Math.Min(b.Y, c.Y)))), y1 = Math.Min(g.Height - 1, (int)Math.Ceiling(Math.Max(a.Y, Math.Max(b.Y, c.Y))));
        for (int y = y0; y <= y1; y++)
        {
            double py = y + 0.5;
            for (int x = x0; x <= x1; x++)
            {
                double px = x + 0.5;
                double w0 = ((b.X - px) * (c.Y - py) - (b.Y - py) * (c.X - px)) / area;
                double w1 = ((c.X - px) * (a.Y - py) - (c.Y - py) * (a.X - px)) / area;
                double w2 = 1 - w0 - w1;
                if (w0 < -1e-9 || w1 < -1e-9 || w2 < -1e-9)
                    continue;
                double depth = 1 / (w0 / a.Depth + w1 / b.Depth + w2 / c.Depth);
                int i = y * g.Width + x;
                if (depth >= g.Depth[i])
                    continue;
                g.Depth[i] = (float)depth;
                g.Owner[i] = owner;
                g.Face[i] = face;
            }
        }
    }

    // ---- The people: a capsule round each bone (and a ball for the head, with a face: FaceCapsules), as thick as a body roughly is.

    private readonly List<(int A, int B, double Radius)> _bones;

    /// <summary>The capsules of the Shosa skeleton: bone (B &lt; 0: a ball at A) and radius in metres.</summary>
    private static List<(int A, int B, double Radius)> Capsules(Dance dance)
    {
        var list = new List<(int, int, double)>();
        void Bone(string a, string? b, double radius)
        {
            int ia = dance.JointIndex(a), ib = b is null ? -1 : dance.JointIndex(b);
            if (ia >= 0 && (b is null || ib >= 0))
                list.Add((ia, ib, radius));
        }
        Bone("pelvis", "waist", 0.13);
        Bone("waist", "chest", 0.14);
        Bone("chest", "head", 0.055);
        Bone("head", null, 0.11);
        foreach (string side in new[] { "left", "right" })
        {
            Bone("chest", side + "Shoulder", 0.07);
            Bone(side + "Shoulder", side + "Elbow", 0.05);
            Bone(side + "Elbow", side + "Hand", 0.04);   // the hand itself: HandCapsules
            Bone("pelvis", side + "Hip", 0.1);
            Bone(side + "Hip", side + "Knee", 0.075);
            Bone(side + "Knee", side + "Ankle", 0.055);
            Bone(side + "Ankle", side + "Toe", 0.045);
        }
        if (list.Count == 0)
        {
            // A skeleton with other names: its bones, thin.
            foreach (var bone in dance.Bones)
                list.Add((bone.A, bone.B, 0.05));
        }
        return list;
    }

    private static void Capsule(GuideFrame g, CameraPose pose, Vec3 a, Vec3 b, double radius, int owner, int face)
    {
        double k = PixelsPerUnit(pose, g.Width);
        var pa = Project(pose, a, g.Width, g.Height);
        var pb = Project(pose, b, g.Width, g.Height);
        int x0, x1, y0, y1;
        if (pa.Depth > radius + 0.05 && pb.Depth > radius + 0.05)
        {
            double ra = radius * k / pa.Depth + 2, rb = radius * k / pb.Depth + 2;
            x0 = (int)Math.Floor(Math.Min(pa.X - ra, pb.X - rb));
            x1 = (int)Math.Ceiling(Math.Max(pa.X + ra, pb.X + rb));
            y0 = (int)Math.Floor(Math.Min(pa.Y - ra, pb.Y - rb));
            y1 = (int)Math.Ceiling(Math.Max(pa.Y + ra, pb.Y + rb));
        }
        else if (Math.Max(pa.Depth, pb.Depth) < -radius)
        {
            return;   // all of it behind the camera
        }
        else
        {
            (x0, x1, y0, y1) = (0, g.Width - 1, 0, g.Height - 1);   // round the camera: try every pixel
        }
        x0 = Math.Max(0, x0);
        y0 = Math.Max(0, y0);
        x1 = Math.Min(g.Width - 1, x1);
        y1 = Math.Min(g.Height - 1, y1);
        var ro = pose.Position;
        for (int y = y0; y <= y1; y++)
        {
            for (int x = x0; x <= x1; x++)
            {
                // The ray through the pixel, its length along the camera's axis 1: t is then the depth itself.
                var rd = pose.Forward + pose.Right * ((x + 0.5 - g.Width / 2.0) / k) - pose.Up * ((y + 0.5 - g.Height / 2.0) / k);
                double scale = rd.Length;
                double t = CapsuleHit(ro, rd * (1 / scale), a, b, radius);
                if (t <= 0.05)
                    continue;
                double depth = t / scale;
                int i = y * g.Width + x;
                if (depth >= g.Depth[i])
                    continue;
                g.Depth[i] = (float)depth;
                g.Owner[i] = owner;
                g.Face[i] = face;
            }
        }
    }

    /// <summary>The distance along a ray (unit direction) to a capsule, or −1 (Inigo Quilez's capsule intersection).</summary>
    private static double CapsuleHit(Vec3 ro, Vec3 rd, Vec3 pa, Vec3 pb, double ra)
    {
        var ba = pb - pa;
        var oa = ro - pa;
        double baba = ba.Dot(ba), bard = ba.Dot(rd), baoa = ba.Dot(oa), rdoa = rd.Dot(oa), oaoa = oa.Dot(oa);
        if (baba < 1e-12)
            return SphereHit(ro, rd, pa, ra);
        double qa = baba - bard * bard, qb = baba * rdoa - baoa * bard, qc = baba * oaoa - baoa * baoa - ra * ra * baba;
        if (qa > 1e-12)
        {
            double h = qb * qb - qa * qc;
            if (h < 0)
                return -1;
            double t = (-qb - Math.Sqrt(h)) / qa;
            double y = baoa + t * bard;
            if (y > 0 && y < baba)
                return t;
        }
        // The ends: a ball at each.
        double t0 = SphereHit(ro, rd, pa, ra), t1 = SphereHit(ro, rd, pb, ra);
        if (t0 < 0)
            return t1;
        if (t1 < 0)
            return t0;
        return Math.Min(t0, t1);
    }

    private static double SphereHit(Vec3 ro, Vec3 rd, Vec3 centre, double r)
    {
        var oc = ro - centre;
        double b = oc.Dot(rd), c = oc.Dot(oc) - r * r, h = b * b - c;
        if (h < 0)
            return -1;
        return -b - Math.Sqrt(h);
    }

    // ---- The pictures

    /// <summary>Near and far for a shot's depth picture: the 2nd and 98th percentiles of what the frames show (the same for every frame of the shot, so it does not flicker).</summary>
    public static (double Near, double Far) DepthRange(IEnumerable<GuideFrame> frames)
    {
        var all = new List<float>();
        foreach (var f in frames)
            for (int i = 0; i < f.Depth.Length; i += 7)
                if (float.IsFinite(f.Depth[i]))
                    all.Add(f.Depth[i]);
        if (all.Count == 0)
            return (0.5, 10);
        all.Sort();
        double near = all[(int)(all.Count * 0.02)], far = all[Math.Min(all.Count - 1, (int)(all.Count * 0.98))];
        near = Math.Max(0.1, near * 0.9);
        far = Math.Max(near + 0.5, far * 1.05);
        return (near, far);
    }

    /// <summary>
    /// Depth: white near, black where nothing is (inverse depth between near and far, as MiDaS-style depth pictures are,
    /// lifted a little (to the power 0.7) so that the far walls of a room are dark grey, not black like the sky).
    /// </summary>
    public static Canvas DepthPicture(GuideFrame g, double near, double far)
    {
        var canvas = new Canvas(g.Width, g.Height);
        double inear = 1 / near, ifar = 1 / far;
        for (int y = 0; y < g.Height; y++)
        {
            for (int x = 0; x < g.Width; x++)
            {
                float d = g.Depth[y * g.Width + x];
                double v = float.IsFinite(d) ? 0.06 + 0.94 * Math.Pow(Math.Clamp((1 / d - ifar) / (inear - ifar), 0, 1), 0.7) : 0;
                uint level = (uint)Math.Round(v * 255);
                canvas.Pixel(x, y, level << 16 | level << 8 | level);
            }
        }
        return canvas;
    }

    /// <summary>Lines: white on black where two faces meet or the depth jumps (the outline of a person against themself: an arm before the chest).</summary>
    public static Canvas LinesPicture(GuideFrame g)
    {
        var canvas = new Canvas(g.Width, g.Height);
        canvas.Rect(0, 0, g.Width, g.Height, 0);
        int thick = g.Width >= 1000 ? 2 : 1;
        bool Edge(int i, int j)
        {
            if (g.Face[i] != g.Face[j])
                return true;
            float a = g.Depth[i], b = g.Depth[j];
            if (!float.IsFinite(a) || !float.IsFinite(b))
                return false;
            return Math.Abs(a - b) > 0.06 * Math.Min(a, b);
        }
        for (int y = 0; y < g.Height; y++)
        {
            for (int x = 0; x < g.Width; x++)
            {
                int i = y * g.Width + x;
                bool edge = (x + 1 < g.Width && Edge(i, i + 1)) || (y + 1 < g.Height && Edge(i, i + g.Width));
                if (edge)
                    canvas.Rect(x, y, thick, thick, 0xFFFFFF);
            }
        }
        return canvas;
    }

    /// <summary>The colour each person and prop has in the mask (the set and the sky are black).</summary>
    public IReadOnlyDictionary<string, uint> MaskColors()
    {
        uint[] palette = [0xFF3B30, 0x34C759, 0x007AFF, 0xFFCC00, 0xAF52DE, 0x5AC8FA, 0xFF9500, 0xFF2D55, 0x8E8E93, 0xA2845E];
        var colors = new Dictionary<string, uint>();
        int n = 0;
        foreach (var (name, kind) in _names)
            if (kind is GuideKind.Person or GuideKind.Prop)
                colors[name] = palette[n++ % palette.Length];
        return colors;
    }

    public Canvas MaskPicture(GuideFrame g)
    {
        var colors = MaskColors();
        var byOwner = new uint[_names.Count];
        for (int k = 0; k < _names.Count; k++)
            byOwner[k] = colors.GetValueOrDefault(_names[k].Name);
        var canvas = new Canvas(g.Width, g.Height);
        for (int y = 0; y < g.Height; y++)
            for (int x = 0; x < g.Width; x++)
                canvas.Pixel(x, y, byOwner[g.Owner[y * g.Width + x]]);
        return canvas;
    }

    // ---- The pose: OpenPose's body of 18 points (COCO order) and its colours, as the pose ControlNets were trained on.

    private static readonly uint[] PoseColors =
    [
        0xFF0000, 0xFF5500, 0xFFAA00, 0xFFFF00, 0xAAFF00, 0x55FF00, 0x00FF00, 0x00FF55, 0x00FFAA,
        0x00FFFF, 0x00AAFF, 0x0055FF, 0x0000FF, 0x5500FF, 0xAA00FF, 0xFF00FF, 0xFF00AA, 0xFF0055,
    ];

    /// <summary>The limbs, as OpenPose draws them (points from 0): neck–shoulders, arms, neck–hips, legs, neck–nose, eyes and ears.</summary>
    private static readonly (int A, int B)[] PoseLimbs =
    [
        (1, 2), (1, 5), (2, 3), (3, 4), (5, 6), (6, 7), (1, 8), (8, 9), (9, 10),
        (1, 11), (11, 12), (12, 13), (1, 0), (0, 14), (14, 16), (0, 15), (15, 17),
    ];

    /// <summary>
    /// A person's 18 points at a frame: nose, neck, right shoulder, elbow, wrist, left shoulder, elbow, wrist, right
    /// hip, knee, ankle, left hip, knee, ankle, right eye, left eye, right ear, left ear. The neck is between the
    /// shoulders; the eyes and ears are put about the head from where the nose is and which way the shoulders run.
    /// Null for a point the skeleton does not have.
    /// </summary>
    public Vec3?[] PosePoints(DanceFigure figure, int frame)
    {
        Vec3? J(string name) => _dance.JointIndex(name) is int i and >= 0 ? figure.Joint(frame, i) : null;
        var points = new Vec3?[18];
        Vec3? head = J("head"), nose = J("nose"), ls = J("leftShoulder"), rs = J("rightShoulder");
        points[0] = nose;
        points[1] = ls is { } l && rs is { } r ? (l + r) * 0.5 : J("chest");
        points[2] = rs;
        points[3] = J("rightElbow");
        points[4] = J("rightHand");
        points[5] = ls;
        points[6] = J("leftElbow");
        points[7] = J("leftHand");
        points[8] = J("rightHip");
        points[9] = J("rightKnee");
        points[10] = J("rightAnkle");
        points[11] = J("leftHip");
        points[12] = J("leftKnee");
        points[13] = J("leftAnkle");
        if (head is { } h && nose is { } n && ls is { } lsh && rs is { } rsh)
        {
            var forward = (n - h).Normalized();
            var toRight = (rsh - lsh);
            toRight = (toRight - forward * toRight.Dot(forward)).Normalized();
            var up = toRight.Cross(forward).Normalized();
            if (up.Y < 0)
                up = -up;
            var eyes = h + forward * 0.075 + up * 0.03;
            points[14] = eyes + toRight * 0.032;
            points[15] = eyes - toRight * 0.032;
            points[16] = h + toRight * 0.075;
            points[17] = h - toRight * 0.075;
        }
        return points;
    }

    /// <summary>
    /// The pose picture: each person's limbs (dimmed) and points on black. A point hidden by the set (a wall, the table)
    /// or outside the picture is left out, as a detector would not find it; a person behind another keeps theirs.
    /// </summary>
    public Canvas PosePicture(GuideFrame g, CameraPose pose, int frame)
    {
        var canvas = new Canvas(g.Width, g.Height);
        canvas.Rect(0, 0, g.Width, g.Height, 0);
        double stick = Math.Max(2, g.Height / 120.0);
        foreach (var figure in _dance.Figures)
        {
            var world = PosePoints(figure, frame);
            var seen = new (double X, double Y)?[18];
            int headJoint = _dance.JointIndex("head");
            for (int p = 0; p < 18; p++)
            {
                if (world[p] is not { } w)
                    continue;
                // The nose, eyes and ears only on the side of the head the camera sees (from behind: none).
                if (p is 0 or >= 14 && headJoint >= 0)
                {
                    var head = figure.Joint(frame, headJoint);
                    if ((w - head).Normalized().Dot((pose.Position - head).Normalized()) < -0.1)
                        continue;
                }
                var s = Project(pose, w, g.Width, g.Height);
                if (s.Depth < 0.1 || s.X < 0 || s.Y < 0 || s.X >= g.Width || s.Y >= g.Height)
                    continue;
                float set = g.SetDepth[(int)s.Y * g.Width + (int)s.X];
                if (s.Depth > set + 0.05)
                    continue;
                seen[p] = (s.X, s.Y);
            }
            for (int l = 0; l < PoseLimbs.Length; l++)
            {
                var (a, b) = PoseLimbs[l];
                if (seen[a] is { } pa && seen[b] is { } pb)
                    canvas.Line(pa.X, pa.Y, pb.X, pb.Y, stick * 2, Dim(PoseColors[l], 0.6));
            }
            for (int p = 0; p < 18; p++)
                if (seen[p] is { } q)
                    canvas.Disc(q.X, q.Y, stick, PoseColors[p]);
        }
        return canvas;
    }

    private static uint Dim(uint color, double k) =>
        (uint)((uint)(((color >> 16) & 0xFF) * k) << 16 | (uint)(((color >> 8) & 0xFF) * k) << 8 | (uint)((color & 0xFF) * k));
}
