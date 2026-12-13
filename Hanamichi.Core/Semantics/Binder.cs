using System.Globalization;
using Hanamichi.Core.Cameras;
using Hanamichi.Core.Dances;
using Hanamichi.Core.Output;
using Hanamichi.Core.Scenes;
using Hanamichi.Core.Syntax;

namespace Hanamichi.Core.Semantics;

/// <summary>
/// A target a shot looks at, bound: a dancer of the dance and the joints it means — or a thing of the set (M3: a set
/// piece or a prop, <see cref="IsThing"/>), whose name is in <see cref="Figure"/> and which has no joints.
/// </summary>
public sealed record BoundTarget(string Figure, string? Part, IReadOnlyList<int> Joints, TextSpan Span, bool IsThing = false)
{
    public override string ToString() => Part is null ? Figure : $"{Figure}.{Part}";
}

/// <summary>`over bob.left`, bound: the dancer whose shoulder the camera looks over, and which.</summary>
public sealed record BoundOver(string Figure, bool LeftShoulder, TextSpan Span, bool ShoulderSaid = false)
{
    public override string ToString() => LeftShoulder ? $"{Figure}.left" : Figure;
}

/// <summary>
/// `line alice bob` (or `line none`: A and B null), bound: from <see cref="SourceStart"/> on, the line of action
/// is this one (DESIGN.md 5.2, point 1).
/// </summary>
public sealed record BoundLine(string? A, string? B, int SourceStart, TextSpan Span);

/// <summary>
/// A shot as the camera solver is given it: everything said or defaulted, time in seconds. Size is null
/// only for a camera placed by hand (`at`), which needs none.
/// </summary>
public sealed record BoundShot(
    int Number,
    ShotSize? Size,
    ShotAngle Angle,
    ShotSide Side,
    double Start,
    double End,
    IReadOnlyList<BoundTarget> Look,
    ShotSyntax Syntax,
    MoveSyntax? Move = null,
    BoundOver? Over = null,
    Vec3? At = null,
    double? Lens = null,
    bool Cross = false)
{
    public double Length => End - Start;

    /// <summary>`pan to metan`: whom the camera turns to during the shot, from <see cref="Look"/> (empty for every other shot).</summary>
    public IReadOnlyList<BoundTarget> PanTo { get; init; } = [];
}

/// <summary>
/// What the binder made of a file: the dance it shoots (with the cast put in it, M3), its shots and its `line`
/// statements, in source order; the set, the cast and the lines spoken.
/// </summary>
public sealed record BoundFile(string? Title, Dance? Dance, string? DanceFile, IReadOnlyList<BoundShot> Shots, IReadOnlyList<BoundLine>? Lines = null,
    Scene? Set = null, IReadOnlyList<BoundCast>? Casts = null, IReadOnlyList<BoundSay>? Says = null, Looks? Described = null, Stages.Stage? Stage = null,
    Ending? Ends = null)
{
    /// <summary>How the film ends after its last shot: `ending`, or <see cref="Ending.Default"/>.</summary>
    public Ending Ending => Ends ?? Ending.Default;

    /// <summary>The words for how things look (M4): `style` and `describe`.</summary>
    public Looks Looks => Described ?? Looks.None;

    public IReadOnlyList<BoundLine> LineStatements => Lines ?? [];
    public Scene Scene => Set ?? Scene.Empty;
    public IReadOnlyList<BoundCast> Cast => Casts ?? [];
    public IReadOnlyList<BoundSay> Dialogue => Says ?? [];

    /// <summary>The people of the scene: the dancers of the dance and the cast.</summary>
    public IEnumerable<string> People => Dance?.Figures.Select(f => f.Name) ?? [];
}

/// <summary>
/// Gives the parsed file its meaning: reads the dance, turns bars and beats into seconds, finds the
/// dancers and parts `look` names, and says what does not add up (HM1xxx).
/// </summary>
public static class Binder
{
    /// <summary>The parts of a dancer a shot can look at, and the joints of the Shosa skeleton each means.</summary>
    public static readonly IReadOnlyDictionary<string, string[]> Parts = new Dictionary<string, string[]>
    {
        ["face"] = ["head", "nose"],
        ["head"] = ["head"],
        ["chest"] = ["chest"],
        ["hips"] = ["pelvis"],
        ["hands"] = ["leftHand", "rightHand"],
        ["leftHand"] = ["leftHand"],
        ["rightHand"] = ["rightHand"],
        ["feet"] = ["leftAnkle", "leftToe", "rightAnkle", "rightToe"],
    };

    private const double Tolerance = 1e-6;

    private static string N(double value) => Math.Round(value, 3).ToString(CultureInfo.InvariantCulture);

    public static BoundFile Bind(SyntaxTree tree, DanceSource? dances, string? folder, List<Diagnostic> diagnostics)
    {
        void Say(string code, DiagnosticSeverity severity, TextSpan span, string message) =>
            diagnostics.Add(new Diagnostic(code, severity, span, message));

        foreach (var extra in tree.Titles.Skip(1))
            Say("HM1003", DiagnosticSeverity.Warning, extra.Span, "The file already has a title; this one is not used.");
        foreach (var extra in tree.Dances.Skip(1))
            Say("HM1003", DiagnosticSeverity.Error, extra.Span, "The file already has a `dance`. M0 shoots one dance per file.");

        Dance? dance = null;
        string? danceFile = null;
        var scene = tree.Scene;
        if (tree.Dances.Count == 0 && scene.Casts.Count == 0)
        {
            Say("HM1001", DiagnosticSeverity.Error, new TextSpan(0, 0), "There is no `dance` or `cast` line: name the Shosa file to shoot, dance \"dance.shosa\" (or cast people one by one: cast hanako \"talk.shosa\").");
        }
        else if (tree.Dances.Count > 0 && dances is not null)
        {
            var line = tree.Dances[0];
            danceFile = line.Value;
            var load = dances(line.Value, folder);
            dance = load.Dance;
            if (load.Problem is not null)
                Say("HM1002", dance is null ? DiagnosticSeverity.Error : DiagnosticSeverity.Warning, line.Span, load.Problem);
        }

        // The set, then the cast put in it (one dance with everyone in it), then the props, which hands may hold (M3).
        bool song = tree.Dances.Count > 0;
        var deck = Stages.StageBinder.BindDeck(tree.Stage, scene, Say);
        var (room, shapes, backdrop) = SceneBinder.BindSet(scene, folder, Say, deck);
        var casts = new List<BoundCast>();
        if (scene.Casts.Count > 0 && (dance is not null || !song))
            (dance, casts) = Casting.Compose(scene, dance, dances, folder, SceneEnd(tree), shapes, Say);
        // Dressed dancers at their characters' size, as the preview draws them (DESIGN.md 8.5): the model paths are the Shosa file's.
        if (dance is not null)
            dance = Characters.Dress(dance, dance.File is { } shosa ? Path.GetDirectoryName(shosa) : folder);
        var props = SceneBinder.BindProps(scene, shapes, dance, folder, Say);
        var set = new Scene(room, shapes, props, backdrop, deck);

        var shots = new List<BoundShot>();
        var numbers = new Dictionary<int, ShotSyntax>();
        int lastNumber = 0;
        double? previousEnd = null;
        ShotSyntax? previous = null;
        foreach (var shot in tree.Shots)
        {
            if (numbers.TryGetValue(shot.Number.Value, out var before))
                Say("HM1010", DiagnosticSeverity.Error, shot.Number.Span, $"There is already a shot {shot.Number.Value} (line {HanamichiCompilation.LineColumn(tree.Text, before.Span.Start).Line}).");
            else
                numbers[shot.Number.Value] = shot;
            if (shot.Number.Value < lastNumber && numbers[shot.Number.Value] == shot)
                Say("HM1011", DiagnosticSeverity.Warning, shot.Number.Span, $"Shot {shot.Number.Value} comes after shot {lastNumber}: number the shots in the order they play.");
            lastNumber = Math.Max(lastNumber, shot.Number.Value);

            if (shot.Size is null && shot.At is null)
                Say("HM1004", DiagnosticSeverity.Error, shot.Number.Span, $"Shot {shot.Number.Value} has no size: wide, medium, close or insert (or a camera placed by hand: at 3 1.5 4).");
            if (shot.Time is null)
                Say("HM1005", DiagnosticSeverity.Error, shot.Number.Span, $"Shot {shot.Number.Value} has no time: bars 1-4, beats 1-8, 2s-4s, or a length (2s).");
            if (shot.LookSpan is null)
                Say("HM1006", DiagnosticSeverity.Error, shot.Number.Span, $"Shot {shot.Number.Value} looks at nothing: look alice, or look alice.face.");

            var targets = dance is null ? [] : BindTargets(shot.Look, dance, set, Say);
            var panTo = dance is null || shot.Move is not { To.Count: > 0 } pan ? [] : BindTargets(pan.To, dance, set, Say);
            if (shot.Size is { Value: ShotSize.Insert } insert && targets.Any(x => x is { IsThing: false, Part: null }))
                Say("HM1029", DiagnosticSeverity.Error, insert.Span, "`insert` fills the picture with a thing or a part of someone (look letter, look hanako.hands), not a whole person: medium or close.");
            var span = Time(shot, dance, song, previousEnd, Say);

            if (span is { } t)
            {
                if (previousEnd is { } end && previous is not null && shot.Time is not SecondsLength)
                {
                    if (t.Start > end + Tolerance)
                        Say("HM1013", DiagnosticSeverity.Warning, shot.Time!.Span, $"Nothing is shot from {N(end)} s to {N(t.Start)} s, between shot {previous.Number.Value} and this one.");
                    else if (t.Start < end - Tolerance)
                        Say("HM1014", DiagnosticSeverity.Warning, shot.Time!.Span, $"This shot begins at {N(t.Start)} s, before shot {previous.Number.Value} ends ({N(end)} s).");
                }
                else if (previous is null && t.Start > Tolerance)
                {
                    Say("HM1013", DiagnosticSeverity.Warning, shot.Time!.Span, $"Nothing is shot from the start to {N(t.Start)} s, before this first shot.");
                }
                if (dance is not null && t.End > dance.TotalSeconds + 1e-3)
                    Say("HM1015", DiagnosticSeverity.Warning, shot.Time!.Span, $"The dance ends at {N(dance.TotalSeconds)} s (bar {dance.BarAt(dance.TotalBeats - Tolerance)}); this shot runs to {N(t.End)} s.");
                previousEnd = t.End;
                previous = shot;
            }

            bool cameraOk = CheckCamera(shot, Say);
            var over = dance is null ? null : BindOver(shot, dance, targets, Say);
            if (span is { } s && (shot.Size is not null || shot.At is not null) && cameraOk && (shot.Over is null || over is not null))
                shots.Add(new BoundShot(shot.Number.Value, shot.Size?.Value, shot.Angle?.Value ?? ShotAngle.Eye, shot.Side?.Value ?? ShotSide.Front,
                    s.Start, s.End, targets, shot, shot.Move, over,
                    shot.At is { } at ? new Vec3(at.X, at.Y, at.Z) : null, shot.Lens?.Value, shot.Cross is not null) { PanTo = panTo });
        }

        if (song && casts.Count == 0 && dance is not null && previous is not null && previousEnd is { } last && last < dance.TotalSeconds - 1e-3)
            Say("HM1016", DiagnosticSeverity.Info, previous.Time!.Span, $"The dance goes on to {N(dance.TotalSeconds)} s; the shots end at {N(last)} s.");

        var lines = new List<BoundLine>();
        foreach (var line in tree.Lines)
        {
            if (line.A is not { } a || line.B is not { } b)
            {
                lines.Add(new BoundLine(null, null, line.Span.Start, line.Span));
                continue;
            }
            if (dance is null)
                continue;
            var names = dance.Figures.Select(f => f.Name).ToList();
            bool ok = true;
            foreach (var name in new[] { a, b })
            {
                if (!names.Contains(name.Value))
                {
                    Say("HM1007", DiagnosticSeverity.Error, name.Span, $"The dance has no dancer '{name.Value}'. Its dancers: {string.Join(", ", names)}.");
                    ok = false;
                }
            }
            if (ok && a.Value == b.Value)
            {
                Say("HM1024", DiagnosticSeverity.Error, line.Span, "A line of action runs between two dancers: line alice bob.");
                ok = false;
            }
            if (ok)
                lines.Add(new BoundLine(a.Value, b.Value, line.Span.Start, line.Span));
        }

        var says = SceneBinder.BindSays(scene, dance, shots, Say);
        var looks = Looks.Bind(tree, dance, set, shots, folder, Say);
        // The stage's lights (M5), worked out for every frame of the dance (or of the scene, without one).
        Stages.Stage? stage = null;
        if (deck is not null)
        {
            int frames = dance is null
                ? (int)Math.Ceiling(Math.Max(SceneEnd(tree), shots.Count > 0 ? shots.Max(s => s.End) : 0) * 30) + 1
                : Math.Max(1, dance.Figures.Count > 0 ? dance.Figures.Max(f => f.Frames.Count) : (int)Math.Ceiling(dance.TotalSeconds * dance.Fps) + 1);
            stage = Stages.StageBinder.Bind(tree.Stage, deck, dance, folder, frames, Say);
        }
        var ending = Ending.Bind(tree, Say);
        return new BoundFile(tree.Titles.Count > 0 ? tree.Titles[0].Value : null, dance, danceFile, shots, lines, set, casts, says, looks, stage, ending);
    }

    /// <summary>
    /// How long a scene without a song lasts, as far as the text says before the dance is made: the last second a shot
    /// written in seconds or a line spoken reaches (its cast may move longer).
    /// </summary>
    private static double SceneEnd(SyntaxTree tree)
    {
        double end = 0, at = 0;
        foreach (var shot in tree.Shots)
        {
            if (shot.Time is SecondsRange range)
                at = range.To;
            else if (shot.Time is SecondsLength length)
                at += length.Length;
            end = Math.Max(end, at);
        }
        at = 0;
        foreach (var say in tree.Scene.Says)
        {
            if (say.Time is SecondsRange range)
                at = range.To;
            else if (say.Time is SecondsLength length)
                at += length.Length;
            end = Math.Max(end, at);
        }
        return end;
    }

    /// <summary>"There is no one named 'x'", with who and what there is.</summary>
    private static string NoOne(string name, Dance dance, Scene set) =>
        $"There is no one or nothing named '{name}'. The people: {string.Join(", ", dance.Figures.Select(f => f.Name))}"
        + (set.ThingNames.Any() ? $"; the things: {string.Join(", ", set.ThingNames)}." : ".");

    /// <summary>The sizes from wide to close, the angles from low to high: what `dolly` and `crane` step through.</summary>
    private static int Rank(ShotSize size) => size switch { ShotSize.Wide => 0, ShotSize.Medium => 1, _ => 2 };
    private static int Rank(ShotAngle angle) => angle switch { ShotAngle.Low => 0, ShotAngle.Eye => 1, _ => 2 };

    /// <summary>
    /// Whether the camera clauses of a shot go together (DESIGN.md 4.2): a movement whose composition can
    /// be found, a hand-placed camera (`at`) that moves only by pan or tilt, `over` without a movement, a
    /// lens a camera can have. False when the shot cannot be solved.
    /// </summary>
    private static bool CheckCamera(ShotSyntax shot, Action<string, DiagnosticSeverity, TextSpan, string> say)
    {
        bool ok = true;
        var size = shot.Size?.Value;
        var angle = shot.Angle?.Value ?? ShotAngle.Eye;
        if (shot.Lens is { } lens && (lens.Value < 8 || lens.Value > 1200))
        {
            say("HM1023", DiagnosticSeverity.Error, lens.Span, "A lens is from 8 mm to 1200 mm (35 mm full frame): lens 50.");
            ok = false;
        }
        if (shot.At is { } at)
        {
            if (shot.Over is { } o)
            {
                say("HM1021", DiagnosticSeverity.Error, o.Span, "A camera placed by hand (`at`) does not also look over a shoulder.");
                ok = false;
            }
            if (shot.Move is { Kind: not (MoveKind.Pan or MoveKind.Tilt) } m)
            {
                say("HM1021", DiagnosticSeverity.Error, m.Span, "A camera placed by hand (`at`) turns (pan, tilt) but does not move in M1.");
                ok = false;
            }
            if (shot.Side is { } side)
                say("HM1022", DiagnosticSeverity.Warning, side.Span, "A camera placed by hand (`at`) stands where it is put: `from` is not used.");
            if (shot.Angle is { } a)
                say("HM1022", DiagnosticSeverity.Warning, a.Span, "A camera placed by hand (`at`) looks from where it is put: the angle is not used.");
        }
        if (shot.Over is { } over)
        {
            if (shot.Move is { } m)
            {
                say("HM1021", DiagnosticSeverity.Error, m.Span, "A shot over a shoulder does not move in M1.");
                ok = false;
            }
            if (shot.Side is { } side)
                say("HM1022", DiagnosticSeverity.Warning, side.Span, "Over a shoulder, the camera stands behind that dancer: `from` is not used.");
        }
        if (shot.Move is not { } move || size is null)
            return ok;

        if (move.Kind is MoveKind.Dolly or MoveKind.Zoom && move.Amount is null)
        {
            string name = move.Kind == MoveKind.Zoom ? "zoom" : "dolly";
            int from = Rank(size.Value);
            if (move.ToSize is { } to)
            {
                int target = Rank(to.Value);
                if (move.Way == MoveWay.In ? target <= from : target >= from)
                {
                    say("HM1018", DiagnosticSeverity.Error, to.Span, move.Way == MoveWay.In
                        ? $"`{name} in` goes to a closer size than {Words.Of(size.Value)}."
                        : $"`{name} out` goes to a wider size than {Words.Of(size.Value)}.");
                    ok = false;
                }
            }
            else if (move.Way == MoveWay.In ? from == 2 : from == 0)
            {
                say("HM1017", DiagnosticSeverity.Error, move.Span, move.Kind == MoveKind.Zoom
                    ? (move.Way == MoveWay.In ? "Nothing is closer than close: start the zoom wider (wide … zoom in to close)." : "Nothing is wider than wide: start the zoom closer (close … zoom out to wide).")
                    : move.Way == MoveWay.In
                    ? "Nothing is closer than close: say how far, dolly in 0.5m."
                    : "Nothing is wider than wide: say how far, dolly out 1m.");
                ok = false;
            }
        }
        if (move.Kind == MoveKind.Crane && move.Amount is null)
        {
            int from = Rank(angle);
            if (move.ToAngle is { } to)
            {
                int target = Rank(to.Value);
                if (move.Way == MoveWay.Up ? target <= from : target >= from)
                {
                    say("HM1018", DiagnosticSeverity.Error, to.Span, move.Way == MoveWay.Up
                        ? $"`crane up` goes to a higher angle than {Words.Of(angle)}."
                        : $"`crane down` goes to a lower angle than {Words.Of(angle)}.");
                    ok = false;
                }
            }
            else if (move.Way == MoveWay.Up ? from == 2 : from == 0)
            {
                say("HM1017", DiagnosticSeverity.Error, move.Span, move.Way == MoveWay.Up
                    ? "Nothing is higher than high: say how far, crane up 1m."
                    : "Nothing is lower than low: say how far, crane down 0.5m.");
                ok = false;
            }
        }
        if (move.Amount is { } amount && amount <= 0)
        {
            say("HM1012", DiagnosticSeverity.Error, move.Span, "The amount is more than 0: the way (in, out, left, right, up, down) says the direction.");
            ok = false;
        }
        if (move.Kind == MoveKind.Orbit && move.Amount > 360)
        {
            say("HM1012", DiagnosticSeverity.Error, move.Span, "An orbit is at most once round: 360 degrees.");
            ok = false;
        }
        if (move.Kind == MoveKind.Tilt && move.Amount > 120)
        {
            say("HM1012", DiagnosticSeverity.Error, move.Span, "A tilt is at most 120 degrees.");
            ok = false;
        }
        return ok;
    }

    /// <summary>`over bob.left`: bob must be a dancer, the shoulder left or right, and the shot must look at someone else.</summary>
    private static BoundOver? BindOver(ShotSyntax shot, Dance dance, List<BoundTarget> targets, Action<string, DiagnosticSeverity, TextSpan, string> say)
    {
        if (shot.Over is not { } over)
            return null;
        var names = dance.Figures.Select(f => f.Name).ToList();
        if (!names.Contains(over.Name.Value))
        {
            say("HM1007", DiagnosticSeverity.Error, over.Name.Span, $"The dance has no dancer '{over.Name.Value}'. Its dancers: {string.Join(", ", names)}.");
            return null;
        }
        bool left = false;
        if (over.Shoulder is { } shoulder)
        {
            if (shoulder.Value is not ("left" or "right"))
            {
                say("HM1019", DiagnosticSeverity.Error, shoulder.Span, $"Over a shoulder: {over.Name.Value}.left or {over.Name.Value}.right.");
                return null;
            }
            left = shoulder.Value == "left";
        }
        if (targets.Count > 0 && targets.All(t => t.Figure == over.Name.Value))
        {
            say("HM1020", DiagnosticSeverity.Error, over.Span, $"Over {over.Name.Value}'s shoulder, the shot looks at someone else: over {over.Name.Value} look alice.");
            return null;
        }
        return new BoundOver(over.Name.Value, left, over.Span, over.Shoulder is not null);
    }

    private static List<BoundTarget> BindTargets(IReadOnlyList<LookTarget> look, Dance dance, Scene set, Action<string, DiagnosticSeverity, TextSpan, string> say)
    {
        var targets = new List<BoundTarget>();
        var names = dance.Figures.Select(f => f.Name).ToList();
        foreach (var target in look)
        {
            if (!names.Contains(target.Name.Value) && set.HasThing(target.Name.Value))
            {
                // A thing of the set (M3): the whole of it; it has no parts.
                if (target.Part is { } p)
                    say("HM1008", DiagnosticSeverity.Error, p.Span, $"'{target.Name.Value}' is a thing of the set: a shot looks at the whole of it (look {target.Name.Value}).");
                else if (targets.Any(t => t.Figure == target.Name.Value))
                    say("HM1009", DiagnosticSeverity.Warning, target.Span, $"'{target.Name.Value}' is already in this `look`.");
                else
                    targets.Add(new BoundTarget(target.Name.Value, null, [], target.Span, IsThing: true));
                continue;
            }
            if (!names.Contains(target.Name.Value))
            {
                say("HM1007", DiagnosticSeverity.Error, target.Name.Span, set.IsEmpty
                    ? $"The dance has no dancer '{target.Name.Value}'. Its dancers: {string.Join(", ", names)}."
                    : NoOne(target.Name.Value, dance, set));
                continue;
            }
            IReadOnlyList<int> joints;
            if (target.Part is { } part)
            {
                if (!Parts.TryGetValue(part.Value, out var jointNames))
                {
                    say("HM1008", DiagnosticSeverity.Error, part.Span, $"'{part.Value}' is not a part a shot can look at: {string.Join(", ", Parts.Keys)}.");
                    continue;
                }
                joints = jointNames.Select(dance.JointIndex).Where(i => i >= 0).ToList();
            }
            else
            {
                joints = Enumerable.Range(0, dance.Joints.Count).ToList();
            }
            if (targets.Any(t => t.Figure == target.Name.Value && t.Part == target.Part?.Value))
            {
                string written = target.Part is { } p ? $"{target.Name.Value}.{p.Value}" : target.Name.Value;
                say("HM1009", DiagnosticSeverity.Warning, target.Span, $"'{written}' is already in this `look`.");
                continue;
            }
            targets.Add(new BoundTarget(target.Name.Value, target.Part?.Value, joints, target.Span));
        }
        return targets;
    }

    /// <summary>The song's sections as a message lists them: "Intro, Verse1, Chorus (2 times), …".</summary>
    public static string SectionList(Dance dance)
    {
        var names = dance.Sections.Select(s => s.Name).Distinct().ToList();
        if (names.Count == 0)
            return "the song names no sections";
        return "the song's sections: " + string.Join(", ", names.Select(n => dance.SectionsNamed(n, null).Count is int k and > 1 ? $"{n} ({k} times)" : n));
    }

    /// <summary>The one section a shot's `Chorus` or `Chorus.2` means; null (and said) when there is none or the name comes more than once.</summary>
    private static DanceSection? SectionOf(SectionTime time, Dance dance, Action<string, DiagnosticSeverity, TextSpan, string> say)
    {
        var all = dance.SectionsNamed(time.Name.Value, null);
        if (all.Count == 0)
        {
            say("HM1045", DiagnosticSeverity.Error, time.Span, $"'{time.Name.Value}' is not part of a shot, nor a section of the song ({SectionList(dance)}).");
            return null;
        }
        if (time.Which is { } k)
        {
            if (k > all.Count)
            {
                say("HM1045", DiagnosticSeverity.Error, time.Span, $"{time.Name.Value} comes {all.Count} time{(all.Count == 1 ? "" : "s")} in the song: there is no {time.Name.Value}.{k}.");
                return null;
            }
            return all[k - 1];
        }
        if (all.Count > 1)
        {
            say("HM1045", DiagnosticSeverity.Error, time.Span, $"{time.Name.Value} comes {all.Count} times in the song: say which, {string.Join(" or ", Enumerable.Range(1, all.Count).Select(i => $"{time.Name.Value}.{i}"))}.");
            return null;
        }
        return all[0];
    }

    /// <summary>When the shot plays, in seconds from the start of the dance; null when it cannot be said.</summary>
    private static (double Start, double End)? Time(ShotSyntax shot, Dance? dance, bool song, double? previousEnd, Action<string, DiagnosticSeverity, TextSpan, string> say)
    {
        if (!song && shot.Time is BarsTime or BeatsTime or SectionTime)
        {
            say("HM1028", DiagnosticSeverity.Error, shot.Time.Span, shot.Time is SectionTime s
                ? $"'{s.Name.Value}' is not part of a shot; it would be a section of the song of a `dance`, and this scene has none."
                : "`bars` and `beats` count the song of a `dance`; this scene has none: write seconds (2s-4s, or a length: 2s).");
            return null;
        }
        switch (shot.Time)
        {
            case SectionTime section:
                if (dance is null)
                    return null;
                if (SectionOf(section, dance, say) is not { } found)
                    return null;
                return (dance.SecondsAt(found.From), dance.SecondsAt(found.To));
            case BarsTime bars:
                if (bars.Last < bars.First)
                {
                    say("HM1012", DiagnosticSeverity.Error, bars.Span, $"The range goes backwards: bars {bars.Last}-{bars.First}?");
                    return null;
                }
                return dance is null ? null : (dance.SecondsAt(dance.BeatAtBar(bars.First)), dance.SecondsAt(dance.BeatAtBar(bars.Last + 1)));
            case BeatsTime beats:
                if (beats.Last < beats.First)
                {
                    say("HM1012", DiagnosticSeverity.Error, beats.Span, $"The range goes backwards: beats {beats.Last}-{beats.First}?");
                    return null;
                }
                return dance is null ? null : (dance.SecondsAt(beats.First - 1), dance.SecondsAt(beats.Last));
            case SecondsRange range:
                if (range.To <= range.From)
                {
                    say("HM1012", DiagnosticSeverity.Error, range.Span, "The shot must end after it begins.");
                    return null;
                }
                return (range.From, range.To);
            case SecondsLength length:
                if (length.Length <= 0)
                {
                    say("HM1012", DiagnosticSeverity.Error, length.Span, "A shot lasts longer than 0 s.");
                    return null;
                }
                double start = previousEnd ?? 0;
                return (start, start + length.Length);
            default:
                return null;
        }
    }
}
