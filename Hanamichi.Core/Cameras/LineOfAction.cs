using Hanamichi.Core.Dances;
using Hanamichi.Core.Semantics;
using Hanamichi.Core.Syntax;

namespace Hanamichi.Core.Cameras;

/// <summary>How a shot stands to the line of action (DESIGN.md 5).</summary>
public enum LineStatus
{
    /// <summary>No line is drawn (none inferred yet, or `line none`).</summary>
    None,
    /// <summary>A line is drawn, but the shot looks at neither of its dancers: it keeps the side it found.</summary>
    Unrelated,
    /// <summary>The first shot on this line, or the first after a neutral one: it sets the side.</summary>
    First,
    /// <summary>On the same side as the shot it is compared with.</summary>
    Kept,
    /// <summary>On the line itself (or near it): the next shot may take either side.</summary>
    Neutral,
    /// <summary>On the other side, unsaid: HM3001.</summary>
    Crossed,
    /// <summary>On the other side, with `cross`.</summary>
    CrossedOnPurpose,
}

/// <summary>
/// A shot and the line of action: the line (A and B, as the line is oriented), whether it was written, the side
/// the camera begins and ends on (+1: A is on the left of B in the picture, -1: on the right, 0: on the line),
/// what came of it, and the shot it was compared with.
/// </summary>
public sealed record LineReview(string? A, string? B, bool Written, int StartSide, int EndSide, LineStatus Status, int? Against)
{
    public static readonly LineReview Nothing = new(null, null, false, 0, 0, LineStatus.None, null);
    public bool HasLine => A is not null && B is not null;
    public string Name => HasLine ? $"{A}-{B}" : "";
}

/// <summary>
/// Follows the line of action through the shots, in order, as the solver solves them (DESIGN.md 5.2 and 5.3).
/// Before any `line` statement the line is inferred: a shot that looks at exactly two dancers, or over one
/// dancer's shoulder at another, draws the line between them, until another pair does. Once a `line` is
/// written, the written line (or `line none`) holds until the next `line`.
/// </summary>
public sealed class LineOfAction
{
    /// <summary>A camera nearer the line than this, in metres, is on it (neutral).</summary>
    public const double NeutralDistance = 0.15;

    /// <summary>A camera that sees the two dancers less than this many degrees apart stands on the line, beyond them (neutral).</summary>
    public const double NeutralDegrees = 5;

    private readonly Dance _dance;
    private readonly List<BoundLine> _statements;
    private readonly int _hips;
    private int _next;
    private bool _written;
    private string? _a, _b;
    private int _side;
    private int? _sideShot;

    public LineOfAction(Dance dance, IReadOnlyList<BoundLine> statements)
    {
        _dance = dance;
        _statements = statements.OrderBy(s => s.SourceStart).ToList();
        _hips = Math.Max(0, dance.JointIndex("pelvis"));
    }

    /// <summary>The line in force for the shot entered last, as oriented (A, B), or nulls.</summary>
    public (string? A, string? B) Line => (_a, _b);

    /// <summary>The side the next related shot should keep (+1, -1), or 0 when either will do.</summary>
    public int Side => _side;

    /// <summary>Takes in the `line` statements before this shot and the pair it may draw; call before solving it.</summary>
    public void Enter(BoundShot shot)
    {
        while (_next < _statements.Count && _statements[_next].SourceStart < shot.Syntax.Span.Start)
        {
            var s = _statements[_next++];
            _written = true;
            Draw(s.A, s.B);
        }
        if (_written)
            return;
        var looked = shot.Look.Where(t => !t.IsThing).Select(t => t.Figure).Distinct().ToList();
        if (shot.Over is { } over && looked.Count == 1 && looked[0] != over.Figure)
            Draw(over.Figure, looked[0]);
        else if (shot.Over is null && looked.Count == 2)
            Draw(looked[0], looked[1]);
    }

    private void Draw(string? a, string? b)
    {
        if (a is null || b is null)
        {
            _a = _b = null;
            _side = 0;
            _sideShot = null;
            return;
        }
        if ((a == _a && b == _b) || (a == _b && b == _a))
            return;   // the same pair: the line and its side stay, as oriented first
        _a = a;
        _b = b;
        _side = 0;
        _sideShot = null;
    }

    /// <summary>Whether a shot has to do with the line in force: it looks at one of its dancers, or over one's shoulder.</summary>
    public bool Concerns(BoundShot shot) =>
        _a is not null && (shot.Look.Any(t => t.Figure == _a || t.Figure == _b) || shot.Over is { } o && (o.Figure == _a || o.Figure == _b));

    /// <summary>
    /// Which side of the line in force a camera stands on at a frame: +1 when A is on the left of B as it looks
    /// across the line, -1 on the right, 0 on the line (within <see cref="NeutralDistance"/>, or seeing the two
    /// within <see cref="NeutralDegrees"/> of each other).
    /// </summary>
    public int SideOf(Vec3 camera, int frame)
    {
        if (_a is null || _b is null)
            return 0;
        return SideOf(Hips(_a, frame), Hips(_b, frame), camera);
    }

    public static int SideOf(Vec3 a, Vec3 b, Vec3 camera)
    {
        var line = (b - a).Flat;
        var to = (camera - a).Flat;
        double length = line.Length;
        if (length < 1e-6)
            return 0;
        // Floor coordinates (x, z): the cross product's sign says the side. +z is toward the audience, so a
        // camera in front of two dancers standing A then B along +x has A on its left: +1.
        double cross = line.X * to.Z - line.Z * to.X;
        double distance = Math.Abs(cross) / length;
        if (distance < NeutralDistance)
            return 0;
        var toA = (a - camera).Flat;
        var toB = (b - camera).Flat;
        double apart = Math.Acos(Math.Clamp(toA.Normalized().Dot(toB.Normalized()), -1, 1)) * 180 / Math.PI;
        if (apart < NeutralDegrees)
            return 0;
        return cross > 0 ? 1 : -1;
    }

    public Vec3 Hips(string figure, int frame) => _dance.Figures.First(f => f.Name == figure).Joint(frame, _hips);

    /// <summary>Takes in the solved camera of the shot entered last: its review, and HM3001 or HM3008.</summary>
    public LineReview Leave(SolvedCamera camera, List<Diagnostic> diagnostics)
    {
        var shot = camera.Shot;
        if (_a is null || _b is null)
        {
            WarnCrossWithoutLine(shot, diagnostics, "there is no line of action here");
            return LineReview.Nothing;
        }
        if (!Concerns(shot))
        {
            WarnCrossWithoutLine(shot, diagnostics, $"it looks at neither {_a} nor {_b}, so it does not cross their line");
            return new LineReview(_a, _b, _written, 0, 0, LineStatus.Unrelated, _sideShot);
        }
        int start = SideOf(camera.Start.Position, camera.FirstFrame);
        int end = SideOf(camera.End.Position, camera.LastFrame);
        int? against = _sideShot;
        LineStatus status;
        if (start == 0)
            status = LineStatus.Neutral;
        else if (_side == 0)
            status = LineStatus.First;
        else if (start == _side)
            status = LineStatus.Kept;
        else
            status = shot.Cross ? LineStatus.CrossedOnPurpose : LineStatus.Crossed;

        if (status == LineStatus.Crossed)
        {
            diagnostics.Add(new Diagnostic("HM3001", DiagnosticSeverity.Warning, shot.Syntax.Number.Span,
                $"Shot {shot.Number} crosses the line between {_a} and {_b}: shot {against} saw {_a} on the {Hand(_side)} of {_b}, this one on the {Hand(start)}. "
                + $"Keep to shot {against}'s side, put a shot on the line (or a move across it) between them, or write `cross` if the cut means to cross."));
        }
        else if (shot.Cross && status != LineStatus.CrossedOnPurpose)
        {
            WarnCrossWithoutLine(shot, diagnostics, status switch
            {
                LineStatus.First => $"it is the first shot to take a side of the line between {_a} and {_b}",
                LineStatus.Neutral => $"it stands on the line between {_a} and {_b}",
                _ => $"it stays on the side of shot {against}",
            });
        }

        // The side the next shot keeps: where this one ends (a move across the line is seen to cross), or
        // either side after a shot that ends on the line.
        _side = end;
        _sideShot = end == 0 ? null : shot.Number;
        return new LineReview(_a, _b, _written, start, end, status, against);
    }

    private static string Hand(int side) => side > 0 ? "left" : "right";

    private static void WarnCrossWithoutLine(BoundShot shot, List<Diagnostic> diagnostics, string why)
    {
        if (shot.Syntax.Cross is { } span)
            diagnostics.Add(new Diagnostic("HM3008", DiagnosticSeverity.Warning, span, $"Shot {shot.Number} says `cross`, but {why}."));
    }
}
