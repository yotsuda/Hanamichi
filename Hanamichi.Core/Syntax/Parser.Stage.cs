using Hanamichi.Core.Stages;

namespace Hanamichi.Core.Syntax;

/// <summary>
/// The statements of a stage and its lights (M5, DESIGN.md 8). Each is one line:
/// <code>
/// stage 8x5 up 0.6 height 6
/// floor gloss black
/// screen back "sky.png"
/// haze 30%
/// starcloth
/// truss front at 0 3.5 up 6
/// fixture wash x4 wash on front
/// fixture pin followspot at 0 10 up 4
/// cue 2 Chorus wash 80% white; beam magenta tilt 60 sweep 1bar; pin on zundamon upper
/// cue 3 bars 33 blackout fade 0.5s
/// </code>
/// (`riser` and `stairs` are set pieces: Parser.Scene.cs.)
/// </summary>
internal sealed partial class Parser
{
    /// <summary>The kinds of fixture (DESIGN.md 8.3).</summary>
    internal static readonly string[] FixtureKinds = ["wash", "spot", "moving", "strobe", "followspot", "led"];

    /// <summary>The effects a cue may give a group.</summary>
    internal static readonly string[] EffectKinds = ["sweep", "chase", "pulse", "strobe"];

    private static bool IsChangeWord(string word) =>
        word is "off" or "on" or "at" or "pan" or "tilt" or "zoom" or "fade" or "delay" or "still" or "upper" or "full" or "face"
        || EffectKinds.Contains(word) || LightColours.IsName(word);

    private readonly List<StageSyntax> _stages = [];
    private readonly List<FloorSyntax> _floors = [];
    private readonly List<ScreenSyntax> _screens = [];
    private readonly List<HazeSyntax> _hazes = [];
    private readonly List<StarclothSyntax> _starcloths = [];
    private readonly List<TrussSyntax> _trusses = [];
    private readonly List<FixtureSyntax> _fixtures = [];
    private readonly List<CueSyntax> _cues = [];

    /// <summary>The LED patterns a floor may have.</summary>
    internal static readonly string[] FloorPatterns = ["stars", "rings", "tiles", "hearts"];

    private StageSceneSyntax StageTree() => new(_stages, _floors, _screens, _hazes, _starcloths, _trusses, _fixtures, _cues);

    /// <summary>Parses the line if its first word begins a stage statement; false (nothing taken) otherwise.</summary>
    private bool ParseStageStatement(string word)
    {
        switch (word)
        {
            case "stage": ParseStage(); break;
            case "floor": ParseFloor(); break;
            case "screen": ParseScreen(); break;
            case "haze": ParseHaze(); break;
            case "starcloth": ParseStarcloth(); break;
            case "truss": ParseTruss(); break;
            case "fixture": ParseFixture(); break;
            case "cue": ParseCue(); break;
            default: return false;
        }
        return true;
    }

    /// <summary>`30%` (or a bare number, which is read as a percentage too).</summary>
    private bool TakePercent(out double percent)
    {
        percent = 0;
        if (Current.Kind != TokenKind.Number)
            return false;
        percent = Current.Value;
        _at++;
        if (Current.Kind == TokenKind.Percent)
            _at++;
        return true;
    }

    private ColourSyntax? TakeColour()
    {
        if (Current.Kind == TokenKind.Colour || (Current.Kind == TokenKind.Word && LightColours.IsName(Current.Text)))
        {
            var colour = new ColourSyntax(Current.Span, Current.Text);
            _at++;
            return colour;
        }
        return null;
    }

    /// <summary>`stage 8x5 [up 0.6] [height 6]`.</summary>
    private void ParseStage()
    {
        int start = Current.Span.Start;
        _at++;
        if (!TakeSize(out double width, out double depth))
        {
            Error("HM0002", Here, "`stage` is followed by its width and depth in metres: stage 8x5 up 0.6.");
            SkipLine();
            return;
        }
        double? up = null, height = null;
        while (!AtLineEnd)
        {
            var token = Current;
            if (token.Kind == TokenKind.Word && token.Text is "up" or "height")
            {
                _at++;
                if (!TakeSigned(out double value))
                {
                    Error("HM0002", Here, token.Text == "up"
                        ? "`up` is followed by how high the stage's floor is above the audience's, in metres: up 0.6."
                        : "`height` is followed by how high the back wall is, in metres: height 6.");
                    continue;
                }
                if (token.Text == "up")
                    up = value;
                else
                    height = value;
            }
            else
            {
                Error("HM0006", token.Span, $"'{token.Text}' is not part of a stage. A stage takes its size (8x5), `up` (how high its floor is) and `height` (its back wall).");
                _at++;
            }
        }
        _stages.Add(new StageSyntax(TextSpan.FromBounds(start, LastEnd), width, depth, up, height));
    }

    /// <summary>`floor gloss black`, `floor matte #303040`.</summary>
    private void ParseFloor()
    {
        int start = Current.Span.Start;
        _at++;
        Located<string>? finish = null, pattern = null;
        ColourSyntax? colour = null;
        while (!AtLineEnd)
        {
            var token = Current;
            if (token.Kind == TokenKind.Word && token.Text is "gloss" or "matte" && finish is null)
            {
                finish = new Located<string>(token.Text, token.Span);
                _at++;
            }
            else if (token.Kind == TokenKind.Word && token.Text == "pattern" && pattern is null)
            {
                _at++;
                if (Current.Kind == TokenKind.Word && FloorPatterns.Contains(Current.Text))
                {
                    pattern = new Located<string>(Current.Text, Current.Span);
                    _at++;
                }
                else
                    Error("HM0002", Here, $"`pattern` is followed by the floor's LED pattern: {string.Join(", ", FloorPatterns)}.");
            }
            else if (colour is null && TakeColour() is { } c)
            {
                colour = c;
            }
            else
            {
                Error("HM0006", token.Span, $"'{token.Text}' is not part of a floor. A floor takes its finish (gloss or matte), a colour (black, grey, a light's colour, or #rrggbb) and a pattern (pattern stars, rings or tiles).");
                _at++;
            }
        }
        if (finish is null && colour is null && pattern is null)
            Error("HM0002", Here, "`floor` is followed by its finish and colour: floor gloss black.");
        _floors.Add(new FloorSyntax(TextSpan.FromBounds(start, LastEnd), finish, colour, pattern));
    }

    /// <summary>`starcloth`, `starcloth warm`.</summary>
    private void ParseStarcloth()
    {
        int start = Current.Span.Start;
        _at++;
        var colour = TakeColour();
        _starcloths.Add(new StarclothSyntax(TextSpan.FromBounds(start, LastEnd), colour));
        ExpectLineEnd();
    }

    /// <summary>`screen back "sky.png"`, `screen back #102040`.</summary>
    private void ParseScreen()
    {
        int start = Current.Span.Start;
        _at++;
        if (!TakeWord("back"))
        {
            Error("HM0002", Here, "`screen` is followed by the wall it covers, `back`, then a picture in quotes or a colour: screen back \"sky.png\".");
            SkipLine();
            return;
        }
        Located<string>? file = null;
        ColourSyntax? colour = null;
        if (Current.Kind == TokenKind.String)
        {
            file = new Located<string>(Current.Text, Current.Span);
            _at++;
        }
        else
        {
            colour = TakeColour();
        }
        if (file is null && colour is null)
        {
            Error("HM0002", Here, "Say what the screen shows: a picture in quotes (screen back \"sky.png\") or a colour (screen back blue).");
            SkipLine();
            return;
        }
        _screens.Add(new ScreenSyntax(TextSpan.FromBounds(start, LastEnd), file, colour));
        ExpectLineEnd();
    }

    /// <summary>`haze 30%`.</summary>
    private void ParseHaze()
    {
        int start = Current.Span.Start;
        _at++;
        if (!TakePercent(out double percent))
        {
            Error("HM0002", Here, "`haze` is followed by how thick it is: haze 30%.");
            SkipLine();
            return;
        }
        _hazes.Add(new HazeSyntax(TextSpan.FromBounds(start, LastEnd), percent));
        ExpectLineEnd();
    }

    /// <summary>`truss front at 0 3.5 up 6 [width 9]`.</summary>
    private void ParseTruss()
    {
        int start = Current.Span.Start;
        _at++;
        if (Current.Kind != TokenKind.Word || Current.Text is "at" or "up" or "width")
        {
            Error("HM0002", Here, "`truss` is followed by its name, then where it hangs: truss front at 0 3.5 up 6.");
            SkipLine();
            return;
        }
        var name = new Located<string>(Current.Text, Current.Span);
        _at++;
        double? x = null, z = null, up = null, width = null;
        while (!AtLineEnd)
        {
            var token = Current;
            if (token.Kind == TokenKind.Word && token.Text == "at")
            {
                _at++;
                if (TakeSigned(out double ax) && TakeSigned(out double az))
                    (x, z) = (ax, az);
                else
                    Error("HM0002", Here, "`at` is followed by x and z in metres on the floor, under the truss's middle: at 0 3.5.");
            }
            else if (token.Kind == TokenKind.Word && token.Text is "up" or "width")
            {
                _at++;
                if (!TakeSigned(out double value))
                    Error("HM0002", Here, token.Text == "up" ? "`up` is followed by how high it hangs above the stage's floor, in metres: up 6." : "`width` is followed by its length in metres: width 9.");
                else if (token.Text == "up")
                    up = value;
                else
                    width = value;
            }
            else
            {
                Error("HM0006", token.Span, $"'{token.Text}' is not part of a truss. A truss takes `at X Z` (under its middle), `up Y` (how high) and `width W` (its length, along x).");
                _at++;
            }
        }
        if (x is null || up is null)
        {
            Error("HM0002", TextSpan.FromBounds(start, LastEnd), $"Say where the truss hangs: truss {name.Value} at 0 3.5 up 6.");
            return;
        }
        _trusses.Add(new TrussSyntax(TextSpan.FromBounds(start, LastEnd), name, x.Value, z!.Value, up.Value, width));
    }

    /// <summary>`fixture wash x4 wash on front`, `fixture pin followspot at 0 10 up 4`.</summary>
    private void ParseFixture()
    {
        int start = Current.Span.Start;
        _at++;
        const string Form = "fixture wash x4 wash on front (a name, how many, the kind, the truss), or fixture pin followspot at 0 10 up 4";
        // The name may be a kind's word (`fixture wash x4 wash`), but not the kind alone (`fixture wash on front`).
        bool nameIsKind = Current.Kind == TokenKind.Word && FixtureKinds.Contains(Current.Text)
            && !(Next.Kind == TokenKind.Word && (FixtureKinds.Contains(Next.Text) || Next.Text.Length > 1 && Next.Text[0] == 'x' && Next.Text[1..].All(char.IsAsciiDigit)));
        if (Current.Kind != TokenKind.Word || nameIsKind)
        {
            Error("HM0002", Here, $"`fixture` is followed by the group's name: {Form}.");
            SkipLine();
            return;
        }
        var name = new Located<string>(Current.Text, Current.Span);
        _at++;
        int count = 1;
        TextSpan? countSpan = null;
        if (Current.Kind == TokenKind.Word && Current.Text.Length > 1 && Current.Text[0] == 'x' && Current.Text[1..].All(char.IsAsciiDigit))
        {
            count = int.Parse(Current.Text[1..], System.Globalization.CultureInfo.InvariantCulture);
            countSpan = Current.Span;
            _at++;
        }
        if (Current.Kind != TokenKind.Word || !FixtureKinds.Contains(Current.Text))
        {
            Error("HM0002", Here, $"Then comes the kind: {string.Join(", ", FixtureKinds)} ({Form}).");
            SkipLine();
            return;
        }
        var kind = new Located<string>(Current.Text, Current.Span);
        _at++;
        Located<string>? on = null;
        (double, double, double)? at = null;
        while (!AtLineEnd)
        {
            var token = Current;
            if (token.Kind == TokenKind.Word && token.Text == "on")
            {
                _at++;
                if (Current.Kind == TokenKind.Word)
                {
                    on = new Located<string>(Current.Text, Current.Span);
                    _at++;
                }
                else
                {
                    Error("HM0002", Here, "`on` is followed by the truss the fixtures hang from: on front.");
                }
            }
            else if (token.Kind == TokenKind.Word && token.Text == "at")
            {
                _at++;
                if (TakeSigned(out double ax) && TakeSigned(out double az) && TakeWord("up") && TakeSigned(out double ay))
                    at = (ax, az, ay);
                else
                    Error("HM0002", Here, "`at` is followed by x and z on the floor and how high: at 0 10 up 4.");
            }
            else
            {
                Error("HM0006", token.Span, $"'{token.Text}' is not part of a fixture. Say where it hangs: `on` a truss, or `at X Z up Y`.");
                _at++;
            }
        }
        var span = TextSpan.FromBounds(start, LastEnd);
        if (on is null && at is null)
        {
            Error("HM0002", span, $"Say where the fixtures hang: on a truss (on front) or at a place (at 0 10 up 4).");
            return;
        }
        if (on is not null && at is not null)
        {
            Error("HM0003", span, "A fixture hangs in one place: `on` a truss or `at X Z up Y`.");
            return;
        }
        _fixtures.Add(new FixtureSyntax(span, name, count, countSpan, kind, on, at));
    }

    /// <summary>`cue 2 Chorus wash 80% white fade 2s; beam magenta sweep 1bar`, `cue 3 bars 33 blackout fade 0.5s`.</summary>
    private void ParseCue()
    {
        int start = Current.Span.Start;
        _at++;
        if (Current.Kind != TokenKind.Number || Current.Value != Math.Floor(Current.Value) || Current.Value < 1)
        {
            Error("HM0002", Here, "`cue` is followed by its number, then when it begins and what changes: cue 1 bars 1 wash 60% warm.");
            SkipLine();
            return;
        }
        var number = new Located<int>((int)Current.Value, Current.Span);
        _at++;
        ShotTime? time = null;
        var token = Current;
        if (token.Kind == TokenKind.Word && token.Text is "bars" or "beats" or "bar" or "beat")
        {
            _at++;
            var keyword = token.Text.EndsWith('s') ? token : token with { Text = token.Text + "s" };
            time = ParseCount(keyword);
        }
        else if (token.Kind == TokenKind.Seconds)
        {
            time = ParseSeconds();
        }
        else if (token.Kind == TokenKind.Word && !IsChangeWord(token.Text) && token.Text != "blackout")
        {
            time = ParseSectionTime();
        }
        if (time is null)
        {
            Error("HM0002", Here, "Say when the cue begins: bars 9, beats 33, 12.5s, or a section of the song (Chorus, Chorus.2).");
            SkipLine();
            return;
        }
        if (time is BarsTime { First: var f1, Last: var l1 } && f1 != l1 || time is BeatsTime { First: var f2, Last: var l2 } && f2 != l2 || time is SecondsRange)
            Error("HM0002", time.Span, "A cue begins at a moment (bars 9, beats 33, 12.5s, Chorus) and holds until a later cue changes the same lights.");

        var changes = new List<LightChangeSyntax>();
        while (!AtLineEnd)
        {
            if (Current.Kind == TokenKind.Semicolon)
            {
                _at++;
                continue;
            }
            if (ParseLightChange() is { } change)
                changes.Add(change);
        }
        var span = TextSpan.FromBounds(start, LastEnd);
        if (changes.Count == 0)
            Error("HM0002", span, "Say what the cue changes: a group and its values (wash 60% warm), or blackout.");
        _cues.Add(new CueSyntax(span, number, time, changes));
    }

    /// <summary>One change of a cue, up to the next `;` or the end of the line.</summary>
    private LightChangeSyntax? ParseLightChange()
    {
        var first = Current;
        if (first.Kind != TokenKind.Word || (IsChangeWord(first.Text) && first.Text != "blackout"))
        {
            Error("HM0002", first.Span, "A change of a cue begins with the group it changes (wash, beam.3, all, screen, floor) or blackout.");
            while (!AtLineEnd && Current.Kind != TokenKind.Semicolon)
                _at++;
            return null;
        }
        var group = new Located<string>(first.Text, first.Span);
        _at++;
        int? unit = null;
        if (Current.Kind == TokenKind.Dot && Next.Kind == TokenKind.Number && Next.Value == Math.Floor(Next.Value) && Next.Value >= 1)
        {
            unit = (int)Next.Value;
            _at += 2;
        }
        double? level = null, pan = null, tilt = null, zoom = null, fade = null;
        ColourSyntax? colour = null;
        AimSyntax? aim = null;
        LightEffectSyntax? effect = null;
        NoteLength? delay = null;
        bool still = false;
        Located<string>? pattern = null;
        var seen = new HashSet<string>();
        bool Once(Token token, string key)
        {
            if (seen.Add(key))
                return true;
            Error("HM0003", token.Span, $"This change already has {key}.");
            return false;
        }

        while (!AtLineEnd && Current.Kind != TokenKind.Semicolon)
        {
            var token = Current;
            if (token.Kind == TokenKind.Number)
            {
                TakePercent(out double percent);
                if (Once(token, "a level"))
                    level = percent;
                continue;
            }
            if (TakeColour() is { } c)
            {
                if (Once(token, "a colour"))
                    colour = c;
                continue;
            }
            if (token.Kind != TokenKind.Word)
            {
                Error("HM0006", token.Span, $"'{token.Text}' is not part of a change of a cue.");
                _at++;
                continue;
            }
            _at++;
            switch (token.Text)
            {
                case "off":
                    if (Once(token, "a level"))
                        level = 0;
                    break;
                case "on":
                    if (Current.Kind == TokenKind.Word && !IsChangeWord(Current.Text))
                    {
                        var people = ParseTargetsUntil(IsChangeWord);
                        Located<string>? size = null;
                        if (Current.Kind == TokenKind.Word && Current.Text is "upper" or "full" or "face")
                        {
                            size = new Located<string>(Current.Text, Current.Span);
                            _at++;
                        }
                        if (Once(token, "an aim"))
                            aim = new AimSyntax(TextSpan.FromBounds(token.Span.Start, LastEnd), people, size, null, null);
                    }
                    else if (Once(token, "a level"))
                    {
                        level = 100;
                    }
                    break;
                case "at":
                    if (TakeSigned(out double ax) && TakeSigned(out double az))
                    {
                        if (Once(token, "an aim"))
                            aim = new AimSyntax(TextSpan.FromBounds(token.Span.Start, LastEnd), [], null, ax, az);
                    }
                    else
                    {
                        Error("HM0002", Here, "`at` is followed by the place on the floor the light points at, x and z: at 0 1.");
                    }
                    break;
                case "pan" or "tilt" or "zoom":
                    if (TakeSigned(out double degrees))
                    {
                        if (Once(token, token.Text))
                        {
                            if (token.Text == "pan") pan = degrees;
                            else if (token.Text == "tilt") tilt = degrees;
                            else zoom = degrees;
                        }
                    }
                    else
                    {
                        Error("HM0002", Here, token.Text == "zoom"
                            ? "`zoom` is followed by the beam's width in degrees: zoom 15."
                            : $"`{token.Text}` is followed by degrees: {token.Text} 30.");
                    }
                    break;
                case "fade":
                    if (Current.Kind == TokenKind.Seconds)
                    {
                        if (Once(token, "a fade"))
                            fade = Current.Value;
                        _at++;
                    }
                    else
                    {
                        Error("HM0002", Here, "`fade` is followed by how long, in seconds: fade 2s.");
                    }
                    break;
                case "delay":
                    if (ParseNoteLength() is { } d)
                    {
                        if (Once(token, "a delay"))
                            delay = d;
                    }
                    else
                    {
                        Error("HM0002", Here, "`delay` is followed by a length of the song, one unit after the one before: delay 1/8.");
                    }
                    break;
                case "still":
                    if (Once(token, "an effect"))
                        still = true;
                    break;
                case "upper" or "full" or "face":
                    Error("HM0002", token.Span, $"`{token.Text}` says how much of someone the beam takes: on zundamon {token.Text}.");
                    break;
                default:
                    if (group.Value == "floor" && FloorPatterns.Contains(token.Text))
                    {
                        if (Once(token, "a pattern"))
                            pattern = new Located<string>(token.Text, token.Span);
                    }
                    else if (EffectKinds.Contains(token.Text))
                    {
                        if (ParseNoteLength() is { } period)
                        {
                            if (Once(token, "an effect"))
                                effect = new LightEffectSyntax(TextSpan.FromBounds(token.Span.Start, period.Span.End), new Located<string>(token.Text, token.Span), period);
                        }
                        else
                        {
                            Error("HM0002", Here, $"`{token.Text}` is followed by how often, a length of the song: {token.Text} {(token.Text == "sweep" ? "1bar" : token.Text == "pulse" ? "beat" : "1/8")}.");
                        }
                    }
                    else
                    {
                        Error("HM0006", token.Span, $"'{token.Text}' is not part of a change of a cue. A change takes a level (80%, off), a colour ({string.Join(", ", LightColours.Named.Keys.Take(15))}, #rrggbb), `on` someone (and upper, full or face), `at X Z`, `pan`, `tilt`, `zoom`, an effect (sweep, chase, pulse, strobe and how often) or `still`, `fade 2s` and `delay 1/8`. Separate the changes of groups with `;`.");
                    }
                    break;
            }
        }
        return new LightChangeSyntax(TextSpan.FromBounds(first.Span.Start, LastEnd), group, unit, level, colour, aim, pan, tilt, zoom, effect, still, fade, delay) { Pattern = pattern };
    }

    /// <summary>`alice bob.face`, up to a word <paramref name="stop"/> says is not a name.</summary>
    private List<LookTarget> ParseTargetsUntil(Func<string, bool> stop)
    {
        var targets = new List<LookTarget>();
        while (Current.Kind == TokenKind.Word && !stop(Current.Text))
        {
            var name = new Located<string>(Current.Text, Current.Span);
            _at++;
            Located<string>? part = null;
            if (Current.Kind == TokenKind.Dot && Next.Kind == TokenKind.Word)
            {
                part = new Located<string>(Next.Text, Next.Span);
                _at += 2;
            }
            targets.Add(new LookTarget(TextSpan.FromBounds(name.Span.Start, part?.Span.End ?? name.Span.End), name, part));
        }
        return targets;
    }

    /// <summary>`beat`, `bar`, `1bar`, `2bars`, `2beats`, `1/8`.</summary>
    private NoteLength? ParseNoteLength()
    {
        var token = Current;
        if (token.Kind == TokenKind.Word && token.Text is "beat" or "bar")
        {
            _at++;
            return token.Text == "beat" ? new NoteLength(token.Span, 1, null, "beat") : new NoteLength(token.Span, null, 1, "bar");
        }
        if (token.Kind != TokenKind.Number)
            return null;
        _at++;
        if (Current.Kind == TokenKind.Word && Current.Text is "bar" or "bars" or "beat" or "beats" && Current.Span.Start == token.Span.End)
        {
            var unit = Current;
            _at++;
            var span = TextSpan.FromBounds(token.Span.Start, unit.Span.End);
            return unit.Text.StartsWith("bar")
                ? new NoteLength(span, null, (int)Math.Max(1, Math.Round(token.Value)), token.Text + unit.Text)
                : new NoteLength(span, token.Value, null, token.Text + unit.Text);
        }
        if (Current.Kind == TokenKind.Slash && Next.Kind == TokenKind.Number && Next.Value > 0)
        {
            double beats = 4 * token.Value / Next.Value;   // a beat is a quarter note
            var span = TextSpan.FromBounds(token.Span.Start, Next.Span.End);
            string text = $"{token.Text}/{Next.Text}";
            _at += 2;
            return new NoteLength(span, beats, null, text);
        }
        _at--;
        return null;
    }
}
