namespace Bamen.Core.Syntax;

/// <summary>A value as written, with where it was written.</summary>
public readonly record struct Located<T>(T Value, TextSpan Span);

public enum ShotSize { Wide, Medium, Close }

public enum ShotAngle { Eye, Low, High }

/// <summary>
/// Which side of the subject the camera stands on, in the subject's own directions:
/// `from left` is on the subject's left.
/// </summary>
public enum ShotSide { Front, FrontLeft, Left, BackLeft, Back, BackRight, Right, FrontRight }

/// <summary>When a shot plays, as written.</summary>
public abstract record ShotTime(TextSpan Span);

/// <summary>`bars 1-4` or `bars 5`: from the start of the first bar to the end of the last (1-based).</summary>
public sealed record BarsTime(TextSpan Span, int First, int Last) : ShotTime(Span);

/// <summary>`beats 1-16`: from the start of the first beat to the end of the last (1-based).</summary>
public sealed record BeatsTime(TextSpan Span, int First, int Last) : ShotTime(Span);

/// <summary>`2s-4.5s`: from and to, in seconds from the start of the dance.</summary>
public sealed record SecondsRange(TextSpan Span, double From, double To) : ShotTime(Span);

/// <summary>`2s`: this long, from where the shot before ended (the start, for the first).</summary>
public sealed record SecondsLength(TextSpan Span, double Length) : ShotTime(Span);

/// <summary>What a shot looks at: a dancer, or a part of one (`alice.face`).</summary>
public sealed record LookTarget(TextSpan Span, Located<string> Name, Located<string>? Part);

/// <summary>How the camera moves during a shot (DESIGN.md 4.2): one movement a shot.</summary>
public enum MoveKind { Dolly, Truck, Crane, Pan, Tilt, Orbit, Follow }

/// <summary>
/// Which way a movement goes. Left and right are the camera's own (`truck left` moves to the camera's
/// left), unlike `from left`, which is the subject's.
/// </summary>
public enum MoveWay { None, In, Out, Left, Right, Up, Down }

/// <summary>
/// A movement as written: `dolly in`, `dolly in to close`, `dolly out 0.5m`, `truck left`, `crane up to high`,
/// `pan`, `pan left 30`, `tilt up 15`, `orbit right 45`, `follow`. <see cref="Amount"/> is metres for dolly,
/// truck and crane, degrees for pan, tilt and orbit; null when the movement is said by the composition.
/// </summary>
public sealed record MoveSyntax(TextSpan Span, MoveKind Kind, MoveWay Way, double? Amount, Located<ShotSize>? ToSize, Located<ShotAngle>? ToAngle);

/// <summary>`over bob` or `over bob.left`: over whose shoulder, and which (right when not said).</summary>
public sealed record OverSyntax(TextSpan Span, Located<string> Name, Located<string>? Shoulder);

/// <summary>`at 3 1.5 4`: where a camera placed by hand stands, in metres.</summary>
public sealed record AtSyntax(TextSpan Span, double X, double Y, double Z);

public sealed record ShotSyntax(
    TextSpan Span,
    Located<int> Number,
    Located<ShotSize>? Size,
    Located<ShotAngle>? Angle,
    ShotTime? Time,
    TextSpan? LookSpan,
    IReadOnlyList<LookTarget> Look,
    Located<ShotSide>? Side,
    MoveSyntax? Move = null,
    OverSyntax? Over = null,
    AtSyntax? At = null,
    Located<double>? Lens = null,
    TextSpan? Cross = null);

/// <summary>
/// `line alice bob`: the line of action from here on (DESIGN.md 5.2, point 1), until the next `line`.
/// `line none` (A and B null): no line from here on.
/// </summary>
public sealed record LineSyntax(TextSpan Span, Located<string>? A, Located<string>? B);

/// <summary>A parsed .bamen file: what it says, as written, in source order.</summary>
public sealed class SyntaxTree
{
    internal SyntaxTree(string text, IReadOnlyList<Located<string>> titles, IReadOnlyList<Located<string>> dances, IReadOnlyList<ShotSyntax> shots,
        IReadOnlyList<LineSyntax> lines, IReadOnlyList<Diagnostic> diagnostics)
    {
        Text = text;
        Titles = titles;
        Dances = dances;
        Shots = shots;
        Lines = lines;
        Diagnostics = diagnostics;
    }

    /// <summary>Every `line` statement, in source order (where each stands among the shots is its span).</summary>
    public IReadOnlyList<LineSyntax> Lines { get; }

    public string Text { get; }

    /// <summary>Every `title` line (one is expected).</summary>
    public IReadOnlyList<Located<string>> Titles { get; }

    /// <summary>Every `dance` line: the file it names, with the span of the string.</summary>
    public IReadOnlyList<Located<string>> Dances { get; }

    public IReadOnlyList<ShotSyntax> Shots { get; }

    public IReadOnlyList<Diagnostic> Diagnostics { get; }

    public static SyntaxTree Parse(string text) => Parser.Parse(text);
}
