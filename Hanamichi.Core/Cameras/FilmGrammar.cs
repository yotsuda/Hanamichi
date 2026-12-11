using System.Globalization;
using Hanamichi.Core.Dances;
using Hanamichi.Core.Scenes;
using Hanamichi.Core.Semantics;
using Hanamichi.Core.Syntax;

namespace Hanamichi.Core.Cameras;

/// <summary>
/// The checks of film grammar on the solved cameras (DESIGN.md 1.5, 5.3), other than the line of action
/// (<see cref="LineOfAction"/>): a jump cut (HM3002), what is looked at leaving the picture (HM3003), someone
/// in the way (HM3004), the camera inside a dancer (HM3005), a walk that turns about across a cut (HM3006),
/// and a cut written in seconds that falls between beats (HM3007). None of them stops a shot being filmed.
/// </summary>
public static class FilmGrammar
{
    /// <summary>A problem lasts at least this long, in seconds, to be told (a passing arm is not a problem).</summary>
    public const double Lasting = 0.2;

    /// <summary>Two shots whose cameras look from less than this many degrees apart, at sizes nearer than <see cref="JumpScale"/>, jump.</summary>
    public const double JumpDegrees = 30, JumpScale = 1.3;

    /// <summary>A dancer walking faster than this, in metres a second, across a cut has a way across the picture.</summary>
    public const double Walking = 0.5;

    /// <summary>A cut further than this share of a beat from one falls between beats.</summary>
    public const double OffBeat = 0.125;

    /// <summary>Half the thickness of the body about the spine and about a limb, and the head's radius, in metres.</summary>
    private const double Spine = 0.11, Limb = 0.06, Head = 0.12;

    private static string N(double value) => Math.Round(value, 2).ToString(CultureInfo.InvariantCulture);

    public static void Check(BoundFile bound, IReadOnlyList<SolvedCamera> cameras, IReadOnlyList<LineReview> lines, List<Diagnostic> diagnostics)
    {
        if (bound.Dance is not { } dance || cameras.Count == 0)
            return;
        var joints = new CameraSolver.JointNames(dance);
        var body = Body.Of(dance);
        var set = bound.Scene;
        for (int i = 0; i < cameras.Count; i++)
        {
            var camera = cameras[i];
            FrameOut(dance, joints, camera, set, diagnostics);
            InTheWay(dance, joints, body, camera, set, diagnostics);
            Inside(dance, body, camera, diagnostics);
            OffTheBeat(dance, camera.Shot, diagnostics);
            if (i == 0)
                continue;
            var before = cameras[i - 1];
            if (Math.Abs(camera.Shot.Start - before.Shot.End) > 0.05)
                continue;   // not a cut from one to the other: a gap or an overlap (HM1013, HM1014) is between them
            Jump(before, camera, diagnostics);
            if (lines[i].Status != LineStatus.Crossed)
                Walk(dance, joints, before, camera, diagnostics);
        }
    }

    private static string When(Dance dance, int first, int last) =>
        $"from {N(first / dance.Fps)} s to {N((last + 1) / dance.Fps)} s"
        + (dance.InSeconds ? "" : $" (beats {N(dance.BeatAt(first / dance.Fps) + 1)}-{N(dance.BeatAt((last + 1) / dance.Fps) + 1)})");

    /// <summary>The longest run of frames of a shot for which <paramref name="bad"/> holds, if it lasts <see cref="Lasting"/>.</summary>
    private static (int First, int Last)? Longest(Dance dance, SolvedCamera camera, Func<int, bool> bad, double seconds = Lasting)
    {
        int need = Math.Max(1, (int)Math.Ceiling(seconds * dance.Fps - 1e-9));
        (int First, int Last)? best = null;
        int runStart = -1;
        for (int f = camera.FirstFrame; f <= camera.LastFrame + 1; f++)
        {
            bool now = f <= camera.LastFrame && bad(f);
            if (now && runStart < 0)
                runStart = f;
            if (!now && runStart >= 0)
            {
                if (f - runStart >= need && (best is null || f - 1 - runStart > best.Value.Last - best.Value.First))
                    best = (runStart, f - 1);
                runStart = -1;
            }
        }
        return best;
    }

    /// <summary>
    /// The points of a target that must stay in the picture: of a part, its joints; of a whole dancer, the head and
    /// what the size stands on — the feet (wide), the chest (medium), the nose (close).
    /// </summary>
    private static int[] Kept(BoundTarget target, ShotSize size, CameraSolver.JointNames j, Dance dance)
    {
        if (target.Part is not null)
            return target.Joints.ToArray();
        string[] names = size switch
        {
            ShotSize.Wide => ["head", "leftAnkle", "rightAnkle"],
            ShotSize.Medium => ["head", "chest"],
            _ => ["head", "nose"],
        };
        return names.Select(dance.JointIndex).Where(x => x >= 0).ToArray();
    }

    /// <summary>HM3003: a point of what the shot looks at outside the picture for <see cref="Lasting"/> or more.</summary>
    private static void FrameOut(Dance dance, CameraSolver.JointNames joints, SolvedCamera camera, Scene set, List<Diagnostic> diagnostics)
    {
        var shot = camera.Shot;
        var size = shot.Size ?? ShotSize.Medium;
        // A dolly or a zoom said by the size ends closer: what that size frames is what must stay in (a wide shot that zooms
        // in to close loses the feet on purpose).
        if (shot.Move is { Kind: MoveKind.Dolly or MoveKind.Zoom, Way: MoveWay.In, Amount: null } closer)
            size = closer.ToSize?.Value ?? (size == ShotSize.Wide ? ShotSize.Medium : ShotSize.Close);
        // A `pan to` shot (DESIGN.md 8.8) keeps the first subject in until it turns, and the one it turns to from when it has.
        int count = camera.LastFrame - camera.FirstFrame;
        int turns = camera.FirstFrame + (int)(count * CameraSolver.PanToTurns), turned = camera.FirstFrame + (int)Math.Ceiling(count * CameraSolver.PanToTurned);
        var watched = shot.PanTo.Count == 0
            ? shot.Look.Select(t => (Target: t, From: int.MinValue, To: int.MaxValue))
            : shot.Look.Select(t => (Target: t, From: int.MinValue, To: turns)).Concat(shot.PanTo.Select(t => (Target: t, From: turned, To: int.MaxValue)));
        foreach (var (target, watchFrom, watchTo) in watched)
        {
            // A thing (M3): its middle must stay in the picture.
            var figure = target.IsThing ? null : dance.Figures.First(f => f.Name == target.Figure);
            var kept = figure is null ? [-1] : Kept(target, size, joints, dance);
            if (kept.Length == 0)
                continue;
            Vec3 Point(int frame, int j) => figure is null
                ? set.BoxesOf(target.Figure, dance, frame).Select(b => b.Centre).DefaultIfEmpty(Vec3.Zero).First()
                : figure.Joint(frame, j);
            bool Out(int frame)
            {
                if (frame < watchFrom || frame > watchTo)
                    return false;
                var pose = camera.PoseAt(frame);
                foreach (int j in kept)
                {
                    var (x, y, depth) = pose.Project(Point(frame, j));
                    if (depth <= 0 || Math.Abs(x) > 1 || Math.Abs(y) > 1)
                        return true;
                }
                return false;
            }
            if (Longest(dance, camera, Out) is { } run)
            {
                diagnostics.Add(new Diagnostic("HM3003", DiagnosticSeverity.Warning, target.Span,
                    $"In shot {shot.Number} {target} leaves the picture {When(dance, run.First, run.Last)}."
                    + (shot.Move is { } m ? $" The camera {Output.Words.Of(m)} does not keep it in: " + (m.Kind == MoveKind.Follow ? "a wider size, or look at less of it." : "a wider size, less of a move, or `follow`.") : shot.At is not null ? " Place the camera further back, or give it a shorter lens." : "")));
                return;   // one a shot is enough to look at it
            }
        }
    }

    /// <summary>
    /// HM3004: another dancer between the camera and what it looks at for <see cref="Lasting"/> or more — of a whole
    /// dancer, both the head and the chest hidden; of a part, half its joints. The dancer whose shoulder the shot
    /// looks over is meant to be in front. Another dancer the same shot looks at may pass in front for a while (that
    /// is the dance): only for a third of the shot or more is it told.
    /// </summary>
    private static void InTheWay(Dance dance, CameraSolver.JointNames joints, Body body, SolvedCamera camera, Scene set, List<Diagnostic> diagnostics)
    {
        var shot = camera.Shot;
        foreach (var target in shot.Look)
        {
            // A thing (M3): its middle. A person: the head and chest, or the part's joints.
            var figure = target.IsThing ? null : dance.Figures.First(f => f.Name == target.Figure);
            int[] points = figure is null ? [-1] : target.Part is not null ? target.Joints.ToArray() : new[] { joints.Head, joints.Chest }.Where(x => x >= 0).ToArray();
            if (points.Length == 0)
                continue;
            Vec3 Point(int frame, int j) => figure is null
                ? set.BoxesOf(target.Figure, dance, frame).Select(b => b.Centre).DefaultIfEmpty(Vec3.Zero).First()
                : figure.Joint(frame, j);
            var looked = shot.Look.Select(t => t.Figure).ToHashSet();
            // A held prop is in its holder's hand: the holder is not in its way.
            var held = figure is null ? set.Props.FirstOrDefault(p => p.Name == target.Figure) : null;
            string? HolderAt(int frame) => held?.PlacementAt(frame / dance.Fps) is HeldPlacement h ? h.Figure : null;
            var all = dance.Figures.Where(f => f.Name != target.Figure && f.Name != camera.Over?.Figure).ToList();
            var outside = all.Where(f => !looked.Contains(f.Name)).ToList();
            // The set (M3): a set piece or a prop between the camera and the target hides it as a person outside the shot
            // does. Not the target itself, nor (for a held prop) a prop held by the target.
            bool hasSet = set.Shapes.Count > 0 || set.Props.Count > 0;
            if (all.Count == 0 && !hasSet)
                continue;
            string? who = null;
            bool Hidden(int frame, List<DanceFigure> others, bool things)
            {
                var eye = camera.PoseAt(frame).Position;
                int hidden = 0;
                string? by = null;
                foreach (int j in points)
                {
                    var p = Point(frame, j);
                    var toward = p - eye;
                    double length = toward.Length;
                    if (length < 0.2)
                        continue;
                    var end = eye + toward * ((length - 0.1) / length);
                    bool hit = false;
                    string? holding = HolderAt(frame);
                    foreach (var other in others)
                    {
                        if (other.Name != holding && body.Hits(other, frame, eye, end))
                        {
                            hidden++;
                            by = other.Name;
                            hit = true;
                            break;
                        }
                    }
                    if (hit || !things)
                        continue;
                    foreach (var (name, box) in set.Boxes(dance, frame))
                    {
                        if (name == target.Figure || box.Contains(p, 0.02))
                            continue;
                        if (box.Hits(eye, end))
                        {
                            hidden++;
                            by = "the " + name;
                            break;
                        }
                    }
                }
                bool yes = figure is null || target.Part is not null ? hidden * 2 >= points.Length : hidden == points.Length;
                if (yes)
                    who = by;
                return yes;
            }
            var run = Longest(dance, camera, f => Hidden(f, outside, hasSet));
            var group = run is null && all.Count > 0 ? Longest(dance, camera, f => Hidden(f, all, false), Math.Max(Lasting, camera.Shot.Length / 3)) : null;
            if ((run ?? group) is { } found)
            {
                Hidden(found.First, run is null ? all : outside, run is not null && hasSet);   // who stands in the way at the start of the run
                diagnostics.Add(new Diagnostic("HM3004", DiagnosticSeverity.Warning, target.Span,
                    $"In shot {shot.Number} {who ?? "another dancer"} {(who?.StartsWith("the ") == true ? "is" : "stands")} in front of {target} {When(dance, found.First, found.Last)}. Film from another side, or higher (`high`)."));
                return;
            }
        }
    }

    /// <summary>
    /// HM1025 (M3): someone of the scene going into a wall or a set piece — a joint (the hips, chest, head, knees, ankles)
    /// past a wall that is there, or a bone of the body through a set piece's box (a leg through a table's top), at some
    /// moment. Once for each person and thing, at the first moment. Hanamichi does not change the movement (1.8): move the
    /// cast (`at`), or the set piece.
    /// </summary>
    public static void IntoTheSet(BoundFile bound, List<Diagnostic> diagnostics)
    {
        if (bound.Dance is not { } dance)
            return;
        var set = bound.Scene;
        if (set.Room is null && set.Shapes.Count == 0)
            return;
        int[] joints = new[] { "pelvis", "chest", "head", "leftKnee", "rightKnee", "leftAnkle", "rightAnkle" }.Select(dance.JointIndex).Where(j => j >= 0).ToArray();
        var bones = dance.Bones.Count > 0 ? dance.Bones.Select(b => (b.A, b.B)).ToList() : joints.Select(j => (j, j)).ToList();
        foreach (var figure in dance.Figures)
        {
            var span = bound.Cast.FirstOrDefault(c => c.Name == figure.Name)?.Span ?? new TextSpan(0, 0);
            var told = new HashSet<string>();
            void Tell(string into, int frame, string what, Vec3 where)
            {
                if (told.Add(into))
                    diagnostics.Add(new Diagnostic("HM1025", DiagnosticSeverity.Warning, span,
                        $"{figure.Name} goes into {into} at {N(frame / dance.Fps)} s ({what} at {where}). Place them elsewhere (`at`), or move the set."));
            }
            for (int f = 0; f < figure.Frames.Count; f += 2)
            {
                if (set.Room is { } room)
                    foreach (int j in joints)
                    {
                        var p = figure.Joint(f, j);
                        if (!room.Inside(p with { Y = Math.Min(p.Y, 1) }, 0.05))
                            Tell("the walls", f, dance.Joints[j], p);
                    }
                foreach (var shape in set.Shapes)
                    foreach (var (a, b) in bones)
                    {
                        var p = figure.Joint(f, a);
                        var q = figure.Joint(f, b);
                        if (shape.Boxes.Any(box => box.Hits(p, q, 0.02)))
                        {
                            Tell("the " + shape.Name, f, a == b ? dance.Joints[a] : $"{dance.Joints[a]}-{dance.Joints[b]}", (p + q) * 0.5);
                            break;
                        }
                    }
            }
        }
    }

    /// <summary>HM3005: the camera inside a dancer at some frame of the shot.</summary>
    private static void Inside(Dance dance, Body body, SolvedCamera camera, List<Diagnostic> diagnostics)
    {
        for (int f = camera.FirstFrame; f <= camera.LastFrame; f++)
        {
            var eye = camera.PoseAt(f).Position;
            foreach (var figure in dance.Figures)
            {
                if (body.Hits(figure, f, eye, eye, 0.05))
                {
                    diagnostics.Add(new Diagnostic("HM3005", DiagnosticSeverity.Warning, camera.Shot.Syntax.Number.Span,
                        $"In shot {camera.Shot.Number} the camera is inside {figure.Name} at {N(f / dance.Fps)} s (it stands at {eye}). Move it, or film from another side."));
                    return;
                }
            }
        }
    }

    /// <summary>HM3007: a shot written in seconds whose cut falls between beats of the song.</summary>
    private static void OffTheBeat(Dance dance, BoundShot shot, List<Diagnostic> diagnostics)
    {
        if (dance.Music is null || shot.Syntax.Time is not (SecondsRange or SecondsLength) || shot.Start < 1e-3)
            return;
        double beat = dance.BeatAt(shot.Start);
        double nearest = Math.Round(beat);
        if (Math.Abs(beat - nearest) <= OffBeat)
            return;
        diagnostics.Add(new Diagnostic("HM3007", DiagnosticSeverity.Info, shot.Syntax.Time.Span,
            $"Shot {shot.Number} cuts in between beats (beat {N(beat + 1)}). On the beat it would cut at {N(dance.SecondsAt(nearest))} s (beat {N(nearest + 1)}); `bars` and `beats` cut on the beat."));
    }

    /// <summary>
    /// HM3002: a cut between two shots of the same thing from nearly the same place: the cameras look from less than
    /// <see cref="JumpDegrees"/> apart at the subject and its size changes by less than <see cref="JumpScale"/>.
    /// </summary>
    private static void Jump(SolvedCamera before, SolvedCamera after, List<Diagnostic> diagnostics)
    {
        // The same thing: what it looks at, and over whose shoulder (the near dancer changes the picture).
        static string Key(SolvedCamera c) => string.Join(" ", c.Shot.Look.Select(t => t.ToString()).Order()) + (c.Over is { } o ? " over " + o.Figure : "");
        if (Key(before) != Key(after))
            return;
        var a = before.End;
        var b = after.Start;
        var fromA = a.Position - a.Aim;
        var fromB = b.Position - b.Aim;
        double degrees = Math.Acos(Math.Clamp(fromA.Normalized().Dot(fromB.Normalized()), -1, 1)) * 180 / Math.PI;
        double scaleA = a.FocalLength / Math.Max(0.3, fromA.Length), scaleB = b.FocalLength / Math.Max(0.3, fromB.Length);
        double ratio = Math.Max(scaleA, scaleB) / Math.Min(scaleA, scaleB);
        if (degrees >= JumpDegrees || ratio >= JumpScale)
            return;
        diagnostics.Add(new Diagnostic("HM3002", DiagnosticSeverity.Warning, after.Shot.Syntax.Number.Span,
            $"Shot {after.Shot.Number} is a jump cut from shot {before.Shot.Number}: the same {Key(after)} from {Math.Round(degrees)}° away at {N(ratio)} times the size. "
            + "Change the size by a step (wide, medium, close) or the side by 30° or more."));
    }

    /// <summary>
    /// HM3006: one dancer, filmed by two shots in a row, walks across the cut; in one picture they go to the right and
    /// in the next to the left (the line of their walk was crossed). `cross` says it is meant.
    /// </summary>
    private static void Walk(Dance dance, CameraSolver.JointNames joints, SolvedCamera before, SolvedCamera after, List<Diagnostic> diagnostics)
    {
        var a = before.Shot.Look.Where(t => !t.IsThing).Select(t => t.Figure).Distinct().ToList();
        var b = after.Shot.Look.Where(t => !t.IsThing).Select(t => t.Figure).Distinct().ToList();
        if (before.Shot.Look.Any(t => t.IsThing) || after.Shot.Look.Any(t => t.IsThing))
            return;
        if (a.Count != 1 || b.Count != 1 || a[0] != b[0] || after.Shot.Cross)
            return;
        var figure = dance.Figures.First(f => f.Name == a[0]);
        int hips = Math.Max(0, dance.JointIndex("pelvis"));
        int reach = Math.Max(1, (int)Math.Round(0.25 * dance.Fps));
        int cut = after.FirstFrame;
        var velocity = (figure.Joint(cut + reach, hips) - figure.Joint(cut - reach, hips)).Flat * (dance.Fps / (2.0 * reach));
        double speed = velocity.Length;
        if (speed < Walking)
            return;
        var way = velocity * (1 / speed);
        double inA = way.Dot(before.End.Right), inB = way.Dot(after.Start.Right);
        if (Math.Abs(inA) < 0.3 || Math.Abs(inB) < 0.3 || Math.Sign(inA) == Math.Sign(inB))
            return;
        static string Hand(double x) => x > 0 ? "right" : "left";
        diagnostics.Add(new Diagnostic("HM3006", DiagnosticSeverity.Warning, after.Shot.Syntax.Number.Span,
            $"Across the cut into shot {after.Shot.Number}, {a[0]} walks to the {Hand(inA)} of shot {before.Shot.Number}'s picture and to the {Hand(inB)} of this one: "
            + $"they seem to turn back. Film from the same side of their walk, or write `cross` if it is meant."));
    }

    /// <summary>The dancers as solid shapes: a capsule about each bone (thicker about the spine), a ball for the head.</summary>
    private sealed class Body
    {
        private readonly List<(int A, int B, double R)> _parts = [];

        public static Body Of(Dance dance)
        {
            var body = new Body();
            int head = dance.JointIndex("head");
            if (dance.Bones.Count > 0)
            {
                foreach (var bone in dance.Bones)
                    body._parts.Add((bone.A, bone.B, bone.Side == 'c' ? Spine : Limb));
            }
            else
            {
                for (int j = 0; j < dance.Joints.Count; j++)
                    body._parts.Add((j, j, 0.1));
            }
            if (head >= 0)
                body._parts.Add((head, head, Head));
            return body;
        }

        /// <summary>Whether the segment from <paramref name="p"/> to <paramref name="q"/> passes through the figure (within <paramref name="room"/> more).</summary>
        public bool Hits(DanceFigure figure, int frame, Vec3 p, Vec3 q, double room = 0)
        {
            foreach (var (a, b, r) in _parts)
            {
                if (SegmentDistance(p, q, figure.Joint(frame, a), figure.Joint(frame, b)) < r + room)
                    return true;
            }
            return false;
        }
    }

    /// <summary>The least distance between two segments, p1-q1 and p2-q2.</summary>
    public static double SegmentDistance(Vec3 p1, Vec3 q1, Vec3 p2, Vec3 q2)
    {
        var d1 = q1 - p1;
        var d2 = q2 - p2;
        var r = p1 - p2;
        double a = d1.Dot(d1), e = d2.Dot(d2), f = d2.Dot(r);
        double s, t;
        if (a <= 1e-12 && e <= 1e-12)
            return r.Length;
        if (a <= 1e-12)
        {
            s = 0;
            t = Math.Clamp(f / e, 0, 1);
        }
        else
        {
            double c = d1.Dot(r);
            if (e <= 1e-12)
            {
                t = 0;
                s = Math.Clamp(-c / a, 0, 1);
            }
            else
            {
                double b = d1.Dot(d2), denom = a * e - b * b;
                s = denom > 1e-12 ? Math.Clamp((b * f - c * e) / denom, 0, 1) : 0;
                t = (b * s + f) / e;
                if (t < 0)
                {
                    t = 0;
                    s = Math.Clamp(-c / a, 0, 1);
                }
                else if (t > 1)
                {
                    t = 1;
                    s = Math.Clamp((b - c) / a, 0, 1);
                }
            }
        }
        return ((p1 + d1 * s) - (p2 + d2 * t)).Length;
    }
}
