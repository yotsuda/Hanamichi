namespace Hanamichi.Core.Syntax;

/// <summary>
/// `stage 8x5 [up 0.6] [height 6]` (M5, DESIGN.md 8): the stage's floor, width (x) by depth (z) about the origin, which is
/// the floor the dancers stand on; the audience's floor is <see cref="Up"/> below it; the back wall is <see cref="Height"/> high.
/// </summary>
public sealed record StageSyntax(TextSpan Span, double Width, double Depth, double? Up, double? Height);

/// <summary>A colour as written: a name (`magenta`, `warm`) or `#rrggbb`.</summary>
public sealed record ColourSyntax(TextSpan Span, string Text);

/// <summary>
/// `floor gloss black pattern stars`: how the stage's floor looks, its finish (`gloss`, `matte`), its colour, and the LED
/// pattern in it (`stars`, `rings`, `tiles`), which glows with the screen's cues.
/// </summary>
public sealed record FloorSyntax(TextSpan Span, Located<string>? Finish, ColourSyntax? Colour, Located<string>? Pattern);

/// <summary>`starcloth [white]`: the back wall round the screen as a black drape full of twinkling LEDs, their colour.</summary>
public sealed record StarclothSyntax(TextSpan Span, ColourSyntax? Colour);

/// <summary>`screen back "sky.png"` or `screen back #102040`: the back wall as an LED screen, showing a picture or a colour.</summary>
public sealed record ScreenSyntax(TextSpan Span, Located<string>? File, ColourSyntax? Colour);

/// <summary>`haze 30%`: how thick the haze is that shows the beams.</summary>
public sealed record HazeSyntax(TextSpan Span, double Percent);

/// <summary>`truss front at 0 3.5 up 6 [width 9]`: a bar the fixtures hang from, across the stage (along x).</summary>
public sealed record TrussSyntax(TextSpan Span, Located<string> Name, double X, double Z, double Up, double? Width);

/// <summary>
/// `fixture wash x4 wash on front` or `fixture pin followspot at 0 10 up 4`: a group of fixtures of one kind, its name, how
/// many, and where: spread evenly along a truss, or (one) at a place.
/// </summary>
public sealed record FixtureSyntax(TextSpan Span, Located<string> Name, int Count, TextSpan? CountSpan, Located<string> Kind, Located<string>? On,
    (double X, double Z, double Up)? At);

/// <summary>
/// A length of time in the song for an effect: `beat`, `bar`, `2bars`, `1/8` (an eighth note; beats are quarter notes).
/// <see cref="Beats"/> is set for notes and beats, <see cref="Bars"/> for bars (the meter says how many beats).
/// </summary>
public sealed record NoteLength(TextSpan Span, double? Beats, int? Bars, string Text);

/// <summary>`sweep 1bar`, `chase 1/8`, `pulse beat`, `strobe 1/16`: what a group does on the song's beat.</summary>
public sealed record LightEffectSyntax(TextSpan Span, Located<string> Kind, NoteLength Period);

/// <summary>`on zundamon upper`, `on zundamon zunko`, `on zundamon.face`, `at 0 1`: where a group points.</summary>
public sealed record AimSyntax(TextSpan Span, IReadOnlyList<LookTarget> People, Located<string>? Size, double? X, double? Z);

/// <summary>
/// One change of a cue: a group (`wash`), one of it (`beam.3`), `all`, `screen`, `floor` or `blackout`, and what changes: its level
/// (`80%`, `off`), colour, aim, pan, tilt, zoom, an effect or `still`, its fade and the delay from one unit to the next.
/// </summary>
public sealed record LightChangeSyntax(TextSpan Span, Located<string> Group, int? Unit, double? Level, ColourSyntax? Colour, AimSyntax? Aim,
    double? Pan, double? Tilt, double? Zoom, LightEffectSyntax? Effect, bool Still, double? Fade, NoteLength? Delay)
{
    /// <summary>`floor hearts`: the floor's LED pattern from this cue on (only with the group `floor`).</summary>
    public Located<string>? Pattern { get; init; }
}

/// <summary>`cue 2 Chorus wash 80% white; beam magenta sweep 1bar`: from that moment, the changes; the rest stays as it was.</summary>
public sealed record CueSyntax(TextSpan Span, Located<int> Number, ShotTime? Time, IReadOnlyList<LightChangeSyntax> Changes);

/// <summary>Everything a file says of its stage and lights (M5), in source order. Risers and stairs are set pieces (<see cref="SceneSyntax.Things"/>).</summary>
public sealed record StageSceneSyntax(
    IReadOnlyList<StageSyntax> Stages,
    IReadOnlyList<FloorSyntax> Floors,
    IReadOnlyList<ScreenSyntax> Screens,
    IReadOnlyList<HazeSyntax> Hazes,
    IReadOnlyList<StarclothSyntax> Starcloths,
    IReadOnlyList<TrussSyntax> Trusses,
    IReadOnlyList<FixtureSyntax> Fixtures,
    IReadOnlyList<CueSyntax> Cues)
{
    public static readonly StageSceneSyntax Empty = new([], [], [], [], [], [], [], []);

    public bool IsEmpty => Stages.Count == 0 && Floors.Count == 0 && Screens.Count == 0 && Hazes.Count == 0 && Starcloths.Count == 0 && Trusses.Count == 0 && Fixtures.Count == 0 && Cues.Count == 0;
}
