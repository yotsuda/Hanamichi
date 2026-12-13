namespace Hanamichi.Core.Syntax;

/// <summary>A value as written, with where it was written.</summary>
public readonly record struct Located<T>(T Value, TextSpan Span);

/// <summary>Insert (M3, DESIGN.md 6.3): a thing (or a part of someone) filling the picture.</summary>
public enum ShotSize { Wide, Medium, Close, Insert }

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

/// <summary>
/// `Chorus` or `Chorus.2` (M5): a section of the song, as the Shosa file names it. For a shot, the whole section (one that
/// comes once, or the one numbered); for a cue, its start (every time it comes, or the one numbered).
/// </summary>
public sealed record SectionTime(TextSpan Span, Located<string> Name, int? Which) : ShotTime(Span);

/// <summary>What a shot looks at: a dancer, or a part of one (`alice.face`).</summary>
public sealed record LookTarget(TextSpan Span, Located<string> Name, Located<string>? Part);

/// <summary>How the camera moves during a shot (DESIGN.md 4.2): one movement a shot.</summary>
public enum MoveKind { Dolly, Truck, Crane, Pan, Tilt, Orbit, Follow, Track, Zoom }

/// <summary>
/// Which way a movement goes. Left and right are the camera's own (`truck left` moves to the camera's
/// left), unlike `from left`, which is the subject's.
/// </summary>
public enum MoveWay { None, In, Out, Left, Right, Up, Down }

/// <summary>
/// A movement as written: `dolly in`, `dolly in to close`, `dolly out 0.5m`, `truck left`, `crane up to high`,
/// `pan`, `pan left 30`, `tilt up 15`, `orbit right 45`, `follow`, `track left 3m`, `zoom in to close`. <see cref="Amount"/>
/// is metres for dolly, truck, crane and track, degrees for pan, tilt and orbit; null when the movement is said by the
/// composition (a zoom is always said by the size).
/// </summary>
public sealed record MoveSyntax(TextSpan Span, MoveKind Kind, MoveWay Way, double? Amount, Located<ShotSize>? ToSize, Located<ShotAngle>? ToAngle)
{
    /// <summary>`pan to metan`: whom the camera turns to, from what the shot looks at first (DESIGN.md 8.8).</summary>
    public IReadOnlyList<LookTarget> To { get; init; } = [];
}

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

/// <summary>The walls of a room (DESIGN.md 6.3): north is the far side (−z), south the audience's (+z), east +x.</summary>
public enum WallSide { North, South, East, West }

/// <summary>`room 5x4 height 2.4`: the floor's width (x) and depth (z) about the origin, and the walls' height.</summary>
public sealed record RoomSyntax(TextSpan Span, double Width, double Depth, double? Height);

/// <summary>`open south`: no wall on that side (a stage set).</summary>
public sealed record OpenSyntax(TextSpan Span, Located<WallSide> Wall);

/// <summary>`window north at 0 width 1.6 [height 1.2] [sill 0.9]`, `door east at -1 [width 0.9] [height 2.0]`.</summary>
public sealed record OpeningSyntax(TextSpan Span, bool Door, Located<WallSide> Wall, double At, double? Width, double? Height, double? Sill);

/// <summary>
/// `facing taro` (toward someone or something), `facing front|back|stageLeft|stageRight`, `facing left 30` (turned that
/// far from the front toward stage left). <see cref="Degrees"/> is round from the front (+z) toward stage left (+x).
/// </summary>
public sealed record FacingSyntax(TextSpan Span, double? Degrees, Located<string>? Toward);

/// <summary>
/// Where a thing is (DESIGN.md 6.3): `at X Z [up Y]` on the floor (or Y above it), `on table` (on a shape's top), or
/// `held hanako.rightHand` (moving with that joint).
/// </summary>
public sealed record PlaceSyntax(TextSpan Span, double? X, double? Z, double? Up, Located<string>? On, Located<string>? Holder, Located<string>? Joint, Located<string>? Side = null);

/// <summary>
/// The clauses a set piece, a prop or a cast may take, as written (each statement says which it allows): a file in
/// quotes, a place, `facing`, `size WxD`, `height H`, and for a cast `dancer D`, `starts 2s` and `loop`.
/// </summary>
public sealed record ThingClauses(
    Located<string>? File,
    PlaceSyntax? Place,
    FacingSyntax? Facing,
    (double Width, double Depth)? Size,
    double? Height,
    Located<string>? Dancer,
    double? Starts,
    bool Loop,
    double? Turn);

/// <summary>A built-in shape (table, chair, sofa, shelf, bed, box) or a prop (`prop letter "letter.glb"`).</summary>
public sealed record ThingSyntax(TextSpan Span, Located<string> Kind, Located<string>? Name, ThingClauses Clauses);

/// <summary>`put letter held taro.rightHand at 6.2s`: from that second, the prop is there.</summary>
public sealed record PutSyntax(TextSpan Span, Located<string> Name, PlaceSyntax Place, Located<double> Time);

/// <summary>`backdrop "dusk.png" [turn 90]`: a 360° picture (equirectangular) round the set, far away.</summary>
public sealed record BackdropSyntax(TextSpan Span, Located<string> File, double Turn);

/// <summary>`cast hanako "talk.shosa" [dancer hanako] [at X Z] [facing …] [starts 2s] [loop]`: one dancer of a Shosa file, placed in the scene.</summary>
public sealed record CastSyntax(TextSpan Span, Located<string> Name, ThingClauses Clauses);

/// <summary>`say hanako "…" 3s-5s` (or a length, or `shot 2`): a line of dialogue, as text (DESIGN.md 6.2, point 3).</summary>
public sealed record SaySyntax(TextSpan Span, Located<string> Name, Located<string> Text, ShotTime? Time, Located<int>? Shot);

/// <summary>Everything a file says of its set, cast and dialogue (M3), in source order.</summary>
public sealed record SceneSyntax(
    IReadOnlyList<RoomSyntax> Rooms,
    IReadOnlyList<OpenSyntax> Opens,
    IReadOnlyList<OpeningSyntax> Openings,
    IReadOnlyList<ThingSyntax> Things,
    IReadOnlyList<PutSyntax> Puts,
    IReadOnlyList<BackdropSyntax> Backdrops,
    IReadOnlyList<CastSyntax> Casts,
    IReadOnlyList<SaySyntax> Says)
{
    public static readonly SceneSyntax Empty = new([], [], [], [], [], [], [], []);
}

/// <summary>`style "…"`: words for how the whole scene looks, put in every shot's prompt (M4, DESIGN.md 7.2, point 3).</summary>
public sealed record StyleSyntax(TextSpan Span, Located<string> Text);

/// <summary>
/// `describe hanako "…" [picture "hanako.png"]` (a person, a thing or `room`), or `describe shot 2 "…"`: words for how
/// it looks, which the prompts of the shots it is in carry (M4, DESIGN.md 7.2, point 3). <see cref="Shot"/> is set
/// for `describe shot N` (and <see cref="Name"/> is then `shot`).
/// </summary>
public sealed record DescribeSyntax(TextSpan Span, Located<string> Name, Located<int>? Shot, Located<string> Text, Located<string>? Picture);

/// <summary>
/// `ending hold 1s fade 2s` or `ending none`: how the film ends after its last shot (DESIGN.md 8.10). Hold and Fade
/// are null where not said; <see cref="None"/> is `ending none`.
/// </summary>
public sealed record EndingSyntax(TextSpan Span, Located<double>? Hold, Located<double>? Fade, bool None);

/// <summary>A parsed .hana file: what it says, as written, in source order.</summary>
public sealed class SyntaxTree
{
    internal SyntaxTree(string text, IReadOnlyList<Located<string>> titles, IReadOnlyList<Located<string>> dances, IReadOnlyList<ShotSyntax> shots,
        IReadOnlyList<LineSyntax> lines, IReadOnlyList<Diagnostic> diagnostics, SceneSyntax? scene = null,
        IReadOnlyList<StyleSyntax>? styles = null, IReadOnlyList<DescribeSyntax>? describes = null, StageSceneSyntax? stage = null,
        IReadOnlyList<EndingSyntax>? endings = null)
    {
        Endings = endings ?? [];
        Stage = stage ?? StageSceneSyntax.Empty;
        Styles = styles ?? [];
        Describes = describes ?? [];
        Text = text;
        Titles = titles;
        Dances = dances;
        Shots = shots;
        Lines = lines;
        Diagnostics = diagnostics;
        Scene = scene ?? SceneSyntax.Empty;
    }

    /// <summary>Every `ending` line (one is expected).</summary>
    public IReadOnlyList<EndingSyntax> Endings { get; }

    /// <summary>The stage and its lights (M5).</summary>
    public StageSceneSyntax Stage { get; }

    /// <summary>Every `style` line (one is expected; M4).</summary>
    public IReadOnlyList<StyleSyntax> Styles { get; }

    /// <summary>Every `describe` line, in source order (M4).</summary>
    public IReadOnlyList<DescribeSyntax> Describes { get; }

    /// <summary>The set, the cast and the dialogue (M3).</summary>
    public SceneSyntax Scene { get; }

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
