namespace Hanamichi.Core.Syntax;

/// <summary>
/// The statements of a scene (M3, DESIGN.md 6): the room and its walls, the set pieces and props, where a prop is put
/// later, the backdrop, the cast and the dialogue. Each is one line:
/// <code>
/// room 5x4 height 2.4
/// open south
/// window north at 0 width 1.6
/// door east at -1
/// table at 0 -0.9 size 1.2x0.7
/// box crate at 2 1 size 0.5x0.5 height 0.5
/// prop letter "letter.glb" held hanako.rightHand
/// put letter held taro.rightHand at 6.2s
/// backdrop "dusk.png" turn 90
/// cast hanako "talk.shosa" dancer hanako at -0.6 0 facing taro
/// say hanako "…" 3.2s-5.4s
/// </code>
/// </summary>
internal sealed partial class Parser
{
    /// <summary>The built-in set pieces (DESIGN.md 6.2, point 2), and the stage's (M5: a riser, stairs down from the stage).</summary>
    internal static readonly string[] ShapeKinds = ["table", "chair", "sofa", "shelf", "bed", "box", "riser", "stairs"];

    private static readonly Dictionary<string, WallSide> Walls = new()
    {
        ["north"] = WallSide.North, ["south"] = WallSide.South, ["east"] = WallSide.East, ["west"] = WallSide.West,
    };

    /// <summary>The words that begin a clause of a set piece, a prop, a cast or a put: a name stops before them.</summary>
    private static bool IsThingClauseWord(string word) =>
        word is "at" or "up" or "on" or "held" or "facing" or "size" or "height" or "dancer" or "starts" or "loop" or "turn";

    private readonly List<RoomSyntax> _rooms = [];
    private readonly List<OpenSyntax> _opens = [];
    private readonly List<OpeningSyntax> _openings = [];
    private readonly List<ThingSyntax> _things = [];
    private readonly List<PutSyntax> _puts = [];
    private readonly List<BackdropSyntax> _backdrops = [];
    private readonly List<CastSyntax> _casts = [];
    private readonly List<SaySyntax> _says = [];

    private SceneSyntax SceneTree() => new(_rooms, _opens, _openings, _things, _puts, _backdrops, _casts, _says);

    /// <summary>Parses the line if its first word begins a scene statement; false (nothing taken) otherwise.</summary>
    private bool ParseSceneStatement(string word)
    {
        switch (word)
        {
            case "room": ParseRoom(); break;
            case "open": ParseOpen(); break;
            case "window" or "door": ParseOpening(word == "door"); break;
            case "prop": ParseThing(isProp: true); break;
            case "put": ParsePut(); break;
            case "backdrop": ParseBackdrop(); break;
            case "cast": ParseCast(); break;
            case "say": ParseSay(); break;
            default:
                if (!ShapeKinds.Contains(word))
                    return false;
                ParseThing(isProp: false);
                break;
        }
        return true;
    }

    private int LastEnd => _tokens[Math.Max(0, _at - 1)].Span.End;

    /// <summary>A number, with a `-` before it allowed (and `m` after it).</summary>
    private bool TakeSigned(out double value)
    {
        value = 0;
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
            return false;
        }
        value = sign * Current.Value;
        _at++;
        return true;
    }

    /// <summary>`5x4` or `5 x 4`: two numbers.</summary>
    private bool TakeSize(out double width, out double depth)
    {
        width = depth = 0;
        int back = _at;
        if (!TakeSigned(out width))
            return false;
        if (Current.Kind == TokenKind.Times || (Current.Kind == TokenKind.Word && Current.Text == "x"))
        {
            _at++;
            if (TakeSigned(out depth))
                return true;
        }
        _at = back;
        return false;
    }

    private bool TakeWall(out Located<WallSide> wall)
    {
        wall = default;
        if (Current.Kind == TokenKind.Word && Walls.TryGetValue(Current.Text, out var side))
        {
            wall = new Located<WallSide>(side, Current.Span);
            _at++;
            return true;
        }
        return false;
    }

    /// <summary>`room 5x4 [height 2.4]`.</summary>
    private void ParseRoom()
    {
        int start = Current.Span.Start;
        _at++;
        if (!TakeSize(out double width, out double depth))
        {
            Error("HM0002", Here, "`room` is followed by its width and depth in metres: room 5x4 height 2.4.");
            SkipLine();
            return;
        }
        double? height = null;
        if (TakeWord("height"))
        {
            if (TakeSigned(out double h))
                height = h;
            else
                Error("HM0002", Here, "`height` is followed by the walls' height in metres: height 2.4.");
        }
        _rooms.Add(new RoomSyntax(TextSpan.FromBounds(start, LastEnd), width, depth, height));
        ExpectLineEnd();
    }

    /// <summary>`open south` (or several walls: `open south west`).</summary>
    private void ParseOpen()
    {
        int start = Current.Span.Start;
        _at++;
        int count = 0;
        while (TakeWall(out var wall))
        {
            _opens.Add(new OpenSyntax(TextSpan.FromBounds(start, wall.Span.End), wall));
            count++;
        }
        if (count == 0)
            Error("HM0002", Here, "`open` is followed by the wall that is not there: north, south, east or west.");
        ExpectLineEnd();
    }

    /// <summary>`window north at 0 width 1.6 [height 1.2] [sill 0.9]`, `door east at -1 [width 0.9] [height 2]`.</summary>
    private void ParseOpening(bool door)
    {
        string what = door ? "door" : "window";
        int start = Current.Span.Start;
        _at++;
        if (!TakeWall(out var wall))
        {
            Error("HM0002", Here, $"`{what}` is followed by its wall: {what} north at 0{(door ? "" : " width 1.6")}.");
            SkipLine();
            return;
        }
        double? at = null, width = null, height = null, sill = null;
        while (!AtLineEnd)
        {
            var token = Current;
            if (token.Kind == TokenKind.Word && token.Text is "at" or "width" or "height" or "sill" && !(door && token.Text == "sill"))
            {
                _at++;
                if (!TakeSigned(out double value))
                {
                    Error("HM0002", Here, token.Text == "at"
                        ? $"`at` is followed by where along the wall the {what}'s middle is, in metres from the middle of the wall (x on north and south, z on east and west)."
                        : $"`{token.Text}` is followed by metres.");
                    continue;
                }
                switch (token.Text)
                {
                    case "at": at = value; break;
                    case "width": width = value; break;
                    case "height": height = value; break;
                    default: sill = value; break;
                }
            }
            else
            {
                Error("HM0006", token.Span, $"'{token.Text}' is not part of a {what}. A {what} takes `at` (where along the wall), `width` and `height`{(door ? "" : " and `sill` (how high it begins)")}.");
                _at++;
            }
        }
        if (at is null)
        {
            Error("HM0002", Here, $"Say where along the wall the {what} is: {what} {Words(wall.Value)} at 0.");
            return;
        }
        _openings.Add(new OpeningSyntax(TextSpan.FromBounds(start, LastEnd), door, wall, at.Value, width, height, sill));
    }

    private static string Words(WallSide wall) => wall.ToString().ToLowerInvariant();

    /// <summary>
    /// The clauses after a set piece, prop, cast or put, in any order, each at most once. <paramref name="allowed"/>
    /// names the ones the statement takes; <paramref name="what"/> names the statement in messages.
    /// </summary>
    private ThingClauses ParseClauses(string what, string allowedText, params string[] allowed)
    {
        Located<string>? file = null, on = null, holder = null, joint = null, dancer = null, side = null;
        double? x = null, z = null, up = null, height = null, starts = null, turn = null;
        (double, double)? size = null;
        FacingSyntax? facing = null;
        bool loop = false;
        int placeStart = -1, placeEnd = -1;
        var seen = new HashSet<string>();

        bool Once(Token token, string key)
        {
            if (seen.Add(key))
                return true;
            Error("HM0003", token.Span, $"This line already has `{key}`.");
            return false;
        }
        void Placed(Token token)
        {
            if (placeStart < 0)
                placeStart = token.Span.Start;
            placeEnd = LastEnd;
        }

        while (!AtLineEnd)
        {
            var token = Current;
            string key = token.Kind == TokenKind.String ? "file" : token.Kind == TokenKind.Word ? token.Text : "";
            if (key == "at" && Next.Kind == TokenKind.Seconds)
                key = "at-time";
            if (!allowed.Contains(key))
            {
                Error("HM0006", token.Span, $"'{token.Text}' is not part of {what}. It takes {allowedText}.");
                _at++;
                continue;
            }
            _at++;
            switch (key)
            {
                case "file":
                    if (Once(token, "a file"))
                        file = new Located<string>(token.Text, token.Span);
                    break;
                case "at":
                    if (TakeSigned(out double ax) && TakeSigned(out double az))
                    {
                        if (Once(token, "at"))
                        {
                            (x, z) = (ax, az);
                            Placed(token);
                        }
                    }
                    else
                    {
                        Error("HM0002", Here, $"`at` is followed by x and z in metres on the floor (the middle of the floor is 0 0, the audience toward +z): at 0 -0.9.");
                    }
                    break;
                case "at-time":
                    if (Once(token, "at (a time)"))
                        starts = Current.Value;
                    _at++;
                    break;
                case "up":
                    if (TakeSigned(out double u))
                    {
                        if (Once(token, "up"))
                        {
                            up = u;
                            Placed(token);
                        }
                    }
                    else
                    {
                        Error("HM0002", Here, "`up` is followed by how high above the floor, in metres: up 0.8.");
                    }
                    break;
                case "on":
                    if (Current.Kind == TokenKind.Word && !IsThingClauseWord(Current.Text))
                    {
                        if (Once(token, "on"))
                        {
                            on = new Located<string>(Current.Text, Current.Span);
                            _at++;
                            if (Current.Kind == TokenKind.Word && Current.Text is "left" or "right")
                            {
                                side = new Located<string>(Current.Text, Current.Span);
                                _at++;
                            }
                            Placed(token);
                        }
                        else
                        {
                            _at++;
                        }
                    }
                    else
                    {
                        Error("HM0002", Here, "`on` is followed by the set piece it stands on: on table.");
                    }
                    break;
                case "held":
                    if (Current.Kind == TokenKind.Word && Next.Kind == TokenKind.Dot)
                    {
                        var who = new Located<string>(Current.Text, Current.Span);
                        _at += 2;
                        if (Current.Kind == TokenKind.Word)
                        {
                            if (Once(token, "held"))
                            {
                                holder = who;
                                joint = new Located<string>(Current.Text, Current.Span);
                            }
                            _at++;
                            Placed(token);
                        }
                        else
                        {
                            Error("HM0002", Here, $"After '{who.Value}.' comes the hand: {who.Value}.rightHand or {who.Value}.leftHand.");
                        }
                    }
                    else
                    {
                        Error("HM0002", Here, "`held` is followed by whose hand: held hanako.rightHand.");
                    }
                    break;
                case "facing":
                    if (ParseFacing(token) is { } f && Once(token, "facing"))
                        facing = f;
                    break;
                case "size":
                    if (TakeSize(out double w, out double d))
                    {
                        if (Once(token, "size"))
                            size = (w, d);
                    }
                    else
                    {
                        Error("HM0002", Here, "`size` is followed by the width and depth in metres: size 1.2x0.7.");
                    }
                    break;
                case "height":
                    if (TakeSigned(out double h))
                    {
                        if (Once(token, "height"))
                            height = h;
                    }
                    else
                    {
                        Error("HM0002", Here, "`height` is followed by metres: height 0.72.");
                    }
                    break;
                case "dancer":
                    if (Current.Kind == TokenKind.Word && !IsThingClauseWord(Current.Text))
                    {
                        if (Once(token, "dancer"))
                            dancer = new Located<string>(Current.Text, Current.Span);
                        _at++;
                    }
                    else
                    {
                        Error("HM0002", Here, "`dancer` is followed by the name of the dancer in the Shosa file: dancer hanako.");
                    }
                    break;
                case "starts":
                    if (Current.Kind == TokenKind.Seconds)
                    {
                        if (Once(token, "starts"))
                            starts = Current.Value;
                        _at++;
                    }
                    else
                    {
                        Error("HM0002", Here, "`starts` is followed by the second their movement begins: starts 2s.");
                    }
                    break;
                case "loop":
                    if (Once(token, "loop"))
                        loop = true;
                    break;
                case "turn":
                    if (TakeSigned(out double t))
                    {
                        if (Once(token, "turn"))
                            turn = t;
                    }
                    else
                    {
                        Error("HM0002", Here, "`turn` is followed by degrees: turn 90.");
                    }
                    break;
            }
        }

        PlaceSyntax? place = null;
        if (placeStart >= 0)
        {
            var span = TextSpan.FromBounds(placeStart, placeEnd);
            int kinds = (x is not null ? 1 : 0) + (on is not null ? 1 : 0) + (holder is not null ? 1 : 0);
            if (kinds > 1)
                Error("HM0003", span, "A thing is in one place: `at X Z`, `on a set piece` or `held someone.rightHand`.");
            else if (up is not null && holder is not null)
                Error("HM0003", span, "A held thing goes with the hand: `up` is not used with `held`.");
            if (side is not null && !allowed.Contains("dancer"))
                Error("HM0003", side.Value.Span, $"`{side.Value.Value}` says where someone of the cast sits on a wide seat (cast … on sofa left): a thing goes in the middle of what it is on.");
            place = new PlaceSyntax(span, x, z, up, on, holder, joint, side);
        }
        return new ThingClauses(file, place, facing, size, height, dancer, starts, loop, turn);
    }

    /// <summary>`facing taro`, `facing front`, `facing stageLeft`, `facing left 30`.</summary>
    private FacingSyntax? ParseFacing(Token keyword)
    {
        if (Current.Kind != TokenKind.Word || IsThingClauseWord(Current.Text))
        {
            Error("HM0002", Here, "`facing` is followed by someone or something to face (facing taro), a way (front, back, stageLeft, stageRight), or a turn from the front (facing left 30).");
            return null;
        }
        var word = Current;
        _at++;
        double? degrees = word.Text switch
        {
            "front" => 0,
            "back" => 180,
            "stageLeft" => 90,
            "stageRight" => -90,
            _ => null,
        };
        if (degrees is not null)
            return new FacingSyntax(TextSpan.FromBounds(keyword.Span.Start, word.Span.End), degrees, null);
        if (word.Text is "left" or "right")
        {
            if (Current.Kind == TokenKind.Number)
            {
                double amount = Current.Value;
                _at++;
                return new FacingSyntax(TextSpan.FromBounds(keyword.Span.Start, LastEnd), word.Text == "left" ? amount : -amount, null);
            }
            Error("HM0002", Here, $"Say how far from the front, in degrees: facing {word.Text} 30.");
            return null;
        }
        return new FacingSyntax(TextSpan.FromBounds(keyword.Span.Start, word.Span.End), null, new Located<string>(word.Text, word.Span));
    }

    private const string ShapeClauses = "`at X Z`, `facing …`, `size WxD` and `height H`";
    private const string PropClauses = "a .glb file in quotes, `at X Z [up Y]`, `on a set piece`, `held someone.rightHand`, `facing …`, `size WxD` and `height H`";

    /// <summary>`table [name] …`, `box crate …`, `prop letter ["letter.glb"] …`.</summary>
    private void ParseThing(bool isProp)
    {
        var kind = Current;
        int start = kind.Span.Start;
        _at++;
        Located<string>? name = null;
        if (Current.Kind == TokenKind.Word && !IsThingClauseWord(Current.Text))
        {
            name = new Located<string>(Current.Text, Current.Span);
            _at++;
        }
        else if (isProp || kind.Text == "box")
        {
            Error("HM0002", Here, isProp ? "`prop` is followed by its name, then its file: prop letter \"letter.glb\"." : "`box` is followed by its name: box crate at 2 1.");
            SkipLine();
            return;
        }
        var clauses = isProp
            ? ParseClauses("a prop", PropClauses, "file", "at", "up", "on", "held", "facing", "size", "height")
            : ParseClauses($"a {kind.Text}", ShapeClauses, "at", "facing", "size", "height");
        _things.Add(new ThingSyntax(TextSpan.FromBounds(start, LastEnd), new Located<string>(kind.Text, kind.Span), name, clauses));
    }

    /// <summary>`put letter held taro.rightHand at 6.2s`.</summary>
    private void ParsePut()
    {
        int start = Current.Span.Start;
        _at++;
        if (Current.Kind != TokenKind.Word || IsThingClauseWord(Current.Text))
        {
            Error("HM0002", Here, "`put` is followed by the prop, where it goes and when: put letter held taro.rightHand at 6.2s.");
            SkipLine();
            return;
        }
        var name = new Located<string>(Current.Text, Current.Span);
        _at++;
        int timeAt = -1;
        for (int k = _at; k < _tokens.Count && _tokens[k].Kind is not (TokenKind.Newline or TokenKind.End); k++)
            if (_tokens[k].Kind == TokenKind.Seconds && k > 0 && _tokens[k - 1].Text == "at")
                timeAt = k;
        var clauses = ParseClauses("a put", "where the prop goes (`at X Z [up Y]`, `on a set piece` or `held someone.rightHand`) and `at` a second", "at", "up", "on", "held", "at-time");
        var span = TextSpan.FromBounds(start, LastEnd);
        if (clauses.Place is null)
        {
            Error("HM0002", span, "Say where the prop goes: put letter held taro.rightHand at 6.2s (or at X Z, or on table).");
            return;
        }
        if (clauses.Starts is not { } time || timeAt < 0)
        {
            Error("HM0002", span, "Say when, in seconds: put … at 6.2s.");
            return;
        }
        _puts.Add(new PutSyntax(span, name, clauses.Place, new Located<double>(time, _tokens[timeAt].Span)));
    }

    /// <summary>`backdrop "dusk.png" [turn 90]`.</summary>
    private void ParseBackdrop()
    {
        int start = Current.Span.Start;
        _at++;
        if (Current.Kind != TokenKind.String)
        {
            Error("HM0002", Here, "`backdrop` is followed by the picture in quotes (360°, equirectangular): backdrop \"dusk.png\".");
            SkipLine();
            return;
        }
        var file = new Located<string>(Current.Text, Current.Span);
        _at++;
        var clauses = ParseClauses("a backdrop", "`turn` and degrees", "turn");
        _backdrops.Add(new BackdropSyntax(TextSpan.FromBounds(start, LastEnd), file, clauses.Turn ?? 0));
    }

    /// <summary>`cast hanako "talk.shosa" [dancer hanako] [at X Z | on chair [left|right]] [facing …] [starts 2s] [loop]`.</summary>
    private void ParseCast()
    {
        int start = Current.Span.Start;
        _at++;
        if (Current.Kind != TokenKind.Word || IsThingClauseWord(Current.Text))
        {
            Error("HM0002", Here, "`cast` is followed by the name they have in this scene, then the Shosa file: cast hanako \"talk.shosa\".");
            SkipLine();
            return;
        }
        var name = new Located<string>(Current.Text, Current.Span);
        _at++;
        var clauses = ParseClauses("a cast", "the Shosa file in quotes, `dancer D`, `at X Z` or `on a set piece [left|right]`, `facing …`, `starts 2s` and `loop`", "file", "dancer", "at", "on", "facing", "starts", "loop");
        var span = TextSpan.FromBounds(start, LastEnd);
        if (clauses.File is null)
        {
            Error("HM0002", span, $"Name the Shosa file {name.Value} comes from: cast {name.Value} \"talk.shosa\".");
            return;
        }
        _casts.Add(new CastSyntax(span, name, clauses));
    }

    /// <summary>`say hanako "…" 3s-5s`, `say hanako "…" 2s`, `say hanako "…" shot 2`.</summary>
    private void ParseSay()
    {
        int start = Current.Span.Start;
        _at++;
        if (Current.Kind != TokenKind.Word)
        {
            Error("HM0002", Here, "`say` is followed by who speaks, the words in quotes and when: say hanako \"Hello.\" 3s-5s.");
            SkipLine();
            return;
        }
        var name = new Located<string>(Current.Text, Current.Span);
        _at++;
        if (Current.Kind != TokenKind.String)
        {
            Error("HM0002", Here, $"After who speaks come the words in quotes: say {name.Value} \"Hello.\" 3s-5s.");
            SkipLine();
            return;
        }
        var text = new Located<string>(Current.Text, Current.Span);
        _at++;
        ShotTime? time = null;
        Located<int>? shot = null;
        if (Current.Kind == TokenKind.Seconds)
        {
            time = ParseSeconds();
        }
        else if (Current.Kind == TokenKind.Word && Current.Text == "shot")
        {
            _at++;
            if (Current.Kind == TokenKind.Number && Current.Value == Math.Floor(Current.Value) && Current.Value >= 1)
            {
                shot = new Located<int>((int)Current.Value, Current.Span);
                _at++;
            }
            else
            {
                Error("HM0002", Here, "`shot` is followed by the number of the shot the line is spoken in: shot 2.");
            }
        }
        else
        {
            Error("HM0002", Here, $"Say when: a time (3s-5s), a length from the line before (2s), or a shot (shot 2).");
        }
        var span = TextSpan.FromBounds(start, LastEnd);
        ExpectLineEnd();
        if (time is not null || shot is not null)
            _says.Add(new SaySyntax(span, name, text, time, shot));
    }
}
