using System.Globalization;
using Hanamichi.Core.Cameras;
using Hanamichi.Core.Dances;
using Hanamichi.Core.Semantics;
using Hanamichi.Core.Syntax;

namespace Hanamichi.Core.Scenes;

/// <summary>A `say` line, bound: who speaks, the words, and from when to when, in seconds.</summary>
public sealed record BoundSay(string Name, string Text, double Start, double End, TextSpan Span)
{
    public double Length => End - Start;
}

/// <summary>
/// Gives the set and the dialogue their meaning (DESIGN.md 6.3): the room and its openings, the set pieces, the props and
/// where they are over time, the backdrop, and the lines spoken. What does not add up is said (HM1xxx, HM3010).
/// </summary>
public static class SceneBinder
{
    private static string N(double value) => Math.Round(value, 2).ToString(CultureInfo.InvariantCulture);

    /// <summary>Reading speed: more characters a second than this (Japanese, and English) is fast to read (HM3010).</summary>
    public const double JapanesePerSecond = 8, EnglishPerSecond = 15;

    /// <summary>
    /// The room, the set pieces and the backdrop: what does not depend on the cast. On a stage (M5, <paramref name="deck"/>)
    /// the room is the stage's (its back wall only), and stairs go down from it.
    /// </summary>
    public static (Room? Room, List<Shape> Shapes, Backdrop? Backdrop) BindSet(SceneSyntax scene, string? folder, Action<string, DiagnosticSeverity, TextSpan, string> say,
        Stages.StageDeck? deck = null)
    {
        Room? room = null;
        foreach (var extra in scene.Rooms.Skip(1))
            say("HM1003", DiagnosticSeverity.Error, extra.Span, "The scene already has a room: one room a file.");
        if (deck is not null)
        {
            room = deck.AsRoom();
        }
        else if (scene.Rooms.Count > 0)
        {
            var r = scene.Rooms[0];
            if (r.Width <= 0 || r.Depth <= 0 || r.Height is <= 0)
            {
                say("HM1012", DiagnosticSeverity.Error, r.Span, "A room is more than 0 m wide, deep and high: room 5x4 height 2.4.");
            }
            else
            {
                var open = new HashSet<WallSide>(scene.Opens.Select(o => o.Wall.Value));
                var openings = new List<Opening>();
                double height = r.Height ?? 2.4;
                foreach (var o in scene.Openings)
                {
                    string what = o.Door ? "door" : "window";
                    double width = o.Width ?? (o.Door ? 0.9 : 1.2), tall = o.Height ?? (o.Door ? 2.0 : 1.2), sill = o.Door ? 0 : o.Sill ?? 0.9;
                    double length = o.Wall.Value is WallSide.North or WallSide.South ? r.Width : r.Depth;
                    if (width <= 0 || tall <= 0)
                    {
                        say("HM1012", DiagnosticSeverity.Error, o.Span, $"A {what} is more than 0 m wide and high.");
                        continue;
                    }
                    if (Math.Abs(o.At) + width / 2 > length / 2 + 1e-9)
                    {
                        say("HM1035", DiagnosticSeverity.Error, o.Span, $"The {what} goes past the end of the {Word(o.Wall.Value)} wall, which runs from {N(-length / 2)} to {N(length / 2)} m.");
                        continue;
                    }
                    if (open.Contains(o.Wall.Value))
                        say("HM1035", DiagnosticSeverity.Warning, o.Wall.Span, $"The {Word(o.Wall.Value)} wall is open: there is no wall for the {what}.");
                    if (sill + tall > height + 1e-9)
                        say("HM1035", DiagnosticSeverity.Warning, o.Span, $"The {what} goes up to {N(sill + tall)} m, above the walls ({N(height)} m).");
                    openings.Add(new Opening(o.Door, o.Wall.Value, o.At, width, tall, sill));
                }
                room = new Room(r.Width, r.Depth, height, open, openings);
            }
        }
        else
        {
            foreach (var o in scene.Opens)
                say("HM1034", DiagnosticSeverity.Warning, o.Span, "There is no room: `open` takes a wall away from a room (room 5x4).");
            foreach (var o in scene.Openings)
                say("HM1034", DiagnosticSeverity.Warning, o.Span, $"There is no room for the {(o.Door ? "door" : "window")}: write one (room 5x4).");
        }

        var shapes = new List<Shape>();
        var places = new Dictionary<string, Vec3>();
        foreach (var t in scene.Things.Where(t => t.Kind.Value != "prop"))
            places.TryAdd(t.Name?.Value ?? t.Kind.Value, t.Clauses.Place is { X: { } x, Z: { } z } ? new Vec3(x, 0, z) : Vec3.Zero);
        foreach (var c in scene.Casts)
            if (c.Clauses.Place is { X: { } x, Z: { } z })
                places.TryAdd(c.Name.Value, new Vec3(x, 0, z));
        foreach (var t in scene.Things.Where(t => t.Kind.Value != "prop"))
        {
            string kind = t.Kind.Value, name = t.Name?.Value ?? kind;
            if (shapes.Any(s => s.Name == name))
            {
                say("HM1031", DiagnosticSeverity.Error, t.Name?.Span ?? t.Kind.Span, t.Name is null
                    ? $"There is already a {kind}: give each its own name ({kind} {kind}2 at …)."
                    : $"There is already a set piece named '{name}'.");
                continue;
            }
            var c = t.Clauses;
            if (c.Place is { } place && place.X is null)
                say("HM1033", DiagnosticSeverity.Error, place.Span, $"A {kind} stands on the floor: `at X Z`.");
            var at = c.Place is { X: { } px, Z: { } pz } ? new Vec3(px, 0, pz) : Vec3.Zero;
            double yaw = 0;
            if (c.Facing is { } facing)
            {
                if (facing.Degrees is { } d)
                    yaw = d;
                else if (places.TryGetValue(facing.Toward!.Value.Value, out var there) && (there - at).Flat.Length > 1e-6)
                    yaw = Scene.Degrees((there - at).Flat);
                else
                    say("HM1007", DiagnosticSeverity.Error, facing.Toward!.Value.Span, $"There is no one placed (`at`) or no set piece named '{facing.Toward.Value.Value}' to face.");
            }
            if (c.Size is { } size && (size.Width <= 0 || size.Depth <= 0) || c.Height is <= 0)
            {
                say("HM1012", DiagnosticSeverity.Error, t.Span, $"A {kind} is more than 0 m wide, deep and high.");
                continue;
            }
            Shape shape;
            if (kind == "stairs")
            {
                if (deck is null)
                {
                    say("HM1046", DiagnosticSeverity.Error, t.Kind.Span, "Stairs go down from a stage to the audience's floor: write the stage first (stage 8x5 up 0.6).");
                    continue;
                }
                if (deck.Up <= 0)
                {
                    say("HM1046", DiagnosticSeverity.Error, t.Kind.Span, "The stage is on the audience's floor (`up 0`): there is nothing for stairs to go down.");
                    continue;
                }
                if (c.Height is not null)
                    say("HM1022", DiagnosticSeverity.Warning, t.Span, "Stairs go down as far as the stage is high (`up` of the stage): `height` is not used.");
                shape = SetPieces.Stairs(name, at, yaw, c.Size?.Width, c.Size?.Depth, deck.Up, t.Span);
                shapes.Add(shape);
                continue;
            }
            shape = SetPieces.Build(kind, name, at, yaw, c.Size?.Width, c.Size?.Depth, c.Height, t.Span);
            if (room is not null && shape.Bounds.Corners().Any(p => !room.Inside(p with { Y = 0.01 }, -0.01)))
                say("HM1036", DiagnosticSeverity.Warning, t.Span, $"The {name} goes through the walls of the room ({N(-room.Width / 2)} to {N(room.Width / 2)} across, {N(-room.Depth / 2)} to {N(room.Depth / 2)} deep).");
            shapes.Add(shape);
        }

        Backdrop? backdrop = null;
        foreach (var extra in scene.Backdrops.Skip(1))
            say("HM1003", DiagnosticSeverity.Error, extra.Span, "The scene already has a backdrop.");
        if (scene.Backdrops.Count > 0)
        {
            var b = scene.Backdrops[0];
            string full = Path.GetFullPath(Path.Combine(folder ?? Directory.GetCurrentDirectory(), b.File.Value));
            if (!File.Exists(full))
                say("HM1002", DiagnosticSeverity.Warning, b.File.Span, $"There is no file {full}: the preview shows no backdrop.");
            backdrop = new Backdrop(b.File.Value, full, b.Turn, b.Span);
        }
        return (room, shapes, backdrop);
    }

    private static string Word(WallSide wall) => wall.ToString().ToLowerInvariant();

    /// <summary>The props and where they are over time (a `put` moves one from its second on).</summary>
    public static List<Prop> BindProps(SceneSyntax scene, IReadOnlyList<Shape> shapes, Dance? dance, string? folder, Action<string, DiagnosticSeverity, TextSpan, string> say)
    {
        var props = new List<Prop>();
        var people = dance?.Figures.Select(f => f.Name).ToHashSet() ?? [];
        Placement? Place(PlaceSyntax place, double from, TextSpan span)
        {
            if (place.On is { } on)
            {
                if (shapes.FirstOrDefault(s => s.Name == on.Value) is { } shape)
                    return new OnPlacement(from, span, shape);
                say("HM1007", DiagnosticSeverity.Error, on.Span, $"There is no set piece named '{on.Value}'." + (shapes.Count > 0 ? $" The set: {string.Join(", ", shapes.Select(s => s.Name))}." : ""));
                return null;
            }
            if (place.Holder is { } holder)
            {
                if (!people.Contains(holder.Value))
                {
                    say("HM1007", DiagnosticSeverity.Error, holder.Span, $"There is no one named '{holder.Value}' to hold it." + (people.Count > 0 ? $" The people: {string.Join(", ", people)}." : ""));
                    return null;
                }
                string joint = place.Joint!.Value.Value;
                int index = dance!.JointIndex(joint);
                if (index < 0)
                {
                    say("HM1008", DiagnosticSeverity.Error, place.Joint.Value.Span, $"'{joint}' is not a joint: held {holder.Value}.rightHand (or leftHand, or any joint: {string.Join(", ", dance.Joints)}).");
                    return null;
                }
                return new HeldPlacement(from, span, holder.Value, joint, index);
            }
            if (place.X is { } x && place.Z is { } z)
                return new FloorPlacement(from, span, x, z, place.Up ?? 0);
            say("HM1037", DiagnosticSeverity.Error, place.Span, "Say where: `at X Z`, `on a set piece` or `held someone.rightHand`.");
            return null;
        }

        foreach (var t in scene.Things.Where(t => t.Kind.Value == "prop"))
        {
            string name = t.Name!.Value.Value;
            if (props.Any(p => p.Name == name) || shapes.Any(s => s.Name == name) || people.Contains(name))
            {
                say("HM1031", DiagnosticSeverity.Error, t.Name.Value.Span, $"'{name}' is already the name of someone or something in the scene.");
                continue;
            }
            var c = t.Clauses;
            if (c.Place is null)
            {
                say("HM1037", DiagnosticSeverity.Error, t.Name.Value.Span, $"Say where the {name} is: prop {name} … at X Z (or on table, or held someone.rightHand).");
                continue;
            }
            var placement = Place(c.Place, 0, c.Place.Span);
            if (placement is null)
                continue;
            double width = 0.2, height = 0.2, depth = 0.2, scale = 1;
            var offset = new Vec3(0, 0.1, 0);
            string? full = null;
            if (c.File is { } file)
            {
                full = Path.GetFullPath(Path.Combine(folder ?? Directory.GetCurrentDirectory(), file.Value));
                if (!File.Exists(full))
                {
                    say("HM1002", DiagnosticSeverity.Warning, file.Span, $"There is no file {full}: the {name} is a grey box of 0.2 m.");
                }
                else if (GltfBounds.Read(full, out string? problem) is { } bounds)
                {
                    var extent = bounds.Max - bounds.Min;
                    scale = c.Height is { } h && extent.Y > 1e-9 ? h / extent.Y : 1;
                    (width, height, depth) = (extent.X * scale, extent.Y * scale, extent.Z * scale);
                    offset = (bounds.Min + bounds.Max) * (0.5 * scale);
                }
                else
                {
                    say("HM1002", DiagnosticSeverity.Warning, file.Span, $"{file.Value} could not be read ({problem}): the {name} is a grey box of 0.2 m.");
                }
                if (c.Size is not null)
                    say("HM1022", DiagnosticSeverity.Warning, t.Span, "A prop with a model has the model's size: `height` scales it; `size` is not used.");
            }
            else
            {
                if (c.Size is { } size)
                    (width, depth) = (size.Width, size.Depth);
                if (c.Height is { } h)
                    height = h;
                offset = new Vec3(0, height / 2, 0);
            }
            if (width <= 0 || height <= 0 || depth <= 0)
            {
                say("HM1012", DiagnosticSeverity.Error, t.Span, $"The {name} is more than 0 m wide, deep and high.");
                continue;
            }
            double yaw = c.Facing?.Degrees ?? 0;
            if (c.Facing is { Degrees: null } toward)
                say("HM1022", DiagnosticSeverity.Warning, toward.Span, "A prop turns by a way (facing front, facing left 30), not toward someone.");
            var placements = new List<Placement> { placement };
            foreach (var put in scene.Puts.Where(p => p.Name.Value == name))
            {
                if (put.Time.Value < 0)
                {
                    say("HM1012", DiagnosticSeverity.Error, put.Time.Span, "A put happens at a second from 0.");
                    continue;
                }
                if (Place(put.Place, put.Time.Value, put.Span) is { } later)
                    placements.Add(later);
            }
            placements.Sort((a, b) => a.From.CompareTo(b.From));
            props.Add(new Prop(name, c.File?.Value, full, width, height, depth, offset, scale, yaw, placements, t.Span));
        }
        foreach (var put in scene.Puts)
            if (!props.Any(p => p.Name == put.Name.Value))
                say("HM1007", DiagnosticSeverity.Error, put.Name.Span, $"There is no prop named '{put.Name.Value}' to put." + (props.Count > 0 ? $" The props: {string.Join(", ", props.Select(p => p.Name))}." : ""));
        return props;
    }

    /// <summary>Whether a text is read as Japanese (any kana or kanji): read by characters, slower.</summary>
    public static bool IsJapanese(string text) => text.Any(ch => ch is >= '぀' and <= 'ヿ' or >= '一' and <= '鿿' or >= '＀' and <= '￯');

    /// <summary>The characters that take reading: Japanese without its spaces and punctuation; English as written.</summary>
    public static int Reading(string text) => IsJapanese(text)
        ? text.Count(ch => !char.IsWhiteSpace(ch) && !char.IsPunctuation(ch))
        : text.Trim().Length;

    /// <summary>The lines spoken: when, by whom, and whether they can be read in their time (HM3010) or overlap the same speaker's (HM1026).</summary>
    public static List<BoundSay> BindSays(SceneSyntax scene, Dance? dance, IReadOnlyList<BoundShot> shots, Action<string, DiagnosticSeverity, TextSpan, string> say)
    {
        var says = new List<BoundSay>();
        var people = dance?.Figures.Select(f => f.Name).ToHashSet() ?? [];
        double previousEnd = 0;
        foreach (var s in scene.Says)
        {
            if (!people.Contains(s.Name.Value))
            {
                say("HM1007", DiagnosticSeverity.Error, s.Name.Span, $"There is no one named '{s.Name.Value}' to speak." + (people.Count > 0 ? $" The people: {string.Join(", ", people)}." : ""));
                continue;
            }
            double start, end;
            switch (s.Time)
            {
                case SecondsRange range:
                    if (range.To <= range.From)
                    {
                        say("HM1012", DiagnosticSeverity.Error, range.Span, "The line must end after it begins.");
                        continue;
                    }
                    (start, end) = (range.From, range.To);
                    break;
                case SecondsLength length:
                    if (length.Length <= 0)
                    {
                        say("HM1012", DiagnosticSeverity.Error, length.Span, "A line lasts longer than 0 s.");
                        continue;
                    }
                    (start, end) = (previousEnd, previousEnd + length.Length);
                    break;
                default:
                    if (shots.FirstOrDefault(x => x.Number == s.Shot!.Value.Value) is not { } shot)
                    {
                        say("HM1038", DiagnosticSeverity.Error, s.Shot!.Value.Span, $"There is no shot {s.Shot.Value.Value} (that could be timed) to speak the line in.");
                        continue;
                    }
                    (start, end) = (shot.Start, shot.End);
                    break;
            }
            previousEnd = end;
            if (says.FirstOrDefault(o => o.Name == s.Name.Value && o.Start < end - 1e-6 && start < o.End - 1e-6) is { } other)
                say("HM1026", DiagnosticSeverity.Warning, s.Span, $"{s.Name.Value} is still saying \"{Short(other.Text)}\" until {N(other.End)} s: one line at a time.");
            int count = Reading(s.Text.Value);
            bool japanese = IsJapanese(s.Text.Value);
            double most = japanese ? JapanesePerSecond : EnglishPerSecond;
            if (count / (end - start) > most + 1e-9)
                say("HM3010", DiagnosticSeverity.Info, s.Text.Span,
                    $"The line is {count} characters in {N(end - start)} s ({N(count / (end - start))} a second): more than {most} a second is hard to read{(japanese ? " in Japanese" : "")}. Give it {N(count / most)} s, or say less.");
            says.Add(new BoundSay(s.Name.Value, s.Text.Value, start, end, s.Span));
        }
        return says;
    }

    private static string Short(string text) => text.Length <= 16 ? text : text[..15] + "…";
}
