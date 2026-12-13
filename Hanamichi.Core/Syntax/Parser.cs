namespace Hanamichi.Core.Syntax;

/// <summary>
/// One statement per line:
/// <code>
/// title "Dance in three shots"
/// dance "dance.shosa"
/// shot 1 wide eye bars 1-4 look alice bob carol
/// </code>
/// After `shot N` the clauses come in any order, each at most once: a size (wide, medium, close),
/// an angle (eye, low, high), a time (`bars A-B`, `beats A-B`, `2s-4s`, `2s`), `look` and its
/// targets, `from` and a side, and (M1, DESIGN.md 4.2) a movement, `over` and a dancer, `at X Y Z` and
/// `lens N`. `look` takes the words after it up to the next clause word.
/// </summary>
internal sealed partial class Parser
{
    private static readonly Dictionary<string, ShotSize> Sizes = new() { ["wide"] = ShotSize.Wide, ["medium"] = ShotSize.Medium, ["close"] = ShotSize.Close, ["insert"] = ShotSize.Insert };
    private static readonly Dictionary<string, ShotAngle> Angles = new() { ["eye"] = ShotAngle.Eye, ["low"] = ShotAngle.Low, ["high"] = ShotAngle.High };
    internal static readonly Dictionary<string, ShotSide> Sides = new()
    {
        ["front"] = ShotSide.Front, ["front-left"] = ShotSide.FrontLeft, ["left"] = ShotSide.Left, ["back-left"] = ShotSide.BackLeft,
        ["back"] = ShotSide.Back, ["back-right"] = ShotSide.BackRight, ["right"] = ShotSide.Right, ["front-right"] = ShotSide.FrontRight,
    };

    internal static readonly Dictionary<string, MoveKind> Moves = new()
    {
        ["dolly"] = MoveKind.Dolly, ["truck"] = MoveKind.Truck, ["crane"] = MoveKind.Crane, ["pan"] = MoveKind.Pan,
        ["tilt"] = MoveKind.Tilt, ["orbit"] = MoveKind.Orbit, ["follow"] = MoveKind.Follow, ["track"] = MoveKind.Track,
        ["zoom"] = MoveKind.Zoom,
    };

    /// <summary>The words that begin a clause of a shot: `look` stops at them.</summary>
    internal static bool IsClauseWord(string word) =>
        Sizes.ContainsKey(word) || Angles.ContainsKey(word) || Moves.ContainsKey(word)
        || word is "bars" or "beats" or "look" or "from" or "over" or "at" or "lens" or "cross";

    private readonly string _text;
    private readonly List<Token> _tokens;
    private readonly List<Diagnostic> _diagnostics = [];
    private int _at;

    private Parser(string text)
    {
        _text = text;
        _tokens = Lexer.Lex(text, _diagnostics);
    }

    public static SyntaxTree Parse(string text) => new Parser(text).ParseFile();

    private Token Current => _tokens[_at];
    private Token Next => _tokens[Math.Min(_at + 1, _tokens.Count - 1)];
    private bool AtLineEnd => Current.Kind is TokenKind.Newline or TokenKind.End;

    private void Error(string code, TextSpan span, string message) =>
        _diagnostics.Add(new Diagnostic(code, DiagnosticSeverity.Error, span, message));

    /// <summary>The span to point at when something is missing: the token there, or the end of the line before it.</summary>
    private TextSpan Here => AtLineEnd ? new TextSpan(_at > 0 ? _tokens[_at - 1].Span.End : 0, 0) : Current.Span;

    private void SkipLine()
    {
        while (!AtLineEnd)
            _at++;
    }

    private SyntaxTree ParseFile()
    {
        var titles = new List<Located<string>>();
        var dances = new List<Located<string>>();
        var shots = new List<ShotSyntax>();
        var lines = new List<LineSyntax>();
        while (Current.Kind != TokenKind.End)
        {
            if (Current.Kind == TokenKind.Newline)
            {
                _at++;
                continue;
            }
            var first = Current;
            if (first.Kind == TokenKind.Word && first.Text is "title" or "dance")
            {
                _at++;
                if (Current.Kind == TokenKind.String)
                {
                    (first.Text == "title" ? titles : dances).Add(new Located<string>(Current.Text, Current.Span));
                    _at++;
                }
                else
                {
                    Error("HM0002", Here, first.Text == "title" ? "`title` takes a string: title \"My piece\"." : "`dance` takes the Shosa file in quotes: dance \"dance.shosa\".");
                }
                ExpectLineEnd();
            }
            else if (first.Kind == TokenKind.Word && first.Text == "shot")
            {
                if (ParseShot() is { } shot)
                    shots.Add(shot);
            }
            else if (first.Kind == TokenKind.Word && first.Text == "ending")
            {
                ParseEnding();   // Parser.Ending.cs
            }
            else if (first.Kind == TokenKind.Word && first.Text == "line")
            {
                if (ParseLine() is { } line)
                    lines.Add(line);
                ExpectLineEnd();
            }
            else if (first.Kind == TokenKind.Word && ParseSceneStatement(first.Text))
            {
                // room, open, window, door, a shape, prop, put, backdrop, cast, say (M3): Parser.Scene.cs
            }
            else if (first.Kind == TokenKind.Word && ParseLooksStatement(first.Text))
            {
                // style, describe (M4): Parser.Describe.cs
            }
            else if (first.Kind == TokenKind.Word && ParseStageStatement(first.Text))
            {
                // stage, floor, screen, haze, starcloth, truss, fixture, cue (M5): Parser.Stage.cs
            }
            else
            {
                Error("HM0001", first.Span, $"'{first.Text}' does not begin a statement. A line is `title \"…\"`, `dance \"file.shosa\"`, `cast …`, `room …`, a set piece (table, chair, sofa, shelf, bed, box, riser, stairs), `prop …`, `put …`, `backdrop \"…\"`, `say …`, `style \"…\"`, `describe …`, `stage …`, `floor …`, `screen …`, `haze …`, `starcloth`, `truss …`, `fixture …`, `cue …`, `line alice bob`, `shot N …` or `ending …`.");
                SkipLine();
            }
        }
        return new SyntaxTree(_text, titles, dances, shots, lines, _diagnostics, SceneTree(), _styles, _describes, StageTree(), _endings);
    }

    /// <summary>`line alice bob` or `line none`.</summary>
    private LineSyntax? ParseLine()
    {
        var keyword = Current;
        _at++;
        if (Current.Kind == TokenKind.Word && Current.Text == "none")
        {
            var none = new LineSyntax(TextSpan.FromBounds(keyword.Span.Start, Current.Span.End), null, null);
            _at++;
            return none;
        }
        var names = new List<Located<string>>();
        while (names.Count < 2 && Current.Kind == TokenKind.Word)
        {
            names.Add(new Located<string>(Current.Text, Current.Span));
            _at++;
        }
        if (names.Count < 2)
        {
            Error("HM0002", Here, "`line` is followed by the two dancers the line of action runs between (line alice bob), or `none`.");
            return null;
        }
        return new LineSyntax(TextSpan.FromBounds(keyword.Span.Start, names[1].Span.End), names[0], names[1]);
    }

    private void ExpectLineEnd()
    {
        if (AtLineEnd)
            return;
        int start = Current.Span.Start;
        SkipLine();
        Error("HM0005", TextSpan.FromBounds(start, _tokens[_at - 1].Span.End), "Nothing more was expected on this line.");
    }

    private ShotSyntax? ParseShot()
    {
        int start = Current.Span.Start;
        _at++;
        if (Current.Kind != TokenKind.Number || Current.Value != Math.Floor(Current.Value) || Current.Value < 1)
        {
            Error("HM0002", Here, "`shot` is followed by its number, a whole number from 1: shot 1 wide bars 1-4 look alice.");
            SkipLine();
            return null;
        }
        var number = new Located<int>((int)Current.Value, Current.Span);
        _at++;

        Located<ShotSize>? size = null;
        Located<ShotAngle>? angle = null;
        Located<ShotSide>? side = null;
        ShotTime? time = null;
        TextSpan? lookSpan = null;
        var look = new List<LookTarget>();
        MoveSyntax? move = null;
        OverSyntax? over = null;
        AtSyntax? at = null;
        Located<double>? lens = null;
        TextSpan? cross = null;
        SectionTime? sectionWord = null;

        bool Once(bool already, Token token, string what)
        {
            if (already)
                Error("HM0003", token.Span, $"This shot already has {what}.");
            return !already;
        }

        while (!AtLineEnd)
        {
            var token = Current;
            if (token.Kind == TokenKind.Word && Sizes.TryGetValue(token.Text, out var s))
            {
                _at++;
                if (Once(size is not null, token, "a size"))
                    size = new Located<ShotSize>(s, token.Span);
            }
            else if (token.Kind == TokenKind.Word && Angles.TryGetValue(token.Text, out var a))
            {
                _at++;
                if (Once(angle is not null, token, "an angle"))
                    angle = new Located<ShotAngle>(a, token.Span);
            }
            else if (token.Kind == TokenKind.Word && token.Text is "bars" or "beats")
            {
                _at++;
                var parsed = ParseCount(token);
                if (parsed is not null && Once(time is not null, token, "a time"))
                    time = parsed;
            }
            else if (token.Kind == TokenKind.Seconds)
            {
                var parsed = ParseSeconds();
                if (Once(time is not null, token, "a time"))
                    time = parsed;
            }
            else if (token.Kind == TokenKind.Word && token.Text == "look")
            {
                _at++;
                var targets = ParseTargets();
                if (targets.Count == 0)
                    Error("HM0002", Here, "`look` is followed by what the shot looks at: a dancer (alice), a part of one (alice.face), or a thing of the set (letter, table).");
                if (Once(lookSpan is not null, token, "a `look`"))
                {
                    lookSpan = TextSpan.FromBounds(token.Span.Start, targets.Count > 0 ? targets[^1].Span.End : token.Span.End);
                    look.AddRange(targets);
                }
            }
            else if (token.Kind == TokenKind.Word && token.Text == "from")
            {
                _at++;
                if (Current.Kind == TokenKind.Word && Sides.TryGetValue(Current.Text, out var d))
                {
                    if (Once(side is not null, token, "a side (`from`)"))
                        side = new Located<ShotSide>(d, TextSpan.FromBounds(token.Span.Start, Current.Span.End));
                    _at++;
                }
                else
                {
                    Error("HM0002", Here, "`from` is followed by a side of the subject: front, back, left, right, front-left, front-right, back-left or back-right.");
                    if (Current.Kind == TokenKind.Word)
                        _at++;
                }
            }
            else if (token.Kind == TokenKind.Word && Moves.TryGetValue(token.Text, out var kind))
            {
                _at++;
                var parsed = ParseMove(token, kind);
                if (parsed is not null && Once(move is not null, token, "a movement (one a shot)"))
                    move = parsed;
            }
            else if (token.Kind == TokenKind.Word && token.Text == "over")
            {
                _at++;
                var parsed = ParseOver(token);
                if (parsed is not null && Once(over is not null, token, "an `over`"))
                    over = parsed;
            }
            else if (token.Kind == TokenKind.Word && token.Text == "at")
            {
                _at++;
                var parsed = ParseAt(token);
                if (parsed is not null && Once(at is not null, token, "a place (`at`)"))
                    at = parsed;
            }
            else if (token.Kind == TokenKind.Word && token.Text == "lens")
            {
                _at++;
                if (Current.Kind == TokenKind.Number)
                {
                    var value = Current;
                    _at++;
                    int lensEnd = value.Span.End;
                    if (Current.Kind == TokenKind.Word && Current.Text == "mm" && Current.Span.Start == value.Span.End)
                    {
                        lensEnd = Current.Span.End;
                        _at++;
                    }
                    if (Once(lens is not null, token, "a lens"))
                        lens = new Located<double>(value.Value, TextSpan.FromBounds(token.Span.Start, lensEnd));
                }
                else
                {
                    Error("HM0002", Here, "`lens` is followed by the focal length in mm (35 mm full frame): lens 50.");
                }
            }
            else if (token.Kind == TokenKind.Word && token.Text == "cross")
            {
                _at++;
                if (Once(cross is not null, token, "a `cross`"))
                    cross = token.Span;
            }
            else if (token.Kind == TokenKind.Word && ParseSectionTime() is { } section)
            {
                // Any other word may be a section of the song (M5): taken when the shot has no other time (the binder
                // knows the song's sections and says when it is not one); else it is a word a shot does not take.
                if (sectionWord is null)
                    sectionWord = section;
                else
                    Error("HM0006", section.Span, NotPartOfAShot(section.Name.Value));
            }
            else
            {
                Error("HM0006", token.Span, NotPartOfAShot(token.Text));
                _at++;
            }
        }
        if (sectionWord is not null)
        {
            if (time is null)
                time = sectionWord;
            else
                Error("HM0006", sectionWord.Span, NotPartOfAShot(sectionWord.Name.Value));
        }
        int end = _tokens[_at - 1].Span.End;
        return new ShotSyntax(TextSpan.FromBounds(start, end), number, size, angle, time, lookSpan, look, side, move, over, at, lens, cross);
    }

    private static string NotPartOfAShot(string word) =>
        $"'{word}' is not part of a shot. A shot takes a size (wide, medium, close, insert), an angle (eye, low, high), a time (bars 1-4, beats 1-8, 2s-4s, 2s, or a section of the song: Chorus, Chorus.2), `look` and what it looks at, `from` and a side, a movement (dolly, truck, crane, pan, tilt, orbit, follow), `over` and a dancer, `at X Y Z`, `lens N` and `cross`.";

    private bool TakeWord(string word)
    {
        if (Current.Kind == TokenKind.Word && Current.Text == word)
        {
            _at++;
            return true;
        }
        return false;
    }

    /// <summary>
    /// A movement and what follows it (DESIGN.md 4.2): `dolly in|out [to SIZE | Nm]`, `truck left|right [Nm]`,
    /// `crane up|down [to ANGLE | Nm]`, `pan [left|right N]`, `tilt [up|down N]`, `orbit left|right [N]`, `follow`.
    /// </summary>
    private MoveSyntax? ParseMove(Token keyword, MoveKind kind)
    {
        int end = keyword.Span.End;
        MoveWay Way(params (string Word, MoveWay Way)[] ways)
        {
            foreach (var (word, way) in ways)
            {
                if (Current.Kind == TokenKind.Word && Current.Text == word)
                {
                    end = Current.Span.End;
                    _at++;
                    return way;
                }
            }
            return MoveWay.None;
        }

        string name = keyword.Text;
        MoveWay way;
        double? amount = null;
        Located<ShotSize>? toSize = null;
        Located<ShotAngle>? toAngle = null;
        List<LookTarget> to = [];

        // Metres for dolly, truck and crane: `0.5m`. A bare number is a slip worth naming.
        bool Metres()
        {
            if (Current.Kind == TokenKind.Metres)
            {
                amount = Current.Value;
                end = Current.Span.End;
                _at++;
                return true;
            }
            if (Current.Kind == TokenKind.Number)
            {
                Error("HM0002", Current.Span, $"Write the distance in metres: {name} … {Current.Text}m.");
                _at++;
                return true;
            }
            return false;
        }
        // Degrees for pan, tilt and orbit: a bare number.
        bool Degrees()
        {
            if (Current.Kind == TokenKind.Number)
            {
                amount = Current.Value;
                end = Current.Span.End;
                _at++;
                return true;
            }
            if (Current.Kind == TokenKind.Metres)
            {
                Error("HM0002", Current.Span, $"`{name}` turns by degrees, a bare number: {name} … 30.");
                _at++;
                return true;
            }
            return false;
        }

        switch (kind)
        {
            case MoveKind.Dolly:
                way = Way(("in", MoveWay.In), ("out", MoveWay.Out));
                if (way == MoveWay.None)
                {
                    Error("HM0002", Here, "`dolly` is followed by `in` or `out`: dolly in, dolly in to close, dolly out 0.5m.");
                    return null;
                }
                if (TakeWord("to"))
                {
                    if (Current.Kind == TokenKind.Word && Sizes.TryGetValue(Current.Text, out var s))
                    {
                        toSize = new Located<ShotSize>(s, Current.Span);
                        end = Current.Span.End;
                        _at++;
                    }
                    else
                    {
                        Error("HM0002", Here, "`to` is followed by the size the dolly ends at: wide, medium or close.");
                    }
                }
                else
                {
                    Metres();
                }
                break;
            case MoveKind.Truck:
                way = Way(("left", MoveWay.Left), ("right", MoveWay.Right));
                if (way == MoveWay.None)
                {
                    Error("HM0002", Here, "`truck` is followed by `left` or `right` (the camera's own): truck left, truck right 1m.");
                    return null;
                }
                Metres();
                break;
            case MoveKind.Track:
                way = Way(("left", MoveWay.Left), ("right", MoveWay.Right));
                if (way == MoveWay.None)
                {
                    Error("HM0002", Here, "`track` is followed by `left` or `right` (the camera's own): track left, track right 3m.");
                    return null;
                }
                Metres();
                break;
            case MoveKind.Zoom:
                way = Way(("in", MoveWay.In), ("out", MoveWay.Out));
                if (way == MoveWay.None)
                {
                    Error("HM0002", Here, "`zoom` is followed by `in` or `out`: zoom in, zoom in to close, zoom out to wide.");
                    return null;
                }
                if (TakeWord("to"))
                {
                    if (Current.Kind == TokenKind.Word && Sizes.TryGetValue(Current.Text, out var zs))
                    {
                        toSize = new Located<ShotSize>(zs, Current.Span);
                        end = Current.Span.End;
                        _at++;
                    }
                    else
                    {
                        Error("HM0002", Here, "`to` is followed by the size the zoom ends at: wide, medium or close.");
                    }
                }
                else if (Current.Kind == TokenKind.Metres)
                {
                    Error("HM0002", Current.Span, "A zoom is said by the size it ends at, not metres: zoom in, zoom in to close.");
                    _at++;
                }
                break;
            case MoveKind.Crane:
                way = Way(("up", MoveWay.Up), ("down", MoveWay.Down));
                if (way == MoveWay.None)
                {
                    Error("HM0002", Here, "`crane` is followed by `up` or `down`: crane up, crane up to high, crane down 0.5m.");
                    return null;
                }
                if (TakeWord("to"))
                {
                    if (Current.Kind == TokenKind.Word && Angles.TryGetValue(Current.Text, out var a))
                    {
                        toAngle = new Located<ShotAngle>(a, Current.Span);
                        end = Current.Span.End;
                        _at++;
                    }
                    else
                    {
                        Error("HM0002", Here, "`to` is followed by the angle the crane ends at: low, eye or high.");
                    }
                }
                else
                {
                    Metres();
                }
                break;
            case MoveKind.Pan when Current.Kind == TokenKind.Word && Current.Text == "to":
                // `pan to metan`: from what the shot looks at to whom it names.
                _at++;
                way = MoveWay.None;
                to = ParseTargets();
                if (to.Count == 0)
                    Error("HM0002", Here, "`pan to` is followed by whom the camera turns to: look zundamon pan to metan.");
                else
                    end = to[^1].Span.End;
                break;
            case MoveKind.Pan:
            case MoveKind.Tilt:
                way = kind == MoveKind.Pan ? Way(("left", MoveWay.Left), ("right", MoveWay.Right)) : Way(("up", MoveWay.Up), ("down", MoveWay.Down));
                if (way != MoveWay.None && !Degrees())
                {
                    Error("HM0002", Here, kind == MoveKind.Pan
                        ? "Say how far it pans, in degrees: pan left 30. Without a way and an amount, `pan` follows what it looks at."
                        : "Say how far it tilts, in degrees: tilt up 15. Without a way and an amount, `tilt` follows what it looks at.");
                }
                else if (way == MoveWay.None && Current.Kind is TokenKind.Number or TokenKind.Metres)
                {
                    Error("HM0002", Current.Span, kind == MoveKind.Pan ? "Say which way it pans: pan left 30." : "Say which way it tilts: tilt up 15.");
                    _at++;
                }
                break;
            case MoveKind.Orbit:
                way = Way(("left", MoveWay.Left), ("right", MoveWay.Right));
                if (way == MoveWay.None)
                {
                    Error("HM0002", Here, "`orbit` is followed by `left` or `right` (the camera's own): orbit left, orbit right 45.");
                    return null;
                }
                Degrees();
                break;
            default:
                way = MoveWay.None;
                break;
        }
        return new MoveSyntax(TextSpan.FromBounds(keyword.Span.Start, end), kind, way, amount, toSize, toAngle) { To = to };
    }

    /// <summary>`over bob` or `over bob.left`.</summary>
    private OverSyntax? ParseOver(Token keyword)
    {
        if (Current.Kind != TokenKind.Word || IsClauseWord(Current.Text))
        {
            Error("HM0002", Here, "`over` is followed by the dancer whose shoulder the camera looks over: over bob look alice.");
            return null;
        }
        var name = new Located<string>(Current.Text, Current.Span);
        _at++;
        Located<string>? shoulder = null;
        if (Current.Kind == TokenKind.Dot)
        {
            _at++;
            if (Current.Kind == TokenKind.Word)
            {
                shoulder = new Located<string>(Current.Text, Current.Span);
                _at++;
            }
            else
            {
                Error("HM0002", Here, $"After '{name.Value}.' comes the shoulder: {name.Value}.left or {name.Value}.right.");
            }
        }
        return new OverSyntax(TextSpan.FromBounds(keyword.Span.Start, shoulder?.Span.End ?? name.Span.End), name, shoulder);
    }

    /// <summary>`at X Y Z`: three numbers (metres; `-` before one is allowed, and so is `m` after).</summary>
    private AtSyntax? ParseAt(Token keyword)
    {
        var values = new double[3];
        int end = keyword.Span.End;
        for (int k = 0; k < 3; k++)
        {
            double sign = 1;
            int back = _at;
            if (Current.Kind == TokenKind.Dash && Next.Kind is TokenKind.Number or TokenKind.Metres)
            {
                sign = -1;
                _at++;
            }
            if (Current.Kind is not (TokenKind.Number or TokenKind.Metres))
            {
                _at = back;
                Error("HM0002", Here, "`at` is followed by where the camera stands, x y z in metres (y up, the audience toward +z): at 3 1.5 4.");
                return null;
            }
            values[k] = sign * Current.Value;
            end = Current.Span.End;
            _at++;
        }
        return new AtSyntax(TextSpan.FromBounds(keyword.Span.Start, end), values[0], values[1], values[2]);
    }

    /// <summary>`bars 1-4`, `bars 5`, `beats 1-8`: whole numbers from 1.</summary>
    private ShotTime? ParseCount(Token keyword)
    {
        static bool Whole(Token t) => t.Kind == TokenKind.Number && t.Value == Math.Floor(t.Value) && t.Value >= 1;
        if (!Whole(Current))
        {
            Error("HM0002", Here, $"`{keyword.Text}` is followed by a {keyword.Text[..^1]} or a range of them, counted from 1: {keyword.Text} 1-4.");
            return null;
        }
        int first = (int)Current.Value, last = first;
        int end = Current.Span.End;
        _at++;
        if (Current.Kind == TokenKind.Dash)
        {
            _at++;
            if (!Whole(Current))
            {
                Error("HM0002", Here, $"The range needs its last {keyword.Text[..^1]}: {keyword.Text} {first}-{first + 3}.");
                return null;
            }
            last = (int)Current.Value;
            end = Current.Span.End;
            _at++;
        }
        var span = TextSpan.FromBounds(keyword.Span.Start, end);
        return keyword.Text == "bars" ? new BarsTime(span, first, last) : new BeatsTime(span, first, last);
    }

    /// <summary>`Chorus` or `Chorus.2`: a word, and a whole number from 1 after a dot. Null (nothing taken) when the word is followed by a dot and no number.</summary>
    private SectionTime? ParseSectionTime()
    {
        var word = Current;
        if (word.Kind != TokenKind.Word)
            return null;
        _at++;
        if (Current.Kind == TokenKind.Dot && Current.Span.Start == word.Span.End)
        {
            if (Next.Kind == TokenKind.Number && Next.Value == Math.Floor(Next.Value) && Next.Value >= 1)
            {
                int which = (int)Next.Value;
                int end = Next.Span.End;
                _at += 2;
                return new SectionTime(TextSpan.FromBounds(word.Span.Start, end), new Located<string>(word.Text, word.Span), which);
            }
            _at--;
            return null;
        }
        return new SectionTime(word.Span, new Located<string>(word.Text, word.Span), null);
    }

    /// <summary>`2s` (a length) or `2s-4.5s` (from and to).</summary>
    private ShotTime ParseSeconds()
    {
        var from = Current;
        _at++;
        if (Current.Kind == TokenKind.Dash && Next.Kind is TokenKind.Seconds or TokenKind.Number)
        {
            _at++;
            var to = Current;
            _at++;
            if (to.Kind == TokenKind.Number)
                Error("HM0002", to.Span, $"Write the end in seconds too: {from.Text}-{to.Text}s.");
            return new SecondsRange(TextSpan.FromBounds(from.Span.Start, to.Span.End), from.Value, to.Value);
        }
        return new SecondsLength(from.Span, from.Value);
    }

    /// <summary>`alice bob.face carol`, up to the next clause word or the end of the line.</summary>
    private List<LookTarget> ParseTargets()
    {
        var targets = new List<LookTarget>();
        while (Current.Kind == TokenKind.Word && !IsClauseWord(Current.Text))
        {
            var name = new Located<string>(Current.Text, Current.Span);
            _at++;
            Located<string>? part = null;
            if (Current.Kind == TokenKind.Dot)
            {
                _at++;
                if (Current.Kind == TokenKind.Word)
                {
                    part = new Located<string>(Current.Text, Current.Span);
                    _at++;
                }
                else
                {
                    Error("HM0002", Here, $"After '{name.Value}.' comes a part of the body: {name.Value}.face.");
                }
            }
            targets.Add(new LookTarget(TextSpan.FromBounds(name.Span.Start, part?.Span.End ?? name.Span.End), name, part));
        }
        return targets;
    }
}
