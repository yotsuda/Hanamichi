using Hanamichi.Core.Cameras;
using Hanamichi.Core.Scenes;
using Hanamichi.Core.Syntax;

namespace Hanamichi.Core.Stages;

/// <summary>
/// `stage W×D up U height H` (M5, DESIGN.md 8): the stage's floor from −W/2 to W/2 across and −D/2 to D/2 deep, at y 0 (the
/// dancers' floor), the audience's floor <see cref="Up"/> below it, a back wall <see cref="Height"/> high at −D/2. The
/// sides and the front are open; round it is dark.
/// </summary>
public sealed record StageDeck(double Width, double Depth, double Up, double Height, TextSpan Span)
{
    /// <summary>The stage as a room for the camera solver: only the back wall, no ceiling.</summary>
    public Room AsRoom() => new(Width, Depth, Height, new HashSet<WallSide> { WallSide.South, WallSide.East, WallSide.West }, []);

    /// <summary>Whether a point on the floor is on the stage, <paramref name="margin"/> in from its edges.</summary>
    public bool OnStage(Vec3 p, double margin = 0) =>
        Math.Abs(p.X) <= Width / 2 - margin && Math.Abs(p.Z) <= Depth / 2 - margin;
}

/// <summary>`floor gloss black pattern stars`: its finish, colour and LED pattern (null for none; it glows with the screen's cues).</summary>
public sealed record StageFloor(bool Gloss, Vec3 Colour, string? Pattern);

/// <summary>`screen back "sky.png"` or `screen back blue`: the back wall as an LED screen; the picture (when one) and its colour.</summary>
public sealed record StageScreen(string? File, string? FullPath, Vec3 Colour, TextSpan Span);

/// <summary>`truss front at 0 3.5 up 6 width 9`: a bar along x, its middle and length.</summary>
public sealed record Truss(string Name, Vec3 Middle, double Width, TextSpan Span);

/// <summary>One fixture of a group (`beam.3` is the third of `beam`, counted from stage right, −x).</summary>
public sealed record FixtureUnit(string Group, int Number, string Kind, Vec3 Position)
{
    public string Label => $"{Group}.{Number}";

    /// <summary>Whether it has motors (a moving head, a followspot's operator): it can follow someone and sweep.</summary>
    public bool Moves => Kind is "moving" or "followspot";
}

/// <summary>`fixture beam x6 moving on back`: a group of fixtures of one kind.</summary>
public sealed record FixtureGroup(string Name, string Kind, IReadOnlyList<FixtureUnit> Units, TextSpan Span);

/// <summary>
/// A cue, bound (M5): its number, the seconds it begins (more than one for a section that comes again), and its line.
/// </summary>
public sealed record BoundCue(int Number, IReadOnlyList<double> Starts, CueSyntax Syntax);

/// <summary>
/// The stage of a file (M5): the deck, the floor, the screen, the haze, the trusses, the fixtures and the cues, with what
/// every fixture does at every frame (<see cref="Show"/>).
/// </summary>
public sealed class Stage
{
    public Stage(StageDeck deck, StageFloor floor, StageScreen? screen, double haze, Vec3? starcloth, IReadOnlyList<Truss> trusses, IReadOnlyList<FixtureGroup> groups,
        IReadOnlyList<BoundCue> cues, LightShow show)
    {
        Deck = deck;
        Floor = floor;
        Screen = screen;
        Haze = haze;
        Starcloth = starcloth;
        Trusses = trusses;
        Groups = groups;
        Cues = cues;
        Show = show;
    }

    public StageDeck Deck { get; }
    public StageFloor Floor { get; }
    public StageScreen? Screen { get; }

    /// <summary>The haze, 0 to 1.</summary>
    public double Haze { get; }

    /// <summary>`starcloth`: the colour of its LEDs, or null when the back wall is plain.</summary>
    public Vec3? Starcloth { get; }

    /// <summary>`cue … floor hearts`: the seconds the floor's pattern changes and the pattern from then on, in order of time.</summary>
    public IReadOnlyList<(double Seconds, string Pattern)> FloorChanges { get; init; } = [];

    public IReadOnlyList<Truss> Trusses { get; }
    public IReadOnlyList<FixtureGroup> Groups { get; }
    public IEnumerable<FixtureUnit> Units => Groups.SelectMany(g => g.Units);
    public IReadOnlyList<BoundCue> Cues { get; }
    public LightShow Show { get; }
}
