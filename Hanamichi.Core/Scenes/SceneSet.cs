using Hanamichi.Core.Cameras;
using Hanamichi.Core.Dances;
using Hanamichi.Core.Syntax;

namespace Hanamichi.Core.Scenes;

/// <summary>
/// A box turned about the upright: its middle, its half sizes along its own across (x), up (y) and front (z), and the way
/// its front faces, in degrees round from +z toward +x (as `facing` counts: 90 is stage left). What every set piece and
/// prop is made of, for hitting, hiding and drawing (DESIGN.md 6.3).
/// </summary>
public readonly record struct Box(Vec3 Centre, double HalfX, double HalfY, double HalfZ, double Yaw)
{
    /// <summary>Its front, on the floor.</summary>
    public Vec3 Front => Scene.Heading(Yaw);

    /// <summary>Its across: its own +x, a right angle round from its front (+x when it faces +z).</summary>
    public Vec3 Across => new(Math.Cos(Yaw * Math.PI / 180), 0, -Math.Sin(Yaw * Math.PI / 180));

    public Vec3 ToWorld(double x, double y, double z) => Centre + Across * x + Vec3.Up * y + Front * z;

    private (double X, double Y, double Z) ToLocal(Vec3 p)
    {
        var d = p - Centre;
        return (d.Dot(Across), d.Y, d.Dot(Front));
    }

    /// <summary>Whether a point is inside, with <paramref name="room"/> more on every side.</summary>
    public bool Contains(Vec3 p, double room = 0)
    {
        var (x, y, z) = ToLocal(p);
        return Math.Abs(x) <= HalfX + room && Math.Abs(y) <= HalfY + room && Math.Abs(z) <= HalfZ + room;
    }

    /// <summary>Whether the segment from <paramref name="p"/> to <paramref name="q"/> passes through (the slab test, in its own axes).</summary>
    public bool Hits(Vec3 p, Vec3 q, double room = 0)
    {
        var a = ToLocal(p);
        var b = ToLocal(q);
        double t0 = 0, t1 = 1;
        bool Slab(double from, double to, double half)
        {
            half += room;
            double d = to - from;
            if (Math.Abs(d) < 1e-12)
                return Math.Abs(from) <= half;
            double u = (-half - from) / d, v = (half - from) / d;
            if (u > v)
                (u, v) = (v, u);
            t0 = Math.Max(t0, u);
            t1 = Math.Min(t1, v);
            return t0 <= t1;
        }
        return Slab(a.X, b.X, HalfX) && Slab(a.Y, b.Y, HalfY) && Slab(a.Z, b.Z, HalfZ);
    }

    /// <summary>The eight corners.</summary>
    public IEnumerable<Vec3> Corners()
    {
        foreach (int sx in new[] { -1, 1 })
            foreach (int sy in new[] { -1, 1 })
                foreach (int sz in new[] { -1, 1 })
                    yield return ToWorld(sx * HalfX, sy * HalfY, sz * HalfZ);
    }

    /// <summary>The six faces, each as four corners in turn, with its outward normal.</summary>
    public IEnumerable<(Vec3[] Corners, Vec3 Normal)> Faces()
    {
        var self = this;
        Vec3 C(int x, int y, int z) => self.ToWorld(x * self.HalfX, y * self.HalfY, z * self.HalfZ);
        yield return ([C(1, -1, -1), C(1, 1, -1), C(1, 1, 1), C(1, -1, 1)], Across);
        yield return ([C(-1, -1, -1), C(-1, -1, 1), C(-1, 1, 1), C(-1, 1, -1)], -Across);
        yield return ([C(-1, 1, -1), C(-1, 1, 1), C(1, 1, 1), C(1, 1, -1)], Vec3.Up);
        yield return ([C(-1, -1, -1), C(1, -1, -1), C(1, -1, 1), C(-1, -1, 1)], -Vec3.Up);
        yield return ([C(-1, -1, 1), C(1, -1, 1), C(1, 1, 1), C(-1, 1, 1)], Front);
        yield return ([C(-1, -1, -1), C(-1, 1, -1), C(1, 1, -1), C(1, -1, -1)], -Front);
    }
}

/// <summary>A window or a door in a wall: where along the wall its middle is, its width, its height and where it begins (the sill; 0 for a door).</summary>
public sealed record Opening(bool Door, WallSide Wall, double At, double Width, double Height, double Sill);

/// <summary>
/// `room W×D height H` (DESIGN.md 6.3): the floor from −W/2 to W/2 across (x) and −D/2 to D/2 deep (z), walls on the sides
/// not `open`, with their windows and doors. The camera is solved inside the walls.
/// </summary>
public sealed record Room(double Width, double Depth, double Height, IReadOnlySet<WallSide> Open, IReadOnlyList<Opening> Openings)
{
    /// <summary>Nearest a camera may be to a wall or the ceiling, in metres.</summary>
    public const double WallRoom = 0.15;

    public bool HasWall(WallSide wall) => !Open.Contains(wall);

    /// <summary>Whether a point is inside the walls that are there (and under the ceiling), <paramref name="room"/> in from each.</summary>
    public bool Inside(Vec3 p, double room = WallRoom)
    {
        if (HasWall(WallSide.North) && p.Z < -Depth / 2 + room)
            return false;
        if (HasWall(WallSide.South) && p.Z > Depth / 2 - room)
            return false;
        if (HasWall(WallSide.West) && p.X < -Width / 2 + room)
            return false;
        if (HasWall(WallSide.East) && p.X > Width / 2 - room)
            return false;
        // A ceiling only over a room that is closed on all four sides; an open set is lit from above.
        return Open.Count > 0 || p.Y <= Height - room;
    }

    /// <summary>The two ends of a wall on the floor, going round the room with the inside on the left (seen from above, +z down).</summary>
    public (Vec3 From, Vec3 To) Ends(WallSide wall)
    {
        double w = Width / 2, d = Depth / 2;
        return wall switch
        {
            WallSide.North => (new Vec3(-w, 0, -d), new Vec3(w, 0, -d)),
            WallSide.East => (new Vec3(w, 0, -d), new Vec3(w, 0, d)),
            WallSide.South => (new Vec3(w, 0, d), new Vec3(-w, 0, d)),
            _ => (new Vec3(-w, 0, d), new Vec3(-w, 0, -d)),
        };
    }

    /// <summary>A point on a wall: <paramref name="along"/> as `at` counts it (x on north and south, z on east and west), at a height.</summary>
    public Vec3 OnWall(WallSide wall, double along, double y) => wall switch
    {
        WallSide.North => new Vec3(along, y, -Depth / 2),
        WallSide.South => new Vec3(along, y, Depth / 2),
        WallSide.East => new Vec3(Width / 2, y, along),
        _ => new Vec3(-Width / 2, y, along),
    };

    /// <summary>The length of a wall.</summary>
    public double Length(WallSide wall) => wall is WallSide.North or WallSide.South ? Width : Depth;

    /// <summary>
    /// A wall as rectangles of solid wall, the openings cut out: each as (from, to) along it as `at` counts, and from one
    /// height to another. What the sheet and the preview draw.
    /// </summary>
    public IEnumerable<(double From, double To, double Bottom, double Top)> Panels(WallSide wall)
    {
        double half = Length(wall) / 2;
        var cuts = Openings.Where(o => o.Wall == wall).OrderBy(o => o.At).ToList();
        double at = -half;
        foreach (var o in cuts)
        {
            double a = Math.Max(-half, o.At - o.Width / 2), b = Math.Min(half, o.At + o.Width / 2);
            if (a > at)
                yield return (at, a, 0, Height);
            if (o.Sill > 0)
                yield return (a, b, 0, Math.Min(Height, o.Sill));
            if (o.Sill + o.Height < Height)
                yield return (a, b, Math.Min(Height, o.Sill + o.Height), Height);
            at = Math.Max(at, b);
        }
        if (at < half)
            yield return (at, half, 0, Height);
    }
}

/// <summary>A built-in set piece (DESIGN.md 6.2, point 2): its name, kind, the boxes it is made of, and the height of its top (what `on` stands things on).</summary>
public sealed record Shape(string Name, string Kind, Vec3 Position, double Yaw, double Width, double Depth, double Height, double Top, IReadOnlyList<Box> Boxes, TextSpan Span)
{
    /// <summary>The box round the whole piece.</summary>
    public Box Bounds => new(Position + Vec3.Up * (Height / 2), Width / 2, Height / 2, Depth / 2, Yaw);
}

/// <summary>Where a prop is from a second on (DESIGN.md 6.3).</summary>
public abstract record Placement(double From, TextSpan Span);

/// <summary>On the floor at (x, z), or <see cref="Up"/> metres above it.</summary>
public sealed record FloorPlacement(double From, TextSpan Span, double X, double Z, double Up) : Placement(From, Span);

/// <summary>On the top of a set piece, in its middle.</summary>
public sealed record OnPlacement(double From, TextSpan Span, Shape Shape) : Placement(From, Span);

/// <summary>In someone's hand, moving with it: pinched by its edge in a hand (<see cref="Hand"/>), its middle at any other joint.</summary>
public sealed record HeldPlacement(double From, TextSpan Span, string Figure, string Joint, int JointIndex) : Placement(From, Span);

/// <summary>
/// A prop (`prop letter "letter.glb"`): the box round its model (read from the glb, scaled to `height` when written),
/// and where it is over time. <see cref="Offset"/> is the box's middle from the model's origin, in its own axes;
/// <see cref="Scale"/> what the model is scaled by.
/// </summary>
public sealed record Prop(string Name, string? File, string? FullPath, double Width, double Height, double Depth, Vec3 Offset, double Scale, double Yaw,
    IReadOnlyList<Placement> Placements, TextSpan Span)
{
    /// <summary>Where it is at a second: the last placement begun.</summary>
    public Placement PlacementAt(double seconds)
    {
        var found = Placements[0];
        foreach (var p in Placements)
            if (p.From <= seconds + 1e-9)
                found = p;
        return found;
    }
}

/// <summary>`backdrop "dusk.png" turn 90`: a 360° picture round the set, far away (the preview and the MP4 show it; the sheet does not).</summary>
public sealed record Backdrop(string File, string FullPath, double Turn, TextSpan Span);

/// <summary>
/// The set of a scene (M3): the room, the set pieces, the props and the backdrop. Things are named, as dancers are, and a
/// shot may look at them (`look letter`).
/// </summary>
public sealed class Scene
{
    public Scene(Room? room, IReadOnlyList<Shape> shapes, IReadOnlyList<Prop> props, Backdrop? backdrop, Stages.StageDeck? deck = null)
    {
        Room = room;
        Shapes = shapes;
        Props = props;
        Backdrop = backdrop;
        Deck = deck;
    }

    /// <summary>The stage the scene is on (M5), or null: off it, the floor is the audience's, lower.</summary>
    public Stages.StageDeck? Deck { get; }

    /// <summary>How high the floor is under a point: 0 (the dancers' floor), or the audience's off a stage.</summary>
    public double FloorAt(Vec3 p) => Deck is { } deck && !deck.OnStage(p) ? -deck.Up : 0;

    public static readonly Scene Empty = new(null, [], [], null);

    public Room? Room { get; }
    public IReadOnlyList<Shape> Shapes { get; }
    public IReadOnlyList<Prop> Props { get; }
    public Backdrop? Backdrop { get; }

    public bool IsEmpty => Room is null && Shapes.Count == 0 && Props.Count == 0 && Backdrop is null;

    /// <summary>The direction on the floor of a heading in degrees round from +z toward +x (`facing`'s count).</summary>
    public static Vec3 Heading(double degrees) => new(Math.Sin(degrees * Math.PI / 180), 0, Math.Cos(degrees * Math.PI / 180));

    /// <summary>The heading in degrees of a direction on the floor (the inverse of <see cref="Heading"/>).</summary>
    public static double Degrees(Vec3 direction) => Math.Atan2(direction.X, direction.Z) * 180 / Math.PI;

    public bool HasThing(string name) => Shapes.Any(s => s.Name == name) || Props.Any(p => p.Name == name);

    public IEnumerable<string> ThingNames => Shapes.Select(s => s.Name).Concat(Props.Select(p => p.Name));

    /// <summary>The box of a prop at a frame of the dance (its hand moves it when held).</summary>
    public Box PropBox(Prop prop, Dance? dance, int frame)
    {
        double seconds = dance is null ? 0 : frame / dance.Fps;
        var placement = prop.PlacementAt(seconds);
        double hx = prop.Width / 2, hy = prop.Height / 2, hz = prop.Depth / 2;
        Vec3 centre;
        double yaw = prop.Yaw;
        switch (placement)
        {
            case FloorPlacement f:
                centre = new Vec3(f.X, f.Up + hy, f.Z);
                break;
            case OnPlacement o:
                centre = o.Shape.Position + Vec3.Up * (o.Shape.Top + hy);
                yaw += o.Shape.Yaw;
                break;
            case HeldPlacement h when dance?.Figures.FirstOrDefault(x => x.Name == h.Figure) is { } figure && h.JointIndex >= 0:
                if (Hand.Of(dance, figure, h.JointIndex, frame) is { } hand)
                {
                    // In a hand: pinched by its edge, lying along the forearm (DESIGN.md 7.6).
                    yaw = hand.HeldYaw() + prop.Yaw;
                    centre = hand.HeldCentre(hx, hy, hz, yaw);
                }
                else
                {
                    centre = figure.Joint(frame, h.JointIndex);
                }
                break;
            default:
                centre = new Vec3(0, hy, 0);
                break;
        }
        return new Box(centre, hx, hy, hz, yaw);
    }

    /// <summary>Every box of the set at a frame (the set pieces' and the props'), with whose it is.</summary>
    public IEnumerable<(string Name, Box Box)> Boxes(Dance? dance, int frame)
    {
        foreach (var shape in Shapes)
            foreach (var box in shape.Boxes)
                yield return (shape.Name, box);
        foreach (var prop in Props)
            yield return (prop.Name, PropBox(prop, dance, frame));
    }

    /// <summary>The boxes of a thing at a frame: a set piece's, or a prop's one.</summary>
    public IReadOnlyList<Box> BoxesOf(string name, Dance? dance, int frame)
    {
        if (Shapes.FirstOrDefault(s => s.Name == name) is { } shape)
            return [shape.Bounds];
        if (Props.FirstOrDefault(p => p.Name == name) is { } prop)
            return [PropBox(prop, dance, frame)];
        return [];
    }

    /// <summary>Which way a thing faces at a frame: a held prop, its holder's way; anything else its own front.</summary>
    public Vec3 FrontOf(string name, Dance? dance, int frame, Func<string, int, Vec3?> facingOf)
    {
        if (Shapes.FirstOrDefault(s => s.Name == name) is { } shape)
            return Heading(shape.Yaw);
        if (Props.FirstOrDefault(p => p.Name == name) is { } prop)
        {
            if (prop.PlacementAt(dance is null ? 0 : frame / dance.Fps) is HeldPlacement h && facingOf(h.Figure, frame) is { } facing)
                return facing;
            if (prop.PlacementAt(dance is null ? 0 : frame / dance.Fps) is OnPlacement o)
                return Heading(o.Shape.Yaw + prop.Yaw);
            return Heading(prop.Yaw);
        }
        return new Vec3(0, 0, 1);
    }

    /// <summary>
    /// Where a camera may not stand: outside the walls (or within <see cref="Room.WallRoom"/> of one) or inside a set
    /// piece. Props are small and move; they are left out. Null when it may stand there; else what is in the way.
    /// </summary>
    public string? Blocked(Vec3 p)
    {
        if (Room is { } room && !room.Inside(p))
            return "outside the walls";
        foreach (var shape in Shapes)
            foreach (var box in shape.Boxes)
                if (box.Contains(p, 0.05))
                    return $"inside the {shape.Name}";
        return null;
    }
}
