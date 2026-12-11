using Hanamichi.Core.Cameras;
using Hanamichi.Core.Scenes;
using Hanamichi.Core.Semantics;
using Hanamichi.Core.Syntax;

namespace Hanamichi.Core.Output;

/// <summary>
/// The words a video model is given for a shot (M4, DESIGN.md 7.2, point 3): the camera in film words, who and what
/// the shot looks at (their `describe`), who else is in the picture, who speaks, the shot's own words, the room, and the
/// scene's style. The same `describe` goes into every shot a person is in, so a model is told the same person each time.
/// </summary>
public static class GuidePrompt
{
    /// <summary>
    /// The prompt and its parts: the camera's words, the people seen in the picture (each with how much of it they fill),
    /// and what is not in the picture and should not be drawn (for a model's negative prompt).
    /// </summary>
    public sealed record Words(string Prompt, string Camera, IReadOnlyList<(string Name, double Share)> Seen, IReadOnlyList<string> Avoid);

    public static Words Of(HanamichiCompilation compilation, SolvedCamera camera, GuideRender render, GuideFrame middle)
    {
        var bound = compilation.Bound;
        var looks = bound.Looks;
        var shot = camera.Shot;
        string? overName = camera.Over?.Figure;
        string Who(string name) => looks.Of.TryGetValue(name, out var d) ? d.Text
            : render.Names.Any(n => n.Name == name && n.Kind == GuideKind.Person) ? "a person" : $"the {name}";

        // Who and what is in the picture at the middle frame, by how many pixels they fill.
        var counts = new int[render.Names.Count];
        foreach (int owner in middle.Owner)
            counts[owner]++;
        double total = middle.Owner.Length;
        var seen = render.Names.Select((n, i) => (n.Name, n.Kind, Share: counts[i] / total))
            .Where(s => s.Kind is GuideKind.Person or GuideKind.Prop && s.Share >= 0.003)
            .OrderByDescending(s => s.Share).ToList();

        // The camera.
        var parts = new List<string>();
        parts.Add(shot.Size switch
        {
            ShotSize.Wide => "wide shot",
            ShotSize.Medium => "medium shot",
            ShotSize.Close => "close-up",
            ShotSize.Insert => "insert shot",
            _ => "fixed camera",
        });
        if (shot.At is null)
            parts.Add(shot.Angle switch { ShotAngle.Low => "low angle", ShotAngle.High => "high angle", _ => "eye level" });
        // Who speaks while the shot plays (the words themselves are left out: a model would write them on the picture).
        var speakers = bound.Dialogue.Where(s => s.Start < shot.End - 1e-6 && s.End > shot.Start + 1e-6).Select(s => s.Name).ToHashSet();
        var mentioned = new HashSet<string>();
        // A person's words, said once in a prompt (and "speaking" with them when they speak in this shot).
        string Mention(string name)
        {
            mentioned.Add(name);
            return speakers.Contains(name) ? $"{Who(name)}, speaking" : Who(name);
        }

        // Over a shoulder: the camera words say only that. Who is in the foreground comes after the one the shot looks at
        // (DESIGN.md 7.5): with "over the shoulder of <him>. <Her>, speaking", Wan2.2 5B gave his glasses and shirt to the
        // one facing the camera; the one looked at first and "In the foreground, seen from behind: <him>" last kept them apart.
        if (overName is not null)
            parts.Add("over-the-shoulder shot");
        string movement = Movement(shot);
        string cameraWords = string.Join(", ", parts) + ", " + movement;

        var sentences = new List<string> { Capital(string.Join(", ", parts)) };

        // What the shot looks at.
        var people = shot.Look.Where(t => !t.IsThing).Select(t => t.Figure).Distinct().Where(p => p != overName).ToList();
        var things = shot.Look.Where(t => t.IsThing).Select(t => t.Figure).Distinct().ToList();
        if (things.Count > 0)
        {
            double middleSeconds = (shot.Start + shot.End) / 2;
            foreach (var thing in things)
            {
                string sentence = $"Close on {Who(thing)}";
                // Pinched by its edge (DESIGN.md 7.6): "held in the hand of" alone gave a fist pressed on the letter's face.
                if (bound.Scene.Props.FirstOrDefault(p => p.Name == thing)?.PlacementAt(middleSeconds) is HeldPlacement held && !mentioned.Contains(held.Figure))
                    sentence += held.Joint.EndsWith("Hand", StringComparison.Ordinal)
                        ? $", held by its edge between the thumb and fingertips of {Mention(held.Figure)}"
                        : $", held by {Mention(held.Figure)}";
                sentences.Add(sentence);
            }
        }
        people = people.Where(p => !mentioned.Contains(p)).ToList();
        if (people.Count > 0)
        {
            var parted = shot.Look.Where(t => !t.IsThing && t.Part is not null && t.Figure != overName).ToList();
            string subject = Join(people.Select(Mention));
            if (parted.Count > 0 && things.Count == 0)
                subject = $"{subject} (framed on the {Join(parted.Select(t => Humane(t.Part!)).Distinct())})";
            int middleFrame = (camera.FirstFrame + camera.LastFrame) / 2;
            if (people.Count == 2 && FaceEachOther(bound.Dance, people[0], people[1], middleFrame))
                // Seen side on (DESIGN.md 7.6): "facing each other" alone, Wan2.2 turned both faces to the camera.
                subject += SideOn(bound.Dance!, people[0], people[1], middleFrame, camera.PoseAt(middleFrame))
                    ? ", facing each other, seen in profile, looking at each other, not at the camera"
                    : ", facing each other";
            // Over the shoulder of someone they face: they face the camera.
            if (people.Count == 1 && overName is { } facer && FaceEachOther(bound.Dance, people[0], facer, middleFrame))
                subject = speakers.Contains(people[0]) ? $"{Who(people[0])}, facing the camera, speaking" : $"{Who(people[0])}, facing the camera";
            sentences.Add(Capital(subject));
        }
        if (overName is { } over && !mentioned.Contains(over))
            sentences.Add($"In the foreground, seen from behind: {Mention(over)}");
        var others = seen.Where(s => s.Kind == GuideKind.Person && !mentioned.Contains(s.Name)).Select(s => Mention(s.Name)).ToList();
        if (others.Count > 0)
            sentences.Add($"Also in the picture: {Join(others)}");
        // Someone speaking who is not in the picture: a voice from outside it.
        foreach (var speaker in speakers.Where(s => !mentioned.Contains(s)))
            sentences.Add($"{Capital(Who(speaker))} speaks from outside the picture");

        if (looks.Shots.TryGetValue(shot.Number, out var own))
            sentences.Add(Capital(own));

        if (looks.Room is { } room)
            sentences.Add("Setting: " + room.Text);
        // What of the room is behind them (DESIGN.md 7.6): a model given a room "with a window" and only the pose put a
        // window between two people facing each other. Out of view, the window goes to the words to avoid.
        var avoid = new List<string>();
        if (bound.Scene.Room is { Open.Count: 0 } walls && walls.Openings.Any(o => !o.Door))
        {
            bool window = counts[0] / total >= 0.01;   // in a closed room, the sky shows only through a window
            int door = render.OwnerOf("door");
            bool doorSeen = door > 0 && counts[door] / total >= 0.01;
            if (window)
                sentences.Add(doorSeen ? "In the background: the window and a door" : "In the background: the window");
            else
            {
                sentences.Add(doorSeen ? "In the background: a plain wall and a door" : "In the background: a plain wall");
                avoid.Add("window");
            }
        }
        var props = seen.Where(s => s.Kind == GuideKind.Prop && !things.Contains(s.Name) && looks.Of.ContainsKey(s.Name)).Select(s => Who(s.Name)).ToList();
        if (props.Count > 0)
            sentences.Add("In view: " + Join(props));
        sentences.Add(Capital(movement));
        if (looks.Style is { } style)
            sentences.Add(Capital(style));

        string prompt = string.Join(". ", sentences.Select(s => s.TrimEnd('.', ' '))) + ".";
        return new Words(prompt, cameraWords, seen.Where(s => s.Kind == GuideKind.Person).Select(s => (s.Name, Math.Round(s.Share, 3))).ToList(), avoid);
    }

    /// <summary>Whether two people face each other at a frame: each one's front (from the shoulders) toward the other, within about 45°.</summary>
    private static bool FaceEachOther(Dances.Dance? dance, string a, string b, int frame)
    {
        if (dance is null)
            return false;
        int ls = dance.JointIndex("leftShoulder"), rs = dance.JointIndex("rightShoulder");
        var fa = dance.Figures.FirstOrDefault(f => f.Name == a);
        var fb = dance.Figures.FirstOrDefault(f => f.Name == b);
        if (ls < 0 || rs < 0 || fa is null || fb is null)
            return false;
        Vec3 Front(Dances.DanceFigure f) => Vec3.Up.Cross(f.Joint(frame, rs) - f.Joint(frame, ls)).Flat.Normalized();
        Vec3 Middle(Dances.DanceFigure f) => ((f.Joint(frame, ls) + f.Joint(frame, rs)) * 0.5).Flat;
        var ab = (Middle(fb) - Middle(fa)).Normalized();
        return Front(fa).Dot(ab) > 0.7 && Front(fb).Dot(-ab) > 0.7;
    }

    /// <summary>Whether the camera sees two people from the side: the line between them runs across the picture (within about 45°).</summary>
    private static bool SideOn(Dances.Dance dance, string a, string b, int frame, CameraPose pose)
    {
        int ls = dance.JointIndex("leftShoulder"), rs = dance.JointIndex("rightShoulder");
        var fa = dance.Figures.First(f => f.Name == a);
        var fb = dance.Figures.First(f => f.Name == b);
        var mid = (fa.Joint(frame, ls) + fa.Joint(frame, rs) - fb.Joint(frame, ls) - fb.Joint(frame, rs)).Flat.Normalized();
        return Math.Abs(mid.Dot(pose.Forward.Flat.Normalized())) < 0.7;
    }

    /// <summary>The camera's movement in film words; who it follows or circles is "the subject", said once already.</summary>
    private static string Movement(BoundShot shot)
    {
        if (shot.Move is not { } move)
            return "static camera";
        string way = move.Way switch
        {
            MoveWay.In => "in", MoveWay.Out => "out", MoveWay.Left => "left", MoveWay.Right => "right",
            MoveWay.Up => "up", MoveWay.Down => "down", _ => "",
        };
        const string subject = "the subject";
        return move.Kind switch
        {
            MoveKind.Dolly => $"the camera slowly dollies {way}",
            MoveKind.Truck => $"the camera trucks {way}",
            MoveKind.Crane => $"the camera cranes {way}",
            MoveKind.Pan => way.Length > 0 ? $"the camera pans {way}" : $"the camera pans to follow {subject}",
            MoveKind.Tilt => $"the camera tilts {way}",
            MoveKind.Orbit => $"the camera orbits {way} around {subject}",
            MoveKind.Follow => $"tracking shot, the camera follows {subject}",
            MoveKind.Track => $"the camera tracks {way} quickly past {subject}, keeping them in frame",
            MoveKind.Zoom => $"the camera zooms {way}",
            _ => "static camera",
        };
    }

    private static string Humane(string part) => part switch
    {
        "leftHand" => "left hand", "rightHand" => "right hand", "hips" => "hips", _ => part,
    };

    private static string Join(IEnumerable<string> items)
    {
        var list = items.ToList();
        return list.Count switch
        {
            0 => "",
            1 => list[0],
            2 => $"{list[0]} and {list[1]}",
            _ => string.Join(", ", list.Take(list.Count - 1)) + ", and " + list[^1],
        };
    }

    private static string Capital(string text) => text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text[1..];
}
