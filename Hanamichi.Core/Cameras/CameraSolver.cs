using System.Globalization;
using Hanamichi.Core.Dances;
using Hanamichi.Core.Scenes;
using Hanamichi.Core.Semantics;
using Hanamichi.Core.Syntax;

namespace Hanamichi.Core.Cameras;

/// <summary>
/// Where a camera stands at one frame, which way it looks and through what lens. <see cref="Right"/>,
/// <see cref="Up"/> and <see cref="Forward"/> are the camera's own directions (it looks along Forward);
/// <see cref="Aim"/> is a point straight ahead (what a viewer orbits about). The picture is 16:9.
/// </summary>
public sealed record CameraPose(Vec3 Position, Vec3 Forward, Vec3 Up, Vec3 Right, double FocalLength, Vec3 Aim)
{
    public double HorizontalFov => 2 * Math.Atan(SolvedCamera.SensorWidth / 2 / FocalLength) * 180 / Math.PI;
    public double VerticalFov => 2 * Math.Atan(SolvedCamera.SensorHeight / 2 / FocalLength) * 180 / Math.PI;

    /// <summary>Degrees above level the camera looks (below, when less than 0).</summary>
    public double Pitch => Math.Asin(Math.Clamp(Forward.Y, -1, 1)) * 180 / Math.PI;

    /// <summary>
    /// Where a point falls in the picture: x from -1 (left edge) to 1 (right), y from -1 (bottom) to 1
    /// (top), and its depth in front of the camera in metres (not in the picture when 0 or less).
    /// </summary>
    public (double X, double Y, double Depth) Project(Vec3 p)
    {
        var d = p - Position;
        double depth = d.Dot(Forward);
        if (depth <= 1e-6)
            return (0, 0, depth);
        return (d.Dot(Right) / depth * (FocalLength / (SolvedCamera.SensorWidth / 2)), d.Dot(Up) / depth * (FocalLength / (SolvedCamera.SensorHeight / 2)), depth);
    }

    /// <summary>A camera at <paramref name="position"/> looking along <paramref name="forward"/>, level (no roll).</summary>
    public static CameraPose Looking(Vec3 position, Vec3 forward, double lens, double aimDistance)
    {
        forward = forward.Normalized();
        var right = forward.Cross(Vec3.Up).Normalized();
        if (right.Length < 1e-9)
            right = new Vec3(1, 0, 0);
        var up = right.Cross(forward);
        return new CameraPose(position, forward, up, right, lens, position + forward * Math.Max(0.3, aimDistance));
    }

    public static CameraPose LookAt(Vec3 position, Vec3 aim, double lens) =>
        Looking(position, aim - position, lens, (aim - position).Length);

    /// <summary>A direction from its heading (radians round from -z toward -x, i.e. turning left) and its pitch (radians up).</summary>
    public static Vec3 Direction(double yaw, double pitch) =>
        new(-Math.Sin(yaw) * Math.Cos(pitch), Math.Sin(pitch), -Math.Cos(yaw) * Math.Cos(pitch));

    /// <summary>The heading of a direction, as <see cref="Direction"/> takes it.</summary>
    public static double Yaw(Vec3 direction) => Math.Atan2(-direction.X, -direction.Z);
}

/// <summary>
/// A shot's camera, solved: one pose for every frame of the shot (DESIGN.md 4.3), or a single pose when
/// the camera stands still. The properties of the first pose are at hand on the camera itself.
/// </summary>
public sealed record SolvedCamera(
    BoundShot Shot,
    IReadOnlyList<CameraPose> Poses,
    double Pitch,
    Vec3 Facing,
    int FirstFrame,
    int LastFrame)
{
    /// <summary>The picture is 16:9: a full-frame sensor (36 mm wide) cut to 36 x 20.25 mm.</summary>
    public const double SensorWidth = 36, SensorHeight = 20.25, Aspect = SensorWidth / SensorHeight;

    /// <summary>Over whose shoulder, as solved: the line of action may choose the shoulder that was not said (DESIGN.md 5.2, point 3).</summary>
    public BoundOver? OverSolved { get; init; }

    public BoundOver? Over => OverSolved ?? Shot.Over;

    public CameraPose Start => Poses[0];
    public CameraPose End => Poses[^1];
    public bool Moves => Poses.Count > 1;

    /// <summary>The pose at a frame of the dance (the first or the last outside the shot).</summary>
    public CameraPose PoseAt(int frame) => Poses[Math.Clamp(frame - FirstFrame, 0, Poses.Count - 1)];

    public Vec3 Position => Start.Position;
    public Vec3 Forward => Start.Forward;
    public Vec3 Up => Start.Up;
    public Vec3 Right => Start.Right;
    public Vec3 Aim => Start.Aim;
    public double FocalLength => Start.FocalLength;
    public double HorizontalFov => Start.HorizontalFov;
    public double VerticalFov => Start.VerticalFov;

    /// <summary>Where a point falls in the picture of the first pose (<see cref="CameraPose.Project"/>).</summary>
    public (double X, double Y, double Depth) Project(Vec3 p) => Start.Project(p);
}

/// <summary>
/// Solves the camera of each shot. A fixed camera (DESIGN.md 3.2, points 4 to 6; the rules in 3.2.2): from
/// the side asked for, in the subject's own directions, at the angle asked for, as close as the lens of the
/// size allows with everything the size frames inside the picture at every frame of the shot. A moving
/// camera (DESIGN.md 4.2; the rules in 4.4): a pose for every frame, the movement eased in and out over
/// the whole shot; a hand-placed camera (`at`); a shot over a shoulder (`over`).
/// </summary>
public static class CameraSolver
{
    /// <summary>The lens of each size, in mm (35 mm full frame).</summary>
    public static double FocalLength(ShotSize size) => size switch { ShotSize.Wide => 35, ShotSize.Medium => 50, _ => 85 };

    /// <summary>Degrees the camera tilts up (low) or down (high) from level; eye is level.</summary>
    public static double Pitch(ShotAngle angle) => angle switch { ShotAngle.Low => 20, ShotAngle.High => -30, _ => 0 };

    /// <summary>How much of the half picture, from its middle to an edge, what is framed may take.</summary>
    private static double Fill(ShotSize size) => size switch { ShotSize.Wide => 0.8, ShotSize.Insert => 0.7, _ => 0.92 };

    /// <summary>Lowest a camera stands, in metres above the floor; a low angle tilts less rather than go under it.</summary>
    public const double LowestCamera = 0.2;

    /// <summary>Nearest a framed point may be to the camera, in metres.</summary>
    private const double Nearest = 0.3;

    /// <summary>
    /// A subject that faces every way in turn during the shot has no front: the camera takes the
    /// audience's side (+z). Below this share of one direction, it is so.
    /// </summary>
    private const double Steady = 0.35;

    /// <summary>A camera that follows or turns after its subject smooths the subject's path over about this many seconds (a Gaussian's sigma).</summary>
    private const double Smoothing = 0.3;

    /// <summary>The lens of a hand-placed camera with neither a lens nor a size.</summary>
    private const double DefaultLens = 50;

    /// <summary>A fixed camera whose subject takes less than this share of the picture, on average, is told of `follow` and `pan` (DESIGN.md 4.2, point 9).</summary>
    public const double SmallSubject = 0.5;

    private static string N(double value) => Math.Round(value, 1).ToString(CultureInfo.InvariantCulture);

    public static List<SolvedCamera> Solve(BoundFile bound, List<Diagnostic> diagnostics) => Solve(bound, diagnostics, out _);

    /// <summary>
    /// Every shot's camera, in order, following the line of action as it goes (DESIGN.md 5): a shot over a
    /// shoulder whose shoulder is not said takes the one on the side the line has, and a group turned apart
    /// (HM2004) from the front or the back turns that way too. <paramref name="lines"/>: each camera's review.
    /// </summary>
    public static List<SolvedCamera> Solve(BoundFile bound, List<Diagnostic> diagnostics, out List<LineReview> lines)
    {
        var cameras = new List<SolvedCamera>();
        lines = [];
        if (bound.Dance is not { } dance)
            return cameras;
        var line = new LineOfAction(dance, bound.LineStatements);
        var set = bound.Scene;
        foreach (var shot in bound.Shots)
        {
            if (shot.Look.Count == 0)
                continue;
            line.Enter(shot);
            var camera = KeepInside(SolveShot(shot, dance, diagnostics, line, set), set, dance.Fps, diagnostics);
            cameras.Add(camera);
            lines.Add(line.Leave(camera, diagnostics));
        }
        return cameras;
    }

    /// <summary>What every way of solving a shot starts from.</summary>
    private sealed class Setup
    {
        public required BoundShot Shot;
        public required Dance Dance;
        public required Scene Set;
        public required JointNames Joints;
        public required int First, Last;
        public required ShotSize Size;
        public required double Lens;
        public required Vec3 Front;
        public required Vec3 TowardCamera;

        /// <summary>What the size frames of the targets, at each frame of the shot (index 0 is the first frame).</summary>
        public required List<List<(Vec3 P, double R)>> PerFrame;

        public IEnumerable<(Vec3 P, double R)> All => PerFrame.SelectMany(f => f);
        public int Count => Last - First + 1;
        public bool WholeFigure => Shot.Look.Any(t => t.Part is null && !t.IsThing);
    }

    /// <summary>The share of a `pan to` shot spent on the first subject, and where the turn to the second ends (DESIGN.md 8.8).</summary>
    public const double PanToTurns = 0.3, PanToTurned = 0.7;

    public static SolvedCamera SolveShot(BoundShot shot, Dance dance, List<Diagnostic> diagnostics, LineOfAction? line = null, Scene? set = null)
    {
        if (shot.Move is { Kind: MoveKind.Pan } && shot.PanTo.Count > 0)
            return SolvePanTo(shot, dance, diagnostics, line, set);
        set ??= Scene.Empty;
        var joints = new JointNames(dance);
        var (first, last) = dance.FramesOf(shot.Start, shot.End);
        var figures = shot.Look.Where(t => !t.IsThing).Select(t => t.Figure).Distinct().Select(name => dance.Figures.First(f => f.Name == name)).ToList();

        // Which way the subject faces over the shot: the mean of every frame's.
        var sum = Vec3.Zero;
        int counted = 0;
        foreach (var figure in figures)
        {
            for (int f = first; f <= last; f++)
            {
                if (Facing(figure, f, joints) is { } facing)
                {
                    sum += facing;
                    counted++;
                }
            }
        }
        var front = counted > 0 && sum.Length / counted >= Steady ? sum.Normalized() : new Vec3(0, 0, 1);
        if (counted > 0 && sum.Length / counted < Steady && figures.Count >= 2 && figures.All(f => Steadiness(f, first, last, joints) >= Steady))
        {
            // Each faces one way, but they face each other (M3: a conversation): their front is square to the line between
            // the first two, on the audience's side. Not "every way in turn": that is one who turns about.
            var a = MeanHips(figures[0], first, last, joints);
            var b = MeanHips(figures[1], first, last, joints);
            var square = (b - a).Flat.Cross(Vec3.Up).Normalized();
            if (square.Length > 1e-9)
            {
                front = square.Z < -1e-9 || (Math.Abs(square.Z) <= 1e-9 && square.X < 0) ? -square : square;
                counted = -1;   // said: no HM2002
            }
        }
        if (figures.Count == 0 && shot.Look.FirstOrDefault(t => t.IsThing) is { } thing)
        {
            // Only things (M3): the front of the first — a held prop's is its holder's — in the middle of the shot.
            int middle = (first + last) / 2;
            front = set.FrontOf(thing.Figure, dance, middle, (name, frame) =>
                dance.Figures.FirstOrDefault(f => f.Name == name) is { } holder ? Facing(holder, frame, joints) : null).Flat.Normalized();
            if (front.Length < 1e-9)
                front = new Vec3(0, 0, 1);
        }
        if (counted > 0 && sum.Length / counted < Steady && shot.At is null && shot.Over is null)
            diagnostics.Add(new Diagnostic("HM2002", DiagnosticSeverity.Info, shot.Syntax.Number.Span,
                $"In shot {shot.Number} {Subject(shot)} faces every way in turn: its front is taken as the audience's side."));
        var left = Vec3.Up.Cross(front);
        double side = SideDegrees(shot.Side) * Math.PI / 180;

        var size = shot.Size ?? ShotSize.Medium;
        var s = new Setup
        {
            Shot = shot,
            Dance = dance,
            Set = set,
            Joints = joints,
            First = first,
            Last = last,
            Size = size,
            Lens = shot.Lens ?? (shot.Size is { } written ? FocalLength(written) : DefaultLens),
            Front = front,
            TowardCamera = front * Math.Cos(side) + left * Math.Sin(side),
            PerFrame = FramedPerFrame(shot, dance, first, last, size, joints, set),
        };

        // The side the line of action asks this shot to keep (DESIGN.md 5.2, point 3), or 0.
        int keep = line is not null && line.Side != 0 && line.Concerns(shot) ? line.Side : 0;
        if (shot.At is { } at)
            return SolveAt(s, at);
        if (shot.Over is { } over)
        {
            var solved = SolveOver(s, over);
            if (keep != 0 && !over.ShoulderSaid && line!.SideOf(solved.Position, first) == -keep)
            {
                var other = SolveOver(s, over with { LeftShoulder = !over.LeftShoulder });
                if (line.SideOf(other.Position, first) != -keep)
                    return other with { OverSolved = over with { LeftShoulder = !over.LeftShoulder } };
            }
            return solved;
        }
        if (figures.Count >= 2)
            KeepApart(s, side, left, figures, diagnostics, keep == 0 ? null : p => line!.SideOf(p, first) != -keep);

        var move = shot.Move;
        switch (move?.Kind)
        {
            case MoveKind.Follow:
                return SolveFollow(s);
            case MoveKind.Pan or MoveKind.Tilt when move.Amount is null:
                return SolveTracking(s, move.Kind == MoveKind.Pan);
        }

        var (start, pitch) = FixedPose(s, size, Pitch(shot.Angle), s.Lens, s.All.ToList(), diagnostics, shot.Syntax.Angle?.Span);
        if (move is null)
        {
            var camera = new SolvedCamera(shot, [start], pitch, front, first, last);
            WarnSmallSubject(s, camera, diagnostics);
            return camera;
        }

        Func<double, CameraPose> path = move.Kind switch
        {
            MoveKind.Dolly => Dolly(s, start, move, diagnostics),
            MoveKind.Truck => Truck(start, move),
            MoveKind.Track => Track(s, start, move),
            MoveKind.Zoom => Zoom(s, start, move),
            MoveKind.Crane => Crane(s, start, move, diagnostics),
            MoveKind.Orbit => Orbit(start, move),
            _ => Turn(start, move),   // pan and tilt by an amount
        };
        var poses = new List<CameraPose>(s.Count);
        for (int i = 0; i < s.Count; i++)
            poses.Add(path(Ease(s.Count == 1 ? 1 : (double)i / (s.Count - 1))));
        return new SolvedCamera(shot, poses, pitch, front, first, last);
    }

    /// <summary>The longest a `pan to` camera's lens is at the least (a far camera: DESIGN.md 8.9).</summary>
    public const double PanToLens = 85;

    /// <summary>Half a person's width, with a little room: what of the other must be in the picture beside the one in the middle.</summary>
    private const double PersonHalfWidth = 0.45;

    /// <summary>
    /// `look zundamon pan to metan` (DESIGN.md 8.8, 8.9): from far off, on a long lens, it holds on the first on a third of
    /// the picture, turns to the second (from <see cref="PanToTurns"/> to <see cref="PanToTurned"/> of the shot, eased) and
    /// holds on it on the other third. The picture is as wide as the shot's size asks, or wider: just wide enough that the
    /// other is still in it; so neither leaves while it turns (close by, a turn between two people sweeps over nobody), and
    /// no empty room is left at the watched one's side (one in the very middle leaves half a picture of it). It
    /// stands in front of the two, from the side the shot says, at the height that keeps the size's angle.
    /// </summary>
    private static SolvedCamera SolvePanTo(BoundShot shot, Dance dance, List<Diagnostic> diagnostics, LineOfAction? line, Scene? set)
    {
        var alone = shot with { Move = null, PanTo = [] };
        var a = SolveShot(alone, dance, diagnostics, line, set);
        var b = SolveShot(alone with { Look = shot.PanTo }, dance, [], line, set);
        var from = a.Start;
        var to = b.Start;
        var middle = Lerp(from.Aim, to.Aim, 0.5);
        double apart = (to.Aim - from.Aim).Flat.Length;
        // The half width of the picture at the subject: the size's, or what keeps the other in with the one watched on a
        // third of the picture (a third of the half width off the middle, toward its own side): h/3 + h ≥ apart + person.
        double sized = (from.Aim - from.Position).Length * SolvedCamera.SensorWidth / (2 * from.FocalLength);
        double half = Math.Max(sized, 0.75 * (apart + PersonHalfWidth));
        // The aim stands that far from the one watched toward the other, never past the middle of the two.
        double off = apart < 1e-9 ? 0 : Math.Min(half / 3, apart / 2) / apart;
        var aimFrom = Lerp(from.Aim, to.Aim, off);
        var aimTo = Lerp(to.Aim, from.Aim, off);
        double lens = Math.Max(from.FocalLength, PanToLens);
        double distance = 2 * half * lens / SolvedCamera.SensorWidth;
        var toward = (Lerp(from.Position, to.Position, 0.5) - middle).Flat.Normalized();
        if (toward.Length < 1e-9)
            toward = new Vec3(0, 0, 1);
        // The same angle as the size's camera: as far above (or below) the aim, for the distance.
        double rise = (from.Position.Y - from.Aim.Y) / Math.Max(1e-6, (from.Position - from.Aim).Flat.Length);
        var at = middle + toward * distance;
        at = at with { Y = middle.Y + rise * distance };
        set ??= Scene.Empty;
        at = at with { Y = Math.Max(at.Y, set.FloorAt(at) + LowestCamera) };
        var poses = new List<CameraPose>();
        int count = Math.Max(1, a.LastFrame - a.FirstFrame + 1);
        for (int i = 0; i < count; i++)
        {
            double t = count == 1 ? 1 : (double)i / (count - 1);
            double k = Ease(Math.Clamp((t - PanToTurns) / (PanToTurned - PanToTurns), 0, 1));
            poses.Add(CameraPose.LookAt(at, Lerp(aimFrom, aimTo, k), lens));
        }
        return new SolvedCamera(shot, poses, a.Pitch, a.Facing, a.FirstFrame, a.LastFrame);
    }

    /// <summary>Slow out, slow in (DESIGN.md 4.2, point 3): 0 to 1 as t goes 0 to 1, still at both ends.</summary>
    public static double Ease(double t) => t * t * (3 - 2 * t);

    private static Vec3 Lerp(Vec3 a, Vec3 b, double t) => a + (b - a) * t;

    /// <summary>Between two poses: where it stands and what it aims at, each on a straight line; the lens too.</summary>
    private static CameraPose Between(CameraPose a, CameraPose b, double t) =>
        CameraPose.LookAt(Lerp(a.Position, b.Position, t), Lerp(a.Aim, b.Aim, t), a.FocalLength + (b.FocalLength - a.FocalLength) * t);

    /// <summary>
    /// The fixed camera: the pose that frames the points, with the floor rule — a low angle that would put
    /// the camera under the floor tilts less (HM2001 when <paramref name="angleSpan"/> is given).
    /// </summary>
    private static (CameraPose Pose, double Pitch) FixedPose(Setup s, ShotSize size, double pitch, double lens, List<(Vec3 P, double R)> points,
        List<Diagnostic>? diagnostics, TextSpan? angleSpan)
    {
        var camera = Place(size, s.WholeFigure, -s.TowardCamera, pitch, lens, points);
        if (!Clear(s, camera.Position, points) && pitch > 0)
        {
            // Tilted up, the camera went under the floor (or under the stage's edge) to frame the feet: tilt it less, as much as it can.
            double low = 0, high = pitch;
            for (int i = 0; i < 30; i++)
            {
                double mid = (low + high) / 2;
                if (Clear(s, Place(size, s.WholeFigure, -s.TowardCamera, mid, lens, points).Position, points))
                    low = mid;
                else
                    high = mid;
            }
            camera = Place(size, s.WholeFigure, -s.TowardCamera, low, lens, points);
            // What stopped it: the floor just past where it stopped, or the stage's edge.
            var past = Place(size, s.WholeFigure, -s.TowardCamera, Math.Min(pitch, low + 0.5), lens, points).Position;
            bool underFloor = past.Y < s.Set.FloorAt(past) + LowestCamera;
            diagnostics?.Add(new Diagnostic("HM2001", DiagnosticSeverity.Info, angleSpan ?? s.Shot.Syntax.Number.Span,
                $"Shot {s.Shot.Number} looks up {N(low)}°, not {N(pitch)}°: any lower and " +
                (underFloor ? "the camera would be under the floor." : "the stage's edge would hide what it frames (the camera comes up to the stage's floor).")));
            return (camera, low);
        }
        return (camera, pitch);
    }

    /// <summary>
    /// Whether a camera at <paramref name="at"/> is above the floor under it and, off a stage and lower than its floor, sees
    /// every framed point on the stage over the stage's edge (the bottom of each point's room, but not below the stage's floor):
    /// from the audience's floor the deck's front hides the feet (DESIGN.md 8.6).
    /// </summary>
    private static bool Clear(Setup s, Vec3 at, List<(Vec3 P, double R)> points)
    {
        if (at.Y < s.Set.FloorAt(at) + LowestCamera)
            return false;
        if (s.Set.Deck is not { } deck || deck.OnStage(at) || at.Y >= 0)
            return true;
        foreach (var (p, r) in points)
        {
            if (!deck.OnStage(p))
                continue;
            double low = Math.Max(p.Y - r, 0);
            // Where the line from the camera to the point comes over the stage's edge (the rectangle, in x and z).
            double enter = 0;
            foreach (var (from, to, half) in new[] { (at.X, p.X, deck.Width / 2), (at.Z, p.Z, deck.Depth / 2) })
            {
                if (Math.Abs(from) <= half || Math.Abs(to - from) < 1e-9)
                    continue;
                double edge = from > half ? half : -half;
                enter = Math.Max(enter, (edge - from) / (to - from));
            }
            if (at.Y + (low - at.Y) * enter < -1e-6)
                return false;
        }
        return true;
    }

    private static string Subject(BoundShot shot) => string.Join(" and ", shot.Look.Select(t => t.Figure).Distinct());

    /// <summary>Degrees round from the subject's front toward its left.</summary>
    public static double SideDegrees(ShotSide side) => side switch
    {
        ShotSide.FrontLeft => 45,
        ShotSide.Left => 90,
        ShotSide.BackLeft => 135,
        ShotSide.Back => 180,
        ShotSide.BackRight => -135,
        ShotSide.Right => -90,
        ShotSide.FrontRight => -45,
        _ => 0,
    };

    /// <summary>
    /// The camera looking along <paramref name="horizontal"/> tilted by <paramref name="pitch"/>, as close
    /// as it can be with every point inside the picture. Along each of the picture's axes the camera's
    /// distance has a least value where the points just fit; it takes the larger, and centres the points
    /// along the other axis — except that a medium or a close shot of a whole figure stands its lowest
    /// point (the waist, the chest) on the bottom edge, as the size says.
    /// </summary>
    private static CameraPose Place(ShotSize size, bool wholeFigure, Vec3 horizontal, double pitch, double lens, List<(Vec3 P, double R)> points)
    {
        double p = pitch * Math.PI / 180;
        var forward = (horizontal.Flat.Normalized() * Math.Cos(p) + Vec3.Up * Math.Sin(p)).Normalized();
        var right = forward.Cross(Vec3.Up).Normalized();
        var up = right.Cross(forward);

        double fill = Fill(size);
        double tx = SolvedCamera.SensorWidth / 2 / lens * fill, ty = SolvedCamera.SensorHeight / 2 / lens * fill;

        double xHigh = double.MinValue, xLow = double.MaxValue, yHigh = double.MinValue, yLow = double.MaxValue, near = double.MinValue;
        foreach (var (point, r) in points)
        {
            double px = point.Dot(right), py = point.Dot(up), pz = point.Dot(forward);
            xHigh = Math.Max(xHigh, px + r - pz * tx);
            xLow = Math.Min(xLow, px - r + pz * tx);
            yHigh = Math.Max(yHigh, py + r - pz * ty);
            yLow = Math.Min(yLow, py - r + pz * ty);
            near = Math.Max(near, Nearest + r - pz);
        }
        // The camera at a·right + b·up − d·forward: a point is inside when |x| ≤ z·tx and |y| ≤ z·ty, z = pz + d.
        double d = Math.Max(Math.Max((xHigh - xLow) / (2 * tx), (yHigh - yLow) / (2 * ty)), near);
        double a = ((xHigh - d * tx) + (xLow + d * tx)) / 2;
        double bLow = yHigh - d * ty, bHigh = yLow + d * ty;
        bool standOnBottom = size != ShotSize.Wide && wholeFigure;
        double b = standOnBottom ? bHigh : (bLow + bHigh) / 2;

        var position = right * a + up * b - forward * d;
        // The point it aims at: straight ahead, as far as the middle of what is framed.
        var centre = Centre(points);
        return new CameraPose(position, forward, up, right, lens, position + forward * Math.Max(Nearest, (centre - position).Dot(forward)));
    }

    private static Vec3 Centre(IReadOnlyCollection<(Vec3 P, double R)> points) =>
        points.Count == 0 ? Vec3.Zero : points.Aggregate(Vec3.Zero, (s, x) => s + x.P) * (1.0 / points.Count);

    /// <summary>Whether every point, with the room it needs, is inside the picture (its share <paramref name="fill"/> of the half picture).</summary>
    private static bool Fits(CameraPose pose, List<(Vec3 P, double R)> points, double fill)
    {
        double tx = SolvedCamera.SensorWidth / 2 / pose.FocalLength * fill, ty = SolvedCamera.SensorHeight / 2 / pose.FocalLength * fill;
        foreach (var (point, r) in points)
        {
            var d = point - pose.Position;
            double z = d.Dot(pose.Forward);
            if (z - r < Nearest || Math.Abs(d.Dot(pose.Right)) + r > z * tx || Math.Abs(d.Dot(pose.Up)) + r > z * ty)
                return false;
        }
        return true;
    }

    /// <summary>The least distance in [Nearest, 300] m at which <paramref name="fits"/> holds (it holds from there on, near enough).</summary>
    private static double LeastDistance(Func<double, bool> fits)
    {
        double low = Nearest, high = 300;
        if (fits(low))
            return low;
        for (int i = 0; i < 40; i++)
        {
            double mid = (low + high) / 2;
            if (fits(mid))
                high = mid;
            else
                low = mid;
        }
        return high;
    }

    /// <summary>
    /// The middle of what is framed at each frame, smoothed over <see cref="Smoothing"/> seconds: at each frame a
    /// straight line fitted to the frames about it, Gaussian-weighted. The whole shot is known, so it does not
    /// lag; and a line, not a mean, so that at the ends of the shot (where the frames about it are all on one
    /// side) a steady walk is not pulled back.
    /// </summary>
    private static List<Vec3> SmoothedCentres(Setup s)
    {
        var raw = s.PerFrame.Select(f => Centre(f)).ToList();
        double sigma = Math.Max(1, Smoothing * s.Dance.Fps);
        int reach = (int)Math.Ceiling(3 * sigma);
        var smooth = new List<Vec3>(raw.Count);
        for (int i = 0; i < raw.Count; i++)
        {
            double sw = 0, st = 0, stt = 0;
            var sp = Vec3.Zero;
            var stp = Vec3.Zero;
            for (int k = Math.Max(0, i - reach); k <= Math.Min(raw.Count - 1, i + reach); k++)
            {
                double t = k - i, w = Math.Exp(-0.5 * t * t / (sigma * sigma));
                sw += w;
                st += w * t;
                stt += w * t * t;
                sp += raw[k] * w;
                stp += raw[k] * (w * t);
            }
            // The fitted line's value at t = 0: (stt·Σwp − st·Σwtp) / (sw·stt − st²).
            double det = sw * stt - st * st;
            smooth.Add(det < 1e-9 ? sp * (1 / sw) : (sp * stt - stp * st) * (1 / det));
        }
        return smooth;
    }

    /// <summary>The direction a camera at the shot's side and angle looks along.</summary>
    private static Vec3 Along(Setup s, double pitchDegrees)
    {
        double p = pitchDegrees * Math.PI / 180;
        return ((-s.TowardCamera).Flat.Normalized() * Math.Cos(p) + Vec3.Up * Math.Sin(p)).Normalized();
    }

    /// <summary>
    /// `dolly in`, `dolly out to wide`, `dolly in 0.5m` (DESIGN.md 4.2, point 1): the camera rolls along its
    /// own heading and keeps its lens. Said by the size, it ends where that size frames the subject (the next
    /// one closer or wider, or the one after `to`); said in metres, it goes that far.
    /// </summary>
    private static Func<double, CameraPose> Dolly(Setup s, CameraPose start, MoveSyntax move, List<Diagnostic> diagnostics)
    {
        var heading = start.Forward.Flat.Normalized();
        double metres;
        if (move.Amount is { } amount)
        {
            metres = move.Way == MoveWay.In ? amount : -amount;
        }
        else
        {
            // As far along its track as the fixed camera of that size stands from the subject: the camera
            // keeps its height and heading (a dolly rolls on the floor), so only the distance is the size's.
            var to = move.ToSize?.Value ?? Step(s.Size, move.Way == MoveWay.In ? 1 : -1);
            var points = FramedPerFrame(s.Shot, s.Dance, s.First, s.Last, to, s.Joints, s.Set).SelectMany(f => f).ToList();
            var sized = FixedPose(s, to, start.Pitch, start.FocalLength, points, null, null).Pose;
            var centre = Centre(points);
            metres = (centre - start.Position).Dot(heading) - (centre - sized.Position).Dot(heading);
        }
        var delta = heading * metres;
        return t => start with { Position = start.Position + delta * t, Aim = start.Aim + delta * t };
    }

    private static ShotSize Step(ShotSize size, int closer)
    {
        int rank = Math.Clamp((size switch { ShotSize.Wide => 0, ShotSize.Medium => 1, _ => 2 }) + closer, 0, 2);
        return rank switch { 0 => ShotSize.Wide, 1 => ShotSize.Medium, _ => ShotSize.Close };
    }

    /// <summary>`truck left 1m`: sideways, to the camera's own left or right, looking the same way. Without an amount, a third of the picture's width at the subject.</summary>
    private static Func<double, CameraPose> Truck(CameraPose start, MoveSyntax move)
    {
        double distance = (start.Aim - start.Position).Length;
        double metres = move.Amount ?? distance * SolvedCamera.SensorWidth / start.FocalLength / 3;
        var delta = start.Right * (move.Way == MoveWay.Right ? metres : -metres);
        return t => start with { Position = start.Position + delta * t, Aim = start.Aim + delta * t };
    }

    /// <summary>
    /// `track left`, `track right 3m` (DESIGN.md 8.8): sideways past the subject on a straight line, turning to keep it in
    /// the picture. The line has the fixed camera in its middle (from half the way to one side to half the way to the
    /// other). It aims at the middle of what the size frames, from its lowest point to its highest (a medium two-shot is
    /// as far away as its width asks: aimed as the fixed camera is, its people sat low in the picture). The lens stays.
    /// Without an amount, as far as the camera stands from the subject, and 1.5 m at least: a bold move.
    /// </summary>
    private static Func<double, CameraPose> Track(Setup s, CameraPose start, MoveSyntax move)
    {
        var points = s.All.ToList();
        double low = points.Count > 0 ? points.Min(p => p.P.Y - p.R) : start.Aim.Y, high = points.Count > 0 ? points.Max(p => p.P.Y + p.R) : start.Aim.Y;
        var pivot = start.Aim with { Y = (low + high) / 2 };
        double metres = move.Amount ?? Math.Max(1.5, (pivot - start.Position).Flat.Length);
        var across = start.Right.Flat.Normalized() * (move.Way == MoveWay.Right ? metres : -metres);
        return t => CameraPose.LookAt(start.Position + across * (t - 0.5), pivot, start.FocalLength);
    }

    /// <summary>
    /// `zoom in`, `zoom in to close`, `zoom out to wide` (DESIGN.md 8.8): the camera stays where the shot's size puts it and
    /// changes its lens, turning to where the size it ends at frames the subject. The lens goes in equal ratios (a zoom
    /// that looks even), from the shot's to the one that frames the next size (or the one after `to`) from here.
    /// </summary>
    private static Func<double, CameraPose> Zoom(Setup s, CameraPose start, MoveSyntax move)
    {
        var to = move.ToSize?.Value ?? Step(s.Size, move.Way == MoveWay.In ? 1 : -1);
        var points = FramedPerFrame(s.Shot, s.Dance, s.First, s.Last, to, s.Joints, s.Set).SelectMany(f => f).ToList();
        var sized = FixedPose(s, to, start.Pitch, start.FocalLength, points, null, null).Pose;
        var centre = Centre(points);
        double from = start.FocalLength;
        double guess = Math.Clamp(from * (centre - start.Position).Length / Math.Max(1e-6, (centre - sized.Position).Length), 10, 400);
        // What it ends looking at: the point the camera of that size aims at, seen from here.
        var aim = sized.Aim;
        // Zooming in, the longest lens up to that guess that still has all the size frames in the picture at every frame.
        double end = guess;
        if (move.Way == MoveWay.In && !Fits(CameraPose.LookAt(start.Position, aim, guess), points, Fill(to)))
        {
            double low = from, high = guess;
            for (int i = 0; i < 30; i++)
            {
                double mid = (low + high) / 2;
                if (Fits(CameraPose.LookAt(start.Position, aim, mid), points, Fill(to)))
                    low = mid;
                else
                    high = mid;
            }
            end = low;
        }
        return t => CameraPose.LookAt(start.Position, Lerp(start.Aim, aim, t), from * Math.Pow(end / from, t));
    }

    /// <summary>
    /// `crane up`, `crane down to low`, `crane up 1m`: up or down, still looking at the subject. Said by the
    /// angle (the next one higher or lower, or the one after `to`), it ends where that angle frames it.
    /// </summary>
    private static Func<double, CameraPose> Crane(Setup s, CameraPose start, MoveSyntax move, List<Diagnostic> diagnostics)
    {
        if (move.Amount is { } metres)
        {
            var delta = Vec3.Up * (move.Way == MoveWay.Up ? metres : -metres);
            return t => CameraPose.LookAt(start.Position + delta * t, start.Aim, start.FocalLength);
        }
        var angle = move.ToAngle?.Value ?? StepAngle(s.Shot.Angle, move.Way == MoveWay.Up ? 1 : -1);
        var end = FixedPose(s, s.Size, Pitch(angle), start.FocalLength, s.All.ToList(), null, null).Pose;
        return t => Between(start, end, t);
    }

    private static ShotAngle StepAngle(ShotAngle angle, int higher)
    {
        int rank = Math.Clamp((angle switch { ShotAngle.Low => 0, ShotAngle.Eye => 1, _ => 2 }) + higher, 0, 2);
        return rank switch { 0 => ShotAngle.Low, 1 => ShotAngle.Eye, _ => ShotAngle.High };
    }

    /// <summary>
    /// `orbit left 90` (DESIGN.md 4.2, point 7): round the subject, about the upright line through the
    /// point the camera aims at, at the distance it began; toward the camera's own left or right. 90° when not said.
    /// </summary>
    private static Func<double, CameraPose> Orbit(CameraPose start, MoveSyntax move)
    {
        double degrees = move.Amount ?? 90;
        // Turning the offset about +y by a positive angle moves the camera to its right.
        double total = (move.Way == MoveWay.Right ? 1 : -1) * degrees * Math.PI / 180;
        var pivot = start.Aim;
        var offset = start.Position - pivot;
        return t =>
        {
            double a = total * t, c = Math.Cos(a), sn = Math.Sin(a);
            var turned = new Vec3(offset.X * c + offset.Z * sn, offset.Y, -offset.X * sn + offset.Z * c);
            return CameraPose.LookAt(pivot + turned, pivot, start.FocalLength);
        };
    }

    /// <summary>`pan left 30`, `tilt up 15`: the camera stands where it is and turns by that much, whatever the subject does.</summary>
    private static Func<double, CameraPose> Turn(CameraPose start, MoveSyntax move)
    {
        double yaw0 = CameraPose.Yaw(start.Forward), pitch0 = Math.Asin(Math.Clamp(start.Forward.Y, -1, 1));
        double amount = (move.Amount ?? 0) * Math.PI / 180;
        double yawBy = move.Kind == MoveKind.Pan ? (move.Way == MoveWay.Left ? amount : -amount) : 0;
        double pitchBy = move.Kind == MoveKind.Tilt ? (move.Way == MoveWay.Up ? amount : -amount) : 0;
        double distance = (start.Aim - start.Position).Length;
        const double most = 85 * Math.PI / 180;
        return t => CameraPose.Looking(start.Position, CameraPose.Direction(yaw0 + yawBy * t, Math.Clamp(pitch0 + pitchBy * t, -most, most)), start.FocalLength, distance);
    }

    /// <summary>
    /// `pan` or `tilt` without an amount (DESIGN.md 4.2, point 4): the camera stands still and turns after
    /// the subject (the middle of what the size frames, smoothed). Pan turns the heading and keeps the
    /// angle; tilt keeps the heading. It stands on the shot's side and angle from the subject's mean
    /// place, as near as it can be with what the size frames inside the picture at every frame.
    /// </summary>
    private static SolvedCamera SolveTracking(Setup s, bool pan)
    {
        var centres = SmoothedCentres(s);
        var mean = centres.Aggregate(Vec3.Zero, (a, b) => a + b) * (1.0 / centres.Count);
        double pitch = Pitch(s.Shot.Angle);
        var along = Along(s, pitch);
        double fill = Fill(s.Size);

        CameraPose PoseAt(Vec3 position, int i)
        {
            var toward = centres[i] - position;
            double yaw = pan ? CameraPose.Yaw(toward) : CameraPose.Yaw(along);
            double p = pan ? pitch * Math.PI / 180 : Math.Atan2(toward.Y, toward.Flat.Length);
            return CameraPose.Looking(position, CameraPose.Direction(yaw, p), s.Lens, toward.Length);
        }
        Vec3 Stand(double d)
        {
            var at = mean - along * d;
            return at with { Y = Math.Max(at.Y, s.Set.FloorAt(at) + LowestCamera) };
        }
        double distance = LeastDistance(d =>
        {
            var position = Stand(d);
            for (int i = 0; i < s.Count; i++)
                if (!Fits(PoseAt(position, i), s.PerFrame[i], fill))
                    return false;
            return true;
        });
        var stand = Stand(distance);
        var poses = Enumerable.Range(0, s.Count).Select(i => PoseAt(stand, i)).ToList();
        return new SolvedCamera(s.Shot, poses, pitch, s.Front, s.First, s.Last);
    }

    /// <summary>
    /// `follow` (DESIGN.md 4.2, point 5): the camera keeps its distance, side and height to the subject
    /// (the middle of what the size frames, smoothed, so that it does not shake; the whole shot is known,
    /// so it does not lag). The side is the shot's, in the directions of the stage over the shot (it does
    /// not swing round when the subject turns). The size frames the subject at each moment: the distance
    /// is the least at which it does at every frame.
    /// </summary>
    private static SolvedCamera SolveFollow(Setup s)
    {
        var centres = SmoothedCentres(s);
        double pitch = Pitch(s.Shot.Angle);
        var along = Along(s, pitch);
        double fill = Fill(s.Size);
        CameraPose PoseAt(double d, int i)
        {
            var at = centres[i] - along * d;
            at = at with { Y = Math.Max(at.Y, s.Set.FloorAt(at) + LowestCamera) };
            return CameraPose.LookAt(at, centres[i], s.Lens);
        }
        double distance = LeastDistance(d =>
        {
            for (int i = 0; i < s.Count; i++)
                if (!Fits(PoseAt(d, i), s.PerFrame[i], fill))
                    return false;
            return true;
        });
        var poses = Enumerable.Range(0, s.Count).Select(i => PoseAt(distance, i)).ToList();
        return new SolvedCamera(s.Shot, poses, pitch, s.Front, s.First, s.Last);
    }

    /// <summary>
    /// `at X Y Z` (DESIGN.md 4.2, point 8): the camera stands where it is put, with the lens written (else the
    /// size's, else 50 mm), and looks at the middle of what it looks at over the shot — or turns after it
    /// with `pan` or `tilt`, or by an amount.
    /// </summary>
    private static SolvedCamera SolveAt(Setup s, Vec3 at)
    {
        var centres = SmoothedCentres(s);
        var mean = centres.Aggregate(Vec3.Zero, (a, b) => a + b) * (1.0 / centres.Count);
        var start = CameraPose.LookAt(at, mean, s.Lens);
        var move = s.Shot.Move;
        List<CameraPose> poses;
        if (move is null)
        {
            poses = [start];
        }
        else if (move.Amount is null)
        {
            bool pan = move.Kind == MoveKind.Pan;
            var toMean = mean - at;
            poses = Enumerable.Range(0, s.Count).Select(i =>
            {
                var toward = centres[i] - at;
                double yaw = CameraPose.Yaw(pan ? toward : toMean);
                double p = Math.Atan2((pan ? toMean : toward).Y, (pan ? toMean : toward).Flat.Length);
                return CameraPose.Looking(at, CameraPose.Direction(yaw, p), s.Lens, toward.Length);
            }).ToList();
        }
        else
        {
            var turn = Turn(start, move);
            poses = Enumerable.Range(0, s.Count).Select(i => turn(Ease(s.Count == 1 ? 1 : (double)i / (s.Count - 1)))).ToList();
        }
        return new SolvedCamera(s.Shot, poses, start.Pitch, s.Front, s.First, s.Last);
    }

    /// <summary>How far behind the near dancer the camera stands over a shoulder, in metres.</summary>
    private const double OverBehind = 1.2;

    /// <summary>
    /// How far beside the shoulder the camera may stand, in metres (M3): two who stand close (a conversation, a metre
    /// apart) cannot be placed as far apart in the picture as <see cref="OverSubjectPlace"/> and <see cref="OverNearEdge"/>
    /// ask from anywhere near the shoulder, and the search went 1.5 m out, which is no longer over it.
    /// </summary>
    private const double OverMostBeside = 0.8;

    /// <summary>
    /// Where alice and the inner edge of bob's head sit across the picture over a shoulder, in shares of the
    /// half picture (+ away from bob). The edge, not the middle: through a long lens the near head is wide.
    /// </summary>
    private const double OverSubjectPlace = 0.3, OverNearEdge = 0.55;

    /// <summary>
    /// `over bob look alice` (DESIGN.md 4.2, point 6): a fixed camera behind bob, on the line from bob to
    /// alice (their mean places over the shot), at the height of bob's head, beside the shoulder asked for
    /// (right when not said). The lens is the one at which the size frames alice; the camera stands as far
    /// beside the shoulder as puts alice a little off the middle (+0.3 of the half picture, away from bob)
    /// and the inner edge of bob's head at -0.55, so that bob's shoulder and head come into the near edge.
    /// </summary>
    private static SolvedCamera SolveOver(Setup s, BoundOver over)
    {
        var dance = s.Dance;
        var j = s.Joints;
        var near = dance.Figures.First(f => f.Name == over.Figure);
        var shoulders = Vec3.Zero;
        double headY = 0;
        for (int f = s.First; f <= s.Last; f++)
        {
            shoulders += j.LeftShoulder >= 0 && j.RightShoulder >= 0
                ? (near.Joint(f, j.LeftShoulder) + near.Joint(f, j.RightShoulder)) * 0.5
                : near.Joint(f, Math.Max(0, j.Chest));
            headY += j.Head >= 0 ? near.Joint(f, j.Head).Y : 1.6;
        }
        shoulders *= 1.0 / s.Count;
        headY /= s.Count;
        var head = shoulders with { Y = headY };

        var points = s.All.ToList();
        var subject = Centre(points);
        var line = (subject - shoulders).Flat.Normalized();
        if (line.Length < 1e-9)
            line = -s.Front;
        // Bob's right, when he faces alice; the camera stands beside the shoulder asked for.
        var beside = line.Cross(Vec3.Up).Normalized() * (over.LeftShoulder ? -1 : 1);
        Vec3 Stand(double sideways) => (shoulders - line * OverBehind + beside * sideways) with { Y = headY + 0.03 };

        // The lens that frames alice at the size, from about where the camera will stand.
        double fill = Fill(s.Size);
        var guess = CameraPose.LookAt(Stand(0.25), subject, 50);
        double needX = 0, needY = 0;
        foreach (var (p, r) in points)
        {
            var d = p - guess.Position;
            double z = Math.Max(Nearest, d.Dot(guess.Forward));
            needX = Math.Max(needX, (Math.Abs(d.Dot(guess.Right)) + r) / z);
            needY = Math.Max(needY, (Math.Abs(d.Dot(guess.Up)) + r) / z);
        }
        double lens = s.Shot.Lens ?? Math.Clamp(Math.Min(
            needX > 0 ? SolvedCamera.SensorWidth / 2 * fill / needX : 300,
            needY > 0 ? SolvedCamera.SensorHeight / 2 * fill / needY : 300), 18, 300);

        double half = Math.Atan(SolvedCamera.SensorWidth / 2 / lens);
        double alicePlace = Math.Atan(OverSubjectPlace * Math.Tan(half)), edgePlace = Math.Atan(OverNearEdge * Math.Tan(half));
        // How far apart alice and the inner edge of bob's head are, seen from beside the shoulder.
        double Apart(double sideways)
        {
            var at = Stand(sideways);
            double a = CameraPose.Yaw((subject - at).Flat), b = CameraPose.Yaw((head - at).Flat);
            double headRadius = Math.Asin(Math.Min(1, HeadRadius / Math.Max(HeadRadius, (head - at).Flat.Length)));
            return Math.Abs(Math.IEEERemainder(a - b, 2 * Math.PI)) - headRadius;
        }
        double low = 0.02, high = OverMostBeside;
        for (int i = 0; i < 40; i++)
        {
            double mid = (low + high) / 2;
            if (Apart(mid) < alicePlace + edgePlace)
                low = mid;
            else
                high = mid;
        }
        var stand = Stand(high);
        var toward = subject - stand;
        // Alice sits off the middle away from bob: the camera turns toward bob's side by her place.
        double yaw = CameraPose.Yaw(toward) + (over.LeftShoulder ? -alicePlace : alicePlace);
        double pitch = Math.Atan2(toward.Y, toward.Flat.Length);
        var pose = CameraPose.Looking(stand, CameraPose.Direction(yaw, pitch), lens, toward.Length);
        return new SolvedCamera(s.Shot, [pose], pose.Pitch, s.Front, s.First, s.Last);
    }

    /// <summary>Above this overlap the dancers of a shot are taken to stand one behind another; below <see cref="ApartEnough"/>, apart (DESIGN.md 4.6).</summary>
    private const double Overlapping = 0.5, ApartEnough = 0.15;

    /// <summary>Room about each body, in metres, when telling whether dancers stand apart: apart means a gap between them, not bodies just touching.</summary>
    private const double ApartGap = 0.1;

    /// <summary>How far round a side may be turned to keep the dancers apart, and the step, in degrees.</summary>
    private const double MostTurn = 45, TurnStep = 5;

    /// <summary>
    /// DESIGN.md 4.6: several dancers seen from the side asked for may stand one behind another (three in a
    /// row facing the audience, filmed `from left`). Then the side turns toward the subject's front by steps of
    /// 5°, up to 45°, until they stand apart in the picture (a three-quarter view still reads as from the
    /// left), or to the turn where they overlap least; HM2004 says so. From the front or the back, it tries
    /// both ways.
    /// </summary>
    private static void KeepApart(Setup s, double side, Vec3 left, List<DanceFigure> figures, List<Diagnostic> diagnostics, Func<Vec3, bool>? sideAllowed = null)
    {
        var points = s.All.ToList();
        double pitch = Pitch(s.Shot.Angle);
        Vec3 Toward(double a) => s.Front * Math.Cos(a) + left * Math.Sin(a);
        CameraPose PoseAt(double a) => Place(s.Size, s.WholeFigure, -Toward(a), pitch, s.Lens, points);
        double Overlap(double a) => MeanOverlap(s, PoseAt(a), figures);

        double first = Overlap(side);
        if (first <= Overlapping)
            return;
        // Toward the front: from the left (+) that is back toward 0, from the right (−) too. From the front or
        // the back either way; the line of action, when it has a side, keeps to the way on that side (DESIGN.md 5.2, point 3).
        double towardFront = Math.Sin(side) > 1e-9 ? -1 : 1;
        double[] ways = Math.Abs(Math.Sin(side)) > 1e-9 ? [towardFront] : [1.0, -1.0];
        if (sideAllowed is not null && ways.Length == 2)
        {
            var kept = ways.Where(w => sideAllowed(PoseAt(side + w * TurnStep * Math.PI / 180).Position)).ToArray();
            if (kept.Length > 0)
                ways = kept;
        }
        double best = side, bestOverlap = first;
        for (double turn = TurnStep; turn <= MostTurn + 1e-9 && bestOverlap >= ApartEnough; turn += TurnStep)
        {
            foreach (double way in ways)
            {
                double a = side + way * turn * Math.PI / 180, overlap = Overlap(a);
                if (overlap < bestOverlap - 1e-9)
                {
                    best = a;
                    bestOverlap = overlap;
                }
                if (bestOverlap < ApartEnough)
                    break;
            }
        }
        if (best == side)
            return;
        s.TowardCamera = Toward(best);
        double degrees = Math.Abs(best - side) * 180 / Math.PI;
        string from = Output.Words.Of(s.Shot.Side);
        string names = string.Join(", ", figures.Select(f => f.Name));
        diagnostics.Add(new Diagnostic("HM2004", DiagnosticSeverity.Info, s.Shot.Syntax.Side?.Span ?? s.Shot.Syntax.Number.Span,
            $"Shot {s.Shot.Number} is filmed {Math.Round(degrees)}° round from {from}{(Math.Abs(Math.Sin(side)) > 1e-9 ? " toward the front" : "")}: "
            + $"from {from} itself {names} stand one behind another (they overlap {Math.Round(first * 100)}% in the picture, now {Math.Round(bestOverlap * 100)}%)."));
    }

    /// <summary>
    /// How much the dancers stand one behind another in a pose's picture: at every third frame, the most any
    /// two of them overlap across the picture (the shared width over the narrower one's), averaged over the
    /// frames. Across, not by area: from high the one behind stands above the one in front, apart in a box
    /// but still crowded in the picture (DESIGN.md 4.6). The arms are left out: held out over a neighbour,
    /// they do not stand behind them.
    /// </summary>
    private static double MeanOverlap(Setup s, CameraPose pose, List<DanceFigure> figures)
    {
        double kx = pose.FocalLength / (SolvedCamera.SensorWidth / 2);
        var body = Enumerable.Range(0, s.Joints.Count)
            .Where(j => !s.Dance.Joints[j].Contains("Elbow") && !s.Dance.Joints[j].Contains("Hand")).ToArray();
        double total = 0;
        int frames = 0;
        for (int f = s.First; f <= s.Last; f += 3)
        {
            var spans = new List<(double Low, double High)>();
            foreach (var figure in figures)
            {
                double low = double.MaxValue, high = double.MinValue;
                foreach (int j in body)
                {
                    var (x, _, depth) = pose.Project(figure.Joint(f, j));
                    if (depth <= 0)
                        continue;
                    double r = ((j == s.Joints.Head ? HeadRadius : Limb) + ApartGap) / depth * kx;
                    low = Math.Min(low, x - r);
                    high = Math.Max(high, x + r);
                }
                if (high > low)
                    spans.Add((low, high));
            }
            double most = 0;
            for (int a = 0; a < spans.Count; a++)
            {
                for (int b = a + 1; b < spans.Count; b++)
                {
                    double shared = Math.Min(spans[a].High, spans[b].High) - Math.Max(spans[a].Low, spans[b].Low);
                    double narrower = Math.Min(spans[a].High - spans[a].Low, spans[b].High - spans[b].Low);
                    if (shared > 0 && narrower > 0)
                        most = Math.Max(most, shared / narrower);
                }
            }
            total += most;
            frames++;
        }
        return frames == 0 ? 0 : total / frames;
    }

    /// <summary>
    /// DESIGN.md 4.2, point 9: a fixed camera that frames the whole of a movement may leave its subject small.
    /// When what the size frames takes, on average over the frames, less than half the picture (the larger of
    /// its share of the width and of the height), HM2003 says so and names `follow` and `pan`.
    /// </summary>
    private static void WarnSmallSubject(Setup s, SolvedCamera camera, List<Diagnostic> diagnostics)
    {
        var pose = camera.Start;
        double kx = pose.FocalLength / (SolvedCamera.SensorWidth / 2), ky = pose.FocalLength / (SolvedCamera.SensorHeight / 2);
        double total = 0;
        int frames = 0;
        foreach (var points in s.PerFrame)
        {
            double xLow = double.MaxValue, xHigh = double.MinValue, yLow = double.MaxValue, yHigh = double.MinValue;
            foreach (var (p, r) in points)
            {
                var (x, y, depth) = pose.Project(p);
                if (depth <= 0)
                    continue;
                xLow = Math.Min(xLow, x - r / depth * kx);
                xHigh = Math.Max(xHigh, x + r / depth * kx);
                yLow = Math.Min(yLow, y - r / depth * ky);
                yHigh = Math.Max(yHigh, y + r / depth * ky);
            }
            if (xHigh < xLow)
                continue;
            total += Math.Max(Math.Min(2, xHigh - xLow) / 2, Math.Min(2, yHigh - yLow) / 2);
            frames++;
        }
        if (frames == 0)
            return;
        double share = total / frames;
        if (share < SmallSubject)
            diagnostics.Add(new Diagnostic("HM2003", DiagnosticSeverity.Warning, s.Shot.Syntax.LookSpan ?? s.Shot.Syntax.Number.Span,
                $"In shot {s.Shot.Number} {string.Join(" ", s.Shot.Look)} takes {Math.Round(share * 100)}% of the picture on average: the fixed camera stands back to keep all of the movement in. To stay close, follow it (`follow`) or turn after it (`pan`)."));
    }

    /// <summary>How steadily one figure faces one way over frames: the length of the mean of its facings (1 when it never turns).</summary>
    private static double Steadiness(DanceFigure figure, int first, int last, JointNames j)
    {
        var sum = Vec3.Zero;
        int counted = 0;
        for (int f = first; f <= last; f++)
        {
            if (Facing(figure, f, j) is { } facing)
            {
                sum += facing;
                counted++;
            }
        }
        return counted == 0 ? 0 : sum.Length / counted;
    }

    /// <summary>Where a figure's hips are on average over frames (the waist, or its first joint, when it has none named).</summary>
    private static Vec3 MeanHips(DanceFigure figure, int first, int last, JointNames j)
    {
        int hips = j.LeftHip >= 0 && j.RightHip >= 0 ? -1 : Math.Max(0, j.Waist);
        var sum = Vec3.Zero;
        for (int f = first; f <= last; f++)
            sum += hips >= 0 ? figure.Joint(f, hips) : (figure.Joint(f, j.LeftHip) + figure.Joint(f, j.RightHip)) * 0.5;
        return sum * (1.0 / Math.Max(1, last - first + 1));
    }

    /// <summary>Which way a figure faces at a frame, on the floor: square to its hips and shoulders (to its nose when it has none).</summary>
    private static Vec3? Facing(DanceFigure figure, int frame, JointNames j)
    {
        var across = Vec3.Zero;
        if (j.LeftHip >= 0 && j.RightHip >= 0)
            across += figure.Joint(frame, j.LeftHip) - figure.Joint(frame, j.RightHip);
        if (j.LeftShoulder >= 0 && j.RightShoulder >= 0)
            across += figure.Joint(frame, j.LeftShoulder) - figure.Joint(frame, j.RightShoulder);
        var facing = across.Flat.Cross(Vec3.Up);
        if (facing.Length < 1e-6 && j.Head >= 0 && j.Nose >= 0)
            facing = (figure.Joint(frame, j.Nose) - figure.Joint(frame, j.Head)).Flat;
        return facing.Length < 1e-6 ? null : facing.Normalized();
    }

    /// <summary>Radius of the head about its joint, and of a limb about its line, in metres.</summary>
    internal const double HeadRadius = 0.12, Limb = 0.06;

    internal static List<List<(Vec3 P, double R)>> FramedPerFrame(BoundShot shot, Dance dance, int first, int last, ShotSize size, JointNames joints, Scene? set = null)
    {
        var perFrame = new List<List<(Vec3 P, double R)>>(last - first + 1);
        for (int f = first; f <= last; f++)
        {
            var points = new List<(Vec3 P, double R)>();
            foreach (var target in shot.Look)
            {
                if (target.IsThing)
                    FramedThing(points, (set ?? Scene.Empty).BoxesOf(target.Figure, dance, f), size);
                else
                    Framed(points, dance.Figures.First(x => x.Name == target.Figure), f, target, size, joints);
            }
            perFrame.Add(points);
        }
        return perFrame;
    }

    /// <summary>
    /// What a size frames of a thing (M3, DESIGN.md 6.3): the corners of its box, with room about them — none for an
    /// insert (the box takes 70% of the picture: <see cref="Fill"/>), a little for close, the thing about its own size
    /// for medium, and more for wide, so that a small prop seen wide shows where it is.
    /// </summary>
    internal static void FramedThing(List<(Vec3, double)> points, IReadOnlyList<Box> boxes, ShotSize size)
    {
        foreach (var box in boxes)
        {
            double half = Math.Sqrt(box.HalfX * box.HalfX + box.HalfY * box.HalfY + box.HalfZ * box.HalfZ);
            double room = size switch { ShotSize.Insert => 0, ShotSize.Close => 0.3 * half, ShotSize.Medium => half + 0.25, _ => 2 * half + 0.8 };
            foreach (var corner in box.Corners())
                points.Add((corner, room));
        }
    }

    /// <summary>
    /// The camera inside the room (DESIGN.md 6.3): a pose that stands outside the walls (or within 0.15 m of one) or inside a
    /// set piece comes in along its own line toward what it aims at, to the first place it may stand, and its lens gets
    /// shorter by as much as keeps the picture (down to 18 mm; HM2005 says so). A moving camera is moved pose by pose (where
    /// it came in, the lens changes: a zoom). A camera placed by hand (`at`) stays where it was put: HM3009 says it is
    /// outside or inside something. So does a camera that finds no place on its line.
    /// </summary>
    private static SolvedCamera KeepInside(SolvedCamera camera, Scene set, double fps, List<Diagnostic> diagnostics)
    {
        if (set.Room is null && set.Shapes.Count == 0)
            return camera;
        var shot = camera.Shot;
        string? Blocked(CameraPose pose) => set.Blocked(pose.Position);
        if (shot.At is not null)
        {
            if (camera.Poses.Select(Blocked).FirstOrDefault(b => b is not null) is { } where)
                diagnostics.Add(new Diagnostic("HM3009", DiagnosticSeverity.Warning, shot.Syntax.At!.Span,
                    $"The camera of shot {shot.Number} stands {where}. Put it inside the room, clear of the set."));
            return camera;
        }
        const double Shortest = 18, Step = 0.02;
        bool moved = false, tight = false, stuck = false;
        string? first = null;
        double most = 0, lensFrom = camera.Start.FocalLength, lensTo = lensFrom;
        var poses = new List<CameraPose>(camera.Poses.Count);
        var stuckAt = new List<int>();
        foreach (var pose in camera.Poses)
        {
            if (Blocked(pose) is not { } where)
            {
                poses.Add(pose);
                continue;
            }
            first ??= where;
            var toward = pose.Aim - pose.Position;
            double distance = toward.Length, reach = distance - Nearest;
            var along = toward * (1 / Math.Max(distance, 1e-9));
            double t = Step;
            while (t <= reach && set.Blocked(pose.Position + along * t) is not null)
                t += Step;
            if (t > reach)
            {
                stuck = true;
                stuckAt.Add(poses.Count);
                poses.Add(pose);
                continue;
            }
            double lens = pose.FocalLength * (distance - t) / distance;
            if (lens < Shortest)
            {
                lens = Shortest;
                tight = true;
            }
            moved = true;
            most = Math.Max(most, t);
            lensTo = Math.Min(lensTo, lens);
            poses.Add(pose with { Position = pose.Position + along * t, FocalLength = lens });
        }
        // A moving camera whose line finds no free place for a while (follow after someone who walks out of the room)
        // stops at the nearest pose in time that is free and turns there to keep aiming.
        bool held = stuck && stuckAt.Count < poses.Count;
        if (held)
        {
            var free = Enumerable.Range(0, poses.Count).Except(stuckAt).ToArray();
            foreach (int i in stuckAt)
            {
                int j = free.MinBy(k => (Math.Abs(k - i), k > i));
                var aim = poses[i].Aim;
                poses[i] = (aim - poses[j].Position).Length < 0.3
                    ? poses[j]
                    : CameraPose.LookAt(poses[j].Position, aim, poses[j].FocalLength);
            }
        }
        if (stuck)
            diagnostics.Add(new Diagnostic("HM3009", DiagnosticSeverity.Warning, shot.Syntax.Number.Span,
                $"The camera of shot {shot.Number} would stand {first}, and no place nearer on its line is free"
                + (held ? $" for {N(stuckAt.Count / fps)} s of it: there it stops at its last place inside and turns to keep aiming." : ".")
                + " Film from another side (`from`), or open a wall (open south)."));
        if (moved)
            diagnostics.Add(new Diagnostic("HM2005", DiagnosticSeverity.Info, shot.Syntax.Number.Span,
                $"The camera of shot {shot.Number} would stand {first}: it comes {N(most)} m nearer along its line"
                + (tight ? $", with the shortest lens ({Shortest} mm), so the picture is tighter than {(shot.Size is { } sz ? Output.Words.Of(sz) : "asked")}. Film from another side, or open a wall (open south)."
                         : $", with a shorter lens ({N(lensFrom)} → {N(lensTo)} mm) to keep the picture.")));
        return moved || held ? camera with { Poses = poses } : camera;
    }

    /// <summary>
    /// What a size frames of a target at a frame (DESIGN.md 3.2, point 4), as points with the room each
    /// needs about it. A whole figure: wide, all of it; medium, from the waist up; close, from the chest
    /// up. A part (alice.face): close, the part filling the picture; medium and wide, more room about it.
    /// </summary>
    internal static void Framed(List<(Vec3, double)> points, DanceFigure figure, int frame, BoundTarget target, ShotSize size, JointNames j)
    {
        double Room(int joint) => joint == j.Head ? HeadRadius : Limb;
        if (target.Part is { } part)
        {
            double scale = size switch { ShotSize.Wide => 6, ShotSize.Medium => 2.5, _ => 1 };
            double room = (part switch { "face" or "head" => 0.15, "chest" or "hips" => 0.25, _ => 0.12 }) * scale;
            foreach (int joint in target.Joints)
                points.Add((figure.Joint(frame, joint), room));
            return;
        }
        if (size == ShotSize.Wide || j.Waist < 0 || j.Chest < 0)
        {
            for (int joint = 0; joint < j.Count; joint++)
                points.Add((figure.Joint(frame, joint), Room(joint)));
            return;
        }
        // Medium: the waist is the bottom edge, so nothing below it counts (a hand hanging lower is cut).
        // Close: the bottom edge is the chest, and the hands are out of it.
        int bottom = size == ShotSize.Medium ? j.Waist : j.Chest;
        double floor = figure.Joint(frame, bottom).Y;
        var upper = size == ShotSize.Medium ? j.UpperBody : j.HeadAndShoulders;
        foreach (int joint in upper)
        {
            var at = figure.Joint(frame, joint);
            points.Add((at with { Y = Math.Max(at.Y, floor) }, Room(joint)));
        }
    }

    /// <summary>The joints the solver needs, found by name in the clip (-1 when it has none).</summary>
    internal sealed class JointNames
    {
        public JointNames(Dance dance)
        {
            int At(string name) => dance.JointIndex(name);
            Count = dance.Joints.Count;
            Waist = At("waist");
            Chest = At("chest");
            Head = At("head");
            Nose = At("nose");
            LeftHip = At("leftHip");
            RightHip = At("rightHip");
            LeftShoulder = At("leftShoulder");
            RightShoulder = At("rightShoulder");
            UpperBody = new[] { "waist", "chest", "head", "nose", "leftShoulder", "rightShoulder", "leftElbow", "rightElbow", "leftHand", "rightHand" }
                .Select(At).Where(i => i >= 0).ToArray();
            HeadAndShoulders = new[] { "chest", "head", "nose", "leftShoulder", "rightShoulder" }.Select(At).Where(i => i >= 0).ToArray();
        }

        public int Count { get; }
        public int Waist { get; }
        public int Chest { get; }
        public int Head { get; }
        public int Nose { get; }
        public int LeftHip { get; }
        public int RightHip { get; }
        public int LeftShoulder { get; }
        public int RightShoulder { get; }
        public int[] UpperBody { get; }
        public int[] HeadAndShoulders { get; }
    }
}
